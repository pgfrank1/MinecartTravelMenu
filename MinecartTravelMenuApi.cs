using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewValley;
using StardewValley.GameData.Minecarts;

namespace MinecartTravelMenu
{
    /// <summary>The concrete <see cref="IMinecartTravelMenuApi"/> handed to other mods from
    /// <see cref="ModEntry.GetApi"/>. A thin, stateless adapter over the mod's internals;
    /// every method swallows its own errors (logging via <see cref="ModEntry.Diag"/>) and
    /// returns an empty / false / null result, so a buggy consumer call can never crash the
    /// game or the menu.</summary>
    public class MinecartTravelMenuApi : IMinecartTravelMenuApi
    {
        /// <inheritdoc />
        public Texture2D? GetMapThumbnail(GameLocation location)
        {
            if (location == null)
                return null;
            try
            {
                return MapThumbnailCache.GetOrRender(location);
            }
            catch (Exception ex)
            {
                ModEntry.Diag($"API GetMapThumbnail failed for '{location.NameOrUniqueName}': {ex}");
                return null;
            }
        }

        /// <inheritdoc />
        public Texture2D? GetMapThumbnail(GameLocation location, int maxEdgePixels, bool detailed, bool includeCharacters)
        {
            if (location == null)
                return null;
            try
            {
                return MapThumbnailCache.GetOrRender(location, maxEdgePixels, detailed, includeCharacters);
            }
            catch (Exception ex)
            {
                ModEntry.Diag($"API GetMapThumbnail (options) failed for '{location.NameOrUniqueName}': {ex}");
                return null;
            }
        }

        /// <inheritdoc />
        public IMapPreview ResolveDestinationPreview(GameLocation location, Point arrivalTile, string? cardLabel = null)
        {
            // MapPreview.Resolve never throws: it returns a placeholder on any failure (and for a
            // null location), so this is safe to return directly.
            return MapPreview.Resolve(location, arrivalTile, cardLabel);
        }

        /// <inheritdoc />
        public IReadOnlyList<string> GetAvailableNetworks(GameLocation location)
        {
            if (location == null || !Context.IsWorldReady)
                return Array.Empty<string>();
            var result = new List<string>();
            try
            {
                foreach (KeyValuePair<string, MinecartNetworkData> pair in DataLoader.Minecarts(Game1.content))
                {
                    if (pair.Value == null)
                        continue;
                    if (MinecartMenu.GetValidDestinations(location, pair.Key, null, out _) != null)
                        result.Add(pair.Key);
                }
            }
            catch (Exception ex)
            {
                ModEntry.Diag($"API GetAvailableNetworks failed: {ex}");
            }
            return result;
        }

        /// <inheritdoc />
        public IReadOnlyList<MinecartDestinationData> GetDestinations(GameLocation location, string networkId)
        {
            if (location == null || networkId == null || !Context.IsWorldReady)
                return Array.Empty<MinecartDestinationData>();
            try
            {
                return MinecartMenu.GetValidDestinations(location, networkId, null, out _)
                       ?? (IReadOnlyList<MinecartDestinationData>)Array.Empty<MinecartDestinationData>();
            }
            catch (Exception ex)
            {
                ModEntry.Diag($"API GetDestinations failed for network '{networkId}': {ex}");
                return Array.Empty<MinecartDestinationData>();
            }
        }

        /// <inheritdoc />
        public bool OpenMenu(GameLocation location, string networkId, string? excludeDestinationId = null)
        {
            if (location == null || networkId == null || !Context.IsWorldReady)
                return false;
            try
            {
                return MinecartMenu.TryOpen(location, networkId, excludeDestinationId);
            }
            catch (Exception ex)
            {
                ModEntry.Diag($"API OpenMenu failed for network '{networkId}': {ex}");
                return false;
            }
        }

        /// <inheritdoc />
        public void SuppressMenu(string requestingModId, bool suppress)
        {
            ApiHooks.SetMenuSuppressed(requestingModId, suppress);
        }

        /// <inheritdoc />
        public bool IsMenuSuppressed()
        {
            return ApiHooks.IsMenuSuppressed;
        }

        /// <inheritdoc />
        public bool IsFavorite(string networkId, string destinationId)
        {
            return networkId != null && destinationId != null && TravelDataStore.IsFavorite(networkId, destinationId);
        }

        /// <inheritdoc />
        public void ToggleFavorite(string networkId, string destinationId)
        {
            if (networkId != null && destinationId != null)
                TravelDataStore.ToggleFavorite(networkId, destinationId);
        }

        /// <inheritdoc />
        public string? GetLastDestination(string networkId)
        {
            return networkId == null ? null : TravelDataStore.GetLastDestination(networkId);
        }

        /// <inheritdoc />
        public void OnMenuBuilding(Action<IMenuBuildingContext> handler)
        {
            ApiHooks.AddMenuBuilding(handler);
        }

        /// <inheritdoc />
        public void OnDestinationSelected(Func<IDestinationContext, bool> handler)
        {
            ApiHooks.AddDestinationSelected(handler);
        }
    }
}
