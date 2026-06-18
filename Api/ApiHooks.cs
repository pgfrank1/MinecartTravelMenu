using System;
using System.Collections.Generic;
using System.Linq;
using StardewValley;
using StardewValley.GameData.Minecarts;

namespace MinecartTravelMenu
{
    /// <summary>Registry and dispatch for the API's menu hooks (<c>OnMenuBuilding</c>,
    /// <c>OnDestinationSelected</c>). Static because consumers register once per session through
    /// the API, while it is the menu that fires the hooks; both sides need the same handler lists.
    /// Each handler is isolated: one that throws is logged and skipped, never breaking the menu or
    /// another mod's handler.</summary>
    internal static class ApiHooks
    {
        /// <summary>Stores all registered handlers for the menu building event, invoked when a minecart menu is constructed to allow modifications to the destination list.</summary>
        private static readonly List<Action<IMenuBuildingContext>> MenuBuildingHandlers = new();

        /// <summary>Stores handlers registered via the API to respond when a destination is selected, with each handler able to inspect the destination context and return whether to allow the selection.</summary>
        private static readonly List<Func<IDestinationContext, bool>> DestinationSelectedHandlers = new();

        /// <summary>Registers a handler to be called when the minecart menu is being built.
        /// The handler receives a context with the current location, network, and destination list.</summary>
        /// <param name="handler">The callback to invoke during menu building. Will not be registered if null.</param>
        public static void AddMenuBuilding(Action<IMenuBuildingContext> handler)
        {
            if (handler != null)
                MenuBuildingHandlers.Add(handler);
        }

        /// <summary>Registers a handler to be called when a destination is selected from the minecart menu.
        /// The handler receives a context with the current location, network, and selected destination.</summary>
        /// <param name="handler">The callback to invoke when a destination is selected. Returns true to cancel the travel. Will not be registered if null.</param>
        public static void AddDestinationSelected(Func<IDestinationContext, bool> handler)
        {
            if (handler != null)
                DestinationSelectedHandlers.Add(handler);
        }

        // Menu suppression: a mod can ask MTM to stand down (defer its grid menu) so it can own the
        // minecart UI while still using MTM's rendering/data. Tracked per mod id; MTM stays
        // suppressed while any request is active.
        /// <summary>Tracks mod IDs that have requested menu suppression, preventing MTM from showing its minecart menu while any entries exist.</summary>
        private static readonly HashSet<string> MenuSuppressors = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Gets a value indicating whether the minecart travel menu is currently suppressed by one or more mods.
        /// </summary>
        /// <value>
        /// <c>true</c> if at least one mod has requested menu suppression; otherwise, <c>false</c>.
        /// </value>
        public static bool IsMenuSuppressed => MenuSuppressors.Count > 0;

        /// <summary>Controls whether the minecart menu should be suppressed for a specific mod.
        /// When suppressed by any mod, MTM defers its grid menu and allows the requesting mod to handle the minecart UI.</summary>
        /// <param name="modId">The unique identifier of the mod requesting suppression. Ignored if null or whitespace.</param>
        /// <param name="suppress">True to suppress the menu, false to restore it for this mod.</param>
        public static void SetMenuSuppressed(string modId, bool suppress)
        {
            if (string.IsNullOrWhiteSpace(modId))
                return;
            if (suppress)
                MenuSuppressors.Add(modId);
            else
                MenuSuppressors.Remove(modId);
        }

        /// <summary>Invokes all registered menu building handlers, allowing them to modify the destination list before the menu is displayed.
        /// Executes each handler in sequence, catching and logging any exceptions without interrupting other handlers.</summary>
        /// <param name="location">The game location where the minecart menu is being opened.</param>
        /// <param name="networkId">The identifier of the minecart network being accessed.</param>
        /// <param name="destinations">The list of available minecart destinations that handlers can modify in place.</param>
        public static void RaiseMenuBuilding(GameLocation location, string networkId, List<MinecartDestinationData> destinations)
        {
            if (MenuBuildingHandlers.Count == 0)
                return;
            var context = new MenuBuildingContext(location, networkId, destinations);
            foreach (Action<IMenuBuildingContext> handler in MenuBuildingHandlers.ToArray())
            {
                try
                {
                    handler(context);
                }
                catch (Exception ex)
                {
                    ModEntry.Diag($"A mod's OnMenuBuilding handler threw (ignored): {ex}");
                }
            }
        }

        /// <summary>Invokes all registered destination selection handlers to determine if the selected minecart destination should be allowed.
        /// Returns true if all handlers approve or if no handlers are registered. Returns false if any handler vetoes the destination.</summary>
        /// <param name="location">The game location where the minecart travel is initiated.</param>
        /// <param name="networkId">The identifier of the minecart network being used.</param>
        /// <param name="destination">The destination data for the selected minecart stop.</param>
        /// <return>True if the destination selection is approved by all handlers; false if any handler vetoes the selection.</return>
        public static bool RaiseDestinationSelected(GameLocation location, string networkId, MinecartDestinationData destination)
        {
            if (DestinationSelectedHandlers.Count == 0)
                return true;
            var context = new DestinationContext(location, networkId, destination);
            foreach (Func<IDestinationContext, bool> handler in DestinationSelectedHandlers.ToArray())
            {
                try
                {
                    if (!handler(context))
                        return false;
                }
                catch (Exception ex)
                {
                    ModEntry.Diag($"A mod's OnDestinationSelected handler threw (ignored, treated as allow): {ex}");
                }
            }
            return true;
        }

        /// <summary>Implementation of <c>IMenuBuildingContext</c> passed to menu building event handlers.
        /// Provides access to the current minecart network and location information, along with the
        /// mutable list of destinations that will be shown in the menu. Handlers can add or remove
        /// destinations to customize the menu before it displays to the player.</summary>
        private sealed class MenuBuildingContext : IMenuBuildingContext
        {
            /// <summary>The mutable list of destinations that will be displayed in the minecart travel menu, which can be modified by event handlers to add or remove destinations before the menu is shown.</summary>
            private readonly List<MinecartDestinationData> destinations;

            /// <summary>Constructor for the menu building context. Initializes a new context instance with the
            /// specified location, network identifier, and list of destinations for the minecart menu.</summary>
            /// <param name="location">The game location where the minecart menu is being opened.</param>
            /// <param name="networkId">The identifier of the minecart network being accessed.</param>
            /// <param name="destinations">The mutable list of destination data that will populate the menu.</param>
            public MenuBuildingContext(GameLocation location, string networkId, List<MinecartDestinationData> destinations)
            {
                this.Location = location;
                this.NetworkId = networkId;
                this.destinations = destinations;
            }

            /// <summary>The game location where the minecart menu is being opened from.</summary>
            public GameLocation Location { get; }

            /// <summary>Gets the unique identifier for the minecart network being accessed at the current location.</summary>
            public string NetworkId { get; }

            /// <summary>Gets a read-only list of all minecart destinations that will be displayed in the menu for the current network.</summary>
            public IReadOnlyList<MinecartDestinationData> Destinations => this.destinations;

            /// <summary>Adds a new minecart destination to the menu if it is valid and not already present.
            /// The destination will be ignored if it is null, has an empty Id, has an empty TargetLocation, or if a destination with the same Id already exists.</summary>
            /// <param name="destination">The minecart destination data to add to the menu.</param>
            public void Add(MinecartDestinationData destination)
            {
                if (destination == null || string.IsNullOrWhiteSpace(destination.Id) || string.IsNullOrWhiteSpace(destination.TargetLocation))
                    return;
                if (this.destinations.Any(d => string.Equals(d.Id, destination.Id, StringComparison.OrdinalIgnoreCase)))
                    return;
                this.destinations.Add(destination);
            }

            /// <summary>Removes all destinations with the specified identifier from the menu's destination list.</summary>
            /// <param name="destinationId">The identifier of the destination(s) to remove. If null or empty, no action is taken.</param>
            public void Remove(string destinationId)
            {
                if (!string.IsNullOrEmpty(destinationId))
                    this.destinations.RemoveAll(d => string.Equals(d.Id, destinationId, StringComparison.OrdinalIgnoreCase));
            }
        }

        /// <summary>
        /// Internal implementation of <c>IDestinationContext</c> that provides context information when a minecart destination is selected. Immutable snapshot capturing the player's current location, the minecart network being used, and the destination data for where the player is traveling to. Instances are created during destination selection events and passed to registered handlers for validation or custom logic before allowing the travel action to proceed.
        /// </summary>
        private sealed class DestinationContext : IDestinationContext
        {
            /// <summary>Implementation of IDestinationContext that provides information about a minecart destination selection event.
            /// Contains the current game location, the minecart network identifier, and the destination data that was selected.</summary>
            public DestinationContext(GameLocation location, string networkId, MinecartDestinationData destination)
            {
                this.Location = location;
                this.NetworkId = networkId;
                this.Destination = destination;
            }

            /// <summary>Gets the game location from which the minecart destination was selected.</summary>
            public GameLocation Location { get; }

            /// <summary>The unique identifier of the minecart network being used for this destination selection.</summary>
            public string NetworkId { get; }

            /// <summary>Gets the minecart destination data for the selected destination.</summary>
            public MinecartDestinationData Destination { get; }
        }
    }
}
