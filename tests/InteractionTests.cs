using System;
using SmartMouseTiler;
class InteractionTests {
 static int p,f;static void C(string n,bool b){Console.WriteLine((b?"ok ":"FAIL ")+n);if(b)p++;else f++;}
 static int Main(){var r=new RectI(0,0,1000,800);var ws=new WorkspaceManager();var mon=new System.Collections.Generic.List<MonitorSpec>{new MonitorSpec("M",r,r)};var wins=new System.Collections.Generic.List<WindowSpec>();for(int i=1;i<=4;i++)wins.Add(new WindowSpec(i,"M",140,100,r));ws.SyncTiling(mon,wins,1);C("TC-27 left edge has no left neighbor",ws.FindNeighbor(1,TileDirection.Left)==0);C("TC-27 right/up/down determined by geometry",ws.FindNeighbor(1,TileDirection.Right)!=0&&ws.FindNeighbor(1,TileDirection.Down)==0&&ws.FindNeighbor(1,TileDirection.Up)==0);C("TC-28 excludes exe case insensitive",ExclusionRules.Matches("FOO.EXE;bar.exe","foo.exe",false));C("TC-28 title contains token",ExclusionRules.Matches("Private;password","My PRIVATE document",true));C("TC-28 exact class, no partial match",!ExclusionRules.Matches("Foo","FooBar",false));C("TC-28 append does not duplicate",ExclusionRules.Add("foo.exe","FOO.exe")=="foo.exe");Console.WriteLine("PASS="+p+" FAIL="+f);return f==0?0:1;}
}
