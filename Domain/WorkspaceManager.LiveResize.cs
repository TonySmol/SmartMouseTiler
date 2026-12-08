using System;
using System.Collections.Generic;

namespace SmartMouseTiler
{

    public sealed partial class WorkspaceManager
    {
        private BspTree liveResizeDisplayed;

        private Dictionary<BspNode, BspNode> liveResizeOrigins;

        private BspTree liveResizeSourceTree;

        private long liveResizeWindowId;

        private string liveResizeMonitorId;

        private int liveResizeGeneration = -1;

        public void ClearLiveResizeCache()
        {
            liveResizeDisplayed = null;
            liveResizeOrigins = null;
            liveResizeSourceTree = null;
            liveResizeWindowId = 0;
            liveResizeMonitorId = null;
            liveResizeGeneration = -1;
        }

        private BspTree DisplayTree(BspTree persistent, out Dictionary<BspNode, BspNode> origins)
        {
            origins = new Dictionary<BspNode, BspNode>();
            if (!ReflowOnMinimize) return persistent;
            bool hasHidden = false;
            foreach (BspNode leaf in persistent.GetAllLeaves())
            {
                WindowState state;
                if (windowStates.TryGetValue(leaf.WindowId, out state) && IsDisplayHidden(state)) { hasHidden = true; break; }
            }
            if (!hasHidden) return persistent;
            BspTree displayed = persistent.Clone();
            MapOrigins(persistent.Root, displayed.Root, origins);
            foreach (BspNode leaf in displayed.GetAllLeaves())
            {
                WindowState state;
                if (windowStates.TryGetValue(leaf.WindowId, out state) && IsDisplayHidden(state)) displayed.Remove(leaf.WindowId);
            }
            return displayed;
        }

        internal static bool IsDisplayHidden(WindowState state)
        {
            if (state == WindowState.Hung || state == WindowState.Cloaked) return true;
            return state == WindowState.Minimized;
        }

        private void CommitDisplayedResize(BspNode displayed, Dictionary<BspNode, BspNode> origins)
        {

            Dictionary<BspNode, BspNode> wrappers = new Dictionary<BspNode, BspNode>();
            CollectDisplayWrappers(displayed, origins, wrappers);
            CommitDisplayNode(displayed, origins, wrappers);
        }

        private void CollectDisplayWrappers(BspNode node, Dictionary<BspNode, BspNode> origins, Dictionary<BspNode, BspNode> wrappers)
        {
            if (node == null) return;
            BspNode original = origins[node], wrapper = original;
            int count = VisibleCount(original);
            while (wrapper.Parent != null && VisibleCount(wrapper.Parent) == count) wrapper = wrapper.Parent;
            wrappers[node] = wrapper;
            CollectDisplayWrappers(node.First, origins, wrappers); CollectDisplayWrappers(node.Second, origins, wrappers);
        }

        private static BspNode CommitDisplayNode(BspNode node, Dictionary<BspNode, BspNode> origins, Dictionary<BspNode, BspNode> wrappers)
        {
            BspNode original = origins[node];
            if (!node.IsLeaf)
            {
                BspNode first = CommitDisplayNode(node.First, origins, wrappers);
                BspNode second = CommitDisplayNode(node.Second, origins, wrappers);
                original.Orientation = node.Orientation; original.Ratio = node.Ratio;
                original.First = first; original.Second = second; first.Parent = original; second.Parent = original;
            }
            return wrappers[node];
        }

        private static void MapOrigins(BspNode original, BspNode copy, Dictionary<BspNode, BspNode> origins)
        {
            if (original == null || copy == null) return;
            origins[copy] = original;
            MapOrigins(original.First, copy.First, origins); MapOrigins(original.Second, copy.Second, origins);
        }

        private BspTree DisplayTree(BspTree persistent)
        { Dictionary<BspNode, BspNode> ignored; return DisplayTree(persistent, out ignored); }

        private BspNode DisplayRoot(BspNode root)
        {
            if (!ReflowOnMinimize || root == null) return root;
            WindowState state;
            if (root.IsLeaf) return windowStates.TryGetValue(root.WindowId, out state) && IsDisplayHidden(state) ? null : root;
            BspNode first = DisplayRoot(root.First), second = DisplayRoot(root.Second);
            return first == null ? second : (second == null ? first : Branch(root, first, second));
        }

        public bool HandleLiveEdgeResize(long windowId, RectI oldRect, RectI newRect, out List<WindowPlacement> updatedMonitorPlacements)
        {
            updatedMonitorPlacements = null;
            if (IsWindowParked(windowId)) return false;
            string monId;
            if (!windowMonitor.TryGetValue(windowId, out monId)) return false;

            MonitorSpec mon;
            BspTree tree;
            if (!monitors.TryGetValue(monId, out mon) || !trees.TryGetValue(monId, out tree))
                return false;

            RectI effArea = GetEffectiveArea(mon.WorkArea);

            BspTree displayed;
            Dictionary<BspNode, BspNode> origins;
            if (liveResizeDisplayed != null && liveResizeWindowId == windowId && liveResizeGeneration == layoutGeneration &&
                string.Equals(liveResizeMonitorId, monId, StringComparison.OrdinalIgnoreCase) && ReferenceEquals(liveResizeSourceTree, tree))
            {
                displayed = liveResizeDisplayed;
                origins = liveResizeOrigins;
            }
            else
            {
                displayed = DisplayTree(tree, out origins);
                liveResizeDisplayed = displayed;
                liveResizeOrigins = origins;
                liveResizeSourceTree = tree;
                liveResizeWindowId = windowId;
                liveResizeMonitorId = monId;
                liveResizeGeneration = layoutGeneration;
            }
            if (!displayed.ApplyEdgeResize(windowId, oldRect, newRect, effArea, InnerGap)) return false;
            if (origins.Count > 0)
            {

                BspTree snapshot = tree.Clone();
                CommitDisplayedResize(displayed.Root, origins);
                List<BspNode> leaves = tree.GetAllLeaves();
                HashSet<long> assigned = new HashSet<long>();

                int monitorWindows = 0;
                foreach (string owner in windowMonitor.Values)
                    if (string.Equals(owner, monId, StringComparison.OrdinalIgnoreCase)) monitorWindows++;
                bool valid = leaves.Count == monitorWindows;
                int requiredWidth, requiredHeight; tree.GetRequiredMinSize(tree.Root, InnerGap, out requiredWidth, out requiredHeight);
                valid &= requiredWidth <= effArea.Width && requiredHeight <= effArea.Height;
                foreach (BspNode leaf in leaves)
                    valid &= assigned.Add(leaf.WindowId) && windowMonitor.ContainsKey(leaf.WindowId);
                if (!valid)
                {

                    tree.CopyFrom(snapshot);
                    ClearLiveResizeCache();
                    return false;
                }
            }

            Dictionary<long, RectI> layout = displayed.ComputeLayout(effArea, InnerGap);
            updatedMonitorPlacements = new List<WindowPlacement>();
            foreach (KeyValuePair<long, RectI> kv in layout)
            {
                WindowState spec;
                if (windowStates.TryGetValue(kv.Key, out spec) && spec != WindowState.Normal) continue;
                updatedMonitorPlacements.Add(new WindowPlacement(kv.Key, monId, kv.Value));
            }
            return true;
        }
    }
}
