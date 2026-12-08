using System;
using System.Collections.Generic;
using SmartMouseTiler;

class CascadeMoveTests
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
    static List<MonitorSpec> Mirrored()
    {
        List<MonitorSpec> l = new List<MonitorSpec>();
        l.Add(new MonitorSpec("A", new RectI(0, 0, 1920, 1040), new RectI(0, 0, 1920, 1080), true));
        l.Add(new MonitorSpec("B", new RectI(0, 0, 1920, 1040), new RectI(0, 0, 1920, 1080), false));
        return l;
    }
    static string S(List<long> l) { return string.Join(",", l.ToArray()); }
    static List<WindowSpec> Wins(int n, string mon)
    {
        List<WindowSpec> w = new List<WindowSpec>();
        for (int i = 1; i <= n; i++) w.Add(new WindowSpec(i, mon, 140, 100, new RectI(0, 0, 400, 300), WindowState.Normal, i));
        return w;
    }
    static RectI Find(List<WindowPlacement> list, long id)
    {
        for (int i = 0; i < list.Count; i++) if (list[i].Id == id) return list[i].Bounds;
        return new RectI(0, 0, 0, 0);
    }

    static int Main()
    {
        int step = 24;

        {
            WorkspaceManager ws = new WorkspaceManager();
            ws.ComputeCascade(M2(), Wins(4, "A"), 0, step);
            ws.CascadeSetHome(2, "B");
            bool moved = ws.CascadeSetHome(3, "B");
            List<WindowPlacement> pPin = ws.ComputeCascadeCurrent(step);
            RectI r3pin = Find(pPin, 3), r2pin = Find(pPin, 2);

            List<WindowSpec> live = new List<WindowSpec>();
            RectI onA = new RectI(0, 0, 400, 300);
            live.Add(new WindowSpec(1, "A", 140, 100, onA, WindowState.Normal, 1));
            live.Add(new WindowSpec(4, "A", 140, 100, onA, WindowState.Normal, 4));
            live.Add(new WindowSpec(2, "B", 140, 100, Find(pPin, 2), WindowState.Normal, 2));
            live.Add(new WindowSpec(3, "B", 140, 100, r3pin, WindowState.Normal, 3));
            List<WindowPlacement> pLift = ws.ComputeCascade(M2(), live, 3, step);
            List<long> bLift = ws.CascadeStackOrder("B");
            RectI r3lift = Find(pLift, 3);
            Check("T5 пин задней картой: SetHome ставит в низ стопки (полная область)",
                moved && bLift.Count == 2 && bLift[0] == 3 && r3pin.Width > r2pin.Width, S(bLift));
            Check("T6 фокус-лифт НЕ отменяет пин (B09: окно не прыгает в угол и не сжимается)",
                bLift[0] == 3 && r3lift.Width >= r3pin.Width - 2, S(bLift) + " " + r3lift + " vs " + r3pin);
        }

        {
            WorkspaceManager ws = new WorkspaceManager();
            List<WindowSpec> onA3 = new List<WindowSpec>();
            onA3.Add(new WindowSpec(1, "A", 140, 100, new RectI(0, 0, 400, 300), WindowState.Normal, 1));
            onA3.Add(new WindowSpec(2, "A", 140, 100, new RectI(0, 0, 400, 300), WindowState.Normal, 2));
            ws.ComputeCascade(M2(), onA3, 0, step);

            List<WindowSpec> live = new List<WindowSpec>(onA3);
            live.Add(new WindowSpec(4, "B", 140, 100, new RectI(1920, 0, 2320, 300), WindowState.Normal, 4));
            ws.ComputeCascade(M2(), live, 0, step);
            ws.ComputeCascade(M2(), live, 0, step);
            string home4; ws.TryGetMonitorId(4, out home4);
            Check("T5b состояние «чужой монитор» БЕЗ перехода не дёргает (зачислен по цепочке, ждёт применения)",
                ws.CascadeStackOrder("A").Count == 3 && ws.CascadeStackOrder("B").Count == 0,
                "A=" + S(ws.CascadeStackOrder("A")) + " home4=" + home4);

            List<WindowSpec> landed = new List<WindowSpec>(onA3);
            landed.Add(new WindowSpec(4, "A", 140, 100, new RectI(0, 0, 400, 300), WindowState.Normal, 4));
            ws.ComputeCascade(M2(), landed, 0, step);

            ws.ComputeCascade(M2(), live, 0, step);
            Check("T5b OS-перенос ПЕРЕХОДОМ принят: новый дом задней картой (R4: Win+Shift/«Переместить»)",
                ws.CascadeStackOrder("B").Count == 1 && ws.CascadeStackOrder("B")[0] == 4 &&
                ws.CascadeStackOrder("A").Count == 2, "A=" + S(ws.CascadeStackOrder("A")) + " B=" + S(ws.CascadeStackOrder("B")));
        }

        {
            WorkspaceManager ws = new WorkspaceManager();
            ws.ComputeCascade(M2(), Wins(3, "A"), 0, step);
            List<WindowSpec> live = new List<WindowSpec>();
            live.Add(new WindowSpec(1, "A", 140, 100, new RectI(0, 0, 400, 300), WindowState.Normal, 1));
            live.Add(new WindowSpec(2, "A", 140, 100, new RectI(0, 0, 400, 300), WindowState.Normal, 2));
            live.Add(new WindowSpec(3, "B", 140, 100, new RectI(1920, 0, 2320, 300), WindowState.Minimized, 3));
            ws.ComputeCascade(M2(), live, 0, step);
            Check("T7 свёрнутое держит дом A (память дома, IV-4)",
                ws.CascadeStackOrder("B").Count == 0 && ws.CascadeStackOrder("A").Contains(3),
                S(ws.CascadeStackOrder("A")));
        }

        {
            WorkspaceManager ws = new WorkspaceManager();
            ws.ComputeCascade(Mirrored(), Wins(2, "A"), 0, step);
            bool stable = true;
            for (int k = 0; k < 5; k++)
            {
                List<WindowSpec> live = new List<WindowSpec>();
                live.Add(new WindowSpec(1, k % 2 == 0 ? "A" : "B", 140, 100, new RectI(0, 0, 400, 300), WindowState.Normal, 1));
                live.Add(new WindowSpec(2, "A", 140, 100, new RectI(0, 0, 400, 300), WindowState.Normal, 2));
                ws.ComputeCascade(Mirrored(), live, 0, step);
                string home; ws.TryGetMonitorId(1, out home);
                if (!string.Equals(home, "A", StringComparison.OrdinalIgnoreCase)) stable = false;
            }
            Check("T8 зеркальные мониторы: центр окна в домашней рабочей области — дом не меняется (5 синков)",
                stable, "");
        }

        {
            WorkspaceManager ws = new WorkspaceManager();
            ws.ComputeCascade(M2(), Wins(3, "A"), 0, step);
            bool rejected = !ws.CascadeSetHome(999, "B");
            Check("T9 SetHome НЕ-члену — отказ, пустых стеков не создаёт (B10)",
                rejected && ws.CascadeStackOrder("B").Count == 0, "B=" + S(ws.CascadeStackOrder("B")));
        }

        {
            WorkspaceManager ws = new WorkspaceManager();
            ws.ComputeCascade(M2(), Wins(4, "A"), 0, step);
            List<long> order0 = ws.CascadeStackOrder("A");
            ws.CascadeRotate("A", 1);
            List<long> order1 = ws.CascadeStackOrder("A");
            for (int i = 0; i < 3; i++) ws.CascadeRotate("A", 1);
            List<long> order4 = ws.CascadeStackOrder("A");
            bool cyclic = S(order4) == S(order0);
            bool onestep = S(order1) != S(order0) && order1.Count == 4;
            Check("T10 ротация циклична: 4×Rotate(+1) = тождество (R1 аудита: ротация верна)",
                cyclic && onestep, S(order4) + " vs " + S(order0));
        }

        {
            int s96 = CascadeLayout.StepFromMetrics(24, 8, 1, 96);
            int s192 = CascadeLayout.StepFromMetrics(24, 8, 1, 192);
            int sClamp = CascadeLayout.StepFromMetrics(200, 100, 50, 96);
            int sTiny = CascadeLayout.StepFromMetrics(0, 0, 0, 96);
            int sNoDpi = CascadeLayout.StepFromMetrics(24, 8, 1, 0);
            int sNeg = CascadeLayout.StepFromMetrics(-5, -5, -5, 96);
            Check("T11 шаг: 33px@96, ×2@192 (DPI), кламп 16..64, dpi<=0=96, негативы безопасны",
                s96 == 33 && s192 == 64 && sClamp == 64 && sTiny == 16 && sNoDpi == 33 && sNeg == 16,
                s96 + "," + s192 + "," + sClamp + "," + sTiny + "," + sNoDpi + "," + sNeg);
        }

        Console.WriteLine("PASS=" + pass + " FAIL=" + fail);
        return fail == 0 ? 0 : 1;
    }
}
