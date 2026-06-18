using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewValley;
using xTile.Layers;

namespace MinecartTravelMenu
{
    /// <summary>Renders a location's map to a small cached texture for the menu's preview
    /// cards. By default it draws map tiles only: buildings, trees and objects aren't
    /// tiles, so the snapshot shows the bare terrain layout. The DetailedRenders config
    /// option adds them by replaying the game's own world draw at thumbnail scale.</summary>
    internal static class MapThumbnailCache
    {
        /// <summary>True only while a scenery-only detailed render runs; the Harmony
        /// prefixes in <see cref="Patches"/> skip character/farmer/animal draws then.</summary>
        internal static bool SuppressCharacterDraws;

        /// <summary>One cached render plus the map asset it was drawn from, so content
        /// invalidation can drop just the snapshots whose source map changed.</summary>
        private readonly record struct Snapshot(RenderTarget2D Texture, string? MapAsset);

        private static readonly Dictionary<string, Snapshot> Cache = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Textures handed out through the public API. The internal menu path re-resolves
        /// every open, so its renders are disposed on the daily <see cref="Clear"/>; but an API
        /// consumer may hold a returned texture across days (e.g. a HUD minimap), and disposing it
        /// under them would crash their draw. So an API-returned texture is dropped from the live
        /// cache on Clear (the next request re-renders fresh, current-season art) yet kept alive
        /// here until the session ends, then disposed in <see cref="ClearAll"/> on return to title.</summary>
        private static readonly HashSet<RenderTarget2D> ApiRetained = new();

        /// <summary>Skip maps whose full-size render wouldn't fit a conservative GPU render
        /// target (16 px/tile, so 256x256 tiles). Such maps fall back to world-map art.</summary>
        private const int MaxSourcePixels = 4096;

        /// <summary>Longest edge of the cached downscaled thumbnail. Sized with headroom
        /// for the rendered-preview zoom (up to 600%) so crops stay reasonably sharp.</summary>
        private const int MaxThumbPixels = 1024;

        /// <summary>Render (or fetch the cached) thumbnail using the player's config. The menu and
        /// the no-options API path use this.</summary>
        public static Texture2D? GetOrRender(GameLocation location)
        {
            ModConfig config = ModEntry.Instance.Config;
            return GetOrRender(location, MaxThumbPixels, config.DetailedRenders, config.DetailedRenderCharacters);
        }

        /// <summary>Render (or fetch the cached) thumbnail with explicit settings, for the API's
        /// render-options overload. <paramref name="maxEdgePixels"/> caps the cached texture's
        /// longest edge (clamped to 256..4096); the source render is 16 px/tile, so small maps stay
        /// at their native size and very large ones still top out at 4096. Each distinct
        /// (location, season, size, detail) combination is cached separately.</summary>
        public static Texture2D? GetOrRender(GameLocation location, int maxEdgePixels, bool detailed, bool withCharacters)
        {
            var map = location?.Map;
            if (location == null || map == null || map.Layers.Count == 0)
                return null;

            maxEdgePixels = Math.Clamp(maxEdgePixels, 256, MaxSourcePixels);
            string key = location.NameOrUniqueName + "|" + Game1.currentSeason + "|" + maxEdgePixels
                + (detailed ? (withCharacters ? "|detailed" : "|detailed-scenery") : "");
            if (Cache.TryGetValue(key, out Snapshot cached))
            {
                if (!cached.Texture.IsDisposed)
                    return cached.Texture;
                Cache.Remove(key);
            }

            int srcW = map.Layers[0].LayerSize.Width * 16;
            int srcH = map.Layers[0].LayerSize.Height * 16;
            if (srcW <= 0 || srcH <= 0 || srcW > MaxSourcePixels || srcH > MaxSourcePixels)
            {
                ModEntry.Diag($"Tilemap snapshot for '{location.NameOrUniqueName}' skipped: map is {srcW}x{srcH}px at 16px/tile.");
                return null;
            }

            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            GraphicsDevice device = Game1.graphics.GraphicsDevice;
            RenderTargetBinding[] previousTargets = device.GetRenderTargets();
            RenderTarget2D? full = null;
            RenderTarget2D? thumb = null;
            bool renderedDetailed = false;
            try
            {
                map.LoadTileSheets(Game1.mapDisplayDevice);

                full = new RenderTarget2D(device, srcW, srcH, false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
                device.SetRenderTarget(full);
                device.Clear(Color.Black);

                if (detailed)
                {
                    try
                    {
                        RenderDetailed(location, srcW, srcH, withCharacters);
                        renderedDetailed = true;
                    }
                    catch (Exception ex)
                    {
                        ModEntry.Diag($"Detailed render for '{location.NameOrUniqueName}' failed; falling back to tiles only. Error:\n{ex}");
                        try { Game1.spriteBatch.End(); } catch { /* batch may not have begun */ }
                        device.SetRenderTarget(full);
                        device.Clear(Color.Black);
                    }
                }
                if (!renderedDetailed)
                    RenderTilesOnly(location, srcW, srcH);

                // downscale so the cache stays small
                float scale = Math.Min(1f, Math.Min(maxEdgePixels / (float)srcW, maxEdgePixels / (float)srcH));
                if (scale < 1f)
                {
                    thumb = new RenderTarget2D(device, Math.Max(1, (int)(srcW * scale)), Math.Max(1, (int)(srcH * scale)), false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
                    device.SetRenderTarget(thumb);
                    device.Clear(Color.Black);
                    SpriteBatch batch = Game1.spriteBatch;
                    batch.Begin(SpriteSortMode.Deferred, BlendState.Opaque, SamplerState.LinearClamp, null, RasterizerState.CullNone);
                    try
                    {
                        batch.Draw(full, new Rectangle(0, 0, thumb.Width, thumb.Height), Color.White);
                    }
                    finally
                    {
                        batch.End();
                    }
                }
            }
            catch (Exception ex)
            {
                ModEntry.Diag($"Tilemap snapshot for '{location.NameOrUniqueName}' failed: {ex}");
                thumb?.Dispose();
                full?.Dispose();
                return null;
            }
            finally
            {
                device.SetRenderTargets(previousTargets);
            }

            RenderTarget2D result;
            if (thumb != null)
            {
                full.Dispose();
                result = thumb;
            }
            else
            {
                result = full;
            }
            Cache[key] = new Snapshot(result, location.mapPath.Value);
            stopwatch.Stop();
            ModEntry.Diag($"Rendered tilemap snapshot for '{location.NameOrUniqueName}'{(renderedDetailed ? " (detailed)" : "")}: {srcW / 16}x{srcH / 16} tiles -> {result.Width}x{result.Height}px (~{(long)result.Width * result.Height * 4 / 1024} KB) in {stopwatch.ElapsedMilliseconds} ms.");
            return result;
        }

        /// <summary>Render (or fetch) a thumbnail for a public-API caller, retaining it for the
        /// session so the daily <see cref="Clear"/> never disposes it out from under a consumer that
        /// holds the returned texture. Use this for anything handed across the API boundary; the
        /// internal menu path uses <see cref="GetOrRender(GameLocation)"/> directly.</summary>
        public static Texture2D? GetOrRenderForApi(GameLocation location)
            => Retain(GetOrRender(location));

        /// <inheritdoc cref="GetOrRenderForApi(GameLocation)" />
        public static Texture2D? GetOrRenderForApi(GameLocation location, int maxEdgePixels, bool detailed, bool withCharacters)
            => Retain(GetOrRender(location, maxEdgePixels, detailed, withCharacters));

        private static Texture2D? Retain(Texture2D? texture)
        {
            if (texture is RenderTarget2D target && !target.IsDisposed)
                ApiRetained.Add(target);
            return texture;
        }

        /// <summary>Map tile layers only, rendered at 16 px/tile. Renders through
        /// Game1.spriteBatch: mods that patch xTile layer drawing (e.g. Dynamic
        /// Reflections) draw via Game1.spriteBatch directly, so a private batch would
        /// leave theirs without an active Begin and they throw.</summary>
        private static void RenderTilesOnly(GameLocation location, int srcW, int srcH)
        {
            SpriteBatch batch = Game1.spriteBatch;
            batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, null, RasterizerState.CullNone);
            try
            {
                Game1.mapDisplayDevice.BeginScene(batch);
                var viewport = new xTile.Dimensions.Rectangle(0, 0, srcW, srcH);
                foreach (Layer layer in GetDrawLayers(location))
                    layer.Draw(Game1.mapDisplayDevice, viewport, xTile.Dimensions.Location.Origin, false, 1);
                Game1.mapDisplayDevice.EndScene();
            }
            finally
            {
                batch.End();
            }
        }

        /// <summary>Replay the game's world draw order (background layers, water, floor
        /// decorations, building layers, then GameLocation.draw for buildings, trees,
        /// objects and characters, then the front and always-front layers) at the native
        /// 64 px/tile coordinates entity draw code hardcodes, scaled onto the 16 px/tile
        /// snapshot via a transform matrix. Game1.viewport and Game1.currentLocation are
        /// swapped for the duration because entity draw code reads them; both are restored
        /// before returning.</summary>
        private static void RenderDetailed(GameLocation location, int srcW, int srcH, bool withCharacters)
        {
            SpriteBatch batch = Game1.spriteBatch;
            Matrix matrix = Matrix.CreateScale(0.25f); // 64 px/tile world -> 16 px/tile target
            xTile.Dimensions.Rectangle oldViewport = Game1.viewport;
            GameLocation oldLocation = Game1.currentLocation;
            try
            {
                SuppressCharacterDraws = !withCharacters;
                // assign the backing field directly: the currentLocation property setter
                // fires OnLocationChanged, which would permanently mark every rendered map
                // as visited in the save (breaking PLAYER_VISITED_LOCATION-gated content)
                // and reset weather/event-tracking state
                Game1.game1.instanceGameLocation = location;
                Game1.viewport = new xTile.Dimensions.Rectangle(0, 0, srcW * 4, srcH * 4);
                Game1.mapDisplayDevice.BeginScene(batch);

                foreach (var pair in location.backgroundLayers)
                {
                    batch.Begin(SpriteSortMode.Texture, BlendState.AlphaBlend, SamplerState.LinearClamp, null, RasterizerState.CullNone, null, matrix);
                    pair.Key.Draw(Game1.mapDisplayDevice, Game1.viewport, xTile.Dimensions.Location.Origin, false, 4, -1f);
                    batch.End();
                }

                batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, null, RasterizerState.CullNone, null, matrix);
                location.drawWater(batch);
                batch.End();

                batch.Begin(SpriteSortMode.FrontToBack, BlendState.AlphaBlend, SamplerState.LinearClamp, null, RasterizerState.CullNone, null, matrix);
                location.drawFloorDecorations(batch);
                batch.End();

                batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, null, RasterizerState.CullNone, null, matrix);
                float layerSubSort = 0.1f;
                for (int i = 0; i < location.buildingLayers.Count; i++)
                {
                    float layer = location.buildingLayers.Count > 1 ? (float)i / (location.buildingLayers.Count - 1) : 0f;
                    location.buildingLayers[i].Key.Draw(Game1.mapDisplayDevice, Game1.viewport, xTile.Dimensions.Location.Origin, false, 4, layerSubSort * layer);
                }
                batch.End();

                batch.Begin(SpriteSortMode.FrontToBack, BlendState.AlphaBlend, SamplerState.LinearClamp, null, RasterizerState.CullNone, null, matrix);
                location.draw(batch);
                for (int i = 0; i < location.frontLayers.Count; i++)
                {
                    float layer = location.frontLayers.Count > 1 ? (float)i / (location.frontLayers.Count - 1) : 0f;
                    location.frontLayers[i].Key.Draw(Game1.mapDisplayDevice, Game1.viewport, xTile.Dimensions.Location.Origin, false, 4, 64f + layerSubSort * layer);
                }
                location.drawAboveFrontLayer(batch);
                batch.End();

                foreach (var pair in location.alwaysFrontLayers)
                {
                    batch.Begin(SpriteSortMode.Texture, BlendState.AlphaBlend, SamplerState.LinearClamp, null, RasterizerState.CullNone, null, matrix);
                    pair.Key.Draw(Game1.mapDisplayDevice, Game1.viewport, xTile.Dimensions.Location.Origin, false, 4, -1f);
                    batch.End();
                }

                batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, null, RasterizerState.CullNone, null, matrix);
                location.drawAboveAlwaysFrontLayer(batch);
                batch.End();

                Game1.mapDisplayDevice.EndScene();
            }
            finally
            {
                SuppressCharacterDraws = false;
                Game1.viewport = oldViewport;
                Game1.game1.instanceGameLocation = oldLocation;
            }
        }

        /// <summary>The location's layers in the game's own draw order. Prefers the sorted
        /// per-location lists (which include numbered sub-layers); falls back to id prefixes
        /// for maps whose lists haven't been built.</summary>
        private static IEnumerable<Layer> GetDrawLayers(GameLocation location)
        {
            var groups = new[] { location.backgroundLayers, location.buildingLayers, location.frontLayers, location.alwaysFrontLayers };
            if (groups.Any(g => g is { Count: > 0 }))
            {
                foreach (var group in groups)
                {
                    if (group == null)
                        continue;
                    foreach (var pair in group)
                        yield return pair.Key;
                }
                yield break;
            }

            string[] prefixes = { "Back", "Buildings", "Front", "AlwaysFront" };
            foreach (string prefix in prefixes)
            {
                foreach (Layer layer in location.Map.Layers)
                {
                    if (layer.Id == prefix || (layer.Id.StartsWith(prefix, StringComparison.Ordinal) && prefixes.All(p => p == prefix || !layer.Id.StartsWith(p, StringComparison.Ordinal))))
                        yield return layer;
                }
            }
        }

        /// <summary>Current cache footprint: entry count and approximate texture bytes (RGBA).</summary>
        public static (int Count, long Bytes) GetCacheStats()
        {
            int count = 0;
            long bytes = 0;
            foreach (Snapshot snapshot in Cache.Values)
            {
                if (snapshot.Texture.IsDisposed)
                    continue;
                count++;
                bytes += (long)snapshot.Texture.Width * snapshot.Texture.Height * 4;
            }
            return (count, bytes);
        }

        /// <summary>Drop cached snapshots whose source map was just invalidated (a Content
        /// Patcher edit, a seasonal map swap, a SMAPI reload), so the next menu open
        /// re-renders them instead of showing stale art. Maps with no asset path can't be
        /// matched and wait for the day-ending clear. An API-retained texture (see
        /// <see cref="ApiRetained"/>) is dropped from the live cache but not disposed, so a
        /// consumer still holding it keeps drawing until the session ends.</summary>
        public static void InvalidateByAsset(IReadOnlySet<IAssetName> names)
        {
            if (Cache.Count == 0)
                return;
            var stale = new List<string>();
            foreach ((string key, Snapshot snapshot) in Cache)
            {
                if (snapshot.MapAsset == null)
                    continue;
                foreach (IAssetName name in names)
                {
                    if (name.IsEquivalentTo(snapshot.MapAsset))
                    {
                        stale.Add(key);
                        break;
                    }
                }
            }
            foreach (string key in stale)
            {
                if (Cache.Remove(key, out Snapshot snapshot) && !snapshot.Texture.IsDisposed && !ApiRetained.Contains(snapshot.Texture))
                    snapshot.Texture.Dispose();
            }
            if (stale.Count > 0)
                ModEntry.Diag($"Evicted {stale.Count} cached map snapshot(s) after content invalidation.");
        }

        /// <summary>Drop and dispose the day-to-day cache (called on DayEnding). Textures still held
        /// by an API consumer (see <see cref="ApiRetained"/>) are dropped from the live cache but not
        /// disposed, so the consumer can keep drawing; the next request re-renders fresh art.</summary>
        public static void Clear()
        {
            foreach (Snapshot snapshot in Cache.Values)
            {
                if (!snapshot.Texture.IsDisposed && !ApiRetained.Contains(snapshot.Texture))
                    snapshot.Texture.Dispose();
            }
            Cache.Clear();
        }

        /// <summary>Full teardown for return-to-title: clears the live cache and disposes the
        /// API-retained textures too (the session is over, so no consumer needs them).</summary>
        public static void ClearAll()
        {
            Clear();
            foreach (RenderTarget2D target in ApiRetained)
            {
                if (!target.IsDisposed)
                    target.Dispose();
            }
            ApiRetained.Clear();
        }
    }
}
