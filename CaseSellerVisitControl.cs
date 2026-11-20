namespace DeepSpacePawn
{
    internal static class CaseSellerVisitControl
    {
        private const string ModId = "fence_case_expansion";
        private const string PausedKey = "case_seller.visits_paused";

        internal static bool IsPaused
        {
            get { return PlayerStore.HasInstance && ModHelper.GetModDataBool(ModId, PausedKey, false); }
        }

        internal static int EffectiveChance(int originalChance)
        {
            // Keep unlocks and purchased upgrades intact; only mask the
            // effective probability until the player reopens their business.
            return IsPaused ? 0 : originalChance;
        }

        internal static void Pause()
        {
            if (PlayerStore.HasInstance)
                ModHelper.SetModDataBool(ModId, PausedKey, true);
        }

        internal static void Resume()
        {
            if (PlayerStore.HasInstance)
                ModHelper.SetModDataBool(ModId, PausedKey, false);
        }
    }
}
