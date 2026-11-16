using UnityEngine;

namespace DeepSpacePawn
{
    /// <summary>
    /// Places mod rewards at the same centered counter position used by the
    /// vanilla direct-to-counter flow.
    /// </summary>
    internal static class CounterPlacement
    {
        internal static bool TryPlaceMiddle(GameItem item)
        {
            if (item == null || EmporiumEntry.Instance == null)
                return false;

            GameGridInventory counter = EmporiumEntry.Instance.frontInvinvElement;
            if (counter == null)
                return false;

            GraphUtils.TryAcceptAllMid(counter, item, -1);
            bool placed = counter.childItems.Contains(item);
            if (placed && PlayerStore.HasInstance)
                PlayerStore.Instance.RefreshCounterItem();

            return placed;
        }
    }
}
