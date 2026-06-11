using HarmonyLib;
using StardewModdingAPI;
using StardewModdingAPI.Events;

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
            // construction, save switch) — cheap to rebuild, so clear aggressively.
            helper.Events.GameLoop.DayEnding += (_, _) => MapThumbnailCache.Clear();
            helper.Events.GameLoop.ReturnedToTitle += (_, _) => MapThumbnailCache.Clear();

            var harmony = new Harmony(ModManifest.UniqueID);
            Patches.ApplyAll(harmony);
        }

        private void OnGameLaunched(object? sender, GameLaunchedEventArgs e)
        {
            GenericModConfigMenuIntegration.Register(this, Config, () => Helper.WriteConfig(Config));
        }
    }
}
