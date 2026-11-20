using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace DeepSpacePawn
{
    /// <summary>
    /// Rebinds custom crate sprites after save data has reconstructed inventory
    /// items. Mod sprites are available at this point, but loaded GameItems may
    /// still hold only the serialized sprite key and display the missing icon.
    /// </summary>
    internal static class ModdedCrateSpriteRestore
    {
        private const string ModId = "fence_case_expansion";
        private const string PreviousModId = "deep_space_pawn";
        private const int ModdedCaseGridWidth = 8;
        private const int ModdedCaseGridHeight = 8;

        private sealed class ShapeSnapshot
        {
            internal GridShape Shape;
            internal GridShape ModifiedShape;
            internal int ModifiedXOrigin;
            internal int ModifiedYOrigin;

            internal ShapeSnapshot(GameItem item)
            {
                Shape = item.shape == null ? null : item.shape.Clone();
                ModifiedShape = item.modifiedShape == null ? null : item.modifiedShape.Clone();
                ModifiedXOrigin = item.modifiedXOrigin;
                ModifiedYOrigin = item.modifiedYOrigin;
            }

            internal void Restore(GameItem item)
            {
                if (Shape != null)
                    item.SetShape(Shape.Clone());
                item.modifiedShape = ModifiedShape == null ? null : ModifiedShape.Clone();
                item.modifiedXOrigin = ModifiedXOrigin;
                item.modifiedYOrigin = ModifiedYOrigin;
            }
        }

        internal static void Subscribe()
        {
            ModHook.OnGameLoadedLate -= RestoreSavedCrateSprites;
            ModHook.OnGameLoadedLate += RestoreSavedCrateSprites;
        }

        internal static void Unsubscribe()
        {
            ModHook.OnGameLoadedLate -= RestoreSavedCrateSprites;
        }

        internal static void RestoreDecodedTree(GameItem root)
        {
            if (root == null)
                return;
            try
            {
                // Third-party storage (such as Poster Stash) deserializes a
                // detached item tree that is not in any vanilla inventory.
                // Repair it immediately, before it is presented to the player.
                var visited = new HashSet<GameItem>();
                int restored = 0;
                RestoreItemTree(root, visited, ref restored);
                if (restored > 0)
                    Debug.Log("[FenceCaseExpansion] Restored decoded modded crates: " + restored + ".");
            }
            catch (System.Exception exception)
            {
                // Optional mod presentation recovery must never abort another
                // mod's inventory deserialization or discard its item tree.
                Debug.LogWarning("[FenceCaseExpansion] Could not restore decoded crate presentation: " + exception);
            }
        }

        private static void RestoreSavedCrateSprites()
        {
            if (EmporiumEntry.Instance == null)
                return;

            var visited = new HashSet<GameItem>();
            int restored = 0;
            EmporiumEntry entry = EmporiumEntry.Instance;
            RestoreInventory(entry.invElement, visited, ref restored);
            RestoreInventory(entry.backInvinvElement, visited, ref restored);
            RestoreInventory(entry.frontInvinvElement, visited, ref restored);
            RestoreInventory(entry.backInvinvElementCounter, visited, ref restored);
            RestoreInventory(entry.showcaseElement, visited, ref restored);
            RestoreInventory(entry.bazarLeftinvElement, visited, ref restored);
            RestoreInventory(entry.hiddenElement, visited, ref restored);
            RestoreInventory(entry.soldElement, visited, ref restored);
            RestoreInventory(entry.trashcanInvElement, visited, ref restored);

            Dictionary<string, GameItem> savedBags = PlayerStore.HasInstance
                ? AccessTools.Field(typeof(PlayerStore), "saveBags").GetValue(PlayerStore.Instance) as Dictionary<string, GameItem>
                : null;
            if (savedBags != null)
            {
                foreach (GameItem bag in savedBags.Values)
                    RestoreItemTree(bag, visited, ref restored);
            }

            if (restored > 0)
                Debug.Log("[DeepSpacePawn] Restored modded crate sprites after load: " + restored + ".");
        }

        private static void RestoreInventory(GameInventory inventory, HashSet<GameItem> visited, ref int restored)
        {
            if (inventory == null)
                return;

            // Snapshot the list because restoring a sprite can cause shape
            // validation and inventory notifications.
            var items = new List<GameItem>(inventory.childItems);
            foreach (GameItem item in items)
                RestoreItemTree(item, visited, ref restored);
        }

        private static void RestoreItemTree(GameItem item, HashSet<GameItem> visited, ref int restored)
        {
            if (item == null || !visited.Add(item))
                return;

            if (TryGetSpriteKey(item, out string spriteKey))
            {
                ShapeSnapshot shape = new ShapeSnapshot(item);
                item.SetSpriteAndShapeFromMod(ModId, spriteKey);
                shape.Restore(item);

                // Save data rebuilds the content inventory from the vanilla
                // crate template, whose grid is smaller than the modded case.
                // Restore the enlarged grid before the saved tree is displayed
                // so items placed in the extra rows/columns remain reachable.
                GameGridInventory contentGrid = FindContentGrid(item);
                if (contentGrid != null)
                    contentGrid.SetShape(ModdedCaseGridWidth, ModdedCaseGridHeight);

                restored++;
            }

            if (item.contentWindow != null && item.contentWindow.child != null)
                RestoreNodeTree(item.contentWindow.child, visited, ref restored);

            foreach (GraphNodeStorage child in item.children)
                RestoreNodeTree(child, visited, ref restored);
        }

        private static void RestoreNodeTree(GraphNodeStorage node, HashSet<GameItem> visited, ref int restored)
        {
            if (node == null)
                return;

            GameItem item = node as GameItem;
            if (item != null)
            {
                RestoreItemTree(item, visited, ref restored);
                return;
            }

            GameInventory inventory = node as GameInventory;
            if (inventory != null)
            {
                RestoreInventory(inventory, visited, ref restored);
                return;
            }

            foreach (GraphNodeStorage child in node.children)
                RestoreNodeTree(child, visited, ref restored);
        }

        private static GameGridInventory FindContentGrid(GameItem item)
        {
            if (item == null)
                return null;

            if (item.contentWindow != null && item.contentWindow.child != null)
            {
                GameGridInventory grid = FindContentGrid(item.contentWindow.child);
                if (grid != null)
                    return grid;
            }

            foreach (GraphNodeStorage child in item.children)
            {
                GameGridInventory grid = FindContentGrid(child);
                if (grid != null)
                    return grid;
            }

            return null;
        }

        private static GameGridInventory FindContentGrid(GraphNodeStorage node)
        {
            GameGridInventory grid = node as GameGridInventory;
            if (grid != null)
                return grid;

            if (node == null)
                return null;

            foreach (GraphNodeStorage child in node.children)
            {
                grid = FindContentGrid(child);
                if (grid != null)
                    return grid;
            }

            return null;
        }

        private static bool TryGetSpriteKey(GameItem item, out string spriteKey)
        {
            spriteKey = null;
            if (item == null)
                return false;

            // Do not capture another mod's similarly named sprite or item.
            if (item.spriteAtlasPath != ModId && item.spriteAtlasPath != PreviousModId)
                return false;

            // GameItem keeps the mod sprite key when serialized. Prefer it to
            // the display name so players can freely rename individual cases.
            if (TryGetSpriteKeyFromSavedSpritePath(item, out spriteKey))
                return true;

            // Backward compatibility for older saves that lack spritePath.
            if (string.IsNullOrEmpty(item.name))
                return false;

            string tierPrefix;
            string displayType;
            if (item.name.StartsWith("二级"))
            {
                tierPrefix = "lv2_";
                displayType = item.name.Substring(2);
            }
            else if (item.name.StartsWith("三级"))
            {
                tierPrefix = "lv3_";
                displayType = item.name.Substring(2);
            }
            else
            {
                return false;
            }

            string crateType;
            if (displayType.Contains("后勤物资箱")) crateType = "service";
            else if (displayType.Contains("安保物证箱")) crateType = "evidence";
            else if (displayType.Contains("安保物资箱")) crateType = "security";
            else if (displayType.Contains("医疗物资箱")) crateType = "medical";
            else if (displayType.Contains("工程物资箱")) crateType = "engineering";
            else return false;

            bool isLocked = item.IsTag("LOCKED_CONTAINER_TAG")
                && item.GetTagReadonly("LOCK_STATUS") != null
                && item.GetTagReadonly("LOCK_STATUS").GetBool();
            spriteKey = tierPrefix + crateType + (isLocked ? "_lock" : "_lock_u");
            return true;
        }

        private static bool TryGetSpriteKeyFromSavedSpritePath(GameItem item, out string spriteKey)
        {
            spriteKey = null;
            string savedPath = item.spritePath;
            if (string.IsNullOrEmpty(savedPath))
                return false;

            string tierPrefix = savedPath.StartsWith("lv2_") ? "lv2_"
                : savedPath.StartsWith("lv3_") ? "lv3_"
                : null;
            if (tierPrefix == null)
                return false;

            string typeAndState = savedPath.Substring(tierPrefix.Length);
            string crateType;
            if (typeAndState.StartsWith("service_")) crateType = "service";
            else if (typeAndState.StartsWith("evidence_")) crateType = "evidence";
            else if (typeAndState.StartsWith("security_")) crateType = "security";
            else if (typeAndState.StartsWith("medical_")) crateType = "medical";
            else if (typeAndState.StartsWith("engineering_")) crateType = "engineering";
            else return false;

            bool isLocked = item.IsTag("LOCKED_CONTAINER_TAG")
                && item.GetTagReadonly("LOCK_STATUS") != null
                && item.GetTagReadonly("LOCK_STATUS").GetBool();
            spriteKey = tierPrefix + crateType + (isLocked ? "_lock" : "_lock_u");
            return true;
        }
    }

    [HarmonyPatch(typeof(SaveManager), nameof(SaveManager.DecodeNodes))]
    internal static class ModdedCrateDecodePatch
    {
        [HarmonyPostfix]
        internal static void AfterDecode(GameItem __result)
        {
            ModdedCrateSpriteRestore.RestoreDecodedTree(__result);
        }
    }
}
