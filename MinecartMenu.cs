using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StardewModdingAPI;
using StardewModdingAPI.Utilities;
using StardewValley;
using StardewValley.BellsAndWhistles;
using StardewValley.GameData.Minecarts;
using StardewValley.Menus;
using StardewValley.TokenizableStrings;

namespace MinecartTravelMenu
{
    /// <summary>Grid replacement for the vanilla minecart destination dialogue: up to 4
    /// columns x 5 rows of destination cards (name + map preview + price), paged with
    /// arrows / Left-Right keys / controller bumpers, fully snap-navigable.</summary>
    public class MinecartMenu : IClickableMenu
    {
        private const int MaxColumns = 4;
        private const int AbsoluteMaxRows = 5;
        private const int CellGap = 16;
        private const int BoxPad = 36;
        private const int FooterHeight = 72;
        private const int PrevButtonId = 800;
        private const int NextButtonId = 801;

        private readonly GameLocation location;
        private readonly MinecartNetworkData network;
        private readonly string networkId;
        private readonly string title;
        private readonly List<Entry> entries = new();

        private int page;
        private int pageCount = 1;
        private int pageSize = 1;
        private int columns = 1;
        private int rowsPerPage = 1;
        private int cellWidth;
        private int cellHeight;
        private int labelHeight;
        private int previewHeight;
        private string hoverText = "";
        private int hoveredIndex = -1; // index within the current page

        // public fields so IClickableMenu.populateClickableComponentList picks them up
        public List<ClickableComponent> cells = new();
        public ClickableTextureComponent? prevButton;
        public ClickableTextureComponent? nextButton;

        private sealed class Entry
        {
            public MinecartDestinationData Data = null!;
            public string Label = "";
            public MapPreview? Preview;
            public string WrappedLabel = "";
            public bool Truncated;
            public bool IsCurrent;
        }

        /// <summary>The id of the specific stop the player is boarding from, or null.
        /// The tile action's exclude hint is authoritative when it matches a destination
        /// (vanilla carts); otherwise the nearest stop targeting the current location
        /// within a small radius (covers carts that pass no exclude-id, and keeps other
        /// stops in the same location selectable so you can ride between them).</summary>
        private static string? FindCurrentStopId(List<MinecartDestinationData> destinations, GameLocation location, string? excludeDestinationId)
        {
            if (excludeDestinationId != null)
            {
                foreach (MinecartDestinationData destination in destinations)
                {
                    if (string.Equals(destination.Id, excludeDestinationId, StringComparison.OrdinalIgnoreCase))
                    {
                        ModEntry.DiagVerbose($"Current stop: '{destination.Id}' (matched the tile action's exclude hint).");
                        return destination.Id;
                    }
                }
            }

            const int maxTileDistance = 15; // must be plausibly standing at the cart
            string? bestId = null;
            int bestDistance = int.MaxValue;
            Point playerTile = Game1.player.TilePoint;
            foreach (MinecartDestinationData destination in destinations)
            {
                if (!string.Equals(destination.TargetLocation, location.Name, StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(destination.TargetLocation, location.NameOrUniqueName, StringComparison.OrdinalIgnoreCase))
                    continue;
                int distance = Math.Abs(destination.TargetTile.X - playerTile.X) + Math.Abs(destination.TargetTile.Y - playerTile.Y);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    bestId = destination.Id;
                }
            }
            if (bestId != null && bestDistance <= maxTileDistance)
            {
                ModEntry.DiagVerbose($"Current stop: '{bestId}' (nearest stop targeting this location, {bestDistance} tile(s) from the player).");
                return bestId;
            }
            ModEntry.DiagVerbose(bestId == null
                ? "Current stop: none (no destination targets this location)."
                : $"Current stop: none (nearest candidate '{bestId}' is {bestDistance} tile(s) away, beyond the {maxTileDistance}-tile radius).");
            return null;
        }

        /// <summary>Open the grid menu if this network would show a destination list in
        /// vanilla. Returns false (caller should run vanilla) for every edge case (mounted
        /// player, unknown network, locked network, no valid destinations) so vanilla's own
        /// warnings and messages stay intact.</summary>
        public static bool TryOpen(GameLocation location, string networkId, string? excludeDestinationId)
        {
            ModConfig config = ModEntry.Instance.Config;
            if (!config.Enabled)
                return false;
            if (Game1.player.mount != null)
                return false;

            Dictionary<string, MinecartNetworkData> networks = DataLoader.Minecarts(Game1.content);
            if (networkId == null || !networks.TryGetValue(networkId, out MinecartNetworkData? network) || network == null)
                return false;
            if (!GameStateQuery.CheckConditions(network.UnlockCondition, location))
                return false;
            if (network.Destinations == null || network.Destinations.Count == 0)
                return false;

            // same filtering as GameLocation.ShowMineCartMenu
            var valid = new List<MinecartDestinationData>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (MinecartDestinationData destination in network.Destinations)
            {
                if (string.IsNullOrWhiteSpace(destination?.Id) || string.IsNullOrWhiteSpace(destination.TargetLocation))
                    continue;
                if (!config.ShowCurrentDestination && excludeDestinationId != null
                    && string.Equals(destination.Id, excludeDestinationId, StringComparison.OrdinalIgnoreCase))
                    continue; // feature off = vanilla-exact behavior (exclude hint only)
                if (!GameStateQuery.CheckConditions(destination.Condition, location))
                    continue;
                if (!seen.Add(destination.Id))
                    continue;
                valid.Add(destination);
            }
            if (valid.Count == 0)
                return false;

            ModEntry.Diag($"Opening minecart grid menu: network '{networkId}', {valid.Count} destination(s).");
            Game1.activeClickableMenu = new MinecartMenu(location, networkId, network, valid, excludeDestinationId);
            return true;
        }

        private MinecartMenu(GameLocation location, string networkId, MinecartNetworkData network, List<MinecartDestinationData> destinations, string? excludeDestinationId)
        {
            this.location = location;
            this.networkId = networkId;
            this.network = network;
            title = TokenParser.ParseText(network.ChooseDestinationMessage)
                    ?? Game1.content.LoadString("Strings\\Locations:MineCart_ChooseDestination");

            bool previews = ModEntry.Instance.Config.ShowMapPreviews;
            string? currentStopId = ModEntry.Instance.Config.ShowCurrentDestination
                ? FindCurrentStopId(destinations, location, excludeDestinationId)
                : null;
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            foreach (MinecartDestinationData destination in destinations)
            {
                entries.Add(new Entry
                {
                    Data = destination,
                    Label = TokenParser.ParseText(destination.DisplayName) ?? destination.TargetLocation,
                    Preview = previews ? MapPreview.Resolve(destination) : null,
                    IsCurrent = currentStopId != null && string.Equals(destination.Id, currentStopId, StringComparison.OrdinalIgnoreCase)
                });
            }
            stopwatch.Stop();
            if (previews)
            {
                int worldMap = 0, rendered = 0, placeholder = 0;
                foreach (Entry entry in entries)
                {
                    if (entry.Preview == null)
                        continue;
                    if (entry.Preview.IsWorldMap) worldMap++;
                    else if (entry.Preview.IsThumbnail) rendered++;
                    else placeholder++;
                }
                var (cacheCount, cacheBytes) = MapThumbnailCache.GetCacheStats();
                ModEntry.Diag($"Built {entries.Count} destination previews in {stopwatch.ElapsedMilliseconds} ms ({worldMap} world-map, {rendered} rendered, {placeholder} placeholder); snapshot cache: {cacheCount} map(s), ~{cacheBytes / 1024.0 / 1024.0:F1} MB.");
            }

            Game1.player.Halt();
            RecalculateLayout();
        }

        /*********
        ** Layout
        *********/

        private void RecalculateLayout()
        {
            ModConfig config = ModEntry.Instance.Config;
            int uiW = Game1.uiViewport.Width;
            int uiH = Game1.uiViewport.Height;

            columns = Math.Clamp(entries.Count, 1, MaxColumns);

            // cell size scales down with the window so the menu always fits
            int availW = uiW - 96;
            cellWidth = Math.Min(264, (availW - 2 * BoxPad - (columns - 1) * CellGap) / columns);
            cellWidth = Math.Max(cellWidth, 148);
            labelHeight = 64;
            previewHeight = config.ShowMapPreviews ? Math.Max(64, cellWidth * 3 / 5) : 0;
            int priceStrip = !config.ShowMapPreviews && config.ShowPrices ? 28 : 0;
            cellHeight = 8 + labelHeight + previewHeight + priceStrip + 8;

            int availH = uiH - 96 - 32; // leave room for the floating scroll title
            int maxRows = (availH - 2 * BoxPad - FooterHeight + CellGap) / (cellHeight + CellGap);
            int configCap = config.MaxRowsPerPage <= 0 ? AbsoluteMaxRows : Math.Clamp(config.MaxRowsPerPage, 1, AbsoluteMaxRows);
            maxRows = Math.Clamp(Math.Min(maxRows, configCap), 1, AbsoluteMaxRows);

            int rowsNeeded = (entries.Count + columns - 1) / columns;
            rowsPerPage = Math.Min(rowsNeeded, maxRows);
            pageSize = columns * rowsPerPage;
            pageCount = (entries.Count + pageSize - 1) / pageSize;
            page = Math.Clamp(page, 0, pageCount - 1);
            bool paged = pageCount > 1;

            width = 2 * BoxPad + columns * cellWidth + (columns - 1) * CellGap;
            height = 2 * BoxPad + rowsPerPage * cellHeight + (rowsPerPage - 1) * CellGap + (paged ? FooterHeight : 0);
            Vector2 topLeft = Utility.getTopLeftPositionForCenteringOnScreen(width, height);
            xPositionOnScreen = (int)topLeft.X;
            yPositionOnScreen = Math.Max((int)topLeft.Y + 24, 72);

            foreach (Entry entry in entries)
                WrapLabel(entry);

            initializeUpperRightCloseButton();
            BuildPageComponents();
        }

        private void WrapLabel(Entry entry)
        {
            int maxW = cellWidth - 24;
            string wrapped = Game1.parseText(entry.Label, Game1.smallFont, maxW);
            string[] lines = wrapped.Split('\n');
            entry.Truncated = lines.Length > 2;
            if (entry.Truncated)
            {
                string second = lines[1];
                while (second.Length > 1 && Game1.smallFont.MeasureString(second + "...").X > maxW)
                    second = second[..^1];
                wrapped = lines[0] + "\n" + second + "...";
            }
            entry.WrappedLabel = wrapped;
        }

        private void BuildPageComponents()
        {
            cells.Clear();
            int start = page * pageSize;
            int countOnPage = Math.Min(pageSize, entries.Count - start);
            bool paged = pageCount > 1;

            for (int i = 0; i < countOnPage; i++)
            {
                int row = i / columns;
                int col = i % columns;
                var bounds = new Rectangle(
                    xPositionOnScreen + BoxPad + col * (cellWidth + CellGap),
                    yPositionOnScreen + BoxPad + row * (cellHeight + CellGap),
                    cellWidth, cellHeight);
                bool lastRow = i + columns >= countOnPage;
                cells.Add(new ClickableComponent(bounds, (start + i).ToString())
                {
                    myID = i,
                    leftNeighborID = col > 0 ? i - 1 : ClickableComponent.SNAP_AUTOMATIC,
                    rightNeighborID = col < columns - 1 && i + 1 < countOnPage ? i + 1 : ClickableComponent.SNAP_AUTOMATIC,
                    upNeighborID = row > 0 ? i - columns : ClickableComponent.SNAP_AUTOMATIC,
                    downNeighborID = !lastRow
                        ? i + columns
                        : (paged ? (col < columns / 2 ? PrevButtonId : NextButtonId) : ClickableComponent.SNAP_AUTOMATIC)
                });
            }

            if (paged)
            {
                int footerY = yPositionOnScreen + height - BoxPad - 48;
                prevButton = new ClickableTextureComponent(
                    new Rectangle(xPositionOnScreen + BoxPad, footerY, 48, 44),
                    Game1.mouseCursors, new Rectangle(352, 495, 12, 11), 4f)
                {
                    myID = PrevButtonId,
                    rightNeighborID = NextButtonId,
                    upNeighborID = ClickableComponent.SNAP_AUTOMATIC,
                    hoverText = Game1.content.LoadString("Strings\\UI:PreviousPage")
                };
                nextButton = new ClickableTextureComponent(
                    new Rectangle(xPositionOnScreen + width - BoxPad - 48, footerY, 48, 44),
                    Game1.mouseCursors, new Rectangle(365, 495, 12, 11), 4f)
                {
                    myID = NextButtonId,
                    leftNeighborID = PrevButtonId,
                    upNeighborID = ClickableComponent.SNAP_AUTOMATIC,
                    hoverText = Game1.content.LoadString("Strings\\UI:NextPage")
                };
            }
            else
            {
                prevButton = null;
                nextButton = null;
            }

            populateClickableComponentList();
            if (Game1.options.SnappyMenus)
            {
                int keepId = currentlySnappedComponent?.myID ?? 0;
                bool keepArrow = keepId is PrevButtonId or NextButtonId;
                currentlySnappedComponent = getComponentWithID(keepArrow ? keepId : 0) ?? getComponentWithID(0);
                snapCursorToCurrentSnappedComponent();
            }
        }

        public override void gameWindowSizeChanged(Rectangle oldBounds, Rectangle newBounds)
        {
            base.gameWindowSizeChanged(oldBounds, newBounds);
            RecalculateLayout();
        }

        public override void snapToDefaultClickableComponent()
        {
            currentlySnappedComponent = getComponentWithID(0);
            snapCursorToCurrentSnappedComponent();
        }

        /*********
        ** Input
        *********/

        private void ChangePage(int delta)
        {
            if (pageCount <= 1)
                return;
            page = ((page + delta) % pageCount + pageCount) % pageCount; // wrap around
            Game1.playSound("shwip");
            BuildPageComponents();
            hoveredIndex = -1;
            performHoverAction(Game1.getMouseX(), Game1.getMouseY());
        }

        public override void receiveLeftClick(int x, int y, bool playSound = true)
        {
            base.receiveLeftClick(x, y, playSound); // handles the upper-right close button
            if (Game1.activeClickableMenu != this)
                return;
            if (prevButton?.containsPoint(x, y) == true)
            {
                ChangePage(-1);
                return;
            }
            if (nextButton?.containsPoint(x, y) == true)
            {
                ChangePage(1);
                return;
            }
            foreach (ClickableComponent cell in cells)
            {
                if (cell.containsPoint(x, y))
                {
                    Entry entry = entries[int.Parse(cell.name)];
                    if (entry.IsCurrent)
                    {
                        Game1.playSound("cancel"); // you're already here
                        return;
                    }
                    SelectEntry(entry);
                    return;
                }
            }
        }

        public override void receiveKeyPress(Keys key)
        {
            // in snappy gamepad mode the dpad/stick arrive as arrow keys for cursor
            // navigation, so don't hijack those; bumpers handle paging there instead
            if (Game1.options.snappyMenus && Game1.options.gamepadControls)
            {
                base.receiveKeyPress(key);
                return;
            }
            SButton button = key.ToSButton();
            if (MatchesPageKey(ModEntry.Instance.Config.NextPageKeys, button))
            {
                ChangePage(1);
                return;
            }
            if (MatchesPageKey(ModEntry.Instance.Config.PreviousPageKeys, button))
            {
                ChangePage(-1);
                return;
            }
            base.receiveKeyPress(key);
        }

        public override void receiveGamePadButton(Buttons button)
        {
            SButton sButton = button.ToSButton();
            if (MatchesPageKey(ModEntry.Instance.Config.NextPageKeys, sButton))
            {
                ChangePage(1);
                return;
            }
            if (MatchesPageKey(ModEntry.Instance.Config.PreviousPageKeys, sButton))
            {
                ChangePage(-1);
                return;
            }
            base.receiveGamePadButton(button);
        }

        public override void receiveScrollWheelAction(int direction)
        {
            ChangePage(direction > 0 ? -1 : 1);
        }

        private static bool MatchesPageKey(KeybindList list, SButton button)
        {
            foreach (Keybind keybind in list.Keybinds)
            {
                if (keybind.Buttons.Length == 1 && keybind.Buttons[0] == button)
                    return true;
            }
            return false;
        }

        public override void performHoverAction(int x, int y)
        {
            base.performHoverAction(x, y);
            hoverText = "";
            hoveredIndex = -1;
            prevButton?.tryHover(x, y, 0.2f);
            nextButton?.tryHover(x, y, 0.2f);
            if (prevButton?.containsPoint(x, y) == true)
            {
                hoverText = prevButton.hoverText;
                return;
            }
            if (nextButton?.containsPoint(x, y) == true)
            {
                hoverText = nextButton.hoverText;
                return;
            }
            for (int i = 0; i < cells.Count; i++)
            {
                if (!cells[i].containsPoint(x, y))
                    continue;
                hoveredIndex = i;
                Entry entry = entries[int.Parse(cells[i].name)];
                if (entry.IsCurrent)
                    hoverText = entry.Truncated ? entry.Label + "\n" + ModEntry.T("menu.youAreHere") : ModEntry.T("menu.youAreHere");
                else if (entry.Truncated)
                    hoverText = entry.Label;
                break;
            }
        }

        /*********
        ** Selection (mirrors GameLocation.ShowMineCartMenu's response handler)
        *********/

        private void SelectEntry(Entry entry)
        {
            MinecartDestinationData destination = entry.Data;
            GameLocation here = location;
            MinecartNetworkData net = network;

            Game1.playSound("smallSelect");
            exitThisMenu(playSound: false);

            int price = destination.Price;
            if (price < 1)
            {
                here.MinecartWarp(destination);
                return;
            }

            string priceText = Utility.getNumberWithCommas(price);
            string? rawMessage = destination.BuyTicketMessage ?? net.BuyTicketMessage;
            // (vanilla formats net.BuyTicketMessage even when the destination override was
            // picked, an upstream slip; we format the message we actually display)
            string question = rawMessage != null
                ? string.Format(TokenParser.ParseText(rawMessage), priceText)
                : Game1.content.LoadString("Strings\\Locations:BuyTicket", priceText);
            here.createQuestionDialogue(question, here.createYesNoResponses(), delegate(Farmer who, string answer)
            {
                if (answer != "Yes")
                    return;
                if (who.Money >= price)
                {
                    who.Money -= price;
                    here.MinecartWarp(destination);
                }
                else
                {
                    Game1.drawObjectDialogue(Game1.content.LoadString("Strings\\UI:NotEnoughMoney1"));
                }
            });
        }

        /*********
        ** Draw
        *********/

        public override void draw(SpriteBatch b)
        {
            ModConfig config = ModEntry.Instance.Config;
            if (!Game1.options.showClearBackgrounds)
                b.Draw(Game1.fadeToBlackRect, new Rectangle(0, 0, Game1.uiViewport.Width, Game1.uiViewport.Height), Color.Black * 0.5f);

            IClickableMenu.drawTextureBox(b, Game1.menuTexture, new Rectangle(0, 256, 60, 60), xPositionOnScreen, yPositionOnScreen, width, height, Color.White, 1f, true);
            SpriteText.drawStringWithScrollCenteredAt(b, title, xPositionOnScreen + width / 2, Math.Max(yPositionOnScreen - 56, 8));

            int start = page * pageSize;
            for (int i = 0; i < cells.Count; i++)
            {
                ClickableComponent cell = cells[i];
                Entry entry = entries[start + i];
                bool hovered = i == hoveredIndex || (Game1.options.SnappyMenus && currentlySnappedComponent == cell);
                bool unaffordable = entry.Data.Price > 0 && Game1.player.Money < entry.Data.Price;
                bool dim = entry.IsCurrent || (config.DimUnaffordable && unaffordable);
                float alpha = dim ? 0.45f : 1f;

                IClickableMenu.drawTextureBox(b, Game1.mouseCursors, new Rectangle(384, 396, 15, 15),
                    cell.bounds.X, cell.bounds.Y, cell.bounds.Width, cell.bounds.Height,
                    (hovered ? Color.Wheat : Color.White) * (dim ? 0.6f : 1f), 4f, false);

                Vector2 labelSize = Game1.smallFont.MeasureString(entry.WrappedLabel);
                Utility.drawTextWithShadow(b, entry.WrappedLabel, Game1.smallFont,
                    new Vector2(cell.bounds.X + (cell.bounds.Width - labelSize.X) / 2f, cell.bounds.Y + 8 + (labelHeight - labelSize.Y) / 2f),
                    Game1.textColor * alpha);

                if (config.ShowMapPreviews && entry.Preview != null)
                {
                    var previewRect = new Rectangle(cell.bounds.X + 12, cell.bounds.Y + 8 + labelHeight, cell.bounds.Width - 24, previewHeight);
                    entry.Preview.Draw(b, previewRect, alpha);
                    if (config.ShowRegionSubtitles && !string.IsNullOrEmpty(entry.Preview.Subtitle))
                        DrawSubtitle(b, entry.Preview.Subtitle, previewRect, alpha);
                    if (entry.IsCurrent)
                        DrawYouAreHere(b, previewRect);
                    else if (config.ShowPrices && entry.Data.Price > 0)
                        DrawPrice(b, entry, previewRect, unaffordable, overlay: true);
                }
                else
                {
                    var strip = new Rectangle(cell.bounds.X, cell.bounds.Y + cell.bounds.Height - 36, cell.bounds.Width, 28);
                    if (entry.IsCurrent)
                        DrawYouAreHere(b, strip);
                    else if (config.ShowPrices && entry.Data.Price > 0)
                        DrawPrice(b, entry, strip, unaffordable, overlay: false);
                }
            }

            if (pageCount > 1 && prevButton != null && nextButton != null)
            {
                prevButton.draw(b);
                nextButton.draw(b);
                string pageLabel = $"{page + 1} / {pageCount}";
                Vector2 size = Game1.smallFont.MeasureString(pageLabel);
                Utility.drawTextWithShadow(b, pageLabel, Game1.smallFont,
                    new Vector2(xPositionOnScreen + (width - size.X) / 2f, prevButton.bounds.Y + (44f - size.Y) / 2f),
                    Game1.textColor);
            }

            base.draw(b); // upper-right close button
            if (!string.IsNullOrEmpty(hoverText))
                IClickableMenu.drawHoverText(b, hoverText, Game1.smallFont);
            drawMouse(b);
        }

        /// <summary>"You are here" badge across the middle of the card's preview area,
        /// drawn at full opacity so it stays readable on the dimmed card.</summary>
        private static void DrawYouAreHere(SpriteBatch b, Rectangle area)
        {
            string text = ModEntry.T("menu.youAreHere");
            Vector2 size = Game1.smallFont.MeasureString(text);
            var strip = new Rectangle(area.X, area.Y + (area.Height - (int)size.Y - 8) / 2, area.Width, (int)size.Y + 8);
            b.Draw(Game1.staminaRect, strip, Color.Black * 0.5f);
            Utility.drawTextWithShadow(b, text, Game1.smallFont,
                new Vector2(area.X + (area.Width - size.X) / 2f, strip.Y + 4),
                Color.Wheat);
        }

        /// <summary>Area label strip across the top of the preview (e.g. the world-map
        /// region name), mirroring the price strip at the bottom.</summary>
        private static void DrawSubtitle(SpriteBatch b, string subtitle, Rectangle area, float alpha)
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

        private static void DrawPrice(SpriteBatch b, Entry entry, Rectangle area, bool unaffordable, bool overlay)
        {
            string text = Utility.getNumberWithCommas(entry.Data.Price) + "g";
            Vector2 size = Game1.smallFont.MeasureString(text);
            if (overlay)
            {
                var strip = new Rectangle(area.X, area.Bottom - (int)size.Y - 6, area.Width, (int)size.Y + 6);
                b.Draw(Game1.staminaRect, strip, Color.Black * 0.45f);
                Utility.drawTextWithShadow(b, text, Game1.smallFont,
                    new Vector2(area.X + (area.Width - size.X) / 2f, strip.Y + 3),
                    unaffordable ? new Color(255, 120, 100) : new Color(255, 222, 96));
            }
            else
            {
                Utility.drawTextWithShadow(b, text, Game1.smallFont,
                    new Vector2(area.X + (area.Width - size.X) / 2f, area.Y),
                    unaffordable ? Color.Red : new Color(150, 100, 0));
            }
        }
    }
}
