using StardewModdingAPI;
using StardewModdingAPI.Utilities;
using StardewValley;

namespace MinecartTravelMenu
{
    /// <summary>Per-save, per-player travel preferences (favorites, last destination)
    /// stored as a JSON file in the mod folder. Deliberately never written into the save
    /// file itself: removing the mod or deleting the file can only ever lose the
    /// favorites. Cache and file are keyed per player so local split-screen players (who
    /// share one process and one save folder) keep separate preferences; networked
    /// farmhands already get their own mod folder.</summary>
    internal static class TravelDataStore
    {
        private sealed class Model
        {
            /// <summary>Last destination id ridden per network id.</summary>
            public Dictionary<string, string> LastDestination { get; set; } = new();

            /// <summary>Favorited stops as "networkId:destinationId" keys.</summary>
            public List<string> Favorites { get; set; } = new();
        }

        // Per-screen so local split-screen players each keep their own cached model
        // instead of sharing one static instance.
        private static readonly PerScreen<Model?> Loaded = new();
        private static readonly PerScreen<string?> LoadedKey = new();

        private static string Key(string networkId, string destinationId) => networkId + ":" + destinationId;

        private static Model? Load()
        {
            if (!Context.IsWorldReady || Constants.SaveFolderName is not string save)
                return null;
            string fileKey = $"{save}_{Game1.player.UniqueMultiplayerID}";
            if (Loaded.Value != null && LoadedKey.Value == fileKey)
                return Loaded.Value;

            IDataHelper data = ModEntry.Instance.Helper.Data;
            Model? model = data.ReadJsonFile<Model>($"data/{fileKey}.json");
            // Migration from pre-per-player builds, which stored one file per save shared by
            // all local players: seed the main player from it so existing favorites survive.
            // The next write lands in the per-player file; the legacy file is left untouched.
            if (model == null && Context.IsMainPlayer)
                model = data.ReadJsonFile<Model>($"data/{save}.json");
            model ??= new Model();

            Loaded.Value = model;
            LoadedKey.Value = fileKey;
            return model;
        }

        private static void Persist()
        {
            if (Loaded.Value is Model model && LoadedKey.Value is string fileKey)
                ModEntry.Instance.Helper.Data.WriteJsonFile($"data/{fileKey}.json", model);
        }

        /// <summary>Drop every screen's cached model so the next read reloads (call on save switch).</summary>
        public static void InvalidateCache()
        {
            Loaded.ResetAllScreens();
            LoadedKey.ResetAllScreens();
        }

        public static bool IsFavorite(string networkId, string destinationId)
        {
            Model? model = Load();
            return model != null && model.Favorites.Contains(Key(networkId, destinationId), StringComparer.OrdinalIgnoreCase);
        }

        public static bool HasAnyFavorite(string networkId)
        {
            Model? model = Load();
            return model != null && model.Favorites.Any(f => f.StartsWith(networkId + ":", StringComparison.OrdinalIgnoreCase));
        }

        public static void ToggleFavorite(string networkId, string destinationId)
        {
            Model? model = Load();
            if (model == null)
                return;
            string key = Key(networkId, destinationId);
            int existing = model.Favorites.FindIndex(f => string.Equals(f, key, StringComparison.OrdinalIgnoreCase));
            if (existing >= 0)
                model.Favorites.RemoveAt(existing);
            else
                model.Favorites.Add(key);
            Persist();
        }

        public static string? GetLastDestination(string networkId)
        {
            Model? model = Load();
            return model != null && model.LastDestination.TryGetValue(networkId, out string? id) ? id : null;
        }

        public static void SetLastDestination(string networkId, string destinationId)
        {
            Model? model = Load();
            if (model == null)
                return;
            model.LastDestination[networkId] = destinationId;
            Persist();
        }
    }
}
