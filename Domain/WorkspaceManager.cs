using System;
using System.Collections.Generic;

namespace SmartMouseTiler
{

    public sealed partial class WorkspaceManager
    {
        private Dictionary<string, BspTree> trees = new Dictionary<string, BspTree>(StringComparer.OrdinalIgnoreCase);

        private Dictionary<string, MonitorSpec> monitors = new Dictionary<string, MonitorSpec>(StringComparer.OrdinalIgnoreCase);

        private Dictionary<long, string> windowMonitor = new Dictionary<long, string>();

        private Dictionary<long, WindowState> windowStates = new Dictionary<long, WindowState>();

        private Dictionary<long, int> windowProcessIds = new Dictionary<long, int>();

        private Dictionary<string, BspTree> undoTrees;

        private Dictionary<long, string> undoOwnership;

        private Dictionary<long, int> undoIdentities;

        public bool ReflowOnMinimize;

        public bool TileMaximized;

        private int layoutGeneration;

        public int LayoutGeneration { get { return layoutGeneration; } }

        public static int NextGap(int gap)
        {
            switch (gap) { case 0: return 4; case 4: return 6; case 6: return 8; case 8: return 12; default: return 0; }
        }

        public int OuterGap = 4;

        public int InnerGap = 6;

        public const int PageEdgeBandPx = 40;

        public RectI GetEffectiveArea(RectI workArea)
        {
            int pad = OuterGap;
            if (pad <= 0) return workArea;
            if (workArea.Width <= pad * 2 + BspTree.DefaultMinTileWidth ||
                workArea.Height <= pad * 2 + BspTree.DefaultMinTileHeight)
            {
                return workArea;
            }
            return new RectI(workArea.Left + pad, workArea.Top + pad, workArea.Right - pad, workArea.Bottom - pad);
        }

        public void ResetAllRatios()
        {
            layoutGeneration++;
            foreach (BspTree tree in trees.Values)
            {
                tree.ResetRatios();
            }
            ResetRibbonRatios();
        }

        public void RemoveWindow(long windowId)
        {
            layoutGeneration++;
            string monitorId;
            BspTree tree;
            if (windowMonitor.TryGetValue(windowId, out monitorId) && trees.TryGetValue(monitorId, out tree)) tree.Remove(windowId);
            windowMonitor.Remove(windowId);
            windowStates.Remove(windowId);
            windowProcessIds.Remove(windowId);
            CascadeRemove(windowId);
            RibbonRemoveWindow(windowId);
        }

        internal List<WindowSpec> GetParkedSnapshot()
        {
            List<WindowSpec> result = new List<WindowSpec>();
            foreach (KeyValuePair<long, string> item in windowMonitor)
            {
                BspTree tree; BspNode leaf; int pid;
                if (!trees.TryGetValue(item.Value, out tree)) continue;
                leaf = tree.FindLeaf(item.Key);
                if (leaf == null) continue;
                windowProcessIds.TryGetValue(item.Key, out pid);
                result.Add(new WindowSpec(item.Key, item.Value, leaf.MinWidth, leaf.MinHeight, leaf.Bounds, WindowState.Cloaked, pid));
            }
            return result;
        }

        private int VisibleCount(BspNode node)
        {
            if (node == null) return 0;
            WindowState state;
            if (node.IsLeaf) return windowStates.TryGetValue(node.WindowId, out state) && state == WindowState.Minimized ? 0 : 1;
            return VisibleCount(node.First) + VisibleCount(node.Second);
        }

        public bool IsWindowParked(long windowId)
        {
            WindowState spec;
            if (!windowStates.TryGetValue(windowId, out spec)) return false;
            return spec == WindowState.Minimized || spec == WindowState.Cloaked ||
                   spec == WindowState.Hung || spec == WindowState.Foreign;
        }

        public int TilingVisibleCount(string monitorId)
        {
            BspTree tree;
            if (monitorId == null || !trees.TryGetValue(monitorId, out tree)) return 0;
            int n = 0;
            List<BspNode> leaves = tree.GetAllLeaves();
            for (int i = 0; i < leaves.Count; i++)
            {
                WindowState st;
                if (windowStates.TryGetValue(leaves[i].WindowId, out st) && st == WindowState.Normal) n++;
            }
            return n;
        }

        public long FindNeighbor(long windowId, TileDirection direction)
        {
            RectI source; string monitorId;
            if (!TryGetTileBounds(windowId, out source) || !windowMonitor.TryGetValue(windowId, out monitorId)) return 0;
            BspTree tree; if (!trees.TryGetValue(monitorId, out tree)) return 0;
            long best = 0; long bestPrimary = long.MaxValue; long bestSecondary = long.MaxValue;
            tree = DisplayTree(tree);
            MonitorSpec monitor; if (monitors.TryGetValue(monitorId, out monitor)) tree.ComputeLayout(GetEffectiveArea(monitor.WorkArea), InnerGap);
            List<BspNode> leaves = tree.GetAllLeaves();
            for (int i=0;i<leaves.Count;i++)
            {
                BspNode node=leaves[i]; if(node.WindowId==windowId || IsWindowParked(node.WindowId))continue;
                RectI r=node.Bounds; int primary,secondary;
                if(direction==TileDirection.Left){if(r.Right>source.Left)continue;primary=source.Left-r.Right;secondary=Math.Abs((r.Top+r.Bottom)-(source.Top+source.Bottom));}
                else if(direction==TileDirection.Right){if(r.Left<source.Right)continue;primary=r.Left-source.Right;secondary=Math.Abs((r.Top+r.Bottom)-(source.Top+source.Bottom));}
                else if(direction==TileDirection.Up){if(r.Bottom>source.Top)continue;primary=source.Top-r.Bottom;secondary=Math.Abs((r.Left+r.Right)-(source.Left+source.Right));}
                else {if(r.Top<source.Bottom)continue;primary=r.Top-source.Bottom;secondary=Math.Abs((r.Left+r.Right)-(source.Left+source.Right));}
                if(primary<bestPrimary || (primary==bestPrimary && secondary<bestSecondary)){best=node.WindowId;bestPrimary=primary;bestSecondary=secondary;}
            }
            return best;
        }

        public void RefreshMonitors(List<MonitorSpec> fresh)
        {
            if (fresh == null) return;
            Dictionary<string, MonitorSpec> monMap = new Dictionary<string, MonitorSpec>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < fresh.Count; i++)
            {
                if (!string.IsNullOrEmpty(fresh[i].Id) && !fresh[i].WorkArea.IsEmpty) monMap[fresh[i].Id] = fresh[i];
            }
            if (monMap.Count > 0) monitors = monMap;
        }

        internal List<MonitorSpec> MonitorsByGeometry()
        {
            List<MonitorSpec> list = new List<MonitorSpec>(monitors.Values);
            list.Sort(delegate(MonitorSpec a, MonitorSpec b)
            {
                int cmp = a.FullBounds.Left.CompareTo(b.FullBounds.Left);
                if (cmp == 0) cmp = a.FullBounds.Top.CompareTo(b.FullBounds.Top);
                return cmp == 0 ? string.CompareOrdinal(a.Id, b.Id) : cmp;
            });
            return list;
        }

        public bool ContainsWindow(long windowId)
        {
            return windowMonitor.ContainsKey(windowId);
        }

        public bool TryGetWindowState(long windowId, out WindowState state)
        {
            return windowStates.TryGetValue(windowId, out state);
        }

        public bool TryGetMonitorId(long windowId, out string monitorId)
        {
            return windowMonitor.TryGetValue(windowId, out monitorId);
        }

        public bool TryGetTileBounds(long windowId, out RectI bounds)
        {
            string monId;
            if (windowMonitor.TryGetValue(windowId, out monId))
            {
                BspTree tree;
                if (trees.TryGetValue(monId, out tree))
                {
                    BspNode leaf = tree.FindLeaf(windowId);
                    if (leaf != null)
                    {
                        if (!IsWindowParked(windowId))
                        {
                            MonitorSpec monitor;
                            if (monitors.TryGetValue(monId, out monitor))
                            {
                                Dictionary<long, RectI> displayed = DisplayTree(tree).ComputeLayout(GetEffectiveArea(monitor.WorkArea), InnerGap);
                                if (displayed.TryGetValue(windowId, out bounds)) return true;
                            }
                        }
                        bounds = leaf.Bounds;
                        return true;
                    }
                }
            }
            bounds = new RectI(0, 0, 0, 0);
            return false;
        }

        public List<WindowPlacement> ComputeAllCurrentTilingPlacements()
        {
            List<WindowPlacement> list = new List<WindowPlacement>();
            foreach (KeyValuePair<string, MonitorSpec> kv in monitors)
            {
                BspTree tree;
                if (!trees.TryGetValue(kv.Key, out tree) || tree.Root == null) continue;
                RectI effArea = GetEffectiveArea(kv.Value.WorkArea);
                List<long> evicted = tree.EnforceBudget(effArea, InnerGap);
                if (evicted.Count > 0) layoutGeneration++;
                for (int i = 0; i < evicted.Count; i++)
                {
                    windowMonitor.Remove(evicted[i]);
                    windowStates.Remove(evicted[i]);

                    windowProcessIds.Remove(evicted[i]);
                }
                Dictionary<long, RectI> layout = DisplayTree(tree).ComputeLayout(effArea, InnerGap);
                foreach (KeyValuePair<long, RectI> cell in layout)
                {
                    WindowState spec;
                    if (windowStates.TryGetValue(cell.Key, out spec) && spec != WindowState.Normal) continue;
                    list.Add(new WindowPlacement(cell.Key, kv.Key, cell.Value));
                }
            }
            return list;
        }

        private BspTree GetOrCreateTree(string monitorId)
        {
            BspTree tree;
            if (!trees.TryGetValue(monitorId, out tree))
            {
                tree = new BspTree();
                trees[monitorId] = tree;
            }
            return tree;
        }
    }
}
