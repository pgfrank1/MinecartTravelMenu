using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.GameData.Minecarts;
using StardewValley.Menus;

namespace MinecartTravelMenu
{
    public class ModEntry : Mod
    {
        public static ModEntry Instance = null!;
        public ModConfig Config = null!;

        /// <summary>True when Sagittaeri's Smart Horses (Sagittaeri.SmartHorses) is installed. It
        /// lets a mounted player use minecarts (it nulls the mount around ShowMineCartMenu and warps
        /// the horse along on Player.Warped), so when it is present we open the grid for mounted
        /// players too instead of deferring to vanilla. Set at GameLaunched.</summary>
        public static bool SmartHorsesActive { get; private set; }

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
                MapThumbnailCache.ClearAll();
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
            helper.ConsoleCommands.Add(
                name: "mtm_api",
                documentation:
                "Minecart Travel Menu: exercise the public mod API against your current location and log the results, to verify the API. 'mtm_api' runs the data, thumbnail, and favorites checks; 'mtm_api draw' opens a small menu that draws a destination preview via IMapPreview.Draw; 'mtm_api open [network]' calls the API's OpenMenu; 'mtm_api hooks' toggles a demo of the OnMenuBuilding/OnDestinationSelected hooks (inject a stop + veto it); 'mtm_api render [pixels] [detailed]' renders the current map at a chosen size; 'mtm_api suppress' toggles SuppressMenu.",
                callback: ApiCommand);
        }

        private void OnGameLaunched(object? sender, GameLaunchedEventArgs e)
        {
            SmartHorsesActive = Helper.ModRegistry.IsLoaded("Sagittaeri.SmartHorses");
            GenericModConfigMenuIntegration.Register(this, Config, () => Helper.WriteConfig(Config));
        }

        /// <summary>The public API other mods consume via
        /// <c>helper.ModRegistry.GetApi&lt;IMinecartTravelMenuApi&gt;("ringlord174.MinecartTravelMenu")</c>
        /// after GameLaunched. One shared, stateless instance. See Api/README.md.</summary>
        private MinecartTravelMenuApi? api;
        public override object? GetApi() => this.api ??= new MinecartTravelMenuApi();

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

        /// <summary>Console command: exercise the public mod API and log the results (see the
        /// mtm_api documentation). Calls the same instance other mods receive via GetApi, so a
        /// green run here means the real API surface works against your live save.</summary>
        private void ApiCommand(string name, string[] args)
        {
            if (!Context.IsWorldReady)
            {
                Monitor.Log("Load a save first.", LogLevel.Info);
                return;
            }

            var api = (IMinecartTravelMenuApi)GetApi()!;
            GameLocation here = Game1.currentLocation;

            if (args.Length > 0 && args[0].Equals("draw", StringComparison.OrdinalIgnoreCase))
            {
                ApiDrawTest(api, here);
                return;
            }
            if (args.Length > 0 && args[0].Equals("open", StringComparison.OrdinalIgnoreCase))
            {
                string openId = args.Length > 1 ? args[1] : (api.GetAvailableNetworks(here).FirstOrDefault() ?? "Default");
                bool opened = api.OpenMenu(here, openId);
                Monitor.Log($"[mtm_api] OpenMenu('{openId}') -> {opened}.", LogLevel.Info);
                return;
            }
            if (args.Length > 0 && args[0].Equals("hooks", StringComparison.OrdinalIgnoreCase))
            {
                ToggleApiHooksDemo(api);
                return;
            }
            if (args.Length > 0 && args[0].Equals("render", StringComparison.OrdinalIgnoreCase))
            {
                int px = args.Length > 1 && int.TryParse(args[1], out int p) ? p : 2048;
                bool detailed = args.Any(a => a.Equals("detailed", StringComparison.OrdinalIgnoreCase));
                Texture2D? tex = api.GetMapThumbnail(here, px, detailed, true);
                Monitor.Log(tex != null
                    ? $"[mtm_api] GetMapThumbnail('{here.NameOrUniqueName}', maxEdge={px}, detailed={detailed}) -> {tex.Width}x{tex.Height}px."
                    : $"[mtm_api] GetMapThumbnail('{here.NameOrUniqueName}', maxEdge={px}, detailed={detailed}) -> null (no map, or too large).", LogLevel.Info);
                return;
            }
            if (args.Length > 0 && args[0].Equals("suppress", StringComparison.OrdinalIgnoreCase))
            {
                bool now = !api.IsMenuSuppressed();
                api.SuppressMenu(ModManifest.UniqueID, now);
                Monitor.Log($"[mtm_api] SuppressMenu -> {now}. {(now ? "MTM will defer now; use a cart to see vanilla / another mod's menu." : "MTM's grid menu is active again.")}", LogLevel.Info);
                return;
            }

            Monitor.Log($"[mtm_api] Testing the public API at current location '{here.NameOrUniqueName}'.", LogLevel.Info);

            IReadOnlyList<string> networks = api.GetAvailableNetworks(here);
            Monitor.Log($"[mtm_api] GetAvailableNetworks: {networks.Count} -> {(networks.Count == 0 ? "(none usable here)" : string.Join(", ", networks))}", LogLevel.Info);

            // probe the networks usable here, or every network in the data so the command still
            // demonstrates GetDestinations when you are not standing at a cart
            IEnumerable<string> probe = networks.Count > 0 ? networks : DataLoader.Minecarts(Game1.content).Keys;
            string? sampleNetwork = null;
            MinecartDestinationData? sampleDest = null;
            foreach (string networkId in probe)
            {
                IReadOnlyList<MinecartDestinationData> dests = api.GetDestinations(here, networkId);
                int built = dests.Count(d => d.Id != null && d.Id.StartsWith($"{ModManifest.UniqueID}_Built_", StringComparison.OrdinalIgnoreCase));
                Monitor.Log($"[mtm_api] GetDestinations('{networkId}'): {dests.Count} stop(s){(built > 0 ? $" ({built} built-cart)" : "")}.", LogLevel.Info);
                foreach (MinecartDestinationData d in dests.Take(5))
                    Monitor.Log($"             {d.Id} -> {d.TargetLocation} ({d.TargetTile.X},{d.TargetTile.Y}){(d.Price > 0 ? $", {d.Price}g" : "")}", LogLevel.Info);
                if (dests.Count > 5)
                    Monitor.Log($"             ... and {dests.Count - 5} more.", LogLevel.Info);
                if (sampleNetwork == null && dests.Count > 0)
                {
                    sampleNetwork = networkId;
                    sampleDest = dests[0];
                }
            }

            // GetMapThumbnail and ResolveDestinationPreview render on a cache miss; running them
            // from a console command is safe because commands run in the update loop, not in draw.
            Texture2D? thumb = api.GetMapThumbnail(here);
            Monitor.Log(thumb != null
                ? $"[mtm_api] GetMapThumbnail('{here.NameOrUniqueName}'): {thumb.Width}x{thumb.Height}px."
                : $"[mtm_api] GetMapThumbnail('{here.NameOrUniqueName}'): null (no map, or too large to render).", LogLevel.Info);

            if (sampleDest != null)
            {
                GameLocation? target = Game1.getLocationFromName(sampleDest.TargetLocation);
                if (target != null)
                {
                    IMapPreview preview = api.ResolveDestinationPreview(target, sampleDest.TargetTile);
                    Monitor.Log($"[mtm_api] ResolveDestinationPreview('{sampleDest.TargetLocation}'): placeholder={preview.IsPlaceholder}, subtitle={preview.Subtitle ?? "(none)"}.", LogLevel.Info);
                }
            }

            if (sampleNetwork != null && sampleDest?.Id is string destId)
            {
                bool before = api.IsFavorite(sampleNetwork, destId);
                api.ToggleFavorite(sampleNetwork, destId);
                bool toggled = api.IsFavorite(sampleNetwork, destId);
                api.ToggleFavorite(sampleNetwork, destId); // restore the original state
                bool restored = api.IsFavorite(sampleNetwork, destId);
                Monitor.Log($"[mtm_api] Favorites round-trip on '{sampleNetwork}:{destId}': {before} -> {toggled} -> {restored} (left as it started).", LogLevel.Info);
                Monitor.Log($"[mtm_api] GetLastDestination('{sampleNetwork}'): {api.GetLastDestination(sampleNetwork) ?? "(none recorded)"}.", LogLevel.Info);
            }
            else
            {
                Monitor.Log("[mtm_api] No destinations available to test favorites / last-destination here.", LogLevel.Info);
            }

            Monitor.Log("[mtm_api] Done. Also try 'mtm_api draw' (on-screen DrawDestinationPreview) and 'mtm_api open [network]' (OpenMenu).", LogLevel.Info);
        }

        /// <summary>The 'mtm_api draw' subcommand: overlay a DrawDestinationPreview on the HUD
        /// for a few seconds so the headline rendering method can be eyeballed in-game. Picks the
        /// first resolvable destination reachable from here, else previews where you stand.</summary>
        private void ApiDrawTest(IMinecartTravelMenuApi api, GameLocation here)
        {
            IReadOnlyList<string> networks = api.GetAvailableNetworks(here);
            IEnumerable<string> probe = networks.Count > 0 ? networks : DataLoader.Minecarts(Game1.content).Keys;

            GameLocation previewLocation = here;
            Point previewTile = Game1.player.TilePoint;
            string previewLabel = here.NameOrUniqueName;
            foreach (string networkId in probe)
            {
                foreach (MinecartDestinationData d in api.GetDestinations(here, networkId))
                {
                    GameLocation? loc = Game1.getLocationFromName(d.TargetLocation);
                    if (loc != null && loc != here)
                    {
                        previewLocation = loc;
                        previewTile = d.TargetTile;
                        previewLabel = d.TargetLocation;
                        break;
                    }
                }
                if (previewLocation != here)
                    break;
            }

            // Resolve outside the draw loop (this may render the snapshot), then show it in a
            // tiny menu. The menu's draw runs inside the game's own active sprite batch, which is
            // exactly how a consumer calls IMapPreview.Draw from their menu, and sidesteps the
            // batch-state quirks of drawing from render events.
            IMapPreview preview = api.ResolveDestinationPreview(previewLocation, previewTile);
            Game1.activeClickableMenu = new ApiPreviewTestMenu(preview, previewLabel);
            Monitor.Log($"[mtm_api] Opened a preview-test menu for '{previewLabel}' (placeholder={preview.IsPlaceholder}). Press Esc to close.", LogLevel.Info);
        }

        private bool demoHooksRegistered;
        private bool demoHooksActive;

        /// <summary>The 'mtm_api hooks' subcommand: register (once) and toggle a demo pair of API
        /// hooks. OnMenuBuilding injects an "API Demo Stop"; OnDestinationSelected logs every pick
        /// and vetoes that demo stop. Open a minecart menu to see them once toggled on.</summary>
        private void ToggleApiHooksDemo(IMinecartTravelMenuApi api)
        {
            string demoId = $"{ModManifest.UniqueID}_ApiDemo";
            if (!demoHooksRegistered)
            {
                demoHooksRegistered = true;
                api.OnMenuBuilding(ctx =>
                {
                    if (!demoHooksActive || ctx.Destinations.Any(d => string.Equals(d.Id, demoId, StringComparison.OrdinalIgnoreCase)))
                        return;
                    ctx.Add(new MinecartDestinationData
                    {
                        Id = demoId,
                        DisplayName = "API Demo Stop",
                        TargetLocation = "Farm",
                        TargetTile = new Point(64, 15),
                        Price = 0
                    });
                    ModEntry.Diag($"[mtm_api hooks] OnMenuBuilding injected '{demoId}' into network '{ctx.NetworkId}' at '{ctx.Location.NameOrUniqueName}'.");
                });
                api.OnDestinationSelected(ctx =>
                {
                    if (!demoHooksActive)
                        return true;
                    bool veto = string.Equals(ctx.Destination.Id, demoId, StringComparison.OrdinalIgnoreCase);
                    Monitor.Log($"[mtm_api hooks] OnDestinationSelected: '{ctx.Destination.Id}' on '{ctx.NetworkId}' -> {(veto ? "VETOED (demo)" : "allowed")}.", LogLevel.Info);
                    return !veto;
                });
            }
            demoHooksActive = !demoHooksActive;
            Monitor.Log($"[mtm_api hooks] demo hooks {(demoHooksActive ? "ON" : "OFF")}. While ON: OnMenuBuilding injects an 'API Demo Stop' (free, to the Farm) and OnDestinationSelected vetoes it, logging every pick. Open a minecart menu to see it.", LogLevel.Info);
        }

        /// <summary>A minimal menu that draws one resolved IMapPreview, so 'mtm_api draw' can show
        /// IMapPreview.Draw working inside a real menu batch (how a consumer would use it).</summary>
        private sealed class ApiPreviewTestMenu : IClickableMenu
        {
            private readonly IMapPreview preview;
            private readonly string label;

            public ApiPreviewTestMenu(IMapPreview preview, string label)
                : base(Game1.uiViewport.Width / 2 - 220, Game1.uiViewport.Height / 2 - 170, 440, 340, showUpperRightCloseButton: true)
            {
                this.preview = preview;
                this.label = label;
            }

            public override void draw(SpriteBatch b)
            {
                if (!Game1.options.showClearBackgrounds)
                    b.Draw(Game1.fadeToBlackRect, new Rectangle(0, 0, Game1.uiViewport.Width, Game1.uiViewport.Height), Color.Black * 0.5f);
                drawTextureBox(b, Game1.menuTexture, new Rectangle(0, 256, 60, 60), xPositionOnScreen, yPositionOnScreen, width, height, Color.White);
                Utility.drawTextWithShadow(b, $"mtm_api: IMapPreview.Draw\n{label}", Game1.smallFont, new Vector2(xPositionOnScreen + 28, yPositionOnScreen + 24), Game1.textColor);
                var rect = new Rectangle(xPositionOnScreen + 40, yPositionOnScreen + 96, width - 80, height - 150);
                preview.Draw(b, rect, 1f);
                base.draw(b);
                drawMouse(b);
            }
        }
    }
}
