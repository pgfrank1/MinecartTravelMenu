# Minecart Travel Menu: mod API

Minecart Travel Menu (MTM) exposes a SMAPI mod-provided API so other mods can reuse its
map/thumbnail rendering, query the minecart network the way the menu sees it, open or take
over the menu, inject or veto stops, and read the current player's travel preferences.

- **Unique ID:** `ringlord174.MinecartTravelMenu`
- **Interfaces:** [`IMinecartTravelMenuApi`](IMinecartTravelMenuApi.cs) plus the small
  interfaces it uses: `IMapPreview`, `IMenuBuildingContext`, `IDestinationContext`.

## How SMAPI mod APIs work (read this first)

SMAPI hands consumers a **proxy**, not MTM's real object. You copy the interfaces into your
own project and SMAPI matches them by structure. Two consequences shape the whole API:

1. **You copy the interfaces.** Paste `IMinecartTravelMenuApi`, `IMapPreview`,
   `IMenuBuildingContext`, and `IDestinationContext` from
   [IMinecartTravelMenuApi.cs](IMinecartTravelMenuApi.cs) into your mod (you may trim the
   doc comments). You do **not** reference MTM's DLL.
2. **Only shared types cross the boundary.** Every parameter and return type here is a BCL,
   MonoGame (`Texture2D`, `Rectangle`, `Point`, `Vector2`, `SpriteBatch`), or Stardew type
   (`GameLocation`, `MinecartDestinationData`), or one of MTM's own public API interfaces,
   which SMAPI proxies too.

**Returned destination data is MTM's live game data, not a copy.** The
`MinecartDestinationData` objects you get from `GetDestinations`,
`IMenuBuildingContext.Destinations`, and `IDestinationContext.Destination` are references into
the game's loaded `Data/Minecarts` content. Read them freely, but **do not mutate them**:
changing a field edits that asset for every mod until the next content reload. To alter a stop,
clone it first; in `OnMenuBuilding`, `Remove` the id and `Add` a fresh instance.

## The draw-thread rule (important)

Rendering a map (a tilemap snapshot) uses render targets and its own sprite batch, so it
**cannot run inside an active `SpriteBatch`** (it would crash with a `Begin` error). MTM's own
menu handles this by resolving previews when it opens and only drawing cached art each frame.
Your mod must do the same:

- **Resolve/render outside the draw loop** (your menu constructor, `GameLaunched`, an update
  tick): `GetMapThumbnail` and `ResolveDestinationPreview` may render.
- **Draw inside the draw loop**: `IMapPreview.Draw` only blits already-resolved art, so it is
  safe within your `SpriteBatch.Begin`/`End`.

## Quick start

```csharp
// 1. Copy IMinecartTravelMenuApi, IMapPreview, IMenuBuildingContext, IDestinationContext.

// 2. Grab the API after GameLaunched (null if MTM is not installed).
private IMinecartTravelMenuApi? mtm;

private void OnGameLaunched(object? sender, GameLaunchedEventArgs e)
{
    if (this.Helper.ModRegistry.IsLoaded("ringlord174.MinecartTravelMenu"))
        this.mtm = this.Helper.ModRegistry.GetApi<IMinecartTravelMenuApi>("ringlord174.MinecartTravelMenu");
}
```

Optionally add MTM as an optional dependency in your `manifest.json` so it loads first:

```json
"Dependencies": [ { "UniqueID": "ringlord174.MinecartTravelMenu", "IsRequired": false } ]
```

Every method is null/error-safe on MTM's side: a bad call logs to MTM's trace log and
returns empty/false/null (or a placeholder preview) rather than throwing. Still guard `mtm`
for null (MTM absent).

## The interfaces

```csharp
public interface IMinecartTravelMenuApi
{
    // Rendering: the map / thumbnail (resolve/render OUTSIDE the draw loop)
    Texture2D? GetMapThumbnail(GameLocation location);
    Texture2D? GetMapThumbnail(GameLocation location, int maxEdgePixels, bool detailed, bool includeCharacters);
    Tuple<Texture2D, Rectangle>? GetDestinationThumbnail(GameLocation location, Point arrivalTile, float zoom = 2f);
    Vector2? GetDestinationMarkerOffset(GameLocation location, Point arrivalTile, float zoom = 2f);
    IMapPreview ResolveDestinationPreview(GameLocation location, Point arrivalTile, string? cardLabel = null);
    IDestinationCard? CreateDestinationCard(string networkId, MinecartDestinationData destination);
    Tuple<Texture2D, Rectangle>? GetFavoriteStarSprite();

    // Query data + open the menu
    IReadOnlyList<string> GetAvailableNetworks(GameLocation location);
    IReadOnlyList<MinecartDestinationData> GetDestinations(GameLocation location, string networkId);
    bool OpenMenu(GameLocation location, string networkId, string? excludeDestinationId = null);

    // Menu ownership: let your mod provide the UI instead
    void SuppressMenu(string requestingModId, bool suppress);
    bool IsMenuSuppressed();

    // Hooks: destination injection + travel veto (register once, e.g. at GameLaunched)
    void OnMenuBuilding(Action<IMenuBuildingContext> handler);
    void OnDestinationSelected(Func<IDestinationContext, bool> handler);

    // Favorites and travel state (the current player)
    bool IsFavorite(string networkId, string destinationId);
    void ToggleFavorite(string networkId, string destinationId);
    string? GetLastDestination(string networkId);
}

public interface IMapPreview
{
    void Draw(SpriteBatch spriteBatch, Rectangle target, float alpha = 1f); // safe inside draw
    string? Subtitle { get; }
    bool IsPlaceholder { get; }
}

public interface IDestinationCard   // raw-draw mods: resolve outside draw, draw inside a batch
{
    string Label { get; }
    string? Subtitle { get; }
    int Price { get; }
    bool IsFavorite { get; }
    IMapPreview Preview { get; }
    // per-element draws (full layout: pass any rectangle); all safe inside an active SpriteBatch:
    void DrawBackground(SpriteBatch b, Rectangle area, bool hovered = false, float alpha = 1f);
    void DrawLabel(SpriteBatch b, Rectangle area, float alpha = 1f);
    void DrawPreview(SpriteBatch b, Rectangle area, float alpha = 1f);
    void DrawPrice(SpriteBatch b, Rectangle area, bool unaffordable = false, float alpha = 1f);
    void DrawYouAreHere(SpriteBatch b, Rectangle area, float alpha = 1f);
    void DrawFavoriteStar(SpriteBatch b, Rectangle area, float alpha = 1f);
    void Draw(SpriteBatch b, Rectangle bounds, bool hovered = false, float alpha = 1f); // standard tile
}

public interface IMenuBuildingContext
{
    GameLocation Location { get; }
    string NetworkId { get; }
    IReadOnlyList<MinecartDestinationData> Destinations { get; }
    void Add(MinecartDestinationData destination);
    void Remove(string destinationId);
}

public interface IDestinationContext
{
    GameLocation Location { get; }
    string NetworkId { get; }
    MinecartDestinationData Destination { get; }
}
```

## Drawing a preview (the common case)

```csharp
// When your menu opens (NOT in draw): resolve once and keep the handle.
IMapPreview preview = mtm.ResolveDestinationPreview(location, arrivalTile, cardLabel: "Mountain");

// In your menu's draw, inside your SpriteBatch.Begin/End:
preview.Draw(spriteBatch, new Rectangle(x, y, w, h));
```

`IMapPreview.Draw` adapts to **any rectangle** you pass (any size or aspect; it fits/crops and
repositions the marker and subtitle). So display size and shape are entirely yours.

If you only want the raw map image to compose yourself:

```csharp
// Outside draw (it may render on the first call):
Texture2D? map = mtm.GetMapThumbnail(location);
// Draw `map` yourself at any size, source-crop, rotation, etc. Never Dispose it; fetch it
// again rather than caching it (MTM clears the cache on day/season/save changes).
```

### Render size and detail

`GetMapThumbnail(location)` renders per the player's config and caps the texture's longest edge
at 1024 px, which is plenty for cards and panels. For a large or fullscreen display where 1024
would look soft, use the explicit overload:

```csharp
// Up to 4096 px, force detailed (with characters). Outside draw.
Texture2D? big = mtm.GetMapThumbnail(location, maxEdgePixels: 2048, detailed: true, includeCharacters: true);
```

`maxEdgePixels` is clamped to 256..4096. The render is 16 px/tile, so a small map can't exceed
its native size and a very large one (>256 tiles) still tops out at 4096. Each distinct
(location, season, size, detail) combination is cached separately, so pick a few stable sizes
rather than a value that changes every frame. `ResolveDestinationPreview` follows the player's
config; for custom render sizes use `GetMapThumbnail` and compose the preview yourself.

## Menu ownership: let your mod own the UI

If your mod provides its own minecart menu and wants to use MTM purely as a rendering/data
backend, tell MTM to stand down:

```csharp
// when your integration turns on (e.g. GameLaunched):
mtm.SuppressMenu(this.ModManifest.UniqueID, true);
```

While suppressed, MTM never opens its grid menu (it defers, exactly as if its grid menu were
disabled in config), so the two menus don't fight over the minecart. **Every other API method
keeps working**, so your menu can call `GetDestinations` for MTM's filtering and
`ResolveDestinationPreview` / `GetMapThumbnail` for the maps. Call it again with `false` to
hand the menu back. Suppression is tracked per mod id, so multiple mods coordinate cleanly and
MTM stays suppressed while any request is active.

## Destination cards (replicate MTM's tile)

To draw MTM's whole tile (background + label + preview + price + badges), or compose it with your
own dimensions and element placement, use a destination card. Resolve it outside the draw loop,
then draw it in yours.

```csharp
// outside draw (resolves the preview):
IDestinationCard card = mtm.CreateDestinationCard(networkId, destination);

// inside your draw, in an active SpriteBatch - either MTM's standard tile into your bounds:
card.Draw(spriteBatch, bounds);

// ...or full custom layout: call each element into rectangles you choose (text anywhere, etc.):
card.DrawBackground(spriteBatch, bounds);
card.DrawPreview(spriteBatch, new Rectangle(bounds.X + 8, bounds.Y + 8, bounds.Width - 16, 120));
card.DrawLabel(spriteBatch, new Rectangle(bounds.X, bounds.Bottom - 40, bounds.Width, 36));
if (card.Price > 0)    card.DrawPrice(spriteBatch, previewArea);
if (card.IsFavorite)   card.DrawFavoriteStar(spriteBatch, new Rectangle(bounds.Right - 40, bounds.Y + 8, 32, 32));
```

The `Draw*` methods only blit already-resolved art, so they are safe inside a batch;
`CreateDestinationCard` resolves the preview, so call it outside the draw loop. **Declarative /
StardewUI mods** can't call `Draw*` (the framework owns drawing): use the card's read properties
(`Label`, `Price`, `IsFavorite`, `Subtitle`) plus `GetDestinationThumbnail` for the map and
`GetFavoriteStarSprite` for the star, composed in your own widgets.

## Injecting and vetoing stops (network sharing)

Register hooks once, for example at `GameLaunched`. They persist for the session and fire no
matter who opened the menu (a player at a cart, or your own `OpenMenu` call). (When MTM's menu
is suppressed it doesn't open, so these don't fire; do your own injection/veto in that case.)

```csharp
// Add your own stop to a network, hide one, or pull in another network's stops.
mtm.OnMenuBuilding(ctx =>
{
    if (ctx.NetworkId != "Default")
        return;
    ctx.Add(new MinecartDestinationData
    {
        Id = "yourmod.SecretBase",
        DisplayName = "Secret Base",
        TargetLocation = "Custom_YourMod_Base",
        TargetTile = new Point(10, 12),
        Price = 0
    });
    // ctx.Remove("SomeStopId");  // hide a stop
});

// Approve or cancel a trip before it happens.
mtm.OnDestinationSelected(ctx =>
{
    if (ctx.Destination.Id == "yourmod.SecretBase" && !PlayerHasKey())
    {
        Game1.addHUDMessage(new HUDMessage("You need the key.", HUDMessage.error_type));
        return false; // cancel; the menu stays open
    }
    return true;
});
```

`Add` ignores a stop whose `Id`/`TargetLocation` is blank or whose id is already present.
`Remove` is case-insensitive. The order of `Destinations` is the menu order (favorites still
float to the top when the player has favorited stops).

## Method reference

### `GetMapThumbnail(location)` / `GetMapThumbnail(location, maxEdgePixels, detailed, includeCharacters)`
The cached tilemap render for a location, the same texture MTM draws on its cards. `null` if
the location has no map or is too large to render. The no-arg form follows the player's config
and caps at 1024 px; the overload takes explicit size/detail (see
[Render size and detail](#render-size-and-detail)). Renders on the first call, so call it
**outside an active `SpriteBatch`**. Cache-owned: never `Dispose` it. You may hold the reference
(it stays valid for the session, disposed only on return to title), but it goes stale after a
day/season/construction change; call again to pick up current art.

### `GetDestinationThumbnail(location, arrivalTile, zoom)`
The map thumbnail plus a source rectangle zoomed `zoom`x and centered on the arrival tile, as a
`Tuple<Texture2D, Rectangle>`. Lets a plain image widget (for example StardewUI `<image sprite>`,
which accepts `Tuple<Texture2D, Rectangle>`) show the arrival area zoomed in rather than the whole
map, without a custom draw view or reimplementing the crop math. Aspect-preserving; `null` if the
map can't be rendered. Renders per config; call outside an active `SpriteBatch`; texture is
cache-owned. (For the full look including the bouncing marker, use `ResolveDestinationPreview` and
draw the `IMapPreview` yourself.)

### `GetDestinationMarkerOffset(location, arrivalTile, zoom)`
Where the arrival tile sits **within** the crop from `GetDestinationThumbnail` (same arguments), as
a `Vector2` of 0..1 fractions of the crop's width/height. The crop clamps at map edges, so this is
not always `(0.5, 0.5)`: for a stop near a border the crop shifts and the arrival point moves toward
a corner. Multiply by the on-screen size you draw the thumbnail at to place a marker that points at
the real arrival spot instead of the center. `null` in the same cases `GetDestinationThumbnail`
returns `null`. (A static, always-centered marker over the thumbnail will mispoint for edge stops;
this is the hook to fix that.)

### `ResolveDestinationPreview(location, arrivalTile, cardLabel)`
Resolves MTM's full preview (world-map crop with marker, tilemap fallback, region subtitle,
time-of-day tint) into an [`IMapPreview`](#imappreview) handle. May render, so call it
**outside the draw loop**; never returns null. Follows the player's config. `cardLabel` only
drops a subtitle that would repeat it (pass null to keep every subtitle).

### `IMapPreview`
- `Draw(spriteBatch, target, alpha)` : draw the resolved preview into any rectangle. Safe
  inside an active batch.
- `Subtitle` : the area label drawn over the preview, or null.
- `IsPlaceholder` : true when nothing resolved (just the location name on a blank card).

### `GetAvailableNetworks(location)`
The network ids usable at `location` right now (unlock condition passes and at least one valid
destination here). Empty when the world is not loaded.

### `GetDestinations(location, networkId)`
The valid, display-ready destinations for a network, filtered exactly as the menu filters them
(conditions, dedupe, built carts; see [Built carts](#built-carts)). Empty when the network is
unknown, locked, or empty. **Not free** (scans buildings with built carts on); call it when you
build your UI, not every frame. This is the canonical data view: it does **not** include stops
injected via `OnMenuBuilding` (those apply only when a menu is built). The returned
`MinecartDestinationData` objects are MTM's live `Data/Minecarts` references; treat them as
read-only and clone before mutating (see the read-only note near the top).

### `OpenMenu(location, networkId, excludeDestinationId)`
Opens MTM's grid menu for a network. `excludeDestinationId` is the stop being boarded from
(greyed out or hidden, per config). Returns `false` if MTM declined (grid menu disabled,
suppressed, player mounted, or network unknown / locked / empty).

### `SuppressMenu(requestingModId, suppress)` / `IsMenuSuppressed()`
Take over the minecart UI: while any mod has suppressed MTM, its grid menu defers and the rest
of the API keeps working. See [Menu ownership](#menu-ownership-let-your-mod-own-the-ui).

### `OnMenuBuilding(handler)` / `OnDestinationSelected(handler)`
Inject/hide/reorder stops just before the menu shows, and veto a chosen trip. See
[Injecting and vetoing stops](#injecting-and-vetoing-stops-network-sharing). Register once;
handlers persist for the session; a handler that throws is logged and skipped.

### `IsFavorite` / `ToggleFavorite` / `GetLastDestination`
The current player's starred stops and last-ridden destination per network, keyed by
`networkId` + `destinationId` (case-insensitive). Stored per player and per save in MTM's
folder, never in the save file. Safe defaults (false/null/no-op) when no world is loaded.

## Built carts

MTM can synthesize destinations for **player-built minecart buildings** (for example Better
Things' buildable minecart). This is generic: it keys off any building whose `ActionTiles`
run the vanilla `MinecartTransport <network>` action, so no mod is special-cased.

What that means for the API:

- `GetDestinations` and `GetAvailableNetworks` **include** these synthetic stops whenever
  MTM's "Built Carts as Destinations" option is on, so the API matches what the player sees.
- Synthetic stops have an id prefixed `ringlord174.MinecartTravelMenu_Built_`, `Price` 0, and
  a `TargetLocation` + `TargetTile` like any other. They are **not** present in
  `Data/Minecarts`. If you key off ids, treat the prefix as "synthetic"; the id is stable per
  building position but changes if the building moves.
- Rendering works on them unchanged.

## Verifying the API in-game

MTM ships an `mtm_api` SMAPI console command that exercises this surface against your current
location and logs the results:

- `mtm_api` : data + thumbnail + a favorites round-trip + a resolved preview.
- `mtm_api draw` : opens a small menu that draws a preview via `IMapPreview.Draw`.
- `mtm_api open [network]` : calls `OpenMenu`.
- `mtm_api render [pixels] [detailed]` : renders the current map at a chosen size via the
  `GetMapThumbnail` overload and logs the texture dimensions.
- `mtm_api suppress` : toggles `SuppressMenu` (while on, using a cart shows vanilla / another
  mod's menu instead of MTM's grid).
- `mtm_api hooks` : toggles a demo of the hooks - `OnMenuBuilding` injects an "API Demo Stop",
  `OnDestinationSelected` vetoes it and logs every pick.

## Versioning and stability

- The interfaces are **additive-only**: new members may be appended, existing signatures will
  not change within a major version. Copy only the members you use.
- `GetMapThumbnail`/`ResolveDestinationPreview` (no options) and the preview follow the
  player's MTM config so they match MTM's own look; the explicit `GetMapThumbnail` overload is
  there when you need control.
