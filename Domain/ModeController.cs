using System;
using System.Collections.Generic;

namespace SmartMouseTiler
{

    public sealed class ModeController
    {
        private LayoutMode currentMode;
        private Dictionary<long, RectI> originalBounds = new Dictionary<long, RectI>();

        public ModeController()
        {
            currentMode = LayoutMode.Tiling;
        }

        public LayoutMode CurrentMode { get { return currentMode; } }

        public LayoutMode CycleMode()
        {
            switch (currentMode)
            {
                case LayoutMode.Tiling:
                    currentMode = LayoutMode.Off;
                    break;
                case LayoutMode.Off:
                    currentMode = LayoutMode.Cascade;
                    break;
                case LayoutMode.Cascade:
                    currentMode = LayoutMode.Ribbon;
                    break;
                case LayoutMode.Ribbon:
                    currentMode = LayoutMode.Tiling;
                    break;
                default:
                    currentMode = LayoutMode.Off;
                    break;
            }
            return currentMode;
        }

        public bool SetMode(LayoutMode mode)
        {
            if (currentMode == mode) return false;
            currentMode = mode;
            return true;
        }

        public void RecordOriginalBoundsOnce(long windowId, RectI bounds)
        {
            if (bounds.IsEmpty) return;
            if (!originalBounds.ContainsKey(windowId))
            {
                originalBounds[windowId] = bounds;
            }
        }

        public Dictionary<long, RectI> GetOriginalBoundsSnapshot() { return new Dictionary<long, RectI>(originalBounds); }

        public bool TryGetOriginalBounds(long windowId, out RectI bounds)
        {
            return originalBounds.TryGetValue(windowId, out bounds);
        }

        public bool ObserveOffBounds(long windowId, RectI bounds, bool restoring)
        {
            RectI original;
            if (restoring || currentMode != LayoutMode.Off || bounds.IsEmpty ||
                !originalBounds.TryGetValue(windowId, out original) || bounds.ApproxEquals(original, 2)) return false;
            return ForgetWindow(windowId);
        }

        public bool ForgetWindow(long windowId)
        {
            return originalBounds.Remove(windowId);
        }

        public void PruneDeadWindows(HashSet<long> aliveWindowIds)
        {
            List<long> dead = new List<long>();
            foreach (long id in originalBounds.Keys)
            {
                if (!aliveWindowIds.Contains(id)) dead.Add(id);
            }
            for (int i = 0; i < dead.Count; i++)
            {
                originalBounds.Remove(dead[i]);
            }
        }

        public List<WindowPlacement> BuildRestorePlan(HashSet<long> restorableIds)
        {
            List<WindowPlacement> plan = new List<WindowPlacement>();
            foreach (KeyValuePair<long, RectI> kv in originalBounds)
            {
                if (restorableIds.Contains(kv.Key))
                {
                    plan.Add(new WindowPlacement(kv.Key, "", kv.Value));
                }
            }
            return plan;
        }

        public int TrackedCount { get { return originalBounds.Count; } }
    }
}
