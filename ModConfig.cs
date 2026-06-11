using StardewModdingAPI.Utilities;

namespace MinecartTravelMenu
{
    public class ModConfig
    {
        /// <summary>Replace the vanilla minecart destination list with the grid menu.
        /// Off = vanilla paged dialogue (kill-switch if another mod conflicts).</summary>
        public bool Enabled { get; set; } = true;

        /// <summary>Show a world-map snippet of each destination under its name.</summary>
        public bool ShowMapPreviews { get; set; } = true;

        /// <summary>For destinations with no Data/WorldMap entry (some modded locations),
        /// render a one-off snapshot of the actual tilemap instead of a placeholder.</summary>
        public bool LiveMapFallback { get; set; } = true;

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
