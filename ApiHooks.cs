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
        private static readonly List<Action<IMenuBuildingContext>> MenuBuildingHandlers = new();
        private static readonly List<Func<IDestinationContext, bool>> DestinationSelectedHandlers = new();

        public static void AddMenuBuilding(Action<IMenuBuildingContext> handler)
        {
            if (handler != null)
                MenuBuildingHandlers.Add(handler);
        }

        public static void AddDestinationSelected(Func<IDestinationContext, bool> handler)
        {
            if (handler != null)
                DestinationSelectedHandlers.Add(handler);
        }

        // Menu suppression: a mod can ask MTM to stand down (defer its grid menu) so it can own the
        // minecart UI while still using MTM's rendering/data. Tracked per mod id; MTM stays
        // suppressed while any request is active.
        private static readonly HashSet<string> MenuSuppressors = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>True while any mod has asked MTM to stand down (see SuppressMenu on the API).</summary>
        public static bool IsMenuSuppressed => MenuSuppressors.Count > 0;

        public static void SetMenuSuppressed(string modId, bool suppress)
        {
            if (string.IsNullOrWhiteSpace(modId))
                return;
            if (suppress)
                MenuSuppressors.Add(modId);
            else
                MenuSuppressors.Remove(modId);
        }

        /// <summary>Let registered mods add / remove / reorder stops just before the menu shows.
        /// Mutates <paramref name="destinations"/> in place.</summary>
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

        /// <summary>Ask registered mods whether the trip may proceed; <c>false</c> = vetoed.</summary>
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

        private sealed class MenuBuildingContext : IMenuBuildingContext
        {
            private readonly List<MinecartDestinationData> destinations;

            public MenuBuildingContext(GameLocation location, string networkId, List<MinecartDestinationData> destinations)
            {
                this.Location = location;
                this.NetworkId = networkId;
                this.destinations = destinations;
            }

            public GameLocation Location { get; }
            public string NetworkId { get; }
            public IReadOnlyList<MinecartDestinationData> Destinations => this.destinations;

            public void Add(MinecartDestinationData destination)
            {
                if (destination == null || string.IsNullOrWhiteSpace(destination.Id) || string.IsNullOrWhiteSpace(destination.TargetLocation))
                    return;
                if (this.destinations.Any(d => string.Equals(d.Id, destination.Id, StringComparison.OrdinalIgnoreCase)))
                    return;
                this.destinations.Add(destination);
            }

            public void Remove(string destinationId)
            {
                if (!string.IsNullOrEmpty(destinationId))
                    this.destinations.RemoveAll(d => string.Equals(d.Id, destinationId, StringComparison.OrdinalIgnoreCase));
            }
        }

        private sealed class DestinationContext : IDestinationContext
        {
            public DestinationContext(GameLocation location, string networkId, MinecartDestinationData destination)
            {
                this.Location = location;
                this.NetworkId = networkId;
                this.Destination = destination;
            }

            public GameLocation Location { get; }
            public string NetworkId { get; }
            public MinecartDestinationData Destination { get; }
        }
    }
}
