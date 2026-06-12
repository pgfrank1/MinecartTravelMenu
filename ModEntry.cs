using HarmonyLib;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;

namespace MinecartTravelMenu
{
    public class ModEntry : Mod
    {
        public static ModEntry Instance = null!;
        public ModConfig Config = null!;

        /// <summary>Convenience: shorthand for translating a key.</summary>
        public static string T(string key) => Instance.Helper.Translation.Get(key);

        /// <summary>Low-frequency diagnostic (menu opened, fallback path taken, etc.).
        /// Always written to smapi-latest.log at Trace level.</summary>
        public static void Diag(string message) =>
            Instance.Monitor.Log(message, LogLevel.Trace);

        /// <summary>High-frequency diagnostic (per-destination preview resolution).
        /// Suppressed unless ModConfig.VerboseLogging is true.</summary>
        public static void DiagVerbose(string message)
        {
            if (!Instance.Config.VerboseLogging) return;
            Instance.Monitor.Log(message, LogLevel.Trace);
        }

        public override void Entry(IModHelper helper)
        {
            Instance = this;
            Config = helper.ReadConfig<ModConfig>();

            helper.Events.GameLoop.GameLaunched += OnGameLaunched;

            // Tilemap thumbnails can go stale when the world changes (season art,
            // construction, save switch). They're cheap to rebuild, so clear aggressively.
            helper.Events.GameLoop.DayEnding += (_, _) => MapThumbnailCache.Clear();
            helper.Events.GameLoop.ReturnedToTitle += (_, _) =>
            {
                MapThumbnailCache.Clear();
                TravelDataStore.InvalidateCache();
            };
            helper.Events.GameLoop.SaveLoaded += (_, _) => TravelDataStore.InvalidateCache();

            var harmony = new Harmony(ModManifest.UniqueID);
            Patches.ApplyAll(harmony);

            helper.ConsoleCommands.Add(
                name: "mtm_open",
                documentation:
                "Minecart Travel Menu: open the travel menu from anywhere, for testing layouts and previews without walking to a minecart. Usage: mtm_open [networkId=Default] [excludeDestinationId]",
                callback: OpenCommand);
            helper.ConsoleCommands.Add(
                name: "mtm_unvisit",
                documentation:
                "Minecart Travel Menu: remove a location from the current player's visited-locations list, e.g. mtm_unvisit Custom_Ridgeside_SummitFarm. Repairs saves where versions before 1.1.0 wrongly marked previewed maps as visited while Detailed Renders was enabled.",
                callback: UnvisitCommand);
            helper.ConsoleCommands.Add(
                name: "mtm_bench",
                documentation:
                "Minecart Travel Menu: clear the snapshot cache, render every minecart destination's map, and report per-map time and memory. Timings include any layer-drawing mods' overhead, so results reflect the real modded install. Run on any machine to compare hardware. Usage: mtm_bench [repeats=1]",
                callback: BenchCommand);
        }

        private void OnGameLaunched(object? sender, GameLaunchedEventArgs e)
        {
            GenericModConfigMenuIntegration.Register(this, Config, () => Helper.WriteConfig(Config));
        }

        /// <summary>Console command: undo wrongly-marked visited locations (see the
        /// mtm_unvisit documentation).</summary>
        private void UnvisitCommand(string name, string[] args)
        {
            if (!Context.IsWorldReady)
            {
                Monitor.Log("Load a save first.", LogLevel.Info);
                return;
            }
            if (args.Length == 0)
            {
                Monitor.Log("Usage: mtm_unvisit <internal location name>", LogLevel.Info);
                return;
            }
            string target = args[0];
            if (Game1.player.locationsVisited.Remove(target))
                Monitor.Log($"Removed '{target}' from this player's visited locations.", LogLevel.Info);
            else
                Monitor.Log($"'{target}' wasn't in this player's visited locations. Note it's the internal name, e.g. Custom_Ridgeside_SummitFarm.", LogLevel.Info);
        }

        /// <summary>Console command: open the travel menu from anywhere (testing aid).</summary>
        private void OpenCommand(string name, string[] args)
        {
            if (!Context.IsWorldReady)
            {
                Monitor.Log("Load a save first: locations don't exist on the title screen.", LogLevel.Info);
                return;
            }
            string networkId = args.Length > 0 ? args[0] : "Default";
            string? excludeDestinationId = args.Length > 1 ? args[1] : null;
            if (!MinecartMenu.TryOpen(Game1.currentLocation, networkId, excludeDestinationId))
                Monitor.Log($"Couldn't open the grid menu for network '{networkId}': it may be unknown, locked, empty, or the grid menu is disabled in config.", LogLevel.Info);
        }

        /// <summary>Console command: benchmark the tilemap snapshot renderer over every
        /// minecart destination in Data/Minecarts (all networks, conditions ignored;
        /// rendering only needs the location to exist).</summary>
        private void BenchCommand(string name, string[] args)
        {
            if (!Context.IsWorldReady)
            {
                Monitor.Log("Load a save first: locations don't exist on the title screen.", LogLevel.Info);
                return;
            }
            int repeats = args.Length > 0 && int.TryParse(args[0], out int parsed) ? Math.Clamp(parsed, 1, 10) : 1;

            var locations = new Dictionary<string, GameLocation>(StringComparer.OrdinalIgnoreCase);
            foreach (var network in DataLoader.Minecarts(Game1.content).Values)
            {
                if (network?.Destinations == null)
                    continue;
                foreach (var destination in network.Destinations)
                {
                    if (string.IsNullOrWhiteSpace(destination?.TargetLocation) || locations.ContainsKey(destination.TargetLocation))
                        continue;
                    GameLocation? location = Game1.getLocationFromName(destination.TargetLocation);
                    if (location != null)
                        locations[destination.TargetLocation] = location;
                }
            }
            Monitor.Log($"Benchmarking {locations.Count} destination map(s), {repeats} repeat(s)...", LogLevel.Info);

            for (int run = 1; run <= repeats; run++)
            {
                MapThumbnailCache.Clear();
                long totalMs = 0;
                int rendered = 0, skipped = 0;
                foreach (var pair in locations)
                {
                    var stopwatch = System.Diagnostics.Stopwatch.StartNew();
                    var texture = MapThumbnailCache.GetOrRender(pair.Value);
                    stopwatch.Stop();
                    if (texture == null)
                    {
                        skipped++;
                        Monitor.Log($"  {pair.Key}: skipped (no map, or too large to render)", LogLevel.Info);
                        continue;
                    }
                    rendered++;
                    totalMs += stopwatch.ElapsedMilliseconds;
                    Monitor.Log($"  {pair.Key}: {stopwatch.ElapsedMilliseconds} ms, {texture.Width}x{texture.Height}px (~{(long)texture.Width * texture.Height * 4 / 1024} KB)", LogLevel.Info);
                }
                var (count, bytes) = MapThumbnailCache.GetCacheStats();
                long avgMs = rendered > 0 ? totalMs / rendered : 0;
                Monitor.Log($"Run {run}/{repeats}: rendered {rendered} map(s) in {totalMs} ms total ({avgMs} ms avg), {skipped} skipped; cache holds {count} map(s), ~{bytes / 1024.0 / 1024.0:F1} MB.", LogLevel.Info);
            }
        }
    }
}
