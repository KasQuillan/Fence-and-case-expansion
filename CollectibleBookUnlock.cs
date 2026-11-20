using System;
using System.Collections.Generic;
using HarmonyLib;

namespace DeepSpacePawn
{
    internal static class CollectibleBookUnlock
    {
        private const string ModId = "fence_case_expansion";
        private const string PreviousModId = "deep_space_pawn";
        internal const string UnlockKey = "case_seller.lv3_collection_book_given";
        private static bool errorLogged;

        internal static void RecordAcquired()
        {
            if (!PlayerStore.HasInstance)
                return;
            try
            {
                if (!ModHelper.GetModDataBool(ModId, UnlockKey, false))
                {
                    ModHelper.SetModDataBool(ModId, UnlockKey, true);
                    UnityEngine.Debug.Log("[FenceCaseExpansion] Unlocked collectible buyer contact from the Lost Property Archive.");
                }
            }
            catch (Exception exception) { LogError(exception); }
        }

        internal static void RecordItem(GameItem item)
        {
            if (PlayerStore.HasInstance && IsOwnedArchive(item))
                RecordAcquired();
        }

        internal static bool EnsureUnlocked()
        {
            if (!PlayerStore.HasInstance)
                return false;
            try
            {
                if (ModHelper.GetModDataBool(ModId, UnlockKey, false))
                    return true;

                EmporiumEntry entry = EmporiumEntry.Instance;
                if (entry == null)
                    return false;

                // Old saves and debug-spawned archives may have the item but
                // lack the story's delivery flag. Search owned storage only.
                var visited = new HashSet<GraphNodeStorage>();
                GraphNodeStorage[] roots = {
                    entry.invElement, entry.backInvinvElement, entry.frontInvinvElement,
                    entry.backInvinvElementCounter, entry.showcaseElement, entry.hiddenElement
                };
                foreach (GraphNodeStorage root in roots)
                {
                    if (!ContainsArchive(root, visited))
                        continue;
                    RecordAcquired();
                    return ModHelper.GetModDataBool(ModId, UnlockKey, false);
                }

                var bags = AccessTools.Field(typeof(PlayerStore), "saveBags")?.GetValue(PlayerStore.Instance)
                    as Dictionary<string, GameItem>;
                if (bags != null)
                {
                    foreach (GameItem bag in bags.Values)
                    {
                        if (!ContainsArchive(bag, visited))
                            continue;
                        RecordAcquired();
                        return ModHelper.GetModDataBool(ModId, UnlockKey, false);
                    }
                }
            }
            catch (Exception exception) { LogError(exception); }
            return false;
        }

        private static bool IsOwnedArchive(GameItem item)
        {
            // Use the stable mod sprite identity, not the translated title or
            // generic 'collection' item ID shared by unrelated paper books.
            return item != null && GeneralHelper.IsItemOwned(item)
                && item.spritePath == "collection_mini"
                && (item.spriteAtlasPath == ModId || item.spriteAtlasPath == PreviousModId);
        }

        private static bool ContainsArchive(GraphNodeStorage node, HashSet<GraphNodeStorage> visited)
        {
            if (node == null || !visited.Add(node))
                return false;
            GameItem item = node as GameItem;
            if (IsOwnedArchive(item))
                return true;
            if (item != null && item.contentWindow != null
                && ContainsArchive(item.contentWindow.child, visited))
                return true;

            GameInventory inventory = node as GameInventory;
            if (inventory != null && inventory.childItems != null)
            {
                foreach (GameItem child in inventory.childItems)
                    if (ContainsArchive(child, visited))
                        return true;
            }
            if (node.children != null)
            {
                foreach (GraphNodeStorage child in node.children)
                    if (ContainsArchive(child, visited))
                        return true;
            }
            return false;
        }

        private static void LogError(Exception exception)
        {
            if (errorLogged)
                return;
            errorLogged = true;
            UnityEngine.Debug.LogWarning("[FenceCaseExpansion] Could not synchronize archive buyer access: " + exception);
        }
    }
}
