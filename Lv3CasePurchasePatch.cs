using HarmonyLib;

namespace DeepSpacePawn
{
    // Ordinary purchases and wholesale negotiations both settle through this
    // method, before any optional attempt to move the bought item into storage.
    [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.OnItemBought))]
    internal static class Lv3CasePurchasePatch
    {
        [HarmonyPostfix]
        internal static void AfterPurchase(GameItem __0)
        {
            Tier3CaseRecruitment.NotifyLv3CasePurchased(__0);
        }
    }
}
