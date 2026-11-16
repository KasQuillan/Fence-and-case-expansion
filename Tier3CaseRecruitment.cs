using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeepSpacePawn
{
    /// <summary>
    /// Reputation-gated broker, paid upper-level contact, and recurring Lv3 sellers.
    /// </summary>
    internal static class Tier3CaseRecruitment
    {
        private const string ModId = "fence_case_expansion";
        private const int ReputationThreshold = 40;
        private const int ContactFee = 1000;
        private const int AskingPrice = 1500;
        private const int SellerVisitChanceBasePercent = 50;
        private const int SellerVisitChanceStepPercent = 10;
        private const int SellerVisitChanceMaxPercent = 100;
        private const int SellerVisitChanceUpgradeCost = 1000;

        private const string BrokerOfferedKey = "case_seller.lv3_broker_offered";
        private const string ContactPaidKey = "case_seller.lv3_contact_paid";
        private const string ContactPaidDayKey = "case_seller.lv3_contact_paid_day";
        private const string BrokerTalkCompletedKey = "case_seller.lv3_broker_talk_completed";
        private const string ContactNoteGivenKey = "case_seller.lv3_contact_note_given";
        private const string BrokerPhoneDialedKey = "case_seller.lv3_phone_dialed";
        private const string PendingSellerDayKey = "case_seller.lv3_pending_day";
        private const string PendingSellerTypeKey = "case_seller.lv3_pending_type";
        private const string LastNightRollDayKey = "case_seller.lv3_last_roll_day";
        private const string SellerOutstandingKey = "case_seller.lv3_seller_outstanding";
        private const string SellerOutstandingDayKey = "case_seller.lv3_seller_outstanding_day";
        private const string LastSellerTypeKey = "case_seller.lv3_last_seller_type";
        private const string FirstLv3CaseAcquiredKey = "case_seller.lv3_first_case_acquired";
        private const string CollectionThiefDayKey = "case_seller.lv3_collection_thief_day";
        private const string CollectionThiefOfferedKey = "case_seller.lv3_collection_thief_offered";
        private const string CollectionThiefTalkCompletedKey = "case_seller.lv3_collection_thief_talk_completed";
        private const string CollectionBookGivenKey = "case_seller.lv3_collection_book_given";
        private const string PendingCollectibleBuyerDayKey = "case_seller.collectible_buyer_pending_day";
        private const string CollectibleBuyerOutstandingKey = "case_seller.collectible_buyer_outstanding";
        private const string SellerVisitChanceUpgradeKey = "case_seller.lv3_visit_chance_upgrades";
        private const int CollectibleBuyerBudget = 8000;

        private enum SellerKind
        {
            Service = 0,
            Engineering = 1,
            Medical = 2,
            Security = 3,
            Evidence = 4
        }

        internal static void Subscribe()
        {
            ModHook.OnGenerateCustomerVeryLate += OnGenerateCustomer;
            ModHook.OnHandlingNightlyServicesLate += OnNightlyServices;
            ModHook.OnGameLoadedLate += OnGameLoaded;
            BrokerPhoneContact.RegisterDialogFunction();
        }

        internal static void Unsubscribe()
        {
            ModHook.OnGenerateCustomerVeryLate -= OnGenerateCustomer;
            ModHook.OnHandlingNightlyServicesLate -= OnNightlyServices;
            ModHook.OnGameLoadedLate -= OnGameLoaded;
        }

        private static void OnGenerateCustomer(StoreClientManager manager)
        {
            if (manager == null || !PlayerStore.HasInstance)
                return;

            TryQueueCollectibleBuyer(manager);
            TryQueueCollectionListThief(manager);
            TryQueueBroker(manager);
            TryQueueSeller(manager);
        }

        private static void TryQueueBroker(StoreClientManager manager)
        {
            if (ModHelper.GetModDataBool(ModId, BrokerOfferedKey, false)
                || !ModHelper.GetModDataBool(ModId, CaseSellerRecruitment.InitialThiefVisitedKey, false)
                || StoreReputation.GetBMReputation() < ReputationThreshold)
                return;

            int visitDay = ModHelper.GetModDataInt(ModId, CaseSellerRecruitment.InitialThiefVisitedDayKey, -1);
            if (visitDay < 0 || StoreStation.GetDayCounter() <= visitDay)
                return;

            StoreClient broker = StoreClientList.CreatePettyThief();
            if (broker == null)
                return;

            broker.identifier = "dsp_upper_case_broker";
            broker.clientIntent = StoreClient.ClientIntent.DIALOGUE;
            broker.OnDismiss += GiveContactNote;
            ConfigureBroker(broker);
            manager.AddNextClient(broker);
            ModHelper.SetModDataBool(ModId, BrokerOfferedKey, true);
            BrokerPhoneContact.EnsureRegistered();
            Debug.Log("[DeepSpacePawn] Queued the upper-level Lv3 case broker.");
        }

        private static void ConfigureBroker(StoreClient broker)
        {
            List<string> pitch = ReadDialogue("broker", "case_seller.lv3_dialogue.broker");
            Dialogue paid = BuildDialogueChain(broker.displayName, ReadDialogue("broker_paid", "case_seller.lv3_dialogue.broker_paid"),
                ModText.Get("lv3_broker_paid_fallback"), GiveContactNote);
            Dialogue declined = BuildDialogueChain(broker.displayName, ReadDialogue("broker_decline", "case_seller.lv3_dialogue.broker_decline"),
                ModText.Get("lv3_broker_decline_fallback"), GiveContactNote);

            broker.mainDialogue = BuildDialogueChain(
                broker.displayName,
                pitch,
                ModText.Get("lv3_broker_pitch_fallback"),
                null);
            // Attach choices to the final pitch line after assigning the complete
            // chain; the helper returns that final node for the dialogue UI.
            Dialogue finalPitch = GetLastDialogue(broker.mainDialogue);
            finalPitch.AddChoice(
                DirectoryMaster.Item("$", true),
                ModText.Get("lv3_broker_pay_option"),
                ModText.Get("lv3_broker_pay_description"),
                paid,
                PayContactFee,
                CanPayContactFee);
            finalPitch.AddChoice(
                DirectoryMaster.Item("$", true),
                ModText.Get("lv3_broker_decline_option"),
                string.Empty,
                declined,
                null,
                null);
        }

        internal static void PayContactFee()
        {
            if (ModHelper.GetModDataBool(ModId, ContactPaidKey, false) || !CanPayContactFee())
                return;

            PlayerStore.Instance.ModCash(-ContactFee, true);
            ModHelper.SetModDataBool(ModId, ContactPaidKey, true);
            ModHelper.SetModDataInt(ModId, ContactPaidDayKey, StoreStation.GetDayCounter());
            BrokerPhoneContact.EnsureRegistered();
            Debug.Log("[DeepSpacePawn] Player paid the 1000-credit upper-level contact fee.");
        }

        internal static bool CanPayContactFee()
        {
            return PlayerStore.HasInstance
                && !ModHelper.GetModDataBool(ModId, ContactPaidKey, false)
                && PlayerStore.Instance.GetCash() >= ContactFee;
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
                && ModHelper.GetModDataBool(ModId, ContactPaidKey, false)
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
            Debug.Log("[DeepSpacePawn] Lv3 seller visit chance upgraded to " + GetSellerVisitChancePercent() + "%.");
        }

        private static void GiveContactNote()
        {
            // The note is the broker's calling card, independent of whether the
            // player accepts the 1000 credit offer. Mark the conversation as
            // completed so a failed placement can safely be retried after load.
            ModHelper.SetModDataBool(ModId, BrokerTalkCompletedKey, true);
            if (ModHelper.GetModDataBool(ModId, ContactNoteGivenKey, false))
                return;

            GameItem note = UpperContactNote.Spawn();
            if (note == null)
            {
                Debug.LogWarning("[DeepSpacePawn] Failed to create the upper-level contact note.");
                return;
            }

            ModHelper.SetItemOwnerShip(note, true);
            EmporiumEntry entry = EmporiumEntry.Instance;
            if (entry != null && entry.frontInvinvElement != null)
                CounterPlacement.TryPlaceMiddle(note);

            bool placed = entry != null && entry.frontInvinvElement != null
                && entry.frontInvinvElement.childItems.Contains(note);
            if (!placed && entry != null && entry.invElement != null)
            {
                entry.invElement.UncheckedAccept(note);
                placed = entry.invElement.childItems.Contains(note);
            }
            if (!placed && entry != null && entry.backInvinvElement != null)
            {
                entry.backInvinvElement.UncheckedAccept(note);
                placed = entry.backInvinvElement.childItems.Contains(note);
            }

            if (placed)
            {
                ModHelper.SetModDataBool(ModId, ContactNoteGivenKey, true);
                Debug.Log("[DeepSpacePawn] Left the upper-level contact note on the counter (or in storage fallback).");
            }
            else
            {
                Debug.LogWarning("[DeepSpacePawn] Could not place the upper-level contact note; it will be retried.");
            }
        }

        private static void OnGameLoaded()
        {
            RepairStaleSellerState(StoreStation.GetDayCounter());

            // Saves may still contain the earlier uninitialized note item.
            // Reapply the registered card presentation and 2x1 shape in place.
            UpperContactNote.RefreshExisting();
            CollectibleItems.RefreshSavedPrices();
            ScanForPreviouslyOwnedLv3Case();

            if (ModHelper.GetModDataBool(ModId, BrokerOfferedKey, false))
                BrokerPhoneContact.EnsureRegistered();

            // Repair older saves where the broker visit completed but the
            // previous note-spawn callback failed or was not installed.
            if (ModHelper.GetModDataBool(ModId, BrokerTalkCompletedKey, false)
                && !ModHelper.GetModDataBool(ModId, ContactNoteGivenKey, false))
                GiveContactNote();

            if (ModHelper.GetModDataBool(ModId, CollectionThiefTalkCompletedKey, false)
                && !ModHelper.GetModDataBool(ModId, CollectionBookGivenKey, false))
                GiveCollectibleBook();
        }

        internal static void NotifyPlayerItemAdded(GameItem item)
        {
            // Other mods may use GameItem.AddParent for compatibility checks
            // while the game is still starting, before PlayerStore exists.
            // ModHelper mod-data reads instantiate PlayerStore, so do not touch
            // them until that service is ready.
            if (item == null || !PlayerStore.HasInstance)
                return;

            try
            {
                if (ModHelper.GetModDataBool(ModId, FirstLv3CaseAcquiredKey, false)
                    || !IsLv3Case(item)
                    || !CollectibleTracker.IsInPlayerStorage(item))
                    return;

                RecordFirstLv3CaseAcquired();
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[DeepSpacePawn] Skipped first-Lv3-case tracking during item parenting: " + exception.Message);
            }
        }

        private static void ScanForPreviouslyOwnedLv3Case()
        {
            if (ModHelper.GetModDataBool(ModId, FirstLv3CaseAcquiredKey, false))
                return;

            EmporiumEntry entry = EmporiumEntry.Instance;
            if (entry == null || entry.invElement == null)
                return;

            foreach (GameItem item in new List<GameItem>(entry.invElement.childItems))
            {
                if (IsLv3Case(item) && CollectibleTracker.IsInPlayerStorage(item))
                {
                    RecordFirstLv3CaseAcquired();
                    return;
                }
            }

            GameItem backpack = entry.selectedBackpack;
            if (backpack != null)
            {
                GameGridInventory backpackGrid = FindInventory(backpack);
                if (backpackGrid == null)
                    return;

                foreach (GameItem item in new List<GameItem>(backpackGrid.childItems))
                {
                    if (IsLv3Case(item) && CollectibleTracker.IsInPlayerStorage(item))
                    {
                        RecordFirstLv3CaseAcquired();
                        return;
                    }
                }
            }
        }

        private static GameGridInventory FindInventory(GameItem item)
        {
            if (item == null)
                return null;

            if (item.contentWindow != null && item.contentWindow.child is GameGridInventory windowGrid)
                return windowGrid;

            foreach (GraphNodeStorage child in item.children)
            {
                GameGridInventory grid = child as GameGridInventory;
                if (grid != null)
                    return grid;
            }

            return null;
        }

        private static bool IsLv3Case(GameItem item)
        {
            return item != null
                && item.spriteAtlasPath == ModId
                && !string.IsNullOrEmpty(item.spritePath)
                && item.spritePath.StartsWith("lv3_", StringComparison.Ordinal);
        }

        private static void RecordFirstLv3CaseAcquired()
        {
            if (ModHelper.GetModDataBool(ModId, FirstLv3CaseAcquiredKey, false))
                return;

            ModHelper.SetModDataBool(ModId, FirstLv3CaseAcquiredKey, true);
            ModHelper.SetModDataInt(ModId, CollectionThiefDayKey, StoreStation.GetDayCounter() + 1);
            Debug.Log("[DeepSpacePawn] First Lv3 case acquired; the collectible-list thief is scheduled for tomorrow.");
        }

        private static void TryQueueCollectionListThief(StoreClientManager manager)
        {
            if (ModHelper.GetModDataBool(ModId, CollectionThiefOfferedKey, false))
                return;

            int visitDay = ModHelper.GetModDataInt(ModId, CollectionThiefDayKey, -1);
            if (visitDay < 0 || StoreStation.GetDayCounter() < visitDay)
                return;

            StoreClient thief = StoreClientList.CreateThief();
            if (thief == null)
                return;

            thief.identifier = "dsp_lv3_collectible_list_thief";
            thief.clientIntent = StoreClient.ClientIntent.DIALOGUE;
            thief.mainDialogue = BuildDialogueChain(
                thief.displayName,
                ReadDialogue("collection_intro", "case_seller.lv3_dialogue.collection_intro"),
                ModText.Get("lv3_catalog_thief_fallback"),
                GiveCollectibleBook);
            thief.OnDismiss += GiveCollectibleBook;
            manager.AddNextClient(thief);
            ModHelper.SetModDataBool(ModId, CollectionThiefOfferedKey, true);
            Debug.Log("[DeepSpacePawn] Queued the collectible-list thief after the first Lv3 case.");
        }

        private static void GiveCollectibleBook()
        {
            ModHelper.SetModDataBool(ModId, CollectionThiefTalkCompletedKey, true);
            if (ModHelper.GetModDataBool(ModId, CollectionBookGivenKey, false))
                return;

            GameItem book = CollectibleBook.Spawn();
            if (book == null)
            {
                Debug.LogWarning("[DeepSpacePawn] Failed to create the collectible catalog for the thief visit.");
                return;
            }

            ModHelper.SetItemOwnerShip(book, true);
            EmporiumEntry entry = EmporiumEntry.Instance;
            bool placed = false;
            if (entry != null && entry.frontInvinvElement != null)
            {
                CounterPlacement.TryPlaceMiddle(book);
                placed = entry.frontInvinvElement.childItems.Contains(book);
            }
            if (!placed && entry != null && entry.invElement != null)
            {
                entry.invElement.UncheckedAccept(book);
                placed = entry.invElement.childItems.Contains(book);
            }
            if (!placed && entry != null && entry.backInvinvElement != null)
            {
                entry.backInvinvElement.UncheckedAccept(book);
                placed = entry.backInvinvElement.childItems.Contains(book);
            }

            if (placed)
            {
                ModHelper.SetModDataBool(ModId, CollectionBookGivenKey, true);
                Debug.Log("[DeepSpacePawn] Gave the collectible catalog after the thief's dialogue.");
            }
            else
            {
                Debug.LogWarning("[DeepSpacePawn] Could not place the collectible catalog; it will be retried after load.");
            }
        }

        private static void TryQueueSeller(StoreClientManager manager)
        {
            int pendingDay = ModHelper.GetModDataInt(ModId, PendingSellerDayKey, -1);
            if (pendingDay < 0 || StoreStation.GetDayCounter() < pendingDay)
                return;

            SellerKind kind = (SellerKind)ModHelper.GetModDataInt(ModId, PendingSellerTypeKey, 0);
            StoreClient seller = CreateSeller(kind);
            if (seller == null)
            {
                ModHelper.SetModDataInt(ModId, PendingSellerDayKey, -1);
                return;
            }

            ConfigureSeller(seller, kind);
            // Set before AddClient: some game versions can trigger client callbacks
            // synchronously while adding the seller to the queue.
            ModHelper.SetModDataBool(ModId, SellerOutstandingKey, true);
            ModHelper.SetModDataInt(ModId, SellerOutstandingDayKey, StoreStation.GetDayCounter());
            ModHelper.SetModDataInt(ModId, PendingSellerDayKey, -1);
            manager.AddClient(seller);
            Debug.Log("[DeepSpacePawn] Queued an upper-level Lv3 case seller: " + kind + ".");
        }

        internal static bool HasCollectibleBook()
        {
            return ModHelper.GetModDataBool(ModId, CollectionBookGivenKey, false);
        }

        internal static bool CanRequestCollectibleBuyer()
        {
            return HasCollectibleBook()
                && ModHelper.GetModDataInt(ModId, PendingCollectibleBuyerDayKey, -1) < 0
                && !ModHelper.GetModDataBool(ModId, CollectibleBuyerOutstandingKey, false);
        }

        internal static void RequestCollectibleBuyer()
        {
            if (!CanRequestCollectibleBuyer())
                return;

            int arrivalDay = StoreStation.GetDayCounter() + 1;
            ModHelper.SetModDataInt(ModId, PendingCollectibleBuyerDayKey, arrivalDay);
            Debug.Log("[DeepSpacePawn] An upper-level collectible buyer was requested for tomorrow.");
        }

        private static void TryQueueCollectibleBuyer(StoreClientManager manager)
        {
            int pendingDay = ModHelper.GetModDataInt(ModId, PendingCollectibleBuyerDayKey, -1);
            if (pendingDay < 0 || StoreStation.GetDayCounter() < pendingDay)
                return;

            StoreClient buyer = StoreClientListMinor.CreateUpperLevelVisitor();
            if (buyer == null)
            {
                ModHelper.SetModDataInt(ModId, PendingCollectibleBuyerDayKey, -1);
                Debug.LogWarning("[DeepSpacePawn] Could not create the upper-level collectible buyer.");
                return;
            }

            buyer.identifier = "dsp_collectible_buyer";
            buyer.clientIntent = StoreClient.ClientIntent.BUY;
            buyer.SetBudget(CollectibleBuyerBudget);
            // SetBudget applies reputation and attractiveness modifiers. The
            // collector's advertised budget is fixed at 8000, so restore it
            // after native initialization.
            HarmonyLib.AccessTools.Field(typeof(StoreClient), "clientBudget")
                ?.SetValue(buyer, CollectibleBuyerBudget);
            buyer.useClientBudget = true;
            buyer.clientBuyingTagList.Clear();
            buyer.clientBuyingTagList.Add(ModText.Get("tag_collectible"));
            // Keep buying collectibles already saved with the previous Chinese tag.
            string legacyCollectibleTag = "收藏品";
            if (!buyer.clientBuyingTagList.Contains(legacyCollectibleTag))
                buyer.clientBuyingTagList.Add(legacyCollectibleTag);
            buyer.clientBuyingIdList.Clear();
            buyer.clientBlackTagList.Clear();
            buyer.clientBlackIdList.Clear();
            buyer.isRequireVariety = false;
            buyer.mainDialogue = BuildDialogueChain(
                buyer.displayName,
                ReadDialogue("collection_buyer", "case_seller.lv3_dialogue.collection_buyer"),
                ModText.Get("lv3_collectible_buyer_fallback"),
                null);
            buyer.OnDismiss += () => ModHelper.SetModDataBool(ModId, CollectibleBuyerOutstandingKey, false);

            manager.AddNextClient(buyer);
            ModHelper.SetModDataInt(ModId, PendingCollectibleBuyerDayKey, -1);
            ModHelper.SetModDataBool(ModId, CollectibleBuyerOutstandingKey, true);
            Debug.Log("[FenceCaseExpansion] Queued an upper-level collectible buyer with budget " + CollectibleBuyerBudget + ".");
        }

        private static void OnNightlyServices()
        {
            if (!PlayerStore.HasInstance)
                return;

            if (!ModHelper.GetModDataBool(ModId, ContactPaidKey, false))
            {
                Debug.Log("[DeepSpacePawn] Lv3 nightly seller roll skipped: upper-level contact has not been paid.");
                return;
            }

            int day = StoreStation.GetDayCounter();
            RepairStaleSellerState(day);
            int paidDay = ModHelper.GetModDataInt(ModId, ContactPaidDayKey, int.MaxValue);
            if (day < paidDay)
            {
                Debug.Log("[DeepSpacePawn] Lv3 nightly seller roll skipped: paid on day " + paidDay + ", current day " + day + ".");
                return;
            }
            if (ModHelper.GetModDataInt(ModId, LastNightRollDayKey, -1) == day)
                return;

            ModHelper.SetModDataInt(ModId, LastNightRollDayKey, day);
            int pendingDay = ModHelper.GetModDataInt(ModId, PendingSellerDayKey, -1);
            bool sellerOutstanding = ModHelper.GetModDataBool(ModId, SellerOutstandingKey, false);
            if (pendingDay >= 0 || sellerOutstanding)
            {
                Debug.Log("[DeepSpacePawn] Lv3 nightly seller roll skipped: pendingDay=" + pendingDay
                    + ", sellerOutstanding=" + sellerOutstanding + ".");
                return;
            }

            int chance = GetSellerVisitChancePercent();
            int roll = UnityEngine.Random.Range(0, 100);
            if (roll >= chance)
            {
                Debug.Log("[DeepSpacePawn] Lv3 seller roll missed: roll=" + roll + ", chance=" + chance + "%.");
                return;
            }

            SellerKind kind = ChooseSellerKind();
            ModHelper.SetModDataInt(ModId, PendingSellerTypeKey, (int)kind);
            ModHelper.SetModDataInt(ModId, PendingSellerDayKey, day + 1);
            ModHelper.SetModDataInt(ModId, LastSellerTypeKey, (int)kind);
            Debug.Log("[DeepSpacePawn] An upper-level Lv3 case seller will visit tomorrow: " + kind + ".");
        }

        private static void RepairStaleSellerState(int day)
        {
            if (!ModHelper.GetModDataBool(ModId, SellerOutstandingKey, false))
                return;

            int outstandingDay = ModHelper.GetModDataInt(ModId, SellerOutstandingDayKey, -1);
            // Older saves did not persist the seller's queued day. A seller state
            // with no date, or one left behind for multiple days, is orphaned.
            if (outstandingDay < 0 || day - outstandingDay >= 2)
            {
                ModHelper.SetModDataBool(ModId, SellerOutstandingKey, false);
                ModHelper.SetModDataInt(ModId, SellerOutstandingDayKey, -1);
                Debug.LogWarning("[DeepSpacePawn] Cleared stale Lv3 seller state (queued day=" + outstandingDay
                    + ", current day=" + day + ").");
            }
        }

        private static void ClearSellerOutstanding()
        {
            ModHelper.SetModDataBool(ModId, SellerOutstandingKey, false);
            ModHelper.SetModDataInt(ModId, SellerOutstandingDayKey, -1);
        }

        private static SellerKind ChooseSellerKind()
        {
            int previousValue = ModHelper.GetModDataInt(ModId, LastSellerTypeKey, -1);
            var kinds = new List<SellerKind>();
            for (int value = 0; value <= (int)SellerKind.Evidence; value++)
            {
                if (value != previousValue)
                    kinds.Add((SellerKind)value);
            }
            return kinds[UnityEngine.Random.Range(0, kinds.Count)];
        }

        private static StoreClient CreateSeller(SellerKind kind)
        {
            switch (kind)
            {
                case SellerKind.Service:
                    return UnityEngine.Random.value < 0.5f
                        ? StoreClientListMinor.CreateUpperLevelVisitor()
                        : StoreClientListTier.CreateUpperMaid();
                case SellerKind.Engineering:
                    return UnityEngine.Random.value < 0.5f
                        ? StoreClientListTier.CreateStationEngineer()
                        : StoreClientList.CreateInventor();
                case SellerKind.Medical:
                    return StoreClientListTier.CreateHospitalAdmin();
                case SellerKind.Security:
                case SellerKind.Evidence:
                    return StoreClientListMinor.CreatePatrolOfficer();
                default:
                    return null;
            }
        }

        private static void ConfigureSeller(StoreClient seller, SellerKind kind)
        {
            // AddClient appends this blueprint to the game's future-visitor
            // stack. ClientGenCheck removes duplicate identifiers the next day,
            // so never reuse the native profession template's identifier.
            seller.identifier = "dsp_lv3_case_seller_" + kind.ToString().ToLowerInvariant();
            seller.clientIntent = StoreClient.ClientIntent.SELL;
            if (kind == SellerKind.Engineering
                || kind == SellerKind.Security
                || kind == SellerKind.Evidence)
                seller.clientFaction = "FACTION_UPPER_LEVEL";
            if (kind == SellerKind.Security || kind == SellerKind.Evidence)
            {
                // Patrol officers have vanilla counter-inspection callbacks.
                // This seller must look the part without triggering those checks.
                seller.isSentenceOfficer = true;
            }

            List<string> lines = ReadDialogue(GetSellerDialogueKey(kind), "case_seller.lv3_dialogue." + GetSellerDialogueKey(kind));
            seller.mainDialogue = BuildDialogueChain(seller.displayName, lines,
                ModText.Get("lv3_seller_fallback_dialogue"), null);
            Dialogue finalLine = GetLastDialogue(seller.mainDialogue);
            if (finalLine != null)
                finalLine.SetEndAction(() => AddCaseToSeller(seller, kind));
            seller.OnDismiss += ClearSellerOutstanding;
        }

        private static void AddCaseToSeller(StoreClient seller, SellerKind kind)
        {
            if (seller == null || !PlayerStore.HasInstance
                || PlayerStore.Instance.currentClientInstance == null
                || PlayerStore.Instance.currentClientInstance.GetClientBlueprint() != seller)
            {
                Debug.LogWarning("[DeepSpacePawn] The arriving Lv3 seller was no longer the current client.");
                return;
            }

            ModEntry.CaseType caseType;
            switch (kind)
            {
                case SellerKind.Service: caseType = ModEntry.CaseType.Service; break;
                case SellerKind.Engineering: caseType = ModEntry.CaseType.Engineering; break;
                case SellerKind.Security: caseType = ModEntry.CaseType.Security; break;
                case SellerKind.Evidence: caseType = ModEntry.CaseType.Evidence; break;
                default: caseType = ModEntry.CaseType.Medical; break;
            }
            GameItem box = ModEntry.CreateCase(caseType, ModEntry.CaseTier.Lv3);
            if (box == null)
            {
                Debug.LogWarning("[DeepSpacePawn] Failed to create an upper-level Lv3 case.");
                return;
            }

            if (!ModEntry.PopulateCaseContents(box, caseType, ModEntry.CaseTier.Lv3))
            {
                Debug.LogWarning("[DeepSpacePawn] Failed to populate the seller's Lv3 case with the mod loot table.");
                return;
            }

            box.unitValue = AskingPrice;
            box.unitBaseValue = AskingPrice;
            PlayerStore.Instance.AddDirectSellingItemToTableMiddle(box, false);
            GameGridInventory frontCounter = EmporiumEntry.Instance.frontInvinvElement;
            bool added = frontCounter != null && frontCounter.childItems.Contains(box);
            if (added)
                PlayerStore.Instance.RefreshCounterItem();
            Debug.Log("[DeepSpacePawn] Added Lv3 " + kind + " case to front-counter sale inventory: " + added
                + ", base value=" + AskingPrice + ".");
        }

        private static List<string> ReadDialogue(string key, string dataKey)
        {
            string content = ModHelper.ReadModFileText(ModId, ModText.Get("dialogue_lv3_file"));
            var variantIds = new List<string>();
            var variants = new List<List<string>>();
            if (string.IsNullOrEmpty(content))
                return new List<string>();

            foreach (string row in content.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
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

            string previousVariant = ModHelper.GetModData(ModId, dataKey + ".last_variant", "");
            var available = new List<int>();
            for (int i = 0; i < variantIds.Count; i++)
            {
                if (variantIds.Count == 1 || !string.Equals(variantIds[i], previousVariant, StringComparison.OrdinalIgnoreCase))
                    available.Add(i);
            }
            int selected = available[UnityEngine.Random.Range(0, available.Count)];
            ModHelper.SetModData(ModId, dataKey + ".last_variant", variantIds[selected]);
            Debug.Log("[DeepSpacePawn] Lv3 dialogue selected: " + key + "|" + variantIds[selected] + ".");
            return variants[selected];
        }

        private static Dialogue BuildDialogueChain(string speaker, List<string> lines, string fallback, Action endAction)
        {
            if (lines == null || lines.Count == 0)
                lines = new List<string> { fallback };

            Dialogue first = null;
            Dialogue last = null;
            foreach (string line in lines)
            {
                Dialogue current = new Dialogue().SetText(speaker, line);
                if (first == null)
                    first = current;
                else
                    last.SetNextDialogue(current);
                last = current;
            }
            if (endAction != null)
                last.SetEndAction(endAction);
            return first;
        }

        private static Dialogue GetLastDialogue(Dialogue dialogue)
        {
            Dialogue current = dialogue;
            while (current != null && current.nextDialogue != null)
                current = current.nextDialogue;
            return current;
        }

        private static string GetSellerDialogueKey(SellerKind kind)
        {
            switch (kind)
            {
                case SellerKind.Service: return "service";
                case SellerKind.Engineering: return "engineering";
                case SellerKind.Medical: return "medical";
                case SellerKind.Security: return "security";
                case SellerKind.Evidence: return "evidence";
                default: return "service";
            }
        }
    }
}
