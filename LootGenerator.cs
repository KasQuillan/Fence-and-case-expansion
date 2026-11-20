using System;
using System.Collections.Generic;
using System.Globalization;

namespace DeepSpacePawn
{
    internal enum LootTier
    {
        Lv2,
        Lv3
    }

    // 负责生成并填充指定等级的箱子；两级共用同一套算法，但各自读取独立配置。
    internal sealed class LootGenerator
    {
        // 当前模组的唯一 ID，用于读取/写入持久化数据。
        private const string ModId = "fence_case_expansion";
        private static readonly Random Random = new Random();

        private readonly Action<string> log;
        private readonly string tierLabel;
        private readonly string settingsPath;
        private readonly string itemsPath;
        private readonly string pityKey;
        private readonly LootTier tier;
        private LootSettings fileSettings;
        private LootSettings settings;
        private List<LootEntry> entries;

        // CSV 配置解析后的运行时参数集合。
        // 这些值会在加载配置时被校验并限制在安全范围内。
        internal sealed class LootSettings
        {
            public double LowBudgetChance = 0.50;
            public int LowBudgetMin = 400;
            public int LowBudgetMax = 500;
            public int HighBudgetMin = 2200;
            public int HighBudgetMax = 2800;
            public double SpendableBudgetFactor = 0.90;
            public double NormalShareMin = 0.30;
            public double NormalShareMax = 0.65;
            public int RareBudgetStartThreshold = 200;
            public int EmptyProtectionBonus = 0;
            public int EmptyProtectionMin = 400;
            public int EmptyProtectionMax = 500;
            public int PityPerMiss = 100;
            public int PityCap = 2000;
            public double ExtraRewardCostFactor = 0.30;
            public double ExtraChance1 = 0.75;
            public double ExtraChance2 = 0.65;
            public double ExtraChance3 = 0.55;
            public double ExtraChance4 = 0.45;
            public int MaxItemsPerPool = 48;

            internal LootSettings Copy()
            {
                return (LootSettings)MemberwiseClone();
            }
        }

        // 单个物品条目的配置记录：对应哪个 case / pool，权重和预算价值。
        private sealed class LootEntry
        {
            public string Case;
            public string Pool;
            public string ItemId;
            public double Weight;
            public long BudgetValue;
        }

        // 运行时生成的候选物品，包含实例、当前估值和是否被禁用。
        private sealed class Candidate
        {
            public LootEntry Entry;
            public GameItem Item;
            public long Value;
            public bool Disabled;
            public SlotMarker PendingSlot;
        }

        // 文件延迟到首次生成时读取，此时模组已注册，外部 CSV 才能可靠读取。
        public LootGenerator(Action<string> log, LootTier tier)
        {
            this.log = log;
            this.tier = tier;
            bool isLv3 = tier == LootTier.Lv3;
            string tierKey = isLv3 ? "lv3" : "lv2";
            tierLabel = isLv3 ? "Lv3" : "Lv2";
            settingsPath = "LootTables/" + tierKey + "_settings.csv";
            itemsPath = "LootTables/" + tierKey + "_items.csv";
            pityKey = tierKey + "_rare_pool_pity";
        }

        internal static LootSettings ReadPackagedDefaults(LootTier tier)
        {
            return new LootGenerator(_ => { }, tier).LoadSettings(embeddedOnly: true);
        }

        internal static LootSettings ReadFileDefaults(LootTier tier)
        {
            return new LootGenerator(_ => { }, tier).LoadSettings();
        }

        // 根据当前 case 和随机预算，清空原物品并重新生成一组符合掉落规则的 loot。
        public void Populate(GameGridInventory grid, string caseKey)
        {
            if (grid == null)
                return;

            GameGridInventory previousGrid = ModdedCrateShapePatch.ActivePopulationGrid;
            ModdedCrateShapePatch.ActivePopulationGrid = grid;
            try
            {
                PopulateCore(grid, caseKey);
            }
            finally
            {
                ModdedCrateShapePatch.ActivePopulationGrid = previousGrid;
            }
        }

        private void PopulateCore(GameGridInventory grid, string caseKey)
        {
            if (fileSettings == null)
            {
                fileSettings = LoadSettings();
                entries = LoadEntries();
                log(tierLabel + " loot config loaded: " + entries.Count + " entries.");
            }
            // 每次生成读取当前设置；不修改文件默认值，也不重抽已生成箱子的内容。
            settings = LootBudgetConfig.Apply(tier, fileSettings);
            log(tierLabel + " loot table entries=" + entries.Count + ", case=" + caseKey + ".");
            ClearOriginalContents(grid);

            int budget = RollBudget();
            int pity = Clamp(ModHelper.GetModDataInt(ModId, pityKey, 0), 0, settings.PityCap);
            int spendable = (int)Math.Floor(budget * settings.SpendableBudgetFactor);
            double normalShare = RandomRange(settings.NormalShareMin, settings.NormalShareMax);
            int normalBudget = (int)Math.Floor(spendable * normalShare);
            int rareBudget = spendable - normalBudget + pity;

            if (rareBudget <= settings.RareBudgetStartThreshold)
            {
                normalBudget = Clamp(
                    budget + settings.EmptyProtectionBonus,
                    settings.EmptyProtectionMin,
                    settings.EmptyProtectionMax);
                rareBudget = 0;
            }

            List<Candidate> normal = BuildCandidates(caseKey, "normal");
            // The CSV pool label determines whether an item belongs in rare.
            // The budget threshold only gates whether this box starts a rare phase;
            // it must not filter individual rare entries by their market value.
            List<Candidate> rare = BuildCandidates(caseKey, "rare");
            int rareCount = 0;
            int addedItems = 0;
            int allRareItemsPlaced = 0;

            if (rareBudget > settings.RareBudgetStartThreshold)
            {
                bool firstRarePlaced = TryPlaceOne(
                    grid,
                    rare,
                    rareBudget,
                    1.0,
                    ref addedItems,
                    ref allRareItemsPlaced,
                    out long cost);

                if (firstRarePlaced)
                {
                    rareBudget -= (int)cost;
                    normalBudget += 100;
                    rareCount++;

                    int extraIndex = 0;
                    while (addedItems < settings.MaxItemsPerPool && TryRollExtraChance(extraIndex))
                    {
                        if (!TryPlaceOne(
                            grid,
                            rare,
                            rareBudget,
                            settings.ExtraRewardCostFactor,
                            ref addedItems,
                            ref allRareItemsPlaced,
                            out cost))
                            break;

                        rareBudget -= (int)cost;
                        normalBudget += 100;
                        rareCount++;
                        extraIndex++;
                    }

                    while (rareBudget > 0 && addedItems < settings.MaxItemsPerPool)
                    {
                        if (!TryPlaceOne(
                            grid,
                            rare,
                            rareBudget,
                            1.0,
                            ref addedItems,
                            ref allRareItemsPlaced,
                            out cost))
                            break;

                        rareBudget -= (int)cost;
                        normalBudget += 100;
                        rareCount++;
                    }
                }
            }

            if (rareBudget > 0)
                normalBudget += rareBudget;

            if (rareCount == 0)
                pity = Math.Min(settings.PityCap, pity + settings.PityPerMiss);
            else if (rareCount > 2)
                pity = 0;

            ModHelper.SetModDataInt(ModId, pityKey, pity);

            int remainingNormal = RollNormalPool(grid, normal, normalBudget, addedItems, ref allRareItemsPlaced);
            if (grid.childItems.Count == 0)
                TryAddEmergencyCredit(grid);

            log(tierLabel + " loot: case=" + caseKey + ", B=" + budget + ", rareHits=" + rareCount +
                ", allRareHits=" + allRareItemsPlaced +
                ", pity=" + pity + ", normalRemaining=" + remainingNormal +
                ", items=" + grid.childItems.Count + ".");
        }

        // 按照低预算/高预算的概率分布随机生成本轮库存额度。
        private int RollBudget()
        {
            if (Random.NextDouble() < settings.LowBudgetChance)
                return Random.Next(settings.LowBudgetMin, settings.LowBudgetMax + 1);

            return Random.Next(settings.HighBudgetMin, settings.HighBudgetMax + 1);
        }

        // 额外稀有奖励的概率按索引递减，模拟“首条稀有后继续追加奖励”的节奏。
        private bool TryRollExtraChance(int index)
        {
            double chance;
            switch (index)
            {
                case 0: chance = settings.ExtraChance1; break;
                case 1: chance = settings.ExtraChance2; break;
                case 2: chance = settings.ExtraChance3; break;
                default: chance = settings.ExtraChance4; break;
            }

            return Random.NextDouble() < chance;
        }

        // 普通池填充：优先消耗剩余预算，直到预算耗尽或上限被达到。
        private int RollNormalPool(
            GameGridInventory grid,
            List<Candidate> candidates,
            int budget,
            int itemCount,
            ref int allRareItemsPlaced)
        {
            int remaining = budget;
            int added = 0;
            while (remaining > 0 && itemCount + added < settings.MaxItemsPerPool)
            {
                if (!TryPlaceOne(
                    grid,
                    candidates,
                    remaining,
                    1.0,
                    ref added,
                    ref allRareItemsPlaced,
                    out long cost))
                    break;

                remaining -= (int)cost;
            }

            return remaining;
        }

        // 尝试在当前池中放入一个候选物品，并保证它不会超过预算和容器容量。
        private bool TryPlaceOne(
            GameGridInventory grid,
            List<Candidate> candidates,
            int budget,
            double costFactor,
            ref int addedItems,
            ref int allRareItemsPlaced,
            out long selectedCost)
        {
            selectedCost = 0;
            while (addedItems < settings.MaxItemsPerPool)
            {
                Candidate candidate = PickCandidate(grid, candidates, budget, costFactor, allRareItemsPlaced);
                if (candidate == null)
                    return false;

                long cost = Math.Max(1, (long)Math.Ceiling(candidate.Value * costFactor));
                ModHelper.SetItemOwnerShip(candidate.Item, true);
                if (candidate.PendingSlot == null || candidate.PendingSlot.TryAcceptOnce(-1) <= 0)
                {
                    log(tierLabel + " slot insert rejected: id=" + candidate.Entry.ItemId +
                        ", alreadyParented=" + (candidate.Item.parentInventory != null) +
                        ", currentItems=" + grid.childItems.Count + ".");
                    candidate.Disabled = true;
                    continue;
                }

                selectedCost = cost;
                addedItems++;
                candidate.PendingSlot = null;
                if (IsAllRareEntry(candidate.Entry))
                {
                    // Entries marked all,rare are shared spice across case types;
                    // allow at most one such item in each box.
                    allRareItemsPlaced++;
                    candidate.Disabled = true;
                    candidate.Item = null;
                }
                else
                {
                    RefillCandidate(candidate);
                }
                return true;
            }

            return false;
        }

        // 从当前可选候选中按权重随机抽取一个，不满足预算/格子条件的会被过滤。
        private Candidate PickCandidate(
            GameGridInventory grid,
            List<Candidate> candidates,
            int budget,
            double costFactor,
            int allRareItemsPlaced)
        {
            List<Candidate> eligible = new List<Candidate>();
            double totalWeight = 0;
            int overBudget = 0;
            int noRoom = 0;

            foreach (Candidate candidate in candidates)
            {
                if (candidate.Disabled || candidate.Item == null || candidate.Value <= 0)
                    continue;
                if (allRareItemsPlaced >= 1 && IsAllRareEntry(candidate.Entry))
                    continue;

                long cost = (long)Math.Ceiling(candidate.Value * costFactor);
                if (cost > budget)
                {
                    overBudget++;
                    continue;
                }
                SlotMarker slot = grid.TryFindOneValidInventorySlot(candidate.Item);
                if (slot == null)
                {
                    noRoom++;
                    continue;
                }

                candidate.PendingSlot = slot;
                eligible.Add(candidate);
                totalWeight += candidate.Entry.Weight;
            }

            if (eligible.Count == 0 || totalWeight <= 0)
            {
                log(tierLabel + " pool has no eligible item: budget=" + budget +
                    ", overBudget=" + overBudget + ", noRoom=" + noRoom + ".");
                return null;
            }

            double roll = Random.NextDouble() * totalWeight;
            foreach (Candidate candidate in eligible)
            {
                roll -= candidate.Entry.Weight;
                if (roll <= 0)
                    return candidate;
            }

            return eligible[eligible.Count - 1];
        }

        private static bool IsAllRareEntry(LootEntry entry)
        {
            return entry != null
                && string.Equals(entry.Case, "all", StringComparison.OrdinalIgnoreCase)
                && string.Equals(entry.Pool, "rare", StringComparison.OrdinalIgnoreCase);
        }

        // 物品被成功放入后，用同配置项的替代实例补齐候选，保证池可以持续滚动。
        private void RefillCandidate(Candidate candidate)
        {
            GameItem replacement = SpawnConfiguredItem(candidate.Entry.ItemId);
            if (replacement == null)
            {
                candidate.Disabled = true;
                candidate.Item = null;
                return;
            }

            candidate.Item = replacement;
            candidate.Value = ResolveBudgetValue(replacement, candidate.Entry, 0);
            candidate.PendingSlot = null;
            if (candidate.Value <= 0)
                candidate.Disabled = true;
        }

        // 根据 CSV 的 case/pool 标签筛选并生成候选；价格不决定候选池归属。
        private List<Candidate> BuildCandidates(string caseKey, string pool)
        {
            List<Candidate> result = new List<Candidate>();
            int matchedEntries = 0;
            int failedSpawns = 0;
            foreach (LootEntry entry in entries)
            {
                if (!string.Equals(entry.Pool, pool, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!string.Equals(entry.Case, "all", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(entry.Case, caseKey, StringComparison.OrdinalIgnoreCase))
                    continue;
                matchedEntries++;

                GameItem item = SpawnConfiguredItem(entry.ItemId);
                if (item == null)
                {
                    failedSpawns++;
                    continue;
                }

                long value = ResolveBudgetValue(item, entry, 0);

                result.Add(new Candidate
                {
                    Entry = entry,
                    Item = item,
                    Value = value
                });
            }

            log(tierLabel + " candidates: case=" + caseKey + ", pool=" + pool +
                ", matched=" + matchedEntries + ", failedSpawns=" + failedSpawns +
                ", usable=" + result.Count + ".");
            return result;
        }

        // 生成符合配置表的实体物品；失败时记录日志并返回 null，避免崩溃。
        private GameItem SpawnConfiguredItem(string itemId)
        {
            try
            {
                // Some directory entries are only templates. Use native
                // factories for filled containers and initialized node effects.
                GameItem item;
                switch (itemId)
                {
                    case "water_tablet_container":
                        item = PreBuiltItemHelper.FullWaterPurificationTabletBox();
                        break;
                    case "water_test_container":
                        item = PreBuiltItemHelper.FullWaterTestStripBox();
                        break;
                    case "nutrient_tablet_container":
                        item = PreBuiltItemHelper.FullNutrientTabletBox();
                        break;
                    case "node_medium":
                        // The vanilla engineering crate uses RandomNode, which
                        // initializes NODE_EFFECT_SUPPORT (20% of nearby stats).
                        // Spawning node_medium by ID leaves it without effects.
                        item = PreBuiltItemHelper.RandomNode();
                        break;
                    case "large_purple_injector":
                        // The directory template is genuine internally, but
                        // lacks the authenticity feature displayed to players.
                        // Use the same fully labelled factory as vanilla crates.
                        item = PreBuiltItemHelper.CreateRealGenuineInjector();
                        break;
                    default:
                        item = ModHelper.SpawnItem(itemId);
                        break;
                }

                if (item == null || !item.CheckValidShapeState())
                {
                    log(tierLabel + " loot skipped invalid item id: " + itemId);
                    return null;
                }

                ModHelper.SetItemOwnerShip(item, true);
                item.ValidateShapeState();
                if (!item.CheckValidShapeState())
                {
                    log(tierLabel + " loot skipped invalid item state after ownership: " + itemId);
                    return null;
                }
                return item;
            }
            catch (Exception exception)
            {
                log(tierLabel + " loot failed to spawn " + itemId + ": " + exception.Message);
                return null;
            }
        }

        // 读取物品的基础价值；若原始数据不成立，则退回到通用字段中找回。
        private static long GetBaseValue(GameItem item)
        {
            long value = 0;
            try { value = item.GetBaseValue(); }
            catch { }
            if (value <= 0) value = item.unitBaseValue;
            if (value <= 0) value = item.unitValue;
            return Math.Max(0, value);
        }

        // 优先使用 CSV 中写死的预算价值，否则回退为物品本体价值或最小规模估值。
        private static long ResolveBudgetValue(GameItem item, LootEntry entry, int minimumValue)
        {
            if (entry.BudgetValue > 0)
                return entry.BudgetValue;

            long value = GetBaseValue(item);
            if (value > 0)
                return value;

            int itemSize = 1;
            try { itemSize = Math.Max(1, item.GetItemSize()); }
            catch { }

            return Math.Max(Math.Max(50, minimumValue), itemSize * 100L);
        }

        // 清理原本容器中的物品，确保本轮生成的 loot 是“全量替换”而非叠加追加。
        private void ClearOriginalContents(GameGridInventory grid)
        {
            List<GameItem> originalItems = new List<GameItem>(grid.childItems);
            foreach (GameItem item in originalItems)
            {
                if (!grid.Expel(item))
                    log(tierLabel + " loot could not remove native item: " + item.name);
            }
        }

        // 如果出现极端情况下没有生成任何物品，给出一份应急能量币，避免空容器。
        private void TryAddEmergencyCredit(GameGridInventory grid)
        {
            GameItem credit = PreBuiltItemHelper.EnergyCredit(100);
            if (credit == null)
                return;

            ModHelper.SetItemOwnerShip(credit, true);
            grid.UncheckedAccept(credit);
        }

        // 读取当前等级的 settings 文件，生成内部配置对象，并在加载后做安全裁剪。
        private LootSettings LoadSettings(bool embeddedOnly = false)
        {
            LootSettings result = new LootSettings();
            string text = embeddedOnly ? null : ReadModFile(settingsPath);
            if (string.IsNullOrEmpty(text))
                text = ReadEmbeddedModFile(settingsPath);

            if (string.IsNullOrEmpty(text))
            {
                log(tierLabel + " settings file missing; hard-coded defaults are active.");
                return result;
            }

            foreach (string rawLine in text.Split('\n'))
            {
                string line = rawLine.Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal))
                    continue;

                string[] columns = line.Split(',');
                if (columns.Length < 2)
                    continue;

                string key = columns[0].Trim();
                string value = columns[1].Trim();
                double number;
                if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out number))
                    continue;

                SetSetting(result, key, number);
            }

            result.LowBudgetChance = Clamp01(result.LowBudgetChance);
            result.SpendableBudgetFactor = Clamp01(result.SpendableBudgetFactor);
            result.NormalShareMin = Clamp01(result.NormalShareMin);
            result.NormalShareMax = Clamp01(result.NormalShareMax);
            if (result.LowBudgetMax < result.LowBudgetMin)
            {
                int swap = result.LowBudgetMin;
                result.LowBudgetMin = result.LowBudgetMax;
                result.LowBudgetMax = swap;
            }
            if (result.HighBudgetMax < result.HighBudgetMin)
            {
                int swap = result.HighBudgetMin;
                result.HighBudgetMin = result.HighBudgetMax;
                result.HighBudgetMax = swap;
            }
            if (result.EmptyProtectionMax < result.EmptyProtectionMin)
            {
                int swap = result.EmptyProtectionMin;
                result.EmptyProtectionMin = result.EmptyProtectionMax;
                result.EmptyProtectionMax = swap;
            }
            if (result.NormalShareMax < result.NormalShareMin)
            {
                double swap = result.NormalShareMin;
                result.NormalShareMin = result.NormalShareMax;
                result.NormalShareMax = swap;
            }
            result.RareBudgetStartThreshold = Math.Max(0, result.RareBudgetStartThreshold);
            result.PityCap = Math.Max(0, result.PityCap);
            result.PityPerMiss = Math.Max(0, result.PityPerMiss);
            result.MaxItemsPerPool = Clamp(result.MaxItemsPerPool, 1, 48);
            result.ExtraRewardCostFactor = Math.Max(0.01, result.ExtraRewardCostFactor);
            result.ExtraChance1 = Clamp01(result.ExtraChance1);
            result.ExtraChance2 = Clamp01(result.ExtraChance2);
            result.ExtraChance3 = Clamp01(result.ExtraChance3);
            result.ExtraChance4 = Clamp01(result.ExtraChance4);
            return result;
        }

        // 将 CSV 单行的 key/value 解析到对应的设置字段中。
        private static void SetSetting(LootSettings settings, string key, double value)
        {
            int intValue = (int)Math.Round(value);
            switch (key)
            {
                case "LowBudgetChance": settings.LowBudgetChance = value; break;
                case "LowBudgetMin": settings.LowBudgetMin = intValue; break;
                case "LowBudgetMax": settings.LowBudgetMax = intValue; break;
                case "HighBudgetMin": settings.HighBudgetMin = intValue; break;
                case "HighBudgetMax": settings.HighBudgetMax = intValue; break;
                case "SpendableBudgetFactor": settings.SpendableBudgetFactor = value; break;
                case "NormalShareMin": settings.NormalShareMin = value; break;
                case "NormalShareMax": settings.NormalShareMax = value; break;
                case "RareBudgetStartThreshold": settings.RareBudgetStartThreshold = intValue; break;
                case "EmptyProtectionBonus": settings.EmptyProtectionBonus = intValue; break;
                case "EmptyProtectionMin": settings.EmptyProtectionMin = intValue; break;
                case "EmptyProtectionMax": settings.EmptyProtectionMax = intValue; break;
                case "PityPerMiss": settings.PityPerMiss = intValue; break;
                case "PityCap": settings.PityCap = intValue; break;
                case "ExtraRewardCostFactor": settings.ExtraRewardCostFactor = value; break;
                case "ExtraChance1": settings.ExtraChance1 = value; break;
                case "ExtraChance2": settings.ExtraChance2 = value; break;
                case "ExtraChance3": settings.ExtraChance3 = value; break;
                case "ExtraChance4": settings.ExtraChance4 = value; break;
                case "MaxItemsPerPool": settings.MaxItemsPerPool = intValue; break;
            }
        }

        // 读取当前等级的 items 文件，构建本次 case 对应的物品词典，过滤掉不合法的数据行。
        private List<LootEntry> LoadEntries()
        {
            string text = ReadModFile(itemsPath);
            List<LootEntry> result = ParseEntries(text);

            if (result.Count == 0)
            {
                string embeddedText = ReadEmbeddedModFile(itemsPath);
                List<LootEntry> embeddedEntries = ParseEntries(embeddedText);
                if (embeddedEntries.Count > 0)
                {
                    log(tierLabel + " item table loaded from embedded fallback: " + embeddedEntries.Count + " entries.");
                    return embeddedEntries;
                }
            }

            if (result.Count == 0)
                log(tierLabel + " item table missing or invalid; no custom loot entries are available.");
            else
                log(tierLabel + " item table loaded from mod files: " + result.Count + " entries.");
            return result;
        }

        private static List<LootEntry> ParseEntries(string text)
        {
            List<LootEntry> result = new List<LootEntry>();
            if (string.IsNullOrEmpty(text))
                return result;

            foreach (string rawLine in text.Split('\n'))
            {
                string line = rawLine.Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal))
                    continue;

                string[] columns = line.Split(',');
                if (columns.Length < 4)
                    continue;

                double weight;
                if (!double.TryParse(columns[3].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out weight) || weight <= 0)
                    continue;

                result.Add(new LootEntry
                {
                    Case = columns[0].Trim().ToLowerInvariant(),
                    Pool = columns[1].Trim().ToLowerInvariant(),
                    ItemId = columns[2].Trim(),
                    Weight = weight,
                    BudgetValue = columns.Length > 4 ? ParseLong(columns[4].Trim()) : 0
                });
            }

            return result;
        }

        private string ReadEmbeddedModFile(string path)
        {
            string resourceName = "DeepSpacePawn." + path.Replace('\\', '.').Replace('/', '.');
            try
            {
                using (System.IO.Stream stream = typeof(LootGenerator).Assembly.GetManifestResourceStream(resourceName))
                {
                    if (stream == null)
                    {
                        log(tierLabel + " embedded resource not found: " + resourceName + ".");
                        return null;
                    }

                    using (System.IO.StreamReader reader = new System.IO.StreamReader(stream))
                        return reader.ReadToEnd();
                }
            }
            catch (Exception exception)
            {
                log(tierLabel + " embedded resource read failed for " + resourceName + ": " + exception.Message);
                return null;
            }
        }

        // 统一读取 mod 目录下的 CSV 文件；失败时通过 log 输出问题并返回 null。
        private string ReadModFile(string path)
        {
            try
            {
                return ModHelper.ReadModFileText(ModId, path);
            }
            catch (Exception exception)
            {
                log(tierLabel + " config read failed for " + path + ": " + exception.Message);
                return null;
            }
        }

        // 在 [min, max] 区间内返回一个均匀随机值。
        private static double RandomRange(double min, double max)
        {
            return min + (max - min) * Random.NextDouble();
        }

        // 解析 CSV 中的整数值，异常时返回 0，避免整个表被一条脏数据拖死。
        private static long ParseLong(string value)
        {
            long parsed;
            return long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed)
                ? Math.Max(0, parsed)
                : 0;
        }

        // 将浮点值锁定到 [0, 1] 范围，保证概率参数不会超出合法区间。
        private static double Clamp01(double value)
        {
            return Math.Max(0.0, Math.Min(1.0, value));
        }

        // 将整数值限制在给定范围内，避免配置异常导致预算或 pity 失控。
        private static int Clamp(int value, int min, int max)
        {
            return Math.Max(min, Math.Min(max, value));
        }
    }
}
