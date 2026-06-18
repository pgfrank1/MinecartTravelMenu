using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using StardewValley.GameData.Minecarts;
using StardewValley.TokenizableStrings;
using StardewValley.WorldMaps;

namespace MinecartTravelMenu
{
    /// <summary>A drawable map preview for one minecart destination: a cropped slice of the
    /// world-map art centered on the destination (same composition the game's Map tab uses,
    /// so mod-provided map art resolves automatically), a rendered tilemap snapshot when the
    /// location has no Data/WorldMap entry, or a placeholder.</summary>
    internal sealed class MapPreview : IMapPreview
    {
        private enum Kind { Placeholder, WorldMap, Thumbnail }

        private readonly Kind kind;

        // WorldMap mode: region art layers in draw order (base texture first). All rects are
        // in the region's map-pixel space, already adjusted for 4x pixel zoom by the game.
        private readonly List<MapAreaTexture> layers = new();
        private readonly Rectangle regionBounds;
        private readonly Vector2 markerMapPx;

        // Thumbnail mode: cached offscreen render of the destination's tilemap.
        private readonly Texture2D? thumbnail;
        private readonly Vector2 markerRatio; // destination tile as a 0..1 ratio of the map
        private readonly bool outdoorMap;     // outdoor maps get the time-of-day tint

        // Placeholder mode: no art available, so the body shows the location's name.
        private readonly string? placeholderText;

        internal bool IsWorldMap => kind == Kind.WorldMap;
        internal bool IsThumbnail => kind == Kind.Thumbnail;

        /// <inheritdoc />
        public bool IsPlaceholder => kind == Kind.Placeholder;

        /// <summary>Optional area label drawn over the preview (the world-map scroll text,
        /// or the location's display name for rendered snapshots). Null when it would just
        /// repeat the destination's own title.</summary>
        public string? Subtitle { get; private set; }

        private MapPreview(string? placeholderText = null)
        {
            kind = Kind.Placeholder;
            this.placeholderText = placeholderText;
        }

        private MapPreview(List<MapAreaTexture> layers, Rectangle regionBounds, Vector2 markerMapPx)
        {
            kind = Kind.WorldMap;
            this.layers = layers;
            this.regionBounds = regionBounds;
            this.markerMapPx = markerMapPx;
        }

        private MapPreview(Texture2D thumbnail, Vector2 markerRatio, bool outdoorMap)
        {
            kind = Kind.Thumbnail;
            this.thumbnail = thumbnail;
            this.markerRatio = markerRatio;
            this.outdoorMap = outdoorMap;
        }

        /// <summary>Resolve the best available preview for a destination. Never throws (a public-API
        /// contract): ParseText and getLocationFromName run inside the guard, so a malformed token or
        /// odd location yields a placeholder rather than escaping into the caller (e.g. the menu's
        /// ShowMineCartMenu Harmony prefix).</summary>
        public static MapPreview Resolve(MinecartDestinationData destination)
        {
            try
            {
                string cardLabel = TokenParser.ParseText(destination.DisplayName) ?? destination.TargetLocation;
                string idForLogs = string.IsNullOrEmpty(destination.Id) ? destination.TargetLocation : destination.Id;
                GameLocation? location = Game1.getLocationFromName(destination.TargetLocation);
                if (location == null)
                {
                    ModEntry.Diag($"Preview '{idForLogs}': target location '{destination.TargetLocation}' not found; using placeholder.");
                    return new MapPreview(destination.TargetLocation);
                }
                return ResolveCore(location, destination.TargetTile, cardLabel, idForLogs);
            }
            catch (Exception ex)
            {
                ModEntry.Diag($"Failed to resolve preview for '{destination?.Id ?? destination?.TargetLocation}': {ex}");
                return new MapPreview(destination?.TargetLocation);
            }
        }

        /// <summary>Resolve the best preview for an explicit location and arrival tile, for the
        /// public API (callers that hold a GameLocation rather than a MinecartDestinationData).
        /// Never throws. <paramref name="cardLabel"/> is the title the caller draws beside the
        /// preview; it is used only to drop a region subtitle that would just repeat it, so
        /// pass null to keep every subtitle.</summary>
        public static MapPreview Resolve(GameLocation location, Point arrivalTile, string? cardLabel = null)
        {
            if (location == null)
                return new MapPreview();
            try
            {
                return ResolveCore(location, arrivalTile, cardLabel ?? "", "api:" + location.NameOrUniqueName);
            }
            catch (Exception ex)
            {
                ModEntry.Diag($"Failed to resolve preview: {ex}");
                return new MapPreview();
            }
        }

        /// <summary>Shared resolution for both entry points: rendered snapshot, world-map art
        /// crop, or placeholder, in config-driven order. Never throws.</summary>
        private static MapPreview ResolveCore(GameLocation location, Point arrivalTile, string cardLabel, string idForLogs)
        {
            try
            {
                ModConfig config = ModEntry.Instance.Config;
                if (config.RenderedPreviewsOnly)
                {
                    MapPreview? rendered = TryBuildThumbnailPreview(location, arrivalTile, cardLabel, idForLogs, "rendered-only mode");
                    if (rendered != null)
                        return rendered;
                    // map couldn't be rendered (e.g. too large), so fall back to world-map art
                }

                MapAreaPositionWithContext? position = WorldMapManager.GetPositionData(location, arrivalTile);
                if (position.HasValue)
                {
                    MapPreview? preview = BuildWorldMapPreview(position.Value, cardLabel, idForLogs);
                    if (preview != null)
                        return preview;
                }

                if (!config.RenderedPreviewsOnly && config.LiveMapFallback)
                {
                    MapPreview? rendered = TryBuildThumbnailPreview(location, arrivalTile, cardLabel, idForLogs, "no world-map data");
                    if (rendered != null)
                        return rendered;
                }

                ModEntry.Diag($"Preview '{idForLogs}': no usable world-map data or tilemap snapshot; using placeholder.");
                return new MapPreview(GetLocationDisplayName(location) ?? location.Name);
            }
            catch (Exception ex)
            {
                ModEntry.Diag($"Failed to build map preview for '{idForLogs}': {ex}");
            }
            return new MapPreview(GetLocationDisplayName(location) ?? location.Name);
        }

        /// <summary>The location's translated display name, or null if it has none.</summary>
        private static string? GetLocationDisplayName(GameLocation location)
        {
            try
            {
                string name = location.DisplayName;
                return string.IsNullOrWhiteSpace(name) ? null : name;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>Trim a subtitle and drop it entirely when it would just repeat the
        /// destination card's own title.</summary>
        private static string? NormalizeSubtitle(string? subtitle, string cardLabel)
        {
            if (string.IsNullOrWhiteSpace(subtitle))
                return null;
            subtitle = subtitle.Trim();
            return string.Equals(subtitle, (cardLabel ?? "").Trim(), StringComparison.OrdinalIgnoreCase) ? null : subtitle;
        }

        private static MapPreview? TryBuildThumbnailPreview(GameLocation location, Point arrivalTile, string cardLabel, string idForLogs, string reason)
        {
            Texture2D? thumbnail = MapThumbnailCache.GetOrRender(location);
            if (thumbnail == null)
                return null;
            var layerSize = location.Map.Layers[0].LayerSize;
            var ratio = new Vector2(
                (arrivalTile.X + 0.5f) / Math.Max(1, layerSize.Width),
                (arrivalTile.Y + 0.5f) / Math.Max(1, layerSize.Height));
            ModEntry.DiagVerbose($"Preview '{idForLogs}': {reason}; using live tilemap snapshot of '{location.NameOrUniqueName}'.");
            return new MapPreview(thumbnail, ratio, location.IsOutdoors)
            {
                Subtitle = NormalizeSubtitle(GetLocationDisplayName(location), cardLabel)
            };
        }

        private static MapPreview? BuildWorldMapPreview(MapAreaPositionWithContext position, string cardLabel, string idForLogs)
        {
            MapRegion region = position.Data.Region;
            var layers = new List<MapAreaTexture>();

            MapAreaTexture? baseTexture = region.GetBaseTexture();
            if (baseTexture != null)
                layers.Add(baseTexture);
            foreach (MapArea area in region.GetAreas())
            {
                foreach (MapAreaTexture texture in area.GetTextures())
                {
                    if (texture.Texture != null)
                        layers.Add(texture);
                }
            }
            if (layers.Count == 0)
                return null;

            Rectangle bounds = baseTexture?.MapPixelArea ?? Rectangle.Empty;
            if (bounds.IsEmpty)
            {
                foreach (MapAreaTexture layer in layers)
                    bounds = bounds.IsEmpty ? layer.MapPixelArea : Rectangle.Union(bounds, layer.MapPixelArea);
            }
            if (bounds.Width < 8 || bounds.Height < 8)
                return null;

            Vector2 marker = position.GetMapPixelPosition();
            ModEntry.DiagVerbose($"Preview '{idForLogs}': world map region '{region.Id}', marker at {marker}.");
            return new MapPreview(layers, bounds, marker)
            {
                Subtitle = NormalizeSubtitle(position.GetScrollText(), cardLabel)
            };
        }

        public void Draw(SpriteBatch b, Rectangle target, float alpha)
        {
            if (target.Width < 8 || target.Height < 8)
                return;

            // dark parchment backing (also shows through letterboxing and beyond region edges)
            b.Draw(Game1.staminaRect, target, new Color(45, 35, 25) * alpha);

            switch (kind)
            {
                case Kind.WorldMap:
                    DrawWorldMap(b, target, alpha);
                    break;
                case Kind.Thumbnail:
                    DrawThumbnail(b, target, alpha);
                    break;
                default:
                    DrawPlaceholder(b, target, alpha);
                    break;
            }
        }

        private void DrawWorldMap(SpriteBatch b, Rectangle target, float alpha)
        {
            float zoom = Math.Clamp(ModEntry.Instance.Config.PreviewZoom, 0.25f, 4f);
            int cropW = Math.Max(8, (int)(target.Width / zoom));
            int cropH = Math.Max(8, (int)(target.Height / zoom));

            int cropX = (int)markerMapPx.X - cropW / 2;
            int cropY = (int)markerMapPx.Y - cropH / 2;
            cropX = cropW >= regionBounds.Width
                ? regionBounds.Center.X - cropW / 2
                : Math.Clamp(cropX, regionBounds.X, regionBounds.Right - cropW);
            cropY = cropH >= regionBounds.Height
                ? regionBounds.Center.Y - cropH / 2
                : Math.Clamp(cropY, regionBounds.Y, regionBounds.Bottom - cropH);
            var crop = new Rectangle(cropX, cropY, cropW, cropH);
            float scale = target.Width / (float)cropW;

            foreach (MapAreaTexture layer in layers)
            {
                Rectangle inter = Rectangle.Intersect(crop, layer.MapPixelArea);
                if (inter.Width <= 0 || inter.Height <= 0)
                    continue;

                // map-pixel space -> texture source pixels (typically 1:4)
                float sx = layer.SourceRect.Width / (float)layer.MapPixelArea.Width;
                float sy = layer.SourceRect.Height / (float)layer.MapPixelArea.Height;
                int srcX1 = layer.SourceRect.X + (int)Math.Round((inter.X - layer.MapPixelArea.X) * sx);
                int srcY1 = layer.SourceRect.Y + (int)Math.Round((inter.Y - layer.MapPixelArea.Y) * sy);
                int srcX2 = layer.SourceRect.X + (int)Math.Round((inter.Right - layer.MapPixelArea.X) * sx);
                int srcY2 = layer.SourceRect.Y + (int)Math.Round((inter.Bottom - layer.MapPixelArea.Y) * sy);
                var src = new Rectangle(srcX1, srcY1, Math.Max(1, srcX2 - srcX1), Math.Max(1, srcY2 - srcY1));

                // map-pixel space -> screen, clamped so rounding never bleeds past the cell
                int dstX1 = target.X + (int)Math.Round((inter.X - crop.X) * scale);
                int dstY1 = target.Y + (int)Math.Round((inter.Y - crop.Y) * scale);
                int dstX2 = Math.Min(target.Right, target.X + (int)Math.Round((inter.Right - crop.X) * scale));
                int dstY2 = Math.Min(target.Bottom, target.Y + (int)Math.Round((inter.Bottom - crop.Y) * scale));
                if (dstX2 <= dstX1 || dstY2 <= dstY1)
                    continue;

                b.Draw(layer.Texture, new Rectangle(dstX1, dstY1, dstX2 - dstX1, dstY2 - dstY1), src, Color.White * alpha);
            }

            var marker = new Vector2(
                target.X + (markerMapPx.X - crop.X) * scale,
                target.Y + (markerMapPx.Y - crop.Y) * scale);
            DrawMarker(b, ClampInto(marker, target, 10), alpha);
        }

        private void DrawThumbnail(SpriteBatch b, Rectangle target, float alpha)
        {
            if (thumbnail == null || thumbnail.IsDisposed)
            {
                DrawPlaceholder(b, target, alpha);
                return;
            }

            // 100% letterboxes the whole map into the cell; higher percentages crop a
            // window centered on the arrival spot at fit-scale * zoom
            float zoom = Math.Clamp(ModEntry.Instance.Config.RenderedPreviewZoom, 100, 600) / 100f;
            float fitScale = Math.Min(target.Width / (float)thumbnail.Width, target.Height / (float)thumbnail.Height);
            float scale = fitScale * zoom;

            int viewW = Math.Min(thumbnail.Width, (int)Math.Ceiling(target.Width / scale));
            int viewH = Math.Min(thumbnail.Height, (int)Math.Ceiling(target.Height / scale));
            int viewX = (int)(markerRatio.X * thumbnail.Width) - viewW / 2;
            int viewY = (int)(markerRatio.Y * thumbnail.Height) - viewH / 2;
            viewX = Math.Clamp(viewX, 0, Math.Max(0, thumbnail.Width - viewW));
            viewY = Math.Clamp(viewY, 0, Math.Max(0, thumbnail.Height - viewH));
            var src = new Rectangle(viewX, viewY, viewW, viewH);

            int w = Math.Min(target.Width, Math.Max(1, (int)(viewW * scale)));
            int h = Math.Min(target.Height, Math.Max(1, (int)(viewH * scale)));
            var dst = new Rectangle(target.X + (target.Width - w) / 2, target.Y + (target.Height - h) / 2, w, h);
            Color tint = Color.White;
            if (ModEntry.Instance.Config.TimeOfDayTint)
            {
                Color full = GetTimeOfDayTint();
                // interiors get a softer dim: they're lit, but evenings still read as evening
                tint = outdoorMap ? full : Color.Lerp(Color.White, full, 0.5f);
            }
            b.Draw(thumbnail, dst, src, tint * alpha);

            var marker = new Vector2(
                dst.X + (markerRatio.X * thumbnail.Width - src.X) * scale,
                dst.Y + (markerRatio.Y * thumbnail.Height - src.Y) * scale);
            DrawMarker(b, ClampInto(marker, target, 10), alpha);
        }

        /// <summary>Approximate the game's outdoor ambient as a multiply tint. The lightmap
        /// pass subtracts outdoorLight² from the screen (ReverseSubtract with
        /// SourceBlend = SourceColor), so per channel we multiply by 1 - L². outdoorLight
        /// is near-black in clear daytime (= no tint) and Color.White only in non-gameplay
        /// resets, which vanilla itself treats as "don't draw lighting".</summary>
        private static Color GetTimeOfDayTint()
        {
            Color darkness = Game1.outdoorLight;
            if (darkness == Color.White)
                return Color.White;
            static int Channel(byte b)
            {
                float f = b / 255f;
                return (int)((1f - f * f) * 255f);
            }
            return new Color(Channel(darkness.R), Channel(darkness.G), Channel(darkness.B));
        }

        private void DrawPlaceholder(SpriteBatch b, Rectangle target, float alpha)
        {
            string text = string.IsNullOrWhiteSpace(placeholderText)
                ? "?"
                : Game1.parseText(placeholderText, Game1.smallFont, Math.Max(32, target.Width - 16));
            Vector2 size = Game1.smallFont.MeasureString(text);
            if (text == "?" || size.Y > target.Height - 8)
            {
                Vector2 markSize = Game1.dialogueFont.MeasureString("?");
                b.DrawString(Game1.dialogueFont, "?",
                    new Vector2(target.X + (target.Width - markSize.X) / 2f, target.Y + (target.Height - markSize.Y) / 2f),
                    Color.Wheat * (0.75f * alpha));
                return;
            }
            Utility.drawTextWithShadow(b, text, Game1.smallFont,
                new Vector2(target.X + (target.Width - size.X) / 2f, target.Y + (target.Height - size.Y) / 2f),
                Color.Wheat * (0.9f * alpha));
        }

        /// <summary>The vanilla bouncing pointer arrow (same sprite the game uses for quest
        /// indicators), rotated to point down at the destination.</summary>
        private static void DrawMarker(SpriteBatch b, Vector2 point, float alpha)
        {
            float bob = (float)(2.0 + 2.0 * Math.Sin(Game1.currentGameTime.TotalGameTime.TotalMilliseconds / 250.0));
            // the sprite points up; rotate a half-turn so it points down at the destination
            b.Draw(Game1.mouseCursors,
                new Vector2(point.X, point.Y - 10f - bob),
                new Rectangle(412, 495, 5, 4),
                Color.White * alpha,
                MathF.PI,
                new Vector2(2.5f, 2f),
                4f,
                SpriteEffects.None,
                1f);
        }

        private static Vector2 ClampInto(Vector2 point, Rectangle area, int inset)
        {
            return new Vector2(
                Math.Clamp(point.X, area.X + inset, area.Right - inset),
                Math.Clamp(point.Y, area.Y + inset, area.Bottom - inset));
        }
    }
}
