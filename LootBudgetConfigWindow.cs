using System;
using System.Globalization;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace DeepSpacePawn
{
    // 仅为本模组的原版设置页增加预设联动，其他模组的设置页完全沿用原流程。
    internal static class LootBudgetConfigWindow
    {
        private const string ModId = "fence_case_expansion";
        private static readonly ConditionalWeakTable<CustomUIWindow, PreviewSession> Sessions =
            new ConditionalWeakTable<CustomUIWindow, PreviewSession>();

        internal static void Attach(LoadedMod mod, CustomUIWindow window)
        {
            if (mod?.Manifest?.ID != ModId || window == null || !window.IsAlive ||
                window.Get("budget_preset") == null || Sessions.TryGetValue(window, out _))
                return;

            var session = new PreviewSession(window);
            Sessions.Add(window, session);
            session.Bind();
        }

        private sealed class PreviewSession
        {
            private readonly CustomUIWindow window;
            private readonly LootGenerator.LootSettings[] defaults = new LootGenerator.LootSettings[2];
            private readonly LootGenerator.LootSettings[] custom = new LootGenerator.LootSettings[2];
            private string displayedPreset;

            internal PreviewSession(CustomUIWindow window)
            {
                this.window = window;
                for (int i = 0; i < 2; i++)
                {
                    defaults[i] = LootGenerator.ReadFileDefaults((LootTier)i);
                    custom[i] = LootBudgetConfig.ApplyPreset((LootTier)i, defaults[i], LootBudgetConfig.CustomPreset);
                }
            }

            internal void Bind()
            {
                var selector = window.Get("budget_preset");
                int selectedIndex = selector.GetIndex();
                // 用公开的 UI 接口显示当前三个名称，兼容别名不作为可选项展示。
                selector.SetOptions(new[]
                {
                    LootBudgetConfig.DefaultPreset,
                    LootBudgetConfig.FunPreset,
                    LootBudgetConfig.CustomPreset
                }).SetIndex(Math.Max(0, Math.Min(2, selectedIndex)), false);
                window.Get("budget_preset").OnDropdown(_ =>
                {
                    CaptureCustom();
                    Render();
                });
                Render();
            }

            private string SelectedPreset()
            {
                switch (window.Get("budget_preset").GetIndex())
                {
                    case 1: return LootBudgetConfig.FunPreset;
                    case 2: return LootBudgetConfig.CustomPreset;
                    default: return LootBudgetConfig.DefaultPreset;
                }
            }

            private void CaptureCustom()
            {
                if (displayedPreset != LootBudgetConfig.CustomPreset)
                    return;

                for (int i = 0; i < 2; i++)
                {
                    string prefix = i == 0 ? "lv2_" : "lv3_";
                    var value = custom[i];
                    value.LowBudgetChance = Math.Max(0, Math.Min(100,
                        (int)Math.Round(window.Get(prefix + "low_budget_percent").GetFloat()))) / 100.0;
                    value.LowBudgetMin = ReadBudget(prefix + "low_min", value.LowBudgetMin);
                    value.LowBudgetMax = ReadBudget(prefix + "low_max", value.LowBudgetMax);
                    value.HighBudgetMin = ReadBudget(prefix + "high_min", value.HighBudgetMin);
                    value.HighBudgetMax = ReadBudget(prefix + "high_max", value.HighBudgetMax);
                    value.EmptyProtectionMin = ReadBudget(prefix + "protection_min", value.EmptyProtectionMin);
                    value.EmptyProtectionMax = ReadBudget(prefix + "protection_max", value.EmptyProtectionMax);
                }
            }

            private int ReadBudget(string key, int fallback)
            {
                int value;
                return int.TryParse(window.Get(key).GetString(), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out value) ? value : fallback;
            }

            internal void Render()
            {
                displayedPreset = SelectedPreset();
                for (int i = 0; i < 2; i++)
                {
                    bool isCustom = displayedPreset == LootBudgetConfig.CustomPreset;
                    var value = isCustom ? custom[i] :
                        LootBudgetConfig.ApplyPreset((LootTier)i, defaults[i], displayedPreset);
                    WriteFields(i, value, isCustom);
                }
            }

            private void WriteFields(int index, LootGenerator.LootSettings value, bool interactable)
            {
                string prefix = index == 0 ? "lv2_" : "lv3_";
                window.Get(prefix + "low_budget_percent")
                    .SetFloat((float)(value.LowBudgetChance * 100), false).SetInteractable(interactable);
                WriteBudget(prefix + "low_min", value.LowBudgetMin, interactable);
                WriteBudget(prefix + "low_max", value.LowBudgetMax, interactable);
                WriteBudget(prefix + "high_min", value.HighBudgetMin, interactable);
                WriteBudget(prefix + "high_max", value.HighBudgetMax, interactable);
                WriteBudget(prefix + "protection_min", value.EmptyProtectionMin, interactable);
                WriteBudget(prefix + "protection_max", value.EmptyProtectionMax, interactable);
            }

            private void WriteBudget(string key, int value, bool interactable)
            {
                window.Get(key).SetString(value.ToString(CultureInfo.InvariantCulture), false)
                    .SetInteractable(interactable);
            }

            internal void PrepareApply()
            {
                CaptureCustom();
                // 原版 Apply 会读取所有字段；临时还原自定义草稿，防止预设预览覆盖它。
                // Apply 结束后立即恢复预览，不提前写配置，关闭窗口仍能取消未应用的改动。
                for (int i = 0; i < 2; i++)
                    WriteFields(i, custom[i], displayedPreset == LootBudgetConfig.CustomPreset);
            }

            internal void ResetDraft()
            {
                for (int i = 0; i < 2; i++)
                    custom[i] = LootGenerator.ReadPackagedDefaults((LootTier)i);
                Render();
            }
        }

        [HarmonyPatch(typeof(ModConfigWindow), "Open")]
        private static class OpenPatch
        {
            private static void Postfix(LoadedMod __0, CustomUIWindow __result)
            {
                Attach(__0, __result);
            }
        }

        [HarmonyPatch(typeof(ModConfigWindow), "Apply")]
        private static class ApplyPatch
        {
            private static void Prefix(CustomUIWindow __0)
            {
                if (__0 != null && __0.IsAlive && Sessions.TryGetValue(__0, out PreviewSession session))
                    session.PrepareApply();
            }

            private static void Postfix(CustomUIWindow __0)
            {
                if (__0 != null && __0.IsAlive && Sessions.TryGetValue(__0, out PreviewSession session))
                    session.Render();
            }
        }

        [HarmonyPatch(typeof(ModConfigWindow), "ResetWidgets")]
        private static class ResetPatch
        {
            private static void Postfix(CustomUIWindow __0)
            {
                if (__0 != null && __0.IsAlive && Sessions.TryGetValue(__0, out PreviewSession session))
                    session.ResetDraft();
            }
        }
    }
}
