using System;
using System.Collections.Generic;
using SmartMouseTiler;

internal static class BaselineTests
{
    static int pass,fail;
    static void Check(string name,bool ok){Console.WriteLine((ok?"ok ":"FAIL ")+name);if(ok)pass++;else fail++;}
    static Dictionary<long,RectI> Map(List<WindowPlacement> ps){Dictionary<long,RectI>d=new Dictionary<long,RectI>();foreach(WindowPlacement p in ps)d.Add(p.Id,p.Bounds);return d;}
    static bool Equal(Dictionary<long,RectI>a,Dictionary<long,RectI>b){if(a.Count!=b.Count)return false;foreach(KeyValuePair<long,RectI>v in a)if(!b.ContainsKey(v.Key)||!v.Value.Equals(b[v.Key]))return false;return true;}
    static bool Valid(Dictionary<long,RectI> p,RectI area){List<RectI>rs=new List<RectI>(p.Values);for(int i=0;i<rs.Count;i++){if(!area.ContainsRect(rs[i])||rs[i].Width<140||rs[i].Height<100)return false;for(int j=0;j<i;j++)if(rs[i].Intersects(rs[j]))return false;}return true;}
    public static int Main()
    {
        RectI area=new RectI(0,0,1920,1040);BspTree four=new BspTree();for(int i=1;i<=4;i++)four.TryInsert(i,140,100,0,area,6);
        Check("TC-01 complete contained nonoverlap",four.Count==4&&Valid(four.ComputeLayout(area,6),area));
        BspTree many=new BspTree();for(int i=1;i<=60;i++)many.TryInsert(i,140,100,0,area,6);
        Check("TC-02 many-window budget",many.ComputeLayout(area,6).Count==many.Count&&Valid(many.ComputeLayout(area,6),area));
        RectI small=new RectI(0,0,250,180);List<long>evicted=four.EnforceBudget(small,6);Check("TC-03 shrink evicts",evicted.Count>0&&four.ComputeLayout(small,6).Count==four.Count&&Valid(four.ComputeLayout(small,6),small));
        List<MonitorSpec>ms=new List<MonitorSpec>{new MonitorSpec("M",area,area)};List<WindowSpec>ws=new List<WindowSpec>();for(int i=11;i<=13;i++)ws.Add(new WindowSpec(i,"M",140,100,new RectI(10,20,510,420)));
        WorkspaceManager manager=new WorkspaceManager();Dictionary<long,RectI>original=Map(manager.SyncTiling(ms,ws,11).Placements);
        List<WindowSpec>parked=new List<WindowSpec>(ws);
        System.Reflection.FieldInfo state=typeof(WindowSpec).GetField("State");
        if(state==null)parked.RemoveAt(1);else{object boxed=parked[1];state.SetValue(boxed,Enum.Parse(state.FieldType,"Minimized"));parked[1]=(WindowSpec)boxed;}
        Dictionary<long,RectI>during=Map(manager.SyncTiling(ms,parked,11).Placements);bool unchanged=during.Count==2;foreach(KeyValuePair<long,RectI>p in during)unchanged &= p.Value.Equals(original[p.Key]);
        Check("TC-04 F-01 minimized slot and exact return",unchanged&&Equal(original,Map(manager.SyncTiling(ms,ws,11).Placements)));
        Dictionary<long,RectI>cascade=Map(manager.ComputeCascade(ms,ws));List<WindowSpec>reverse=new List<WindowSpec>(ws);reverse.Reverse();Check("TC-05 F-03 cascade independent of Z-order",Equal(cascade,Map(manager.ComputeCascade(ms,reverse))));
        BspTree one=new BspTree();Check("TC-06 singleton/impossible minimum",one.TryInsert(1,140,100,0,area,6)&&one.ComputeLayout(area,6)[1].Equals(area)&&!one.TryInsert(2,3000,200,0,area,6));
        Check("TC-07 off-monitor drop rejected",manager.ComputeDropTarget(11,-100,-100).Action==DropAction.None);
        ModeController modes=new ModeController();modes.RecordOriginalBoundsOnce(11,area);modes.RecordOriginalBoundsOnce(11,small);RectI saved;Check("TC-08 original bounds captured once",modes.TryGetOriginalBounds(11,out saved)&&saved.Equals(area)&&modes.BuildRestorePlan(new HashSet<long>{11}).Count==1);
        Dictionary<long,RectI>first=Map(manager.SyncTiling(ms,ws,11).Placements);bool stable=Equal(first,Map(manager.SyncTiling(ms,ws,11).Placements));RectI target=first[12];DropTarget dt=manager.ComputeDropTarget(11,(target.Left+target.Right)/2,(target.Top+target.Bottom)/2);bool applied=manager.ApplyDrop(11,dt);Dictionary<long,RectI>after=Map(manager.ComputeAllCurrentTilingPlacements());
        Check("TC-09 idempotency and preview matches commit",stable&&applied&&dt.PreviewRect.ApproxEquals(after[11],1));
        Console.WriteLine("PASS="+pass+" FAIL="+fail);return fail==0?0:1;
    }
}
