using HarmonyLib;
using StardewModdingAPI;
using StardewValley;

namespace MinecartTravelMenu
{
    internal static class Patches
    {
        public static void ApplyAll(Harmony harmony)
        {
            harmony.Patch(
                original: AccessTools.Method(typeof(GameLocation), nameof(GameLocation.ShowMineCartMenu)),
                prefix: new HarmonyMethod(typeof(Patches), nameof(ShowMineCartMenu_Prefix))
            );
            ModEntry.Diag("Patched GameLocation.ShowMineCartMenu (prefix).");
        }

        /// <summary>Open the grid menu instead of the vanilla paged dialogue. Defers to
        /// vanilla (return true) for every edge case so locked/invalid/empty networks keep
        /// their exact vanilla messages, and on any unexpected error.</summary>
        private static bool ShowMineCartMenu_Prefix(GameLocation __instance, string networkId, string excludeDestinationId)
        {
            try
            {
                return !MinecartMenu.TryOpen(__instance, networkId, excludeDestinationId);
            }
            catch (Exception ex)
            {
                ModEntry.Instance.Monitor.Log($"Custom minecart menu failed; falling back to vanilla. Error:\n{ex}", LogLevel.Error);
                return true;
            }
        }
    }
}
