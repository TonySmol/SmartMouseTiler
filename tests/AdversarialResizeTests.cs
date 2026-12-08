using System;
using System.Collections.Generic;
using System.Reflection;
using SmartMouseTiler;

public static class CoreReview
{
    static int passed, failed;
    static RectI area = RectI.FromXYWH(-1600, -900, 1400, 1000);
    const int gap = 6;
    static void Assert(bool condition, string message) { if (!condition) throw new Exception(message); }
    static void Equal(RectI a, RectI b, string message) { Assert(a.ApproxEquals(b, 0), message + " expected=" + a + " actual=" + b); }
    static void Test(string name, Action action) { try { action(); passed++; Console.WriteLine("PASS " + name); } catch (Exception e) { failed++; Console.WriteLine("FAIL " + name + ": " + e.Message); } }
    static BspTree Grid(bool rows, bool asym)
    {
        BspTree t = new BspTree();
        Assert(t.TryInsert(1, asym ? 800 : 140, 100, 0, area, gap), "insert 1");
        Assert(t.TryInsertAtTarget(2, 140, 100, 1, SplitOrientation.Vertical, false, area, gap), "insert 2");
        Assert(t.TryInsertAtTarget(3, 140, 100, 1, SplitOrientation.Horizontal, false, area, gap), "insert 3");
        Assert(t.TryInsertAtTarget(4, 140, 100, 2, SplitOrientation.Horizontal, false, area, gap), "insert 4");
        if (rows)
        {
            BspNode r = t.Root, a = r.First, b = r.Second;
            BspNode aa = a.First, ab = a.Second, ba = b.First, bb = b.Second;
            r.Orientation = SplitOrientation.Horizontal;
            a.Orientation = b.Orientation = SplitOrientation.Vertical;
            a.First = aa; a.Second = ba; aa.Parent = a; ba.Parent = a;
            b.First = ab; b.Second = bb; ab.Parent = b; bb.Parent = b;
        }
        return t;
    }
    static void Valid(Dictionary<long, RectI> layout, RectI bounds, int expected)
    {
        Assert(layout.Count == expected, "assignment count " + layout.Count + " expected " + expected);
        foreach (KeyValuePair<long, RectI> a in layout)
        {
            Assert(bounds.ContainsRect(a.Value), "outside monitor " + a.Key + " " + a.Value);
            Assert(a.Value.Width >= 140 && a.Value.Height >= 100, "undersized " + a.Key);
            foreach (KeyValuePair<long, RectI> b in layout) if (a.Key < b.Key) Assert(!a.Value.Intersects(b.Value), "overlap " + a.Key + "/" + b.Key);
        }
    }
    static Dictionary<long, RectI> Map(List<WindowPlacement> p)
    { Dictionary<long, RectI> d = new Dictionary<long, RectI>(); foreach (WindowPlacement w in p) d.Add(w.Id, w.Bounds); return d; }
    static void Edge(long id, bool rows, string edge)
    {
        BspTree t = Grid(rows, false);
        Dictionary<long, RectI> old = t.ComputeLayout(area, gap);
        RectI requested = old[id];
        if (edge == "right") requested.Right += 80;
        if (edge == "left") requested.Left -= 80;
        if (edge == "bottom") requested.Bottom += 60;
        if (edge == "top") requested.Top -= 60;
        Assert(t.ApplyEdgeResize(id, old[id], requested, area, gap), "resize not accepted");
        Dictionary<long, RectI> now = t.ComputeLayout(area, gap);
        Equal(requested, now[id], "requested edge not honored");
        long[] stable = (edge == "left" || edge == "right") ? (id <= 2 ? new long[] {3,4} : new long[] {1,2}) : ((id == 1 || id == 3) ? new long[] {2,4} : new long[] {1,3});
        foreach (long other in stable) Equal(old[other], now[other], "unaffected " + other + " changed");
        Valid(now, area, 4);
    }
    static WorkspaceManager Manager(int count, out List<WindowSpec> windows, out List<MonitorSpec> monitors)
    {
        WorkspaceManager m = new WorkspaceManager(); m.OuterGap = 0; m.InnerGap = gap; m.ReflowOnMinimize = true;
        monitors = new List<MonitorSpec> { new MonitorSpec("M", area, area) };
        windows = new List<WindowSpec>();
        for (int i=1; i<=count; i++) windows.Add(new WindowSpec(i, "M", 140, 100, area, WindowState.Normal, i));
        m.SyncTiling(monitors, windows, 0);
        Dictionary<string, BspTree> trees = (Dictionary<string, BspTree>)typeof(WorkspaceManager).GetField("trees", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(m);
        BspTree desired = Grid(false, false);
        if (count == 5)
        {
            BspNode grid = desired.Root;
            BspNode extra = BspNode.CreateLeaf(5, 140, 100, 5);
            BspNode root = BspNode.CreateSplit(SplitOrientation.Vertical, .7, grid, extra);
            typeof(BspTree).GetField("root", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(desired, root);
        }
        if (count == 6)
        {
            BspNode grid = desired.Root;
            BspNode extra = BspNode.CreateSplit(SplitOrientation.Vertical, .5, BspNode.CreateLeaf(5,140,100,5), BspNode.CreateLeaf(6,140,100,6));
            BspNode root = BspNode.CreateSplit(SplitOrientation.Horizontal, .65, grid, extra);
            typeof(BspTree).GetField("root", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(desired, root);
        }
        trees["M"].CopyFrom(desired);
        m.SyncTiling(monitors, windows, 0);
        return m;
    }
    static void Projected(int count, bool restoreOnly)
    {
        List<WindowSpec> windows; List<MonitorSpec> monitors;
        WorkspaceManager m = Manager(count, out windows, out monitors);
        Dictionary<long, RectI> full = Map(m.ComputeAllCurrentTilingPlacements());
        WindowSpec minimized = windows[count-1]; minimized.State = WindowState.Minimized; windows[count-1] = minimized;
        Dictionary<long, RectI> before = Map(m.SyncTiling(monitors, windows, 0).Placements);
        Valid(before, area, count-1);
        Assert(!before.ContainsKey(count), "minimized window placed");
        if (restoreOnly)
        {
            minimized.State = WindowState.Normal; windows[count-1] = minimized;
            Dictionary<long, RectI> restored = Map(m.SyncTiling(monitors, windows, 0).Placements);
            foreach (long id in full.Keys) Equal(full[id], restored[id], "restore slot " + id);
            return;
        }
        RectI request = before[1]; request.Right += 80;
        List<WindowPlacement> update;
        Assert(m.HandleLiveEdgeResize(1, before[1], request, out update), "projected resize rejected");
        Dictionary<long, RectI> after = Map(update);
        Console.WriteLine("  projected-" + count + " selected before=" + before[1] + " request=" + request + " actual=" + after[1]);
        foreach (long id in before.Keys) Console.WriteLine("  projected-" + count + " id=" + id + " before=" + before[id] + " after=" + after[id]);
        Valid(after, area, count-1);
        Equal(request, after[1], "projection lost selected resize");
        Equal(before[3], after[3], "unaffected bottom-left changed");
        Equal(before[4], after[4], "unaffected bottom-right changed");
        if (count == 6) Equal(before[5], after[5], "unaffected fifth changed");
        Dictionary<long, RectI> sync = Map(m.SyncTiling(monitors, windows, 0).Placements);
        foreach (long id in after.Keys) Equal(after[id], sync[id], "sync oscillation " + id);
    }
    public static int Main()
    {
        Test("columns-right-top-left", delegate { Edge(1,false,"right"); });
        Test("columns-left-top-right-opposite", delegate { Edge(2,false,"left"); });
        Test("columns-right-bottom-left", delegate { Edge(3,false,"right"); });
        Test("columns-left-bottom-right-opposite", delegate { Edge(4,false,"left"); });
        Test("rows-bottom-top-left", delegate { Edge(1,true,"bottom"); });
        Test("rows-top-bottom-left-opposite", delegate { Edge(3,true,"top"); });
        Test("rows-bottom-top-right", delegate { Edge(2,true,"bottom"); });
        Test("rows-top-bottom-right-opposite", delegate { Edge(4,true,"top"); });
        Test("repeated-width-then-height-negative-origin", delegate {
            BspTree t=Grid(false,false); Dictionary<long,RectI> d=t.ComputeLayout(area,gap);
            RectI r=d[1]; r.Right+=80; Assert(t.ApplyEdgeResize(1,d[1],r,area,gap),"width rejected"); d=t.ComputeLayout(area,gap); Equal(r,d[1],"width");
            r=d[1]; r.Bottom+=60; Assert(t.ApplyEdgeResize(1,d[1],r,area,gap),"height rejected"); d=t.ComputeLayout(area,gap); Equal(r,d[1],"height");
            r=d[1]; r.Right-=30; Assert(t.ApplyEdgeResize(1,d[1],r,area,gap),"second width rejected"); d=t.ComputeLayout(area,gap); Equal(r,d[1],"second width"); Valid(d,area,4);
        });
        Test("asymmetric-minimum-unaffected-row", delegate {
            BspTree t=Grid(false,true); Dictionary<long,RectI> old=t.ComputeLayout(area,gap); RectI r=old[1]; r.Right+=80;
            Assert(t.ApplyEdgeResize(1,old[1],r,area,gap),"resize rejected"); Dictionary<long,RectI> now=t.ComputeLayout(area,gap);
            Console.WriteLine("  asymmetric selected before="+old[1]+" request="+r+" actual="+now[1]+" unaffected3="+old[3]+" -> "+now[3]);
            Valid(now,area,4); Equal(r,now[1],"selected request"); Equal(old[3],now[3],"unaffected bottom-left changed"); Equal(old[4],now[4],"unaffected bottom-right changed");
        });
        Test("asymmetric-height-unaffected-column", delegate {
            BspTree t=Grid(true,false); t.UpdateMinSize(1,140,600); Dictionary<long,RectI> old=t.ComputeLayout(area,gap); RectI r=old[1]; r.Bottom+=60;
            Assert(t.ApplyEdgeResize(1,old[1],r,area,gap),"resize rejected"); Dictionary<long,RectI> now=t.ComputeLayout(area,gap);
            Valid(now,area,4); Equal(r,now[1],"selected request"); Equal(old[2],now[2],"unaffected top-right changed"); Equal(old[4],now[4],"unaffected bottom-right changed");
        });
        Test("projected-minimized-slot-inside-rotated-quadrant", delegate {
            List<WindowSpec> windows; List<MonitorSpec> monitors; WorkspaceManager m=Manager(5,out windows,out monitors);
            Dictionary<string,BspTree> trees=(Dictionary<string,BspTree>)typeof(WorkspaceManager).GetField("trees",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(m);
            BspTree desired=Grid(false,false); Assert(desired.TryInsertAtTarget(5,140,100,1,SplitOrientation.Vertical,false,area,gap),"inner sibling insert"); trees["M"].CopyFrom(desired);
            m.SyncTiling(monitors,windows,0); WindowSpec mini=windows[4];mini.State=WindowState.Minimized;windows[4]=mini;
            Dictionary<long,RectI> old=Map(m.SyncTiling(monitors,windows,0).Placements); RectI r=old[1];r.Right+=80;List<WindowPlacement> updated;
            Assert(m.HandleLiveEdgeResize(1,old[1],r,out updated),"inner projection resize rejected"); Dictionary<long,RectI> now=Map(updated);Valid(now,area,4);Equal(r,now[1],"inner projection request");
            Equal(old[3],now[3],"inner projection unaffected3");Equal(old[4],now[4],"inner projection unaffected4");Assert(m.ContainsWindow(5),"lost minimized member");
            mini.State=WindowState.Normal;windows[4]=mini;Dictionary<long,RectI> restored=Map(m.SyncTiling(monitors,windows,0).Placements);Valid(restored,area,5);
        });
        Test("corner-width-height-request",delegate {
            BspTree t=Grid(false,false);Dictionary<long,RectI> old=t.ComputeLayout(area,gap);RectI r=old[1];r.Right+=80;r.Bottom+=60;
            Assert(t.ApplyEdgeResize(1,old[1],r,area,gap),"corner resize rejected");Dictionary<long,RectI> now=t.ComputeLayout(area,gap);Valid(now,area,4);Equal(r,now[1],"corner bounds");
        });
        Test("reflow-five-exact-restore",delegate {Projected(5,true);});
        Test("reflow-six-exact-restore",delegate {Projected(6,true);});
        Test("reflow-five-localized-resize",delegate {Projected(5,false);});
        Test("reflow-six-localized-resize",delegate {Projected(6,false);});

        Test("second-monitor-window-must-not-block-live-resize",delegate {
            WorkspaceManager m = new WorkspaceManager(); m.OuterGap = 0; m.InnerGap = gap; m.ReflowOnMinimize = true;
            RectI areaN = RectI.FromXYWH(-1600, 0, 800, 900);
            List<MonitorSpec> mons = new List<MonitorSpec> { new MonitorSpec("M", area, area), new MonitorSpec("N", areaN, areaN) };
            List<WindowSpec> wins = new List<WindowSpec>();
            for (int i=1;i<=4;i++) wins.Add(new WindowSpec(i, "M", 140, 100, area, WindowState.Normal, i));
            wins.Add(new WindowSpec(9, "N", 140, 100, areaN, WindowState.Normal, 9));
            wins.Add(new WindowSpec(5, "M", 140, 100, area, WindowState.Normal, 5));
            m.SyncTiling(mons,wins,0);
            Dictionary<string,BspTree> trees=(Dictionary<string,BspTree>)typeof(WorkspaceManager).GetField("trees",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(m);
            BspTree desired=Grid(false,false);
            Assert(desired.TryInsertAtTarget(5,140,100,1,SplitOrientation.Vertical,false,area,gap),"parked slot insert");
            trees["M"].CopyFrom(desired);
            for (int i=0;i<wins.Count;i++) if (wins[i].Id==5) { WindowSpec w=wins[i]; w.State=WindowState.Minimized; wins[i]=w; }
            Dictionary<long,RectI> old=Map(m.SyncTiling(mons,wins,0).Placements);
            Assert(old.ContainsKey(9),"second monitor window missing");
            RectI r=old[1]; r.Right+=80;
            List<WindowPlacement> updated;
            Assert(m.HandleLiveEdgeResize(1,old[1],r,out updated),"live resize blocked by second monitor window");
            Dictionary<long,RectI> now=Map(updated);
            Valid(now,area,4);
            Equal(r,now[1],"cross-monitor request lost");
            Equal(old[3],now[3],"cross-monitor unaffected3"); Equal(old[4],now[4],"cross-monitor unaffected4");
            Assert(m.ContainsWindow(5),"lost parked member");
            Equal(old[9],Map(m.SyncTiling(mons,wins,0).Placements)[9],"second monitor disturbed");
        });

        Test("live-split-cache-matches-uncached-ticks",delegate {
            List<MonitorSpec> mons=new List<MonitorSpec>{new MonitorSpec("M",area,area)};
            Func<WorkspaceManager> build=delegate {
                WorkspaceManager m=new WorkspaceManager(); m.OuterGap=0; m.InnerGap=gap; m.ReflowOnMinimize=true;
                List<WindowSpec> wins=new List<WindowSpec>();
                for(int i=1;i<=5;i++) wins.Add(new WindowSpec(i,"M",140,100,area,WindowState.Normal,i));
                m.SyncTiling(mons,wins,0);
                Dictionary<string,BspTree> trees=(Dictionary<string,BspTree>)typeof(WorkspaceManager).GetField("trees",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(m);
                BspTree desired=Grid(false,false);
                Assert(desired.TryInsertAtTarget(5,140,100,1,SplitOrientation.Vertical,false,area,gap),"cache parked insert");
                trees["M"].CopyFrom(desired);
                for(int i=0;i<wins.Count;i++) if(wins[i].Id==5){WindowSpec w=wins[i];w.State=WindowState.Minimized;wins[i]=w;}
                m.SyncTiling(mons,wins,0);
                return m;
            };
            WorkspaceManager cached=build(), uncached=build();
            List<WindowSpec> parkedSet=new List<WindowSpec>{
                new WindowSpec(1,"M",140,100,area,WindowState.Normal,1), new WindowSpec(2,"M",140,100,area,WindowState.Normal,2),
                new WindowSpec(3,"M",140,100,area,WindowState.Normal,3), new WindowSpec(4,"M",140,100,area,WindowState.Normal,4),
                new WindowSpec(5,"M",140,100,area,WindowState.Minimized,5)};
            Dictionary<long,RectI> start=Map(cached.SyncTiling(mons,parkedSet,0).Placements);
            Map(uncached.SyncTiling(mons,parkedSet,0).Placements);
            RectI pos=start[1];
            for(int step=0;step<3;step++)
            {
                RectI want=pos; want.Right+=80;
                List<WindowPlacement> a,b;
                bool okA=cached.HandleLiveEdgeResize(1,pos,want,out a);
                uncached.ClearLiveResizeCache();
                bool okB=uncached.HandleLiveEdgeResize(1,pos,want,out b);
                Assert(okA&&okB,"cached tick "+step+" rejected");
                Dictionary<long,RectI> mapA=Map(a),mapB=Map(b);
                Assert(mapA.Count==mapB.Count,"tick "+step+" placement count differs");
                foreach(long id in mapB.Keys) Equal(mapB[id],mapA[id],"tick "+step+" id="+id+" diverged");
                pos=want;
            }

            cached.RemoveWindow(5); uncached.RemoveWindow(5);
            Assert(cached.LayoutGeneration==uncached.LayoutGeneration,"generation diverged after removal");
            RectI afterMut=pos; afterMut.Right+=60;
            List<WindowPlacement> x,y;
            bool okX=cached.HandleLiveEdgeResize(1,pos,afterMut,out x);
            uncached.ClearLiveResizeCache();
            bool okY=uncached.HandleLiveEdgeResize(1,pos,afterMut,out y);
            Assert(okX&&okY,"post-mutation tick rejected");
            Dictionary<long,RectI> mapX=Map(x),mapY=Map(y);
            Assert(mapX.Count==mapY.Count,"post-mutation count differs");
            foreach(long id in mapY.Keys) Equal(mapY[id],mapX[id],"post-mutation id="+id+" diverged");
            Valid(mapX,area,4);

            RectI w3=mapX[3]; w3.Top-=50;
            List<WindowPlacement> z;
            Assert(cached.HandleLiveEdgeResize(3,mapX[3],w3,out z),"switching dragged window rejected");
            Valid(Map(z),area,4);

            Dictionary<long,RectI> settled=Map(cached.SyncTiling(mons,new List<WindowSpec>{
                new WindowSpec(1,"M",140,100,area,WindowState.Normal,1), new WindowSpec(2,"M",140,100,area,WindowState.Normal,2),
                new WindowSpec(3,"M",140,100,area,WindowState.Normal,3), new WindowSpec(4,"M",140,100,area,WindowState.Normal,4)},0).Placements);
            Dictionary<long,RectI> finalLayout=Map(z);
            foreach(long id in settled.Keys) Equal(settled[id],finalLayout.ContainsKey(id)?finalLayout[id]:settled[id],"sync oscillation id="+id);
        });
        Test("impossible-request-clamps-to-minima",delegate {
            BspTree t=Grid(false,false); Dictionary<long,RectI> old=t.ComputeLayout(area,gap); RectI r=old[1]; r.Right=area.Right+1000;
            Assert(t.ApplyEdgeResize(1,old[1],r,area,gap),"clamped resize rejected"); Dictionary<long,RectI> now=t.ComputeLayout(area,gap); Valid(now,area,4);
            Assert(now[2].Width==140,"minimum not honored"); Equal(old[3],now[3],"unaffected3"); Equal(old[4],now[4],"unaffected4");
        });
        Test("pure-move-is-not-resize",delegate {
            BspTree t=Grid(false,false); Dictionary<long,RectI> old=t.ComputeLayout(area,gap); RectI r=old[1]; r.Left+=80;r.Right+=80;
            Assert(!t.ApplyEdgeResize(1,old[1],r,area,gap),"pure move consumed"); Dictionary<long,RectI> now=t.ComputeLayout(area,gap); foreach(long id in old.Keys) Equal(old[id],now[id],"pure move changed layout");
        });
        Console.WriteLine("PASS="+passed+" FAIL="+failed); return failed==0 ? 0 : 1;
    }
}
