using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using StardewValley.Menus;

namespace MinecartTravelMenu
{
    /// <summary>Draws the individual elements of a destination card (background, label, preview,
    /// price, "you are here", favorite star) into caller-supplied rectangles. The grid menu and the
    /// public-API <see cref="IDestinationCard"/> both render through this, so the look never
    /// diverges. Every method only blits textures/text, so it is safe inside an active
    /// SpriteBatch.</summary>
    internal static class DestinationCardRenderer
    {
        /// <summary>The parchment cell box, with hover (wheat) and dim tints.</summary>
        public static void DrawBackground(SpriteBatch b, Rectangle area, bool hovered, bool dim, float alpha = 1f)
        {
            IClickableMenu.drawTextureBox(b, Game1.mouseCursors, new Rectangle(384, 396, 15, 15),
                area.X, area.Y, area.Width, area.Height,
                (hovered ? Color.Wheat : Color.White) * (dim ? 0.6f : 1f) * alpha, 4f, false);
        }

        /// <summary>Wrap then draw the destination label, centered in area. For callers that don't
        /// precompute the wrap (e.g. the card API, whose width isn't known until draw); the grid menu
        /// precomputes at layout time and uses <see cref="DrawWrappedLabel"/> instead.</summary>
        public static void DrawLabel(SpriteBatch b, string label, Rectangle area, float alpha = 1f)
            => DrawWrappedLabel(b, WrapLabel(label ?? "", area.Width - 24), area, alpha);

        /// <summary>Draw an already-wrapped label centered in area, with no further wrapping.</summary>
        public static void DrawWrappedLabel(SpriteBatch b, string wrapped, Rectangle area, float alpha = 1f)
        {
            Vector2 size = Game1.smallFont.MeasureString(wrapped);
            Utility.drawTextWithShadow(b, wrapped, Game1.smallFont,
                new Vector2(area.X + (area.Width - size.X) / 2f, area.Y + (area.Height - size.Y) / 2f),
                Game1.textColor * alpha);
        }

        /// <summary>Wrap to at most two lines, truncating the second with an ellipsis. Mirrors the
        /// grid menu's own label fitting so both look identical.</summary>
        public static string WrapLabel(string label, int maxWidth) => WrapLabel(label, maxWidth, out _);

        /// <summary>As <see cref="WrapLabel(string,int)"/>, also reporting whether the label had to be
        /// truncated (so callers can decide to show a hover tooltip with the full text).</summary>
        public static string WrapLabel(string label, int maxWidth, out bool truncated)
        {
            maxWidth = Math.Max(8, maxWidth);
            string wrapped = Game1.parseText(label, Game1.smallFont, maxWidth);
            string[] lines = wrapped.Split('\n');
            truncated = lines.Length > 2;
            if (!truncated)
                return wrapped;
            string second = lines[1];
            while (second.Length > 1 && Game1.smallFont.MeasureString(second + "...").X > maxWidth)
                second = second[..^1];
            return lines[0] + "\n" + second + "...";
        }

        /// <summary>The map preview into area, with the region subtitle strip when present and wanted.</summary>
        public static void DrawPreview(SpriteBatch b, MapPreview preview, Rectangle area, bool showSubtitle, float alpha = 1f)
        {
            preview.Draw(b, area, alpha);
            if (showSubtitle && !string.IsNullOrEmpty(preview.Subtitle))
                DrawSubtitle(b, preview.Subtitle!, area, alpha);
        }

        /// <summary>Area label strip across the top of the preview (e.g. the world-map region name).</summary>
        public static void DrawSubtitle(SpriteBatch b, string subtitle, Rectangle area, float alpha = 1f)
        {
            const float scale = 0.8f;
            string text = subtitle;
            int maxWidth = area.Width - 16;
            while (text.Length > 1 && Game1.smallFont.MeasureString(text + "...").X * scale > maxWidth)
                text = text[..^1];
            if (text.Length < subtitle.Length)
                text += "...";
            Vector2 size = Game1.smallFont.MeasureString(text) * scale;
            var strip = new Rectangle(area.X, area.Y, area.Width, (int)size.Y + 6);
            b.Draw(Game1.staminaRect, strip, Color.Black * (0.35f * alpha));
            Utility.drawTextWithShadow(b, text, Game1.smallFont,
                new Vector2(area.X + (area.Width - size.X) / 2f, strip.Y + 3),
                new Color(255, 235, 190) * alpha, scale);
        }

        /// <summary>The ticket price, as a bottom overlay strip (overlay=true, over a preview) or
        /// plain text (overlay=false, e.g. on a preview-less card).</summary>
        public static void DrawPrice(SpriteBatch b, int price, Rectangle area, bool unaffordable, bool overlay, float alpha = 1f)
        {
            string text = Utility.getNumberWithCommas(price) + "g";
            Vector2 size = Game1.smallFont.MeasureString(text);
            if (overlay)
            {
                var strip = new Rectangle(area.X, area.Bottom - (int)size.Y - 6, area.Width, (int)size.Y + 6);
                b.Draw(Game1.staminaRect, strip, Color.Black * 0.45f * alpha);
                Utility.drawTextWithShadow(b, text, Game1.smallFont,
                    new Vector2(area.X + (area.Width - size.X) / 2f, strip.Y + 3),
                    (unaffordable ? new Color(255, 120, 100) : new Color(255, 222, 96)) * alpha);
            }
            else
            {
                Utility.drawTextWithShadow(b, text, Game1.smallFont,
                    new Vector2(area.X + (area.Width - size.X) / 2f, area.Y),
                    (unaffordable ? Color.Red : new Color(150, 100, 0)) * alpha);
            }
        }

        /// <summary>The "you are here" badge across the middle of area. Drawn opaque by default so
        /// it stays readable on a dimmed card.</summary>
        public static void DrawYouAreHere(SpriteBatch b, Rectangle area, float alpha = 1f)
        {
            string text = ModEntry.T("menu.youAreHere");
            Vector2 size = Game1.smallFont.MeasureString(text);
            var strip = new Rectangle(area.X, area.Y + (area.Height - (int)size.Y - 8) / 2, area.Width, (int)size.Y + 8);
            b.Draw(Game1.staminaRect, strip, Color.Black * 0.5f * alpha);
            Utility.drawTextWithShadow(b, text, Game1.smallFont,
                new Vector2(area.X + (area.Width - size.X) / 2f, strip.Y + 4),
                Color.Wheat * alpha);
        }

        /// <summary>The favorite star (vanilla Starfruit sprite), scaled to fill area's width.</summary>
        public static void DrawFavoriteStar(SpriteBatch b, Rectangle area, float alpha = 1f)
        {
            var (texture, source) = FavoriteStarSprite();
            float scale = area.Width / 16f;
            b.Draw(texture, new Vector2(area.X, area.Y), source, Color.White * alpha, 0f, Vector2.Zero, scale, SpriteEffects.None, 1f);
        }

        /// <summary>The sprite (texture + source rect) the favorite star uses, for declarative UIs
        /// that bind sprites rather than draw directly.</summary>
        public static (Texture2D Texture, Rectangle Source) FavoriteStarSprite()
            => (Game1.objectSpriteSheet, Game1.getSourceRectForStandardTileSheet(Game1.objectSpriteSheet, 268, 16, 16));
    }
}
