using System;
using System.Collections.Generic;
using SmartMouseTiler;

internal static class PageRibbonTests
{
    static int p, f;
    static void C(string name, bool ok) { Console.WriteLine((ok ? "ok " : "FAIL ") + name); if (ok) p++; else f++; }

    static MonitorSpec Mons() { return new MonitorSpec("M", new RectI(0, 0, 1000, 800), new RectI(0, 0, 1000, 800)); }

    static WindowSpec Spec(long id, string mon, WindowState state)
    {
        return new WindowSpec(id, mon, 140, 100, new RectI(10, 20, 500, 400), state, (int)(100 + id));
    }

    static List<WindowSpec> Specs(params long[] ids)
    {
        List<WindowSpec> list = new List<WindowSpec>();
        for (int i = 0; i < ids.Length; i++) list.Add(Spec(ids[i], "M", WindowState.Normal));
        return list;
    }

    static WindowPlacement Find(List<WindowPlacement> list, long id)
    {
        for (int i = 0; i < list.Count; i++) if (list[i].Id == id) return list[i];
        return new WindowPlacement(0, "", new RectI());
    }

    static int Main()
    {
        RectI area = new RectI(0, 0, 1000, 800);

        {
            var ws = new WorkspaceManager(); ws.RibbonMinRatio = 20;
            var pl = ws.SyncPages(new List<MonitorSpec> { Mons() }, Specs(1, 2, 3), 0);
            C("P1.1 горизонтальная: 3 окна делят ШИРИНУ, высота полная",
                pl.Count == 3 && Find(pl, 1).Bounds.Width == 327 && Find(pl, 1).Bounds.Height == 792 &&
                Find(pl, 2).Bounds.Left == 337 && Find(pl, 3).Bounds.Left == 670 && Find(pl, 3).Bounds.Right == 996);
            C("P1.2 Σ долей + щели = ось РОВНО (100%)",
                Find(pl, 1).Bounds.Width + Find(pl, 2).Bounds.Width + Find(pl, 3).Bounds.Width + 2 * 6 == 992);
        }
        {
            var ws = new WorkspaceManager(); ws.RibbonMinRatio = 20;
            var vmon = new MonitorSpec("V", new RectI(0, 0, 800, 1000), new RectI(0, 0, 800, 1000));
            var specs = new List<WindowSpec> { Spec(1, "V", WindowState.Normal), Spec(2, "V", WindowState.Normal) };
            var pl = ws.SyncPages(new List<MonitorSpec> { vmon }, specs, 0);
            C("P1.3 вертикальная: окна делят ВЫСОТУ (лимит 2), ширина полная",
                pl.Count == 2 && Find(pl, 1).Bounds.Height == 493 && Find(pl, 1).Bounds.Width == 792 &&
                Find(pl, 2).Bounds.Top == 503 && Find(pl, 2).Bounds.Height == 493 && Find(pl, 2).Bounds.Bottom == 996);

            ws.SyncPages(new List<MonitorSpec> { vmon }, new List<WindowSpec> { specs[0], specs[1], Spec(3, "V", WindowState.Normal) }, 0);
            C("P1.4 стрелки слушают ось: вертикальный монитор — Up/Down листают",
                ws.PageArrowSwitch(1, 1, 0, false, "V") == false && ws.PageArrowSwitch(1, 0, -1, false, "V") == true);
        }

        {
            var ws = new WorkspaceManager(); ws.RibbonMinRatio = 20;
            var pl = ws.SyncPages(new List<MonitorSpec> { Mons() }, Specs(1, 2, 3, 4), 0);
            C("P2.1 лимит 3: четвёртое — НОВАЯ страница (100%)",
                pl.Count == 1 && Find(pl, 4).Bounds.Width == 992 && ws.StripDump("M") == "p0[1:496:A-;2:496:A-;3:496:A-]|p1[4:496:A-]|act=1|axis=992");
        }
        {
            var ws = new WorkspaceManager(); ws.RibbonMinRatio = 50;
            var pl = ws.SyncPages(new List<MonitorSpec> { Mons() }, Specs(1, 2), 0);
            C("P2.2 мин. доля 50%: второй — новая страница (два по 50% не влезают)",
                ws.StripDump("M") == "p0[1:496:A-]|p1[2:496:A-]|act=1|axis=992");
        }
        {
            var ws = new WorkspaceManager(); ws.RibbonMinRatio = 20;
            var big = new List<WindowSpec> { new WindowSpec(1, "M", 600, 100, new RectI(0, 0, 300, 300), WindowState.Normal, 101), Spec(2, "M", WindowState.Normal) };
            var pl = ws.SyncPages(new List<MonitorSpec> { Mons() }, big, 0);
            C("P2.3 системный минимум 600px: два окна рядом (600+198+щель ≤ 992)",
                pl.Count == 2 && Find(pl, 1).Bounds.Width == 600);
            var pl3 = ws.SyncPages(new List<MonitorSpec> { Mons() }, new List<WindowSpec> { big[0], big[1], Spec(3, "M", WindowState.Normal) }, 0);
            C("P2.4 системный минимум: третье — новая страница (600+198+198+щели > 992)",
                pl3.Count == 1 && Find(pl3, 3).Bounds.Width == 992 && ws.StripDump("M").StartsWith("p0[1:600:A-;2:496:A-]|p1[3:"));
        }

        {
            var ws = new WorkspaceManager(); ws.RibbonMinRatio = 20;
            ws.SyncPages(new List<MonitorSpec> { Mons() }, Specs(1, 2), 0);
            ws.SyncPages(new List<MonitorSpec> { Mons() }, Specs(1, 2, 3), 0);
            C("P3.1 влезло — встало на активную страницу, пропорции пересчитаны (327/327/326)",
                ws.StripDump("M") == "p0[1:496:A-;2:496:A-;3:496:A-]|act=0|axis=992");
            var pl4 = ws.SyncPages(new List<MonitorSpec> { Mons() }, Specs(1, 2, 3, 4), 0);
            C("P3.2 не влезло — новая страница СРАЗУ ПОСЛЕ текущей, фокус на ней",
                pl4.Count == 1 && Find(pl4, 4).Bounds.Width == 992 && ws.StripDump("M") == "p0[1:496:A-;2:496:A-;3:496:A-]|p1[4:496:A-]|act=1|axis=992");
        }

        {
            var ws = new WorkspaceManager(); ws.RibbonMinRatio = 20;
            ws.SyncPages(new List<MonitorSpec> { Mons() }, Specs(1, 2, 3), 0);
            List<WindowPlacement> tick;

            bool grew = ws.HandlePageLiveResize(1, RectI.FromXYWH(4, 4, 327, 792), RectI.FromXYWH(4, 4, 700, 792), out tick);
            C("P4.1 рост принят: только ДВОЕ соседей меняются",
                grew && Find(tick, 1).Bounds.Width == 456 && Find(tick, 2).Bounds.Width == 198 && Find(tick, 3).Bounds.Width == 326);
            C("P4.2 СТЕНА: сосед-2 упёрся в свой пол (20%), экран полон",
                Find(tick, 2).Bounds.Left == 466 && Find(tick, 1).Bounds.Right == 460 && Find(tick, 3).Bounds.Right == 996);

            bool shrunk = ws.HandlePageLiveResize(1, RectI.FromXYWH(4, 4, 456, 792), RectI.FromXYWH(4, 4, 200, 792), out tick);
            C("P4.3 сжатие: сосед забирает место, третий не тронут",
                shrunk && Find(tick, 1).Bounds.Width == 200 && Find(tick, 2).Bounds.Width == 454 && Find(tick, 3).Bounds.Width == 326);
            C("P4.4 нет вытеснения на другие страницы; память = цель + сокращения (W1)",
                ws.StripDump("M") == "p0[1:200:A-;2:198:A-;3:326:A-]|act=0|axis=992");
        }

        {
            var ws = new WorkspaceManager();
            ws.SyncPages(new List<MonitorSpec> { Mons() }, Specs(1, 2, 3), 0);
            var dt = ws.ResolveDropTarget(1, 800, 400);
            C("P5.1 дроп на соседа = SWAP (цель — окно-3)",
                dt.Action == DropAction.PageSwap && dt.TargetWindowId == 3);
            C("P5.2 превью — ПОЛНОЕ место цели после свопа (I9)",
                !dt.PreviewRect.IsEmpty && dt.PreviewRect.Left == 670 && dt.PreviewRect.Width == 326);
            ws.CommitDrop(1, dt);
            var pl = ws.ComputeAllCurrentRibbonPlacements();
            C("P5.3 своп: [3,2,1] — окно-1 встало на место окна-3",
                Find(pl, 1).Bounds.Left == 670 && Find(pl, 2).Bounds.Left == 337 && Find(pl, 3).Bounds.Left == 4 &&
                ws.StripDump("M") == "p0[3:496:A-;2:496:A-;1:496:A-]|act=0|axis=992");

            var nowhere = ws.ResolveDropTarget(2, 5000, 5000);
            C("P5.4 дроп вне мониторов — тишина (отмена)", nowhere.Action == DropAction.None);

            var neighbor = ws.ResolveDropTarget(2, 400, 400);
            C("P5.5 дроп рядом = своп с ближайшим соседом", neighbor.Action == DropAction.PageSwap);
        }

        {

            var monU = new MonitorSpec("U", new RectI(0, 0, 960, 800), new RectI(0, 0, 1000, 800));
            var ws = new WorkspaceManager();
            var specs = new List<WindowSpec>();
            for (long i = 1; i <= 4; i++) specs.Add(Spec(i, "U", WindowState.Normal));
            ws.SyncPages(new List<MonitorSpec> { monU }, specs, 0);
            ws.SwitchPage("U", -1);

            var dt = ws.ResolveDropTarget(1, 980, 400);
            C("P6.1 маржа КОНЦА: следующая страница принимает (вставка к ближнему краю)",
                dt.Action == DropAction.PageInsertBefore && dt.TargetPageIndex == 1 && dt.TargetWindowId == 4);
            ws.CommitDrop(1, dt);
            C("P6.2 окно-1 на целевой странице, фокус — ей; старая делит место",
                ws.StripDump("U") == "p0[2:476:A-;3:476:A-]|p1[1:476:A-;4:476:A-]|act=1|axis=952");
        }
        {
            var monU = new MonitorSpec("U", new RectI(0, 0, 960, 800), new RectI(0, 0, 1000, 800));
            var ws = new WorkspaceManager();
            var specs = new List<WindowSpec>();
            for (long i = 1; i <= 7; i++) specs.Add(Spec(i, "U", WindowState.Normal));
            ws.SyncPages(new List<MonitorSpec> { monU }, specs, 0);
            ws.SwitchPage("U", -1);

            var dt = ws.ResolveDropTarget(4, 980, 400);
            C("P6.3 маржа КОНЦА: неполная целевая ПРИНИМАЕТ (вставка к ближнему краю)",
                dt.Action == DropAction.PageInsertBefore && dt.TargetPageIndex == 2 && dt.TargetWindowId == 7);
            ws.CommitDrop(4, dt);
            C("P6.4 окно-4 встало на целевую страницу, активной стала она",
                ws.StripDump("U") == "p0[1:476:A-;2:476:A-;3:476:A-]|p1[5:476:A-;6:476:A-]|p2[4:476:A-;7:476:A-]|act=2|axis=952");

            specs.Add(Spec(8, "U", WindowState.Normal));
            ws.SyncPages(new List<MonitorSpec> { monU }, specs, 0);
            ws.SwitchPage("U", -1);
            var dt2 = ws.ResolveDropTarget(5, 980, 400);
            C("P6.5 маржа КОНЦА: целевая p2 ПОЛНА → новая страница (100%)",
                dt2.Action == DropAction.PageNewAfter && dt2.PreviewRect.Width == 952);
            ws.CommitDrop(5, dt2);
            string dumpU = ws.StripDump("U");
            C("P6.6 окно-5 на своей странице ПЕРЕД полной целевой (правило 6), фокус ей",
                dumpU.Contains("p2[5:476:A-]") && dumpU.EndsWith("|act=2|axis=952"));

            ws.SwitchPage("U", 1);
            var dt3 = ws.ResolveDropTarget(5, 980, 400);
            C("P6.7 маржа КОНЦА с последней страницы: следующей нет → новая",
                dt3.Action == DropAction.PageNewAfter);
        }

        {
            var mA = Mons();
            var mB = new MonitorSpec("B", new RectI(1000, 0, 2000, 800), new RectI(1000, 0, 2000, 800));
            var ws = new WorkspaceManager();
            var specsA = new List<WindowSpec> { Spec(1, "M", WindowState.Normal), Spec(2, "M", WindowState.Normal) };
            ws.SyncPages(new List<MonitorSpec> { mA, mB }, specsA, 0);

            var dt = ws.ResolveDropTarget(1, 1500, 400);
            C("P7.1 пустой монитор — окно встанет первым (100%)",
                dt.Action == DropAction.PageNewAfter && dt.TargetMonitorId == "B" && dt.PreviewRect.Left == 1004 && dt.PreviewRect.Width == 992);
            ws.CommitDrop(1, dt);
            var pl7a = ws.ComputeAllCurrentRibbonPlacements();
            C("P7.2 коммит: B[1] 100%, исходная страница делит место (M[2]=992)",
                Find(pl7a, 1).Bounds.Width == 992 && Find(pl7a, 2).Bounds.Width == 992 &&
                ws.StripDump("M") == "p0[2:496:A-]|act=0|axis=992");

            ws.SyncPages(new List<MonitorSpec> { mA, mB }, new List<WindowSpec> { Spec(2, "M", WindowState.Normal), Spec(1, "B", WindowState.Normal), Spec(3, "B", WindowState.Normal) }, 0);
            var dt2 = ws.ResolveDropTarget(2, 1100, 400);
            C("P7.3 кросс-монитор на живую страницу: вставка с конверсией памяти",
                dt2.Action == DropAction.PageInsertBefore && dt2.TargetMonitorId == "B" && dt2.TargetWindowId == 1);
            ws.CommitDrop(2, dt2);
            var plB = ws.ComputeAllCurrentRibbonPlacements();
            C("P7.4 вставлено ДО окна-1 чужой ленты (I9: превью==коммит); пустая лента удалена",
                Find(plB, 2).Bounds.Left == dt2.PreviewRect.Left && Find(plB, 2).Bounds.Width == dt2.PreviewRect.Width &&
                ws.StripDump("M") == "<none>");
        }

        {
            var ws = new WorkspaceManager();
            ws.SyncPages(new List<MonitorSpec> { Mons() }, Specs(1, 2, 3), 0);
            bool done = ws.ExtractWindowToNewPage(2);
            var pl = ws.ComputeAllCurrentRibbonPlacements();
            C("P8.1 окно-2 — на отдельной странице (100%) сразу после текущей",
                done && pl.Count == 1 && Find(pl, 2).Bounds.Width == 992 && Find(pl, 2).Bounds.Height == 792);
            C("P8.2 старая страница поделила место (493/493), фокус — новой странице",
                ws.StripDump("M") == "p0[1:496:A-;3:496:A-]|p1[2:496:A-]|act=1|axis=992" && ws.GetPageFocusCandidate("M") == 2);
        }

        {
            var ws = new WorkspaceManager();
            ws.SyncPages(new List<MonitorSpec> { Mons() }, Specs(1, 2, 3), 0);

            List<WindowPlacement> tick;
            ws.HandlePageLiveResize(2, RectI.FromXYWH(337, 4, 327, 792), RectI.FromXYWH(337, 4, 300, 792), out tick);
            var maxed = ws.SyncPages(new List<MonitorSpec> { Mons() }, new List<WindowSpec> { Spec(1, "M", WindowState.Normal), Spec(2, "M", WindowState.Maximized), Spec(3, "M", WindowState.Normal) }, 0);
            C("P9.1 развёрнутое перекрывает страницу: остальные двое делят 100%",
                maxed.Count == 2 && Find(maxed, 1).Bounds.Width == 474 && Find(maxed, 3).Bounds.Width == 512 && Find(maxed, 3).Bounds.Right == 996);
            var back = ws.SyncPages(new List<MonitorSpec> { Mons() }, Specs(1, 2, 3), 0);
            C("P9.2 выход из развёрнутого: возврат с прежними ПРОПОРЦИЯМИ (слот жив)",
                back.Count == 3 && Find(back, 2).Bounds.Left == 337 && Find(back, 2).Bounds.Width == 300 &&
                Find(back, 3).Bounds.Left == 643 && Find(back, 3).Bounds.Width == 353 && Find(back, 3).Bounds.Right == 996);
        }

        {
            var ws = new WorkspaceManager();
            ws.SyncPages(new List<MonitorSpec> { Mons() }, Specs(1, 2, 3, 4), 0);
            ws.SwitchPage("M", -1);
            var pl = ws.SyncPages(new List<MonitorSpec> { Mons() }, Specs(1, 3, 4), 0);
            C("P10.1 закрытие: оставшиеся делят место до 100% (493/493)",
                Find(pl, 1).Bounds.Width == 493 && Find(pl, 3).Bounds.Width == 493 && Find(pl, 3).Bounds.Right == 996);
            var min = ws.SyncPages(new List<MonitorSpec> { Mons() }, new List<WindowSpec> { Spec(1, "M", WindowState.Normal), Spec(3, "M", WindowState.Minimized), Spec(4, "M", WindowState.Normal) }, 0);
            C("P10.2 свёрнутое держит слот, места не занимает (активная страница — одна 100%)",
                min.Count == 1 && Find(min, 1).Bounds.Width == 992 &&
                ws.StripDump("M") == "p0[1:496:A-;3:496:m-]|p1[4:496:A-]|act=0|axis=992");
            var back = ws.SyncPages(new List<MonitorSpec> { Mons() }, Specs(1, 3, 4), 0);
            C("P10.3 разворот свёрнутого — на своё место (493/493 на своей странице)",
                back.Count == 2 && Find(back, 1).Bounds.Width == 493 && Find(back, 3).Bounds.Width == 493 && Find(back, 3).Bounds.Right == 996);

            var wsE = new WorkspaceManager();
            wsE.SyncPages(new List<MonitorSpec> { Mons() }, Specs(1, 3, 4, 5, 6, 7), 0);
            wsE.SwitchPage("M", -1); wsE.SwitchPage("M", 1);
            wsE.SyncPages(new List<MonitorSpec> { Mons() }, Specs(1, 3, 4), 0);
            C("P10.4 опустевшая страница удалена, активной стала соседняя",
                wsE.StripDump("M") == "p0[1:496:A-;3:496:A-;4:496:A-]|act=0|axis=992");
        }

        {
            var mons2 = new List<MonitorSpec> {
                new MonitorSpec("LEFT",  new RectI(0,    0, 1920, 1040), new RectI(0,    0, 1920, 1040)),
                new MonitorSpec("RIGHT", new RectI(1920, 0, 3840, 1040), new RectI(1920, 0, 3840, 1040))
            };
            var ws = new WorkspaceManager();

            ws.SyncPages(mons2, new List<WindowSpec> { Spec(1, "RIGHT", WindowState.Normal) }, 1);
            C("P12.1 лента записала владение (ПРАВЫЙ)", ws.ContainsWindow(1));

            var res = ws.SyncTiling(mons2, new List<WindowSpec> { Spec(1, "LEFT", WindowState.Normal) }, 0);
            C("P12.2 остаток ленты → сетка ПРАВОГО монитора (память-первым)",
                res.Placements.Count == 1 && res.Placements[0].MonitorId == "RIGHT");

            var ws2 = new WorkspaceManager();
            ws2.SyncPages(mons2, new List<WindowSpec> { Spec(1, "RIGHT", WindowState.Normal) }, 1);
            var res2 = ws2.SyncTiling(mons2, new List<WindowSpec> { Spec(1, "LEFT", WindowState.Normal) }, 0);
            C("P12.3 остаток каскада → сетка ПРАВОГО монитора",
                res2.Placements.Count == 1 && res2.Placements[0].MonitorId == "RIGHT");

            var ws3 = new WorkspaceManager();
            ws3.SyncTiling(mons2, new List<WindowSpec> { Spec(1, "RIGHT", WindowState.Normal) }, 0);
            var res3 = ws3.SyncTiling(mons2, new List<WindowSpec> { Spec(1, "LEFT", WindowState.Normal) }, 0);
            C("P12.4 член дерева, уехавший на другой монитор — newcomer на НОВОМ",
                res3.Placements.Count == 1 && res3.Placements[0].MonitorId == "LEFT");
        }

        {
            var ws = new WorkspaceManager();
            ws.SyncPages(new List<MonitorSpec> { Mons() }, Specs(1, 2, 3, 4, 5), 0);

            var park = new HashSet<long>(ws.GetParkedPageWindowIds(0));
            C("P11.1 паркуются — члены НЕактивной страницы (1,2,3), и только они",
                park.Count == 3 && park.Contains(1) && park.Contains(2) && park.Contains(3));
            ws.SwitchPage("M", -1);
            var park2 = new HashSet<long>(ws.GetParkedPageWindowIds(0));
            C("P11.2 листание: парк поменялся местами (4,5)",
                park2.Count == 2 && park2.Contains(4) && park2.Contains(5) && !park2.Contains(1));
            var pl = ws.ComputeAllCurrentRibbonPlacements();
            C("P11.3 раскладывается ТОЛЬКО активная страница (327/327/326)",
                pl.Count == 3 && Find(pl, 1).Bounds.Width == 327 && Find(pl, 3).Bounds.Width == 326);
            C("P11.4 владение windowMonitor: все члены (включая запаркованных)",
                ws.ContainsWindow(1) && ws.ContainsWindow(4) && ws.ContainsWindow(5));

            var wsH = new WorkspaceManager();
            wsH.SyncPages(new List<MonitorSpec> { Mons() }, Specs(1, 2, 3, 4), 3);
            bool hintFlipped = wsH.OnForegroundPageHint(1);
            C("P11.5 hint: клик по запаркованному (1) открывает его страницу",
                hintFlipped && wsH.StripDump("M").EndsWith("|act=0|axis=992"));
            bool hintAgain = wsH.OnForegroundPageHint(2);
            C("P11.6 hint на активной странице — якорь едет, страница нет",
                hintAgain && wsH.StripDump("M").EndsWith("|act=0|axis=992"));
            bool hintAlien = wsH.OnForegroundPageHint(999);
            C("P11.7 hint чужому окну — тишина", !hintAlien);
        }

        {
            var ws = new WorkspaceManager();
            var a = ws.SyncPages(new List<MonitorSpec> { Mons() }, Specs(1, 2, 3, 4), 0);
            var b = ws.SyncPages(new List<MonitorSpec> { Mons() }, Specs(1, 2, 3, 4), 0);
            bool equal = a.Count == b.Count;
            for (int i = 0; i < a.Count && equal; i++) equal = a[i].Id == b[i].Id && a[i].Bounds.Equals(b[i].Bounds);
            C("I.1 повторный синк — тот же результат (детерминизм)", equal);
        }
        {

            var ws = new WorkspaceManager(); ws.RibbonMinRatio = 20;  ws.RibbonMinRatio = 20;
            var mA = Mons();
            var mB = new MonitorSpec("B", new RectI(1000, 0, 2000, 800), new RectI(1000, 0, 2000, 800));
            var specs = new List<WindowSpec> { Spec(1, "M", WindowState.Normal), Spec(2, "M", WindowState.Normal), Spec(3, "M", WindowState.Normal) };
            ws.SyncPages(new List<MonitorSpec> { mA, mB }, specs, 0);
            List<WindowPlacement> tick;
            ws.HandlePageLiveResize(1, RectI.FromXYWH(4, 4, 327, 792), RectI.FromXYWH(4, 4, 500, 792), out tick);

            var moved = new List<WindowSpec> { Spec(1, "B", WindowState.Normal), Spec(2, "B", WindowState.Normal), Spec(3, "B", WindowState.Normal) };
            ws.SyncPages(new List<MonitorSpec> { mB }, moved, 0);
            ws.SyncPages(new List<MonitorSpec> { mB }, moved, 0);
            var pl = ws.SyncPages(new List<MonitorSpec> { mB }, moved, 0);
            C("I.2 мёртвый монитор: лента распущена, окна пере-зачислены (B[1,2,3])",
                ws.StripDump("B") == "p0[1:455:A-;2:198:A-;3:325:A-]|act=0|axis=992" && ws.StripDump("M") == "<none>");
            C("I.3 память ДОЛЕЙ пережила отказ каждого затронутого ресайзом (455/198/325)",
                Find(pl, 1).Bounds.Width == 455 && Find(pl, 2).Bounds.Width == 198 && Find(pl, 3).Bounds.Width == 327);
        }
        {

            var ws = new WorkspaceManager();
            ws.SyncPages(new List<MonitorSpec> { Mons() }, Specs(1, 2), 0);
            var swapped = new List<WindowSpec> { new WindowSpec(1, "M", 140, 100, new RectI(0, 0, 300, 300), WindowState.Normal, 999), Spec(2, "M", WindowState.Normal) };
            ws.SyncPages(new List<MonitorSpec> { Mons() }, swapped, 0);
            C("I.4 pid-reuse: слот HWND с чужим pid пере-зачислен начисто (за якорем)",
                ws.StripDump("M") == "p0[2:496:A-;1:496:A-]|act=0|axis=992");
        }
        {

            var ws = new WorkspaceManager();
            ws.SyncPages(new List<MonitorSpec> { Mons() }, Specs(1, 2, 3, 4), 0);
            ws.SyncPages(new List<MonitorSpec> { Mons() }, Specs(1, 2, 3, 4), 3);
            C("I.5 фокус переводит страницу: активной стала страница окна-3, якорь — оно",
                ws.StripDump("M").EndsWith("|act=0|axis=992") && ws.GetPageFocusCandidate("M") == 3);
            C("I.6 листание: SwitchPage клампится, повтор на месте — false",
                ws.SwitchPage("M", 5) && !ws.SwitchPage("M", 1));
        }
        {

            var ws = new WorkspaceManager();
            ws.SyncPages(new List<MonitorSpec> { Mons() }, Specs(1, 2, 3), 0);
            List<WindowPlacement> tick;
            ws.HandlePageLiveResize(1, RectI.FromXYWH(4, 4, 327, 792), RectI.FromXYWH(4, 4, 500, 792), out tick);
            ws.ResetRibbonRatios();
            var pl = ws.ComputeAllCurrentRibbonPlacements();
            C("I.7 сброс пропорций: равные доли (326/326/328)",
                pl.Count == 3 && Find(pl, 1).Bounds.Width == 326 && Find(pl, 3).Bounds.Width == 328);
        }
        {

            var ws = new WorkspaceManager();
            ws.SyncPages(new List<MonitorSpec> { Mons() }, Specs(1, 2, 3), 0);
            ws.MarkStripForeign(2);
            var pl = ws.ComputeAllCurrentRibbonPlacements();
            C("I.8 липкий Foreign: слот жив, раскладка обходит (493/493)",
                pl.Count == 2 && Find(pl, 1).Bounds.Width == 493 && Find(pl, 3).Bounds.Width == 493 && ws.IsStripForeign(2));
            C("I.9 липкий Foreign не паркуется (живёт где хочет)",
                !new HashSet<long>(ws.GetParkedPageWindowIds(0)).Contains(2));
            ws.TryReenrollForeign(2);
            var pl2 = ws.ComputeAllCurrentRibbonPlacements();
            C("I.10 лечение: окно вернулось на слот (327/327/326)",
                pl2.Count == 3 && Find(pl2, 2).Bounds.Width == 327);
        }

        {
            var ws = new WorkspaceManager();

            ws.SyncPages(new List<MonitorSpec> { Mons() }, new List<WindowSpec> {
                Spec(1, "M", WindowState.Normal), Spec(2, "M", WindowState.Minimized), Spec(3, "M", WindowState.Normal) }, 0);

            var pl4 = ws.SyncPages(new List<MonitorSpec> { Mons() }, new List<WindowSpec> {
                Spec(1, "M", WindowState.Normal), Spec(2, "M", WindowState.Minimized), Spec(3, "M", WindowState.Normal), Spec(4, "M", WindowState.Normal) }, 0);
            C("P13.1 2 видимых + 1 свёрнутый (слоты 3): новичок ПРИНЯТ, видимых 3",
                ws.StripDump("M") == "p0[1:496:A-;2:496:m-;3:496:A-;4:496:A-]|act=0|axis=992" && pl4.Count == 3);

            var plAll = ws.SyncPages(new List<MonitorSpec> { Mons() }, Specs(1, 2, 3, 4), 0);
            var pl0 = ws.ComputeAllCurrentRibbonPlacements();
            bool inAxis = true;
            for (int i = 0; i < pl0.Count; i++) if (pl0[i].Bounds.Right > 996) inAxis = false;
            C("P13.2 разворот всех: переговором — якорь жив, 3-й новой страницей, Σ в оси",
                plAll.Count == 3 && ws.StripDump("M") == "p0[1:496:A-;2:496:A-;4:496:A-]|p1[3:496:A-]|act=0|axis=992" && inAxis && pl0.Count == 3);

            ws.RibbonMinRatio = 40;
            var plH = ws.ComputeAllCurrentRibbonPlacements();
            bool fits = plH.Count == 3;
            for (int i = 0; i < plH.Count; i++) if (plH[i].Bounds.Right > 996 || plH[i].Bounds.Width < 1) fits = false;
            int total = 0; for (int i = 0; i < plH.Count; i++) total += plH[i].Bounds.Width;
            C("P13.3 Σполов > оси (MinRatio 40% на полной): полы ужимаются, Σ == оси РОВНО",
                fits && total + 2 * 6 == 992);

            var wsA = new WorkspaceManager();
            wsA.SyncPages(new List<MonitorSpec> { Mons() }, Specs(1, 2, 3), 0);
            wsA.SyncPages(new List<MonitorSpec> { Mons() }, new List<WindowSpec> {
                Spec(1, "M", WindowState.Normal), Spec(2, "M", WindowState.Normal), Spec(3, "M", WindowState.Normal),
                Spec(6, "M", WindowState.Minimized) }, 0);
            wsA.OnForegroundPageHint(6);
            wsA.SyncPages(new List<MonitorSpec> { Mons() }, Specs(1, 2, 3, 6), 0);
            C("P13.4 переговор щадит ЯКОРЬ-ХВОСТ: 6 жив, вытеснен 3 новой страницей",
                wsA.StripDump("M") == "p0[1:496:A-;2:496:A-;6:496:A-]|p1[3:496:A-]|act=0|axis=992");
        }

        {
            var ws = new WorkspaceManager();

            var mid = new List<WindowSpec> {
                new WindowSpec(1, "M", 326, 100, new RectI(0, 0, 300, 300), WindowState.Normal, 101),
                new WindowSpec(2, "M", 326, 100, new RectI(0, 0, 300, 300), WindowState.Normal, 102),
                new WindowSpec(3, "M", 326, 100, new RectI(0, 0, 300, 300), WindowState.Normal, 103)
            };
            ws.SyncPages(new List<MonitorSpec> { Mons() }, mid, 0);
            ws.MarkStripForeign(2);
            C("P14.1 Foreign на честно полной странице (слот и память живы)",
                ws.IsStripForeign(2) && ws.StripDump("M") == "p0[1:496:A-;2:496:F!;3:496:A-]|act=0|axis=992");

            ws.RibbonMinRatio = 40;
            ws.TryReenrollForeign(2);
            C("P14.2 Σполов не влезает — окно ушло НОВОЙ страницей, старая цела",
                ws.StripDump("M") == "p0[1:496:A-;3:496:A-]|p1[2:496:A-]|act=1|axis=992" && !ws.IsStripForeign(2));
            var plAfter = ws.ComputeAllCurrentRibbonPlacements();
            C("P14.3 фокус за окном: его страница активна, оно размещено (100%)",
                plAfter.Count == 1 && Find(plAfter, 2).Bounds.Width == 992);

            var ws2 = new WorkspaceManager();
            ws2.SyncPages(new List<MonitorSpec> { Mons() }, Specs(1, 2, 3), 0);
            ws2.MarkStripForeign(2);
            ws2.TryReenrollForeign(2);
            var pl2b = ws2.ComputeAllCurrentRibbonPlacements();
            C("P14.4 влезло — возврат на свой слот (327/327/326), без переезда",
                ws2.StripDump("M") == "p0[1:496:A-;2:496:A-;3:496:A-]|act=0|axis=992" && pl2b.Count == 3);
        }

        {
            var ws = new WorkspaceManager();
            ws.SyncPages(new List<MonitorSpec> { Mons() }, Specs(1, 2, 3, 4), 0);
            ws.SyncPages(new List<MonitorSpec> { Mons() }, new List<WindowSpec> {
                Spec(1, "M", WindowState.Normal), Spec(2, "M", WindowState.Normal), Spec(3, "M", WindowState.Normal),
                Spec(4, "M", WindowState.Minimized) }, 0);
            var blank = ws.ComputeAllCurrentRibbonPlacements();
            C("P15.1 симптом: страница вся свёрнута — рендерит ноль (пустая)",
                blank.Count == 0 && ws.StripDump("M") == "p0[1:496:A-;2:496:A-;3:496:A-]|p1[4:496:m-]|act=1|axis=992");

            C("P15.2 с ослепшей текущей листание назад — к рендеримой странице",
                ws.SwitchPage("M", -1) && ws.StripDump("M").EndsWith("|act=0|axis=992"));

            C("P15.3 листание вперёд НЕ высаживает на пустую страницу (хвост чист)",
                !ws.SwitchPage("M", 1));

            ws.SwitchPage("M", -1);
            ws.SyncPages(new List<MonitorSpec> { Mons() }, new List<WindowSpec> {
                Spec(1, "M", WindowState.Normal), Spec(2, "M", WindowState.Normal), Spec(3, "M", WindowState.Normal),
                Spec(4, "M", WindowState.Minimized), Spec(5, "M", WindowState.Normal) }, 0);
            C("P15.4 новичок на полной странице: новая страница ПОСЛЕ активной",
                ws.StripDump("M") == "p0[1:496:A-;2:496:A-;3:496:A-]|p1[5:496:A-]|p2[4:496:m-]|act=1|axis=992");
            var pl5 = ws.ComputeAllCurrentRibbonPlacements();
            C("P15.5 листание вперёд с p0 — ПЕРЕПРЫГИВАЕТ ослепшую (5 на месте 4)",
                ws.SwitchPage("M", -1) && ws.SwitchPage("M", 1) && Find(pl5, 5).Bounds.Width == 992);
        }

        {

            var ws = new WorkspaceManager();
            ws.SyncPages(new List<MonitorSpec> { Mons() }, Specs(1, 2, 3), 0);
            ws.SyncPages(new List<MonitorSpec> { Mons() }, new List<WindowSpec> {
                Spec(1, "M", WindowState.Normal), Spec(2, "M", WindowState.Normal), Spec(3, "M", WindowState.Normal),
                Spec(6, "M", WindowState.Minimized) }, 0);
            C("P16.1 свёрнутый новичок на полной видимой странице: ПРИНЯТ, обзор НЕ уехал",
                ws.StripDump("M") == "p0[1:496:A-;2:496:A-;3:496:A-;6:496:m-]|act=0|axis=992");

            ws.OnForegroundPageHint(6);
            C("P16.2 hint (клик по кнопке): окно уже на активной странице, якорь его",
                ws.StripDump("M").EndsWith("6:496:m-]|act=0|axis=992") && ws.ComputeAllCurrentRibbonPlacements().Count == 3);

            var wsE = new WorkspaceManager();
            wsE.SyncPages(new List<MonitorSpec> { Mons() }, Specs(1, 2, 3, 4, 5, 6), 0);
            wsE.SwitchPage("M", -1); wsE.SwitchPage("M", 1);
            wsE.SyncPages(new List<MonitorSpec> { Mons() }, new List<WindowSpec> {
                Spec(1, "M", WindowState.Normal), Spec(2, "M", WindowState.Normal), Spec(3, "M", WindowState.Normal),
                Spec(4, "M", WindowState.Minimized), Spec(5, "M", WindowState.Minimized), Spec(6, "M", WindowState.Minimized) }, 0);

            wsE.SyncPages(new List<MonitorSpec> { Mons() }, Specs(1, 2, 3), 0);
            C("P16.3 прунинг опустевшей активной: обзор к рендеримой соседке (act=0)",
                wsE.StripDump("M") == "p0[1:496:A-;2:496:A-;3:496:A-]|act=0|axis=992");
        }

        {
            var ws = new WorkspaceManager();
            ws.SyncPages(new List<MonitorSpec> { Mons() }, Specs(1, 2, 3), 0);
            ws.MarkStripForeign(2);
            ws.MarkStripForeign(3);
            C("P17.1 два липких Foreign перед уходом", ws.IsStripForeign(2) && ws.IsStripForeign(3));
            int healed = ws.HealAllStickyForeign();
            C("P17.2 уход из ленты: все Foreign вылечены (флаги погашены)",
                healed == 2 && !ws.IsStripForeign(2) && !ws.IsStripForeign(3));
            var pl = ws.ComputeAllCurrentRibbonPlacements();
            C("P17.3 вылеченные — в раскладке, следующий режим зачислит их сам",
                pl.Count == 3 && Find(pl, 2).Bounds.Width == 327);
        }

        {

            var m1 = new MonitorSpec("M1", new RectI(0, 0, 1000, 800), new RectI(0, 0, 1000, 800));
            var m2p = new MonitorSpec("M2", new RectI(1000, 0, 1800, 1000), new RectI(1000, 0, 1800, 1000));
            var wsA = new WorkspaceManager();
            wsA.SyncPages(new List<MonitorSpec> { m1, m2p }, new List<WindowSpec> {
                Spec(1, "M1", WindowState.Normal), Spec(2, "M1", WindowState.Normal), Spec(3, "M1", WindowState.Normal),
                Spec(7, "M2", WindowState.Normal), Spec(8, "M2", WindowState.Minimized) }, 2);
            DropTarget dtA = wsA.ResolveDropTarget(2, 1400, 500);
            C("P18.1 дроп на портрет [7:A,8:m]: ВСТАВКА (доля), не «100%»",
                (dtA.Action == DropAction.PageInsertAfter || dtA.Action == DropAction.PageInsertBefore) &&
                dtA.TargetPageIndex == 0 && dtA.PreviewRect.Height < 900 && dtA.PreviewRect.Width > 700);

            var m2l = new MonitorSpec("M2", new RectI(1000, 0, 2000, 800), new RectI(1000, 0, 2000, 800));
            var wsB = new WorkspaceManager();
            wsB.SyncPages(new List<MonitorSpec> { m1, m2l }, new List<WindowSpec> {
                Spec(1, "M1", WindowState.Normal), Spec(2, "M1", WindowState.Normal), Spec(3, "M1", WindowState.Normal),
                Spec(7, "M2", WindowState.Normal), Spec(8, "M2", WindowState.Normal), Spec(9, "M2", WindowState.Minimized) }, 2);
            DropTarget dtB = wsB.ResolveDropTarget(2, 1500, 400);
            C("P18.2 дроп на горизонт [7:A,8:A,9:m]: ВСТАВКА («треть»), не «100%»",
                (dtB.Action == DropAction.PageInsertAfter || dtB.Action == DropAction.PageInsertBefore) &&
                dtB.PreviewRect.Width < 1000);

            var wsC = new WorkspaceManager();
            wsC.SyncPages(new List<MonitorSpec> { m1, m2l }, new List<WindowSpec> {
                Spec(1, "M1", WindowState.Normal), Spec(2, "M1", WindowState.Normal), Spec(3, "M1", WindowState.Normal),
                Spec(7, "M2", WindowState.Normal), Spec(8, "M2", WindowState.Normal), Spec(9, "M2", WindowState.Normal) }, 2);
            DropTarget dtC = wsC.ResolveDropTarget(2, 1500, 400);
            C("P18.3 полная ВИДИМЫМИ страница: НОВАЯ страница (100%) — лимит держится",
                (dtC.Action == DropAction.PageNewAfter || dtC.Action == DropAction.PageNewBefore));

            var monTask = new MonitorSpec("M", new RectI(0, 0, 960, 800), new RectI(0, 0, 1000, 800));
            var wsD = new WorkspaceManager();
            wsD.SyncPages(new List<MonitorSpec> { monTask }, new List<WindowSpec> {
                Spec(1, "M", WindowState.Normal), Spec(2, "M", WindowState.Normal), Spec(3, "M", WindowState.Normal),
                Spec(4, "M", WindowState.Normal) }, 0);
            wsD.SyncPages(new List<MonitorSpec> { monTask }, new List<WindowSpec> {
                Spec(1, "M", WindowState.Normal), Spec(2, "M", WindowState.Normal), Spec(3, "M", WindowState.Normal),
                Spec(4, "M", WindowState.Minimized) }, 0);
            wsD.SwitchPage("M", -1);
            DropTarget dtD = wsD.ResolveDropTarget(1, 980, 400);
            C("P18.4 margin к ослепшей соседке: ВСТАВКА с края, не «новая страница»",
                (dtD.Action == DropAction.PageInsertAfter || dtD.Action == DropAction.PageInsertBefore) &&
                dtD.TargetPageIndex == 1);
        }

        {

            var ws = new WorkspaceManager();
            ws.SyncPages(new List<MonitorSpec> { Mons() }, Specs(1, 2, 3), 0);
            DropTarget dt = ws.ResolveDropTarget(1, 975, 400);
            bool committed = ws.CommitDrop(1, dt);
            C("P19.1 полная страница + край: НОВАЯ страница, окно уехало, фокус ей",
                dt.Action == DropAction.PageNewAfter && committed &&
                ws.StripDump("M") == "p0[2:496:A-;3:496:A-]|p1[1:496:A-]|act=1|axis=992");

            var ws2 = new WorkspaceManager();
            ws2.SyncPages(new List<MonitorSpec> { Mons() }, Specs(1, 2, 3), 0);
            DropTarget dt2 = ws2.ResolveDropTarget(1, 950, 400);
            C("P19.2 зона = 40px: 950 от края — хит-тест (свап), не «новая страница»",
                dt2.Action == DropAction.PageSwap && dt2.TargetWindowId == 3);

            var ws3 = new WorkspaceManager();
            ws3.SyncPages(new List<MonitorSpec> { Mons() }, Specs(1, 2, 3, 4, 5), 0);
            ws3.SwitchPage("M", -1);
            DropTarget dt3 = ws3.ResolveDropTarget(1, 975, 400);
            C("P19.3 край с живым соседом: ВСТАВКА в край соседней страницы",
                dt3.Action == DropAction.PageInsertBefore && dt3.TargetPageIndex == 1 && dt3.TargetWindowId == 4);

            var ws4 = new WorkspaceManager();
            ws4.SyncPages(new List<MonitorSpec> { Mons() }, Specs(1, 2, 3), 0);
            DropTarget dt4 = ws4.ResolveDropTarget(1, 35, 400);
            C("P19.4 левый край: НОВАЯ страница ПЕРЕД активной (towardStart)",
                dt4.Action == DropAction.PageNewBefore && dt4.TargetPageIndex == 0);

            var vmon = new MonitorSpec("V", new RectI(0, 0, 800, 1000), new RectI(0, 0, 800, 1000));
            var ws5 = new WorkspaceManager();
            ws5.SyncPages(new List<MonitorSpec> { vmon }, new List<WindowSpec> {
                Spec(1, "V", WindowState.Normal), Spec(2, "V", WindowState.Normal) }, 0);
            DropTarget dt5 = ws5.ResolveDropTarget(1, 400, 985);
            bool committed5 = ws5.CommitDrop(1, dt5);
            C("P19.5 вертикальная: нижний край — своя страница (ось Y)",
                dt5.Action == DropAction.PageNewAfter && committed5 &&
                ws5.StripDump("V") == "p0[2:496:A-]|p1[1:496:A-]|act=1|axis=992");
        }

        {
            var wsP21 = new WorkspaceManager();
            wsP21.SyncPages(new List<MonitorSpec> { Mons() }, Specs(1, 2, 3, 4, 5), 0);
            int actP21, totalP21;
            bool okP21 = wsP21.TryGetRibbonPageStats("M", out actP21, out totalP21);
            wsP21.SwitchPage("M", -1);
            int act2P21, total2P21;
            wsP21.TryGetRibbonPageStats("M", out act2P21, out total2P21);
            int actX, totalX;
            C("P21.1 статистика страниц: активная 2/2 → 1/2; пустой монитор — нет",
                okP21 && actP21 == 2 && totalP21 == 2 && act2P21 == 1 && total2P21 == 2 &&
                !wsP21.TryGetRibbonPageStats("X", out actX, out totalX));

            var wsP21b = new WorkspaceManager();
            wsP21b.SyncPages(new List<MonitorSpec> { Mons() }, Specs(1, 2, 3, 4, 5, 6), 0);
            var specsBlind = new List<WindowSpec> {
                Spec(1, "M", WindowState.Normal), Spec(2, "M", WindowState.Normal), Spec(3, "M", WindowState.Normal),
                Spec(4, "M", WindowState.Minimized), Spec(5, "M", WindowState.Minimized), Spec(6, "M", WindowState.Minimized) };
            wsP21b.SyncPages(new List<MonitorSpec> { Mons() }, specsBlind, 0);
            List<WorkspaceManager.PageCellInfo> pager = wsP21b.GetRibbonPager("M");
            bool pagerOk = pager.Count == 2 && pager[0].ActiveWindows == 3 && !pager[0].Blind &&
                pager[1].ActiveWindows == 0 && pager[1].Blind && pager[1].TotalWindows == 3;
            bool blindRefused = !wsP21b.SetPageActiveByIndex("M", 1);
            int actBefore; int totalBefore;
            wsP21b.TryGetRibbonPageStats("M", out actBefore, out totalBefore);
            bool jumpOk = wsP21b.SetPageActiveByIndex("M", 0);
            wsP21b.TryGetRibbonPageStats("M", out actX, out totalX);
            C("P21.2 пейджер: ячейки/ослепшие; клик: слепая отказ, живая — прыжок",
                pagerOk && blindRefused && jumpOk && actBefore == 2 && actX == 1);
        }

        Console.WriteLine("PASS=" + p + " FAIL=" + f);
        return f == 0 ? 0 : 1;
    }
}
