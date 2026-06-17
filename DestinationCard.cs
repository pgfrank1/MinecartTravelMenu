using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using StardewValley.GameData.Minecarts;
using StardewValley.TokenizableStrings;

namespace MinecartTravelMenu
{
    /// <inheritdoc cref="IDestinationCard" />
    internal sealed class DestinationCard : IDestinationCard
    {
        private const int DefaultLabelHeight = 64;

        private readonly string networkId;
        private readonly MinecartDestinationData data;
        private readonly MapPreview preview;

        public DestinationCard(string networkId, MinecartDestinationData data, MapPreview preview)
        {
            this.networkId = networkId;
            this.data = data;
            this.preview = preview;
        }

        public string Label => TokenParser.ParseText(this.data.DisplayName) ?? this.data.TargetLocation;
        public string? Subtitle => this.preview.Subtitle;
        public int Price => this.data.Price;
        public bool IsFavorite => this.networkId != null && !string.IsNullOrEmpty(this.data.Id) && TravelDataStore.IsFavorite(this.networkId, this.data.Id);
        public IMapPreview Preview => this.preview;

        public void DrawBackground(SpriteBatch spriteBatch, Rectangle area, bool hovered = false, float alpha = 1f)
            => DestinationCardRenderer.DrawBackground(spriteBatch, area, hovered, dim: false, alpha);

        public void DrawLabel(SpriteBatch spriteBatch, Rectangle area, float alpha = 1f)
            => DestinationCardRenderer.DrawLabel(spriteBatch, this.Label, area, alpha);

        public void DrawPreview(SpriteBatch spriteBatch, Rectangle area, float alpha = 1f)
            => DestinationCardRenderer.DrawPreview(spriteBatch, this.preview, area, showSubtitle: true, alpha);

        public void DrawPrice(SpriteBatch spriteBatch, Rectangle area, bool unaffordable = false, float alpha = 1f)
            => DestinationCardRenderer.DrawPrice(spriteBatch, this.data.Price, area, unaffordable, overlay: true, alpha);

        public void DrawYouAreHere(SpriteBatch spriteBatch, Rectangle area, float alpha = 1f)
            => DestinationCardRenderer.DrawYouAreHere(spriteBatch, area, alpha);

        public void DrawFavoriteStar(SpriteBatch spriteBatch, Rectangle area, float alpha = 1f)
            => DestinationCardRenderer.DrawFavoriteStar(spriteBatch, area, alpha);

        /// <summary>MTM's standard tile composition: background, label band, preview, price overlay,
        /// favorite star. Modders wanting a different layout call the per-element methods instead.</summary>
        public void Draw(SpriteBatch spriteBatch, Rectangle bounds, bool hovered = false, float alpha = 1f)
        {
            this.DrawBackground(spriteBatch, bounds, hovered, alpha);
            this.DrawLabel(spriteBatch, new Rectangle(bounds.X, bounds.Y + 8, bounds.Width, DefaultLabelHeight), alpha);

            var previewArea = new Rectangle(bounds.X + 12, bounds.Y + 8 + DefaultLabelHeight, bounds.Width - 24, Math.Max(8, bounds.Height - DefaultLabelHeight - 24));
            this.DrawPreview(spriteBatch, previewArea, alpha);
            if (this.data.Price > 0)
            {
                bool unaffordable = Game1.player != null && Game1.player.Money < this.data.Price;
                this.DrawPrice(spriteBatch, previewArea, unaffordable, alpha);
            }
            if (this.IsFavorite)
                this.DrawFavoriteStar(spriteBatch, new Rectangle(bounds.Right - 40, bounds.Y + 8, 32, 32), alpha);
        }
    }
}
