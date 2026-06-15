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
        private const int FavoritesButtonId = 802;
        private const int SearchBoxId = 803;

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

        // favorites + search state; visibleEntries is the filtered/sorted view of entries
        private readonly List<Entry> visibleEntries = new();
        private bool favoritesOnly;
        private string searchText = "";
        private TextBox? searchBox;
        private int headerHeight;

        // public fields so IClickableMenu.populateClickableComponentList picks them up
        public List<ClickableComponent> cells = new();
        public ClickableTextureComponent? prevButton;
        public ClickableTextureComponent? nextButton;
        public ClickableTextureComponent? favoritesButton;
        public ClickableComponent? searchBoxCC;

        private sealed class Entry
        {
            public MinecartDestinationData Data = null!;
            public string Label = "";
            public MapPreview? Preview;
            public string WrappedLabel = "";
            public bool Truncated;
            public bool IsCurrent;
        }

        /// <summary>Append synthetic destinations for constructed buildings whose action
        /// tiles open this minecart network (e.g. Better Things' buildable minecart).
        /// Content packs can't know where a player placed a building, so their data only
        /// covers fixed spots; this makes built carts ride-to-able anywhere. Stops near an
        /// existing data destination are skipped to avoid duplicates.</summary>
        private static void AddBuiltCartDestinations(List<MinecartDestinationData> valid, HashSet<string> seen, string networkId)
        {
            Utility.ForEachLocation(delegate(GameLocation loc)
            {
                foreach (var building in loc.buildings)
                {
                    if (building.daysOfConstructionLeft.Value > 0)
                        continue;
                    var data = building.GetData();
                    if (data?.ActionTiles == null)
                        continue;
                    foreach (var actionTile in data.ActionTiles)
                    {
                        string[] parts = actionTile.Action?.Split(' ', StringSplitOptions.RemoveEmptyEntries) ?? Array.Empty<string>();
                        if (parts.Length == 0 || parts[0] != "MinecartTransport")
                            continue;
                        string network = parts.Length > 1 ? parts[1] : "Default";
                        if (!string.Equals(network, networkId, StringComparison.OrdinalIgnoreCase))
                            continue;

                        var arrival = new Point(building.tileX.Value + actionTile.Tile.X, building.tileY.Value + actionTile.Tile.Y + 1);
                        bool duplicate = valid.Any(d =>
                            (string.Equals(d.TargetLocation, loc.Name, StringComparison.OrdinalIgnoreCase)
                             || string.Equals(d.TargetLocation, loc.NameOrUniqueName, StringComparison.OrdinalIgnoreCase))
                            && Math.Abs(d.TargetTile.X - arrival.X) + Math.Abs(d.TargetTile.Y - arrival.Y) <= 6);
                        if (duplicate)
                            break;

                        string id = $"{ModEntry.Instance.ModManifest.UniqueID}_Built_{loc.NameOrUniqueName}_{arrival.X}_{arrival.Y}";
                        if (!seen.Add(id))
                            break;
                        string? label;
                        try
                        {
                            label = loc.DisplayName;
                        }
                        catch
                        {
                            label = null;
                        }
                        if (string.IsNullOrWhiteSpace(label))
                            label = loc.Name;
                        valid.Add(new MinecartDestinationData
                        {
                            Id = id,
                            DisplayName = label,
                            TargetLocation = loc.NameOrUniqueName,
                            TargetTile = arrival,
                            TargetDirection = "down",
                            Price = 0
                        });
                        ModEntry.DiagVerbose($"Added built-cart destination '{id}' ({label}).");
                        break; // one stop per building
                    }
                }
                return true;
            });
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
            if (!ModEntry.Instance.Config.Enabled)
                return false;
            if (ApiHooks.IsMenuSuppressed)
            {
                ModEntry.Diag("Grid menu suppressed by another mod via the API; deferring.");
                return false;
            }
            // Defer to vanilla for a mounted player, EXCEPT when Smart Horses is installed: it
            // enables mounted minecart use and brings the horse along on warp, so we open the grid.
            if (Game1.player.mount != null && !ModEntry.SmartHorsesActive)
                return false;

            List<MinecartDestinationData>? valid = GetValidDestinations(location, networkId, excludeDestinationId, out MinecartNetworkData? network);
            if (valid == null || network == null)
                return false;

            // let other mods add, hide, or reorder stops just before the menu shows (fires for any
            // opener; not on the read-only API queries, so it can't recurse or surprise them)
            ApiHooks.RaiseMenuBuilding(location, networkId, valid);
            if (valid.Count == 0)
                return false; // a hook may have removed everything

            ModEntry.Diag($"Opening minecart grid menu: network '{networkId}', {valid.Count} destination(s).");
            Game1.activeClickableMenu = new MinecartMenu(location, networkId, network, valid, excludeDestinationId);
            return true;
        }

        /// <summary>The valid, display-ready destinations for a network at this location,
        /// applying the same filtering the menu uses: the network unlock condition, per-
        /// destination GameStateQuery conditions, id/target sanity, de-duplication, the
        /// current-stop hide (only when ShowCurrentDestination is off and an exclude id is
        /// given), and built-cart synthesis when enabled. Returns null when the network is
        /// unknown, locked, or has no usable destinations. Independent of config.Enabled and
        /// the player's mount so the public API can reuse it; needs a loaded world.</summary>
        internal static List<MinecartDestinationData>? GetValidDestinations(GameLocation location, string networkId, string? excludeDestinationId, out MinecartNetworkData? network)
        {
            network = null;
            if (location == null)
                return null;
            ModConfig config = ModEntry.Instance.Config;

            Dictionary<string, MinecartNetworkData> networks = DataLoader.Minecarts(Game1.content);
            if (networkId == null || !networks.TryGetValue(networkId, out network) || network == null)
                return null;
            if (!GameStateQuery.CheckConditions(network.UnlockCondition, location))
                return null;
            if (network.Destinations == null || network.Destinations.Count == 0)
                return null;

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
            if (config.IncludeBuiltCarts)
            {
                try
                {
                    AddBuiltCartDestinations(valid, seen, networkId);
                }
                catch (Exception ex)
                {
                    ModEntry.Diag($"Built-cart destination scan failed: {ex}");
                }
            }
            if (valid.Count == 0)
                return null;
            return valid;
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

            ModConfig menuConfig = ModEntry.Instance.Config;
            if (menuConfig.ShowSearchBox)
                searchBox = new TextBox(Game1.content.Load<Texture2D>("LooseSprites\\textBox"), null, Game1.smallFont, Game1.textColor);
            favoritesOnly = menuConfig.EnableFavorites && menuConfig.OpenToFavorites && TravelDataStore.HasAnyFavorite(networkId);
            RebuildVisibleEntries();

            Game1.player.Halt();
            RecalculateLayout();

            if (menuConfig.RememberLastDestination && pageSize > 0)
            {
                string? lastId = TravelDataStore.GetLastDestination(networkId);
                int index = lastId == null ? -1 : visibleEntries.FindIndex(e => string.Equals(e.Data.Id, lastId, StringComparison.OrdinalIgnoreCase));
                if (index >= 0)
                {
                    page = index / pageSize;
                    BuildPageComponents();
                    if (Game1.options.SnappyMenus)
                    {
                        currentlySnappedComponent = getComponentWithID(index - page * pageSize) ?? currentlySnappedComponent;
                        snapCursorToCurrentSnappedComponent();
                    }
                }
            }
        }

        /// <summary>Recompute the visible list from the favorites view, the search text,
        /// and favorites-first ordering.</summary>
        private void RebuildVisibleEntries()
        {
            ModConfig config = ModEntry.Instance.Config;
            if (!config.EnableFavorites)
                favoritesOnly = false;
            visibleEntries.Clear();
            var filtered = new List<Entry>();
            foreach (Entry entry in entries)
            {
                if (favoritesOnly && !TravelDataStore.IsFavorite(networkId, entry.Data.Id))
                    continue;
                if (searchText.Length > 0
                    && !entry.Label.Contains(searchText, StringComparison.OrdinalIgnoreCase)
                    && !(entry.Preview?.Subtitle?.Contains(searchText, StringComparison.OrdinalIgnoreCase) ?? false))
                    continue;
                filtered.Add(entry);
            }
            if (config.EnableFavorites && !favoritesOnly)
            {
                // favorites float to the top rows, both groups keeping data order
                visibleEntries.AddRange(filtered.Where(e => TravelDataStore.IsFavorite(networkId, e.Data.Id)));
                visibleEntries.AddRange(filtered.Where(e => !TravelDataStore.IsFavorite(networkId, e.Data.Id)));
            }
            else
            {
                visibleEntries.AddRange(filtered);
            }
        }

        private void ToggleFavoritesView()
        {
            favoritesOnly = !favoritesOnly;
            page = 0;
            Game1.playSound("shwip");
            RebuildVisibleEntries();
            RecalculateLayout();
        }

        private void ToggleFavorite(Entry entry)
        {
            int oldVisibleIndex = visibleEntries.IndexOf(entry);
            TravelDataStore.ToggleFavorite(networkId, entry.Data.Id);
            Game1.playSound(TravelDataStore.IsFavorite(networkId, entry.Data.Id) ? "shiny4" : "smallSelect");

            // reorder live so the starred card floats to the favorites rows immediately
            RebuildVisibleEntries();
            RecalculateLayout();

            // controller focus: follow the card to its new slot when it's still on this
            // page; otherwise hold the current grid position so multi-starring doesn't
            // bounce the cursor around
            if (Game1.options.SnappyMenus && pageSize > 0 && cells.Count > 0)
            {
                int newIndex = visibleEntries.IndexOf(entry);
                int targetIndex = newIndex >= 0 && newIndex / pageSize == page
                    ? newIndex
                    : Math.Clamp(oldVisibleIndex, page * pageSize, page * pageSize + cells.Count - 1);
                currentlySnappedComponent = getComponentWithID(targetIndex - page * pageSize) ?? currentlySnappedComponent;
                snapCursorToCurrentSnappedComponent();
            }
        }

        /*********
        ** Layout
        *********/

        private void RecalculateLayout()
        {
            ModConfig config = ModEntry.Instance.Config;
            int uiW = Game1.uiViewport.Width;
            int uiH = Game1.uiViewport.Height;

            columns = Math.Clamp(Math.Max(visibleEntries.Count, 1), 1, MaxColumns);
            headerHeight = config.ShowSearchBox ? 60 : 0;

            // cell size scales down with the window so the menu always fits
            int availW = uiW - 96;
            cellWidth = Math.Min(264, (availW - 2 * BoxPad - (columns - 1) * CellGap) / columns);
            cellWidth = Math.Max(cellWidth, 148);
            labelHeight = 64;
            previewHeight = config.ShowMapPreviews ? Math.Max(64, cellWidth * 3 / 5) : 0;
            int priceStrip = !config.ShowMapPreviews && config.ShowPrices ? 28 : 0;
            cellHeight = 8 + labelHeight + previewHeight + priceStrip + 8;

            int availH = uiH - 96 - 32; // leave room for the floating scroll title
            int maxRows = (availH - 2 * BoxPad - headerHeight - FooterHeight + CellGap) / (cellHeight + CellGap);
            int configCap = config.MaxRowsPerPage <= 0 ? AbsoluteMaxRows : Math.Clamp(config.MaxRowsPerPage, 1, AbsoluteMaxRows);
            maxRows = Math.Clamp(Math.Min(maxRows, configCap), 1, AbsoluteMaxRows);

            int rowsNeeded = Math.Max(1, (visibleEntries.Count + columns - 1) / columns);
            rowsPerPage = Math.Min(rowsNeeded, maxRows);
            pageSize = Math.Max(1, columns * rowsPerPage);
            pageCount = Math.Max(1, (visibleEntries.Count + pageSize - 1) / pageSize);
            page = Math.Clamp(page, 0, pageCount - 1);
            bool paged = pageCount > 1;

            width = 2 * BoxPad + columns * cellWidth + (columns - 1) * CellGap;
            height = 2 * BoxPad + headerHeight + rowsPerPage * cellHeight + (rowsPerPage - 1) * CellGap + (paged ? FooterHeight : 0);
            Vector2 topLeft = Utility.getTopLeftPositionForCenteringOnScreen(width, height);
            xPositionOnScreen = (int)topLeft.X;
            yPositionOnScreen = Math.Max((int)topLeft.Y + 24, 72);

            if (searchBox != null)
            {
                searchBox.X = xPositionOnScreen + BoxPad;
                searchBox.Y = yPositionOnScreen + BoxPad - 6;
                searchBox.Width = width - 2 * BoxPad;
            }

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
            int countOnPage = Math.Max(0, Math.Min(pageSize, visibleEntries.Count - start));
            bool paged = pageCount > 1;

            for (int i = 0; i < countOnPage; i++)
            {
                int row = i / columns;
                int col = i % columns;
                var bounds = new Rectangle(
                    xPositionOnScreen + BoxPad + col * (cellWidth + CellGap),
                    yPositionOnScreen + BoxPad + headerHeight + row * (cellHeight + CellGap),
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

            searchBoxCC = searchBox != null
                ? new ClickableComponent(new Rectangle(searchBox.X, searchBox.Y, searchBox.Width, 48), "search")
                {
                    myID = SearchBoxId,
                    upNeighborID = ClickableComponent.SNAP_AUTOMATIC,
                    downNeighborID = ClickableComponent.SNAP_AUTOMATIC,
                    leftNeighborID = ClickableComponent.SNAP_AUTOMATIC,
                    rightNeighborID = ClickableComponent.SNAP_AUTOMATIC
                }
                : null;
            favoritesButton = ModEntry.Instance.Config.EnableFavorites
                ? new ClickableTextureComponent(new Rectangle(xPositionOnScreen + width - 90, yPositionOnScreen - 8, 48, 48), Game1.objectSpriteSheet, Game1.getSourceRectForStandardTileSheet(Game1.objectSpriteSheet, 268, 16, 16), 2f)
                {
                    myID = FavoritesButtonId,
                    leftNeighborID = ClickableComponent.SNAP_AUTOMATIC,
                    downNeighborID = ClickableComponent.SNAP_AUTOMATIC,
                    hoverText = favoritesOnly ? ModEntry.T("menu.showAll") : ModEntry.T("menu.showFavorites")
                }
                : null;

            populateClickableComponentList();
            if (Game1.options.SnappyMenus)
            {
                int keepId = currentlySnappedComponent?.myID ?? 0;
                bool keepChrome = keepId is PrevButtonId or NextButtonId or FavoritesButtonId or SearchBoxId;
                currentlySnappedComponent = getComponentWithID(keepChrome ? keepId : 0)
                    ?? getComponentWithID(0)
                    ?? (ClickableComponent?)favoritesButton
                    ?? searchBoxCC;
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
            currentlySnappedComponent = getComponentWithID(0)
                ?? (ClickableComponent?)favoritesButton
                ?? searchBoxCC;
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
            if (searchBox != null && searchBoxCC != null)
            {
                bool inBox = searchBoxCC.containsPoint(x, y);
                searchBox.Selected = inBox;
                if (inBox)
                {
                    if (Game1.options.gamepadControls)
                        Game1.showTextEntry(searchBox); // on-screen keyboard for controllers
                    return;
                }
            }
            if (favoritesButton?.containsPoint(x, y) == true)
            {
                ToggleFavoritesView();
                return;
            }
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
                    Entry entry = visibleEntries[int.Parse(cell.name)];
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

        /// <inheritdoc />
        public override void receiveRightClick(int x, int y, bool playSound = true)
        {
            if (!ModEntry.Instance.Config.EnableFavorites)
                return;
            foreach (ClickableComponent cell in cells)
            {
                if (cell.containsPoint(x, y))
                {
                    ToggleFavorite(visibleEntries[int.Parse(cell.name)]);
                    return;
                }
            }
        }

        /// <inheritdoc />
        public override void update(GameTime time)
        {
            base.update(time);
            if (searchBox != null && (searchBox.Text ?? "") != searchText)
            {
                searchText = searchBox.Text ?? "";
                page = 0;
                RebuildVisibleEntries();
                RecalculateLayout();
            }

            // the on-screen keyboard leaves the box Selected when it closes; release it so
            // the caret stops and snap navigation resumes
            if (searchBox is { Selected: true } && Game1.options.gamepadControls && Game1.textEntry == null)
            {
                searchBox.Selected = false;
                if (Game1.options.SnappyMenus && searchBoxCC != null)
                {
                    currentlySnappedComponent = searchBoxCC;
                    snapCursorToCurrentSnappedComponent();
                }
            }
        }

        public override void receiveKeyPress(Keys key)
        {
            if (searchBox?.Selected == true && !Game1.options.gamepadControls)
            {
                // the box owns the keyboard while selected; Escape just leaves the box.
                // Gamepad users type through the on-screen keyboard overlay instead, so
                // their dpad/stick navigation (which arrives as arrow keys) passes through.
                if (key == Keys.Escape)
                    searchBox.Selected = false;
                return;
            }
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
            // note: controller X is the game's right-click mapping, so favorite toggling
            // arrives via receiveRightClick at the snapped cursor; handling X here too
            // would double-toggle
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
            favoritesButton?.tryHover(x, y, 0.2f);
            if (favoritesButton?.containsPoint(x, y) == true)
            {
                hoverText = favoritesButton.hoverText;
                return;
            }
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
                Entry entry = visibleEntries[int.Parse(cells[i].name)];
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

            if (!ApiHooks.RaiseDestinationSelected(here, networkId, destination))
            {
                Game1.playSound("cancel"); // a mod vetoed this trip; stay in the menu
                return;
            }

            TravelDataStore.SetLastDestination(networkId, destination.Id);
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
                Entry entry = visibleEntries[start + i];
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

                if (config.EnableFavorites && TravelDataStore.IsFavorite(networkId, entry.Data.Id))
                    b.Draw(Game1.objectSpriteSheet, new Vector2(cell.bounds.Right - 40, cell.bounds.Y + 8),
                        Game1.getSourceRectForStandardTileSheet(Game1.objectSpriteSheet, 268, 16, 16),
                        Color.White, 0f, Vector2.Zero, 2f, SpriteEffects.None, 1f);
            }

            if (visibleEntries.Count == 0)
            {
                string hint = Game1.parseText(favoritesOnly ? ModEntry.T("menu.noFavorites") : ModEntry.T("menu.noMatches"), Game1.smallFont, width - 2 * BoxPad - 16);
                Vector2 hintSize = Game1.smallFont.MeasureString(hint);
                Utility.drawTextWithShadow(b, hint, Game1.smallFont,
                    new Vector2(xPositionOnScreen + (width - hintSize.X) / 2f, yPositionOnScreen + BoxPad + headerHeight + 32),
                    Game1.textColor * 0.8f);
            }

            searchBox?.Draw(b);
            if (favoritesButton != null)
            {
                // same parchment-button look as the close button; gold backing = favorites view active
                IClickableMenu.drawTextureBox(b, Game1.mouseCursors, new Rectangle(384, 396, 15, 15),
                    favoritesButton.bounds.X, favoritesButton.bounds.Y, favoritesButton.bounds.Width, favoritesButton.bounds.Height,
                    favoritesOnly ? Color.Gold : Color.White, 3f, false);
                b.Draw(Game1.objectSpriteSheet,
                    new Vector2(favoritesButton.bounds.X + 8, favoritesButton.bounds.Y + 8),
                    Game1.getSourceRectForStandardTileSheet(Game1.objectSpriteSheet, 268, 16, 16),
                    Color.White, 0f, Vector2.Zero, 2f, SpriteEffects.None, 1f);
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
