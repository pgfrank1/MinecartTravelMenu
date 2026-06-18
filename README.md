# Minecart Travel Menu

A [Stardew Valley](https://www.stardewvalley.net/) mod (via [SMAPI](https://smapi.io/)) that replaces the
vanilla minecart destination list with a grid travel menu. Every destination shows its name and a map
preview of where you are going, with the exact arrival spot marked. It is fully controller-friendly, fits
any window size, and works automatically with mods that add minecart destinations.

![Stardew Valley 1.6+](https://img.shields.io/badge/Stardew%20Valley-1.6%2B-2e7d32)
![SMAPI 4.0+](https://img.shields.io/badge/SMAPI-4.0%2B-8e44ad)
![License: MPL-2.0](https://img.shields.io/badge/License-MPL%202.0-blue)

> **Download:** [Minecart Travel Menu on Nexus Mods](https://www.nexusmods.com/stardewvalley/mods/47476)
> (screenshots are on the Nexus page).

## Features

- **Grid menu** with up to 4 columns and 5 rows per page. The grid sizes itself to your destination count
  and window, and reflows live when the window is resized.
- **Stable ordering**: the stop you are boarding from shows as a greyed-out "You are here" card instead of
  vanishing, so destinations keep the same position no matter where you board (vanilla hides it, which
  shuffles the whole list). With several carts in one location, only the cart you are standing at greys out,
  so you can still ride between them. Toggleable.
- **Favorites**: star stops with right-click (or X on a controller). Favorites float to the top rows of the
  grid, and a star button beside the close button switches to a favorites-only view, which can also be your
  default view. Stored per player and per save in the mod folder, never in the save file.
- **Search**: a search box above the grid filters destinations as you type, matching names and region
  labels; controllers get the on-screen keyboard. The menu can also remember your last destination.
- **Built carts as destinations**: constructed minecart buildings (like Better Things' buildable minecart)
  appear as free destinations wherever you placed them, with arrival right beside the cart. Mod data can
  only cover fixed spots; this makes player-placed carts fully two-way.
- **Map previews**: each card shows a snapshot of the destination's actual map, zoomed toward the arrival
  spot and marked with a bouncing arrow. A zoom slider goes from 100% (whole map) up to 600%.
- **World-map art mode**: turn off *Rendered Previews Only* to show the in-game world map instead. Mods that
  ship world-map art (Stardew Valley Expanded, East Scarp, Ridgeside Village, Sunberry Village and more)
  resolve automatically, and world-map art is also the automatic fallback for maps too large to render.
- **Time-of-day tint**: rendered previews of outdoor maps darken with the in-game clock and weather, so a
  night trip looks like night; interiors get a softer version of the same light. Applied while drawing, so
  it costs nothing.
- **Region subtitles**: a small strip over each preview names the area from the world map (for example
  "East Scarp" or "Ridgeside Village"). Hidden when redundant, and can be turned off.
- **Ticket prices** shown on destinations that charge a fee, with unaffordable destinations greyed out.
  Purchases use the vanilla confirmation flow.
- **Quick paging**: left/right arrow buttons with a page indicator, Left/Right arrow keys on keyboard,
  LB/RB on controller, and the mouse scroll wheel. Pages wrap around, and both bindings are remappable.
- **Full controller support**: d-pad/stick navigation between cards, A to select, B to close, with proper
  cursor snapping.

## Requirements

- Stardew Valley 1.6 or later
- [SMAPI](https://smapi.io/) 4.0.0 or later
- [Generic Mod Config Menu](https://www.nexusmods.com/stardewvalley/mods/5098) (optional, for the in-game
  settings UI)

## Installation

1. Install [SMAPI](https://smapi.io/).
2. Download the mod from [Nexus Mods](https://www.nexusmods.com/stardewvalley/mods/47476), or build it from
   source (see below).
3. Unzip into your `Stardew Valley/Mods` folder so you have `Mods/MinecartTravelMenu/manifest.json`.
4. Run the game through SMAPI.

The menu works in singleplayer and multiplayer, including split-screen. It is purely client-side and uses
the vanilla warp logic, so it does not need to be installed by every player.

## Configuration

Install [Generic Mod Config Menu](https://www.nexusmods.com/stardewvalley/mods/5098) to change these in
game, or edit `config.json` in the mod folder. Defaults are in parentheses.

**Menu**

| Option | Default | What it does |
| --- | --- | --- |
| Enable Grid Menu | on | Master switch; off restores the vanilla dialogue (e.g. to rule out a conflict). |
| Show Current Stop | on | Your boarding stop appears greyed out instead of hidden, keeping the grid order stable. |
| Remember Last Destination | off | Reopen on the page of your last stop, and snap to it on a controller. |
| Favorites | on | Star stops with right-click / X. Favorites float to the top; a star button toggles a favorites-only view. |
| Open to Favorites | off | When the network has favorites, open straight into the favorites-only view. |
| Show Search Box | off | A search field above the grid filters destinations as you type. |
| Built Carts as Destinations | on | Player-placed minecart buildings become free destinations. |
| Max Rows Per Page | Auto | Grid rows per page; Auto fits the window, up to 5. |

**Map previews**

| Option | Default | What it does |
| --- | --- | --- |
| Show Map Previews | on | Show a map snippet of each destination under its name. |
| Render Missing Previews | on | Render a live snapshot for destinations that have no world-map data. |
| Rendered Previews Only | on | Always render the actual map instead of using world-map art crops. |
| Rendered Preview Zoom | 200% | 100% letterboxes the whole map; higher crops closer around the arrival spot. |
| Detailed Renders | off | Also draw buildings, trees, objects and characters into snapshots, like a tiny screenshot. |
| Characters in Detailed Renders | on | Include villagers, animals and farmers in detailed snapshots. |
| Time-of-Day Tint | on | Tint rendered previews with the current light and weather. |
| Region Subtitles | on | Name the area from the world map over each preview. |
| World-Map Preview Zoom | 1.0 | Zoom for world-map art previews; 1.0 matches the in-game map screen. |

**Ticket prices**

| Option | Default | What it does |
| --- | --- | --- |
| Show Ticket Prices | on | Show the fare on destinations that charge one. |
| Dim Unaffordable Destinations | on | Grey out fares you cannot currently afford (still selectable). |

**Page navigation**

| Option | Default | What it does |
| --- | --- | --- |
| Previous Page | Left, LeftShoulder | Keys/buttons that flip to the previous page. |
| Next Page | Right, RightShoulder | Keys/buttons that flip to the next page. |

**Logging**

| Option | Default | What it does |
| --- | --- | --- |
| Verbose Logging | off | Write detailed menu/preview diagnostics to the SMAPI log. Enable only when debugging. |

## Console commands

Type these into the SMAPI console.

- `mtm_open [network] [excludeDestinationId]`: open the travel menu from anywhere, handy for trying out
  settings without walking to a cart.
- `mtm_bench [repeats]`: render every destination's map and report per-map time and memory, so you can check
  the cost on your own hardware. For reference, a mid-range PC renders about 25 maps in roughly a quarter of
  a second, once per day; after that everything comes from the cache.
- `mtm_unvisit [list | all | <location name>]`: repair tool for saves that used 1.0.x with Detailed Renders
  enabled, where previewing a map could wrongly mark it as visited (fixed in 1.1.0). `list` shows every
  minecart destination currently marked visited, `all` unmarks them in bulk, or pass one internal location
  name; places you genuinely visit are re-marked the moment you walk in.

## Compatibility

- Works automatically with any mod that adds minecart destinations through the standard `Data/Minecarts`
  asset, including [Integrated Minecarts](https://www.nexusmods.com/stardewvalley/mods/11881) (its
  destination ordering and cross-region warp fix are both respected),
  [East Scarp](https://www.nexusmods.com/stardewvalley/mods/5787),
  [Ridgeside Village](https://www.nexusmods.com/stardewvalley/mods/7286),
  [Sunberry Village](https://www.nexusmods.com/stardewvalley/mods/11111),
  [Frontier Farm](https://www.nexusmods.com/stardewvalley/mods/3753) and more.
- Plays nice with mods that hook map drawing, such as
  [Dynamic Reflections](https://www.nexusmods.com/stardewvalley/mods/12831): rendered previews draw through
  the game's own sprite batch so those mods keep working.
- Compatible with [Smart Horses](https://www.nexusmods.com/stardewvalley/mods/47032): when it is installed
  you can open the grid menu while mounted, and your horse comes along on the trip.
- The menu replaces vanilla via a Harmony prefix on `GameLocation.ShowMineCartMenu` and falls back to
  vanilla on any error or unhandled network. If another mod replaces the minecart menu itself, turn off
  *Enable Grid Menu* to restore vanilla behavior.

## For mod authors

Minecart Travel Menu exposes a public SMAPI mod-provided API so your mod can reuse it: get map previews
and destination cards (with the marker, world-map fallback, and time-of-day tint), query the available
networks and destinations, open the menu, hook into menu building (inject, hide, or reorder stops, for
network sharing) and destination selection (veto a trip), read and toggle favorites, or take over the
minecart UI entirely while still using MTM's rendering.

Get the API after `GameLaunched`:

```cs
var mtm = helper.ModRegistry.GetApi<IMinecartTravelMenuApi>("ringlord174.MinecartTravelMenu");
```

You copy the interface into your own project (SMAPI matches it by structure, so you do not reference MTM's
DLL). See [`Api/README.md`](Api/README.md) for the full interface, the draw-thread rules, and worked examples.

## Building from source

1. Clone this repository.
2. Install the .NET 6 SDK. The [`Pathoschild.Stardew.ModBuildConfig`](https://github.com/Pathoschild/SMAPI/blob/develop/docs/technical/mod-package.md)
   NuGet package locates your game automatically; set the `GamePath` build property if it cannot.
3. Build:

   ```sh
   dotnet build -c Release
   ```

   A debug build deploys the mod into your game's `Mods` folder; the release build also writes a packaged
   zip to `bin/Release/net6.0/`.

### Project layout

The source is grouped by area to make it easier to navigate:

- `Api/` — the public mod API: the interface, its implementation, and the hook dispatch (plus `README.md`, the API reference).
- `Menu/` — the grid menu and the destination-card drawing.
- `Rendering/` — map snapshot rendering and the thumbnail cache.
- `Patches/` — the Harmony patches.
- `Integrations/` — Generic Mod Config Menu support.
- `Framework/` — the config model and travel-state (favorites/last-destination) storage.
- `ModEntry.cs` — the SMAPI entry point.

## Translations

Ships with English, German, Spanish, French, Hungarian, Italian, Japanese, Korean, Portuguese (BR),
Russian, Turkish and Chinese (Simplified). The non-English translations are machine-assisted; corrections
from native speakers are very welcome (open an issue or PR, or comment on the Nexus page). See the
[`i18n`](i18n) folder.

## License

Released under the [Mozilla Public License 2.0](LICENSE).
