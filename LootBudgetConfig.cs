using System;

namespace DeepSpacePawn
{
    // 使用原版模组设置页及其独立持久化配置，不写回作者的掉落表。
    internal static class LootBudgetConfig
    {
        private const string ModId = "fence_case_expansion";
        // Choices 同时也是持久化的值，保持双语且固定，切换游戏语言后仍能识别。
        internal const string DefaultPreset = "标准模式 / Standard";
        internal const string FunPreset = "充裕物资 / Abundant supplies";
        internal const string CustomPreset = "自定义 / Custom";
        private const string LegacyDefaultPreset = "恢复默认 / Default";
        private const string LegacyFunPreset = "更爽的模式 / More rewarding";
        internal const int MaxBudget = 1000000;
        private static ConfigEntry<string> preset;
        private static TierEntries lv2;
        private static TierEntries lv3;

        private sealed class TierEntries
        {
            internal readonly LootGenerator.LootSettings Defaults;
            internal readonly ConfigEntry<int> LowChance;
            internal readonly ConfigEntry<int> LowMin;
            internal readonly ConfigEntry<int> LowMax;
            internal readonly ConfigEntry<int> HighMin;
            internal readonly ConfigEntry<int> HighMax;
            internal readonly ConfigEntry<int> ProtectionMin;
            internal readonly ConfigEntry<int> ProtectionMax;

            internal TierEntries(ModConfig config, LootTier tier)
            {
                Defaults = LootGenerator.ReadPackagedDefaults(tier);
                string prefix = tier == LootTier.Lv3 ? "lv3_" : "lv2_";
                string section = tier == LootTier.Lv3 ? "Lv3 / 三级箱" : "Lv2 / 二级箱";
                LowChance = config.Define(prefix + "low_budget_percent",
                    (int)Math.Round(Defaults.LowBudgetChance * 100), section,
                    () => ModText.Get("config_low_chance"), 0, 100,
                    () => ModText.Get("config_low_chance_tip"), false);
                LowMin = DefineBudget(config, prefix + "low_min", Defaults.LowBudgetMin, section, "config_low_min");
                LowMax = DefineBudget(config, prefix + "low_max", Defaults.LowBudgetMax, section, "config_low_max");
                HighMin = DefineBudget(config, prefix + "high_min", Defaults.HighBudgetMin, section, "config_high_min");
                HighMax = DefineBudget(config, prefix + "high_max", Defaults.HighBudgetMax, section, "config_high_max");
                ProtectionMin = DefineBudget(config, prefix + "protection_min", Defaults.EmptyProtectionMin,
                    section, "config_protection_min", "config_protection_tip");
                ProtectionMax = DefineBudget(config, prefix + "protection_max", Defaults.EmptyProtectionMax,
                    section, "config_protection_max", "config_protection_tip");
            }
        }

        internal static void Register()
        {
            if (preset != null)
                return;

            ModConfig config = ModHelper.GetConfig(ModId);
            preset = config.Define("budget_preset", DefaultPreset, "Budget / 预算",
                () => ModText.Get("config_budget_preset"),
                // 旧名称仅供读取既有配置；设置页只显示前三个当前名称。
                new[] { DefaultPreset, FunPreset, CustomPreset, LegacyDefaultPreset, LegacyFunPreset },
                () => ModText.Get("config_budget_preset_tip"), false);
            lv2 = new TierEntries(config, LootTier.Lv2);
            lv3 = new TierEntries(config, LootTier.Lv3);

            if (preset.Value == LegacyDefaultPreset)
                preset.Set(DefaultPreset);
            else if (preset.Value == LegacyFunPreset)
                preset.Set(FunPreset);
        }

        private static ConfigEntry<int> DefineBudget(ModConfig config, string key, int value,
            string section, string labelKey, string tooltipKey = "config_budget_tip")
        {
            // 不设滑条范围，让玩家直接输入整数；实际使用前统一裁剪并整理上下限。
            return config.Define(key, value, section, () => ModText.Get(labelKey),
                null, null, () => ModText.Get(tooltipKey), false);
        }

        internal static LootGenerator.LootSettings Apply(LootTier tier, LootGenerator.LootSettings fileDefaults)
        {
            return ApplyPreset(tier, fileDefaults, preset == null ? DefaultPreset : preset.Value);
        }

        // 设置页预览使用尚未应用的下拉选项，生成物资使用已保存的选项。
        internal static LootGenerator.LootSettings ApplyPreset(LootTier tier,
            LootGenerator.LootSettings fileDefaults, string selectedPreset)
        {
            LootGenerator.LootSettings result = fileDefaults.Copy();
            if (preset == null || selectedPreset == DefaultPreset)
                return result;

            TierEntries fields = tier == LootTier.Lv3 ? lv3 : lv2;
            if (selectedPreset == FunPreset)
            {
                // 每次都以随 DLL 打包的原始默认值为基准，绝不对上次结果再次乘 1.5。
                result.LowBudgetChance = 0.20;
                result.LowBudgetMin = Scale(fields.Defaults.LowBudgetMin);
                result.LowBudgetMax = Scale(fields.Defaults.LowBudgetMax);
                result.HighBudgetMin = Scale(fields.Defaults.HighBudgetMin);
                result.HighBudgetMax = Scale(fields.Defaults.HighBudgetMax);
            }
            else if (selectedPreset == CustomPreset)
            {
                result.LowBudgetChance = Math.Max(0, Math.Min(100, fields.LowChance.Value)) / 100.0;
                result.LowBudgetMin = fields.LowMin.Value;
                result.LowBudgetMax = fields.LowMax.Value;
                result.HighBudgetMin = fields.HighMin.Value;
                result.HighBudgetMax = fields.HighMax.Value;
                result.EmptyProtectionMin = fields.ProtectionMin.Value;
                result.EmptyProtectionMax = fields.ProtectionMax.Value;
            }

            NormalizeRange(ref result.LowBudgetMin, ref result.LowBudgetMax);
            NormalizeRange(ref result.HighBudgetMin, ref result.HighBudgetMax);
            NormalizeRange(ref result.EmptyProtectionMin, ref result.EmptyProtectionMax);
            return result;
        }

        private static int Scale(int value)
        {
            return (int)Math.Max(0, Math.Min(MaxBudget, Math.Round(value * 1.5, MidpointRounding.AwayFromZero)));
        }

        private static void NormalizeRange(ref int min, ref int max)
        {
            int first = Math.Max(0, Math.Min(MaxBudget, min));
            int second = Math.Max(0, Math.Min(MaxBudget, max));
            min = Math.Min(first, second);
            max = Math.Max(first, second);
        }
    }
}
