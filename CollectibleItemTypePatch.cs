using HarmonyLib;

namespace DeepSpacePawn
{
    // Game item type names resolve through the game's mechanic-localization
    // table. Give our private type id a stable Chinese display label so it
    // appears in the same bracketed type row as vanilla item types.
    [HarmonyPatch(typeof(TypeHelper), nameof(TypeHelper.GetTypeDisplayName), typeof(string))]
    internal static class CollectibleItemTypePatch
    {
        [HarmonyPostfix]
        private static void AfterGetTypeDisplayName(string __0, ref string __result)
        {
            if (__0 == CollectibleItems.CollectibleItemType)
                __result = ModText.Get("type_collectible");
        }
    }
}
