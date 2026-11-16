using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeepSpacePawn
{
    /// <summary>
    /// Schedules the black-market introduction and next-day Lv2 case sellers.
    /// Customer creation and queuing use the game's existing client factories/hooks.
    /// </summary>
    internal static class CaseSellerRecruitment
    {
        private const string ModId = "fence_case_expansion";
        private const int ReputationThreshold = 20;
        private const int AskingPrice = 600;
        private const int SellerVisitChanceBasePercent = 60;
        private const int SellerVisitChanceStepPercent = 10;
        private const int SellerVisitChanceMaxPercent = 100;
        private const string SellerVisitChanceUpgradeKey = "case_seller.lv2_visit_chance_upgrades";
        private const int SellerVisitChanceUpgradeCost = 500;

        private const string IntroductionDoneKey = "case_seller.intro_done";
        private const string IntroductionDayKey = "case_seller.intro_day";
        private const string PendingSellerDayKey = "case_seller.pending_day";
        private const string PendingSellerTypeKey = "case_seller.pending_type";
        private const string LastNightRollDayKey = "case_seller.last_roll_day";
        private const string LastSellerTypeKey = "case_seller.last_seller_type";
        internal const string InitialThiefVisitedKey = "case_seller.intro_thief_visited";
        internal const string InitialThiefVisitedDayKey = "case_seller.intro_thief_visited_day";
        private const string InitialThiefAwaitingArrivalKey = "case_seller.intro_thief_awaiting_arrival";

        private enum SellerKind
        {
            Service = 0,
            Security = 1,
            Evidence = 2,
            Medical = 3,
            Engineering = 4
        }

        internal static void Subscribe()
        {
            ModHook.OnGenerateCustomerVeryLate += OnGenerateCustomer;
            ModHook.OnHandlingNightlyServicesLate += OnNightlyServices;
            Tier3CaseRecruitment.Subscribe();
        }

        internal static void Unsubscribe()
        {
            ModHook.OnGenerateCustomerVeryLate -= OnGenerateCustomer;
            ModHook.OnHandlingNightlyServicesLate -= OnNightlyServices;
            Tier3CaseRecruitment.Unsubscribe();
        }

        private static void OnGenerateCustomer(StoreClientManager manager)
        {
            if (manager == null || !PlayerStore.HasInstance)
                return;

            int day = StoreStation.GetDayCounter();
            if (ModHelper.GetModDataBool(ModId, IntroductionDoneKey, false)
                && !ModHelper.GetModDataBool(ModId, InitialThiefVisitedKey, false)
                && !ModHelper.GetModDataBool(ModId, InitialThiefAwaitingArrivalKey, false))
            {
                // Backfill saves created before visit-day tracking was added.
                ModHelper.SetModDataBool(ModId, InitialThiefVisitedKey, true);
                ModHelper.SetModDataInt(ModId, InitialThiefVisitedDayKey, day);
            }

            int introductionDay = ModHelper.GetModDataInt(ModId, IntroductionDayKey, -1);

            // Reputation can be reached at any point during the day. The intro is
            // queued on the first customer-generation pass of the following day.
            if (!ModHelper.GetModDataBool(ModId, IntroductionDoneKey, false)
                && introductionDay >= 0
                && day >= introductionDay)
            {
                StoreClient thief = StoreClientList.CreateThief();
                if (thief != null)
                {
                    thief.OnArrival += () =>
                    {
                        ModHelper.SetModDataBool(ModId, InitialThiefAwaitingArrivalKey, false);
                        ModHelper.SetModDataBool(ModId, InitialThiefVisitedKey, true);
                        ModHelper.SetModDataInt(ModId, InitialThiefVisitedDayKey, StoreStation.GetDayCounter());
                    };
                    thief.mainDialogue = new Dialogue().SetText(
                        thief.displayName,
                        ModText.Get("lower_rumor_thief_dialogue"));
                    manager.AddNextClient(thief);
                    ModHelper.SetModDataBool(ModId, InitialThiefAwaitingArrivalKey, true);
                    ModHelper.SetModDataBool(ModId, IntroductionDoneKey, true);
                    ModHelper.SetModDataInt(ModId, IntroductionDayKey, -1);
                    Debug.Log("[DeepSpacePawn] Queued the black-market rumor thief.");
                }
            }

            int pendingDay = ModHelper.GetModDataInt(ModId, PendingSellerDayKey, -1);
            if (pendingDay >= 0 && day >= pendingDay)
            {
                SellerKind kind = (SellerKind)ModHelper.GetModDataInt(ModId, PendingSellerTypeKey, 0);
                StoreClient seller = CreateSeller(kind);
                if (seller != null)
                {
                    ConfigureSeller(seller, kind);
                    manager.AddClient(seller);
                    Debug.Log("[DeepSpacePawn] Queued a Lv2 case seller: " + kind + ".");
                }

                ModHelper.SetModDataInt(ModId, PendingSellerDayKey, -1);
            }
        }

        private static void OnNightlyServices()
        {
            if (!PlayerStore.HasInstance)
                return;

            CheckReputationThreshold();
            if (!ModHelper.GetModDataBool(ModId, IntroductionDoneKey, false))
                return;

            int day = StoreStation.GetDayCounter();
            if (ModHelper.GetModDataInt(ModId, LastNightRollDayKey, -1) == day)
                return;

            ModHelper.SetModDataInt(ModId, LastNightRollDayKey, day);

            // Never overwrite a scheduled seller if the nightly hook is fired
            // more than once or a save is loaded during the day.
            if (ModHelper.GetModDataInt(ModId, PendingSellerDayKey, -1) >= 0)
                return;

            if (UnityEngine.Random.Range(0, 100) >= GetSellerVisitChancePercent())
                return;

            // The four source professions have equal odds. Police can offer
            // either a security crate or an evidence crate.
            int previousTypeValue = ModHelper.GetModDataInt(ModId, LastSellerTypeKey, -1);
            SellerKind? previousType = previousTypeValue >= 0 && previousTypeValue <= (int)SellerKind.Engineering
                ? (SellerKind?)previousTypeValue
                : null;
            int previousRole = previousType.HasValue ? GetSellerRole(previousType.Value) : -1;
            var availableRoles = new List<int>();
            for (int candidateRole = 0; candidateRole < 4; candidateRole++)
            {
                if (candidateRole != previousRole)
                    availableRoles.Add(candidateRole);
            }

            int role = availableRoles[UnityEngine.Random.Range(0, availableRoles.Count)];
            SellerKind kind;
            switch (role)
            {
                case 0: kind = SellerKind.Engineering; break;
                case 1: kind = SellerKind.Medical; break;
                case 2:
                    if (previousType == SellerKind.Security)
                        kind = SellerKind.Evidence;
                    else if (previousType == SellerKind.Evidence)
                        kind = SellerKind.Security;
                    else
                        kind = UnityEngine.Random.value < 0.5f ? SellerKind.Security : SellerKind.Evidence;
                    break;
                default: kind = SellerKind.Service; break;
            }
            ModHelper.SetModDataInt(ModId, PendingSellerTypeKey, (int)kind);
            ModHelper.SetModDataInt(ModId, PendingSellerDayKey, day + 1);
            ModHelper.SetModDataInt(ModId, LastSellerTypeKey, (int)kind);
            Debug.Log("[DeepSpacePawn] A Lv2 case seller will visit tomorrow: " + kind + ".");
        }

        internal static void CheckReputationThreshold()
        {
            if (!PlayerStore.HasInstance || ModHelper.GetModDataBool(ModId, IntroductionDoneKey, false))
                return;

            if (StoreReputation.GetBMReputation() < ReputationThreshold)
                return;

            if (ModHelper.GetModDataInt(ModId, IntroductionDayKey, -1) < 0)
                ModHelper.SetModDataInt(ModId, IntroductionDayKey, StoreStation.GetDayCounter() + 1);
        }

        internal static int GetSellerVisitChancePercent()
        {
            int upgrades = Math.Max(0, Math.Min(5,
                ModHelper.GetModDataInt(ModId, SellerVisitChanceUpgradeKey, 0)));
            return Math.Min(SellerVisitChanceMaxPercent,
                SellerVisitChanceBasePercent + upgrades * SellerVisitChanceStepPercent);
        }

        internal static bool CanBuySellerVisitChanceUpgrade()
        {
            return PlayerStore.HasInstance
                && GetSellerVisitChancePercent() < SellerVisitChanceMaxPercent
                && PlayerStore.Instance.GetCash() >= SellerVisitChanceUpgradeCost;
        }

        internal static void BuySellerVisitChanceUpgrade()
        {
            if (!CanBuySellerVisitChanceUpgrade())
                return;

            PlayerStore.Instance.ModCash(-SellerVisitChanceUpgradeCost, true);
            int upgrades = ModHelper.GetModDataInt(ModId, SellerVisitChanceUpgradeKey, 0);
            upgrades = Math.Max(0, Math.Min(4, upgrades)) + 1;
            ModHelper.SetModDataInt(ModId, SellerVisitChanceUpgradeKey, upgrades);
            Debug.Log("[DeepSpacePawn] Lv2 seller visit chance upgraded to " + GetSellerVisitChancePercent() + "%.");
        }

        private static StoreClient CreateSeller(SellerKind kind)
        {
            switch (kind)
            {
                case SellerKind.Service:
                    return StoreClientListTier.CreateCitizen();
                case SellerKind.Security:
                case SellerKind.Evidence:
                    return StoreClientListMinor.CreatePatrolOfficer();
                case SellerKind.Medical:
                    return StoreClientListTier.CreateLowLevelDoctor();
                case SellerKind.Engineering:
                    return StoreClientListTier.CreateMaintenanceWorker();
                default:
                    return null;
            }
        }

        private static void ConfigureSeller(StoreClient seller, SellerKind kind)
        {
            // The game removes duplicate identifiers from its queued client
            // stack on the following day. Give modded sellers their own IDs so
            // a vanilla client using the same profession template cannot prune
            // the scheduled seller before it visits.
            seller.identifier = "dsp_lv2_case_seller_" + kind.ToString().ToLowerInvariant();
            seller.clientIntent = StoreClient.ClientIntent.SELL;
            if (kind == SellerKind.Security || kind == SellerKind.Evidence)
            {
                // CreatePatrolOfficer installs vanilla counter inspection
                // callbacks. Those callbacks explicitly skip sentence officers.
                // Keep the patrol appearance/faction, but mark this mod seller
                // as exempt so it cannot inspect the player's counter.
                seller.isSentenceOfficer = true;
            }

            List<string> lines = ReadSellerDialogue(kind);
            Dialogue first = null;
            Dialogue last = null;
            foreach (string line in lines)
            {
                Dialogue dialogue = new Dialogue().SetText(seller.displayName, line);
                if (first == null)
                    first = dialogue;
                else
                    last.SetNextDialogue(dialogue);
                last = dialogue;
            }

            if (first == null)
            {
                first = new Dialogue().SetText(seller.displayName, ModText.Get("lv2_seller_fallback_dialogue"));
                last = first;
            }

            // The game runs a dialogue's end action only after that line has
            // finished displaying. Keep the counter empty until the final line.
            last.SetEndAction(() => AddCaseToArrivedSeller(seller, kind));
            seller.mainDialogue = first;
        }

        private static List<string> ReadSellerDialogue(SellerKind kind)
        {
            var variantIds = new List<string>();
            var variants = new List<List<string>>();
            string content = ModHelper.ReadModFileText(ModId, ModText.Get("dialogue_lv2_file"));
            if (string.IsNullOrEmpty(content))
                return new List<string>();

            string key = GetSellerDialogueKey(kind);
            string[] rows = content.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string row in rows)
            {
                string trimmed = row.Trim();
                if (trimmed.Length == 0 || trimmed.StartsWith("#"))
                    continue;

                int firstSeparator = trimmed.IndexOf('|');
                int secondSeparator = firstSeparator < 0 ? -1 : trimmed.IndexOf('|', firstSeparator + 1);
                if (firstSeparator <= 0 || secondSeparator <= firstSeparator + 1
                    || !string.Equals(trimmed.Substring(0, firstSeparator).Trim(), key, StringComparison.OrdinalIgnoreCase))
                    continue;

                string variantId = trimmed.Substring(firstSeparator + 1, secondSeparator - firstSeparator - 1).Trim();
                string text = trimmed.Substring(secondSeparator + 1).Trim();
                if (variantId.Length == 0 || text.Length == 0)
                    continue;

                int variantIndex = variantIds.FindIndex(id => string.Equals(id, variantId, StringComparison.OrdinalIgnoreCase));
                if (variantIndex < 0)
                {
                    variantIds.Add(variantId);
                    variants.Add(new List<string>());
                    variantIndex = variants.Count - 1;
                }
                variants[variantIndex].Add(text);
            }

            if (variants.Count == 0)
                return new List<string>();

            string lastVariantKey = "case_seller.last_dialogue_variant." + key;
            string previousVariant = ModHelper.GetModData(ModId, lastVariantKey, "");
            var availableVariants = new List<int>();
            for (int i = 0; i < variantIds.Count; i++)
            {
                if (variants.Count == 1 || !string.Equals(variantIds[i], previousVariant, StringComparison.OrdinalIgnoreCase))
                    availableVariants.Add(i);
            }

            int selected = availableVariants[UnityEngine.Random.Range(0, availableVariants.Count)];
            ModHelper.SetModData(ModId, lastVariantKey, variantIds[selected]);
            Debug.Log("[DeepSpacePawn] Seller dialogue selected: " + key + "|" + variantIds[selected] + ".");
            return variants[selected];
        }

        private static string GetSellerDialogueKey(SellerKind kind)
        {
            switch (kind)
            {
                case SellerKind.Service: return "service";
                case SellerKind.Security: return "security";
                case SellerKind.Evidence: return "evidence";
                case SellerKind.Medical: return "medical";
                case SellerKind.Engineering: return "engineering";
                default: return "service";
            }
        }

        private static void AddCaseToArrivedSeller(StoreClient seller, SellerKind kind)
        {
            if (seller == null || !PlayerStore.HasInstance)
                return;

            if (PlayerStore.Instance.currentClientInstance == null
                || PlayerStore.Instance.currentClientInstance.GetClientBlueprint() != seller)
            {
                Debug.LogWarning("[DeepSpacePawn] The arriving client was no longer the scheduled case seller.");
                return;
            }

            ModEntry.CaseType caseType = ToCaseType(kind);
            GameItem box = ModEntry.CreateCase(caseType, ModEntry.CaseTier.Lv2);
            if (box == null)
            {
                Debug.LogWarning("[DeepSpacePawn] Failed to create the seller's Lv2 case.");
                return;
            }

            if (!ModEntry.PopulateCaseContents(box, caseType, ModEntry.CaseTier.Lv2))
            {
                Debug.LogWarning("[DeepSpacePawn] Failed to populate the seller's Lv2 case with the mod loot table.");
                return;
            }

            // The game's customer sale inventory is the front counter, not the
            // StoreClientInstance grid. Use the same native path as vanilla
            // suppliers so the SELL tab sees the item and ownership is correct.
            box.unitValue = AskingPrice;
            box.unitBaseValue = AskingPrice;
            PlayerStore.Instance.AddDirectSellingItemToTableMiddle(box, false);
            GameGridInventory frontCounter = EmporiumEntry.Instance.frontInvinvElement;
            bool added = frontCounter != null && frontCounter.childItems.Contains(box);
            if (added)
                PlayerStore.Instance.RefreshCounterItem();
            Debug.Log("[DeepSpacePawn] Added " + box.identifier + " to vanilla front-counter sale inventory: " + added
                + ", base value=" + AskingPrice + ".");
        }

        private static int GetSellerRole(SellerKind kind)
        {
            switch (kind)
            {
                case SellerKind.Engineering: return 0;
                case SellerKind.Medical: return 1;
                case SellerKind.Security:
                case SellerKind.Evidence: return 2;
                default: return 3;
            }
        }

        private static ModEntry.CaseType ToCaseType(SellerKind kind)
        {
            switch (kind)
            {
                case SellerKind.Service: return ModEntry.CaseType.Service;
                case SellerKind.Security: return ModEntry.CaseType.Security;
                case SellerKind.Evidence: return ModEntry.CaseType.Evidence;
                case SellerKind.Medical: return ModEntry.CaseType.Medical;
                case SellerKind.Engineering: return ModEntry.CaseType.Engineering;
                default: return ModEntry.CaseType.Service;
            }
        }
    }
}
