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
                return MapThumbnailCache.GetOrRenderForApi(location);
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
                return MapThumbnailCache.GetOrRenderForApi(location, maxEdgePixels, detailed, includeCharacters);
            }
            catch (Exception ex)
            {
                ModEntry.Diag($"API GetMapThumbnail (options) failed for '{location.NameOrUniqueName}': {ex}");
                return null;
            }
        }

        /// <inheritdoc />
        public Tuple<Texture2D, Rectangle>? GetDestinationThumbnail(GameLocation location, Point arrivalTile, float zoom = 2f)
        {
            if (location == null)
                return null;
            try
            {
                var crop = ResolveCrop(location, arrivalTile, zoom);
                return crop == null ? null : Tuple.Create(crop.Value.Texture, crop.Value.Crop);
            }
            catch (Exception ex)
            {
                ModEntry.Diag($"API GetDestinationThumbnail failed for '{location.NameOrUniqueName}': {ex}");
                return null;
            }
        }

        /// <inheritdoc />
        public Vector2? GetDestinationMarkerOffset(GameLocation location, Point arrivalTile, float zoom = 2f)
        {
            if (location == null)
                return null;
            try
            {
                return ResolveCrop(location, arrivalTile, zoom)?.MarkerInCrop;
            }
            catch (Exception ex)
            {
                ModEntry.Diag($"API GetDestinationMarkerOffset failed for '{location.NameOrUniqueName}': {ex}");
                return null;
            }
        }

        /// <summary>Shared zoomed-crop math for the destination-thumbnail methods: the cache-retained
        /// texture, the source crop centered on the arrival tile (clamped to the texture, so it shifts
        /// off-center near map edges), and where the arrival tile lands within that crop as a 0..1
        /// fraction so a marker can track the real spot rather than always sitting dead-center.</summary>
        private static (Texture2D Texture, Rectangle Crop, Vector2 MarkerInCrop)? ResolveCrop(GameLocation location, Point arrivalTile, float zoom)
        {
            Texture2D? texture = MapThumbnailCache.GetOrRenderForApi(location);
            if (texture == null)
                return null;

            var size = location.Map.Layers[0].LayerSize;
            float px = (arrivalTile.X + 0.5f) / Math.Max(1, size.Width) * texture.Width;
            float py = (arrivalTile.Y + 0.5f) / Math.Max(1, size.Height) * texture.Height;
            zoom = Math.Clamp(zoom, 1f, 8f);
            int cropW = Math.Max(1, (int)(texture.Width / zoom));
            int cropH = Math.Max(1, (int)(texture.Height / zoom));
            int cropX = Math.Clamp((int)px - cropW / 2, 0, Math.Max(0, texture.Width - cropW));
            int cropY = Math.Clamp((int)py - cropH / 2, 0, Math.Max(0, texture.Height - cropH));
            var marker = new Vector2(
                Math.Clamp((px - cropX) / cropW, 0f, 1f),
                Math.Clamp((py - cropY) / cropH, 0f, 1f));
            return (texture, new Rectangle(cropX, cropY, cropW, cropH), marker);
        }

        /// <inheritdoc />
        public IDestinationCard? CreateDestinationCard(string networkId, MinecartDestinationData destination)
        {
            if (destination == null || string.IsNullOrWhiteSpace(destination.TargetLocation))
                return null;
            try
            {
                // resolves (and renders) the preview now, outside the draw loop
                MapPreview preview = MapPreview.Resolve(destination);
                return new DestinationCard(networkId, destination, preview);
            }
            catch (Exception ex)
            {
                ModEntry.Diag($"API CreateDestinationCard failed for '{destination.Id}': {ex}");
                return null;
            }
        }

        /// <inheritdoc />
        public Tuple<Texture2D, Rectangle>? GetFavoriteStarSprite()
        {
            try
            {
                var (texture, source) = DestinationCardRenderer.FavoriteStarSprite();
                return Tuple.Create(texture, source);
            }
            catch (Exception ex)
            {
                ModEntry.Diag($"API GetFavoriteStarSprite failed: {ex}");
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
                    // a non-null but empty list = known/unlocked network with no stops here; only
                    // list networks that actually have a destination to travel to
                    if (MinecartMenu.GetValidDestinations(location, pair.Key, null, out _) is { Count: > 0 })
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
