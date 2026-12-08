using System;
using System.Collections.Generic;

namespace SmartMouseTiler
{

    public sealed partial class WorkspaceManager
    {

        private LayoutMode undoMode;

        public void CaptureUndo()
        {
            CaptureUndo(LayoutMode.Tiling);
        }

        public void CaptureUndo(LayoutMode mode)
        {
            undoTrees = new Dictionary<string, BspTree>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, BspTree> item in trees) undoTrees[item.Key] = item.Value.Clone();
            undoOwnership = new Dictionary<long, string>(windowMonitor);
            undoIdentities = new Dictionary<long, int>(windowProcessIds);
            undoMode = mode;
        }

        public bool HasUndoSnapshot { get { return undoTrees != null; } }

        public bool UndoLayout()
        {
            return UndoLayout(undoMode);
        }

        public bool UndoLayout(LayoutMode currentMode)
        {
            if (undoTrees == null) return false;
            if (currentMode != LayoutMode.Tiling) return false;
            int leaves = 0;
            foreach (KeyValuePair<string, BspTree> item in undoTrees) leaves += item.Value.Count;
            int liveLeaves = 0;
            foreach (KeyValuePair<string, BspTree> item in trees) liveLeaves += item.Value.Count;
            if (leaves != liveLeaves) return false;
            foreach (KeyValuePair<long, string> item in undoOwnership)
            {
                int pid, saved;
                if (!windowMonitor.ContainsKey(item.Key) || !windowProcessIds.TryGetValue(item.Key, out pid) ||
                    !undoIdentities.TryGetValue(item.Key, out saved) || pid != saved || !monitors.ContainsKey(item.Value)) return false;
            }
            foreach (KeyValuePair<string, BspTree> item in undoTrees)
            {
                MonitorSpec mon; if (!monitors.TryGetValue(item.Key, out mon)) return false;
                List<BspNode> savedLeaves = item.Value.GetAllLeaves();
                for (int i = 0; i < savedLeaves.Count; i++)
                {
                    string currentMonitor; BspTree current; BspNode leaf;
                    if (!windowMonitor.TryGetValue(savedLeaves[i].WindowId, out currentMonitor) || !trees.TryGetValue(currentMonitor, out current) || (leaf = current.FindLeaf(savedLeaves[i].WindowId)) == null) return false;
                    item.Value.UpdateMinSize(leaf.WindowId, leaf.MinWidth, leaf.MinHeight);
                }
                int w, h; item.Value.GetRequiredMinSize(item.Value.Root, InnerGap, out w, out h);
                RectI area = GetEffectiveArea(mon.WorkArea); if (w > area.Width || h > area.Height) return false;
            }
            trees = undoTrees; windowMonitor = undoOwnership;
            undoTrees = null; undoOwnership = null; undoIdentities = null;
            layoutGeneration++;
            return true;
        }
    }
}
