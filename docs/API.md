# Minecart Travel Menu: mod API

Minecart Travel Menu (MTM) exposes a SMAPI mod-provided API so other mods can reuse its
map/thumbnail rendering, query the minecart network the way the menu sees it, open the grid
menu, and read the current player's travel preferences.

- **Unique ID:** `ringlord174.MinecartTravelMenu`
- **Interfaces:** [`IMinecartTravelMenuApi`](../IMinecartTravelMenuApi.cs) and `IMapPreview`
- **Status:** Phase 1 (read + render + open). Phase 2 hooks (destination injection, travel
  veto) are planned; see [Roadmap](#roadmap-phase-2).

## How SMAPI mod APIs work (read this first)

SMAPI hands consumers a **proxy**, not MTM's real object. You copy the interface into your
own project and SMAPI matches it by structure. Two consequences shape the whole API:

1. **You copy the interfaces.** Paste both `IMinecartTravelMenuApi` and `IMapPreview` from
   [IMinecartTravelMenuApi.cs](../IMinecartTravelMenuApi.cs) into your mod (you may trim the
   doc comments). You do **not** reference MTM's DLL.
2. **Only shared types cross the boundary.** Every parameter and return type here is a BCL,
   MonoGame (`Texture2D`, `Rectangle`, `Point`, `Vector2`, `SpriteBatch`), or Stardew type
   (`GameLocation`, `MinecartDestinationData`), or one of MTM's own public API interfaces
   (`IMapPreview`), which SMAPI proxies too.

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
// 1. Copy IMinecartTravelMenuApi and IMapPreview into your project.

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
    IMapPreview ResolveDestinationPreview(GameLocation location, Point arrivalTile, string? cardLabel = null);

    // Query data + open the menu
    IReadOnlyList<string> GetAvailableNetworks(GameLocation location);
    IReadOnlyList<MinecartDestinationData> GetDestinations(GameLocation location, string networkId);
    bool OpenMenu(GameLocation location, string networkId, string? excludeDestinationId = null);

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
```

## Drawing a preview (the common case)

```csharp
// When your menu opens (NOT in draw): resolve once and keep the handle.
IMapPreview preview = mtm.ResolveDestinationPreview(location, arrivalTile, cardLabel: "Mountain");

// In your menu's draw, inside your SpriteBatch.Begin/End:
preview.Draw(spriteBatch, new Rectangle(x, y, w, h));
```

Or, if you only want the raw map image to compose yourself:

```csharp
// Outside draw (it may render on the first call):
Texture2D? map = mtm.GetMapThumbnail(location);
// Then draw `map` yourself in your own batch. Never Dispose it; fetch it again rather than
// caching it (MTM clears the cache on day/season/save changes).
```

## Method reference

### `GetMapThumbnail(location)`
The cached tilemap render for a location, the same texture MTM draws on its cards
(tiles-only or detailed, following MTM's config and the current season). `null` if the
location has no map or is too large to render. Renders on the first call, so call it
**outside an active `SpriteBatch`** (see [the draw-thread rule](#the-draw-thread-rule-important)).
Cache-owned: never `Dispose` it; do not keep the reference across day/season/save changes.

### `ResolveDestinationPreview(location, arrivalTile, cardLabel)`
Resolves MTM's full preview for a location + arrival tile (world-map crop with a bouncing
marker, a live tilemap snapshot where there is no world-map data, an optional region
subtitle, and the time-of-day tint), returning an [`IMapPreview`](#imappreview) handle. May
render, so call it **outside the draw loop**; never returns null. `cardLabel` is the title
you draw beside the preview, used only to drop a region subtitle that would just repeat it
(pass null to keep every subtitle).

### `IMapPreview`
- `Draw(spriteBatch, target, alpha)` : draw the resolved preview into `target`. Safe inside
  an active `SpriteBatch` (it only draws textures and text).
- `Subtitle` : the area label drawn over the preview, or null.
- `IsPlaceholder` : true when nothing resolved and the preview is just the location name on
  a blank card.

### `GetAvailableNetworks(location)`
The network ids usable at `location` right now: each network whose unlock condition passes
and that has at least one valid destination here, computed the way the menu computes it.
Empty when the world is not loaded.

### `GetDestinations(location, networkId)`
The valid, display-ready destinations for a network, filtered exactly as the menu filters
them (per-destination GameStateQuery conditions, id/target sanity, de-duplication, and
built-cart synthesis; see [Built carts](#built-carts)). Empty when the network is unknown,
locked, or has no usable stops.

- **Not free.** With built carts enabled it scans every location's buildings. Call it when
  you build or refresh your UI, not every frame; cache the result.

### `OpenMenu(location, networkId, excludeDestinationId)`
Opens MTM's grid menu for a network, as if the player used a cart there. `excludeDestinationId`
is the stop being boarded from (greyed out or hidden, per config), matching the vanilla
`ShowMineCartMenu` hint. Returns `false` if MTM declined (grid menu disabled in config,
player mounted, or network unknown / locked / empty), in which case nothing opens.

### `IsFavorite` / `ToggleFavorite` / `GetLastDestination`
The current player's starred stops and last-ridden destination per network, keyed by
`networkId` + `destinationId`. Stored per player and per save in MTM's folder, never in the
save file. Keys are case-insensitive. These return safe defaults (false/null/no-op) when no
world is loaded.

## Built carts

MTM can synthesize destinations for **player-built minecart buildings** (for example Better
Things' buildable minecart). This is generic: it keys off any building whose `ActionTiles`
run the vanilla `MinecartTransport <network>` action, so no mod is special-cased.

What that means for the API:

- `GetDestinations` and `GetAvailableNetworks` **include** these synthetic stops whenever
  MTM's "Built Carts as Destinations" option is on, so the API matches what the player sees.
- Synthetic stops have an id prefixed `ringlord174.MinecartTravelMenu_Built_`, `Price` 0, and
  a `TargetLocation` + `TargetTile` like any other. They are **not** present in
  `Data/Minecarts`. If you key off ids (favorites, filtering), treat the prefix as
  "synthetic"; the id is stable per building position but changes if the building moves.
- Rendering (`GetMapThumbnail`, `ResolveDestinationPreview`) works on them unchanged.

## Verifying the API in-game

MTM ships an `mtm_api` SMAPI console command that exercises this surface against your current
location and logs the results: `mtm_api` (data + thumbnail + a favorites round-trip + a
resolved preview), `mtm_api draw [seconds]` (an on-screen `IMapPreview.Draw` overlay), and
`mtm_api open [network]` (`OpenMenu`).

## Versioning and stability

- The interfaces are **additive-only**: new members may be appended, existing signatures will
  not change within a major version. Copy only the members you use.
- Behavior follows the player's MTM config (zoom, detail, tint, built carts, and so on); the
  API deliberately has no per-call render options in Phase 1 so previews match MTM's own
  look. If you need explicit control, open an issue.

## Roadmap (Phase 2)

Planned, not yet available. Listed here so you can plan around it; signatures may change
before release.

- **`OnMenuBuilding(Action<IMenuBuildingContext>)`** : called every time a menu is built,
  before it shows, with the location, network id, and a mutable destination set
  (`Add`/`Remove`). One hook for injecting stops, hiding stops, reordering, or pulling in
  another network's stops (the "network sharing" use case). Fires no matter who opened the
  menu (player cart or `OpenMenu`).
- **`OnDestinationSelected(Func<IDestinationContext, bool>)`** : called when a destination is
  picked, before any ticket prompt or warp; return `false` to cancel the trip.

These are registration-method style (you pass a delegate) rather than C# `event`s, because
delegate arguments proxy more reliably across SMAPI than proxied events.
