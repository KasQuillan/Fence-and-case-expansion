using System;
using System.Collections.Generic;
using HarmonyLib;

namespace DeepSpacePawn
{
    // CheckSoldContraband settles each item separately. Scale only the new
    // entries from our collector's collectible trade, after vanilla faction
    // and starting-perk modifiers have been applied by CommitCrime.
    [HarmonyPatch(typeof(SecData), nameof(SecData.CheckSoldContraband))]
    internal static class CollectibleTradeCrimePatch
    {
        internal const double EvidenceMultiplier = 0.15;
        private const string BuyerId = "dsp_collectible_buyer";
        private static readonly string[] TradeCrimes = { "FENCING", "CONTRABAND_TRAFFICKING" };
        private static bool errorLogged;

        internal sealed class TradeSnapshot
        {
            internal readonly Dictionary<string, Balance> Before = new Dictionary<string, Balance>();
        }

        internal struct Balance
        {
            internal int Current;
            internal int Total;
        }

        [HarmonyPrefix]
        internal static void BeforeTrade(SecData __instance, GameItem __0, StoreClient __1, out TradeSnapshot __state)
        {
            __state = null;
            if (__instance == null || __0 == null || __1 == null
                || __1.identifier != BuyerId || !IsCollectible(__0.identifier))
                return;

            try
            {
                if (__instance.crimeTypes == null || __instance.crimeAmount == null
                    || __instance.crimeAmountTotal == null)
                    return;

                var snapshot = new TradeSnapshot();
                foreach (string crime in TradeCrimes)
                {
                    int index = __instance.crimeTypes.IndexOf(crime);
                    snapshot.Before.Add(crime, new Balance
                    {
                        Current = index >= 0 && index < __instance.crimeAmount.Count
                            ? __instance.crimeAmount[index] : 0,
                        Total = index >= 0 && index < __instance.crimeAmountTotal.Count
                            ? __instance.crimeAmountTotal[index] : 0
                    });
                }
                __state = snapshot;
            }
            catch (Exception exception)
            {
                LogError(exception);
            }
        }

        [HarmonyPostfix]
        internal static void AfterTrade(SecData __instance, TradeSnapshot __state)
        {
            if (__state == null || __instance == null)
                return;

            try
            {
                foreach (KeyValuePair<string, Balance> entry in __state.Before)
                {
                    int index = __instance.crimeTypes.IndexOf(entry.Key);
                    if (index < 0 || index >= __instance.crimeAmount.Count
                        || index >= __instance.crimeAmountTotal.Count)
                        continue;

                    __instance.crimeAmount[index] = ScaleIncrease(entry.Value.Current, __instance.crimeAmount[index]);
                    __instance.crimeAmountTotal[index] = ScaleIncrease(entry.Value.Total, __instance.crimeAmountTotal[index]);
                }
            }
            catch (Exception exception)
            {
                // Evidence adjustment must never break the underlying sale.
                LogError(exception);
            }
        }

        private static int ScaleIncrease(int before, int after)
        {
            long increase = (long)after - before;
            return increase <= 0 ? after
                : (int)(before + Math.Round(increase * EvidenceMultiplier, MidpointRounding.AwayFromZero));
        }

        private static bool IsCollectible(string identifier)
        {
            foreach (CollectibleItems.Definition item in CollectibleItems.All)
            {
                if (item.ItemId == identifier)
                    return true;
            }
            return false;
        }

        private static void LogError(Exception exception)
        {
            if (errorLogged)
                return;
            errorLogged = true;
            UnityEngine.Debug.LogWarning("[FenceCaseExpansion] Could not adjust collectible trade evidence: " + exception);
        }
    }
}
