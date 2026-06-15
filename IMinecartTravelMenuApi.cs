using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using StardewValley.GameData.Minecarts;

namespace MinecartTravelMenu
{
    /// <summary>The public API for the Minecart Travel Menu mod
    /// (<c>ringlord174.MinecartTravelMenu</c>). Other mods get an instance with
    /// <c>helper.ModRegistry.GetApi&lt;IMinecartTravelMenuApi&gt;("ringlord174.MinecartTravelMenu")</c>
    /// after the <c>GameLaunched</c> event, copying this interface (and <see cref="IMapPreview"/>)
    /// into their own project (SMAPI proxies the call by structural match). Every type used here
    /// is a BCL, MonoGame, or Stardew Valley type so the proxy resolves cleanly. See
    /// <c>docs/API.md</c> for usage notes, caveats, and the planned Phase 2 hooks.</summary>
    public interface IMinecartTravelMenuApi
    {
        /*********
        ** Rendering: the map / thumbnail
        *********/

        /// <summary>The cached tilemap render for a location, the same texture the menu draws on
        /// its cards (tiles-only or detailed, following Minecart Travel Menu's config and the
        /// current season), or <c>null</c> when the location has no map or is too large to render.
        /// <para>IMPORTANT: this renders on the first call (it uses render targets and its own
        /// sprite batch), so call it OUTSIDE an active <c>SpriteBatch</c> (your menu constructor,
        /// GameLaunched, or an update tick), never from inside a draw. After the first call it is
        /// cached and cheap. The texture is owned and recycled by the mod's cache: draw from it,
        /// never <c>Dispose</c> it, and do not keep the reference across days or save changes (the
        /// cache is cleared then) - call this again to get the current one.</para></summary>
        Texture2D? GetMapThumbnail(GameLocation location);

        /// <summary>Resolve the destination preview for a location and arrival tile: a world-map
        /// crop with a bouncing arrow marker, a live tilemap snapshot where there is no world-map
        /// data, an optional region subtitle, and the time-of-day tint, following the mod's config.
        /// <para>Resolving renders the snapshot if one is needed, so call this OUTSIDE the draw loop
        /// (for example when you open your menu), hold the returned handle, and call
        /// <see cref="IMapPreview.Draw"/> on it each frame from your draw. This mirrors how the
        /// menu itself works and keeps a snapshot render from ever happening mid-batch.</para>
        /// <paramref name="cardLabel"/> is the title you draw beside the preview; it is used only to
        /// drop a region subtitle that would just repeat it, so pass <c>null</c> to keep every
        /// subtitle. Never returns <c>null</c> (you get a placeholder preview if nothing resolved;
        /// see <see cref="IMapPreview.IsPlaceholder"/>).</summary>
        IMapPreview ResolveDestinationPreview(GameLocation location, Point arrivalTile, string? cardLabel = null);

        /*********
        ** Query data + open the menu
        *********/

        /// <summary>The network ids usable at <paramref name="location"/> right now: every
        /// network whose unlock condition passes and that has at least one valid destination
        /// here, computed the way the menu computes it. Empty when the world is not loaded.</summary>
        IReadOnlyList<string> GetAvailableNetworks(GameLocation location);

        /// <summary>The valid, display-ready destinations for a network at a location,
        /// filtered exactly as the menu filters them: per-destination GameStateQuery
        /// conditions, id/target sanity, de-duplication, and player-built minecart stops (when
        /// the "Built Carts as Destinations" option is on). Empty when the network is unknown,
        /// locked, or has no usable stops. Not free: with built carts enabled it scans every
        /// location's buildings, so call it when you build your UI, not every frame. Some
        /// returned entries are synthetic built-cart stops (id prefixed
        /// <c>ringlord174.MinecartTravelMenu_Built_</c>, <c>Price</c> 0) that are not in
        /// <c>Data/Minecarts</c>.</summary>
        IReadOnlyList<MinecartDestinationData> GetDestinations(GameLocation location, string networkId);

        /// <summary>Open the grid menu for a network at a location, as if the player used a
        /// cart there. <paramref name="excludeDestinationId"/> is the stop being boarded from
        /// (shown greyed out, or hidden, depending on config), matching the vanilla
        /// <c>ShowMineCartMenu</c> hint. Returns <c>false</c> when the menu declined (the grid
        /// menu is disabled in config, the player is mounted, or the network is unknown /
        /// locked / empty), in which case nothing opens. Needs a loaded world.</summary>
        bool OpenMenu(GameLocation location, string networkId, string? excludeDestinationId = null);

        /*********
        ** Favorites and travel state (the current player)
        *********/

        /// <summary>Whether the current player has starred this stop.</summary>
        bool IsFavorite(string networkId, string destinationId);

        /// <summary>Toggle the current player's star on this stop, persisted immediately.</summary>
        void ToggleFavorite(string networkId, string destinationId);

        /// <summary>The destination id the current player last rode to on this network, or
        /// <c>null</c> when none is recorded.</summary>
        string? GetLastDestination(string networkId);
    }

    /// <summary>A resolved destination preview from
    /// <see cref="IMinecartTravelMenuApi.ResolveDestinationPreview"/>. Resolve it once outside the
    /// draw loop, hold it, then call <see cref="Draw"/> each frame inside your own
    /// <c>SpriteBatch.Begin</c>/<c>End</c>. Drawing only blits already-resolved art, so it is safe
    /// during draw. Re-resolve when the destination, season, or detail config changes.</summary>
    public interface IMapPreview
    {
        /// <summary>Draw the preview into <paramref name="target"/> at the given opacity. Safe to
        /// call inside an active <c>SpriteBatch</c> (it only draws textures and text).</summary>
        void Draw(SpriteBatch spriteBatch, Rectangle target, float alpha = 1f);

        /// <summary>The area label drawn over the preview (the world-map scroll text, or the
        /// location's display name for rendered snapshots), or <c>null</c> when there is none or it
        /// would just repeat the card label you passed to resolve.</summary>
        string? Subtitle { get; }

        /// <summary>True when no map art or snapshot was available and the preview is just the
        /// location's name on a blank card.</summary>
        bool IsPlaceholder { get; }
    }
}
