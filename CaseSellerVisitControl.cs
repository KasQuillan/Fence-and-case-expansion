namespace DeepSpacePawn
{
    internal static class CaseSellerVisitControl
    {
        private const string ModId = "fence_case_expansion";
        private const string PausedKey = "case_seller.visits_paused";

        internal static bool IsPaused
        {
            get { return PlayerStore.HasInstance && ModHelper.GetModDataBool(ModId, PausedKey, false); }
        }

        internal static int EffectiveChance(int originalChance)
        {
            // 电话暂停收货时返回 0；已买的概率升级仍在存档里，恢复收货后继续使用。
            return IsPaused ? 0 : originalChance;
        }

        // 两层卖家共用的队尾入口。返回 true 表示本层队列里已有卖家，
        // 调用方随即清除预约日期；此时 NPC 还没有到柜，箱子也还没有创建。
        internal static bool QueueBookedSeller(StoreClientManager manager, StoreClient seller, string tierPrefix)
        {
            var queue = manager.clientStack;
            if (queue == null)
                return false;

            // 按层级 ID 前缀去重。同层已排队的其他箱型也会占用这次预约。
            StoreClient booked = queue.Find(client => client?.identifier?.StartsWith(
                tierPrefix, System.StringComparison.Ordinal) == true);
            if (booked == null)
            {
                manager.AddClient(seller);
                booked = seller;
            }
            // 原版 AddClient 可因顾客过滤条件提前返回。检查实际队列，失败则保留预约。
            // 下面日志中的位置只是此刻的快照；之后其他钩子仍有机会修改队列。
            int index = queue.IndexOf(booked);
            if (index < 0)
            {
                UnityEngine.Debug.LogWarning("[DeepSpacePawn] Booking retained: seller did not enter the queue: " + booked.identifier);
                return false;
            }
            UnityEngine.Debug.Log("[DeepSpacePawn] Day " + StoreStation.GetDayCounter()
                + ": booked seller " + booked.identifier + " at queue position " + (index + 1) + ".");
            return true;
        }

        internal static void Pause()
        {
            if (PlayerStore.HasInstance)
                ModHelper.SetModDataBool(ModId, PausedKey, true);
        }

        internal static void Resume()
        {
            if (PlayerStore.HasInstance)
                ModHelper.SetModDataBool(ModId, PausedKey, false);
        }
    }
}
