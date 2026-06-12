using StardewModdingAPI;

namespace MinecartTravelMenu
{
    /// <summary>Per-save travel preferences (favorites, last destination) stored as a
    /// JSON file in the mod folder keyed by save name. Deliberately never written into
    /// the save file itself: removing the mod or deleting the file can only ever lose
    /// the favorites, and farmhands keep their own local preferences.</summary>
    internal static class TravelDataStore
    {
        private sealed class Model
        {
            /// <summary>Last destination id ridden per network id.</summary>
            public Dictionary<string, string> LastDestination { get; set; } = new();

            /// <summary>Favorited stops as "networkId:destinationId" keys.</summary>
            public List<string> Favorites { get; set; } = new();
        }

        private static Model? loaded;
        private static string? loadedKey;

        private static string Key(string networkId, string destinationId) => networkId + ":" + destinationId;

        private static Model? Load()
        {
            if (!Context.IsWorldReady || Constants.SaveFolderName is not string save)
                return null;
            if (loaded != null && loadedKey == save)
                return loaded;
            loaded = ModEntry.Instance.Helper.Data.ReadJsonFile<Model>($"data/{save}.json") ?? new Model();
            loadedKey = save;
            return loaded;
        }

        private static void Persist()
        {
            if (loaded != null && loadedKey is string save)
                ModEntry.Instance.Helper.Data.WriteJsonFile($"data/{save}.json", loaded);
        }

        /// <summary>Drop the cached model so the next read reloads (call on save switch).</summary>
        public static void InvalidateCache()
        {
            loaded = null;
            loadedKey = null;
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
