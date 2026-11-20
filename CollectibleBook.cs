using System.Collections.Generic;

namespace DeepSpacePawn
{
    internal static class CollectibleBook
    {
        private const string ModId = "fence_case_expansion";
        private const string BookId = "collection";
        private const float BookDisplayScale = 1.8f;
        private const float BookDisplayWidth = 330f * BookDisplayScale;
        private const float BookDisplayHeight = 423f * BookDisplayScale;
        private static readonly HashSet<PaperUI> BoundPapers = new HashSet<PaperUI>();

        internal static void Register()
        {
            ModHook.OnModAssetsLoaded += RegisterLocalizedBook;
        }

        internal static void Unregister()
        {
            ModHook.OnModAssetsLoaded -= RegisterLocalizedBook;
        }

        private static void RegisterLocalizedBook(LoadedMod mod)
        {
            if (mod == null || mod.Manifest == null || mod.Manifest.ID != ModId)
                return;

            ModHook.OnModAssetsLoaded -= RegisterLocalizedBook;
            ModHelper.RegisterPaperBook(ModId, CreateBookData());
            ModHelper.OnPaperOpened(ModId, BookId, Refresh);
        }

        internal static GameItem Spawn()
        {
            return ModHelper.SpawnPaperItem(ModId, BookId);
        }

        internal static void Refresh(PaperUI paper)
        {
            if (paper == null)
                return;

            // Opening this mod's registered archive also repairs old saves
            // whose archive item predates the buyer-unlock story flag.
            CollectibleBookUnlock.RecordAcquired();

            // The close glyph is already painted into collection.png. Keep the
            // book's custom chrome list intact; SetChrome replaces that list
            // with generated defaults and makes the close hitbox disappear on
            // the next rebuild.
            paper.SetSize(BookDisplayWidth, BookDisplayHeight);
            paper.OnAction("collection_close", () => paper.Close());
            BindRefreshOnPageShow(paper);
            RefreshEntries(paper);
        }

        private static void BindRefreshOnPageShow(PaperUI paper)
        {
            if (!BoundPapers.Add(paper))
                return;

            // OnPaperOpened runs whenever the book is shown. The PaperUI object
            // survives Close(), so keep one page callback for its lifetime.
            paper.OnPageShown((book, page) => RefreshEntries(book));
        }

        private static void RefreshEntries(PaperUI paper)
        {
            if (paper == null)
                return;

            CollectibleTracker.ScanPlayerInventory();
            foreach (CollectibleItems.Definition definition in CollectibleItems.All)
            {
                string key = CollectibleTracker.DataKey(definition.ItemId);
                bool found = ModHelper.GetModDataBool(ModId, key + ".found", false);
                string icon = found ? definition.SpriteKey : "missing_" + definition.SpriteKey;
                string status = found
                    ? ModText.Format("catalog_found_day", ModHelper.GetModDataInt(ModId, key + ".day", 1))
                    : ModText.Get("catalog_missing");
                string name = found ? definition.DisplayName : string.Empty;

                paper.SetSprite("icon_" + definition.SpriteKey, icon);
                paper.SetText("status_" + definition.SpriteKey, status);
                paper.SetText("name_" + definition.SpriteKey, name);
            }
        }

        private static PaperBookData CreateBookData()
        {
            PaperBookData book = new PaperBookData
            {
                id = BookId,
                title = ModText.Get("catalog_title"),
                background = "collection",
                width = BookDisplayWidth,
                height = BookDisplayHeight,
                designWidth = 314,
                designHeight = 402,
                sounds = true,
                draggable = true,
                zoomable = true,
                templates = new List<PaperTemplateData>(),
                pages = new List<PaperPageData>(),
                chrome = new List<PaperElementData>
                {
                    new PaperElementData
                    {
                        type = "button",
                        id = "collection_close_button",
                        x = 272,
                        y = 7,
                        w = 23,
                        h = 23,
                        text = string.Empty,
                        sprite = "collection_close_hitbox",
                        action = "collection_close",
                        raycast = true
                    }
                },
                locales = new List<string>(),
                item = new PaperItemData
                {
                    id = BookId,
                    name = ModText.Get("catalog_title"),
                    description = ModText.Get("catalog_description"),
                    sprite = "collection_mini",
                    value = 0,
                    important = true
                }
            };

            PaperPageData page = new PaperPageData
            {
                name = ModText.Get("catalog_page_title"),
                elements = new List<PaperElementData>()
            };
            page.elements.Add(Text("heading", 18, 13, 278, 24, ModText.Get("catalog_title"), 20));

            for (int i = 0; i < CollectibleItems.All.Count; i++)
            {
                CollectibleItems.Definition definition = CollectibleItems.All[i];
                int column = i % 2;
                int row = i / 2;
                float x = column == 0 ? 17 : 160;
                float y = 45 + row * 107;

                page.elements.Add(Text(
                    "status_" + definition.SpriteKey,
                    x,
                    y,
                    137,
                    17,
                    ModText.Get("catalog_missing"),
                    13));
                page.elements.Add(new PaperElementData
                {
                    type = "image",
                    id = "icon_" + definition.SpriteKey,
                    x = x + 28.5f,
                    y = y + 19,
                    w = 80,
                    h = 53,
                    sprite = "missing_" + definition.SpriteKey,
                    fit = "fit"
                });
                page.elements.Add(Text(
                    "name_" + definition.SpriteKey,
                    x,
                    y + 74,
                    137,
                    18,
                    string.Empty,
                    13));
            }

            book.pages.Add(page);
            return book;
        }

        private static PaperElementData Text(
            string id,
            float x,
            float y,
            float width,
            float height,
            string text,
            float fontSize)
        {
            return new PaperElementData
            {
                type = "text",
                id = id,
                x = x,
                y = y,
                w = width,
                h = height,
                text = text,
                fontSize = fontSize,
                align = "center",
                valign = "middle",
                wrap = false,
                autoHeight = false
            };
        }
    }

    internal static class CollectibleTracker
    {
        private const string ModId = "fence_case_expansion";
        private static bool trackingErrorLogged;

        internal static string DataKey(string itemId)
        {
            return "collectible." + itemId;
        }

        internal static void ScanPlayerInventory()
        {
            EmporiumEntry player = EmporiumEntry.Instance;
            if (player == null || player.invElement == null)
                return;

            foreach (GameItem item in player.invElement.childItems)
                TryRecord(item);

            GameItem backpack = player.selectedBackpack;
            if (backpack == null)
                return;

            GameGridInventory backpackGrid = FindGrid(backpack);
            if (backpackGrid == null)
                return;

            foreach (GameItem item in backpackGrid.childItems)
                TryRecord(item);
        }

        internal static void ScanOpenedCrate(GameItem crate)
        {
            if (crate == null)
                return;

            try
            {
                GameInventory contents = crate.contentWindow == null
                    ? null
                    : crate.contentWindow.child as GameInventory;
                if (contents == null)
                    contents = FindGrid(crate);
                if (contents == null)
                    return;

                foreach (GameItem item in new List<GameItem>(contents.childItems))
                    TryRecord(item, true);
            }
            catch (System.Exception exception)
            {
                if (!trackingErrorLogged)
                {
                    trackingErrorLogged = true;
                    UnityEngine.Debug.LogError(
                        "[DeepSpacePawn] Collectible crate scan skipped: " + exception);
                }
            }
        }

        private static void TryRecord(GameItem item, bool fromOpenedCrate = false)
        {
            try
            {
                if (item == null || !IsCollectible(item.identifier))
                    return;
                if (!fromOpenedCrate && !IsInPlayerStorage(item))
                    return;

                string key = DataKey(item.identifier);
                if (ModHelper.GetModDataBool(ModId, key + ".found", false))
                    return;

                ModHelper.SetModDataInt(ModId, key + ".day", GetCurrentDay());
                ModHelper.SetModDataBool(ModId, key + ".found", true);

                PaperUI openPaper = ModHelper.GetOpenPaper(ModId, "collection");
                if (openPaper != null)
                    CollectibleBook.Refresh(openPaper);
            }
            catch (System.Exception exception)
            {
                // This Harmony callback runs during inventory insertion. Never let
                // an optional discovery record break or stall item generation.
                if (!trackingErrorLogged)
                {
                    trackingErrorLogged = true;
                    UnityEngine.Debug.LogError(
                        "[DeepSpacePawn] Collectible discovery tracking skipped: " + exception);
                }
            }
        }

        private static int GetCurrentDay()
        {
            try
            {
                // StoreStation owns the run's authoritative day counter. The
                // turn manager's GetDays() can still report the starting day
                // while the store is transitioning between turns/scenes.
                int day = StoreStation.GetDayCounter();
                if (day > 0)
                    return day;
            }
            catch
            {
                // Fall through to the remaining date sources.
            }

            try
            {
                GameMaster game = GameMaster.current;
                if (game != null && game.turnManager != null)
                {
                    int day = game.turnManager.GetDays();
                    if (day > 0)
                        return day;
                }
            }
            catch
            {
                // Fall through to the calendar date.
            }

            try
            {
                StoreDate today = StoreDate.GetDateToday();
                if (today != null && today.day > 0)
                    return today.day;
            }
            catch
            {
                // Discovery should never block adding an item to inventory.
            }

            return 1;
        }

        private static bool IsCollectible(string itemId)
        {
            foreach (CollectibleItems.Definition definition in CollectibleItems.All)
            {
                if (definition.ItemId == itemId)
                    return true;
            }

            return false;
        }

        internal static bool IsInPlayerStorage(GameItem item)
        {
            EmporiumEntry player = EmporiumEntry.Instance;
            if (player == null || player.invElement == null)
                return false;

            GameInventory inventory = item.parentInventory;
            while (inventory != null)
            {
                if (inventory == player.invElement)
                    return true;

                GameItem parent = inventory.GetParentItem();
                if (parent == null || !parent.IsTag("BACKPACK_TAG"))
                    return false;

                inventory = parent.parentInventory;
            }

            return false;
        }

        private static GameGridInventory FindGrid(GameItem item)
        {
            if (item.contentWindow != null && item.contentWindow.child != null)
            {
                GameGridInventory grid = FindGrid(item.contentWindow.child);
                if (grid != null)
                    return grid;
            }

            foreach (GraphNodeStorage child in item.children)
            {
                GameGridInventory grid = FindGrid(child);
                if (grid != null)
                    return grid;
            }

            return null;
        }

        private static GameGridInventory FindGrid(GraphNodeStorage node)
        {
            GameGridInventory grid = node as GameGridInventory;
            if (grid != null)
                return grid;

            foreach (GraphNodeStorage child in node.children)
            {
                grid = FindGrid(child);
                if (grid != null)
                    return grid;
            }

            return null;
        }

        [HarmonyLib.HarmonyPatch(typeof(GameItem), "AddParent")]
        private static class CollectibleInventoryPatch
        {
            private static void Postfix(GameItem __instance, bool __result)
            {
                if (!__result || __instance == null)
                    return;

                // This postfix runs for every GameItem.AddParent call, including
                // compatibility probes made by other mods during startup. Never
                // let optional collection tracking break their operation.
                TryRecord(__instance);
                try
                {
                    CollectibleBookUnlock.RecordItem(__instance);
                    Tier3CaseRecruitment.NotifyPlayerItemAdded(__instance);
                }
                catch (System.Exception exception)
                {
                    UnityEngine.Debug.LogWarning(
                        "[DeepSpacePawn] Skipped first-Lv3-case tracking after item parenting: " + exception.Message);
                }
            }
        }
    }
}
