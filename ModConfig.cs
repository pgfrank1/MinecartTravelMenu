using StardewModdingAPI.Utilities;

namespace MinecartTravelMenu
{
    public class ModConfig
    {
        /// <summary>Replace the vanilla minecart destination list with the grid menu.
        /// Off = vanilla paged dialogue (kill-switch if another mod conflicts).</summary>
        public bool Enabled { get; set; } = true;

        /// <summary>Show the stop you're boarding from as a greyed-out, unselectable
        /// card instead of hiding it, so destinations keep the same grid position no
        /// matter where you board. Detected from the minecart's exclude hint, or the
        /// nearest stop targeting the current location; only that one card greys out,
        /// so other carts in the same location stay rideable.</summary>
        public bool ShowCurrentDestination { get; set; } = true;

        /// <summary>Reopen the menu on the page of the stop you last traveled to.</summary>
        public bool RememberLastDestination { get; set; } = false;

        /// <summary>Allow starring stops (right-click / controller X). Favorites float to
        /// the top rows of the grid, and the star button shows a favorites-only view.</summary>
        public bool EnableFavorites { get; set; } = true;

        /// <summary>Open the menu in the favorites-only view when the network has any
        /// favorites; the star button switches back to all stops.</summary>
        public bool OpenToFavorites { get; set; } = false;

        /// <summary>Show the search field above the grid that filters destinations as you
        /// type (controllers get the on-screen keyboard).</summary>
        public bool ShowSearchBox { get; set; } = false;

        /// <summary>Show constructed minecart buildings (e.g. Better Things' buildable
        /// minecart) as free destinations wherever they were placed. Content packs can't
        /// know where a player puts a building, so their data can't cover this; we can.</summary>
        public bool IncludeBuiltCarts { get; set; } = true;

        /// <summary>Show a world-map snippet of each destination under its name.</summary>
        public bool ShowMapPreviews { get; set; } = true;

        /// <summary>For destinations with no Data/WorldMap entry (some modded locations),
        /// render a one-off snapshot of the actual tilemap instead of a placeholder.</summary>
        public bool LiveMapFallback { get; set; } = true;

        /// <summary>Use live tilemap renders for ALL destinations (actual map layouts)
        /// instead of world-map art crops. Each map renders once per day and is cached;
        /// world-map art remains the option when this is off, and the automatic fallback
        /// for maps that can't be rendered.</summary>
        public bool RenderedPreviewsOnly { get; set; } = true;

        /// <summary>Zoom for rendered tilemap previews, as a percentage. 100 = the whole
        /// map letterboxed into the cell; higher values crop closer around the arrival
        /// spot.</summary>
        public int RenderedPreviewZoom { get; set; } = 200;

        /// <summary>Rendered previews also draw buildings, trees, placed objects and
        /// characters, like a tiny screenshot, instead of bare map tiles. Costs extra
        /// time on the first render of each map per day; cache size is unchanged.</summary>
        public bool DetailedRenders { get; set; } = false;

        /// <summary>Include villagers, animals and farmers in detailed snapshots.
        /// Off = scenery-only renders.</summary>
        public bool DetailedRenderCharacters { get; set; } = true;

        /// <summary>Tint rendered previews of outdoor maps with the game's current
        /// outdoor light, so night/dusk/rain trips look the part. Applied while drawing
        /// the cached snapshot, so it costs nothing and needs no re-render.</summary>
        public bool TimeOfDayTint { get; set; } = true;

        /// <summary>Show the area's world-map name as a small strip over each preview.
        /// Hidden automatically when the area has no label or it matches the
        /// destination's own title.</summary>
        public bool ShowRegionSubtitles { get; set; } = true;

        /// <summary>World-map preview zoom. 1.0 = the in-game map screen's own scale.</summary>
        public float PreviewZoom { get; set; } = 1.0f;

        /// <summary>Show the ticket price on destinations that charge a fee.</summary>
        public bool ShowPrices { get; set; } = true;

        /// <summary>Grey out destinations the player can't currently afford. They stay
        /// selectable; the vanilla purchase dialogue still handles the actual check.</summary>
        public bool DimUnaffordable { get; set; } = true;

        /// <summary>Maximum grid rows per page (the grid is up to 4 columns wide).
        /// 0 = auto: fit as many rows as the window allows, capped at 5.</summary>
        public int MaxRowsPerPage { get; set; } = 0;

        /// <summary>Flip to the previous page while the menu is open.</summary>
        public KeybindList PreviousPageKeys { get; set; } = KeybindList.Parse("Left, LeftShoulder");

        /// <summary>Flip to the next page while the menu is open.</summary>
        public KeybindList NextPageKeys { get; set; } = KeybindList.Parse("Right, RightShoulder");

        /// <summary>Write detailed menu/preview diagnostics to the SMAPI log.</summary>
        public bool VerboseLogging { get; set; } = false;
    }
}
