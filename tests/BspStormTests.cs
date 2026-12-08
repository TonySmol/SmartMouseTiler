

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using SmartMouseTiler;

static class BspStormTests
{
    static int pass = 0, fail = 0;

    static void C(string name, bool ok)
    {
        if (ok) pass++; else { fail++; Console.WriteLine("FAIL " + name); }
    }

    static bool Structural(BspTree tree)
    {

        var seqs = new HashSet<long>();
        var stack = new Stack<BspNode>();
        int leaves = 0;

        if (tree.Root == null) return tree.Count == 0;
        stack.Push(tree.Root);
        while (stack.Count > 0)
        {
            BspNode n = stack.Pop();
            if (n == null) return false;
            if (n.IsLeaf)
            {
                leaves++;
                if (n.WindowId == 0 || n.MinWidth < 1 || n.MinHeight < 1) { lastWhy = "leaf-fields " + n.WindowId; return false; }
                if (!seqs.Add(n.InsertionSeq)) { lastWhy = "seq-dup " + n.WindowId; return false; }
            }
            else
            {
                if (n.First == null || n.Second == null) { lastWhy = "half-split"; return false; }
                if (n.First.Parent != n || n.Second.Parent != n) { lastWhy = "parent " + n.WindowId; return false; }
                if (n.Ratio <= 0 || n.Ratio >= 1) { lastWhy = "ratio " + n.Ratio; return false; }
                stack.Push(n.First);
                stack.Push(n.Second);
            }
        }
        if (leaves != tree.Count) { lastWhy = "count " + leaves + "!=" + tree.Count; return false; }
        return true;
    }

    static string lastWhy = "";
    static bool Geometric(BspTree tree, RectI area, int gap)
    {
        Dictionary<long, RectI> layout = tree.ComputeLayout(area, gap);
        if (layout.Count != tree.Count) { lastWhy = "count " + layout.Count + "!=" + tree.Count; return false; }
        foreach (BspNode leaf in tree.GetAllLeaves())
        {
            RectI r;
            if (!layout.TryGetValue(leaf.WindowId, out r)) { lastWhy = "leaf " + leaf.WindowId + " no rect"; return false; }
            if (r.Width < leaf.MinWidth || r.Height < leaf.MinHeight) { lastWhy = "min " + leaf.WindowId + " r=" + r.Width + "x" + r.Height + " min=" + leaf.MinWidth + "x" + leaf.MinHeight; return false; }
            if (r.Width < 1 || r.Height < 1) { lastWhy = "zero " + leaf.WindowId; return false; }
            if (!area.ContainsRect(r)) { lastWhy = "outside " + leaf.WindowId + " r=" + r.Left + "," + r.Top + " " + r.Width + "x" + r.Height + " area=" + area.Left + "," + area.Top + " " + area.Width + "x" + area.Height; return false; }
        }

        var rects = layout.Values.ToList();
        for (int i = 0; i < rects.Count; i++)
            for (int j = i + 1; j < rects.Count; j++)
                if (rects[i].Intersects(rects[j])) return false;
        return true;
    }

    static string Snapshot(Dictionary<long, RectI> layout)
    {
        var sb = new StringBuilder();
        foreach (KeyValuePair<long, RectI> kv in layout.OrderBy(k => k.Key))
            sb.Append(kv.Key).Append('@').Append(kv.Value.Left).Append(',').Append(kv.Value.Top)
              .Append(',').Append(kv.Value.Width).Append(',').Append(kv.Value.Height).Append(';');
        return sb.ToString();
    }

    static int Main()
    {
        var rng = new Random(20261205);
        int opsDone = 0;
        bool allOk = true;
        string firstBad = "";
        for (int trial = 0; trial < 200 && allOk; trial++)
        {
            var area = RectI.FromXYWH(rng.Next(-2000, 1000), rng.Next(-1000, 500),
                600 + rng.Next(1800), 400 + rng.Next(1000));
            int gap = rng.Next(5) * 2;
            var tree = new BspTree();
            long nextId = 1;
            for (int op = 0; op < 80 && allOk; op++)
            {
                int kind = rng.Next(100);
                if (kind < 45)
                {

                    int w = 140 + rng.Next(500), h = 100 + rng.Next(400);
                    tree.TryInsert(nextId, w, h, 0, area, gap);
                    nextId++;
                }
                else if (kind < 70)
                {

                    var leaves = tree.GetAllLeaves();
                    if (leaves.Count > 0) tree.Remove(leaves[rng.Next(leaves.Count)].WindowId);
                }
                else if (kind < 80)
                {

                    var leaves = tree.GetAllLeaves();
                    if (leaves.Count > 1)
                    {
                        BspNode leaf = leaves[rng.Next(leaves.Count)];
                        RectI r;
                        tree.ComputeLayout(area, gap).TryGetValue(leaf.WindowId, out r);
                        if (!r.IsEmpty)
                        {
                            int delta = (rng.Next(60) + 10) * (rng.Next(2) == 0 ? -1 : 1);
                            RectI nudged = rng.Next(2) == 0
                                ? RectI.FromXYWH(r.Left + delta, r.Top, Math.Max(140, r.Width - delta), r.Height)
                                : RectI.FromXYWH(r.Left, r.Top + delta, r.Width, Math.Max(100, r.Height - delta));
                            tree.ApplyEdgeResize(leaf.WindowId, r, nudged, area, gap);
                            tree.ApplyEdgeResize(leaf.WindowId, nudged, r, area, gap);
                        }
                    }
                }
                else if (kind < 88)
                {

                    var leaves = tree.GetAllLeaves();
                    if (leaves.Count > 1)
                    {
                        BspNode a = leaves[rng.Next(leaves.Count)];
                        BspNode b = leaves[rng.Next(leaves.Count)];
                        if (a.WindowId != b.WindowId) tree.SwapLeaves(a.WindowId, b.WindowId);
                    }
                }
                else if (kind < 94)
                {

                    area = RectI.FromXYWH(area.Left, area.Top,
                        Math.Max(300, area.Width - rng.Next(200)), Math.Max(220, area.Height - rng.Next(150)));
                    tree.EnforceBudget(area, gap);
                }
                else
                {

                    BspTree clone = tree.Clone();
                    if (!Snapshot(clone.ComputeLayout(area, gap)).Equals(Snapshot(tree.ComputeLayout(area, gap))))
                    { allOk = false; firstBad = "trial=" + trial + " op=" + op + " clone layout mismatch"; break; }
                    tree.CopyFrom(clone);
                }

                tree.EnforceBudget(area, gap);

                if (!Structural(tree)) { allOk = false; firstBad = "trial=" + trial + " op=" + op + " structural: " + lastWhy; break; }
                if (!Geometric(tree, area, gap)) { allOk = false; firstBad = "trial=" + trial + " op=" + op + " geometric: " + lastWhy; break; }
                Dictionary<long, RectI> l1 = tree.ComputeLayout(area, gap);
                string s1 = Snapshot(l1);
                if (!s1.Equals(Snapshot(tree.ComputeLayout(area, gap))))
                { allOk = false; firstBad = "trial=" + trial + " op=" + op + " determinism"; break; }
                opsDone++;
            }
        }
        C("S1 структура: родители/листья/seq уникальны после КАЖДОЙ операции", allOk && firstBad.Length == 0);
        C("S2-S3 геометрия: счёт, минимумы, вложенность, НЕпересечение", allOk && firstBad.Length == 0);
        C("S4 детерминизм ComputeLayout", allOk && firstBad.Length == 0);
        C("S5 клон/копия — идентичная раскладка (undo-контур)", allOk && firstBad.Length == 0);
        C("шторм объёмен: > 10000 операций выдержано", opsDone > 10000);
        if (!allOk) Console.WriteLine("первый провал: " + firstBad);
        Console.WriteLine("PASS=" + pass + " FAIL=" + fail);
        return fail == 0 ? 0 : 1;
    }
}
