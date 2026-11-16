namespace DeepSpacePawn
{
    internal static class ModText
    {
        private const string ModId = "fence_case_expansion";

        internal static string Get(string key)
        {
            return ModHelper.GetLocalized(ModId, key);
        }

        internal static string Format(string key, params object[] args)
        {
            return ModHelper.GetLocalized(ModId, key, args);
        }
    }
}
