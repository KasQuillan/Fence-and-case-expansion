using System.Collections.Generic;
using HarmonyLib;

namespace DeepSpacePawn
{
    public sealed class ModEntry : IMod
    {
        private const string ModId = "fence_case_expansion";
        private const string PreviousModId = "deep_space_pawn";
        private const int CaseGridWidth = 8;
        private const int CaseGridHeight = 8;
        private ModLog log;
        private static LootGenerator lv2LootGenerator;
        private static LootGenerator lv3LootGenerator;

        private sealed class ShapeSnapshot
        {
            public GridShape Shape;
            public GridShape ModifiedShape;

            public ShapeSnapshot(GameItem item)
            {
                Shape = item.shape == null ? null : item.shape.Clone();
                ModifiedShape = item.modifiedShape == null ? null : item.modifiedShape.Clone();
            }

            public ShapeSnapshot(GridShape shape, GridShape modifiedShape)
            {
                Shape = shape == null ? null : shape.Clone();
                ModifiedShape = modifiedShape == null ? null : modifiedShape.Clone();
            }
        }

        internal enum CaseType
        {
            Service,
            Security,
            Evidence,
            Medical,
            Engineering
        }

        internal enum CaseTier
        {
            Lv2,
            Lv3
        }

        public void Init(ModManifest manifest)
        {
            log = new ModLog(manifest);
            LootBudgetConfig.Register();
            ModHook.OnGameLoadedLate += MigratePreviousModData;
            new Harmony("fence_case_expansion.modded_crate_shape").PatchAll(typeof(ModEntry).Assembly);
            CollectibleBook.Register();
            ModdedCrateSpriteRestore.Subscribe();
            log.Log("Fence Case Expansion mod loaded.");
        }

        private void MigratePreviousModData()
        {
            try
            {
                List<string> keys = ModHelper.GetModDataKeys(PreviousModId);
                if (keys == null)
                    return;

                int migrated = 0;
                foreach (string key in keys)
                {
                    if (ModHelper.HasModData(ModId, key))
                        continue;

                    string value = ModHelper.GetModData(PreviousModId, key, "");
                    ModHelper.SetModData(ModId, key, value);
                    migrated++;
                }

                if (migrated > 0)
                    log.Log("Migrated " + migrated + " saved mod-data values from the previous mod ID.");
            }
            catch (System.Exception exception)
            {
                log.Log("Could not migrate saved data from the previous mod ID: " + exception.Message);
            }
        }

        public void OnEnable()
        {
            ModdedCrateSpriteRestore.Subscribe();
            lv2LootGenerator = new LootGenerator(message => log.Log(message), LootTier.Lv2);
            lv3LootGenerator = new LootGenerator(message => log.Log(message), LootTier.Lv3);
            UpperContactNote.Subscribe();
            CollectibleItems.Subscribe();
            CaseSellerRecruitment.Subscribe();
            AddCollectibleSpawnButtons();
            AddCollectionBookSpawnButton();
            AddSpawnButton("Spawn Lv2 Service Case", CaseType.Service, CaseTier.Lv2);
            AddSpawnButton("Spawn Lv2 Security Case", CaseType.Security, CaseTier.Lv2);
            AddSpawnButton("Spawn Lv2 Evidence Case", CaseType.Evidence, CaseTier.Lv2);
            AddSpawnButton("Spawn Lv2 Medical Case", CaseType.Medical, CaseTier.Lv2);
            AddSpawnButton("Spawn Lv2 Engineering Case", CaseType.Engineering, CaseTier.Lv2);
            AddSpawnButton("Spawn Lv3 Service Case", CaseType.Service, CaseTier.Lv3);
            AddSpawnButton("Spawn Lv3 Security Case", CaseType.Security, CaseTier.Lv3);
            AddSpawnButton("Spawn Lv3 Evidence Case", CaseType.Evidence, CaseTier.Lv3);
            AddSpawnButton("Spawn Lv3 Medical Case", CaseType.Medical, CaseTier.Lv3);
            AddSpawnButton("Spawn Lv3 Engineering Case", CaseType.Engineering, CaseTier.Lv3);
            AddNativeSpawnButton("Spawn Native Service Crate (vanilla loot)", CaseType.Service);
            AddNativeSpawnButton("Spawn Native Security Crate (vanilla loot)", CaseType.Security);
            AddNativeSpawnButton("Spawn Native Evidence Crate (vanilla loot)", CaseType.Evidence);
            AddNativeSpawnButton("Spawn Native Medical Crate (vanilla loot)", CaseType.Medical);
            AddNativeSpawnButton("Spawn Native Engineering Crate (vanilla loot)", CaseType.Engineering);

        }

        public void OnDisable()
        {
            ModHook.OnGameLoadedLate -= MigratePreviousModData;
            CollectibleBook.Unregister();
            CollectibleItems.Unsubscribe();
            UpperContactNote.Unsubscribe();
            CaseSellerRecruitment.Unsubscribe();
            ModdedCrateSpriteRestore.Unsubscribe();
            lv2LootGenerator = null;
            lv3LootGenerator = null;
            ModHelper.RemoveDebugFunctions(ModId);
        }

        private void AddCollectibleSpawnButtons()
        {
            foreach (CollectibleItems.Definition definition in CollectibleItems.All)
            {
                CollectibleItems.Definition current = definition;
                ModHelper.AddDebugFunction(
                    ModId,
                    ModHelper.DEBUG_CATEGORY_SPAWN,
                    "Spawn Collectible: " + current.SpriteKey,
                    () => SpawnCollectible(current));
            }
        }

        private void AddCollectionBookSpawnButton()
        {
            ModHelper.AddDebugFunction(
                ModId,
                ModHelper.DEBUG_CATEGORY_SPAWN,
                "Spawn Collectible Catalog",
                SpawnCollectionBook);
        }

        private void SpawnCollectionBook()
        {
            GameItem item = CollectibleBook.Spawn();
            if (item == null)
            {
                log.Log("Collectible catalog spawn failed: paper book is not registered.");
                return;
            }

            ModHelper.SetItemOwnerShip(item, true);
            ModHelper.MoveItemToInventory(item);
        }

        private void SpawnCollectible(CollectibleItems.Definition definition)
        {
            GameItem item = ModHelper.SpawnItem(definition.ItemId);
            if (item == null)
            {
                log.Log("Collectible spawn failed: item definition is not registered: " + definition.ItemId);
                return;
            }

            ModHelper.SetItemOwnerShip(item, true);
            ModHelper.MoveItemToInventory(item);
            string shape = item.shape == null
                ? "<null>"
                : item.shape.width + "x" + item.shape.height;
            log.Log(
                "Collectible spawned: " + definition.ItemId
                + ", value=" + item.GetBaseValue()
                + ", sprite=" + item.spritePath
                + ", modSprite=" + item.useSpriteFromMod
                + ", shape=" + shape
                + ", valid=" + item.CheckValidShapeState() + ".");
        }

        private void AddSpawnButton(string label, CaseType type, CaseTier tier)
        {
            ModHelper.AddDebugFunction(
                ModId,
                ModHelper.DEBUG_CATEGORY_SPAWN,
                label,
                () => SpawnCase(type, tier));
        }

        private void AddNativeSpawnButton(string label, CaseType type)
        {
            ModHelper.AddDebugFunction(
                ModId,
                ModHelper.DEBUG_CATEGORY_SPAWN,
                label,
                () => SpawnNativeCrate(type));
        }

        private static GameItem CreateNativeCrate(CaseType type)
        {
            switch (type)
            {
                case CaseType.Service:
                    return PreBuiltItemHelper.LootCrateService();
                case CaseType.Security:
                    return PreBuiltItemHelper.LootCrateSecurity();
                case CaseType.Evidence:
                    return PreBuiltItemHelper.LootCrateEvidence();
                case CaseType.Medical:
                    return PreBuiltItemHelper.LootCrateMedical();
                case CaseType.Engineering:
                    return PreBuiltItemHelper.LootCrateEngineering();
                default:
                    return null;
            }
        }

        private void SpawnNativeCrate(CaseType type)
        {
            GameItem box = CreateNativeCrate(type);
            if (box == null)
            {
                log.Log("Native crate spawn failed: vanilla crate factory returned null.");
                return;
            }

            GameGridInventory innerGrid = FindInnerGrid(box);
            string crateId = box.IsTag("LOOT_CRATE_ID_STRING")
                ? box.GetTagReadonly("LOOT_CRATE_ID_STRING").GetString()
                : "<missing>";
            int itemCount = innerGrid == null ? -1 : innerGrid.childItems.Count;
            log.Log(
                "Native crate factory: type=" + type.ToString().ToLowerInvariant()
                + ", identifier=" + box.identifier
                + ", lootId=" + crateId
                + ", items=" + itemCount + ".");

            ModHelper.SetItemOwnerShip(box, true);
            ModHelper.MoveItemToInventory(box);
        }

        internal static GameItem CreateCase(CaseType type, CaseTier tier)
        {
            GameItem box;

            switch (type)
            {
                case CaseType.Service:
                    box = PreBuiltItemHelper.LootCrateService();
                    break;
                case CaseType.Security:
                    box = PreBuiltItemHelper.LootCrateSecurity();
                    break;
                case CaseType.Evidence:
                    box = PreBuiltItemHelper.LootCrateEvidence();
                    break;
                case CaseType.Medical:
                    box = PreBuiltItemHelper.LootCrateMedical();
                    break;
                case CaseType.Engineering:
                    box = PreBuiltItemHelper.LootCrateEngineering();
                    break;
                default:
                    return null;
            }

            if (box == null)
                return null;

            ShapeSnapshot originalShape = new ShapeSnapshot(box);
            box.name = GetCaseName(type, tier);
            box.shortDescription = GetCaseDescription(type, tier);
            string flavorText = GetCaseFlavorText(type, tier);
            if (flavorText != null)
                box.flavorText = flavorText;

            string lockedSprite = GetLockSpriteName(type, tier);
            if (lockedSprite != null)
                ApplyStateSprite(box, lockedSprite, originalShape);

            GameGridInventory innerGrid = FindInnerGrid(box);
            if (innerGrid != null)
                innerGrid.SetShape(CaseGridWidth, CaseGridHeight);

            return box;
        }

        private static string GetCaseDescription(CaseType type, CaseTier tier)
        {
            return ModText.Get(GetCaseTextKey(type, tier, "description"));
        }

        private static string GetCaseTextKey(CaseType type, CaseTier tier, string suffix)
        {
            string tierKey = tier == CaseTier.Lv2 ? "lv2" : "lv3";
            string caseKey = type.ToString().ToLowerInvariant();
            return "case_" + tierKey + "_" + caseKey + "_" + suffix;
        }

        // 灰色斜体描述对应 flavorText。null 表示保留原版文本；把对应 return 的 null
        // 替换为 "你的描述"，即可单独覆盖那一种箱子和等级的描述。
        private static string GetCaseFlavorText(CaseType type, CaseTier tier)
        {
            return ModText.Get(GetCaseTextKey(type, tier, "flavor"));
        }

        private static string GetCaseName(CaseType type, CaseTier tier)
        {
            return ModText.Get(GetCaseTextKey(type, tier, "name"));
        }

        private static string GetLockSpriteName(CaseType type, CaseTier tier)
        {
            string levelPrefix = tier == CaseTier.Lv2 ? "lv2_" : "lv3_";
            switch (type)
            {
                case CaseType.Service:
                    return levelPrefix + "service_lock";
                case CaseType.Security:
                    return levelPrefix + "security_lock";
                case CaseType.Evidence:
                    return levelPrefix + "evidence_lock";
                case CaseType.Medical:
                    return levelPrefix + "medical_lock";
                case CaseType.Engineering:
                    return levelPrefix + "engineering_lock";
                default:
                    return null;
            }
        }

        private static void ApplyStateSprite(GameItem item, string spriteName, ShapeSnapshot shapeToPreserve = null)
        {
            if (shapeToPreserve == null)
                shapeToPreserve = new ShapeSnapshot(item);

            item.SetSpriteAndShapeFromMod(ModId, spriteName);

            RestoreOuterShape(item, shapeToPreserve);
        }

        private static void RestoreOuterShape(GameItem item, ShapeSnapshot snapshot)
        {
            if (item == null || snapshot == null)
                return;

            if (snapshot.Shape != null)
                item.SetShape(snapshot.Shape.Clone());

            item.modifiedShape = snapshot.ModifiedShape == null ? null : snapshot.ModifiedShape.Clone();
        }

        private static GameGridInventory FindInnerGrid(GameItem box)
        {
            if (box.contentWindow != null && box.contentWindow.child != null)
            {
                GameGridInventory windowGrid = FindInnerGrid(box.contentWindow.child);
                if (windowGrid != null)
                    return windowGrid;
            }

            foreach (GraphNodeStorage child in box.children)
            {
                GameGridInventory grid = FindInnerGrid(child);
                if (grid != null)
                    return grid;
            }

            return null;
        }

        private static GameGridInventory FindInnerGrid(GraphNodeStorage node)
        {
            GameGridInventory grid = node as GameGridInventory;
            if (grid != null)
                return grid;

            foreach (GraphNodeStorage child in node.children)
            {
                grid = FindInnerGrid(child);
                if (grid != null)
                    return grid;
            }

            return null;
        }

        internal static bool PopulateCaseContents(GameItem box, CaseType type, CaseTier tier)
        {
            if (box == null)
                return false;

            GameGridInventory innerGrid = FindInnerGrid(box);
            if (innerGrid == null)
            {
                UnityEngine.Debug.LogWarning("[DeepSpacePawn] Could not find the content grid for " + tier + " " + type + " case.");
                return false;
            }

            LootGenerator lootGenerator = tier == CaseTier.Lv3 ? lv3LootGenerator : lv2LootGenerator;
            if (lootGenerator == null)
            {
                UnityEngine.Debug.LogWarning("[DeepSpacePawn] Loot generator is not initialized for " + tier + " cases.");
                return false;
            }

            lootGenerator.Populate(innerGrid, type.ToString().ToLowerInvariant());
            return true;
        }

        private void SpawnCase(CaseType type, CaseTier tier)
        {
            string tierLabel = tier == CaseTier.Lv2 ? "Lv2" : "Lv3";
            GameItem box = CreateCase(type, tier);
            if (box == null)
            {
                log.Log(tierLabel + " case spawn failed: native crate creation returned null.");
                return;
            }

            GameGridInventory innerGrid = FindInnerGrid(box);
            if (innerGrid == null)
            {
                log.Log(tierLabel + " case spawn failed: native crate content grid was not found.");
                return;
            }

            log.Log(tierLabel + " case outer shape preserved: " + box.CheckValidShapeState());
            log.Log(tierLabel + " case content grid: " + innerGrid.inventoryShape.width + "x" + innerGrid.inventoryShape.height);

            PopulateCaseContents(box, type, tier);

            GameGridInventory playerInventory = EmporiumEntry.Instance.invElement;
            // The game blocks interaction with unowned items, so mark the test
            // crate as owned before putting it into the player's inventory.
            ModHelper.SetItemOwnerShip(box, true);
            ModHelper.MoveItemToInventory(box);
            log.Log(tierLabel + " case parent is player inventory: " + (box.parentInventory == playerInventory));
            log.Log(tierLabel + " case listed in player inventory: " + playerInventory.childItems.Contains(box));
        }
    }
}
