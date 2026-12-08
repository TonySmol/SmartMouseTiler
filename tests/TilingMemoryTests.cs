using System;
using System.Collections.Generic;
using System.Linq;
using SmartMouseTiler;

class TilingMemoryTests
{
    static int pass = 0, fail = 0;
    static void Check(string name, bool ok)
    {
        Console.WriteLine((ok ? "ok " : "FAIL ") + name);
        if (ok) pass++; else fail++;
    }
    static List<MonitorSpec> Monitors()
    {
        return new List<MonitorSpec> { new MonitorSpec("M", new RectI(0, 0, 1920, 1040), new RectI(0, 0, 1920, 1040)) };
    }
    static WindowSpec Win(long id, int x, int y, int w, int h, uint pid)
    {
        return new WindowSpec(id, "M", 140, 100, new RectI(x, y, w, h), WindowState.Normal, (int)pid);
    }
    static WindowSpec WinHung(long id, int x, int y, int w, int h, uint pid)
    {
        return new WindowSpec(id, "M", 140, 100, new RectI(x, y, w, h), WindowState.Hung, (int)pid);
    }
    static WindowSpec WinCloaked(long id, int x, int y, int w, int h, uint pid)
    {
        return new WindowSpec(id, "M", 140, 100, new RectI(x, y, w, h), WindowState.Cloaked, (int)pid);
    }
    static WindowSpec WinMin(long id, int x, int y, int w, int h, uint pid)
    {
        return new WindowSpec(id, "M", 140, 100, new RectI(x, y, w, h), WindowState.Minimized, (int)pid);
    }
    static Dictionary<long, RectI> Map(List<WindowPlacement> placements)
    {
        Dictionary<long, RectI> map = new Dictionary<long, RectI>();
        foreach (WindowPlacement p in placements) map[p.Id] = p.Bounds;
        return map;
    }
    static bool Disjoint(Dictionary<long, RectI> map)
    {
        foreach (var a in map) foreach (var b in map)
            if (a.Key != b.Key && a.Value.Intersects(b.Value)) return false;
        return true;
    }
    static bool Covers(Dictionary<long, RectI> map, RectI area)
    {
        long covered = 0;
        foreach (var kv in map) covered += (long)kv.Value.Width * kv.Value.Height;
        return covered >= (long)area.Width * area.Height * 95 / 100;
    }

    static int Main()
    {
        List<MonitorSpec> mons = Monitors();

        WorkspaceManager ws = new WorkspaceManager();
        List<WindowSpec> abc = new List<WindowSpec> { Win(1, 10, 10, 500, 400, 101), Win(2, 600, 10, 500, 400, 102), Win(3, 10, 500, 500, 400, 103) };
        ws.SyncTiling(mons, abc, 0);
        Dictionary<long, RectI> m3 = Map(ws.ComputeAllCurrentTilingPlacements());
        Check("three windows tile disjointly", m3.Count == 3 && Disjoint(m3));
        Check("three windows cover the area", Covers(m3, mons[0].WorkArea));

        ws.SyncTiling(mons, new List<WindowSpec> { Win(1, 10, 10, 500, 400, 101), Win(3, 10, 500, 500, 400, 103) }, 0);
        Dictionary<long, RectI> m2 = Map(ws.ComputeAllCurrentTilingPlacements());
        Check("closed window frees its slot (2 remain)", m2.Count == 2 && Disjoint(m2));
        Check("survivors expand into freed space", m2.Count == 2 && Covers(m2, mons[0].WorkArea));

        ws.SyncTiling(mons, new List<WindowSpec> { Win(1, 10, 10, 500, 400, 101), Win(3, 10, 500, 500, 400, 103), Win(4, 700, 10, 500, 400, 104) }, 0);
        Dictionary<long, RectI> m2d = Map(ws.ComputeAllCurrentTilingPlacements());
        Check("new window after close gets a fair share", m2d.Count == 3 && Disjoint(m2d) && m2d.ContainsKey(4));
        Check("new window inserts locally (no global shuffle)", m2d.Count == 3 && m2d[1].Left == m2d[4].Left && m2d[1].Top < m2d[4].Top && m2d[3].Left > m2d[1].Right && m2d[4].Width > 300);

        WorkspaceManager ws2 = new WorkspaceManager();
        List<WindowSpec> three = new List<WindowSpec> { Win(1, 10, 10, 500, 400, 101), Win(2, 600, 10, 500, 400, 102), Win(3, 10, 500, 500, 400, 103) };
        ws2.SyncTiling(mons, three, 0);
        Dictionary<long, RectI> first = Map(ws2.ComputeAllCurrentTilingPlacements());
        System.Threading.Thread.Sleep(5);
        ws2.SyncTiling(mons, three, 0);
        Dictionary<long, RectI> second = Map(ws2.ComputeAllCurrentTilingPlacements());
        bool stable = first.Count == second.Count;
        if (stable) foreach (var kv in first) if (!second[kv.Key].ApproxEquals(kv.Value, 0)) stable = false;
        Check("repeated sync with no changes is a no-op", stable);

        List<WindowSpec> reversed = new List<WindowSpec>(three); reversed.Reverse();
        ws2.SyncTiling(mons, reversed, 0);
        Dictionary<long, RectI> third = Map(ws2.ComputeAllCurrentTilingPlacements());
        bool orderIndependent = first.Count == third.Count;
        if (orderIndependent) foreach (var kv in first) if (!third[kv.Key].ApproxEquals(kv.Value, 0)) orderIndependent = false;
        Check("enumeration order does not reshuffle layout", orderIndependent);

        WorkspaceManager ws3 = new WorkspaceManager();
        ws3.SyncTiling(mons, new List<WindowSpec> { Win(1, 10, 10, 500, 400, 101), Win(2, 600, 10, 500, 400, 102) }, 0);

        ws3.SyncTiling(mons, new List<WindowSpec> { Win(1, 10, 10, 500, 400, 101), Win(2, 600, 10, 500, 400, 999) }, 0);
        Dictionary<long, RectI> m4 = Map(ws3.ComputeAllCurrentTilingPlacements());
        Check("PID-reused HWND is re-enrolled, not inherited", m4.ContainsKey(2) && m4.Count == 2 && Disjoint(m4));

        WorkspaceManager ws4 = new WorkspaceManager(); ws4.ReflowOnMinimize = false;
        ws4.SyncTiling(mons, new List<WindowSpec> { Win(1, 10, 10, 500, 400, 101), Win(2, 600, 10, 500, 400, 102) }, 0);
        Dictionary<long, RectI> beforeMin = Map(ws4.ComputeAllCurrentTilingPlacements());
        ws4.SyncTiling(mons, new List<WindowSpec> { WinMin(1, 10, 10, 500, 400, 101), Win(2, 600, 10, 500, 400, 102) }, 0);
        Dictionary<long, RectI> duringMin = Map(ws4.ComputeAllCurrentTilingPlacements());
        Check("minimized window keeps its slot (no reflow)", duringMin.Count == 1 && duringMin[2].ApproxEquals(beforeMin[2], 0));
        ws4.SyncTiling(mons, new List<WindowSpec> { Win(1, 10, 10, 500, 400, 101), Win(2, 600, 10, 500, 400, 102) }, 0);
        Dictionary<long, RectI> afterMin = Map(ws4.ComputeAllCurrentTilingPlacements());
        Check("restored window returns to its exact slot", afterMin.Count == 2 && afterMin[1].ApproxEquals(beforeMin[1], 0) && afterMin[2].ApproxEquals(beforeMin[2], 0));

        WorkspaceManager ws5 = new WorkspaceManager(); ws5.ReflowOnMinimize = true;
        ws5.SyncTiling(mons, new List<WindowSpec> { Win(1, 10, 10, 500, 400, 101), Win(2, 600, 10, 500, 400, 102) }, 0);
        Dictionary<long, RectI> bMin = Map(ws5.ComputeAllCurrentTilingPlacements());
        ws5.SyncTiling(mons, new List<WindowSpec> { WinMin(1, 10, 10, 500, 400, 101), Win(2, 600, 10, 500, 400, 102) }, 0);
        Dictionary<long, RectI> dMin = Map(ws5.ComputeAllCurrentTilingPlacements());
        Check("reflow mode: survivor expands while sibling minimized", dMin.Count == 1 && dMin[2].Width > bMin[2].Width);
        ws5.SyncTiling(mons, new List<WindowSpec> { Win(1, 10, 10, 500, 400, 101), Win(2, 600, 10, 500, 400, 102) }, 0);
        Dictionary<long, RectI> aMin = Map(ws5.ComputeAllCurrentTilingPlacements());
        Check("reflow mode: restored pair returns to the same geometry", aMin.Count == 2 && aMin[1].ApproxEquals(bMin[1], 0) && aMin[2].ApproxEquals(bMin[2], 0));

        WorkspaceManager ws6 = new WorkspaceManager();
        ws6.SyncTiling(mons, new List<WindowSpec> { Win(1, 10, 10, 900, 500, 101), Win(2, 960, 10, 900, 500, 102) }, 0);
        Dictionary<long, RectI> two = Map(ws6.ComputeAllCurrentTilingPlacements());
        ws6.SyncTiling(mons, new List<WindowSpec> { Win(1, 10, 10, 900, 500, 101), Win(2, 960, 10, 900, 500, 102), Win(3, 10, 550, 900, 400, 103) }, 0);
        Dictionary<long, RectI> three2 = Map(ws6.ComputeAllCurrentTilingPlacements());
        Check("third window gets a real share", three2.Count == 3 && Disjoint(three2) && three2[3].Width >= 300 && three2[3].Height >= 300);
        Check("existing windows shrink fairly, not to crumbs", three2[1].Width >= two[1].Width / 3 && three2[2].Width >= two[2].Width / 3);

        WorkspaceManager ws7 = new WorkspaceManager();
        List<WindowSpec> big = new List<WindowSpec>();
        for (long i = 1; i <= 4; i++) big.Add(new WindowSpec(i, "M", 440, 350, new RectI(10, 10, 500, 400), WindowState.Normal, 100 + (int)i));
        SyncResult sr = ws7.SyncTiling(mons, big, 0);
        Dictionary<long, RectI> m7 = Map(ws7.ComputeAllCurrentTilingPlacements());
        bool minOk = m7.Count >= 2;
        foreach (var kv in m7) if (kv.Value.Width < 440 - 2 || kv.Value.Height < 350 - 2) minOk = false;
        Check("minimum sizes are honoured (budget evicts extras, keeps 2+)", minOk && m7.Count + sr.OverflowWindowIds.Count == 4);

        WorkspaceManager ws8 = new WorkspaceManager();
        List<MonitorSpec> twoMons = new List<MonitorSpec> {
            new MonitorSpec("M", new RectI(0, 0, 1920, 1040), new RectI(0, 0, 1920, 1040)),
            new MonitorSpec("N", new RectI(1920, 0, 3200, 1040), new RectI(1920, 0, 3200, 1040)) };
        ws8.SyncTiling(twoMons, new List<WindowSpec> {
            new WindowSpec(1, "M", 140, 100, new RectI(10, 10, 910, 510), WindowState.Normal, 101),
            new WindowSpec(2, "N", 140, 100, new RectI(1930, 10, 2830, 510), WindowState.Normal, 102) }, 0);

        ws8.SyncTiling(mons, new List<WindowSpec> {
            new WindowSpec(1, "M", 140, 100, new RectI(10, 10, 910, 510), WindowState.Normal, 101),
            new WindowSpec(2, "M", 140, 100, new RectI(10, 10, 910, 510), WindowState.Normal, 102) }, 0);
        Dictionary<long, RectI> afterUnplug = Map(ws8.ComputeAllCurrentTilingPlacements());
        Check("window from unplugged monitor re-enrolls on the survivor",
              afterUnplug.Count == 2 && afterUnplug.ContainsKey(1) && afterUnplug.ContainsKey(2) && Disjoint(afterUnplug));
        ws8.SyncTiling(twoMons, new List<WindowSpec> {
            new WindowSpec(1, "M", 140, 100, new RectI(10, 10, 910, 510), WindowState.Normal, 101),
            new WindowSpec(2, "N", 140, 100, new RectI(1930, 10, 2830, 510), WindowState.Normal, 102) }, 0);
        Dictionary<long, RectI> replug = Map(ws8.ComputeAllCurrentTilingPlacements());
        Check("monitor replug restores both tiles", replug.Count == 2 && replug.ContainsKey(1) && replug.ContainsKey(2) && replug[2].Left >= 1920);

        WorkspaceManager ws9 = new WorkspaceManager();
        ws9.SyncTiling(mons, new List<WindowSpec> { Win(1, 10, 10, 900, 500, 101), Win(2, 960, 10, 900, 500, 102) }, 0);
        Dictionary<long, RectI> beforeDrop = Map(ws9.ComputeAllCurrentTilingPlacements());
        ws9.CaptureUndo();
        DropTarget drop = DropTarget.Empty();
        drop.Action = DropAction.SplitBottom;
        drop.TargetMonitorId = "M";
        drop.TargetWindowId = 2;
        ws9.ApplyDrop(1, drop);
        Dictionary<long, RectI> afterDrop = Map(ws9.ComputeAllCurrentTilingPlacements());
        bool dropWorked = afterDrop.Count == 2 && afterDrop.ContainsKey(1) && afterDrop.ContainsKey(2);
        bool undone = ws9.UndoLayout();
        Dictionary<long, RectI> afterUndo = Map(ws9.ComputeAllCurrentTilingPlacements());
        Check("user drop is undoable to the exact previous geometry", dropWorked && undone && afterUndo.Count == 2 &&
              afterUndo[1].ApproxEquals(beforeDrop[1], 0) && afterUndo[2].ApproxEquals(beforeDrop[2], 0) &&
              !afterDrop[1].ApproxEquals(beforeDrop[1], 0));

        WorkspaceManager ws10 = new WorkspaceManager(); ws10.ReflowOnMinimize = true;
        ws10.SyncTiling(mons, new List<WindowSpec> { Win(1, 10, 10, 900, 500, 101), Win(2, 960, 10, 900, 500, 102) }, 0);
        Dictionary<long, RectI> pair = Map(ws10.ComputeAllCurrentTilingPlacements());

        ws10.SyncTiling(mons, new List<WindowSpec> { Win(1, 10, 10, 900, 500, 101), WinHung(2, 960, 10, 900, 500, 102) }, 0);
        Dictionary<long, RectI> hungView = Map(ws10.ComputeAllCurrentTilingPlacements());
        Check("hung window frees its tile for the survivor", hungView.Count == 1 && hungView[1].Width > pair[1].Width);

        ws10.SyncTiling(mons, new List<WindowSpec> { Win(1, 10, 10, 900, 500, 101), Win(2, 960, 10, 900, 500, 102) }, 0);
        Dictionary<long, RectI> recovered = Map(ws10.ComputeAllCurrentTilingPlacements());
        Check("recovered hung window returns to its tile", recovered.Count == 2 && recovered[2].ApproxEquals(pair[2], 0));

        ws10.SyncTiling(mons, new List<WindowSpec> { Win(1, 10, 10, 900, 500, 101), WinCloaked(2, 960, 10, 900, 500, 102) }, 0);
        Dictionary<long, RectI> cloakedView = Map(ws10.ComputeAllCurrentTilingPlacements());
        Check("cloaked window frees its tile too", cloakedView.Count == 1 && cloakedView[1].Width > pair[1].Width);

        Console.WriteLine("PASS=" + pass + " FAIL=" + fail);
        return fail == 0 ? 0 : 1;
    }
}
