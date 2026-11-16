using System.Collections.Generic;

namespace DeepSpacePawn
{
    /// <summary>
    /// The broker's contact slip is a regular inventory item, not a paper book,
    /// so interacting with it cannot open a document UI.
    /// </summary>
    internal static class UpperContactNote
    {
        private const string ModId = "fence_case_expansion";
        private const string NoteId = "upper_case_contact";

        internal static void Subscribe()
        {
            ModHook.OnModItemDirectoryInit += RegisterItem;
        }

        internal static void Unsubscribe()
        {
            ModHook.OnModItemDirectoryInit -= RegisterItem;
        }

        internal static GameItem Spawn()
        {
            // Spawn through the game's mod-item registry so the registered
            // factory applies the name, texture, description, and footprint.
            return ModHelper.SpawnItem(NoteId);
        }

        internal static void RefreshExisting()
        {
            EmporiumEntry entry = EmporiumEntry.Instance;
            if (entry == null)
                return;

            RefreshInventory(entry.frontInvinvElement);
            RefreshInventory(entry.invElement);
            RefreshInventory(entry.backInvinvElement);
        }

        private static void RefreshInventory(GameGridInventory inventory)
        {
            if (inventory == null || inventory.childItems == null)
                return;

            foreach (GameItem item in new List<GameItem>(inventory.childItems))
            {
                if (item != null && item.identifierName == NoteId)
                    ApplyDefinition(item);
            }
        }

        private static void RegisterItem(ModItemDirectory directory)
        {
            directory.Add(NoteId, Create);
        }

        private static GameItem Create()
        {
            GameItem item = ItemDirectory.CreateEmptyItem(NoteId);
            if (item == null)
                return null;

            ApplyDefinition(item);
            return item;
        }

        private static void ApplyDefinition(GameItem item)
        {
            item.identifierName = NoteId;
            item.name = ModText.Get("contact_card_name");
            item.shortDescription = ModText.Get("contact_card_description");
            item.longDescription = string.Empty;
            item.flavorText = string.Empty;
            item.unitBaseValue = 0;
            item.unitValue = 0;
            item.lateUnitValue = 0;
            item.backupUnitValue = 0;
            item.SetUnitCount(1);
            item.SetGameItemType("DOCUMENT");
            item.SetSpriteAndShapeFromMod(ModId, "card_mini");
            GridShapeBuilder shape = new GridShapeBuilder(2, 1);
            shape.SetDataFill((byte)1);
            item.SetShape(shape.shape);
            item.ValidateShapeState();
        }
    }
}
