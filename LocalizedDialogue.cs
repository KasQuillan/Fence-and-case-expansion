using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeepSpacePawn
{
    internal static class LocalizedDialogue
    {
        private const string ModId = "fence_case_expansion";

        internal static List<string> Read(string tier, string group, string historyKey)
        {
            string content;
            try
            {
                content = ModHelper.ReadModFileText(ModId, "Dialogue/" + tier + "_dialogue.csv");
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[FenceCaseExpansion] Could not read dialogue index: " + exception.Message);
                return new List<string>();
            }
            if (string.IsNullOrEmpty(content))
                return new List<string>();

            var variantIds = new List<string>();
            var variants = new List<List<string>>();
            foreach (string row in content.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string line = row.Trim().TrimStart('\uFEFF');
                if (line.Length == 0 || line.StartsWith("#"))
                    continue;
                string[] columns = line.Split(',');
                if (columns.Length != 3 || !string.Equals(columns[0].Trim(), group, StringComparison.OrdinalIgnoreCase))
                    continue;

                string variantId = columns[1].Trim();
                string textKey = columns[2].Trim();
                if (variantId.Length == 0 || textKey.Length == 0)
                    continue;
                string text = ModText.Get(textKey);
                if (string.IsNullOrWhiteSpace(text))
                    continue;

                int index = variantIds.FindIndex(id => string.Equals(id, variantId, StringComparison.OrdinalIgnoreCase));
                if (index < 0)
                {
                    variantIds.Add(variantId);
                    variants.Add(new List<string>());
                    index = variants.Count - 1;
                }
                variants[index].Add(text);
            }

            if (variants.Count == 0)
                return new List<string>();

            string previous = ModHelper.GetModData(ModId, historyKey, "");
            var available = new List<int>();
            for (int i = 0; i < variants.Count; i++)
            {
                if (variants.Count == 1 || !string.Equals(variantIds[i], previous, StringComparison.OrdinalIgnoreCase))
                    available.Add(i);
            }
            int selected = available[UnityEngine.Random.Range(0, available.Count)];
            ModHelper.SetModData(ModId, historyKey, variantIds[selected]);
            Debug.Log("[FenceCaseExpansion] Dialogue selected: " + tier + " " + group + "|" + variantIds[selected] + ".");
            return variants[selected];
        }
    }
}
