using System;
using System.Collections.Generic;

namespace SmartMouseTiler
{

    public sealed partial class WorkspaceManager
    {
        private Dictionary<string, MonitorRibbon> ribbons = new Dictionary<string, MonitorRibbon>(StringComparer.OrdinalIgnoreCase);

        private Dictionary<long, int> ribbonMinWidths = new Dictionary<long, int>();

        private Dictionary<long, int> ribbonMinHeights = new Dictionary<long, int>();

        private Dictionary<long, int> pageMemoryStash = new Dictionary<long, int>();

        private HashSet<long> lastRibbonOwnedIds = new HashSet<long>();

        public int RibbonSlotsH = 3;

        public int RibbonSlotsV = 2;

        public int RibbonMinRatio = 30;

        public bool TryGetRibbonPageStats(string monitorId, out int activePageOneBased, out int pageCount)
        {
            MonitorRibbon strip;
            if (!ribbons.TryGetValue(monitorId, out strip) || strip.Pages.Count == 0)
            {
                activePageOneBased = 0; pageCount = 0; return false;
            }
            pageCount = strip.Pages.Count;
            activePageOneBased = Math.Max(0, Math.Min(strip.Active, strip.Pages.Count - 1)) + 1;
            return true;
        }

        public sealed class PageCellInfo
        {
            public int ActiveWindows;
            public int TotalWindows;
            public bool Blind;

            public List<long> WindowIds = new List<long>();
        }

        public List<PageCellInfo> GetRibbonPager(string monitorId)
        {
            List<PageCellInfo> cells = new List<PageCellInfo>();
            MonitorRibbon strip;
            if (string.IsNullOrEmpty(monitorId) || !ribbons.TryGetValue(monitorId, out strip)) return cells;
            for (int i = 0; i < strip.Pages.Count; i++)
            {
                PageCellInfo c = new PageCellInfo();
                c.TotalWindows = strip.Pages[i].Windows.Count;
                c.ActiveWindows = strip.Pages[i].ActiveCount();
                c.Blind = c.ActiveWindows == 0;
                for (int w = 0; w < strip.Pages[i].Windows.Count; w++)
                    c.WindowIds.Add(strip.Pages[i].Windows[w].WindowId);
                cells.Add(c);
            }
            return cells;
        }

        public bool SetPageActiveByIndex(string monitorId, int index)
        {
            MonitorRibbon ribbon; MonitorSpec mon;
            if (!TryGetRibbon(monitorId, out ribbon, out mon)) return false;
            if (index < 0 || index >= ribbon.Pages.Count) return false;
            if (index == ribbon.Active) return false;
            if (!PageRenderable(ribbon.Pages[index])) return false;
            ribbon.Active = index;
            return true;
        }

        public bool HasRibbonStrip(string monitorId)
        {
            MonitorRibbon ribbon;
            return monitorId != null && ribbons.TryGetValue(monitorId, out ribbon);
        }

        public bool IsRibbonEnrolled(long windowId)
        {
            string monId;
            return TryGetRibbonMonitor(windowId, out monId);
        }

        public List<WindowPlacement> SyncPages(List<MonitorSpec> liveMonitors, List<WindowSpec> liveWindows, long focusId)
        {
            List<WindowPlacement> all = new List<WindowPlacement>();

            SyncShell(liveMonitors, liveWindows);
            Dictionary<string, MonitorSpec> monMap = monitors;

            for (int i = 0; i < liveWindows.Count; i++)
            {
                WindowSpec win = liveWindows[i];
                windowProcessIds[win.Id] = win.ProcessId;
                windowStates[win.Id] = win.State;
                ribbonMinWidths[win.Id] = win.MinWidth > BspTree.DefaultMinTileWidth ? win.MinWidth : BspTree.DefaultMinTileWidth;
                ribbonMinHeights[win.Id] = win.MinHeight > BspTree.DefaultMinTileHeight ? win.MinHeight : BspTree.DefaultMinTileHeight;
                PageWindow w = FindPageWindow(win.Id);
                if (w != null)
                {

                    if (w.Foreign) windowStates[win.Id] = WindowState.Foreign;
                    w.State = MapPageState(win.State, w.Foreign);
                }
            }

            DissolveDeadRibbons(monMap);

            PageOverflowNegotiation();

            Dictionary<string, List<WindowSpec>> perMon = new Dictionary<string, List<WindowSpec>>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < liveWindows.Count; i++)
            {
                WindowSpec spec = liveWindows[i];
                if (string.IsNullOrEmpty(spec.MonitorId) || !monMap.ContainsKey(spec.MonitorId)) continue;
                if (IsRibbonEnrolled(spec.Id))
                {
                    string ownerMon;
                    if (TryGetRibbonMonitor(spec.Id, out ownerMon) && monMap.ContainsKey(ownerMon)) continue;

                    MonitorRibbon ownerRibbon;
                    if (ownerMon != null && ribbons.TryGetValue(ownerMon, out ownerRibbon) && ownerRibbon.MissingCount < 2) continue;
                    RibbonRemoveWindow(spec.Id);
                }
                List<WindowSpec> list;
                if (!perMon.TryGetValue(spec.MonitorId, out list)) { list = new List<WindowSpec>(); perMon[spec.MonitorId] = list; }
                list.Add(spec);
            }
            foreach (KeyValuePair<string, List<WindowSpec>> kv in perMon)
            {
                PageEnrollNew(monMap[kv.Key], kv.Value);
            }

            if (focusId != 0)
            {
                foreach (KeyValuePair<string, MonitorRibbon> kv in ribbons)
                {
                    MonitorRibbon ribbon = kv.Value;
                    if (ribbon.FocusedWindowId == focusId) continue;
                    int idx = PageIndexOfWindow(ribbon, focusId);
                    if (idx < 0) continue;
                    ribbon.FocusedWindowId = focusId;
                    PageWindow w = GetPageWindow(ribbon, idx);
                    if (w != null && IsActivePageWindow(w) && monMap.ContainsKey(kv.Key))
                        ribbon.Active = PageIndexOf(idx, ribbon);
                }
            }

            foreach (KeyValuePair<string, MonitorSpec> kv in monMap)
            {
                if (!ribbons.ContainsKey(kv.Key)) continue;
                all.AddRange(CalculatePageLayout(kv.Key, 0));
            }

            HashSet<long> pageOwned = new HashSet<long>();
            foreach (KeyValuePair<string, MonitorRibbon> kv in ribbons)
            {
                for (int p = 0; p < kv.Value.Pages.Count; p++)
                    for (int i = 0; i < kv.Value.Pages[p].Windows.Count; i++)
                    {
                        long pageId = kv.Value.Pages[p].Windows[i].WindowId;
                        windowMonitor[pageId] = kv.Key;
                        pageOwned.Add(pageId);
                    }
            }
            foreach (long prevId in lastRibbonOwnedIds)
            {
                if (!pageOwned.Contains(prevId)) windowMonitor.Remove(prevId);
            }
            lastRibbonOwnedIds = pageOwned;
            return all;
        }

        private static PageWindowState MapPageState(WindowState state, bool stickyForeign)
        {
            if (stickyForeign) return PageWindowState.Foreign;
            switch (state)
            {
                case WindowState.Minimized: return PageWindowState.Minimized;
                case WindowState.Normal:
                case WindowState.Hung: return PageWindowState.Active;
                default: return PageWindowState.Foreign;
            }
        }

        private void PageEnrollNew(MonitorSpec mon, List<WindowSpec> fresh)
        {
            MonitorRibbon ribbon = GetOrCreateRibbon(mon.Id);
            bool vertical = RibbonIsVertical(mon);
            RectI effArea = GetEffectiveArea(mon.WorkArea);
            for (int i = 0; i < fresh.Count; i++)
            {
                WindowSpec spec = fresh[i];
                PageWindow w = new PageWindow(spec.Id, PageDesiredForNew(spec.Id, vertical, effArea));
                w.State = MapPageState(spec.State, false);
                RibbonPage active = ribbon.Pages.Count > 0 ? ribbon.Pages[ribbon.Active] : null;
                if (active != null && PageCanAccept(vertical, effArea, active, w))
                {

                    int insertAt = active.Windows.Count;
                    for (int a = 0; a < active.Windows.Count; a++)
                    {
                        if (active.Windows[a].WindowId != ribbon.FocusedWindowId) continue;
                        if (IsActivePageWindow(active.Windows[a])) insertAt = a + 1;
                        break;
                    }
                    active.Windows.Insert(insertAt, w);
                }
                else
                {

                    RibbonPage page = new RibbonPage();
                    page.Windows.Add(w);
                    int at = ribbon.Pages.Count > 0 ? ribbon.Active + 1 : 0;
                    if (at > ribbon.Pages.Count) at = ribbon.Pages.Count;
                    ribbon.Pages.Insert(at, page);
                    bool newcomerVisible = spec.State == WindowState.Normal || spec.State == WindowState.Hung ||
                                           spec.State == WindowState.Maximized;
                    if (ribbon.Pages.Count == 1 || newcomerVisible) ribbon.Active = at;
                }

                ribbon.FocusedWindowId = spec.Id;
            }
        }

        private int PageDesiredForNew(long windowId, bool vertical, RectI effArea)
        {
            int axis = vertical ? effArea.Height : effArea.Width;
            if (axis < 1) axis = 1;
            int d;
            int stash;
            if (pageMemoryStash.TryGetValue(windowId, out stash))
            {
                pageMemoryStash.Remove(windowId);
                d = (int)((long)stash * axis / 1000);
            }
            else d = axis / 2;
            int floor = PageWindowFloor(windowId, vertical, effArea);
            if (d < floor) d = floor;
            if (d > axis) d = axis;
            return d;
        }

        private void PagePruneDead(HashSet<long> liveIds)
        {
            foreach (KeyValuePair<string, MonitorRibbon> kv in ribbons)
            {
                MonitorRibbon ribbon = kv.Value;
                for (int p = ribbon.Pages.Count - 1; p >= 0; p--)
                {
                    RibbonPage page = ribbon.Pages[p];
                    for (int i = page.Windows.Count - 1; i >= 0; i--)
                        if (!liveIds.Contains(page.Windows[i].WindowId)) page.Windows.RemoveAt(i);
                    if (page.Windows.Count == 0)
                    {

                        ribbon.Pages.RemoveAt(p);
                        if (p < ribbon.Active) ribbon.Active--;
                        else if (p == ribbon.Active)
                        {
                            if (p >= ribbon.Pages.Count) ribbon.Active = ribbon.Pages.Count - 1;

                            RetargetActiveToRenderable(ribbon);
                        }
                    }
                }
                if (ribbon.Active > ribbon.Pages.Count - 1) ribbon.Active = ribbon.Pages.Count - 1;
                if (ribbon.Active < 0) ribbon.Active = 0;
                if (ribbon.FocusedWindowId != 0 && PageIndexOfWindow(ribbon, ribbon.FocusedWindowId) < 0) ribbon.FocusedWindowId = 0;
            }
            PruneEmptyRibbons();
            List<long> dead = new List<long>();
            foreach (long id in ribbonMinWidths.Keys) if (!liveIds.Contains(id)) dead.Add(id);
            for (int i = 0; i < dead.Count; i++)
            {
                ribbonMinWidths.Remove(dead[i]);
                ribbonMinHeights.Remove(dead[i]);
                windowProcessIds.Remove(dead[i]);
                windowStates.Remove(dead[i]);
                pageMemoryStash.Remove(dead[i]);
            }
        }

        private static void RetargetActiveToRenderable(MonitorRibbon ribbon)
        {
            if (ribbon.Pages.Count == 0) return;
            if (ribbon.Active > ribbon.Pages.Count - 1) ribbon.Active = ribbon.Pages.Count - 1;
            if (ribbon.Active < 0) ribbon.Active = 0;
            if (PageRenderable(ribbon.Pages[ribbon.Active])) return;
            int t = FindRenderablePage(ribbon, ribbon.Active, 1);
            if (t < 0) t = FindRenderablePage(ribbon, ribbon.Active, -1);
            if (t >= 0) ribbon.Active = t;
        }

        private void DissolveDeadRibbons(Dictionary<string, MonitorSpec> monMap)
        {
            List<string> dissolved = new List<string>();
            foreach (KeyValuePair<string, MonitorRibbon> kv in ribbons)
            {
                if (!monMap.ContainsKey(kv.Key))
                {
                    if (kv.Value.MissingCount < int.MaxValue) kv.Value.MissingCount++;
                    if (kv.Value.MissingCount >= 2) dissolved.Add(kv.Key);
                }
                else kv.Value.MissingCount = 0;
            }
            for (int i = 0; i < dissolved.Count; i++)
            {
                MonitorRibbon dead = ribbons[dissolved[i]];
                int axis = dead.AxisLen;
                for (int p = 0; p < dead.Pages.Count; p++)
                    for (int j = 0; j < dead.Pages[p].Windows.Count; j++)
                    {
                        PageWindow w = dead.Pages[p].Windows[j];

                        if (w.ManuallyResized && axis > 0)
                            pageMemoryStash[w.WindowId] = Math.Max(1, Math.Min(1000, (int)((long)w.Desired * 1000 / axis)));
                        else pageMemoryStash.Remove(w.WindowId);
                    }
                ribbons.Remove(dissolved[i]);
            }
        }

        public List<WindowPlacement> ComputeAllCurrentRibbonPlacements()
        {
            return ComputeAllCurrentRibbonPlacements(0);
        }

        public bool TryGetRibbonBounds(long windowId, out RectI bounds)
        {
            bounds = new RectI();
            if (!IsRibbonEnrolled(windowId)) return false;
            foreach (WindowPlacement p in ComputeAllCurrentRibbonPlacements())
            {
                if (p.Id == windowId) { bounds = p.Bounds; return true; }
            }
            return false;
        }

        public List<WindowPlacement> ComputeAllCurrentRibbonPlacements(long excludedWindowId)
        {
            List<WindowPlacement> all = new List<WindowPlacement>();
            foreach (KeyValuePair<string, MonitorSpec> kv in monitors)
            {
                if (ribbons.ContainsKey(kv.Key)) all.AddRange(CalculatePageLayout(kv.Key, excludedWindowId));
            }
            return all;
        }

        private List<WindowPlacement> CalculatePageLayout(string monitorId, long excludedWindowId)
        {
            List<WindowPlacement> result = new List<WindowPlacement>();
            MonitorRibbon ribbon;
            MonitorSpec mon;
            if (monitorId == null || !ribbons.TryGetValue(monitorId, out ribbon) || !monitors.TryGetValue(monitorId, out mon)) return result;
            bool vertical = RibbonIsVertical(mon);
            RectI effArea = GetEffectiveArea(mon.WorkArea);
            int axis = vertical ? effArea.Height : effArea.Width;

            if (ribbon.AxisLen != 0 && ribbon.AxisLen != axis)
            {
                for (int p = 0; p < ribbon.Pages.Count; p++)
                    for (int i = 0; i < ribbon.Pages[p].Windows.Count; i++)
                        if (ribbon.Pages[p].Windows[i].Desired > axis) ribbon.Pages[p].Windows[i].Desired = axis;
            }
            ribbon.AxisLen = axis;
            if (ribbon.Pages.Count == 0) return result;
            RibbonPage page = ribbon.Pages[ribbon.Active];
            if (page == null) return result;

            List<PageWindow> act = ActivePageWindows(page, excludedWindowId);
            List<int> sizes = PageSizes(act, vertical, effArea);
            int start = vertical ? effArea.Top : effArea.Left;
            for (int j = 0; j < act.Count; j++)
            {
                int pos = PageAxisPosition(j, sizes, start);
                if (vertical)
                    result.Add(new WindowPlacement(act[j].WindowId, monitorId, RectI.FromXYWH(effArea.Left, pos, effArea.Width, sizes[j])));
                else
                    result.Add(new WindowPlacement(act[j].WindowId, monitorId, RectI.FromXYWH(pos, effArea.Top, sizes[j], effArea.Height)));
            }
            return result;
        }

        private static List<PageWindow> ActivePageWindows(RibbonPage page, long excludedWindowId)
        {
            List<PageWindow> act = new List<PageWindow>();
            if (page == null) return act;
            for (int i = 0; i < page.Windows.Count; i++)
            {
                PageWindow w = page.Windows[i];
                if (w.WindowId == excludedWindowId) continue;
                if (!IsActivePageWindow(w)) continue;
                act.Add(w);
            }
            return act;
        }

        private static bool IsActivePageWindow(PageWindow w)
        {
            return w.State == PageWindowState.Active && !w.Foreign;
        }

        private List<int> PageSizes(List<PageWindow> act, bool vertical, RectI effArea)
        {
            List<int> sizes = new List<int>();
            int n = act.Count;
            if (n == 0) return sizes;
            int axis = vertical ? effArea.Height : effArea.Width;
            int usable = axis - (n - 1) * InnerGap;
            if (usable < n) usable = n;
            int[] floor = new int[n];
            int[] intent = new int[n];
            long sum = 0, sumFloor = 0;
            for (int i = 0; i < n; i++)
            {
                int f = PageWindowFloor(act[i].WindowId, vertical, effArea);
                if (f > usable) f = usable;
                if (f < 1) f = 1;
                floor[i] = f;
                int d = act[i].Desired;
                if (d < f) d = f;
                if (d > usable) d = usable;
                intent[i] = d;
                sum += d;
                sumFloor += f;
            }

            if (sumFloor > usable)
            {
                long[] nf = new long[n];
                long sumNf = 0;
                for (int i = 0; i < n; i++)
                {
                    nf[i] = (long)usable * floor[i] / sumFloor;
                    if (nf[i] < 1) nf[i] = 1;
                    sumNf += nf[i];
                }
                for (int i = n - 1; i >= 0 && sumNf < usable; i--) { nf[i]++; sumNf++; }
                sum = 0; sumFloor = 0;
                for (int i = 0; i < n; i++)
                {
                    floor[i] = (int)nf[i];
                    if (intent[i] < floor[i]) intent[i] = floor[i];
                    if (intent[i] > usable) intent[i] = usable;
                    sum += intent[i];
                    sumFloor += floor[i];
                }
            }
            if (sum == usable)
            {
                for (int i = 0; i < n; i++) sizes.Add(intent[i]);
                return sizes;
            }
            if (sum > usable)
            {
                long surplus = sum - usable;
                long head = sum - sumFloor;
                for (int i = 0; i < n; i++)
                {
                    int shrink = head > 0 ? (int)((long)surplus * (intent[i] - floor[i]) / head) : 0;
                    int sz = intent[i] - shrink;
                    if (sz < floor[i]) sz = floor[i];
                    sizes.Add(sz);
                }
            }
            else
            {
                for (int i = 0; i < n; i++)
                {
                    int sz = (int)((long)usable * intent[i] / sum);
                    if (sz < floor[i]) sz = floor[i];
                    sizes.Add(sz);
                }
            }

            int diff = usable;
            for (int i = 0; i < n; i++) diff -= sizes[i];
            if (diff > 0) sizes[n - 1] += diff;
            else if (diff < 0)
            {
                int need = -diff;
                for (int i = n - 1; i >= 0 && need > 0; i--)
                {
                    if (sizes[i] > floor[i]) { sizes[i]--; need--; }
                }
            }
            return sizes;
        }

        private int PageAxisPosition(int j, List<int> sizes, int areaStart)
        {
            int pos = areaStart;
            for (int i = 0; i < j; i++) pos += sizes[i] + InnerGap;
            return pos;
        }

        private int PageMaxSlots(bool vertical) { return vertical ? RibbonSlotsV : RibbonSlotsH; }

        private int PageWindowFloor(long windowId, bool vertical, RectI effArea)
        {
            int axis = vertical ? effArea.Height : effArea.Width;
            int m = RibbonMinRatio * axis / 100;
            int specMin = 0;
            if (vertical) { int v; if (ribbonMinHeights.TryGetValue(windowId, out v)) specMin = v; }
            else { int v; if (ribbonMinWidths.TryGetValue(windowId, out v)) specMin = v; }
            if (specMin > m) m = specMin;
            if (BspTree.DefaultMinTileWidth > m) m = BspTree.DefaultMinTileWidth;
            return m;
        }

        private bool PageCanAccept(bool vertical, RectI effArea, RibbonPage page, PageWindow candidate)
        {
            if (page == null) return true;
            int actives = 0;
            long sumFloor = 0;
            for (int i = 0; i < page.Windows.Count; i++)
                if (IsActivePageWindow(page.Windows[i]))
                {
                    actives++;
                    sumFloor += PageWindowFloor(page.Windows[i].WindowId, vertical, effArea);
                }
            if (candidate != null && IsActivePageWindow(candidate))
            {
                actives++;
                sumFloor += PageWindowFloor(candidate.WindowId, vertical, effArea);
            }
            if (actives > PageMaxSlots(vertical)) return false;
            if (actives == 0) return true;
            int axis = vertical ? effArea.Height : effArea.Width;
            int usable = axis - (actives - 1) * InnerGap;
            return sumFloor <= usable;
        }

        private int PageOverflowNegotiation()
        {
            int totalMoved = 0;
            foreach (KeyValuePair<string, MonitorRibbon> kv in ribbons)
            {
                MonitorSpec mon;
                if (!monitors.TryGetValue(kv.Key, out mon)) continue;
                bool vertical = RibbonIsVertical(mon);
                int limit = PageMaxSlots(vertical);
                MonitorRibbon ribbon = kv.Value;
                int movedHere = 0;
                for (int p = ribbon.Pages.Count - 1; p >= 0; p--)
                {
                    RibbonPage page = ribbon.Pages[p];
                    int actives = 0;
                    for (int i = 0; i < page.Windows.Count; i++)
                        if (IsActivePageWindow(page.Windows[i])) actives++;
                    if (actives <= limit) continue;
                    int insertAt = p + 1;
                    RibbonPage dest = null;
                    int destActives = 0;
                    for (int i = page.Windows.Count - 1; i >= 0 && actives > limit; i--)
                    {
                        PageWindow w = page.Windows[i];
                        if (!IsActivePageWindow(w)) continue;
                        if (w.WindowId == ribbon.FocusedWindowId) continue;
                        if (dest == null || destActives >= limit)
                        {
                            dest = new RibbonPage();
                            if (insertAt > ribbon.Pages.Count) insertAt = ribbon.Pages.Count;
                            ribbon.Pages.Insert(insertAt, dest);
                            if (insertAt <= ribbon.Active) ribbon.Active++;
                            insertAt++;
                            destActives = 0;
                        }
                        dest.Windows.Insert(0, w);
                        page.Windows.RemoveAt(i);
                        actives--;
                        destActives++;
                        movedHere++;
                    }
                }
                if (movedHere > 0)
                {
                    layoutGeneration++;
                    totalMoved += movedHere;
                }
            }
            return totalMoved;
        }

        public bool SwitchPage(string monitorId, int delta)
        {
            MonitorRibbon ribbon;
            MonitorSpec mon;
            if (!TryGetRibbon(monitorId, out ribbon, out mon)) return false;
            if (ribbon.Pages.Count == 0 || delta == 0) return false;
            int step = delta > 0 ? 1 : -1;
            int target = FindRenderablePage(ribbon, ribbon.Active + step, step);
            if (target < 0 && !PageRenderable(ribbon.Pages[ribbon.Active]))
                target = FindRenderablePage(ribbon, ribbon.Active - step, -step);
            if (target < 0 || target == ribbon.Active) return false;
            ribbon.Active = target;
            return true;
        }

        private static bool PageRenderable(RibbonPage page)
        {
            if (page == null) return false;
            for (int i = 0; i < page.Windows.Count; i++)
                if (IsActivePageWindow(page.Windows[i])) return true;
            return false;
        }

        private static int FindRenderablePage(MonitorRibbon ribbon, int from, int step)
        {
            for (int p = from; p >= 0 && p < ribbon.Pages.Count; p += step)
                if (PageRenderable(ribbon.Pages[p])) return p;
            return -1;
        }

        public bool PageArrowSwitch(long focusedWindowId, int dx, int dy, bool page, string fallbackMonitorId)
        {
            string monId = null;
            if (windowMonitor.TryGetValue(focusedWindowId, out monId) && !ribbons.ContainsKey(monId)) monId = null;
            if (monId == null) monId = fallbackMonitorId;
            if (monId == null || !ribbons.ContainsKey(monId)) return false;
            MonitorRibbon ribbon;
            MonitorSpec mon;
            if (!TryGetRibbon(monId, out ribbon, out mon)) return false;
            bool vertical = RibbonIsVertical(mon);
            int direction = vertical ? (dy == 0 ? 0 : (dy > 0 ? 1 : -1)) : (dx == 0 ? 0 : (dx > 0 ? 1 : -1));
            if (direction == 0) return false;
            return SwitchPage(monId, direction);
        }

        public long RibbonNextFocusWindow(long currentWindowId, bool forward)
        {
            MonitorRibbon ribbon = null;
            string monId;
            if (currentWindowId != 0 && TryGetRibbonMonitor(currentWindowId, out monId)) ribbons.TryGetValue(monId, out ribbon);
            if (ribbon == null)
            {
                foreach (KeyValuePair<string, MonitorRibbon> kv in ribbons) { ribbon = kv.Value; break; }
            }
            if (ribbon == null || ribbon.Pages.Count == 0) return 0;
            RibbonPage page = ribbon.Pages[ribbon.Active];
            List<PageWindow> act = ActivePageWindows(page, 0);
            if (act.Count == 0) return 0;
            int idx = -1;
            for (int i = 0; i < act.Count; i++) if (act[i].WindowId == currentWindowId) { idx = i; break; }
            if (idx < 0) return act[forward ? 0 : act.Count - 1].WindowId;
            int next = (idx + (forward ? 1 : -1) + act.Count) % act.Count;
            return act[next].WindowId;
        }

        public bool FocusStripWindow(long windowId)
        {
            foreach (KeyValuePair<string, MonitorRibbon> kv in ribbons)
            {
                for (int p = 0; p < kv.Value.Pages.Count; p++)
                {
                    int idx = PageListIndexOfWindow(kv.Value.Pages[p], windowId);
                    if (idx < 0) continue;
                    kv.Value.FocusedWindowId = windowId;
                    if (IsActivePageWindow(kv.Value.Pages[p].Windows[idx])) kv.Value.Active = p;
                    return true;
                }
            }
            return false;
        }

        public List<long> GetParkedPageWindowIds(long excludedWindowId)
        {
            List<long> ids = new List<long>();
            foreach (KeyValuePair<string, MonitorRibbon> kv in ribbons)
            {
                if (!monitors.ContainsKey(kv.Key)) continue;
                for (int p = 0; p < kv.Value.Pages.Count; p++)
                {
                    if (p == kv.Value.Active) continue;
                    for (int i = 0; i < kv.Value.Pages[p].Windows.Count; i++)
                    {
                        PageWindow w = kv.Value.Pages[p].Windows[i];
                        if (w.Foreign) continue;
                        if (w.WindowId == excludedWindowId) continue;
                        ids.Add(w.WindowId);
                    }
                }
            }
            return ids;
        }

        public List<long> GetForeignActivePageWindowIds()
        {
            List<long> ids = new List<long>();
            foreach (KeyValuePair<string, MonitorRibbon> kv in ribbons)
            {
                if (!monitors.ContainsKey(kv.Key)) continue;
                if (kv.Value.Pages.Count == 0) continue;
                RibbonPage page = kv.Value.Pages[kv.Value.Active];
                for (int i = 0; i < page.Windows.Count; i++)
                {
                    PageWindow w = page.Windows[i];
                    if (w.State == PageWindowState.Foreign && !w.Foreign) ids.Add(w.WindowId);
                }
            }
            return ids;
        }

        public bool OnForegroundPageHint(long windowId)
        {
            foreach (KeyValuePair<string, MonitorRibbon> kv in ribbons)
            {
                for (int p = 0; p < kv.Value.Pages.Count; p++)
                {
                    int idx = PageListIndexOfWindow(kv.Value.Pages[p], windowId);
                    if (idx < 0) continue;
                    MonitorRibbon ribbon = kv.Value;
                    bool changed = ribbon.FocusedWindowId != windowId;
                    ribbon.FocusedWindowId = windowId;
                    if (p != ribbon.Active)
                    {
                        ribbon.Active = p;
                        changed = true;
                    }
                    return changed;
                }
            }
            return false;
        }

        public long GetPageFocusCandidate(string monitorId)
        {
            MonitorRibbon ribbon;
            MonitorSpec mon;
            if (!TryGetRibbon(monitorId, out ribbon, out mon)) return 0;
            if (ribbon.Pages.Count == 0) return 0;
            RibbonPage page = ribbon.Pages[ribbon.Active];

            int anchor = PageListIndexOfWindow(page, ribbon.FocusedWindowId);
            if (anchor >= 0 && IsActivePageWindow(page.Windows[anchor])) return page.Windows[anchor].WindowId;
            for (int i = 0; i < page.Windows.Count; i++)
            {
                PageWindow w = page.Windows[i];
                if (w.State == PageWindowState.Active && !w.Foreign) return w.WindowId;
            }
            return 0;
        }

        public DropTarget ResolveDropTarget(long draggedWindowId, int cursorX, int cursorY)
        {
            DropTarget dt = new DropTarget();

            if (!ComputePageDropPlan(draggedWindowId, cursorX, cursorY, ref dt)) return DropTarget.Empty();
            return dt;
        }

        private bool ComputePageDropPlan(long draggedWindowId, int cursorX, int cursorY, ref DropTarget dt)
        {
            MonitorRibbon srcRibbon;
            int srcPageIdx;
            int srcIdxInPage;
            PageWindow w;
            string srcMonId;
            if (!FindPageWindowLocation(draggedWindowId, out srcRibbon, out srcMonId, out srcPageIdx, out srcIdxInPage, out w)) return false;
            if (w.State != PageWindowState.Active || w.Foreign) return false;

            string targetMonId = null;
            MonitorSpec targetMon = new MonitorSpec();
            List<MonitorSpec> monByGeom = MonitorsByGeometry();
            for (int i = 0; i < monByGeom.Count; i++)
            {
                if (monByGeom[i].FullBounds.Contains(cursorX, cursorY)) { targetMonId = monByGeom[i].Id; targetMon = monByGeom[i]; break; }
            }
            if (targetMonId == null) return false;
            MonitorRibbon targetRibbon;
            ribbons.TryGetValue(targetMonId, out targetRibbon);
            bool vertical = RibbonIsVertical(targetMon);
            RectI effArea = GetEffectiveArea(targetMon.WorkArea);
            bool sameMon = string.Equals(srcMonId, targetMonId, StringComparison.OrdinalIgnoreCase);
            int activeIdx = targetRibbon != null && targetRibbon.Pages.Count > 0 ? targetRibbon.Active : -1;

            bool crossPage = !sameMon || srcPageIdx != activeIdx;
            dt.TargetMonitorId = targetMonId;

            int cursorAxis = vertical ? cursorY : cursorX;
            int waStart = vertical ? targetMon.WorkArea.Top : targetMon.WorkArea.Left;
            int waEnd = vertical ? targetMon.WorkArea.Bottom : targetMon.WorkArea.Right;
            if (cursorAxis < waStart + PageEdgeBandPx || cursorAxis >= waEnd - PageEdgeBandPx)
            {
                bool towardStart = cursorAxis < waStart + (waEnd - waStart) / 2;
                int tIdx = activeIdx + (towardStart ? -1 : 1);
                if (targetRibbon != null && tIdx >= 0 && tIdx < targetRibbon.Pages.Count &&
                    PageCanAccept(vertical, effArea, targetRibbon.Pages[tIdx], w))
                {

                    dt.Action = towardStart ? DropAction.PageInsertAfter : DropAction.PageInsertBefore;
                    dt.TargetPageIndex = tIdx;
                    dt.TargetWindowId = towardStart
                        ? LastActiveId(targetRibbon.Pages[tIdx])
                        : FirstActiveId(targetRibbon.Pages[tIdx]);
                    dt.PreviewRect = VirtualPagePreview(draggedWindowId, targetMonId, tIdx, dt.Action, dt.TargetWindowId);
                    return !dt.PreviewRect.IsEmpty;
                }

                dt.Action = towardStart ? DropAction.PageNewBefore : DropAction.PageNewAfter;
                dt.TargetPageIndex = activeIdx;
                dt.PreviewRect = RectI.FromXYWH(effArea.Left, effArea.Top, effArea.Width, effArea.Height);
                return true;
            }

            if (targetRibbon == null || activeIdx < 0)
            {
                if (!crossPage) return false;
                dt.Action = DropAction.PageNewAfter;
                dt.TargetPageIndex = -1;
                dt.PreviewRect = RectI.FromXYWH(effArea.Left, effArea.Top, effArea.Width, effArea.Height);
                return true;
            }
            RibbonPage activePage = targetRibbon.Pages[activeIdx];
            List<PageWindow> act = ActivePageWindows(activePage, draggedWindowId);
            if (act.Count == 0)
            {

                if (crossPage && PageCanAccept(vertical, effArea, activePage, w))
                {
                    dt.Action = DropAction.PageInsertAfter;
                    dt.TargetPageIndex = activeIdx;
                    dt.TargetWindowId = 0;
                    dt.PreviewRect = VirtualPagePreview(draggedWindowId, targetMonId, activeIdx, DropAction.PageInsertAfter, 0);
                    return !dt.PreviewRect.IsEmpty;
                }
                if (!crossPage) return false;
                dt.Action = DropAction.PageNewAfter;
                dt.TargetPageIndex = activeIdx;
                dt.PreviewRect = RectI.FromXYWH(effArea.Left, effArea.Top, effArea.Width, effArea.Height);
                return true;
            }
            List<int> sizes = PageSizes(act, vertical, effArea);
            int start = vertical ? effArea.Top : effArea.Left;
            int hit = -1, bestDist = int.MaxValue;
            for (int j = 0; j < act.Count; j++)
            {
                int pos = PageAxisPosition(j, sizes, start);
                int dist = cursorAxis < pos ? pos - cursorAxis : cursorAxis - (pos + sizes[j]);
                if (dist < bestDist) { bestDist = dist; hit = j; }
            }
            if (hit < 0) return false;
            int hitPos = PageAxisPosition(hit, sizes, start);
            bool firstHalf = cursorAxis < hitPos + sizes[hit] / 2;
            dt.TargetPageIndex = activeIdx;
            dt.TargetWindowId = act[hit].WindowId;

            if (!crossPage)
            {

                dt.Action = DropAction.PageSwap;
                dt.PreviewRect = VirtualPagePreview(draggedWindowId, targetMonId, activeIdx, DropAction.PageSwap, act[hit].WindowId);
                return !dt.PreviewRect.IsEmpty;
            }

            if (PageCanAccept(vertical, effArea, activePage, w))
            {
                dt.Action = firstHalf ? DropAction.PageInsertBefore : DropAction.PageInsertAfter;
                dt.PreviewRect = VirtualPagePreview(draggedWindowId, targetMonId, activeIdx, dt.Action, dt.TargetWindowId);
                return !dt.PreviewRect.IsEmpty;
            }

            dt.Action = firstHalf ? DropAction.PageNewBefore : DropAction.PageNewAfter;
            dt.PreviewRect = RectI.FromXYWH(effArea.Left, effArea.Top, effArea.Width, effArea.Height);
            return true;
        }

        private static long FirstActiveId(RibbonPage page)
        {
            for (int i = 0; i < page.Windows.Count; i++)
                if (IsActivePageWindow(page.Windows[i])) return page.Windows[i].WindowId;
            return 0;
        }

        private static long LastActiveId(RibbonPage page)
        {
            for (int i = page.Windows.Count - 1; i >= 0; i--)
                if (IsActivePageWindow(page.Windows[i])) return page.Windows[i].WindowId;
            return 0;
        }

        private RectI VirtualPagePreview(long draggedWindowId, string targetMonId, int pageIdx, DropAction action, long targetWindowId)
        {
            MonitorSpec mon;
            MonitorRibbon ribbon;
            if (targetMonId == null || !monitors.TryGetValue(targetMonId, out mon) || !ribbons.TryGetValue(targetMonId, out ribbon)) return new RectI();
            PageWindow dragged = FindPageWindow(draggedWindowId);
            if (dragged == null) return new RectI();
            bool vertical = RibbonIsVertical(mon);
            RectI effArea = GetEffectiveArea(mon.WorkArea);
            RibbonPage page = pageIdx >= 0 && pageIdx < ribbon.Pages.Count ? ribbon.Pages[pageIdx] : null;
            List<PageWindow> vList = page != null ? ActivePageWindows(page, draggedWindowId) : new List<PageWindow>();
            int insertPos = VirtualInsertPosition(vList, action, targetWindowId);
            if (action == DropAction.PageSwap && page != null)
            {

                bool targetAfter = true;
                for (int i = 0; i < page.Windows.Count; i++)
                {
                    if (page.Windows[i].WindowId == targetWindowId) { targetAfter = false; break; }
                    if (page.Windows[i].WindowId == draggedWindowId) break;
                }
                if (targetAfter) insertPos++;
            }
            vList.Insert(insertPos, dragged);
            List<int> sizes = PageSizes(vList, vertical, effArea);
            int j = vList.IndexOf(dragged);
            if (j < 0 || j >= sizes.Count) return new RectI();
            int pos = PageAxisPosition(j, sizes, vertical ? effArea.Top : effArea.Left);
            if (vertical) return RectI.FromXYWH(effArea.Left, pos, effArea.Width, sizes[j]);
            return RectI.FromXYWH(pos, effArea.Top, sizes[j], effArea.Height);
        }

        private static int VirtualInsertPosition(List<PageWindow> vList, DropAction action, long targetWindowId)
        {
            if (targetWindowId == 0)
                return action == DropAction.PageInsertBefore || action == DropAction.PageNewBefore ? 0 : vList.Count;
            for (int i = 0; i < vList.Count; i++)
            {
                if (vList[i].WindowId != targetWindowId) continue;
                if (action == DropAction.PageSwap) return i;
                return action == DropAction.PageInsertBefore ? i : i + 1;
            }
            return vList.Count;
        }

        public bool CommitDrop(long draggedWindowId, DropTarget drop)
        {
            if (drop.Action < DropAction.PageSwap) return false;
            if (drop.TargetMonitorId == null || !monitors.ContainsKey(drop.TargetMonitorId)) return false;
            MonitorRibbon srcRibbon;
            int srcPageIdx;
            int srcIdxInPage;
            PageWindow w;
            string srcMonId;
            if (!FindPageWindowLocation(draggedWindowId, out srcRibbon, out srcMonId, out srcPageIdx, out srcIdxInPage, out w)) return false;
            MonitorRibbon targetRibbon = GetOrCreateRibbon(drop.TargetMonitorId);
            MonitorSpec targetMon = monitors[drop.TargetMonitorId];
            bool vertical = RibbonIsVertical(targetMon);
            RectI effArea = GetEffectiveArea(targetMon.WorkArea);
            layoutGeneration++;

            if (!string.Equals(srcMonId, drop.TargetMonitorId, StringComparison.OrdinalIgnoreCase))
                ConvertPageMemory(w, srcRibbon.AxisLen, vertical, effArea);

            w.State = PageWindowState.Active;
            w.Foreign = false;
            w.DevianceStrikes = 0;
            windowStates[draggedWindowId] = WindowState.Normal;

            if (drop.Action == DropAction.PageSwap)
            {

                RibbonPage page = srcRibbon.Pages[srcPageIdx];
                int i = PageListIndexOfWindow(page, draggedWindowId);
                int j = PageListIndexOfWindow(page, drop.TargetWindowId);
                if (i < 0 || j < 0) return false;
                page.Windows[i] = page.Windows[j];
                page.Windows[j] = w;
                srcRibbon.FocusedWindowId = draggedWindowId;
                return true;
            }

            RemovePageWindow(srcRibbon, ref srcPageIdx, w);

            int pageIdx = drop.TargetPageIndex;
            if (drop.Action == DropAction.PageNewBefore || drop.Action == DropAction.PageNewAfter)
            {

                RibbonPage page = new RibbonPage();
                page.Windows.Add(w);
                int at = targetRibbon.Pages.Count > 0 ? targetRibbon.Active : 0;
                if (drop.Action == DropAction.PageNewAfter) at = at + 1;
                if (at > targetRibbon.Pages.Count) at = targetRibbon.Pages.Count;
                if (at < 0) at = 0;
                targetRibbon.Pages.Insert(at, page);
                targetRibbon.Active = at;
                targetRibbon.FocusedWindowId = draggedWindowId;
                return true;
            }

            if (pageIdx < 0 || pageIdx >= targetRibbon.Pages.Count) pageIdx = Math.Max(0, targetRibbon.Pages.Count - 1);
            RibbonPage targetPage = targetRibbon.Pages.Count > 0 ? targetRibbon.Pages[pageIdx] : null;
            if (targetPage == null || !PageCanAccept(vertical, effArea, targetPage, w))
            {

                RibbonPage page = new RibbonPage();
                page.Windows.Add(w);
                int at = pageIdx + 1;
                if (at > targetRibbon.Pages.Count) at = targetRibbon.Pages.Count;
                targetRibbon.Pages.Insert(at, page);
                targetRibbon.Active = at;
                targetRibbon.FocusedWindowId = draggedWindowId;
                return true;
            }
            int insertPos = 0;
            if (drop.TargetWindowId == 0) insertPos = drop.Action == DropAction.PageInsertBefore ? 0 : targetPage.Windows.Count;
            else
            {
                insertPos = targetPage.Windows.Count;
                for (int i = 0; i < targetPage.Windows.Count; i++)
                {
                    if (targetPage.Windows[i].WindowId != drop.TargetWindowId) continue;
                    insertPos = drop.Action == DropAction.PageInsertBefore ? i : i + 1;
                    break;
                }
            }
            targetPage.Windows.Insert(insertPos, w);
            targetRibbon.Active = pageIdx;
            targetRibbon.FocusedWindowId = draggedWindowId;
            return true;
        }

        private void RemovePageWindow(MonitorRibbon ribbon, ref int pageIdx, PageWindow w)
        {
            if (pageIdx < 0 || pageIdx >= ribbon.Pages.Count) return;
            RibbonPage page = ribbon.Pages[pageIdx];
            int idx = page.Windows.IndexOf(w);
            if (idx < 0) return;
            page.Windows.RemoveAt(idx);
            if (ribbon.FocusedWindowId == w.WindowId) ribbon.FocusedWindowId = 0;
            if (page.Windows.Count > 0) return;
            ribbon.Pages.RemoveAt(pageIdx);
            if (pageIdx < ribbon.Active) ribbon.Active--;
            else if (pageIdx == ribbon.Active && pageIdx >= ribbon.Pages.Count) ribbon.Active = ribbon.Pages.Count - 1;
            if (ribbon.Active < 0) ribbon.Active = 0;
            PruneEmptyRibbons();
        }

        private void ConvertPageMemory(PageWindow w, int axisOld, bool verticalNew, RectI effAreaNew)
        {
            int axisNew = verticalNew ? effAreaNew.Height : effAreaNew.Width;
            if (axisNew <= 0) return;
            if (w.ManuallyResized && axisOld > 0)
            {
                long share = (long)w.Desired * axisNew;
                int raw = (int)((share + axisOld / 2) / axisOld);
                int min = PageWindowFloor(w.WindowId, verticalNew, effAreaNew);
                if (raw < min) raw = min;
                if (raw > axisNew) raw = axisNew;
                if (raw < 1) raw = 1;
                w.Desired = raw;
            }
            else
            {
                w.Desired = axisNew / 2;
            }
            if (w.Desired > axisNew) w.Desired = axisNew;
        }

        public bool ExtractWindowToNewPage(long windowId)
        {
            MonitorRibbon ribbon;
            int pageIdx;
            int idxInPage;
            PageWindow w;
            string monId;
            if (!FindPageWindowLocation(windowId, out ribbon, out monId, out pageIdx, out idxInPage, out w)) return false;
            layoutGeneration++;
            RemovePageWindow(ribbon, ref pageIdx, w);
            RibbonPage page = new RibbonPage();
            page.Windows.Add(w);

            int at = pageIdx < ribbon.Pages.Count ? pageIdx + 1 : pageIdx;
            if (at > ribbon.Pages.Count) at = ribbon.Pages.Count;
            if (at < 0) at = 0;
            ribbon.Pages.Insert(at, page);
            ribbon.Active = at;
            ribbon.FocusedWindowId = windowId;
            return true;
        }

        public bool HandlePageLiveResize(long windowId, RectI lastRect, RectI currentRect, out List<WindowPlacement> placements)
        {
            placements = new List<WindowPlacement>();
            MonitorRibbon ribbon;
            int pageIdx;
            int idxInPage;
            PageWindow w;
            string monId;
            if (!FindPageWindowLocation(windowId, out ribbon, out monId, out pageIdx, out idxInPage, out w)) return false;
            if (pageIdx != ribbon.Active || w.State != PageWindowState.Active || w.Foreign) return false;
            if (lastRect.IsEmpty || currentRect.IsEmpty) return false;
            MonitorSpec mon;
            if (!monitors.TryGetValue(monId, out mon)) return false;
            bool vertical = RibbonIsVertical(mon);
            RectI effArea = GetEffectiveArea(mon.WorkArea);
            int axis = vertical ? effArea.Height : effArea.Width;

            List<PageWindow> act = ActivePageWindows(ribbon.Pages[pageIdx], 0);
            int k = -1;
            for (int q = 0; q < act.Count; q++) if (act[q].WindowId == windowId) { k = q; break; }
            if (k < 0) return false;
            List<int> sizes = PageSizes(act, vertical, effArea);
            int usable = axis - (act.Count - 1) * InnerGap;

            int dLeft = vertical ? currentRect.Top - lastRect.Top : currentRect.Left - lastRect.Left;
            int dRight = vertical ? currentRect.Bottom - lastRect.Bottom : currentRect.Right - lastRect.Right;
            int curAlong = vertical ? currentRect.Height : currentRect.Width;
            int dir = Math.Abs(dLeft) > Math.Abs(dRight) ? -1 : 1;

            int floorK = PageWindowFloor(windowId, vertical, effArea);
            int target = curAlong;
            if (target < floorK) target = floorK;

            int j = k + dir;
            if (j < 0 || j >= act.Count) j = k - dir;
            if (j == k || j < 0 || j >= act.Count)
            {
                target = usable;
                sizes[k] = target;
            }
            else
            {
                int floorJ = PageWindowFloor(act[j].WindowId, vertical, effArea);
                int maxK = sizes[k] + sizes[j] - floorJ;
                if (target > maxK) target = maxK;
                if (target < floorK) target = floorK;

                long others = 0;
                for (int q = 0; q < act.Count; q++) if (q != k && q != j) others += sizes[q];
                sizes[k] = target;
                sizes[j] = usable - target - (int)others;
                if (sizes[j] < floorJ)
                {

                    sizes[j] = floorJ;
                    sizes[k] = usable - floorJ - (int)others;
                    if (sizes[k] < floorK) sizes[k] = floorK;
                }
            }

            for (int q = 0; q < act.Count; q++)
            {
                PageWindow node = act[q];
                if (q == k || sizes[q] < node.Desired)
                {
                    int floorQ = PageWindowFloor(node.WindowId, vertical, effArea);
                    node.Desired = sizes[q] < floorQ ? floorQ : sizes[q];
                    node.ManuallyResized = true;
                }
            }

            int start = vertical ? effArea.Top : effArea.Left;
            for (int q = 0; q < act.Count; q++)
            {
                int pos = PageAxisPosition(q, sizes, start);
                if (vertical)
                    placements.Add(new WindowPlacement(act[q].WindowId, monId, RectI.FromXYWH(effArea.Left, pos, effArea.Width, sizes[q])));
                else
                    placements.Add(new WindowPlacement(act[q].WindowId, monId, RectI.FromXYWH(pos, effArea.Top, sizes[q], effArea.Height)));
            }
            return true;
        }

        public bool StripDevianceTick(long windowId, bool deviant)
        {
            PageWindow node = FindPageWindow(windowId);
            if (node == null) return false;
            if (!deviant) { node.DevianceStrikes = 0; return false; }
            node.DevianceStrikes++;
            return node.DevianceStrikes >= 3;
        }

        public void ClearStripDeviance(long windowId)
        {
            PageWindow node = FindPageWindow(windowId);
            if (node != null) node.DevianceStrikes = 0;
        }

        public void MarkStripForeign(long windowId)
        {
            PageWindow node = FindPageWindow(windowId);
            if (node == null) return;
            node.Foreign = true;
            windowStates[windowId] = WindowState.Foreign;
            node.State = PageWindowState.Foreign;
        }

        public bool TryReenrollForeign(long windowId)
        {
            PageWindow node = FindPageWindow(windowId);
            if (node == null || !node.Foreign) return false;
            node.Foreign = false;
            node.DevianceStrikes = 0;
            node.State = PageWindowState.Active;
            windowStates[windowId] = WindowState.Normal;
            MonitorRibbon ribbon;
            int pageIdx;
            int idxInPage;
            string monId;
            if (!FindPageWindowLocation(windowId, out ribbon, out monId, out pageIdx, out idxInPage, out node)) return true;
            bool vertical = false;
            RectI effArea = new RectI();
            MonitorSpec mon;
            if (monitors.TryGetValue(monId, out mon))
            {
                vertical = RibbonIsVertical(mon);
                effArea = GetEffectiveArea(mon.WorkArea);
            }
            if (!PageFitsAfterHeal(vertical, effArea, ribbon.Pages[pageIdx], node))
                ExtractWindowToNewPage(windowId);
            return true;
        }

        private bool PageFitsAfterHeal(bool vertical, RectI effArea, RibbonPage page, PageWindow healed)
        {
            if (page == null) return true;
            int actives = 1;
            long sumFloor = 0;
            for (int i = 0; i < page.Windows.Count; i++)
            {
                PageWindow w = page.Windows[i];
                if (w == healed || !IsActivePageWindow(w)) continue;
                actives++;
                sumFloor += PageWindowFloor(w.WindowId, vertical, effArea);
            }
            if (actives > PageMaxSlots(vertical)) return false;
            int axis = vertical ? effArea.Height : effArea.Width;
            if (axis < 1) axis = 1;
            int usable = axis - (actives - 1) * InnerGap;
            sumFloor += PageWindowFloor(healed.WindowId, vertical, effArea);
            return sumFloor <= usable;
        }

        public int HealAllStickyForeign()
        {
            List<long> ids = new List<long>();
            foreach (KeyValuePair<string, MonitorRibbon> kv in ribbons)
                for (int p = 0; p < kv.Value.Pages.Count; p++)
                    for (int i = 0; i < kv.Value.Pages[p].Windows.Count; i++)
                        if (kv.Value.Pages[p].Windows[i].Foreign)
                            ids.Add(kv.Value.Pages[p].Windows[i].WindowId);
            int healed = 0;
            for (int i = 0; i < ids.Count; i++)
                if (TryReenrollForeign(ids[i])) healed++;
            return healed;
        }

        public bool IsStripForeign(long windowId)
        {
            PageWindow node = FindPageWindow(windowId);
            return node != null && node.Foreign;
        }

        public void ResetRibbonRatios()
        {
            foreach (KeyValuePair<string, MonitorRibbon> kv in ribbons)
            {
                MonitorSpec mon;
                if (!monitors.TryGetValue(kv.Key, out mon)) continue;
                bool vertical = RibbonIsVertical(mon);
                RectI effArea = GetEffectiveArea(mon.WorkArea);
                int axis = vertical ? effArea.Height : effArea.Width;
                for (int p = 0; p < kv.Value.Pages.Count; p++)
                {
                    RibbonPage page = kv.Value.Pages[p];
                    int n = 0;
                    for (int i = 0; i < page.Windows.Count; i++) if (IsActivePageWindow(page.Windows[i])) n++;
                    int def = n > 0 ? (axis - (n - 1) * InnerGap) / n : axis;
                    if (def < 1) def = 1;
                    for (int i = 0; i < page.Windows.Count; i++)
                    {
                        page.Windows[i].Desired = def;
                        page.Windows[i].ManuallyResized = false;
                    }
                }
            }
        }

        public string StripDump(string monitorId)
        {
            MonitorRibbon ribbon;
            if (monitorId == null || !ribbons.TryGetValue(monitorId, out ribbon)) return "<none>";
            System.Text.StringBuilder b = new System.Text.StringBuilder();
            for (int p = 0; p < ribbon.Pages.Count; p++)
            {
                if (p > 0) b.Append('|');
                b.Append('p').Append(p).Append('[');
                for (int i = 0; i < ribbon.Pages[p].Windows.Count; i++)
                {
                    if (i > 0) b.Append(';');
                    PageWindow w = ribbon.Pages[p].Windows[i];
                    b.Append(w.WindowId).Append(':').Append(w.Desired).Append(':')
                        .Append(w.State == PageWindowState.Active ? "A" : (w.State == PageWindowState.Minimized ? "m" : "F"))
                        .Append(w.Foreign ? '!' : '-');
                }
                b.Append(']');
            }
            b.Append("|act=").Append(ribbon.Active).Append("|axis=").Append(ribbon.AxisLen);
            return b.ToString();
        }

        private MonitorRibbon GetOrCreateRibbon(string monitorId)
        {
            MonitorRibbon ribbon;
            if (!ribbons.TryGetValue(monitorId, out ribbon))
            {
                ribbon = new MonitorRibbon();
                ribbons[monitorId] = ribbon;
            }
            return ribbon;
        }

        private bool TryGetRibbon(string monitorId, out MonitorRibbon ribbon, out MonitorSpec mon)
        {
            ribbon = null; mon = new MonitorSpec();
            return monitorId != null && ribbons.TryGetValue(monitorId, out ribbon) && monitors.TryGetValue(monitorId, out mon);
        }

        private static bool RibbonIsVertical(MonitorSpec mon)
        {
            return mon.WorkArea.Height > mon.WorkArea.Width;
        }

        private bool TryGetRibbonMonitor(long windowId, out string monitorId)
        {
            monitorId = null;
            if (windowId == 0) return false;
            foreach (KeyValuePair<string, MonitorRibbon> kv in ribbons)
            {
                if (PageIndexOfWindow(kv.Value, windowId) >= 0) { monitorId = kv.Key; return true; }
            }
            return false;
        }

        private static int PageIndexOf(int flat, MonitorRibbon ribbon)
        {
            int seen = 0;
            for (int p = 0; p < ribbon.Pages.Count; p++)
            {
                if (flat < seen + ribbon.Pages[p].Windows.Count) return p;
                seen += ribbon.Pages[p].Windows.Count;
            }
            return ribbon.Pages.Count - 1;
        }

        private static int PageIndexOfWindow(MonitorRibbon ribbon, long windowId)
        {
            int seen = 0;
            for (int p = 0; p < ribbon.Pages.Count; p++)
            {
                int idx = PageListIndexOfWindow(ribbon.Pages[p], windowId);
                if (idx >= 0) return seen + idx;
                seen += ribbon.Pages[p].Windows.Count;
            }
            return -1;
        }

        private static PageWindow GetPageWindow(MonitorRibbon ribbon, int flat)
        {
            int seen = 0;
            for (int p = 0; p < ribbon.Pages.Count; p++)
            {
                if (flat < seen + ribbon.Pages[p].Windows.Count) return ribbon.Pages[p].Windows[flat - seen];
                seen += ribbon.Pages[p].Windows.Count;
            }
            return null;
        }

        private static int PageListIndexOfWindow(RibbonPage page, long windowId)
        {
            if (windowId == 0) return -1;
            for (int i = 0; i < page.Windows.Count; i++)
                if (page.Windows[i].WindowId == windowId) return i;
            return -1;
        }

        private PageWindow FindPageWindow(long windowId)
        {
            foreach (KeyValuePair<string, MonitorRibbon> kv in ribbons)
            {
                for (int p = 0; p < kv.Value.Pages.Count; p++)
                {
                    int idx = PageListIndexOfWindow(kv.Value.Pages[p], windowId);
                    if (idx >= 0) return kv.Value.Pages[p].Windows[idx];
                }
            }
            return null;
        }

        private bool FindPageWindowLocation(long windowId, out MonitorRibbon ribbon, out string monitorId, out int pageIdx, out int idxInPage, out PageWindow w)
        {
            ribbon = null; monitorId = null; pageIdx = -1; idxInPage = -1; w = null;
            foreach (KeyValuePair<string, MonitorRibbon> kv in ribbons)
            {
                for (int pg = 0; pg < kv.Value.Pages.Count; pg++)
                {
                    int idx = PageListIndexOfWindow(kv.Value.Pages[pg], windowId);
                    if (idx < 0) continue;
                    ribbon = kv.Value; monitorId = kv.Key; pageIdx = pg; idxInPage = idx;
                    w = kv.Value.Pages[pg].Windows[idx];
                    return true;
                }
            }
            return false;
        }

        private void PruneEmptyRibbons()
        {
            List<string> emptyRibbons = new List<string>();
            foreach (KeyValuePair<string, MonitorRibbon> kv in ribbons)
                if (kv.Value.Pages.Count == 0) emptyRibbons.Add(kv.Key);
            for (int i = 0; i < emptyRibbons.Count; i++) ribbons.Remove(emptyRibbons[i]);
        }

        private void RibbonRemoveWindow(long windowId)
        {
            foreach (KeyValuePair<string, MonitorRibbon> kv in ribbons)
            {
                MonitorRibbon ribbon = kv.Value;
                for (int p = 0; p < ribbon.Pages.Count; p++)
                {
                    RibbonPage page = ribbon.Pages[p];
                    int idx = PageListIndexOfWindow(page, windowId);
                    if (idx < 0) continue;
                    page.Windows.RemoveAt(idx);
                    if (page.Windows.Count == 0)
                    {
                        ribbon.Pages.RemoveAt(p);
                        if (p < ribbon.Active) ribbon.Active--;
                        else if (p == ribbon.Active && p >= ribbon.Pages.Count) ribbon.Active = ribbon.Pages.Count - 1;
                        if (ribbon.Active < 0) ribbon.Active = 0;
                    }
                    if (ribbon.FocusedWindowId == windowId) ribbon.FocusedWindowId = 0;
                    break;
                }
            }
            ribbonMinWidths.Remove(windowId);
            ribbonMinHeights.Remove(windowId);
            pageMemoryStash.Remove(windowId);
        }
    }
}
