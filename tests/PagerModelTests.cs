using System;
using System.Collections.Generic;
using SmartMouseTiler;

class PagerModelTests
{
    static int pass, fail;
    static void Check(string name, bool ok, string detail)
    {
        Console.WriteLine((ok ? "ok   " : "FAIL ") + name + (ok ? "" : "  :: " + detail));
        if (ok) pass++; else fail++;
    }
    static string Describe(List<PageWindowSpec> w)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var c in w)
        {
            if (c.IsEllipsis) sb.Append(c.EllipsisLeft ? "<.." : "..>").Append(c.PageIndex).Append(' ');
            else sb.Append('[').Append(c.PageIndex).Append(']').Append(' ');
        }
        return sb.ToString();
    }
    static bool NoAdjacentEllipses(List<PageWindowSpec> w)
    {
        for (int i = 1; i < w.Count; i++)
            if (w[i].IsEllipsis && w[i - 1].IsEllipsis) return false;
        return true;
    }
    static bool SlotsBounded(List<PageWindowSpec> w, int slots)
    {
        return w.Count <= slots;
    }
    static bool ActiveVisible(List<PageWindowSpec> w, int active)
    {
        foreach (var c in w)
            if (!c.IsEllipsis && c.PageIndex == active) return true;
        return false;
    }

    static int Main()
    {
        {
            var w = PagerModel.Compute(0, 0, 10);
            Check("PM1 пустая лента — ни одной ячейки", w.Count == 0, Describe(w));
        }
        {
            var w = PagerModel.Compute(5, 0, 10);
            Check("PM2 5 страниц, 10 слотов — все чипы без «...»", w.Count == 5 && NoAdjacentEllipses(w), Describe(w));
        }
        {
            var w = PagerModel.Compute(3, 1, 3);
            Check("PM3 влезает ровно — поровну, без «...»", w.Count == 3, Describe(w));
        }
        {
            var w = PagerModel.Compute(12, 0, 5);
            Check("PM4 12 стр, окно 0: [0..3] + «...» — правый эллипсис указывает на 4",
                w.Count == 5 && w[4].IsEllipsis && !w[4].EllipsisLeft && w[4].PageIndex == 4 && !w[0].IsEllipsis, Describe(w));
        }
        {
            var w = PagerModel.Compute(12, 8, 5);
            Check("PM5 окно 8: «...» слева указывает на 7, [8..11] видны целиком",
                w.Count == 5 && w[0].IsEllipsis && w[0].EllipsisLeft && w[0].PageIndex == 7 && !w[4].IsEllipsis && w[4].PageIndex == 11, Describe(w));
        }
        {
            var w = PagerModel.Compute(12, 4, 5);
            Check("PM6 окно 4: <..3 [4][5][6] ..>7 — оба эллипсиса, активная видима",
                w.Count == 5 && w[0].IsEllipsis && w[0].PageIndex == 3 && w[1].PageIndex == 4 && w[3].PageIndex == 6 && w[4].IsEllipsis && w[4].PageIndex == 7, Describe(w));
        }
        {
            var w = PagerModel.Compute(12, 8, 4);
            Check("PM7 окно 8, 4 слота: «...» слева, [8..10] видны, правого «...» нет",
                w[0].IsEllipsis && w[0].EllipsisLeft && w[0].PageIndex == 7 && w[3].PageIndex == 10 && w.Count == 4, Describe(w));
        }
        {
            var w = PagerModel.Compute(7, 3, 6);
            Check("PM8 7 стр, 6 слотов: активная 3 видима, ровно один эллипсис (или ни одного)",
                ActiveVisible(w, 3) && NoAdjacentEllipses(w), Describe(w));
        }
        {
            var w = PagerModel.Compute(9, 4, 6);
            bool midVisible = false;
            foreach (var c in w) if (!c.IsEllipsis && c.PageIndex == 4) midVisible = true;
            Check("PM9 9 стр / 6 слотов, окно 4: хвост 5 влезает — <..3 [4..8], правого «...» нет",
                midVisible && w.Count == 6 && w[0].IsEllipsis && w[0].PageIndex == 3 && !w[5].IsEllipsis && w[5].PageIndex == 8, Describe(w));
        }
        {
            var w = PagerModel.Compute(12, 0, 5);
            Check("PM10 слоты не превышены", SlotsBounded(w, 5), Describe(w));
        }
        {
            var w = PagerModel.Compute(2, 1, 1);
            Check("PM11 slots=1, окно 1: единственный слот — «...» на страницу 1", w.Count == 1 && w[0].IsEllipsis && w[0].PageIndex == 1, Describe(w));
        }
        {
            var w = PagerModel.Compute(12, 5, 1);
            Check("PM12 slots=1, окно 5: единственный слот — «...» на страницу 5", w.Count == 1 && w[0].IsEllipsis && w[0].PageIndex == 5, Describe(w));
        }

        Console.WriteLine("PASS=" + pass + " FAIL=" + fail);
        return fail == 0 ? 0 : 1;
    }
}
