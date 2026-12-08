using System;
using System.Collections.Generic;
using SmartMouseTiler;

class CascadeGeometryTests
{
    static int pass = 0, fail = 0;
    static void Check(string name, bool ok)
    {
        Console.WriteLine((ok ? "ok " : "FAIL ") + name);
        if (ok) pass++; else fail++;
    }
    static WindowSpec Win(long id, int minW, int minH)
    {
        return new WindowSpec(id, "M", minW, minH, new RectI(0, 0, 0, 0), WindowState.Normal, 100);
    }
    static WindowSpec WinState(long id, WindowState state)
    {
        return new WindowSpec(id, "M", 140, 100, new RectI(0, 0, 0, 0), state, 100);
    }
    static List<WindowSpec> Pile(int n)
    {
        List<WindowSpec> l = new List<WindowSpec>();
        for (long i = 1; i <= n; i++) l.Add(Win(i, 140, 100));
        return l;
    }

    static List<MonitorSpec> Mons(bool primaryFirst)
    {
        List<MonitorSpec> ms = new List<MonitorSpec>();
        if (primaryFirst)
        {
            ms.Add(new MonitorSpec("M", new RectI(0, 0, 1920, 1040), new RectI(0, 0, 1920, 1080), true));
            ms.Add(new MonitorSpec("N", new RectI(1920, 0, 2920, 1040), new RectI(1920, 0, 2920, 1080), false));
        }
        else
        {
            ms.Add(new MonitorSpec("N", new RectI(0, 0, 1000, 1040), new RectI(0, 0, 1000, 1080), false));
            ms.Add(new MonitorSpec("M", new RectI(1000, 0, 2920, 1040), new RectI(1000, 0, 2920, 1080), true));
        }
        return ms;
    }
    static List<MonitorSpec> One()
    {
        List<MonitorSpec> ms = new List<MonitorSpec>();
        ms.Add(new MonitorSpec("M", new RectI(0, 0, 1920, 1040), new RectI(0, 0, 1920, 1080), true));
        return ms;
    }
    static bool SameLayout(List<WindowPlacement> a, List<WindowPlacement> b)
    {
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++)
            if (a[i].Id != b[i].Id || a[i].MonitorId != b[i].MonitorId || !a[i].Bounds.Equals(b[i].Bounds)) return false;
        return true;
    }

    static int Main()
    {
        RectI area = new RectI(0, 0, 1920, 1040);
        const int step = 27;

        List<WindowSpec> one = new List<WindowSpec>();
        one.Add(Win(1, 140, 100));
        List<WindowPlacement> r = CascadeLayout.Compute(area, one, step);
        Check("C2.1 одиночное окно = вся рабочая область", r.Count == 1 && r[0].Bounds.Left == 0 && r[0].Bounds.Top == 0 && r[0].Bounds.Right == 1920 && r[0].Bounds.Bottom == 1040);

        List<WindowSpec> five = Pile(5);
        r = CascadeLayout.Compute(area, five, step);
        Check("C2.2 все 5 размещены", r.Count == 5);
        bool geo = true, flush = true, band = true;
        for (int i = 0; i < r.Count; i++)
        {
            RectI b = r[i].Bounds;
            if (b.Left != i * step || b.Top != i * step) geo = false;
            if (b.Width != 1920 - i * step || b.Height != 1040 - i * step) geo = false;
            if (b.Right != 1920 || b.Bottom != 1040) flush = false;
            if (i + 1 < r.Count && (r[i + 1].Bounds.Top - b.Top) != step) band = false;
        }
        Check("C2.3 сдвиг/размер: off=i*step, W-i*step", geo);
        Check("C2.4 INV-C1 края заподлицо у ВСЕХ карт", flush);
        Check("C2.5 INV-C2 шапка каждой карты открыта полосой шага", band);

        List<WindowSpec> deep = new List<WindowSpec>();
        deep.Add(Win(1, 140, 100)); deep.Add(Win(2, 1200, 900)); deep.Add(Win(3, 140, 100));
        List<WindowPlacement> rd = CascadeLayout.Compute(area, deep, step);
        bool unique = true;
        for (int i = 0; i + 1 < rd.Count; i++)
            if (rd[i + 1].Bounds.Left - rd[i].Bounds.Left < 1) unique = false;
        Check("C2.6 INV-C3+адаптивный шаг: 3/3 размещены, глубины уникальны", rd.Count == 3 && unique);

        {
            WorkspaceManager ws = new WorkspaceManager();
            List<WindowPlacement> p = ws.ComputeCascade(Mons(true), Pile(3), 0, step);
            List<long> order = ws.CascadeStackOrder("M");
            Check("V1 первый сбор: стек [3,2,1] back→front, верхнее=переднее",
                order.Count == 3 && order[0] == 3 && order[2] == 1);
            Check("V1 раскладка: back→front (первый прямоугольник = задняя)",
                p.Count == 3 && p[0].Id == 3 && p[2].Id == 1 && p[0].Bounds.Width > p[2].Bounds.Width);
            string mon1, mon3;
            bool has1 = ws.TryGetMonitorId(1, out mon1);
            bool has3 = ws.TryGetMonitorId(3, out mon3);
            Check("V1.1 windowMonitor: все три на M (дом = стек)",
                has1 && has3 && mon1 == "M" && mon3 == "M");
        }

        {
            WorkspaceManager ws = new WorkspaceManager();
            ws.ComputeCascade(Mons(true), Pile(3), 0, step);
            List<WindowSpec> grown = Pile(4);
            List<WindowPlacement> p4 = ws.ComputeCascade(Mons(true), grown, 0, step);
            List<long> order = ws.CascadeStackOrder("M");
            Check("V2 новичок — передней картой, порядок остальных нетронут",
                order.Count == 4 && order[0] == 3 && order[1] == 2 && order[2] == 1 && order[3] == 4);
            Check("V2 новичок = наименьшая карта (передняя)",
                p4.Count == 4 && p4[3].Id == 4 && p4[3].Bounds.Width < p4[2].Bounds.Width);
        }

        {
            WorkspaceManager ws = new WorkspaceManager();
            ws.ComputeCascade(Mons(true), Pile(4), 0, step);
            List<WindowSpec> hidden = new List<WindowSpec>();
            hidden.Add(WinState(1, WindowState.Normal));
            hidden.Add(WinState(2, WindowState.Minimized));
            hidden.Add(WinState(3, WindowState.Normal));
            hidden.Add(WinState(4, WindowState.Normal));
            ws.ComputeCascade(Mons(true), hidden, 0, step);
            int posHiddenBefore = ws.CascadeStackOrder("M").IndexOf(2);
            long front = ws.CascadeRotate("M", 1);
            List<long> o = ws.CascadeStackOrder("M");
            int posHiddenAfter = o.IndexOf(2);
            Check("V3 Rotate(+1): передняя под низ, новый фронт = вторая",
                front == 3 && o.Count == 4 && o[0] == 1 && o[3] == 3);
            Check("V3 скрытая держит позицию (мёртвых шагов нет)",
                posHiddenBefore == posHiddenAfter);
            long front2 = ws.CascadeRotate("M", -1);
            List<long> o2 = ws.CascadeStackOrder("M");
            Check("V3 Rotate(−1): задняя поднимается передней (стек восстановлен)",
                front2 == 1 && o2[0] == 4 && o2[3] == 1);
        }

        {
            WorkspaceManager wsA = new WorkspaceManager();
            List<WindowPlacement> a1 = wsA.ComputeCascade(Mons(true), Pile(5), 0, step);
            wsA.CascadeRotate("M", 1);
            wsA.CascadeRotate("M", -1);
            List<WindowPlacement> a2 = wsA.ComputeCascade(Mons(true), Pile(5), 0, step);
            Check("V4 Rotate(+1)·Rotate(−1) = тождество раскладки", SameLayout(a1, a2));
        }

        {
            WorkspaceManager ws = new WorkspaceManager();
            ws.ComputeCascade(Mons(true), Pile(3), 0, step);
            List<WindowSpec> hidden = new List<WindowSpec>();
            hidden.Add(WinState(1, WindowState.Normal));
            hidden.Add(WinState(2, WindowState.Minimized));
            hidden.Add(WinState(3, WindowState.Normal));
            List<WindowPlacement> p = ws.ComputeCascade(Mons(true), hidden, 0, step);
            Check("V5 свёрнутая: 2 карты, слот жив (ранги смыкаются)",
                p.Count == 2 && ws.CascadeStackOrder("M").Count == 3);
            List<WindowSpec> restored = new List<WindowSpec>();
            restored.Add(WinState(1, WindowState.Normal));
            restored.Add(WinState(2, WindowState.Normal));
            restored.Add(WinState(3, WindowState.Normal));
            List<WindowPlacement> p2 = ws.ComputeCascade(Mons(true), restored, 0, step);
            List<long> o = ws.CascadeStackOrder("M");
            Check("V5 возврат из свёрнутого: 3 карты, порядок [3,2,1] сохранён",
                p2.Count == 3 && o.Count == 3 && o[0] == 3 && o[1] == 2 && o[2] == 1);
        }

        {
            WorkspaceManager ws = new WorkspaceManager();
            ws.ComputeCascade(Mons(true), Pile(3), 0, step);
            List<WindowSpec> fs = new List<WindowSpec>();
            fs.Add(WinState(1, WindowState.Foreign));
            fs.Add(WinState(2, WindowState.Normal));
            fs.Add(WinState(3, WindowState.Normal));
            List<WindowPlacement> p = ws.ComputeCascade(Mons(true), fs, 0, step);
            Check("V5.1 Foreign: 2 карты, членство живо, порядок цел",
                p.Count == 2 && ws.CascadeStackOrder("M").Count == 3 &&
                p[0].Id == 3 && p[1].Id == 2);
        }

        {
            WorkspaceManager ws = new WorkspaceManager();
            List<WindowPlacement> p = ws.ComputeCascade(Mons(true), Pile(8), 0, 200);
            int onM = 0, onN = 0;
            for (int i = 0; i < p.Count; i++)
            {
                if (p[i].MonitorId == "M") onM++;
                else if (p[i].MonitorId == "N") onN++;
            }
            Check("V6 основной пока влезает (5), хвост — на следующий (3)",
                onM == 5 && onN == 3 && p.Count == 8);
            Check("V6 хвост на N — раскладка N со СВОЕЙ глубины 0 (задний = полный N)",
                p[5].MonitorId == "N" && p[5].Bounds.Left == 1920 && p[5].Bounds.Width == 1000);
        }

        {
            WorkspaceManager ws = new WorkspaceManager();
            List<WindowPlacement> p = ws.ComputeCascade(Mons(true), Pile(30), 0, 200);
            Check("V6.1 последний монитор принимает всё (30/30 размещены)",
                p.Count == 30);
        }

        {
            WorkspaceManager ws = new WorkspaceManager();
            List<WindowPlacement> a1 = ws.ComputeCascade(Mons(true), Pile(4), 0, step);
            List<WindowPlacement> a2 = ws.ComputeCascade(Mons(true), Pile(4), 0, step);
            List<WindowPlacement> cur = ws.ComputeCascadeCurrent(step);
            Check("V7 идемпотентность и глагол-путь = синк-путь",
                SameLayout(a1, a2) && SameLayout(a1, cur));
        }

        {
            WorkspaceManager ws = new WorkspaceManager();
            ws.ComputeCascade(Mons(true), Pile(4), 0, step);
            List<WindowPlacement> lifted = ws.ComputeCascade(Mons(true), Pile(4), 3, step);
            List<long> o = ws.CascadeStackOrder("M");
            Check("V8 фокус поднимает окно передней картой (клик = как сейчас)",
                o.Count == 4 && o[3] == 3 && lifted[3].Id == 3);
            List<WindowPlacement> again = ws.ComputeCascade(Mons(true), Pile(4), 3, step);
            Check("V8 стоящий фокус ничего не ломает (идемпотентно)", SameLayout(lifted, again));
        }

        {
            WorkspaceManager ws = new WorkspaceManager();
            ws.ComputeCascade(Mons(true), Pile(5), 0, step);
            bool moved = ws.CascadeSetHome(1, "N");
            List<long> m = ws.CascadeStackOrder("M"), n = ws.CascadeStackOrder("N");
            Check("V9 перенос: 4 на M, 1 на N — задней картой",
                moved && m.Count == 4 && n.Count == 1 && n[0] == 1);
            List<WindowPlacement> p = ws.ComputeCascadeCurrent(step);
            bool pinned = false;
            for (int i = 0; i < p.Count; i++)
                if (p[i].Id == 1 && p[i].MonitorId == "N" && p[i].Bounds.Left == 1920 && p[i].Bounds.Width == 1000) pinned = true;
            Check("V9 перенесённое окно = задняя (полная) карта N", pinned);

            List<WindowSpec> grown = Pile(7);
            ws.ComputeCascade(Mons(true), grown, 0, step);
            List<long> m2 = ws.CascadeStackOrder("M");
            Check("V9 новые окна идут на основной (порядок 4-х не изменился)",
                m2.Count == 6 && m2[0] == 5 && m2[3] == 2);

            ws.CascadeSetHome(1, "M");
            List<long> m3 = ws.CascadeStackOrder("M");
            Check("V9 обратный перенос возвращает окно (задним на M)",
                m3.Count == 7 && m3[0] == 1);
        }

        {
            WorkspaceManager ws = new WorkspaceManager();
            List<WindowSpec> w = new List<WindowSpec>();
            w.Add(WinState(1, WindowState.Normal));
            w.Add(WinState(2, WindowState.Minimized));
            w.Add(WinState(3, WindowState.Normal));
            ws.ComputeCascade(Mons(true), w, 0, step);
            Check("V10 CascadeCardCount=Normal, FrontId=последняя Normal, CardIds согласованы",
                ws.CascadeCardCount("M") == 2 && ws.GetCascadeFrontId("M") == 1 &&
                ws.GetCascadeCardIds("M").Count == 2 && ws.CascadeCardCount("N") == 0);
        }

        {
            WorkspaceManager ws = new WorkspaceManager();
            ws.ComputeCascade(Mons(true), Pile(8), 0, 200);
            ws.ComputeCascade(Mons(true).GetRange(0, 1), Pile(8), 0, 200);
            List<long> m = ws.CascadeStackOrder("M");
            Check("V11 мёртвый монитор: карты мигрировали (порядок сохранён, задними)",
                m.Count == 8 && m[0] == 3 && m[1] == 2 && m[2] == 1 && ws.CascadeStackOrder("N").Count == 0);
        }

        {
            WorkspaceManager ws = new WorkspaceManager();
            ws.ComputeCascade(Mons(true), Pile(3), 0, step);
            List<WindowSpec> two = new List<WindowSpec>();
            two.Add(WinState(1, WindowState.Normal));
            two.Add(WinState(3, WindowState.Normal));
            ws.ComputeCascade(Mons(true), two, 0, step);
            List<long> o = ws.CascadeStackOrder("M");
            Check("V12 смерть: членство гасится, порядок живых цел",
                o.Count == 2 && o[0] == 3 && o[1] == 1);
        }

        {
            WorkspaceManager ws = new WorkspaceManager();
            List<WindowPlacement> p = ws.ComputeCascade(One(), Pile(1), 0, step);
            Check("V13 одиночное окно = вся рабочая область (v3)",
                p.Count == 1 && p[0].Bounds.Left == 0 && p[0].Bounds.Right == 1920);
        }

        {
            WorkspaceManager ws = new WorkspaceManager();
            List<WindowPlacement> p = ws.ComputeCascade(Mons(false), Pile(3), 0, step);
            bool allOnM = p.Count == 3;
            for (int i = 0; i < p.Count; i++) if (p[i].MonitorId != "M") allOnM = false;
            Check("V14 цепочка начинается с ОСНОВНОГО (не левейшего)", allOnM);
        }

        Console.WriteLine("PASS=" + pass + " FAIL=" + fail);
        return fail == 0 ? 0 : 1;
    }
}
