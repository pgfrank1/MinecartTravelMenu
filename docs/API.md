# Minecart Travel Menu: mod API

Minecart Travel Menu (MTM) exposes a SMAPI mod-provided API so other mods can reuse its
map/thumbnail rendering, query the minecart network the way the menu sees it, open the grid
menu, inject or veto stops, and read the current player's travel preferences.

- **Unique ID:** `ringlord174.MinecartTravelMenu`
- **Interfaces:** [`IMinecartTravelMenuApi`](../IMinecartTravelMenuApi.cs) plus the small
  interfaces it uses: `IMapPreview`, `IMenuBuildingContext`, `IDestinationContext`.

## How SMAPI mod APIs work (read this first)

SMAPI hands consumers a **proxy**, not MTM's real object. You copy the interfaces into your
own project and SMAPI matches them by structure. Two consequences shape the whole API:

1. **You copy the interfaces.** Paste `IMinecartTravelMenuApi`, `IMapPreview`,
   `IMenuBuildingContext`, and `IDestinationContext` from
   [IMinecartTravelMenuApi.cs](../IMinecartTravelMenuApi.cs) into your mod (you may trim the
   doc comments). You do **not** reference MTM's DLL.
2. **Only shared types cross the boundary.** Every parameter and return type here is a BCL,
   MonoGame (`Texture2D`, `Rectangle`, `Point`, `Vector2`, `SpriteBatch`), or Stardew type
   (`GameLocation`, `MinecartDestinationData`), or one of MTM's own public API interfaces,
   which SMAPI proxies too.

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
    IMapPreview ResolveDestinationPreview(GameLocation location, Point arrivalTile, string? cardLabel = null);

    // Query data + open the menu
    IReadOnlyList<string> GetAvailableNetworks(GameLocation location);
    IReadOnlyList<MinecartDestinationData> GetDestinations(GameLocation location, string networkId);
    bool OpenMenu(GameLocation location, string networkId, string? excludeDestinationId = null);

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

Or, if you only want the raw map image to compose yourself:

```csharp
// Outside draw (it may render on the first call):
Texture2D? map = mtm.GetMapThumbnail(location);
// Then draw `map` yourself in your own batch. Never Dispose it; fetch it again rather than
// caching it (MTM clears the cache on day/season/save changes).
```

## Injecting and vetoing stops (network sharing)

Register hooks once, for example at `GameLaunched`. They persist for the session and fire no
matter who opened the menu (a player at a cart, or your own `OpenMenu` call).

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

### `GetMapThumbnail(location)`
The cached tilemap render for a location, the same texture MTM draws on its cards. `null` if
the location has no map or is too large to render. Renders on the first call, so call it
**outside an active `SpriteBatch`**. Cache-owned: never `Dispose` it; do not keep the
reference across day/season/save changes.

### `ResolveDestinationPreview(location, arrivalTile, cardLabel)`
Resolves MTM's full preview (world-map crop with marker, tilemap fallback, region subtitle,
time-of-day tint) into an [`IMapPreview`](#imappreview) handle. May render, so call it
**outside the draw loop**; never returns null. `cardLabel` only drops a subtitle that would
repeat it (pass null to keep every subtitle).

### `IMapPreview`
- `Draw(spriteBatch, target, alpha)` : draw the resolved preview. Safe inside an active batch.
- `Subtitle` : the area label drawn over the preview, or null.
- `IsPlaceholder` : true when nothing resolved (just the location name on a blank card).

### `GetAvailableNetworks(location)`
The network ids usable at `location` right now (unlock condition passes and at least one
valid destination here). Empty when the world is not loaded.

### `GetDestinations(location, networkId)`
The valid, display-ready destinations for a network, filtered exactly as the menu filters
them (conditions, dedupe, built carts; see [Built carts](#built-carts)). Empty when the
network is unknown, locked, or empty. **Not free** (scans buildings with built carts on);
call it when you build your UI, not every frame. This is the canonical data view: it does
**not** include stops injected via `OnMenuBuilding` (those apply only when a menu is built).

### `OpenMenu(location, networkId, excludeDestinationId)`
Opens MTM's grid menu for a network. `excludeDestinationId` is the stop being boarded from
(greyed out or hidden, per config). Returns `false` if MTM declined (grid menu disabled,
player mounted, or network unknown / locked / empty).

### `OnMenuBuilding(handler)`
Registers a handler called every time the grid menu is built, just before it shows, for any
opener. Mutate the `IMenuBuildingContext` (`Add` / `Remove`) to inject, hide, or reorder
stops. Register once; handlers persist for the session. A handler that throws is logged and
skipped.

### `OnDestinationSelected(handler)`
Registers a handler called when the player picks a destination, before any ticket prompt or
warp. Return `false` to cancel the trip (the menu stays open). The first handler to veto
wins. A handler that throws is logged and skipped (treated as "allow").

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
- Rendering (`GetMapThumbnail`, `ResolveDestinationPreview`) works on them unchanged.

## Verifying the API in-game

MTM ships an `mtm_api` SMAPI console command that exercises this surface against your current
location and logs the results:

- `mtm_api` : data + thumbnail + a favorites round-trip + a resolved preview.
- `mtm_api draw` : opens a small menu that draws a preview via `IMapPreview.Draw`.
- `mtm_api open [network]` : calls `OpenMenu`.
- `mtm_api hooks` : toggles a demo of the hooks - `OnMenuBuilding` injects an "API Demo Stop",
  `OnDestinationSelected` vetoes it and logs every pick. Open a minecart menu to see it.

## Versioning and stability

- The interfaces are **additive-only**: new members may be appended, existing signatures will
  not change within a major version. Copy only the members you use.
- Behavior follows the player's MTM config (zoom, detail, tint, built carts, and so on); the
  rendering API deliberately has no per-call render options so previews match MTM's own look.
  If you need explicit control, open an issue.
