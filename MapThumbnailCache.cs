using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using xTile.Layers;

namespace MinecartTravelMenu
{
    /// <summary>Renders a location's tilemap to a small cached texture, for destinations
    /// that have no Data/WorldMap entry. Tiles only — buildings, trees and objects aren't
    /// map tiles, so the snapshot shows the bare terrain layout.</summary>
    internal static class MapThumbnailCache
    {
        private static readonly Dictionary<string, RenderTarget2D> Cache = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Skip maps whose full-size render wouldn't fit a conservative GPU render
        /// target (16 px/tile, so 256x256 tiles). Such maps fall back to the placeholder.</summary>
        private const int MaxSourcePixels = 4096;

        /// <summary>Longest edge of the cached downscaled thumbnail. Sized with headroom
        /// for the rendered-preview zoom (up to 600%) so crops stay reasonably sharp.</summary>
        private const int MaxThumbPixels = 1024;

        public static Texture2D? GetOrRender(GameLocation location)
        {
            var map = location?.Map;
            if (location == null || map == null || map.Layers.Count == 0)
                return null;

            string key = location.NameOrUniqueName + "|" + Game1.currentSeason;
            if (Cache.TryGetValue(key, out RenderTarget2D? cached))
            {
                if (!cached.IsDisposed)
                    return cached;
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
            try
            {
                map.LoadTileSheets(Game1.mapDisplayDevice);

                full = new RenderTarget2D(device, srcW, srcH, false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
                device.SetRenderTarget(full);
                device.Clear(Color.Black);

                // render through Game1.spriteBatch: mods that patch xTile layer drawing
                // (e.g. Dynamic Reflections) draw via Game1.spriteBatch directly, so a
                // private batch leaves theirs without an active Begin and they throw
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

                float scale = Math.Min(1f, Math.Min(MaxThumbPixels / (float)srcW, MaxThumbPixels / (float)srcH));
                if (scale < 1f)
                {
                    thumb = new RenderTarget2D(device, Math.Max(1, (int)(srcW * scale)), Math.Max(1, (int)(srcH * scale)), false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
                    device.SetRenderTarget(thumb);
                    device.Clear(Color.Black);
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
            Cache[key] = result;
            stopwatch.Stop();
            ModEntry.Diag($"Rendered tilemap snapshot for '{location.NameOrUniqueName}': {srcW / 16}x{srcH / 16} tiles -> {result.Width}x{result.Height}px (~{(long)result.Width * result.Height * 4 / 1024} KB) in {stopwatch.ElapsedMilliseconds} ms.");
            return result;
        }

        /// <summary>Current cache footprint: entry count and approximate texture bytes (RGBA).</summary>
        public static (int Count, long Bytes) GetCacheStats()
        {
            int count = 0;
            long bytes = 0;
            foreach (RenderTarget2D target in Cache.Values)
            {
                if (target.IsDisposed)
                    continue;
                count++;
                bytes += (long)target.Width * target.Height * 4;
            }
            return (count, bytes);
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

        public static void Clear()
        {
            foreach (RenderTarget2D target in Cache.Values)
            {
                if (!target.IsDisposed)
                    target.Dispose();
            }
            Cache.Clear();
        }
    }
}
