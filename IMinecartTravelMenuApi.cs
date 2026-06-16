using System;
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
    /// after the <c>GameLaunched</c> event, copying this interface (and the small interfaces it
    /// uses: <see cref="IMapPreview"/>, <see cref="IMenuBuildingContext"/>,
    /// <see cref="IDestinationContext"/>) into their own project. SMAPI proxies the call by
    /// structural match, so every type used here is a BCL, MonoGame, or Stardew Valley type. See
    /// <c>docs/API.md</c> for usage notes and caveats.</summary>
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

        /// <summary>Like <see cref="GetMapThumbnail(GameLocation)"/>, but with explicit render
        /// settings instead of the player's config. <paramref name="maxEdgePixels"/> caps the
        /// texture's longest edge (clamped to 256..4096; the render is 16 px/tile, so small maps
        /// can't exceed their native size and very large ones top out at 4096).
        /// <paramref name="detailed"/> draws buildings/trees/objects (and characters when
        /// <paramref name="includeCharacters"/> is true), otherwise bare tiles. Each distinct
        /// (location, season, size, detail) combination is cached separately, so reuse a few stable
        /// sizes rather than a per-frame-varying one. Same threading rule: call OUTSIDE an active
        /// SpriteBatch.</summary>
        Texture2D? GetMapThumbnail(GameLocation location, int maxEdgePixels, bool detailed, bool includeCharacters);

        /// <summary>The destination's map thumbnail plus a source rectangle zoomed
        /// <paramref name="zoom"/>x and centered on <paramref name="arrivalTile"/>, so a plain image
        /// widget can show the arrival area zoomed in (like MTM's cards, minus the marker) instead of
        /// the whole map. The crop preserves the texture's aspect ratio; <c>null</c> if the map can't
        /// be rendered. Bind the tuple to a StardewUI <c>&lt;image sprite&gt;</c> (it accepts
        /// <c>Tuple&lt;Texture2D, Rectangle&gt;</c>), or use it as the sourceRectangle in
        /// <c>SpriteBatch.Draw</c>. Renders per the player's config; call OUTSIDE an active
        /// SpriteBatch. The texture is cache-owned; do not dispose it.</summary>
        Tuple<Texture2D, Rectangle>? GetDestinationThumbnail(GameLocation location, Point arrivalTile, float zoom = 2f);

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

        /// <summary>Create a resolved destination card (MTM's tile) for mods that draw their own menu
        /// with a SpriteBatch: draw the standard tile via <see cref="IDestinationCard.Draw"/>, or each
        /// element into your own rectangles via the card's <c>Draw*</c> methods for a fully custom
        /// layout (any size, text anywhere). Resolving renders the preview, so call this OUTSIDE an
        /// active SpriteBatch. <paramref name="networkId"/> is used only for the card's
        /// <see cref="IDestinationCard.IsFavorite"/>. Null if the destination has no usable location.</summary>
        IDestinationCard? CreateDestinationCard(string networkId, MinecartDestinationData destination);

        /// <summary>The sprite (texture + source rect) MTM uses for the favorite star, as a
        /// <c>Tuple&lt;Texture2D, Rectangle&gt;</c> bindable to a StardewUI <c>&lt;image sprite&gt;</c>,
        /// for declarative UIs that want to match MTM's badge. Null if unavailable.</summary>
        Tuple<Texture2D, Rectangle>? GetFavoriteStarSprite();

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
        /// <c>Data/Minecarts</c>. This is the canonical data view: it does NOT include stops other
        /// mods inject through <see cref="OnMenuBuilding"/> (those are applied only when a menu is
        /// actually built).</summary>
        IReadOnlyList<MinecartDestinationData> GetDestinations(GameLocation location, string networkId);

        /// <summary>Open the grid menu for a network at a location, as if the player used a
        /// cart there. <paramref name="excludeDestinationId"/> is the stop being boarded from
        /// (shown greyed out, or hidden, depending on config), matching the vanilla
        /// <c>ShowMineCartMenu</c> hint. Returns <c>false</c> when the menu declined (the grid
        /// menu is disabled in config, the player is mounted, or the network is unknown /
        /// locked / empty), in which case nothing opens. Needs a loaded world.</summary>
        bool OpenMenu(GameLocation location, string networkId, string? excludeDestinationId = null);

        /*********
        ** Menu ownership: let another mod provide the UI
        *********/

        /// <summary>Ask Minecart Travel Menu to stand down (or resume) so your mod can own the
        /// minecart UI while still using MTM's rendering and data. While suppressed, MTM never opens
        /// its grid menu (it defers, exactly as if its grid menu were disabled in config), but every
        /// other API method keeps working. Suppression is tracked per
        /// <paramref name="requestingModId"/> (pass your own UniqueID); MTM stays suppressed while
        /// any mod has an active request. Typically called once when your UI integration turns on or
        /// off.</summary>
        void SuppressMenu(string requestingModId, bool suppress);

        /// <summary>Whether MTM's grid menu is currently suppressed by any mod (see
        /// <see cref="SuppressMenu"/>).</summary>
        bool IsMenuSuppressed();

        /*********
        ** Hooks: destination injection + travel veto
        *********/

        /// <summary>Register a handler called every time the grid menu is built, just before it
        /// shows, no matter who opened it (a player at a cart, or <see cref="OpenMenu"/>). Mutate
        /// the context's destination set (<see cref="IMenuBuildingContext.Add"/> /
        /// <see cref="IMenuBuildingContext.Remove"/>) to inject stops, hide stops, reorder, or pull
        /// in another network's stops (the "network sharing" use case). Register once, for example
        /// at <c>GameLaunched</c>; handlers persist for the session. A handler that throws is logged
        /// and skipped, never breaking the menu.</summary>
        void OnMenuBuilding(Action<IMenuBuildingContext> handler);

        /// <summary>Register a handler called when the player picks a destination, before any ticket
        /// prompt or warp. Return <c>false</c> to cancel the trip (the menu stays open); return
        /// <c>true</c> to allow it. The first handler to return <c>false</c> wins. Register once;
        /// handlers persist for the session. A handler that throws is logged and skipped (treated as
        /// "allow").</summary>
        void OnDestinationSelected(Func<IDestinationContext, bool> handler);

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

    /// <summary>A resolved destination card (MTM's tile), from
    /// <see cref="IMinecartTravelMenuApi.CreateDestinationCard"/>. Resolve once outside the draw
    /// loop, then either call <see cref="Draw"/> for MTM's standard tile, or call the per-element
    /// <c>Draw*</c> methods into your own rectangles for a fully custom layout. All <c>Draw*</c>
    /// methods are safe inside an active SpriteBatch (they only blit resolved art). Declarative /
    /// StardewUI mods cannot call the Draw methods - use the read properties plus
    /// <see cref="IMinecartTravelMenuApi.GetDestinationThumbnail"/> and
    /// <see cref="IMinecartTravelMenuApi.GetFavoriteStarSprite"/> instead.</summary>
    public interface IDestinationCard
    {
        /// <summary>The destination's display name.</summary>
        string Label { get; }

        /// <summary>The area/region label (world-map scroll text, or location display name), or null.</summary>
        string? Subtitle { get; }

        /// <summary>The ticket price (0 = free).</summary>
        int Price { get; }

        /// <summary>Whether the current player has favorited this stop on its network.</summary>
        bool IsFavorite { get; }

        /// <summary>The already-resolved map preview; draw via this or <see cref="DrawPreview"/>.</summary>
        IMapPreview Preview { get; }

        /// <summary>Draw the parchment background into <paramref name="area"/> (optionally hover-lit).</summary>
        void DrawBackground(SpriteBatch spriteBatch, Rectangle area, bool hovered = false, float alpha = 1f);

        /// <summary>Draw the label, wrapped/truncated and centered, into <paramref name="area"/>.</summary>
        void DrawLabel(SpriteBatch spriteBatch, Rectangle area, float alpha = 1f);

        /// <summary>Draw the map preview (marker, fallback, tint, subtitle) into <paramref name="area"/>.</summary>
        void DrawPreview(SpriteBatch spriteBatch, Rectangle area, float alpha = 1f);

        /// <summary>Draw the ticket price as a bottom overlay strip in <paramref name="area"/>.</summary>
        void DrawPrice(SpriteBatch spriteBatch, Rectangle area, bool unaffordable = false, float alpha = 1f);

        /// <summary>Draw the "you are here" badge across <paramref name="area"/>.</summary>
        void DrawYouAreHere(SpriteBatch spriteBatch, Rectangle area, float alpha = 1f);

        /// <summary>Draw the favorite star, scaled to fill <paramref name="area"/>'s width.</summary>
        void DrawFavoriteStar(SpriteBatch spriteBatch, Rectangle area, float alpha = 1f);

        /// <summary>Draw MTM's standard tile composition into <paramref name="bounds"/> (background,
        /// label, preview, price, star). Use the per-element methods for a custom layout instead.</summary>
        void Draw(SpriteBatch spriteBatch, Rectangle bounds, bool hovered = false, float alpha = 1f);
    }

    /// <summary>The mutable context passed to an <see cref="IMinecartTravelMenuApi.OnMenuBuilding"/>
    /// handler: the location and network being shown, the current stop list, and methods to change
    /// it. Changes apply to the menu about to open.</summary>
    public interface IMenuBuildingContext
    {
        /// <summary>The location the menu is opening at (where the player boarded).</summary>
        GameLocation Location { get; }

        /// <summary>The minecart network id being shown.</summary>
        string NetworkId { get; }

        /// <summary>The stops that will be shown, in order, as they stand right now (already
        /// filtered, and including any stops earlier handlers added). Read-only; change it with
        /// <see cref="Add"/> / <see cref="Remove"/>.</summary>
        IReadOnlyList<MinecartDestinationData> Destinations { get; }

        /// <summary>Add a stop to the menu. Ignored if its <c>Id</c> or <c>TargetLocation</c> is
        /// blank, or a stop with the same id is already present. Construct the
        /// <see cref="MinecartDestinationData"/> yourself (set at least <c>Id</c>,
        /// <c>TargetLocation</c>, <c>TargetTile</c>; <c>Price</c> 0 = free).</summary>
        void Add(MinecartDestinationData destination);

        /// <summary>Remove every stop with this id from the menu (case-insensitive). No-op if none
        /// match.</summary>
        void Remove(string destinationId);
    }

    /// <summary>The context passed to an <see cref="IMinecartTravelMenuApi.OnDestinationSelected"/>
    /// handler: the trip the player just chose.</summary>
    public interface IDestinationContext
    {
        /// <summary>The location the player is travelling from.</summary>
        GameLocation Location { get; }

        /// <summary>The minecart network id.</summary>
        string NetworkId { get; }

        /// <summary>The destination the player picked.</summary>
        MinecartDestinationData Destination { get; }
    }
}
