using System;
using System.Collections.Generic;
using SmartMouseTiler;

class TopBarTests
{
    static int pass, fail;
    static void Check(string name, bool ok, string detail)
    {
        Console.WriteLine((ok ? "ok   " : "FAIL ") + name + (ok ? "" : "  :: " + detail));
        if (ok) pass++; else fail++;
    }
    static List<MonitorSpec> M2()
    {
        List<MonitorSpec> l = new List<MonitorSpec>();
        l.Add(new MonitorSpec("A", new RectI(0, 0, 1920, 1040), new RectI(0, 0, 1920, 1080), true));
        l.Add(new MonitorSpec("B", new RectI(1920, 0, 3840, 1040), new RectI(1920, 0, 3840, 1080), false));
        return l;
    }
    static List<WindowSpec> Wins(int n, string mon)
    {
        List<WindowSpec> w = new List<WindowSpec>();
        for (int i = 1; i <= n; i++) w.Add(new WindowSpec(i, mon, 140, 100, new RectI(0, 0, 400, 300), WindowState.Normal, i));
        return w;
    }

    static int Main()
    {

        {
            WorkspaceManager ws = new WorkspaceManager();
            ws.SyncTiling(M2(), Wins(3, "A"), 1);
            int managed = ws.ManagedWindowCount("A");
            int visible = ws.ManagedVisibleWindowCount("A");
            Check("T1 тайлинг: 3 окна → бар «3/3» (прежде «0/3» — видимые шли из каскада)",
                managed == 3 && visible == 3, "managed=" + managed + " visible=" + visible);

            List<WindowSpec> min = Wins(3, "A");
            WindowSpec m = min[0]; m.State = WindowState.Minimized; min[0] = m;
            ws.SyncTiling(M2(), min, 2);
            managed = ws.ManagedWindowCount("A");
            visible = ws.ManagedVisibleWindowCount("A");
            Check("T1 свернули одно → «2/3» (счётчик видимых — Normal-листья)",
                managed == 3 && visible == 2, "managed=" + managed + " visible=" + visible);
        }

        {
            WorkspaceManager ws = new WorkspaceManager();
            ws.SyncTiling(M2(), Wins(2, "A"), 1);
            ws.ComputeCascade(M2(), Wins(3, "A"), 0, 24);
            int managed = ws.ManagedWindowCount("A");
            int visible = ws.ManagedVisibleWindowCount("A");

            Check("T2 счётчик тайлинга — по ДЕРЕВЬЯМ, не по общему журналу (B03: «12 — это будто вкладки»)",
                managed == 2 && visible == 2, "managed=" + managed + " visible=" + visible);

            List<WindowSpec> all = new List<WindowSpec>();
            all.Add(new WindowSpec(1, "A", 140, 100, new RectI(0, 0, 400, 300), WindowState.Normal, 1));
            all.Add(new WindowSpec(2, "A", 140, 100, new RectI(0, 0, 400, 300), WindowState.Normal, 2));
            all.Add(new WindowSpec(4, "B", 140, 100, new RectI(1920, 0, 2320, 300), WindowState.Normal, 4));
            ws.SyncTiling(M2(), all, 1);
            Check("T2 окна монитора B не в счётчике A",
                ws.ManagedWindowCount("A") == 2 && ws.ManagedWindowCount("B") == 1,
                "A=" + ws.ManagedWindowCount("A") + " B=" + ws.ManagedWindowCount("B"));
        }

        Console.WriteLine("PASS=" + pass + " FAIL=" + fail);
        return fail == 0 ? 0 : 1;
    }
}
