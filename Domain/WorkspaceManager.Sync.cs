using System;
using System.Collections.Generic;

namespace SmartMouseTiler
{

    public sealed partial class WorkspaceManager
    {
        public SyncResult SyncTiling(List<MonitorSpec> liveMonitors, List<WindowSpec> liveWindows, long focusedWindowId)
        {
            SyncResult result = new SyncResult();
            layoutGeneration++;

            SyncShell(liveMonitors, liveWindows);

            List<string> staleMonIds = new List<string>();
            foreach (string monId in trees.Keys)
            {
                if (!monitors.ContainsKey(monId)) staleMonIds.Add(monId);
            }
            for (int i = 0; i < staleMonIds.Count; i++)
                {
                    BspTree stale;
                    if (trees.TryGetValue(staleMonIds[i], out stale))
                    {
                        List<BspNode> leaves = stale.GetAllLeaves();
                        for (int j = 0; j < leaves.Count; j++)
                        {
                            windowMonitor.Remove(leaves[j].WindowId);
                            windowStates.Remove(leaves[j].WindowId);
                            windowProcessIds.Remove(leaves[j].WindowId);
                        }
                    }
                    trees.Remove(staleMonIds[i]);

                }

            Dictionary<long, WindowSpec> liveMap = new Dictionary<long, WindowSpec>();
            for (int i = 0; i < liveWindows.Count; i++)
            {
                WindowSpec w = liveWindows[i];
                if (!string.IsNullOrEmpty(w.MonitorId) && monitors.ContainsKey(w.MonitorId))
                {
                    liveMap[w.Id] = w;
                }
                else
                {
                    string previousMonitor; int previousPid;
                    if (windowMonitor.TryGetValue(w.Id, out previousMonitor) && monitors.ContainsKey(previousMonitor) &&
                        (!windowProcessIds.TryGetValue(w.Id, out previousPid) || previousPid == 0 || w.ProcessId == 0 || previousPid == w.ProcessId))
                    {
                        w.MonitorId = previousMonitor; w.State = WindowState.Cloaked;
                        liveMap[w.Id] = w;
                    }
                }
            }

            List<long> toRemove = new List<long>();
            foreach (KeyValuePair<long, string> kv in windowMonitor)
            {
                WindowSpec live;
                if (!liveMap.TryGetValue(kv.Key, out live)) continue;
                bool moved = !string.Equals(live.MonitorId, kv.Value, StringComparison.OrdinalIgnoreCase);
                if (!moved) continue;
                BspTree rememberedTree;
                trees.TryGetValue(kv.Value, out rememberedTree);
                if (rememberedTree != null && rememberedTree.Contains(kv.Key)) toRemove.Add(kv.Key);
            }
            for (int i = 0; i < toRemove.Count; i++)
            {
                long id = toRemove[i];
                string oldMon = windowMonitor[id];
                BspTree oldTree;
                if (trees.TryGetValue(oldMon, out oldTree)) oldTree.Remove(id);
                windowMonitor.Remove(id);
                windowStates.Remove(id);
                windowProcessIds.Remove(id);

            }

            List<long> staleIds = new List<long>();
            foreach (long id in windowProcessIds.Keys) if (!liveMap.ContainsKey(id)) staleIds.Add(id);
            foreach (long id in staleIds) windowProcessIds.Remove(id);

            foreach (KeyValuePair<long, WindowSpec> kv in liveMap)
            {
                string monId;
                if (windowMonitor.TryGetValue(kv.Key, out monId))
                {
                    BspTree tree;
                    if (trees.TryGetValue(monId, out tree))
                    {
                        if (kv.Value.State == WindowState.Normal) tree.UpdateMinSize(kv.Key, kv.Value.MinWidth, kv.Value.MinHeight);
                    }
                    windowStates[kv.Key] = kv.Value.State;
                    if (kv.Value.ProcessId != 0) windowProcessIds[kv.Key] = kv.Value.ProcessId;
                }
            }

            foreach (KeyValuePair<string, BspTree> kv in trees)
            {
                MonitorSpec mon;
                if (!monitors.TryGetValue(kv.Key, out mon)) continue;
                RectI effArea = GetEffectiveArea(mon.WorkArea);
                List<long> evicted = kv.Value.EnforceBudget(effArea, InnerGap);
                for (int i = 0; i < evicted.Count; i++)
                {
                    long evId = evicted[i];
                    windowMonitor.Remove(evId);
                    windowStates.Remove(evId);
                    windowProcessIds.Remove(evId);
                    result.OverflowWindowIds.Add(evId);
                }
            }

            List<WindowSpec> enrollmentOrder = new List<WindowSpec>();
            bool focusIsNew = false;
            for (int i = 0; i < liveWindows.Count; i++)
                if (liveWindows[i].Id == focusedWindowId && !windowMonitor.ContainsKey(liveWindows[i].Id) &&
                    liveMap.ContainsKey(liveWindows[i].Id) &&
                    (liveWindows[i].State == WindowState.Normal || (liveWindows[i].State == WindowState.Maximized && TileMaximized))) focusIsNew = true;
            if (focusIsNew)
                for (int i = 0; i < liveWindows.Count; i++) if (liveWindows[i].Id == focusedWindowId) enrollmentOrder.Add(liveWindows[i]);
            for (int i = 0; i < liveWindows.Count; i++)
                if (!focusIsNew || liveWindows[i].Id != focusedWindowId) enrollmentOrder.Add(liveWindows[i]);
            Dictionary<string, long> lastNewWindowByMonitor = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < enrollmentOrder.Count; i++)
            {
                WindowSpec win = enrollmentOrder[i];
                if (!liveMap.ContainsKey(win.Id)) continue;
                if (windowMonitor.ContainsKey(win.Id))
                {

                    string rememberedMon = windowMonitor[win.Id];
                    BspTree rememberedTree;
                    bool treeMember = trees.TryGetValue(rememberedMon, out rememberedTree) && rememberedTree.Contains(win.Id);
                    if (treeMember) continue;
                    if (monitors.ContainsKey(rememberedMon)) win.MonitorId = rememberedMon;

                    if (win.State != WindowState.Normal && !(win.State == WindowState.Maximized && TileMaximized)) continue;
                    windowMonitor.Remove(win.Id);
                }
                if (win.State != WindowState.Normal && !(win.State == WindowState.Maximized && TileMaximized)) continue;
                if (result.OverflowWindowIds.Contains(win.Id)) continue;

                BspTree tree = GetOrCreateTree(win.MonitorId);
                RectI effArea = GetEffectiveArea(monitors[win.MonitorId].WorkArea);
                long targetFocus;
                if (!lastNewWindowByMonitor.TryGetValue(win.MonitorId, out targetFocus))
                {
                    targetFocus = 0;
                    string focusMon;
                    if (win.Id != focusedWindowId && focusedWindowId != 0 &&
                        windowMonitor.TryGetValue(focusedWindowId, out focusMon) &&
                        string.Equals(focusMon, win.MonitorId, StringComparison.OrdinalIgnoreCase)) targetFocus = focusedWindowId;
                }

                if (tree.TryInsert(win.Id, win.MinWidth, win.MinHeight, targetFocus, effArea, InnerGap))
                {
                    windowMonitor[win.Id] = win.MonitorId;
                    windowStates[win.Id] = win.State;
                    windowProcessIds[win.Id] = win.ProcessId;

                    lastNewWindowByMonitor[win.MonitorId] = win.Id;
                }
                else
                {
                    result.OverflowWindowIds.Add(win.Id);
                }
            }

            result.Placements = ComputeAllCurrentTilingPlacements();

            return result;
        }

        private void SyncShell(List<MonitorSpec> liveMonitors, List<WindowSpec> liveWindows)
        {

            Dictionary<string, MonitorSpec> monMap = new Dictionary<string, MonitorSpec>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < liveMonitors.Count; i++)
            {
                if (!string.IsNullOrEmpty(liveMonitors[i].Id) && !liveMonitors[i].WorkArea.IsEmpty) monMap[liveMonitors[i].Id] = liveMonitors[i];
            }
            monitors = monMap;

            HashSet<long> liveIds = new HashSet<long>();
            for (int i = 0; i < liveWindows.Count; i++) liveIds.Add(liveWindows[i].Id);

            PagePruneDead(liveIds);
            HashSet<long> dead = new HashSet<long>();
            CollectDeadIds(windowMonitor.Keys, liveIds, dead);
            CollectDeadIds(windowStates.Keys, liveIds, dead);
            CollectDeadIds(windowProcessIds.Keys, liveIds, dead);
            CollectDeadIds(cascadeSpecs.Keys, liveIds, dead);
            CollectDeadCascadeStackIds(liveIds, dead);
            foreach (long id in dead) RemoveWindowEverywhere(id);

            for (int i = 0; i < liveWindows.Count; i++)
            {
                WindowSpec win = liveWindows[i];
                int previousPid;
                if (windowProcessIds.TryGetValue(win.Id, out previousPid) && previousPid != win.ProcessId)
                    RemoveWindowEverywhere(win.Id);
            }

            MigrateDeadCascadeStacks(CascadeChain());
        }

        private static void CollectDeadIds(IEnumerable<long> keys, HashSet<long> liveIds, HashSet<long> dead)
        {
            foreach (long id in keys) if (!liveIds.Contains(id)) dead.Add(id);
        }

        private void CollectDeadCascadeStackIds(HashSet<long> liveIds, HashSet<long> dead)
        {
            foreach (KeyValuePair<string, List<long>> kv in cascadeStacks)
                for (int i = 0; i < kv.Value.Count; i++)
                    if (!liveIds.Contains(kv.Value[i])) dead.Add(kv.Value[i]);
        }

        private void RemoveWindowEverywhere(long id)
        {
            foreach (KeyValuePair<string, BspTree> kv in trees) kv.Value.Remove(id);
            RibbonRemoveWindow(id);
            windowMonitor.Remove(id);
            windowStates.Remove(id);
            windowProcessIds.Remove(id);
            CascadeRemove(id);
        }
    }
}
