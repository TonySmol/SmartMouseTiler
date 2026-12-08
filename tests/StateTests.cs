using System;
using System.Collections.Generic;
using SmartMouseTiler;
class StateTests {
 static int pass,fail;
 static void Check(string n,bool ok){Console.WriteLine((ok?"ok ":"FAIL ")+n);if(ok)pass++;else fail++;}
 static RectI Bounds(List<WindowPlacement> p,long id){foreach(var v in p)if(v.Id==id)return v.Bounds;return new RectI();}
 static void MainCase(){
 var a=new RectI(-1920,-100,0,940);var m=new List<MonitorSpec>{new MonitorSpec("M",a,a)};var w=new List<WindowSpec>();for(int i=1;i<=3;i++)w.Add(new WindowSpec(i,"M",200,150,a,WindowState.Normal,10+i));
 var ws=new WorkspaceManager();var b=ws.SyncTiling(m,w,1);var orig=Bounds(b.Placements,2);
 var immediate=new List<WindowSpec>(w);var reused=immediate[1];reused.ProcessId=1234;reused.State=WindowState.Minimized;immediate[1]=reused;ws.SyncTiling(m,immediate,1);Check("TC-12 PID reuse on first refresh",!ws.ContainsWindow(2));ws=new WorkspaceManager();b=ws.SyncTiling(m,w,1);
 foreach(WindowState state in new[]{WindowState.Minimized,WindowState.Maximized,WindowState.Hung,WindowState.Cloaked}){var p=new List<WindowSpec>(w);var t=p[1];t.State=state;p[1]=t;var r=ws.SyncTiling(m,p,1);RectI tile;Check("TC-10/13/14 park "+state,r.Placements.Count==2&&Bounds(r.Placements,1).Equals(Bounds(b.Placements,1))&&ws.TryGetTileBounds(2,out tile)&&tile.Equals(orig));Check("TC-10 return "+state,Bounds(ws.SyncTiling(m,w,1).Placements,2).Equals(orig));}
 var changed=new List<WindowSpec>(w);var ch=changed[1];ch.ProcessId=999;ch.State=WindowState.Minimized;changed[1]=ch;ws.SyncTiling(m,changed,1);Check("TC-12 PID replacement discards old leaf",!ws.ContainsWindow(2));
 ws=new WorkspaceManager();b=ws.SyncTiling(m,w,1);ws.ReflowOnMinimize=true;var min=new List<WindowSpec>(w);ch=min[1];ch.State=WindowState.Minimized;min[1]=ch;var reflow=ws.SyncTiling(m,min,1);Check("TC-16 reflow keeps only visible placements and preserves parked identity",reflow.Placements.Count==2&&!reflow.Placements.Exists(delegate(WindowPlacement x){return x.Id==2;})&&ws.ContainsWindow(2));Check("TC-16 return restores exact slot",Bounds(ws.SyncTiling(m,w,1).Placements,2).Equals(Bounds(b.Placements,2)));
 ws.SyncTiling(m,new List<WindowSpec>{w[0],w[2]},1);Check("TC-11 closed leaf removed",!ws.ContainsWindow(2));
 }
 static int Main(){MainCase();Console.WriteLine("PASS="+pass+" FAIL="+fail);return fail==0?0:1;}
}
