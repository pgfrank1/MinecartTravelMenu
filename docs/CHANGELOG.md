1.1.1
- Split-screen: favorites and last-destination are now tracked per player, so local co-op players keep their own stars. Existing favorites carry over to the main player automatically.
- Map previews refresh on their own when another mod changes a map during play (for example a Content Patcher edit), instead of waiting for the next day.
- Smart Horses compatibility: with Smart Horses installed you can open the grid menu while mounted, and your horse comes along on the trip.
- Added a public mod API so other mods can reuse the map previews, destination data, favorites, and menu, or provide their own minecart UI. See Api/README.md.
- Stability fixes around preview rendering and the new API.

1.1.0
- Built carts as destinations: constructed minecart buildings (like Better Things' buildable minecart) now appear as free destinations wherever they were placed, with arrival right beside the cart and the map preview marking the actual spot. Content pack data can't know where you place a building, so packs could only cover fixed locations; this closes that gap. Stops near an existing destination are skipped to avoid duplicates; toggleable via Built Carts as Destinations.
- Fixed: with Detailed Renders enabled, rendering a preview marked that map as visited in the save, which could unlock visit-gated content early (for example Integrated Minecarts' Summit Farm and Grampleton Fields stops). A new mtm_unvisit console command repairs affected saves: 'mtm_unvisit list' shows every minecart destination marked visited, 'mtm_unvisit all' unmarks them in bulk (walking somewhere re-marks it, so genuinely-frequented places restore themselves), or unmark one by name.
- Favorites: right-click a stop (or press X on a controller) to star it. Favorites float to the top rows of the grid, and a star button beside the close button switches to a favorites-only view; the Open to Favorites option makes that view the default when you have favorites. Stored per save in a JSON file in the mod folder, never in the save file.
- Search box above the grid filters destinations as you type, matching names and region labels; on a controller, selecting it opens the on-screen keyboard. Off by default; enable via Show Search Box.
- Remember Last Destination (off by default): reopening the menu lands on the page of your last stop, and snaps to it on a controller.
- Detailed Renders can now exclude villagers, animals and farmers via Characters in Detailed Renders, for scenery-only snapshots.
- The time-of-day tint now also dims interior previews with a softer version of the outdoor light.

1.0.1
- The stop you're boarding from now shows as a greyed-out "You are here" card instead of being hidden, so destinations keep the same grid position no matter where you board (Show Current Stop, on by default). Vanilla hides the current stop, which shuffles the list order per location. Detection uses the cart's own exclude hint, or the nearest stop targeting your current location; with several carts in one location, only the one you're standing at greys out, so you can still ride between them.

1.0.0
Initial release.

- Grid travel menu replacing the vanilla minecart destination list: up to 4x5 cards per page, sized to content and window, with live reflow on window resize.
- Map preview on every card with a marker on the exact arrival spot: rendered snapshots of the actual maps by default (zoom 100% to 600%), or world-map art crops via the Rendered Previews Only toggle; world-map art is also the fallback for unrenderable maps, and mods' map art resolves automatically.
- Optional Detailed Renders setting draws buildings, trees, placed objects and characters into the snapshots, like a tiny screenshot (off by default).
- Time-of-day tint on rendered previews of outdoor maps (tracks the clock and weather live, at zero render cost).
- Region subtitles over previews, hidden when redundant and toggleable in config.
- Ticket prices shown on paid destinations, with unaffordable ones greyed out; purchases use the vanilla confirmation flow.
- Paging via arrow buttons with a page indicator, Left/Right keys, controller bumpers (both remappable) and the scroll wheel; pages wrap around.
- Full controller support with cursor snapping; A selects, B closes.
- Works with any mod that adds destinations through Data/Minecarts, including Integrated Minecarts (ordering and warp fix respected), East Scarp (including its bus network), Ridgeside Village, Sunberry Village and Frontier Farm.
- Generic Mod Config Menu support; 12 languages; mtm_open and mtm_bench console commands.