using System;
using System.Collections.Generic;
using SmartMouseTiler;

internal static class GeometryTests
{
    private static int pass;
    private static int fail;
    private static void Check(string name, bool ok, string detail)
    {
        Console.WriteLine((ok ? "ok   " : "FAIL ") + name + (ok ? "" : " :: " + detail));
        if (ok) pass++; else fail++;
    }
    private static bool Inside(RectI r, RectI a) { return r.Left >= a.Left && r.Top >= a.Top && r.Right <= a.Right && r.Bottom <= a.Bottom; }
    private static bool Overlap(RectI a, RectI b) { return a.Left < b.Right && b.Left < a.Right && a.Top < b.Bottom && b.Top < a.Bottom; }
    private static BspTree Tree(int count, RectI area, int gap, int minW, int minH)
    {
        BspTree t = new BspTree();
        for (int i = 1; i <= count; i++) if (!t.TryInsert(i, minW, minH, 0, area, gap)) throw new Exception("insert " + i);
        return t;
    }
    private static bool Valid(Dictionary<long, RectI> map, RectI area, int minW, int minH)
    {
        if (map.Count == 0) return false;
        List<RectI> rs = new List<RectI>(map.Values);
        for (int i = 0; i < rs.Count; i++)
        {
            if (!Inside(rs[i], area) || rs[i].Width < minW || rs[i].Height < minH) return false;
            for (int j = i + 1; j < rs.Count; j++) if (Overlap(rs[i], rs[j])) return false;
        }
        return true;
    }
    private static bool StableCascade(List<WindowPlacement> a, List<WindowPlacement> b)
    {
        if (a.Count != b.Count) return false;
        for (int i=0; i<a.Count; i++) { int j; for (j=0;j<b.Count;j++) if (a[i].Id==b[j].Id) break; if (j==b.Count || !a[i].Bounds.Equals(b[j].Bounds)) return false; }
        return true;
    }
    public static int Main()
    {
        RectI area = new RectI(0, 0, 1920, 1040);
        BspTree four = Tree(4, area, 6, 200, 150);
        Dictionary<long, RectI> l = four.ComputeLayout(area, 6);
        Check("TC-01 four windows contained/nonoverlap", l.Count == 4 && Valid(l, area, 200, 150), "count=" + l.Count);
        BspTree sixty = Tree(60, area, 6, 40, 30);
        Dictionary<long, RectI> many = sixty.ComputeLayout(area, 6);
        Check("TC-02 sixty-window minimum budget", many.Count == 60 && Valid(many, area, 40, 30), "count=" + many.Count);
        BspTree compressed = Tree(8, area, 4, 120, 80);
        List<long> evicted = compressed.EnforceBudget(new RectI(0, 0, 420, 260), 4);
        Dictionary<long, RectI> small = compressed.ComputeLayout(new RectI(0, 0, 420, 260), 4);
        Check("TC-03 compressed work area evicts to fit", evicted.Count > 0 && small.Count == compressed.Count, "evicted=" + evicted.Count);
        WorkspaceManager ws = new WorkspaceManager();
        MonitorSpec mon = new MonitorSpec("M", area, area);
        List<MonitorSpec> mons = new List<MonitorSpec>(); mons.Add(mon);
        List<WindowSpec> wins = new List<WindowSpec>();
        wins.Add(new WindowSpec(11, "M", 140, 100, new RectI(0,0,100,100)));
        wins.Add(new WindowSpec(12, "M", 140, 100, new RectI(0,0,100,100)));
        wins.Add(new WindowSpec(13, "M", 140, 100, new RectI(0,0,100,100)));
        SyncResult before = ws.SyncTiling(mons, wins, 11);
        List<WindowSpec> minimized = new List<WindowSpec>();
        minimized.Add(wins[0]); minimized.Add(new WindowSpec(12, "M", 140, 100, wins[1].CurrentBounds, WindowState.Minimized, 0)); minimized.Add(wins[2]);
        SyncResult parked = ws.SyncTiling(mons, minimized, 11);
        RectI before11 = new RectI(0,0,0,0), before12 = new RectI(0,0,0,0), before13 = new RectI(0,0,0,0), after11 = new RectI(0,0,0,0), after13 = new RectI(0,0,0,0);
        for (int i = 0; i < before.Placements.Count; i++) { if (before.Placements[i].Id == 11) before11 = before.Placements[i].Bounds; if (before.Placements[i].Id == 12) before12 = before.Placements[i].Bounds; if (before.Placements[i].Id == 13) before13 = before.Placements[i].Bounds; }
        for (int i = 0; i < parked.Placements.Count; i++) { if (parked.Placements[i].Id == 11) after11 = parked.Placements[i].Bounds; if (parked.Placements[i].Id == 13) after13 = parked.Placements[i].Bounds; }
        RectI parkedSlot = new RectI(0,0,0,0);
        Check("TC-04 minimize parks without changing geometry and keeps slot", after11.Equals(before11) && after13.Equals(before13) && ws.TryGetTileBounds(12, out parkedSlot) && parkedSlot.Equals(before12), "before12=" + before12 + " parked=" + parkedSlot);
        SyncResult restored = ws.SyncTiling(mons, wins, 11);
        RectI restored12 = new RectI(0,0,0,0); for (int i = 0; i < restored.Placements.Count; i++) if (restored.Placements[i].Id == 12) restored12 = restored.Placements[i].Bounds;
        RectI tile12; bool sameSlot = ws.TryGetTileBounds(12, out tile12) && restored12.Equals(tile12);
        Check("TC-04 restore returns to preserved BSP slot", sameSlot && restored12.Equals(parkedSlot), "preserved=" + parkedSlot + " restored=" + restored12);
        List<WindowSpec> reverse = new List<WindowSpec>(); reverse.Add(wins[2]); reverse.Add(wins[1]); reverse.Add(wins[0]);
        List<WindowPlacement> ca = ws.ComputeCascade(mons, wins);
        ws.SyncTiling(mons, wins, 11);
        List<WindowPlacement> cb = ws.ComputeCascade(mons, reverse);
        bool stable = ca.Count == cb.Count;
        for (int i = 0; stable && i < ca.Count; i++) { int j; for (j = 0; j < cb.Count; j++) if (cb[j].Id == ca[i].Id) break; stable = j < cb.Count && cb[j].Bounds.Equals(ca[i].Bounds); }
        Check("TC-05 cascade independent of Z-order", stable, "first order=" + (ca.Count>0 ? ca[0].Id.ToString() : "none") + "; reversed first=" + (cb.Count>0 ? cb[0].Id.ToString() : "none"));
        BspTree one = new BspTree(); bool ins = one.TryInsert(1, 500, 300, 0, area, 6);
        Dictionary<long, RectI> oneMap = one.ComputeLayout(area, 6);
        Check("TC-06 one window plus impossible minimum rejected", ins && oneMap.Count == 1 && !one.TryInsert(2, 3000, 100, 0, area, 6), "insert/layout mismatch");
        DropTarget outside = ws.ComputeDropTarget(11, -500, -500);
        Check("TC-07 outside monitor gives no drop", outside.Action == DropAction.None, "action=" + outside.Action);
        ModeController mode = new ModeController(); RectI orig = new RectI(10,20,310,220); mode.RecordOriginalBoundsOnce(9, orig); mode.RecordOriginalBoundsOnce(9, new RectI(0,0,1,1)); RectI got;
        Check("TC-08 original bounds recorded once and restorable", mode.TryGetOriginalBounds(9, out got) && got.Equals(orig) && mode.BuildRestorePlan(new HashSet<long>(new long[] {9})).Count == 1, "original bounds changed");
        SyncResult again = ws.SyncTiling(mons, wins, 11);
        bool idem = before.Placements.Count == again.Placements.Count;
        for (int i = 0; idem && i<before.Placements.Count; i++) idem = before.Placements[i].Bounds.Equals(again.Placements[i].Bounds);
        Check("TC-09 sync idempotent", idem, "placement count/diff");
        bool nearestGap = false;
        for (int y = 0; y < 1040 && !nearestGap; y++) for (int x = 0; x < 1920 && !nearestGap; x++)
        {
            DropTarget candidate = ws.ComputeDropTarget(11, x, y);
            if (candidate.Action == DropAction.Swap && candidate.TargetWindowId == 13) nearestGap = true;
        }
        Check("TC-18 gap drop resolves to adjacent tile", nearestGap, "no adjacent target within one monitor scan");
        Check("TC-20 full gap cycle", WorkspaceManager.NextGap(0)==4 && WorkspaceManager.NextGap(4)==6 && WorkspaceManager.NextGap(6)==8 && WorkspaceManager.NextGap(8)==12 && WorkspaceManager.NextGap(12)==0, "cycle");

        Check("TC-21 overflow message", UiStrings.Overflow(0)=="" && UiStrings.Overflow(1).Length > 0 && UiStrings.Overflow(3).Contains("3"), "message format");
        BspTree resize = Tree(2, area, 6, 200, 150);
        Dictionary<long, RectI> rb = resize.ComputeLayout(area, 6);
        RectI left = rb[1]; bool ratioOk = resize.ApplyEdgeResize(1, left, new RectI(left.Left,left.Top,left.Right+240,left.Bottom), area, 6);
        Dictionary<long, RectI> ra = resize.ComputeLayout(area, 6);
        Check("TC-19 edge resize matches applied ratio", ratioOk && ra[1].Right >= rb[1].Right && ra[1].Right < rb[1].Right+300, "before="+rb[1]+" after="+ra[1]);
        Check("TC-17 stable cascade repeated", StableCascade(ws.ComputeCascade(mons,wins), ws.ComputeCascade(mons,reverse)), "layout differs after order reversal");
        Settings parsed = Settings.Parse("\uFEFF# comment\r\nstart_mode=cascade\ngaps=8 # inline\nheartbeat_ms=garbage\nexclude_class=Foo;Bar\n");
        Check("TC-22 settings parse BOM/comments/defaults", parsed.StartMode=="cascade" && parsed.Gaps==8 && parsed.HeartbeatMs==5000 && parsed.ExcludeClass=="Foo;Bar", "parsed="+parsed.ToText());
        Settings round = Settings.Parse(parsed.ToText());
        Check("TC-22 settings roundtrip", round.Gaps==parsed.Gaps && round.StartMode==parsed.StartMode && round.ExcludeClass==parsed.ExcludeClass, "roundtrip");
        uint mods,key; Check("TC-23 hotkey parser valid/invalid", HotkeyParser.TryParse("Win+Alt+T",out mods,out key) && key=='T' && !HotkeyParser.TryParse("Win+Alt+F99",out mods,out key), "hotkey parse");
        List<SessionEntry> sessions = new List<SessionEntry>(); sessions.Add(new SessionEntry(0x1234,42,"DISPLAY1",new RectI(-100,20,400,300)));
        List<SessionEntry> sessionCopy = SessionStore.Parse(SessionStore.Serialize(sessions));
        Check("TC-24 session roundtrip", sessionCopy.Count==1 && sessionCopy[0].Hwnd==0x1234 && sessionCopy[0].ProcessId==42 && sessionCopy[0].Bounds.Equals(sessions[0].Bounds), "session roundtrip");
        Check("TC-25 logger line format", LogFormat.Format(new DateTime(2026,11,29,12,30,45,123),"info","test")=="2026-11-29 12:30:45.123 INFO test", "log format");
        ModeController off = new ModeController(); off.SetMode(LayoutMode.Off); off.RecordOriginalBoundsOnce(12,new RectI(0,0,10,10)); off.ForgetWindow(12);
        Check("TC-26 Off user move forgets original bounds", !off.TryGetOriginalBounds(12,out got), "bounds retained");
        Console.WriteLine("PASS=" + pass + " FAIL=" + fail);
        return fail == 0 ? 0 : 1;
    }
}
