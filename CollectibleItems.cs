using System.Collections.Generic;

namespace DeepSpacePawn
{
    /// <summary>
    /// Definitions and item-directory factories for the collectible objects.
    /// These items are intentionally excluded from Lv2 and can be configured in the Lv3 loot table.
    /// </summary>
    internal static class CollectibleItems
    {
        private const string ModId = "fence_case_expansion";
        private const string ContrabandTag = "CONTRABAND_ITEM_TAG";
        internal const string CollectibleItemType = "DSP_COLLECTIBLE";
        private const string ContrabandItemType = "CONTRABAND";
        private const string ContrabandLevelTag = "CONTRABAND_LEVEL";
        private const string ContrabandLevelHigh = "CONTRABAND_LEVEL_HIGH";
        private const int BaseValue = 2500;

        internal sealed class Definition
        {
            public readonly string ItemId;
            public readonly string SpriteKey;
            public readonly string NameKey;
            public readonly string UsageKey;
            public readonly string StoryKey;
            public string DisplayName { get { return ModText.Get(NameKey); } }
            public string UsageText { get { return ModText.Get(UsageKey); } }
            public string BackgroundStory { get { return ModText.Get(StoryKey); } }
            public readonly int ShapeWidth;
            public readonly int ShapeHeight;

            public Definition(
                string itemId,
                string spriteKey,
                string nameKey,
                string usageKey,
                string storyKey,
                int shapeWidth = 0,
                int shapeHeight = 0)
            {
                ItemId = itemId;
                SpriteKey = spriteKey;
                NameKey = nameKey;
                UsageKey = usageKey;
                StoryKey = storyKey;
                ShapeWidth = shapeWidth;
                ShapeHeight = shapeHeight;
            }
        }

        internal static readonly IReadOnlyList<Definition> All = new List<Definition>
        {
            new Definition("dsp_collectible_bond", "bond", "item_bond_name", "collectible_usage", "item_bond_story"),
            new Definition("dsp_collectible_fake_id", "fake_id", "item_fake_id_name", "collectible_usage", "item_fake_id_story", 3, 2),
            new Definition("dsp_collectible_gov_tape", "gov_tape", "item_gov_tape_name", "collectible_usage", "item_gov_tape_story"),
            new Definition("dsp_collectible_med_report", "med_report", "item_med_report_name", "collectible_usage", "item_med_report_story"),
            new Definition("dsp_collectible_secret_doc", "secret_doc", "item_secret_doc_name", "collectible_usage", "item_secret_doc_story"),
            new Definition("dsp_collectible_secret_parts", "secret_parts", "item_secret_parts_name", "collectible_usage", "item_secret_parts_story"),
        };

        internal static void Subscribe()
        {
            ModHook.OnModItemDirectoryInit += RegisterItems;
        }

        internal static void Unsubscribe()
        {
            ModHook.OnModItemDirectoryInit -= RegisterItems;
        }

        internal static void RefreshSavedPrices()
        {
            EmporiumEntry entry = EmporiumEntry.Instance;
            if (entry == null)
                return;

            var visited = new HashSet<GameItem>();
            int updated = 0;
            RefreshInventory(entry.invElement, visited, ref updated);
            RefreshInventory(entry.backInvinvElement, visited, ref updated);
            RefreshInventory(entry.frontInvinvElement, visited, ref updated);
            RefreshInventory(entry.backInvinvElementCounter, visited, ref updated);
            RefreshInventory(entry.showcaseElement, visited, ref updated);
            RefreshInventory(entry.bazarLeftinvElement, visited, ref updated);
            RefreshInventory(entry.hiddenElement, visited, ref updated);

            if (entry.selectedBackpack != null)
                RefreshItemTree(entry.selectedBackpack, visited, ref updated);

            if (updated > 0)
                UnityEngine.Debug.Log("[DeepSpacePawn] Updated saved collectible prices to " + BaseValue + ": " + updated + ".");
        }

        private static void RefreshInventory(GameInventory inventory, HashSet<GameItem> visited, ref int updated)
        {
            if (inventory == null)
                return;

            foreach (GameItem item in new List<GameItem>(inventory.childItems))
                RefreshItemTree(item, visited, ref updated);
        }

        private static void RefreshItemTree(GameItem item, HashSet<GameItem> visited, ref int updated)
        {
            if (item == null || !visited.Add(item))
                return;

            string itemId = string.IsNullOrEmpty(item.identifierName) ? item.identifier : item.identifierName;
            Definition definition = FindDefinition(itemId);
            if (definition != null)
            {
                GridShape originalShape = item.shape == null ? null : item.shape.Clone();
                GridShape originalModifiedShape = item.modifiedShape == null ? null : item.modifiedShape.Clone();
                int modifiedXOrigin = item.modifiedXOrigin;
                int modifiedYOrigin = item.modifiedYOrigin;
                item.SetSpriteAndShapeFromMod(ModId, definition.SpriteKey);
                if (originalShape != null)
                    item.SetShape(originalShape);
                item.modifiedShape = originalModifiedShape;
                item.modifiedXOrigin = modifiedXOrigin;
                item.modifiedYOrigin = modifiedYOrigin;
                item.name = definition.DisplayName;
                item.shortDescription = definition.UsageText;
                item.longDescription = ModText.Get("collectible_long_description");
                item.flavorText = definition.BackgroundStory;
                item.unitBaseValue = BaseValue;
                item.unitValue = BaseValue;
                item.lateUnitValue = 0;
                item.backupUnitValue = BaseValue;
                updated++;
            }

            if (item.contentWindow != null && item.contentWindow.child != null)
                RefreshNodeTree(item.contentWindow.child, visited, ref updated);

            foreach (GraphNodeStorage child in item.children)
                RefreshNodeTree(child, visited, ref updated);
        }

        private static void RefreshNodeTree(GraphNodeStorage node, HashSet<GameItem> visited, ref int updated)
        {
            if (node == null)
                return;

            GameItem item = node as GameItem;
            if (item != null)
            {
                RefreshItemTree(item, visited, ref updated);
                return;
            }

            GameInventory inventory = node as GameInventory;
            if (inventory != null)
            {
                RefreshInventory(inventory, visited, ref updated);
                return;
            }

            foreach (GraphNodeStorage child in node.children)
                RefreshNodeTree(child, visited, ref updated);
        }

        private static Definition FindDefinition(string itemId)
        {
            foreach (Definition definition in All)
            {
                if (definition.ItemId == itemId)
                    return definition;
            }

            return null;
        }

        private static void RegisterItems(ModItemDirectory directory)
        {
            foreach (Definition definition in All)
            {
                Definition current = definition;
                directory.Add(current.ItemId, () => Create(current));
            }
        }

        private static GameItem Create(Definition definition)
        {
            GameItem item = ItemDirectory.CreateEmptyItem(definition.ItemId);
            if (item == null)
                return null;

            item.identifierName = definition.ItemId;
            item.name = definition.DisplayName;
            item.shortDescription = definition.UsageText;
            item.longDescription = ModText.Get("collectible_long_description");
            item.flavorText = definition.BackgroundStory;
            item.unitBaseValue = BaseValue;
            item.unitValue = BaseValue;
            item.lateUnitValue = 0;
            item.backupUnitValue = BaseValue;
            item.SetUnitCount(1);
            item.SetGameItemType(CollectibleItemType);
            item.SetGameItemType(ContrabandItemType);
            item.EnableTag(ModText.Get("tag_collectible"), true);
            item.EnableTag(ContrabandTag, true);
            item.ModifyTag(ContrabandLevelTag, tag => tag.Enable().SetString(ContrabandLevelHigh), true);
            item.SetSpriteAndShapeFromMod(ModId, definition.SpriteKey);
            if (definition.ShapeWidth > 0 && definition.ShapeHeight > 0)
            {
                GridShapeBuilder shape = new GridShapeBuilder(definition.ShapeWidth, definition.ShapeHeight);
                shape.SetDataFill((byte)1);
                item.SetShape(shape.shape);
            }
            item.ValidateShapeState();

            return item;
        }
    }
}
