using HarmonyLib;

namespace DeepSpacePawn
{
    // The vanilla unlock flow swaps the sprite and rebuilds item shape from the
    // unlocked sprite. Preserve the native crate footprint around that change.
    [HarmonyPatch(typeof(LockHelper), nameof(LockHelper.UnlockContainer))]
    internal static class ModdedCrateShapePatch
    {
        private const string ModId = "fence_case_expansion";
        private const string Lv2SpritePrefix = "lv2_";
        private const string Lv3SpritePrefix = "lv3_";

        internal static GameGridInventory ActivePopulationGrid;

        private sealed class ShapeSnapshot
        {
            public bool IsModdedCrate;
            public bool IsNativeSupplyCrate;
            public GridShape Shape;
            public GridShape ModifiedShape;
            public int ModifiedXOrigin;
            public int ModifiedYOrigin;
            public int ContentCountBefore;
            public string CrateId;
            public string Name;
            public string SpritePath;
            public string SpriteAtlasPath;
        }

        [HarmonyPrefix]
        private static void BeforeUnlock(GameItem __0, out ShapeSnapshot __state)
        {
            __state = null;
            if (__0 == null)
                return;

            bool isModdedCrate = IsModdedCrate(__0);
            bool isNativeSupplyCrate = !isModdedCrate && __0.IsTag("SUPPLY_CRATE");
            if (!isModdedCrate && !isNativeSupplyCrate)
                return;

            GameInventory contentInventory = __0.contentWindow == null
                ? null
                : __0.contentWindow.child as GameInventory;

            __state = new ShapeSnapshot
            {
                IsModdedCrate = isModdedCrate,
                IsNativeSupplyCrate = isNativeSupplyCrate,
                Shape = isModdedCrate && __0.shape != null ? __0.shape.Clone() : null,
                ModifiedShape = isModdedCrate && __0.modifiedShape != null ? __0.modifiedShape.Clone() : null,
                ModifiedXOrigin = __0.modifiedXOrigin,
                ModifiedYOrigin = __0.modifiedYOrigin,
                ContentCountBefore = contentInventory == null ? -1 : contentInventory.childItems.Count,
                CrateId = __0.IsTag("LOOT_CRATE_ID_STRING") ? __0.GetTagReadonly("LOOT_CRATE_ID_STRING").GetString() : "",
                Name = __0.name,
                SpritePath = __0.spritePath,
                SpriteAtlasPath = __0.spriteAtlasPath
            };
        }

        [HarmonyPostfix]
        private static void AfterUnlock(GameItem __0, ShapeSnapshot __state)
        {
            if (__state == null || __0 == null)
                return;

            if (__state.IsNativeSupplyCrate)
            {
                GameInventory contentInventory = __0.contentWindow == null
                    ? null
                    : __0.contentWindow.child as GameInventory;
                int contentCountAfter = contentInventory == null ? -1 : contentInventory.childItems.Count;
                UnityEngine.Debug.Log(
                    "[DeepSpacePawn] Native crate unlock diagnostic: id='" + __state.CrateId
                    + "', name='" + __state.Name
                    + "', sprite='" + __state.SpritePath
                    + "', atlas='" + __state.SpriteAtlasPath
                    + "', contents=" + __state.ContentCountBefore + "->" + contentCountAfter + ".");
                return;
            }

            if (!__state.IsModdedCrate)
                return;

            // Vanilla may resolve the unlocked sprite through the global atlas,
            // so do not re-check the item's post-unlock atlas to identify it.
            // Rebuild the mod sprite key from the state captured before unlock.
            string unlockedSpritePath = __state.SpritePath;
            if (!string.IsNullOrEmpty(unlockedSpritePath) && !unlockedSpritePath.EndsWith("_u"))
                unlockedSpritePath += "_u";
            if (!string.IsNullOrEmpty(unlockedSpritePath))
                __0.SetSpriteAndShapeFromMod(ModId, unlockedSpritePath);

            if (__state.Shape != null)
                __0.SetShape(__state.Shape.Clone());
            __0.modifiedShape = __state.ModifiedShape == null ? null : __state.ModifiedShape.Clone();
            __0.modifiedXOrigin = __state.ModifiedXOrigin;
            __0.modifiedYOrigin = __state.ModifiedYOrigin;

            // Record collectibles only when the player opens a modded crate.
            // Items inside the crate are not considered player inventory until
            // moved, so the normal AddParent inventory hook cannot see them.
            CollectibleTracker.ScanOpenedCrate(__0);
        }

        private static bool IsModdedCrate(GameItem item)
        {
            // Display names can be localized or renamed. Use the mod-owned
            // atlas and sprite namespace so native crates can never enter the
            // custom-crate shape restoration path.
            return item != null
                && item.spriteAtlasPath == ModId
                && !string.IsNullOrEmpty(item.spritePath)
                && (item.spritePath.StartsWith(Lv2SpritePrefix)
                    || item.spritePath.StartsWith(Lv3SpritePrefix));
        }
    }

    // A locked modded crate rejects inventory preflight before its grid search can
    // assign positions. Allow that preflight only while its custom loot is being
    // generated; TryFindOneValidInventorySlot still checks occupied cells and
    // computes the real per-item placement.
    [HarmonyPatch(typeof(GameGridInventory), nameof(GameGridInventory.MayHaveValidInventorySlot))]
    internal static class ModdedCrateSlotSearchPatch
    {
        [HarmonyPrefix]
        private static bool BeforeSlotPreflight(GameGridInventory __instance, GameItem __0, ref bool __result)
        {
            if (ReferenceEquals(__instance, ModdedCrateShapePatch.ActivePopulationGrid))
            {
                __result = __0 != null;
                return false;
            }

            return true;
        }
    }
}
