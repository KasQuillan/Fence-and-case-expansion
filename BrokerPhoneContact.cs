using System;
using System.Collections.Generic;
using HarmonyLib;

namespace DeepSpacePawn
{
    /// <summary>
    /// Adds the broker's number to the game's original phone directory and routes
    /// calls into a dialogue with an optional one-time contact fee.
    /// </summary>
    internal static class BrokerPhoneContact
    {
        private const string ModId = "fence_case_expansion";
        internal const string DialogFunctionId = "DeepSpacePawnBroker";
        private const long PhoneNumber = 12457;
        private const string ContactPaidKey = "case_seller.lv3_contact_paid";
        private const string BrokerOfferedKey = "case_seller.lv3_broker_offered";
        private const string PhoneDialedKey = "case_seller.lv3_phone_dialed";

        internal static void RegisterDialogFunction()
        {
            PhoneClientList.DialogFuncs[DialogFunctionId] = CreateCallDialogue;
        }

        internal static void EnsureRegistered()
        {
            RegisterDialogFunction();
            if (!PlayerStore.HasInstance || PlayerStore.Instance.PhoneClientDict == null
                || !ModHelper.GetModDataBool(ModId, BrokerOfferedKey, false))
                return;

            Dictionary<long, StorePhoneClient> clients = PlayerStore.Instance.PhoneClientDict;
            StorePhoneClient client;
            if (clients.TryGetValue(PhoneNumber, out client))
            {
                if (client.dialogFuncId != DialogFunctionId)
                {
                    UnityEngine.Debug.LogWarning("[DeepSpacePawn] Phone number 12457 is already registered by another contact.");
                    return;
                }
            }
            else
            {
                client = new StorePhoneClient
                {
                    displayName = ModText.Get("speaker_broker"),
                    locID = "name_thief",
                    dialogFuncId = DialogFunctionId,
                    phoneClientType = StorePhoneClient.PhoneClientType.None,
                    phoneState = StorePhoneClient.PhoneState.Responding,
                    cooldownDuration = 0,
                    alias = new List<string>()
                };
                clients.Add(PhoneNumber, client);
            }

            client.displayName = ModText.Get("speaker_broker");
            client.locID = "name_thief";
            client.phoneClientType = StorePhoneClient.PhoneClientType.None;
            client.phoneState = ModHelper.GetModDataBool(ModId, PhoneDialedKey, false)
                ? StorePhoneClient.PhoneState.Regular
                : StorePhoneClient.PhoneState.Responding;
        }

        private static Dialogue CreateCallDialogue(StorePhoneClient client)
        {
            if (client != null)
            {
                client.dialedBefore = true;
                client.phoneState = StorePhoneClient.PhoneState.Regular;
                ModHelper.SetModDataBool(ModId, PhoneDialedKey, true);
            }

            string speaker = ModText.Get("speaker_broker");
            bool visitsPaused = CaseSellerVisitControl.IsPaused;
            int lv2Chance = CaseSellerRecruitment.GetSellerVisitChancePercent();
            bool upperPaid = ModHelper.GetModDataBool(ModId, ContactPaidKey, false);
            int lv3Chance = upperPaid ? Tier3CaseRecruitment.GetSellerVisitChancePercent() : 0;
            bool lv2Maxed = lv2Chance >= 100;
            bool lv3Maxed = upperPaid && lv3Chance >= 100;

            string greeting = visitsPaused ? ModText.Get("phone_greeting_paused") : lv2Maxed && lv3Maxed
                ? ModText.Get("phone_greeting_both_maxed")
                : lv2Maxed
                    ? ModText.Get("phone_greeting_lower_maxed")
                    : lv3Maxed
                        ? ModText.Get("phone_greeting_upper_maxed")
                        : ModText.Get("phone_greeting_default");
            Dialogue main = new Dialogue().SetText(speaker, greeting);
            // The native phone uses a fixed list of choice bubbles, with no
            // automatic pagination. Keep each menu at three choices or fewer.
            Dialogue channels = new Dialogue().SetText(speaker, ModText.Get("phone_channels_prompt"));

            if (!visitsPaused && !lv2Maxed)
            {
                int nextChance = Math.Min(100, lv2Chance + 10);
                AddPhoneChoice(
                    channels,
                    speaker,
                    ModText.Format("phone_lower_option", lv2Chance),
                    ModText.Get("phone_lower_reply"),
                    ModText.Format("phone_lower_description", lv2Chance),
                    CaseSellerRecruitment.BuySellerVisitChanceUpgrade,
                    CaseSellerRecruitment.CanBuySellerVisitChanceUpgrade);
            }

            if (!visitsPaused && !upperPaid)
            {
                AddPhoneChoice(
                    channels,
                    speaker,
                    ModText.Get("phone_upper_contact_option"),
                    ModText.Format("phone_upper_contact_reply", Tier3CaseRecruitment.GetSellerVisitChancePercent()),
                    ModText.Get("phone_upper_contact_description"),
                    Tier3CaseRecruitment.PayContactFee,
                    Tier3CaseRecruitment.CanPayContactFee);
            }
            else if (!visitsPaused && upperPaid && !lv3Maxed)
            {
                int nextChance = Math.Min(100, lv3Chance + 10);
                AddPhoneChoice(
                    channels,
                    speaker,
                    ModText.Format("phone_upper_option", lv3Chance),
                    ModText.Get("phone_upper_reply"),
                    ModText.Format("phone_upper_description", lv3Chance),
                    Tier3CaseRecruitment.BuySellerVisitChanceUpgrade,
                    Tier3CaseRecruitment.CanBuySellerVisitChanceUpgrade);
            }

            if (channels.choices != null && channels.choices.Count > 0)
            {
                AddNavigationChoice(main, ModText.Get("phone_channels_option"), channels);
                AddNavigationChoice(channels, ModText.Get("phone_back_option"), main);
            }

            AddPhoneChoice(
                main,
                speaker,
                ModText.Get(visitsPaused ? "phone_resume_option" : "phone_pause_option"),
                ModText.Get(visitsPaused ? "phone_resume_reply" : "phone_pause_reply"),
                ModText.Get(visitsPaused ? "phone_resume_description" : "phone_pause_description"),
                visitsPaused ? (Action)CaseSellerVisitControl.Resume : CaseSellerVisitControl.Pause,
                () => PlayerStore.HasInstance && CaseSellerVisitControl.IsPaused == visitsPaused);

            if (Tier3CaseRecruitment.HasCollectibleBook())
            {
                AddPhoneChoice(
                    main,
                    speaker,
                    Tier3CaseRecruitment.GetCollectibleBuyerRequestText(),
                    ModText.Get("phone_buyer_reply"),
                    Tier3CaseRecruitment.GetCollectibleBuyerRequestDescription(),
                    Tier3CaseRecruitment.RequestCollectibleBuyer,
                    Tier3CaseRecruitment.CanRequestCollectibleBuyer);
            }

            if (main.choices == null || main.choices.Count == 0)
                main.SetEndAction(EndCall);
            return main;
        }

        private static void AddNavigationChoice(Dialogue menu, string text, Dialogue target)
        {
            Dialogue choice = new Dialogue().SetText("PLAYER", text);
            choice.SetNextDialogue(target);
            menu.AddChoice(DirectoryMaster.Item("trade", true), text, string.Empty, choice, null, null);
        }

        private static void AddPhoneChoice(
            Dialogue main,
            string speaker,
            string choiceText,
            string replyText,
            string description,
            System.Action action,
            System.Func<bool> enabled)
        {
            Dialogue choice = new Dialogue().SetText("PLAYER", choiceText);
            Dialogue reply = new Dialogue().SetText(speaker, replyText);
            choice.SetNextDialogue(reply);
            reply.SetEndAction(EndCall);
            main.AddChoice(
                DirectoryMaster.Item("trade", true),
                choiceText,
                description,
                choice,
                action,
                enabled);
        }

        private static void EndCall()
        {
            if (PhoneUIManager.Instance != null)
                PhoneUIManager.Instance.OnPhoneDialogEnd(true);
        }
    }

    [HarmonyPatch(typeof(StorePhoneClient), nameof(StorePhoneClient.GetLocalizedDisplayName))]
    internal static class BrokerPhoneClientNamePatch
    {
        [HarmonyPostfix]
        private static void AfterGetLocalizedDisplayName(StorePhoneClient __instance, ref string __result)
        {
            if (__instance != null && __instance.dialogFuncId == BrokerPhoneContact.DialogFunctionId)
                __result = ModText.Get("speaker_broker");
        }
    }
}
