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

            // Drop just the affected snapshots when a map asset changes mid-session (Content
            // Patcher edits, seasonal swaps, SMAPI reloads), instead of waiting for day's end.
            helper.Events.Content.AssetsInvalidated += (_, e) => MapThumbnailCache.InvalidateByAsset(e.NamesWithoutLocale);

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
                "Minecart Travel Menu: repair saves where versions before 1.1.0 wrongly marked previewed maps as visited while Detailed Renders was enabled. 'mtm_unvisit list' shows every minecart destination currently marked visited, 'mtm_unvisit all' unmarks them all (walking somewhere marks it visited again, so genuinely-frequented places restore themselves), or 'mtm_unvisit <internal location name>' unmarks one.",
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
                Monitor.Log("Usage: mtm_unvisit list | all | <internal location name>", LogLevel.Info);
                return;
            }
            string arg = args[0];

            if (arg.Equals("list", StringComparison.OrdinalIgnoreCase) || arg.Equals("all", StringComparison.OrdinalIgnoreCase))
            {
                List<string> candidates = GetVisitedMinecartTargets();
                if (candidates.Count == 0)
                {
                    Monitor.Log("No minecart destination locations are currently marked visited (besides your farm and where you're standing).", LogLevel.Info);
                    return;
                }
                if (arg.Equals("list", StringComparison.OrdinalIgnoreCase))
                {
                    Monitor.Log($"{candidates.Count} minecart destination location(s) are marked visited. The pre-1.1.0 bug could only have marked these kinds of locations; only you know which you genuinely visited:", LogLevel.Info);
                    foreach (string candidate in candidates)
                        Monitor.Log($"  {candidate}", LogLevel.Info);
                    Monitor.Log("Run 'mtm_unvisit all' to unmark all of them, or 'mtm_unvisit <name>' for one. Walking into a location marks it visited again.", LogLevel.Info);
                }
                else
                {
                    foreach (string candidate in candidates)
                        Game1.player.locationsVisited.Remove(candidate);
                    Monitor.Log($"Unmarked {candidates.Count} location(s). Anywhere you genuinely visit gets re-marked the moment you walk in, so frequented places restore themselves.", LogLevel.Info);
                }
                return;
            }

            if (Game1.player.locationsVisited.Remove(arg))
                Monitor.Log($"Removed '{arg}' from this player's visited locations.", LogLevel.Info);
            else
                Monitor.Log($"'{arg}' wasn't in this player's visited locations. Note it's the internal name, e.g. Custom_Ridgeside_SummitFarm; 'mtm_unvisit list' shows candidates.", LogLevel.Info);
        }

        /// <summary>Every minecart destination location (any network) currently marked
        /// visited for this player, excluding the farm and the player's current location
        /// (those are certainly genuine). The visited list stores GameLocation.Name.</summary>
        private static List<string> GetVisitedMinecartTargets()
        {
            var candidates = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var network in DataLoader.Minecarts(Game1.content).Values)
            {
                if (network?.Destinations == null)
                    continue;
                foreach (var destination in network.Destinations)
                {
                    if (string.IsNullOrWhiteSpace(destination?.TargetLocation))
                        continue;
                    GameLocation? location = Game1.getLocationFromName(destination.TargetLocation);
                    string locationName = location?.Name ?? destination.TargetLocation;
                    if (Game1.player.locationsVisited.Contains(locationName))
                        candidates.Add(locationName);
                }
            }
            candidates.Remove("Farm");
            candidates.Remove(Game1.currentLocation.Name);
            return candidates.ToList();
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
