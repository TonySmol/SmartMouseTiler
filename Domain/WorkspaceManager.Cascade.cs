using System;
using System.Collections.Generic;

namespace SmartMouseTiler
{

    public sealed partial class WorkspaceManager
    {

        private Dictionary<string, List<long>> cascadeStacks = new Dictionary<string, List<long>>(StringComparer.OrdinalIgnoreCase);

        private Dictionary<long, WindowSpec> cascadeSpecs = new Dictionary<long, WindowSpec>();

        private int lastCascadeDepthCollisions;

        private long suppressLiftOnce;

        private Dictionary<long, string> cascadeLastSeenMon = new Dictionary<long, string>(16);

        public int LastCascadeDepthCollisions { get { return lastCascadeDepthCollisions; } }

        public List<WindowPlacement> ComputeCascade(List<MonitorSpec> liveMonitors, List<WindowSpec> liveWindows)
        {
            return ComputeCascade(liveMonitors, liveWindows, 0, CascadeLayout.DefaultStep);
        }

        public List<WindowPlacement> ComputeCascade(List<MonitorSpec> liveMonitors, List<WindowSpec> liveWindows, long focusedWindowId, int stepPx)
        {

            SyncShell(liveMonitors, liveWindows);
            for (int i = 0; i < liveWindows.Count; i++)
            {
                WindowSpec win = liveWindows[i];
                windowProcessIds[win.Id] = win.ProcessId;
                windowStates[win.Id] = win.State;
                cascadeSpecs[win.Id] = win;

                if (IsCascadeEnrolled(win.Id)) windowMonitor[win.Id] = CascadeHomeOf(win.Id);
            }

            ReconcileCascadeHomes(liveWindows);

            for (int i = 0; i < liveWindows.Count; i++)
            {
                if (IsCascadeEnrolled(liveWindows[i].Id)) cascadeLastSeenMon[liveWindows[i].Id] = liveWindows[i].MonitorId;
            }

            if (focusedWindowId != 0 && focusedWindowId != suppressLiftOnce) CascadeMoveToFront(focusedWindowId);
            suppressLiftOnce = 0;

            List<MonitorSpec> chain = CascadeChain();
            MigrateDeadCascadeStacks(chain);
            EnrollNewCards(liveWindows, chain, stepPx);
            return LayoutCascade(stepPx);
        }

        public List<WindowPlacement> ComputeCascadeCurrent(int stepPx)
        {
            return LayoutCascade(stepPx);
        }

        public long CascadeRotate(string monitorId, int direction)
        {
            List<long> stack;
            if (string.IsNullOrEmpty(monitorId) || !cascadeStacks.TryGetValue(monitorId, out stack)) return 0;
            List<int> vis = new List<int>();
            for (int i = 0; i < stack.Count; i++)
            {
                WindowState st;
                if (windowStates.TryGetValue(stack[i], out st) && st == WindowState.Normal) vis.Add(i);
            }
            if (vis.Count < 2) return 0;
            List<long> cards = new List<long>(vis.Count);
            for (int j = 0; j < vis.Count; j++) cards.Add(stack[vis[j]]);
            List<long> rotated;
            if (direction > 0)
            {
                rotated = new List<long>(cards.Count);
                rotated.Add(cards[cards.Count - 1]);
                for (int j = 0; j < cards.Count - 1; j++) rotated.Add(cards[j]);
            }
            else
            {
                rotated = cards.GetRange(1, cards.Count - 1);
                rotated.Add(cards[0]);
            }
            for (int j = 0; j < vis.Count; j++) stack[vis[j]] = rotated[j];
            return rotated[rotated.Count - 1];
        }

        public bool CascadeMoveToFront(long id)
        {
            foreach (KeyValuePair<string, List<long>> kv in cascadeStacks)
            {
                int i = kv.Value.IndexOf(id);
                if (i < 0) continue;
                if (i != kv.Value.Count - 1) { kv.Value.RemoveAt(i); kv.Value.Add(id); }
                return true;
            }
            return false;
        }

        public bool CascadeSetHome(long id, string targetMonitorId)
        {
            if (string.IsNullOrEmpty(targetMonitorId)) return false;
            string sourceMon = null;
            foreach (KeyValuePair<string, List<long>> kv in cascadeStacks)
            {
                if (kv.Value.IndexOf(id) < 0) continue;
                sourceMon = kv.Key;
                break;
            }
            if (sourceMon == null) return false;
            if (string.Equals(sourceMon, targetMonitorId, StringComparison.OrdinalIgnoreCase)) return false;
            cascadeStacks[sourceMon].Remove(id);
            GetOrCreateCascadeStack(targetMonitorId).Insert(0, id);
            windowMonitor[id] = targetMonitorId;
            suppressLiftOnce = id;
            return true;
        }

        private void ReconcileCascadeHomes(List<WindowSpec> liveWindows)
        {
            for (int i = 0; i < liveWindows.Count; i++)
            {
                WindowSpec win = liveWindows[i];
                if (win.State != WindowState.Normal) continue;
                if (!IsCascadeEnrolled(win.Id)) continue;
                if (string.IsNullOrEmpty(win.MonitorId) || !monitors.ContainsKey(win.MonitorId)) continue;
                string homeMon;
                if (!windowMonitor.TryGetValue(win.Id, out homeMon)) continue;
                if (string.Equals(homeMon, win.MonitorId, StringComparison.OrdinalIgnoreCase)) continue;
                string lastSeen;
                if (!cascadeLastSeenMon.TryGetValue(win.Id, out lastSeen)) lastSeen = homeMon;
                if (string.Equals(lastSeen, win.MonitorId, StringComparison.OrdinalIgnoreCase)) continue;
                MonitorSpec home;
                if (monitors.TryGetValue(homeMon, out home))
                {
                    int cx = (win.CurrentBounds.Left + win.CurrentBounds.Right) / 2;
                    int cy = (win.CurrentBounds.Top + win.CurrentBounds.Bottom) / 2;
                    if (home.WorkArea.Contains(cx, cy)) continue;
                }
                CascadeSetHome(win.Id, win.MonitorId);
            }
        }

        internal void CascadeRemove(long id)
        {
            foreach (KeyValuePair<string, List<long>> kv in cascadeStacks) kv.Value.Remove(id);
            cascadeSpecs.Remove(id);
            cascadeLastSeenMon.Remove(id);
        }

        public void SetCascadeFrontSuppress(long id)
        {
            suppressLiftOnce = id;
        }

        public List<long> CascadeStackOrder(string monitorId)
        {
            List<long> result = new List<long>();
            List<long> stack;
            if (!string.IsNullOrEmpty(monitorId) && cascadeStacks.TryGetValue(monitorId, out stack))
                result.AddRange(stack);
            return result;
        }

        public List<string> CascadeStackMonitors()
        {
            return new List<string>(cascadeStacks.Keys);
        }

        private List<MonitorSpec> CascadeChain()
        {
            List<MonitorSpec> chain = MonitorsByGeometry();
            for (int i = 1; i < chain.Count; i++)
            {
                if (chain[i].IsPrimary)
                {
                    MonitorSpec primary = chain[i];
                    chain.RemoveAt(i);
                    chain.Insert(0, primary);
                    break;
                }
            }
            return chain;
        }

        private List<long> GetOrCreateCascadeStack(string monitorId)
        {
            List<long> stack;
            if (!cascadeStacks.TryGetValue(monitorId, out stack))
            {
                stack = new List<long>();
                cascadeStacks[monitorId] = stack;
            }
            return stack;
        }

        private static int CountVisible(List<long> stack, Dictionary<long, WindowState> states)
        {
            if (stack == null) return 0;
            int n = 0;
            for (int i = 0; i < stack.Count; i++)
            {
                WindowState st;
                if (states.TryGetValue(stack[i], out st) && st == WindowState.Normal) n++;
            }
            return n;
        }

        private void EnrollNewCards(List<WindowSpec> liveWindows, List<MonitorSpec> chain, int stepPx)
        {
            if (chain.Count == 0) return;
            for (int i = liveWindows.Count - 1; i >= 0; i--)
            {
                WindowSpec win = liveWindows[i];
                if (win.State != WindowState.Normal) continue;
                if (IsCascadeEnrolled(win.Id)) continue;
                string home = RouteNewCard(win, chain, stepPx);
                List<long> stack = GetOrCreateCascadeStack(home);
                stack.Add(win.Id);
                windowMonitor[win.Id] = home;

                cascadeLastSeenMon[win.Id] = win.MonitorId;
            }
        }

        private string RouteNewCard(WindowSpec win, List<MonitorSpec> chain, int stepPx)
        {
            for (int m = 0; m < chain.Count; m++)
            {
                List<long> stack;
                cascadeStacks.TryGetValue(chain[m].Id, out stack);
                int size = CountVisible(stack, windowStates);
                if (size <= CascadeLayout.MaxDepth(chain[m].WorkArea, win.MinWidth, win.MinHeight, stepPx))
                    return chain[m].Id;
            }
            return chain[chain.Count - 1].Id;
        }

        private void MigrateDeadCascadeStacks(List<MonitorSpec> chain)
        {
            if (chain.Count == 0) return;
            List<string> dead = null;
            foreach (string key in cascadeStacks.Keys)
            {
                if (!monitors.ContainsKey(key))
                {
                    if (dead == null) dead = new List<string>();
                    dead.Add(key);
                }
            }
            if (dead == null) return;
            string target = chain[chain.Count - 1].Id;
            List<long> targetStack = GetOrCreateCascadeStack(target);
            for (int d = 0; d < dead.Count; d++)
            {
                List<long> stack = cascadeStacks[dead[d]];
                targetStack.InsertRange(0, stack);
                for (int i = 0; i < stack.Count; i++) windowMonitor[stack[i]] = target;
                cascadeStacks.Remove(dead[d]);
            }
        }

        private List<WindowPlacement> LayoutCascade(int stepPx)
        {
            List<WindowPlacement> all = new List<WindowPlacement>();
            lastCascadeDepthCollisions = 0;
            List<MonitorSpec> chain = CascadeChain();
            for (int m = 0; m < chain.Count; m++)
            {
                MonitorSpec mon = chain[m];
                List<long> stack;
                if (!cascadeStacks.TryGetValue(mon.Id, out stack)) continue;
                List<WindowSpec> cards = new List<WindowSpec>();
                for (int i = 0; i < stack.Count; i++)
                {
                    long id = stack[i];
                    WindowState st;
                    if (!windowStates.TryGetValue(id, out st) || st != WindowState.Normal) continue;
                    WindowSpec spec;
                    if (!cascadeSpecs.TryGetValue(id, out spec))
                        spec = new WindowSpec(id, mon.Id, 140, 100, new RectI());
                    cards.Add(spec);
                }
                if (cards.Count == 0) continue;
                List<WindowPlacement> slotPlacements = CascadeLayout.Compute(mon.WorkArea, cards, stepPx);
                lastCascadeDepthCollisions += CascadeLayout.DepthCollisions(mon.WorkArea, slotPlacements, stepPx);
                for (int i = 0; i < slotPlacements.Count; i++)
                {
                    WindowPlacement p = slotPlacements[i];
                    p.MonitorId = mon.Id;
                    slotPlacements[i] = p;
                    all.Add(p);
                }
            }
            return all;
        }

        public bool IsCascadeEnrolled(long id)
        {
            foreach (KeyValuePair<string, List<long>> kv in cascadeStacks)
                if (kv.Value.Contains(id)) return true;
            return false;
        }

        private string CascadeHomeOf(long id)
        {
            foreach (KeyValuePair<string, List<long>> kv in cascadeStacks)
                if (kv.Value.Contains(id)) return kv.Key;
            return null;
        }

        public bool TryGetCascadeHome(long id, out string monitorId)
        {
            monitorId = CascadeHomeOf(id);
            return !string.IsNullOrEmpty(monitorId);
        }

        public int ManagedWindowCount(string monitorId)
        {
            BspTree tree;
            if (monitorId == null || !trees.TryGetValue(monitorId, out tree)) return 0;
            return tree.Count;
        }

        public int CascadeCardCount(string monitorId)
        {
            List<long> stack;
            if (monitorId == null || !cascadeStacks.TryGetValue(monitorId, out stack)) return 0;
            return CountVisible(stack, windowStates);
        }

        public int ManagedVisibleWindowCount(string monitorId)
        {
            return TilingVisibleCount(monitorId);
        }

        public List<long> GetCascadeCardIds(string monitorId)
        {
            List<long> ids = new List<long>();
            List<long> stack;
            if (monitorId == null || !cascadeStacks.TryGetValue(monitorId, out stack)) return ids;
            for (int i = 0; i < stack.Count; i++)
            {
                WindowState st;
                if (windowStates.TryGetValue(stack[i], out st) && st == WindowState.Normal) ids.Add(stack[i]);
            }
            return ids;
        }

        public long GetCascadeFrontId(string monitorId)
        {
            List<long> stack;
            if (monitorId == null || !cascadeStacks.TryGetValue(monitorId, out stack)) return 0;
            for (int i = stack.Count - 1; i >= 0; i--)
            {
                WindowState st;
                if (windowStates.TryGetValue(stack[i], out st) && st == WindowState.Normal) return stack[i];
            }
            return 0;
        }
    }
}
