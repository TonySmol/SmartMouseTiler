using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Reflection;
using System.Runtime.Serialization;
using System.IO;
using System.Windows.Forms;
using SmartMouseTiler;
class NativeTests {
 static int p,f;
 static BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
 static void C(string n,bool ok){Console.WriteLine((ok?"ok ":"FAIL ")+n);if(ok)p++;else f++;}
 static void C(string n,bool ok,string d){Console.WriteLine((ok?"ok ":"FAIL ")+n+(ok?"":" :: "+d));if(ok)p++;else f++;}
 static void Set(object e,string n,object v){e.GetType().GetField(n,flags).SetValue(e,v);}
 static void SetR(object e,string n,object v){var f=e.GetType().GetField(n,flags|BindingFlags.GetField|BindingFlags.SetField);f.SetValue(e,v);}
 static T Get<T>(object e,string n){return (T)e.GetType().GetField(n,flags).GetValue(e);}
 static object Call(object e,string n,params object[] args){
  var ms=e.GetType().GetMethods(flags);
  foreach(var m in ms)if(m.Name==n&&m.GetParameters().Length==args.Length)return m.Invoke(e,args);
  return e.GetType().GetMethod(n,flags).Invoke(e,args);
 }
 static long ClockMsValue(){return (long)(System.Diagnostics.Stopwatch.GetTimestamp()*1000.0/System.Diagnostics.Stopwatch.Frequency);}
 static void Metadata(SmartTilerEngine e,long id,string cls,string exe){
  Type t=typeof(SmartTilerEngine).GetNestedType("WindowMetadata",BindingFlags.NonPublic);
  object m=Activator.CreateInstance(t);
  t.GetField("Pid").SetValue(m,(uint)(100+id));t.GetField("ClassName").SetValue(m,cls);t.GetField("Exe").SetValue(m,exe);t.GetField("Refresh").SetValue(m,long.MaxValue);
  Get<System.Collections.IDictionary>(e,"metadataCache")[id]=m;
 }
 static SmartTilerEngine New(){var e=(SmartTilerEngine)FormatterServices.GetUninitializedObject(typeof(SmartTilerEngine));foreach(var field in typeof(SmartTilerEngine).GetFields(flags)){if(field.FieldType.IsGenericType && !field.FieldType.IsInterface)field.SetValue(e,Activator.CreateInstance(field.FieldType));}Set(e,"modeController",new ModeController());Set(e,"workspace",new WorkspaceManager());Set(e,"settings",new Settings());Set(e,"sessionDurable",true);Set(e,"isInitialized",true);Set(e,"windowProcessIds",new Dictionary<long,uint>{{1,101},{2,102},{3,103}});Set(e,"liveResendAfterMs",(long)600);return e;}
 static int Main(){
 var plan=new List<WindowPlacement>();for(int i=1;i<=3;i++)plan.Add(new WindowPlacement(i,"M",RectI.FromXYWH(i*250,10,200,150)));
 for(int fail=0;fail<4;fail++){NativeMethods.TestReset(fail);var e=New();Call(e,"ApplyPlacements",plan,true,0);C("entire transaction replay at failure "+fail,NativeMethods.TestFallback.Count==3);C("async never learns stale minimum "+fail,Get<Dictionary<long,Size>>(e,"minSizeCache").Count==0);}
 NativeMethods.TestReset(-1);Call(New(),"ApplyPlacements",plan,false,0);C("successful batch commits all",NativeMethods.TestCommitted==3&&NativeMethods.TestFallback.Count==0);

 {
  NativeMethods.TestReset(-1);var e=New();
  var live1=new List<WindowPlacement>{new WindowPlacement(1,"M",RectI.FromXYWH(10,10,200,150)),new WindowPlacement(2,"M",RectI.FromXYWH(250,10,200,150)),new WindowPlacement(3,"M",RectI.FromXYWH(500,10,200,150))};
  Call(e,"ApplyPlacements",live1,false,0,false,true);
  C("live first tick sends all",NativeMethods.TestCommitted==3);
  int deferAfterFirst=NativeMethods.TestDeferCount;
  Call(e,"ApplyPlacements",live1,false,0,false,true);
  C("live dedup skips unchanged targets",NativeMethods.TestDeferCount==deferAfterFirst&&NativeMethods.TestCommitted==3);

  NativeMethods.TestFrozen.Add(1);NativeMethods.TestBounds[1]=new RectI(0,0,1000,800);
  var live2=new List<WindowPlacement>{new WindowPlacement(1,"M",RectI.FromXYWH(10,10,260,150)),new WindowPlacement(2,"M",RectI.FromXYWH(300,10,200,150))};
  int deferBefore=NativeMethods.TestDeferCount;
  Call(e,"ApplyPlacements",live2,false,0,false,true);
  bool w1Held=true;foreach(var q in NativeMethods.TestQueued)if(q.Id==1)w1Held=false;
  C("backpressure holds undigested window",w1Held&&NativeMethods.TestDeferCount==deferBefore+1);

  var live3=new List<WindowPlacement>{new WindowPlacement(1,"M",RectI.FromXYWH(10,10,260,150)),new WindowPlacement(2,"M",RectI.FromXYWH(350,10,200,150))};
  Call(e,"ApplyPlacements",live3,false,0,false,true);
  bool w2Moved=false;foreach(var q in NativeMethods.TestQueued)if(q.Id==2)w2Moved=true;
  C("healthy window keeps moving",w2Moved);

  NativeMethods.TestBounds[1]=RectI.FromXYWH(10,10,200,150);NativeMethods.TestFrozen.Remove(1);
  var live4=new List<WindowPlacement>{new WindowPlacement(1,"M",RectI.FromXYWH(10,10,260,150)),new WindowPlacement(2,"M",RectI.FromXYWH(350,10,200,150))};
  Call(e,"ApplyPlacements",live4,false,0,false,true);
  bool w1Sent=false;foreach(var q in NativeMethods.TestQueued)if(q.Id==1)w1Sent=true;
  C("caught-up window resumes updates",w1Sent);

  NativeMethods.TestFrozen.Add(1);NativeMethods.TestBounds[1]=new RectI(0,0,1000,800);
  Set(e,"liveResendAfterMs",(long)0);
  var live5=new List<WindowPlacement>{new WindowPlacement(1,"M",RectI.FromXYWH(10,10,300,150)),new WindowPlacement(2,"M",RectI.FromXYWH(350,10,200,150))};
  Call(e,"ApplyPlacements",live5,false,0,false,true);
  bool w1Resent=false;foreach(var q in NativeMethods.TestQueued)if(q.Id==1)w1Resent=true;
  C("stale stuck window is force-resent",w1Resent);
 }
 foreach(int fail in new[]{0,-1}){NativeMethods.TestReset(fail);NativeMethods.TestReuseAtBegin=2;Call(New(),"ApplyPlacements",plan,false,0);bool untouched=!NativeMethods.TestFallback.Contains(2);foreach(var q in NativeMethods.TestQueued)if(q.Id==2)untouched=false;C("PID reuse after pending cannot move replacement "+fail,untouched);}
 NativeMethods.TestReset(0);NativeMethods.TestParked=2;Call(New(),"ApplyPlacements",plan,false,0);C("parked window is never positioned",!NativeMethods.TestFallback.Contains(2));
 NativeMethods.TestReset(-1);var engine=New();var mode=Get<ModeController>(engine,"modeController");mode.RecordOriginalBoundsOnce(1,new RectI(20,20,420,320));mode.RecordOriginalBoundsOnce(2,new RectI(40,40,440,340));NativeMethods.TestParked=2;Call(engine,"RestoreManagedWindows");RectI saved;C("restore preserves minimized original and journal",mode.TryGetOriginalBounds(2,out saved)&&SessionFiles.Load().Count==1&&!mode.TryGetOriginalBounds(1,out saved));
 NativeMethods.TestReset(-1);engine=New();mode=Get<ModeController>(engine,"modeController");mode.RecordOriginalBoundsOnce(1,new RectI(20,20,420,320));NativeMethods.TestParked=1;Call(engine,"RestoreManagedWindows");C("empty restore cannot erase unresolved journal",mode.TrackedCount==1&&SessionFiles.Load().Count==1);
 NativeMethods.TestReset(-1);engine=New();Set(engine,"pendingRecovery",new List<SessionEntry>{new SessionEntry(1,101,"M",new RectI(20,20,420,320)),new SessionEntry(2,102,"M",new RectI(40,40,440,340))});NativeMethods.TestDead.Add(1);NativeMethods.TestHidden=2;Call(engine,"RecoverPendingSession");C("recovery removes dead record but keeps unavailable",Get<List<SessionEntry>>(engine,"pendingRecovery").Count==1&&SessionFiles.Load().Count==1);
 NativeMethods.TestReset(-1);engine=New();Set(engine,"pendingRecovery",new List<SessionEntry>{new SessionEntry(1,101,"M",new RectI(20,20,420,320))});NativeMethods.TestDead.Add(1);Call(engine,"RecoverPendingSession");C("dead-only recovery releases startup gate",Get<List<SessionEntry>>(engine,"pendingRecovery").Count==0&&!File.Exists(SessionFiles.FilePath));
 NativeMethods.TestReset(-1);engine=New();mode=Get<ModeController>(engine,"modeController");mode.SetMode(LayoutMode.Off);mode.RecordOriginalBoundsOnce(1,new RectI(20,20,420,320));NativeMethods.TestBounds[1]=new RectI(40,20,440,320);Call(engine,"WinEventProc",IntPtr.Zero,NativeMethods.EVENT_SYSTEM_MOVESIZEEND,new IntPtr(1),0,0,(uint)0,(uint)0);C("TC-26 real event dispatch forgets Off move",mode.TrackedCount==0);
 NativeMethods.TestReset(-1);engine=New();var settings=Get<Settings>(engine,"settings");settings.ExcludeClass="TestWindow";Get<WorkspaceManager>(engine,"workspace").TileMaximized=true;NativeMethods.TestMaximized=1;NativeMethods.TestEnumerated.Add(1);var monitors=new Dictionary<string,MonitorSpec>{{"M",new MonitorSpec("M",new RectI(0,0,1920,1040),new RectI(0,0,1920,1040))}};Call(engine,"CollectEligibleWindows",monitors,new HashSet<long>());C("excluded maximized app never receives restore",NativeMethods.TestShowCalls.Count==0);
 NativeMethods.TestReset(-1);engine=New();NativeMethods.TestEnumerated.Add(1);Call(engine,"CollectEligibleWindows",monitors,new HashSet<long>());C("discovery never sends min-size message",NativeMethods.TestQueryCalls==0);Call(engine,"ProcessMinimumQueue",null,EventArgs.Empty);C("one min query uses remaining <=5ms timeout",NativeMethods.TestQueryCalls==1&&NativeMethods.TestQueryTimeout>0&&NativeMethods.TestQueryTimeout<=5);
 NativeMethods.TestReset(-1);engine=New();NativeMethods.TestEnumerated.Add(1);Call(engine,"CollectEligibleWindows",monitors,new HashSet<long>());NativeMethods.TestReuseDuringQuery=1;Call(engine,"ProcessMinimumQueue",null,EventArgs.Empty);Size minimum;Get<Dictionary<long,Size>>(engine,"minSizeCache").TryGetValue(1,out minimum);C("PID change during min reply cannot publish",minimum.Width!=300);
 string log=Path.Combine(PortableStore.LocalDirectory??"","rotation.log");if(File.Exists(log))File.Delete(log);if(File.Exists(log+".1"))File.Delete(log+".1");Logger.Append(log,new string('x',524280));Logger.Append(log,"new line");C("TC-25 actual log rotation",File.Exists(log+".1")&&new FileInfo(log).Length<100&&new FileInfo(log+".1").Length>=524280);SessionFiles.Delete();ReviewRegressions();Console.WriteLine("PASS="+p+" FAIL="+f);return f==0?0:1;
 }

 static void ReviewRegressions(){
 var monitors=new List<MonitorSpec>{new MonitorSpec("M",new RectI(0,0,1920,1040),new RectI(0,0,1920,1040))};
 var map=new Dictionary<string,MonitorSpec>{{"M",monitors[0]}};
 var windows=new List<WindowSpec>();for(int i=1;i<=3;i++)windows.Add(new WindowSpec(i,"M",140,100,new RectI(0,0,1000,800),WindowState.Normal,100+i));
 for(int scenario=0;scenario<5;scenario++){
 NativeMethods.TestReset(-1);var e=New();var w=Get<WorkspaceManager>(e,"workspace");w.SyncTiling(monitors,windows,1);
 var mode=Get<ModeController>(e,"modeController");for(int i=1;i<=3;i++){mode.RecordOriginalBoundsOnce(i,new RectI(0,0,1000,800));NativeMethods.TestEnumerated.Add(i);}
 RectI before;w.TryGetTileBounds(2,out before);
 if(scenario==0)NativeMethods.TestCloaked=2;if(scenario==1)NativeMethods.TestHidden=2;if(scenario==2)NativeMethods.TestOwner=2;if(scenario==3)NativeMethods.TestFullscreen=2;if(scenario==4)NativeMethods.TestEnumerated.Remove(2);
 var alive=new HashSet<long>();var collected=(List<WindowSpec>)Call(e,"CollectEligibleWindows",map,alive);
 mode.PruneDeadWindows(alive);Call(e,"PruneDeadCaches",alive);Call(e,"PersistSession",true);
 var result=w.SyncTiling(monitors,collected,1);RectI after;bool positioned=false;foreach(var placement in result.Placements)if(placement.Id==2)positioned=true;

  bool transient= scenario==0 || scenario==1 || scenario==3 || scenario==4;
 C("transient unavailable HWND preserves slot scenario "+scenario,transient?w.TryGetTileBounds(2,out after)&&after.Equals(before)&&!positioned:(!w.ContainsWindow(2)&&!positioned));
 C("journal follows current tiling eligibility scenario "+scenario,transient?SessionFiles.Load().Exists(delegate(SessionEntry x){return x.Hwnd==2;}):!SessionFiles.Load().Exists(delegate(SessionEntry x){return x.Hwnd==2;}));
 NativeMethods.TestReset(-1);for(int i=1;i<=3;i++)NativeMethods.TestEnumerated.Add(i);
 if(scenario==0)NativeMethods.TestCloaked=2;
 if(scenario==1)NativeMethods.TestHidden=2;
 if(scenario==2)NativeMethods.TestOwner=2;
 if(scenario==3)NativeMethods.TestFullscreen=2;
 collected=(List<WindowSpec>)Call(e,"CollectEligibleWindows",map,new HashSet<long>());w.SyncTiling(monitors,collected,1);
 C("eligibility refresh preserves transient or waits on same excluded state scenario "+scenario,transient?w.ContainsWindow(2):!w.ContainsWindow(2));
 }
 NativeMethods.TestReset(-1);var core=new WorkspaceManager();core.SyncTiling(monitors,windows,1);RectI old;core.TryGetTileBounds(2,out old);
 var invalid=new List<WindowSpec>(windows);WindowSpec value=invalid[1];value.MonitorId="missing";invalid[1]=value;core.SyncTiling(monitors,invalid,1);RectI retained;
 C("core present invalid-monitor identity retains slot",core.TryGetTileBounds(2,out retained)&&retained.Equals(old)&&core.IsWindowParked(2));
 var engine=New();var workspace=Get<WorkspaceManager>(engine,"workspace");workspace.SyncTiling(monitors,windows,1);NativeMethods.TestEnumerated.Add(2);
 Get<HashSet<long>>(engine,"floatingWindows").Add(2);Call(engine,"CollectEligibleWindows",map,new HashSet<long>());C("explicit float removes slot",!workspace.ContainsWindow(2));
 engine=New();workspace=Get<WorkspaceManager>(engine,"workspace");workspace.SyncTiling(monitors,windows,1);Get<Settings>(engine,"settings").ExcludeClass="TestWindow";
 Call(engine,"CollectEligibleWindows",map,new HashSet<long>());C("explicit exclusion removes slot",!workspace.ContainsWindow(2));
 NativeMethods.TestReset(-1);engine=New();Set(engine,"pendingRecovery",new List<SessionEntry>{new SessionEntry(1,101,"M",new RectI(10,10,510,410)),new SessionEntry(2,102,"M",new RectI(20,20,520,420)),new SessionEntry(3,103,"M",new RectI(0,0,1000,800))});
 NativeMethods.TestParked=3;Call(engine,"RecoverPendingSession");
 var remaining=Get<List<SessionEntry>>(engine,"pendingRecovery");
 C("partial recovery restores parked HWNDs and retires only verified records",remaining.Count==0&&SessionFiles.Load().Count==0&&NativeMethods.TestParked==3);
  NativeMethods.TestBounds[1]=new RectI(100,100,1100,900);NativeMethods.TestBounds[2]=new RectI(100,100,1100,900);Call(engine,"RecoverPendingSession");
  C("retry does not revisit confirmed records",NativeMethods.TestBounds[1].Left==100&&NativeMethods.TestBounds[2].Left==100&&Get<List<SessionEntry>>(engine,"pendingRecovery").Count==0);
 SessionFiles.Delete();
 NativeMethods.TestReset(-1);engine=New();NativeMethods.TestParked=1;NativeMethods.TestEnumerated.Add(1);Set(engine,"pendingRecovery",new List<SessionEntry>{new SessionEntry(1,101,"M",new RectI(120,140,620,540))});Call(engine,"RecoverPendingSession");
 C("minimized recovery restores position then returns window to minimized",Get<List<SessionEntry>>(engine,"pendingRecovery").Count==0&&NativeMethods.TestBounds.ContainsKey(1)&&NativeMethods.TestBounds[1].Equals(new RectI(120,140,620,540))&&NativeMethods.TestShowCalls.Count==2&&NativeMethods.TestShowCalls[0]==1&&NativeMethods.TestShowCalls[1]==1&&NativeMethods.TestParked==1);
 SessionFiles.Delete();
 NativeMethods.TestReset(-1);engine=New();var activeMode=Get<ModeController>(engine,"modeController");activeMode.RecordOriginalBoundsOnce(1,new RectI(20,20,420,320));Call(engine,"PersistSession",false);Call(engine,"RecoverPendingSession");Call(engine,"PersistSession",false);
 C("recovery command with no pending cannot erase active journal",activeMode.TrackedCount==1&&File.Exists(SessionFiles.FilePath)&&Get<bool>(engine,"sessionDurable"));
 C("transient journal failure retries unchanged contents",Get<bool>(engine,"sessionDurable")&&File.Exists(SessionFiles.FilePath));
 SessionFiles.Delete();
 {var engine2=New();var activeMode2=Get<ModeController>(engine2,"modeController");activeMode2.RecordOriginalBoundsOnce(1,new RectI(20,20,420,320));
  string tmpPath=SessionFiles.FilePath+".tmp";System.IO.Directory.CreateDirectory(tmpPath);
  Call(engine2,"PersistSession",true);
  C("blocked journal write pauses automatic placement",!Get<bool>(engine2,"sessionDurable"));
  System.IO.Directory.Delete(tmpPath);
  Call(engine2,"PersistSession",false);
  C("journal write unblock resumes automatic placement",Get<bool>(engine2,"sessionDurable")&&File.Exists(SessionFiles.FilePath));
  SessionFiles.Delete();}

 int[] arrowIds=new int[]{1010,1011,1012,1013,1014,1015,1020,1021,1022,1023};
 NativeMethods.TestReset(-1);
 NativeMethods.TestHotkeyFailFirst=3;
 {var bad=New();Get<Settings>(bad,"settings").HotkeyCycle="T";
  var hk=new HotkeyWindow();Set(bad,"hotkeyWindow",hk);Call(bad,"RegisterHotkeys");
  bool arrowsOff=true;
  for(int i=0;i<arrowIds.Length;i++)if(NativeMethods.TestHotkeyIds.Contains(arrowIds[i]))arrowsOff=false;
  C("broken cycle hotkey registers no bare arrows",arrowsOff);
 }
 NativeMethods.TestReset(-1);
 {var good=New();Get<Settings>(good,"settings").HotkeyCycle="Ctrl+Alt+T";
  var hk=new HotkeyWindow();Set(good,"hotkeyWindow",hk);Call(good,"RegisterHotkeys");
  bool arrowsOn=NativeMethods.TestHotkeyKeys.Contains((int)NativeMethods.VK_LEFT)&&NativeMethods.TestHotkeyKeys.Contains(0x22);
  for(int i=0;i<arrowIds.Length;i++)if(!NativeMethods.TestHotkeyIds.Contains(arrowIds[i]))arrowsOn=false;
  for(int i=0;i<NativeMethods.TestHotkeyMods.Count;i++)if(NativeMethods.TestHotkeyIds[i]>=1010&&NativeMethods.TestHotkeyMods[i]==0)arrowsOn=false;
  C("valid cycle hotkey registers arrows with modifiers",arrowsOn);

  uint mm=(uint)NativeMethods.TestHotkeyMods[NativeMethods.TestHotkeyIds.IndexOf(1010)];
  uint sm=(uint)NativeMethods.TestHotkeyMods[NativeMethods.TestHotkeyIds.IndexOf(1020)];
  C("arrows and swap keys distinct under any base",sm!=mm&&mm!=0&&(sm==(mm|4)||sm==(mm|6)));
 }

 NativeMethods.TestReset(-1);
 {
  var e2=New();var mode2=Get<ModeController>(e2,"modeController");
  mode2.RecordOriginalBoundsOnce(1,new RectI(20,20,420,320));
  NativeMethods.TestBounds[1]=new RectI(20,20,420,320);
  var hk2=new HotkeyWindow();Set(e2,"hotkeyWindow",hk2);Set(e2,"activeCycleHotkeyLabel","Ctrl+Alt+T");
  Call(e2,"SetupTrayIcon");
  var menu=(ContextMenuStrip)Get<NotifyIcon>(e2,"trayIcon").ContextMenuStrip;
  ToolStripMenuItem recoverItem=null;
  foreach(ToolStripItem item in menu.Items){var mi=item as ToolStripMenuItem;if(mi!=null&&(mi.Text.Contains("recovery")||mi.Text.Contains("восстановление")))recoverItem=mi;}
  C("tray recovery menu item exists",recoverItem!=null);
  if(recoverItem!=null)recoverItem.PerformClick();
  C("recovery click with empty pending never moves windows",NativeMethods.TestBounds[1].Left==20&&NativeMethods.TestFallback.Count==0&&NativeMethods.TestCommitted==0);
  C("recovery click keeps tracked originals untouched",mode2.TrackedCount==1);
 }

 NativeMethods.TestReset(-1);
 {
  var e3=New();Set(e3,"windowProcessIds",new Dictionary<long,uint>{{1,101},{2,102},{3,103},{4,104}});
  var ws3=Get<WorkspaceManager>(e3,"workspace");
  var mons=new List<MonitorSpec>{new MonitorSpec("M",new RectI(0,0,1920,1040),new RectI(0,0,1920,1040))};
  var wins=new List<WindowSpec>();
  for(long i=1;i<=4;i++)wins.Add(new WindowSpec(i,"M",140,100,new RectI(0,0,800,600),WindowState.Normal,100+(int)i));
  Call(e3,"ApplyPlacements",ws3.ComputeCascade(mons,wins),false,0,true);
  C("каскад: единый синхронный проход без батча (Defer пуст, все карты напрямую)",
    NativeMethods.TestCommitted==0&&NativeMethods.TestQueued.Count==0&&NativeMethods.TestFallback.Count==4);

  C("первый вызов — передняя карта (визуальный верх стопки, alpha8/К1)",
    NativeMethods.TestFallback[0]==1&&NativeMethods.TestSetPosAfter[0]==1);
  bool fullZ=NativeMethods.TestSetPosAfter.Count==4;
  for(int i=0;i<4&&fullZ;i++)
   if(NativeMethods.TestSetPosAfter[i]!=1||NativeMethods.TestSetPosNoZ[i]) fullZ=false;
  C("каскад: полная перестановка — все карты синхронно под HWND_BOTTOM от передней (передняя сверху, задняя снизу)",fullZ);
 }

 NativeMethods.TestReset(-1);
 {
  var eS=New();Set(eS,"windowProcessIds",new Dictionary<long,uint>{{1L,101}});
  var planS=new List<WindowPlacement>{new WindowPlacement(1,"M",new RectI(0,0,324,792))};
  Set(eS,"syncTargetFirstAt",new Dictionary<long,long>{{1L,0L}});
  Set(eS,"syncSentAt",new Dictionary<long,long>{{1L,0L}});
  NativeMethods.TestBounds[1]=new RectI(0,0,1400,792);
  Call(eS,"ApplyPlacements",planS,true,0);
  C("enrollment race: first observation never learns",Get<Dictionary<long,Size>>(eS,"minSizeCache").Count==0);
  Set(eS,"syncSentAt",new Dictionary<long,long>{{1L,0L}});
  Set(eS,"observedBounds",new Dictionary<long,RectI>{{1L,new RectI(0,0,1400,792)}});
  NativeMethods.TestBounds[1]=new RectI(0,0,324,792);
  Call(eS,"ApplyPlacements",planS,true,0);
  C("landing after race: unstable observation never learns",Get<Dictionary<long,Size>>(eS,"minSizeCache").Count==0);
 }

 NativeMethods.TestReset(-1);
 {
  var eL=New();Set(eL,"windowProcessIds",new Dictionary<long,uint>{{1L,101}});
  var planL=new List<WindowPlacement>{new WindowPlacement(1,"M",new RectI(0,0,324,792))};

  NativeMethods.TestFrozen.Add(1);

  Set(eL,"syncSentTargets",new Dictionary<long,RectI>{{1L,new RectI(0,0,324,792)}});
  Set(eL,"syncTargetFirstAt",new Dictionary<long,long>{{1L,0L}});
  Set(eL,"syncSentAt",new Dictionary<long,long>{{1L,0L}});
  Set(eL,"observedBounds",new Dictionary<long,RectI>{{1L,new RectI(0,0,700,792)}});
  NativeMethods.TestBounds[1]=new RectI(0,0,700,792);
  Call(eL,"ApplyPlacements",planL,true,0);
  Size lm;Get<Dictionary<long,Size>>(eL,"minSizeCache").TryGetValue(1L,out lm);
  C("honest learning: stable settled bounce becomes minimum",lm.Width==700);

  Set(eL,"syncSentAt",new Dictionary<long,long>{{1L,0L}});
  Set(eL,"syncTargetFirstAt",new Dictionary<long,long>{{1L,0L}});
  Set(eL,"observedBounds",new Dictionary<long,RectI>{{1L,new RectI(0,0,330,792)}});
  NativeMethods.TestBounds[1]=new RectI(0,0,330,792);
  Call(eL,"ApplyPlacements",planL,true,0);
  Size lm2;Get<Dictionary<long,Size>>(eL,"minSizeCache").TryGetValue(1L,out lm2);
  C("decay: stable life below learned minimum shrinks it",lm2.Width==330);
 }
 NativeMethods.TestReset(-1);
 {
  var eT=New();Set(eT,"windowProcessIds",new Dictionary<long,uint>{{1L,101}});
  var planT=new List<WindowPlacement>{new WindowPlacement(1,"M",new RectI(0,0,326,792))};
  NativeMethods.TestFrozen.Add(1);
  Set(eT,"syncSentTargets",new Dictionary<long,RectI>{{1L,new RectI(0,0,326,792)}});
  Set(eT,"minSizeCache",new Dictionary<long,Size>{{1L,new Size(1400,900)}});

  Set(eT,"minSizeLearnedAt",new Dictionary<long,long>{{1L,-700000L}});
  Set(eT,"observedBounds",new Dictionary<long,RectI>{{1L,new RectI(0,0,330,792)}});
  Set(eT,"syncTargetFirstAt",new Dictionary<long,long>{{1L,0L}});
  Set(eT,"syncSentAt",new Dictionary<long,long>{{1L,0L}});
  NativeMethods.TestBounds[1]=new RectI(0,0,330,792);
  Call(eT,"ApplyPlacements",planT,true,0);
  Size lt;Get<Dictionary<long,Size>>(eT,"minSizeCache").TryGetValue(1L,out lt);
  C("ttl: stale learned minimum decays to default",lt.Width==140);
 }

 NativeMethods.TestReset(-1);
 {
  var e4=New();Set(e4,"windowProcessIds",new Dictionary<long,uint>{{1,101},{2,102},{3,103},{4,104}});
  var ws4=Get<WorkspaceManager>(e4,"workspace");
  var mons4=new List<MonitorSpec>{new MonitorSpec("M",new RectI(0,0,1920,1040),new RectI(0,0,1920,1040))};
  var wins4=new List<WindowSpec>();
  for(long i=1;i<=4;i++)wins4.Add(new WindowSpec(i,"M",140,100,new RectI(0,0,800,600),WindowState.Normal,100+(int)i));
  Call(e4,"ApplyPlacements",ws4.ComputeCascade(mons4,wins4,1,24),false,0,true);
  C("cascade v2 focus rotation puts focused card on top",NativeMethods.TestFallback.Count==4&&NativeMethods.TestFallback[0]==1&&NativeMethods.TestSetPosAfter[0]==1);
  C("cascade v2 rotation keeps relative order of the rest (alpha8/К1: 4,3,2)",NativeMethods.TestFallback[1]==2&&NativeMethods.TestFallback[2]==3&&NativeMethods.TestFallback[3]==4);
  C("cascade v2 back card is the full work area",ws4.ComputeCascade(mons4,wins4,1,24)[0].Bounds.Width==1920-0);
 }
 NativeMethods.TestReset(-1);
 {

  var e4=New();var ws4=Get<WorkspaceManager>(e4,"workspace");
  var mons=new List<MonitorSpec>{new MonitorSpec("M",new RectI(0,0,1920,1040),new RectI(0,0,1920,1040))};
  var wins=new List<WindowSpec>();
  for(long i=1;i<=3;i++)wins.Add(new WindowSpec(i,"M",140,100,new RectI(0,0,800,600),WindowState.Normal,100+(int)i));
  ws4.SyncTiling(mons,wins,1);
  var placements=ws4.ComputeAllCurrentTilingPlacements();
  Call(e4,"ApplyPlacements",placements,true,0,false);
  C("tiling batch still uses NOZORDER for every window",NativeMethods.TestDeferNoZorder.Count==3&&NativeMethods.TestCommitted==3);
 }

 NativeMethods.TestReset(-1);
 {
  var e5=New();Set(e5,"windowProcessIds",new Dictionary<long,uint>{{1,101},{2,102}});Set(e5,"heartbeatTimer",new Timer());SetR(e5,"syncScheduler",new SyncScheduler(5000));
  NativeMethods.TestEnumerated.Add(1);NativeMethods.TestEnumerated.Add(2);
  var ws5=Get<WorkspaceManager>(e5,"workspace");var mode5=Get<ModeController>(e5,"modeController");
  var mons=new List<MonitorSpec>{new MonitorSpec("M",new RectI(0,0,1920,1040),new RectI(0,0,1920,1040))};
  var wins=new List<WindowSpec>{new WindowSpec(1,"M",140,100,new RectI(0,0,950,510),WindowState.Normal,101),
                                new WindowSpec(2,"M",140,100,new RectI(970,530,950,510),WindowState.Normal,102)};
  ws5.SyncTiling(mons,wins,1);
  mode5.RecordOriginalBoundsOnce(1,new RectI(20,20,420,320));
  NativeMethods.TestBounds[1]=new RectI(0,0,950,510);
  Call(e5,"ToggleFloatWindow",new IntPtr(1));
  C("float detaches window from tree",Get<HashSet<long>>(e5,"floatingWindows").Contains(1)&&!ws5.ContainsWindow(1));
  C("float restores original position",NativeMethods.TestBounds.ContainsKey(1)&&NativeMethods.TestBounds[1].Left==20);
  C("float keeps neighbour enrolled",ws5.ContainsWindow(2));

  long before=Get<long>(e5,"swallowMoveEventsUntil");
  Call(e5,"WinEventProc",IntPtr.Zero,NativeMethods.EVENT_OBJECT_LOCATIONCHANGE,new IntPtr(1),0,0,(uint)0,(uint)0);
  C("restore-move noise is swallowed",before>ClockMsValue());

  Call(e5,"ToggleFloatWindow",new IntPtr(1));
  C("double toggle within repeat window is ignored",Get<HashSet<long>>(e5,"floatingWindows").Contains(1));

  Set(e5,"swallowMoveEventsUntil",(long)0);Set(e5,"lastFloatToggleAt",(long)0);
  Call(e5,"ToggleFloatWindow",new IntPtr(1));
  C("explicit toggle back re-enrols window",!Get<HashSet<long>>(e5,"floatingWindows").Contains(1)&&ws5.ContainsWindow(1));
 }

 NativeMethods.TestReset(-1);
 {
  var e6=New();Set(e6,"heartbeatTimer",new Timer());SetR(e6,"syncScheduler",new SyncScheduler(5000));NativeMethods.TestEnumerated.Add(7);Set(e6,"windowProcessIds",new Dictionary<long,uint>{{7,107}});var mode6=Get<ModeController>(e6,"modeController");
  mode6.RecordOriginalBoundsOnce(7,new RectI(20,20,420,320));
  NativeMethods.TestBounds[7]=new RectI(100,100,800,600);
  var hk6=new HotkeyWindow();Set(e6,"hotkeyWindow",hk6);Set(e6,"activeCycleHotkeyLabel","Ctrl+Alt+T");
  Call(e6,"SetupTrayIcon");
  var menu6=(ContextMenuStrip)Get<NotifyIcon>(e6,"trayIcon").ContextMenuStrip;
  ToolStripMenuItem doNotManage=null;
  foreach(ToolStripItem item in menu6.Items){var mi=item as ToolStripMenuItem;if(mi!=null&&(mi.Text.Contains("manage")||mi.Text.Contains("управлять")))doNotManage=mi;}
  C("do-not-manage submenu exists",doNotManage!=null&&doNotManage.DropDownItems.Count==2);
  if(doNotManage!=null){
   var untilClosed=(ToolStripMenuItem)doNotManage.DropDownItems[0];
   Set(e6,"menuTargetWindow",new IntPtr(7));
   untilClosed.PerformClick();
   C("until-closed floats the target window",Get<HashSet<long>>(e6,"floatingWindows").Contains(7)&&NativeMethods.TestBounds[7].Left==20);
  }
 }

 NativeMethods.TestReset(-1);
 {
  var e11=New();Set(e11,"heartbeatTimer",new Timer());SetR(e11,"syncScheduler",new SyncScheduler(5000));
  var hk11=new HotkeyWindow();Set(e11,"hotkeyWindow",hk11);Set(e11,"activeCycleHotkeyLabel","Ctrl+Alt+T");
  NativeMethods.TestEnumerated.Add(5);
  NativeMethods.TestClassNames[5]="TestWindow";NativeMethods.TestTitles[5]="Заметки — блокнот";
  NativeMethods.TestPidOverride[5]=(uint)System.Diagnostics.Process.GetCurrentProcess().Id;

  NativeMethods.TestExeNames[NativeMethods.TestPidOverride[5]]="notepad.exe";
  Call(e11,"SetupTrayIcon");
  var menu11=(ContextMenuStrip)Get<NotifyIcon>(e11,"trayIcon").ContextMenuStrip;
  ToolStripMenuItem float11=null,exclusions11=null;
  foreach(ToolStripItem item in menu11.Items){
   var mi=item as ToolStripMenuItem;
   if(mi==null)continue;
   string txt=mi.Text??"";if(txt.Contains("Float")||txt.Contains("свобод"))float11=mi;
   if(txt.Contains("manage")||txt.Contains("управлять"))exclusions11=mi;
  }
  NativeMethods.TestForeground=5;
  Set(e11,"menuTargetWindow",new IntPtr(5));

  typeof(ContextMenuStrip).GetMethod("OnOpening",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(menu11,new object[]{new CancelEventArgs()});
  C("float item names the target exe",float11!=null&&float11.Text.Contains(".exe")&&float11.Text.Contains("Заметки"));
  if(exclusions11!=null&&exclusions11.DropDownItems.Count==2){
   var w=(ToolStripMenuItem)exclusions11.DropDownItems[0];var a=(ToolStripMenuItem)exclusions11.DropDownItems[1];
   C("until-closed item names the target exe",w.Text.Contains(".exe"));
   C("exclude-app item names the target exe",a.Text.Contains(".exe"));
  } else C("submenu items present",false);
 }

 NativeMethods.TestReset(-1);
 {
  var e7=New();Set(e7,"heartbeatTimer",new Timer());SetR(e7,"syncScheduler",new SyncScheduler(5000));var mode7=Get<ModeController>(e7,"modeController");
  mode7.RecordOriginalBoundsOnce(9,new RectI(15,25,415,325));
  NativeMethods.TestBounds[9]=new RectI(100,100,800,600);
  NativeMethods.TestEnumerated.Add(9);

  NativeMethods.TestPidOverride[9]=(uint)System.Diagnostics.Process.GetCurrentProcess().Id;
  NativeMethods.TestExeNames[NativeMethods.TestPidOverride[9]]="notepad.exe";
  Set(e7,"windowProcessIds",new Dictionary<long,uint>{{9,NativeMethods.TestPidOverride[9]}});
  var hk7=new HotkeyWindow();Set(e7,"hotkeyWindow",hk7);Set(e7,"activeCycleHotkeyLabel","Ctrl+Alt+T");
  Call(e7,"SetupTrayIcon");
  var menu7=(ContextMenuStrip)Get<NotifyIcon>(e7,"trayIcon").ContextMenuStrip;
  ToolStripMenuItem doNotManage7=null;
  foreach(ToolStripItem item in menu7.Items){var mi=item as ToolStripMenuItem;if(mi!=null&&(mi.Text.Contains("manage")||mi.Text.Contains("управлять")))doNotManage7=mi;}
  if(doNotManage7!=null){
   var excludeApp=(ToolStripMenuItem)doNotManage7.DropDownItems[1];
   Set(e7,"menuTargetWindow",new IntPtr(9));
   excludeApp.PerformClick();
   var s7=Get<Settings>(e7,"settings");
   C("exclude-app writes exclude_process token",s7.ExcludeProcess!=null&&s7.ExcludeProcess.Length>0);
   C("exclude-app restores original position",NativeMethods.TestBounds[9].Left==15);
  }
 }

 NativeMethods.TestReset(-1);
 {
  var e10=New();Set(e10,"windowProcessIds",new Dictionary<long,uint>{{1,101},{2,102}});
  Set(e10,"heartbeatTimer",new Timer());SetR(e10,"syncScheduler",new SyncScheduler(5000));
  NativeMethods.TestEnumerated.Add(1);NativeMethods.TestEnumerated.Add(2);
  var ws10=Get<WorkspaceManager>(e10,"workspace");
  var mons10=new List<MonitorSpec>{new MonitorSpec("M",new RectI(0,0,1920,1040),new RectI(0,0,1920,1040))};
  var wins10=new List<WindowSpec>{new WindowSpec(1,"M",140,100,new RectI(0,0,950,510),WindowState.Normal,101),
                                  new WindowSpec(2,"M",140,100,new RectI(970,530,950,510),WindowState.Normal,102)};
  ws10.SyncTiling(mons10,wins10,1);
  C("two windows enrolled before dialog",ws10.ContainsWindow(1)&&ws10.ContainsWindow(2));

  Metadata(e10,2,"OperationStatusWindow","explorer.exe");
  NativeMethods.TestClassNames[2]="OperationStatusWindow";
  NativeMethods.TestTitles[2]="Выполнено 56%";
  Call(e10,"RunSyncCore0",0);
  C("copy dialog (OperationStatusWindow) auto-floats",Get<HashSet<long>>(e10,"floatingWindows").Contains(2));
  C("copy dialog leaves the tree (slot freed)",!ws10.ContainsWindow(2)&&ws10.ContainsWindow(1));
  var pl10=ws10.ComputeAllCurrentTilingPlacements();
  bool expands=false;foreach(var p in pl10)if(p.Id==1&&p.Bounds.Width>950)expands=true;
  C("survivor expands into the freed tile",expands);

  Metadata(e10,2,"#32770","explorer.exe");
  NativeMethods.TestClassNames[2]="#32770";
  NativeMethods.TestTitles[2]="12% complete";
  Set(e10,"floatingWindows",new HashSet<long>());
  ws10.SyncTiling(mons10,new List<WindowSpec>{new WindowSpec(2,"M",140,100,new RectI(970,530,950,510),WindowState.Normal,102)},2);
  Call(e10,"RunSyncCore0",0);
  C("legacy #32770 with percent title never tiles",!ws10.ContainsWindow(2));
  Set(e10,"floatingWindows",new HashSet<long>());

  ws10.SyncTiling(mons10,new List<WindowSpec>{new WindowSpec(2,"M",140,100,new RectI(970,530,950,510),WindowState.Normal,102)},2);
  C("window re-enrolled for the dialog test",ws10.ContainsWindow(2));
  Call(e10,"RunSyncCore0",0);
  C("enrolled legacy percent dialog auto-floats",Get<HashSet<long>>(e10,"floatingWindows").Contains(2)&&!ws10.ContainsWindow(2));

  NativeMethods.TestTitles[2]="Properties";
  Set(e10,"floatingWindows",new HashSet<long>());
  Call(e10,"RunSyncCore0",0);
  C("plain #32770 stays excluded, not floated",!Get<HashSet<long>>(e10,"floatingWindows").Contains(2)&&!ws10.ContainsWindow(2));

  var shellM=typeof(SmartTilerEngine).GetMethod("IsShellChromeWindow",BindingFlags.NonPublic|BindingFlags.Static);
  Func<long,string,string,bool> shell=(id,cls,exe)=>{
   NativeMethods.TestClassNames[id]=cls; NativeMethods.TestPidOverride[id]=(uint)(1000+id);
   NativeMethods.TestExeNames[1000+id]=exe;
   return (bool)shellM.Invoke(null,new object[]{new IntPtr(id)});
  };
  C("3.0.1 Win11 tray overflow island is chrome",shell(501,"TopLevelWindowForOverflowXamlIsland","explorer.exe"));
  C("3.0.1 taskbar island host is chrome",shell(502,"XamlExplorerHostIslandWindow","explorer.exe"));
  C("3.0.1 unknown future explorer flyout class is chrome",shell(503,"SomeNewXamlIsland","explorer.exe"));
  C("3.0.1 classic tray overflow is chrome",shell(504,"NotifyIconOverflowWindow","explorer.exe"));
  C("3.0.1 start menu host is chrome",shell(505,"Windows.UI.Core.CoreWindow","StartMenuExperienceHost.exe"));
  C("3.0.1 explorer file window is NOT chrome",!shell(506,"CabinetWClass","explorer.exe"));
  C("3.0.1 explorer legacy file window is NOT chrome",!shell(507,"ExploreWClass","explorer.exe"));
  C("3.0.1 explorer dialog is NOT chrome",!shell(508,"#32770","explorer.exe"));
  C("3.0.1 normal app with odd class is NOT chrome",!shell(509,"Chrome_WidgetWin_1","chrome.exe"));
  C("3.0.1 zero hwnd guard",(bool)shellM.Invoke(null,new object[]{IntPtr.Zero}));

  var e11=New();
  NativeMethods.TestClassNames[501]="TopLevelWindowForOverflowXamlIsland";
  NativeMethods.TestPidOverride[501]=1501; NativeMethods.TestExeNames[1501]="explorer.exe";
  NativeMethods.TestClassNames[520]="CabinetWClass";
  NativeMethods.TestPidOverride[520]=1520; NativeMethods.TestExeNames[1520]="explorer.exe";
  Set(e11,"lastAppForegroundWindow",new IntPtr(501));
  var rt=Call(e11,"ResolveMenuTarget");
  C("3.0.1 overflow flyout never becomes menu target",rt.Equals(IntPtr.Zero));
  Set(e11,"lastAppForegroundWindow",new IntPtr(520));
  var rt2=Call(e11,"ResolveMenuTarget");
  C("3.0.1 explorer file window is a valid menu target",rt2.Equals(new IntPtr(520)));

  C("3.4.0 settings: last_mode=ribbon парсится",Settings.Parse("last_mode=ribbon").LastMode=="ribbon");
  C("3.4.0 settings: ribbon_slots_h парсится",Settings.Parse("ribbon_slots_h=2").RibbonSlotsH==2);
  var e12=New();
  Get<ModeController>(e12,"modeController").SetMode(LayoutMode.Ribbon);
  NativeMethods.TestReset(-1);
  NativeMethods.TestEnumerated.AddRange(new List<long>{1,2,3});
  Call(e12,"RunSyncCore0",0);
  C("3.4.0 три окна = ОДНА страница: [4..634|644..1277|1283..1916]",
    NativeMethods.TestBounds[1].Left==4&&NativeMethods.TestBounds[1].Width==634&&
    NativeMethods.TestBounds[2].Left==644&&NativeMethods.TestBounds[2].Width==633&&
    NativeMethods.TestBounds[3].Left==1283&&NativeMethods.TestBounds[3].Width==633&&
    NativeMethods.TestBounds[3].Right==1916);
  C("3.4.0 никто не запаркован (единственная страница активна)",
    NativeMethods.TestBounds[1].Left==4&&NativeMethods.TestBounds[3].Left==1283);

  NativeMethods.TestEnumerated.Add(4);
  NativeMethods.TestForeground=4;
  Call(e12,"RunSyncCore0",0);
  C("3.4.0 новичок — новая страница 100% [4,4,1912x1032]",
    NativeMethods.TestBounds[4].Left==4&&NativeMethods.TestBounds[4].Top==4&&
    NativeMethods.TestBounds[4].Width==1912&&NativeMethods.TestBounds[4].Height==1032);
  C("3.4.0 прежняя страница запаркована за пределами всех мониторов",
    NativeMethods.TestBounds[1].Left==-32000&&NativeMethods.TestBounds[2].Left==-32000&&NativeMethods.TestBounds[3].Left==-32000);
  C("3.4.0 парк — чистый MOVE: размеры слотов целы (SWP_NOSIZE)",
    NativeMethods.TestBounds[1].Width==634&&NativeMethods.TestBounds[3].Width==633);

  NativeMethods.TestPointMonitors[4*100000+500]=1;
  Call(e12,"HandleRibbonWheel",-120,false,4,500);
  C("3.4.0 конец ленты: вперёд с последней страницы нельзя",
    NativeMethods.TestBounds[4].Left==4);
  Call(e12,"HandleRibbonWheel",120,false,4,500);
  C("3.4.0 шаг назад: 1,2,3 вернулись на слоты, 4 запаркован",
    NativeMethods.TestBounds[1].Left==4&&NativeMethods.TestBounds[2].Left==644&&
    NativeMethods.TestBounds[3].Left==1283&&NativeMethods.TestBounds[3].Right==1916&&
    NativeMethods.TestBounds[4].Left==-32000);
  C("3.4.0 возврат страницы — те же слоты (детерминизм раскладки)",
    NativeMethods.TestBounds[1].Width==634&&NativeMethods.TestBounds[3].Left==1283);
  Call(e12,"HandleRibbonWheel",-120,true,4,500);
  C("3.4.0 Shift+колесо — та же страница (страница и есть единица)",
    NativeMethods.TestBounds[4].Left==4&&NativeMethods.TestBounds[1].Left==-32000);

  Call(e12,"HandleRibbonWheel",40,false,4,500);
  Call(e12,"HandleRibbonWheel",40,false,4,500);
  C("3.4.0 накопитель: неполные дельты не листают",
    NativeMethods.TestBounds[4].Left==4);
  Call(e12,"HandleRibbonWheel",40,false,4,500);
  C("3.4.0 накопитель: 40×3 = один лист (HiDPI-тачпад)",
    NativeMethods.TestBounds[1].Left==4&&NativeMethods.TestBounds[4].Left==-32000);

  NativeMethods.TestFlashStops.Clear();
  Call(e12,"HandleRibbonWheel",-120,false,4,500);
  C("RC3/T1 листание: форсинг фокуса + ГАШЕНИЕ вспышки якоря (FLASHW_STOP)",
    NativeMethods.TestFlashStops.Count==1&&NativeMethods.TestFlashStops[0]==4&&
    NativeMethods.TestForeground==4);

  NativeMethods.TestFlashStops.Clear();
  NativeMethods.TestForeground=1;
  Call(e12,"HandleRibbonWheel",120,false,4,500);
  C("RC3/T1 guard: цель уже foreground — ни форсинга, ни вспышки",
    NativeMethods.TestFlashStops.Count==0);
 }

 {
  var e22=New();
  Get<ModeController>(e22,"modeController").SetMode(LayoutMode.Ribbon);
  NativeMethods.TestReset(-1);
  NativeMethods.TestEnumerated.AddRange(new List<long>{1,2,3});
  Call(e22,"RunSyncCore0",0);

  NativeMethods.TestEnumerated.Add(4);
  NativeMethods.TestForeground=4;
  Call(e22,"RunSyncCore0",0);
  C("RC1 лента: 4 окна → две страницы, прежняя в парке, 4 — своя",
    NativeMethods.TestBounds[1].Left==-32000&&NativeMethods.TestBounds[1].Width==634&&
    NativeMethods.TestBounds[2].Left==-32000&&NativeMethods.TestBounds[3].Left==-32000&&
    NativeMethods.TestBounds[4].Left==4&&NativeMethods.TestBounds[4].Width==1912);
  Get<ModeController>(e22,"modeController").SetMode(LayoutMode.Tiling);
  NativeMethods.TestForeground=0;
  Call(e22,"RunSyncCore0",0);
  C("RC1 лента→тайлинг: ВСЕ окна (вкл. запаркованных) в сетке, парк пуст",
    NativeMethods.TestBounds[1].Left>=4&&NativeMethods.TestBounds[1].Left<1916&&
    NativeMethods.TestBounds[2].Left>=4&&NativeMethods.TestBounds[2].Left<1916&&
    NativeMethods.TestBounds[3].Left>=4&&NativeMethods.TestBounds[3].Left<1916&&
    NativeMethods.TestBounds[4].Left>=4&&NativeMethods.TestBounds[4].Left<1916);
  C("RC1 лента→тайлинг: сетка неперекрывающаяся, плотная (4 листа)",
    NativeMethods.TestBounds[1].Width+NativeMethods.TestBounds[2].Width<=1916&&
    NativeMethods.TestBounds[3].Right<=1916);

  Get<ModeController>(e22,"modeController").SetMode(LayoutMode.Ribbon);
  NativeMethods.TestForeground=4;
  Call(e22,"RunSyncCore0",0);
  C("RC1 возврат в ленту: та же раскладка страницы (память цела)",
    NativeMethods.TestBounds[4].Left==4&&NativeMethods.TestBounds[4].Width==1912&&
    (NativeMethods.TestBounds[1].Left==-32000||NativeMethods.TestBounds[1].Left==4));

  var e23=New();
  Get<ModeController>(e23,"modeController").SetMode(LayoutMode.Cascade);
  NativeMethods.TestReset(-1);
  NativeMethods.TestEnumerated.AddRange(new List<long>{1,2,3});
  Call(e23,"RunSyncCore0",0);
  C("RC1 каскад разложил окна (alpha8/К1: верхнее=переднее)",NativeMethods.TestBounds[3].Left==0&&NativeMethods.TestBounds[1].Left==54);
  Get<ModeController>(e23,"modeController").SetMode(LayoutMode.Tiling);
  NativeMethods.TestForeground=0;
  Call(e23,"RunSyncCore0",0);
  C("RC1 каскад→тайлинг: окна каскада встроены в сетку",
    NativeMethods.TestBounds[1].Left>=0&&NativeMethods.TestBounds[1].Right<=1920&&
    NativeMethods.TestBounds[2].Left>=0&&NativeMethods.TestBounds[2].Right<=1920&&
    NativeMethods.TestBounds[3].Left>=0&&NativeMethods.TestBounds[3].Right<=1920);
 }

 NativeMethods.TestReset(-1);
 {
  var e13=New();
  Set(e13,"heartbeatTimer",new Timer());
  Set(e13,"syntheticDragTimer",new Timer());
  Set(e13,"dropOverlay",new DropOverlayForm());
  Get<WorkspaceManager>(e13,"workspace").RibbonMinRatio=20;
  Get<ModeController>(e13,"modeController").SetMode(LayoutMode.Ribbon);
  NativeMethods.TestEnumerated.AddRange(new List<long>{1,2,3});
  NativeMethods.TestMouseDown=true;
  Call(e13,"RunSyncCore0",0);

  Call(e13,"WinEventProc",IntPtr.Zero,NativeMethods.EVENT_SYSTEM_MOVESIZESTART,new IntPtr(2),0,0,(uint)0,(uint)0);
  C("a4 MOVESIZESTART начинает жест в ленте",Get<bool>(e13,"isUserInteracting")&&Get<IntPtr>(e13,"activeDragHwnd").Equals(new IntPtr(2)));
  NativeMethods.TestBounds[2]=new RectI(643,4,1143,1036);
  Call(e13,"WinEventProc",IntPtr.Zero,NativeMethods.EVENT_OBJECT_LOCATIONCHANGE,new IntPtr(2),0,0,(uint)0,(uint)0);
  C("a4 LOCATIONCHANGE дошёл до живого тика",Get<int>(e13,"resizeSizeDrift")>0);
  Call(e13,"WinEventProc",IntPtr.Zero,NativeMethods.EVENT_SYSTEM_MOVESIZEEND,new IntPtr(2),0,0,(uint)0,(uint)0);
  C("a4 MOVESIZEEND завершает жест",!Get<bool>(e13,"isUserInteracting"));
  var ws13=Get<WorkspaceManager>(e13,"workspace");
  RectI slot13; ws13.TryGetRibbonBounds(2,out slot13);

  C("a4 ресайз закоммичен: цель 500 у окна-2 (память = интент)",slot13.Width==500&&slot13.Left==644);
  RectI slot1_13; ws13.TryGetRibbonBounds(1,out slot1_13);
  RectI slot3_13; ws13.TryGetRibbonBounds(3,out slot3_13);
  C("a4 сосед-3 забрал место, окно-1 не тронуто, экран полон",
    slot1_13.Width==634&&slot1_13.Left==4&&slot3_13.Width==766&&slot3_13.Left==1150&&slot3_13.Right==1916);

  Call(e13,"WinEventProc",IntPtr.Zero,NativeMethods.EVENT_OBJECT_LOCATIONCHANGE,new IntPtr(2),0,0,(uint)0,(uint)0);
  C("a4 после жеста LOCATIONCHANGE не драг",!Get<bool>(e13,"isUserInteracting"));
 }

 NativeMethods.TestReset(-1);
 {
  var e14=New();
  object[] grab0=new object[]{false};
  bool notRibbon=(bool)Call(e14,"RibbonWheelWants",grab0);
  C("a5 режим не-лента: колесо проходит к приложениям",!notRibbon);
  Get<ModeController>(e14,"modeController").SetMode(LayoutMode.Ribbon);
  object[] grab1=new object[]{false};
  bool noKeys=(bool)Call(e14,"RibbonWheelWants",grab1);
  C("a5 без Ctrl+Alt — не наш жест",!noKeys);
  NativeMethods.TestKeys.Add(0x11);NativeMethods.TestKeys.Add(0x12);
  object[] grab2=new object[]{false};
  bool step=(bool)Call(e14,"RibbonWheelWants",grab2);
  C("a5 Ctrl+Alt+Wheel — наш жест, шаг",step&&!(bool)grab2[0]);
  NativeMethods.TestKeys.Add(0x10);
  object[] grab3=new object[]{false};
  bool page=(bool)Call(e14,"RibbonWheelWants",grab3);
  C("a5 Ctrl+Alt+Shift+Wheel — страница",page&&(bool)grab3[0]);
 }

 NativeMethods.TestReset(-1);
 {
  var e15=New();
  Set(e15,"heartbeatTimer",new Timer());
  SetR(e15,"syncScheduler",new SyncScheduler(5000));
  var hk15=new HotkeyWindow();Set(e15,"hotkeyWindow",hk15);Set(e15,"activeCycleHotkeyLabel","Ctrl+Alt+T");
  Call(e15,"SetupTrayIcon");
  var menu15=(ContextMenuStrip)Get<NotifyIcon>(e15,"trayIcon").ContextMenuStrip;
  ToolStripMenuItem grid=null;
  foreach(ToolStripItem item in menu15.Items){var mi=item as ToolStripMenuItem;if(mi!=null&&(mi.Text.Contains("Ribbon grid")||mi.Text.Contains("Сетка ленты")))grid=mi;}
  C("a5 меню «Сетка ленты» существует",grid!=null);
  if(grid!=null){
   C("a5 три настройки: слоты гор/верт + мин. доля",grid.DropDownItems.Count==3);
   var slots=(ToolStripMenuItem)grid.DropDownItems[0];
   C("a5 выбор слотов: список значений, текущее в подписи",slots.DropDownItems.Count==5&&slots.Text.Contains("3"));
   int checkedCount=0;foreach(ToolStripItem c in slots.DropDownItems){var cm=c as ToolStripMenuItem;if(cm!=null&&cm.Checked)checkedCount++;}
   C("a5 галка стоит ровно на одном значении",checkedCount==1);
   var share=(ToolStripMenuItem)grid.DropDownItems[2];
   C("a5 мин. доля: значения в процентах",share.DropDownItems.Count==7&&share.Text.Contains("%"));
  }

 NativeMethods.TestReset(-1);
 {
  var e16=New();
  Set(e16,"heartbeatTimer",new Timer());
  Set(e16,"syntheticDragTimer",new Timer());
  Set(e16,"dropOverlay",new DropOverlayForm());
  Get<ModeController>(e16,"modeController").SetMode(LayoutMode.Ribbon);
  NativeMethods.TestEnumerated.AddRange(new List<long>{1,2,3,4});
  NativeMethods.TestBounds[1]=new RectI(30,30,500,400);
  NativeMethods.TestBounds[2]=new RectI(30,30,500,400);
  NativeMethods.TestBounds[3]=new RectI(30,30,500,400);
  NativeMethods.TestBounds[4]=new RectI(30,30,500,400);
  Set(e16,"windowProcessIds",new Dictionary<long,uint>{{1,101},{2,102},{3,103},{4,104}});
  Set(e16,"isInitialized",true);
  Call(e16,"RunSyncCore0",0);

  C("a6 после синка окно-4 на своей странице 100%",NativeMethods.TestBounds[4].Left==4&&NativeMethods.TestBounds[4].Width==1912);
  C("a6 страница-0 запаркована за (−32000): окна живы, слоты целы",
    NativeMethods.TestBounds[1].Left==-32000&&NativeMethods.TestBounds[3].Left==-32000&&
    NativeMethods.TestBounds[1].Width==470);
  NativeMethods.TestForeground=2;
  Call(e16,"MoveFocusedWindow",1011,false);
  C("a6 вперёд с последней страницы — блок",NativeMethods.TestBounds[4].Left==4&&NativeMethods.TestBounds[1].Left==-32000);
  Call(e16,"MoveFocusedWindow",1010,false);
  C("a6 назад: 1,2,3 вернулись на слоты, 4 запаркован (стрелки листают)",
    NativeMethods.TestBounds[1].Left==4&&NativeMethods.TestBounds[2].Left==644&&
    NativeMethods.TestBounds[3].Left==1283&&NativeMethods.TestBounds[4].Left==-32000);
  var before16=NativeMethods.TestBounds[2];
  Call(e16,"MoveFocusedWindow",1012,false);
  C("a6 Up на горизонтальной ленте — no-op",NativeMethods.TestBounds[2].Left==before16.Left&&NativeMethods.TestBounds[2].Width==before16.Width);
  Call(e16,"MoveFocusedWindow",1013,false);
  C("a6 Down на горизонтальной ленте — no-op",NativeMethods.TestBounds[2].Left==before16.Left);
 }

 NativeMethods.TestReset(-1);
 {
  var e17=New();
  Set(e17,"heartbeatTimer",new Timer());
  Set(e17,"syntheticDragTimer",new Timer());
  Set(e17,"dropOverlay",new DropOverlayForm());
  Get<ModeController>(e17,"modeController").SetMode(LayoutMode.Cascade);
  NativeMethods.TestEnumerated.AddRange(new List<long>{1,2});
  NativeMethods.TestMaximized=1;
  Call(e17,"RunSyncCore0",0);
  C("a17 maximized в каскаде НЕ ресторится, НЕ двигается (C8)",
    !NativeMethods.TestShowCalls.Contains(1)&&!NativeMethods.TestBounds.ContainsKey(1));
  C("a17 стопка без него: задняя полная (100%)",
    NativeMethods.TestBounds.ContainsKey(2)&&NativeMethods.TestBounds[2].Left==0&&
    NativeMethods.TestBounds[2].Width==1920);
  NativeMethods.TestMaximized=0;
  NativeMethods.TestBounds.Clear();
  Call(e17,"RunSyncCore0",0);
  int step17=NativeMethods.GetCascadeStepPx();
  C("a17 restore: обе карты на местах (слот жил, порядок цел; alpha8/К1)",
    NativeMethods.TestBounds.ContainsKey(2)&&NativeMethods.TestBounds[2].Left==0&&
    NativeMethods.TestBounds.ContainsKey(1)&&NativeMethods.TestBounds[1].Left==step17&&
    NativeMethods.TestBounds[1].Right==1920);
 }

 NativeMethods.TestReset(-1);
 {
  var e18=New();
  Set(e18,"workspace",null);
  Call(e18,"WinEventProc",IntPtr.Zero,NativeMethods.EVENT_SYSTEM_FOREGROUND,new IntPtr(5),0,0,(uint)0,(uint)0);
  C("a18 отравленный колбэк не убил движок (пойман на границе)",Get<int>(e18,"callbackFailures")==1);

  Set(e18,"workspace",new WorkspaceManager());
  Call(e18,"WinEventProc",IntPtr.Zero,NativeMethods.EVENT_SYSTEM_FOREGROUND,new IntPtr(5),0,0,(uint)0,(uint)0);
  C("a18 счётчик сброшен после успешного колбэка",Get<int>(e18,"callbackFailures")==0);
 }

 var e19=New();
 Set(e19,"heartbeatTimer",new Timer());
 Set(e19,"syntheticDragTimer",new Timer());
 Set(e19,"dropOverlay",new DropOverlayForm());
 Get<ModeController>(e19,"modeController").SetMode(LayoutMode.Tiling);
 NativeMethods.TestEnumerated.AddRange(new List<long>{1,2});
 Call(e19,"RunSyncCore0",0);
 Get<ModeController>(e19,"modeController").SetMode(LayoutMode.Cascade);
 NativeMethods.TestMaximized=1;
 NativeMethods.TestBounds.Clear();
 Call(e19,"RunSyncCore0",0);
 int step19=NativeMethods.GetCascadeStepPx();

 C("a19 maximized в каскаде НЕ ресторится (C8: на весь экран — можно)",
    !NativeMethods.TestShowCalls.Contains(1)&&!NativeMethods.TestBounds.ContainsKey(1));
 C("a19 стопка без него: задняя 100%, передняя шагом",
    NativeMethods.TestBounds.ContainsKey(2)&&NativeMethods.TestBounds[2].Left==0&&NativeMethods.TestBounds[2].Width==1920);

 NativeMethods.TestMaximized=0;
 NativeMethods.TestBounds.Clear();
 Call(e19,"RunSyncCore0",0);

 C("a19 после restore обе карты на местах (слот свято жил)",
    NativeMethods.TestBounds.ContainsKey(1)&&NativeMethods.TestBounds[1].Left==step19&&
    NativeMethods.TestBounds.ContainsKey(2)&&NativeMethods.TestBounds[2].Left==0&&
    NativeMethods.TestBounds[2].Right==1920);

 NativeMethods.TestReset(-1);
 var e20=New();
 Set(e20,"heartbeatTimer",new Timer());
 Set(e20,"syntheticDragTimer",new Timer());
 Set(e20,"dropOverlay",new DropOverlayForm());
 Get<ModeController>(e20,"modeController").SetMode(LayoutMode.Tiling);
 NativeMethods.TestEnumerated.AddRange(new List<long>{1,2});
 Call(e20,"RunSyncCore0",0);
 Get<ModeController>(e20,"modeController").SetMode(LayoutMode.Ribbon);
 NativeMethods.TestMaximized=1;
 NativeMethods.TestBounds.Clear();
 Call(e20,"RunSyncCore0",0);
 C("a20 stale-tree maximized в ленте ВОССТАНОВЛЕН (restore на переходе)",NativeMethods.TestShowCalls.Contains(1));
 C("a20 окно принято лентой как Active (не Foreign-призрак)",NativeMethods.TestBounds.ContainsKey(1)&&NativeMethods.TestBounds[1].Left==4&&NativeMethods.TestBounds[1].Width==953&&NativeMethods.TestBounds.ContainsKey(2));

 NativeMethods.TestReset(-1);
 var e21=New();
 Set(e21,"heartbeatTimer",new Timer());
 Set(e21,"syntheticDragTimer",new Timer());
 Set(e21,"dropOverlay",new DropOverlayForm());
 Get<ModeController>(e21,"modeController").SetMode(LayoutMode.Ribbon);
 NativeMethods.TestEnumerated.AddRange(new List<long>{1,2});
 Call(e21,"RunSyncCore0",0);
 NativeMethods.TestMaximized=1;
 NativeMethods.TestBounds.Clear();
 Call(e21,"RunSyncCore0",0);
 C("a21 self-maximized в ленте уважается (D8, без restore)",!NativeMethods.TestShowCalls.Contains(1)&&!NativeMethods.TestBounds.ContainsKey(1));

 NativeMethods.TestReset(-1);
 var e22=New();
 Set(e22,"heartbeatTimer",new Timer());
 Set(e22,"syntheticDragTimer",new Timer());
 Set(e22,"dropOverlay",new DropOverlayForm());
 Get<ModeController>(e22,"modeController").SetMode(LayoutMode.Cascade);
 NativeMethods.TestEnumerated.AddRange(new List<long>{1,2,3});
 Call(e22,"RunSyncCore0",0);
 NativeMethods.TestBounds.Clear();
 NativeMethods.TestPointMonitors[900*100000+500]=1;
 Call(e22,"HandleCascadeWheel",-120,900,500);
 Call(e22,"RunSyncCore0",0);
 int step22=NativeMethods.GetCascadeStepPx();
 C("a22 колесо вниз: передняя (1) ушла под низ, порядок остальных цел (alpha8/К1)",
    NativeMethods.TestBounds.ContainsKey(1)&&NativeMethods.TestBounds[1].Left==0&&
    NativeMethods.TestBounds[3].Left==step22&&NativeMethods.TestBounds[2].Left==2*step22);
 NativeMethods.TestBounds.Clear();
 System.Threading.Thread.Sleep(90);
 Call(e22,"HandleCascadeWheel",120,900,500);
 Call(e22,"RunSyncCore0",0);
 C("a22 колесо вверх: порядок вернулся (3,2,1 back→front — верхнее спереди)",
    NativeMethods.TestBounds[3].Left==0&&NativeMethods.TestBounds[2].Left==step22&&
    NativeMethods.TestBounds[1].Left==2*step22);

 NativeMethods.TestKeys.Add((int)NativeMethods.VK_CONTROL);
 NativeMethods.TestKeys.Add((int)NativeMethods.VK_MENU);
 object[] gateArgs=new object[]{ null };
 bool wantsCascade=(bool)Call(e22,"RibbonWheelWants",gateArgs);
 Get<ModeController>(e22,"modeController").SetMode(LayoutMode.Tiling);
 bool wantsTiling=(bool)Call(e22,"RibbonWheelWants",new object[]{ null });
 C("a22 гейт колеса: каскад — наш, тайлинг — не наш (проходит приложениям)",
    wantsCascade&&!wantsTiling);

 NativeMethods.TestReset(-1);
 {
  var e23=New();
  Set(e23,"heartbeatTimer",new Timer());
  Set(e23,"syntheticDragTimer",new Timer());
  Set(e23,"dropOverlay",new DropOverlayForm());
  Get<ModeController>(e23,"modeController").SetMode(LayoutMode.Tiling);
  NativeMethods.TestEnumerated.AddRange(new List<long>{1,2,3,4});
  Call(e23,"RunSyncCore0",0);
  Get<ModeController>(e23,"modeController").SetMode(LayoutMode.Cascade);
  NativeMethods.TestBounds.Clear();
  Call(e23,"RunSyncCore0",0);
  int step23=NativeMethods.GetCascadeStepPx();

  bool first23=NativeMethods.TestBounds.ContainsKey(4)&&NativeMethods.TestBounds[4].Left==0&&
    NativeMethods.TestBounds.ContainsKey(1)&&NativeMethods.TestBounds[1].Left==3*step23&&
    NativeMethods.TestBounds[1].Right==1920;
  var firstRects=new System.Collections.Generic.Dictionary<long,RectI>();
  foreach(var kv in NativeMethods.TestBounds)firstRects[kv.Key]=kv.Value;
  Call(e23,"RunSyncCore0",0);
  bool stable23=firstRects.Count==NativeMethods.TestBounds.Count;
  foreach(var kv in firstRects)
    if(!NativeMethods.TestBounds.ContainsKey(kv.Key)||!NativeMethods.TestBounds[kv.Key].Equals(kv.Value))stable23=false;
  C("a23 первая сборка финальна: 1@0..4@3шаг, заподлицо; повтор — те же ректы",
    first23&&stable23);
 }

 NativeMethods.TestReset(-1);
 {
  var e24=New();
  Set(e24,"syncScheduler",new SyncScheduler(5000));
  Set(e24,"heartbeatTimer",new Timer());
  Set(e24,"syntheticDragTimer",new Timer());
  Set(e24,"dropOverlay",new DropOverlayForm());
  Get<ModeController>(e24,"modeController").SetMode(LayoutMode.Ribbon);
  NativeMethods.TestEnumerated.AddRange(new List<long>{1,2,3});
  Call(e24,"RunSyncCore0",0);
  NativeMethods.TestEnumerated.Add(4);
  Call(e24,"RunSyncCore0",0);
  Get<WorkspaceManager>(e24,"workspace").SwitchPage("M",1);
  NativeMethods.TestBounds.Clear();
  Call(e24,"RunSyncCore0",0);
  bool parked24=NativeMethods.TestBounds.ContainsKey(1)&&NativeMethods.TestBounds[1].Left<-30000&&
    NativeMethods.TestBounds.ContainsKey(3)&&NativeMethods.TestBounds[3].Left<-30000;
  Call(e24,"SwitchMode",(object)LayoutMode.Cascade);
  Call(e24,"RunSyncCore0",0);
  int visible24=0;
  for(int i=1;i<=4;i++) if(NativeMethods.TestBounds.ContainsKey(i)&&NativeMethods.TestBounds[i].Left>=0&&
    NativeMethods.TestBounds[i].Right<=1920) visible24++;
  C("a24 выход из ленты: ВСЕ 4 окна на экране (парк размотан, никого на −32000)",
    parked24&&visible24==4);

  NativeMethods.TestParked=2;
  NativeMethods.TestBounds.Clear();
  Call(e24,"RunSyncCore0",0);
  bool iconic24=NativeMethods.TestBounds.ContainsKey(1)&&NativeMethods.TestBounds.ContainsKey(3)&&
    NativeMethods.TestBounds.ContainsKey(4)&&!NativeMethods.TestBounds.ContainsKey(2);
  C("a24 свёрнутое уважается: 3 карты, слоты живы (2 ждёт)",iconic24);
  NativeMethods.TestParked=0;
  Call(e24,"RunSyncCore0",0);
  C("a24 restore свёрнутого: карта на месте, НЕ в парке",
    NativeMethods.TestBounds.ContainsKey(2)&&NativeMethods.TestBounds[2].Left>=0&&
    NativeMethods.TestBounds[2].Right<=1920);
 }

 NativeMethods.TestReset(-1);
 {
  var e25=New();
  Set(e25,"syncScheduler",new SyncScheduler(5000));
  Set(e25,"heartbeatTimer",new Timer());
  Set(e25,"syntheticDragTimer",new Timer());
  Set(e25,"dropOverlay",new DropOverlayForm());
  Get<ModeController>(e25,"modeController").SetMode(LayoutMode.Ribbon);
  NativeMethods.TestEnumerated.AddRange(new List<long>{1,2,3});
  Call(e25,"RunSyncCore0",0);
  NativeMethods.TestEnumerated.Add(4);
  Call(e25,"RunSyncCore0",0);
  Get<WorkspaceManager>(e25,"workspace").SwitchPage("M",1);
  NativeMethods.TestBounds.Clear();
  Call(e25,"RunSyncCore0",0);
  NativeMethods.TestParked=1;
  Call(e25,"SwitchMode",(object)LayoutMode.Cascade);
  C("a25 restore-рект иконичного из парка поправлен (не −32000)",
    NativeMethods.TestBounds.ContainsKey(1)&&NativeMethods.TestBounds[1].Left>=0);
  NativeMethods.TestParked=0;
  NativeMethods.TestBounds.Clear();
  Call(e25,"RunSyncCore0",0);
  C("a25 вернутое окно видно на экране",
    NativeMethods.TestBounds.ContainsKey(1)&&NativeMethods.TestBounds[1].Left>=0&&
    NativeMethods.TestBounds[1].Right<=1920);
 }

 NativeMethods.TestReset(-1);
 {
  var e26=New();
  Set(e26,"syncScheduler",new SyncScheduler(5000));
  Set(e26,"heartbeatTimer",new Timer());
  Set(e26,"syntheticDragTimer",new Timer());
  Set(e26,"dropOverlay",new DropOverlayForm());
  var tb26=new TopBarController(e26);
  Set(e26,"topBar",tb26);

  C("a26 выключен по умолчанию (настройка)",!tb26.Enabled);
  tb26.SetEnabled(true);
  C("a26 включение: регистрация AppBar NEW→QUERYPOS→SETPOS по TOP-грани",
    NativeMethods.TestAppBarMsgs.Count==3&&NativeMethods.TestAppBarMsgs[0]==NativeMethods.ABM_NEW&&
    NativeMethods.TestAppBarMsgs[1]==NativeMethods.ABM_QUERYPOS&&NativeMethods.TestAppBarMsgs[2]==NativeMethods.ABM_SETPOS&&
    NativeMethods.TestAppBarEdges[2]==NativeMethods.ABE_TOP);
  C("a26 рект полосы: верх монитора, высота бара",
    NativeMethods.TestAppBarRects[2].Left==0&&NativeMethods.TestAppBarRects[2].Top==0&&
    NativeMethods.TestAppBarRects[2].Right==1920&&NativeMethods.TestAppBarRects[2].Bottom==TopBarForm.BarHeightPx);

  NativeMethods.TestEnumerated.Add(1);
  NativeMethods.TestFullscreen=1;
  int beforeBg26=NativeMethods.TestAppBarMsgs.Count;
  Call(e26,"RunSyncCore0",0);
  C("a26 фоновый фулскрин: бронь НЕ снимается (обои/оверлей не прячут бар)",
    NativeMethods.TestAppBarMsgs.Count==beforeBg26);
  NativeMethods.TestForeground=1;
  Call(e26,"RunSyncCore0",0);
  C("a26 фулскрин: бронь снята (ABM_REMOVE последним)",
    NativeMethods.TestAppBarMsgs.Count>beforeBg26&&NativeMethods.TestAppBarMsgs[NativeMethods.TestAppBarMsgs.Count-1]==NativeMethods.ABM_REMOVE);
  NativeMethods.TestForeground=0;
  int removeCount26=NativeMethods.TestAppBarMsgs.Count;
  NativeMethods.TestFullscreen=0;
  Call(e26,"RunSyncCore0",0);
  C("a26 выход из фулскрина: бронь возвращена (NEW→QUERYPOS→SETPOS)",
    NativeMethods.TestAppBarMsgs.Count==removeCount26+3&&
    NativeMethods.TestAppBarMsgs[removeCount26]==NativeMethods.ABM_NEW&&
    NativeMethods.TestAppBarMsgs[NativeMethods.TestAppBarMsgs.Count-1]==NativeMethods.ABM_SETPOS);

  Call(e26,"ToggleTopBar");
  C("a26 выключение: снято (ABM_REMOVE), больше не включен",
    !tb26.Enabled&&NativeMethods.TestAppBarMsgs[NativeMethods.TestAppBarMsgs.Count-1]==NativeMethods.ABM_REMOVE);

  Get<ModeController>(e26,"modeController").SetMode(LayoutMode.Cascade);
  NativeMethods.TestEnumerated.Clear();
  Call(e26,"RunSyncCore0",0);
  C("a26 окно бара не зачислено раскладкой",
    !NativeMethods.TestBounds.ContainsKey(tb26.GetHashCode()));
 }

 NativeMethods.TestReset(-1);
 {
  var e27=New();
  Set(e27,"syncScheduler",new SyncScheduler(5000));
  Set(e27,"heartbeatTimer",new Timer());
  Set(e27,"syntheticDragTimer",new Timer());
  Set(e27,"dropOverlay",new DropOverlayForm());
  Get<ModeController>(e27,"modeController").SetMode(LayoutMode.Ribbon);
  NativeMethods.TestEnumerated.AddRange(new List<long>{1,2,3});
  Call(e27,"RunSyncCore0",0);
  NativeMethods.TestEnumerated.Add(4);
  Call(e27,"RunSyncCore0",0);
  bool jump27=(bool)Call(e27,"TopBarJumpToPage","M",0);
  C("a27 прыжок на страницу 0: 1,2,3 на экране, 4 запаркована",
    jump27&&NativeMethods.TestBounds.ContainsKey(1)&&NativeMethods.TestBounds[1].Left>=0&&
    NativeMethods.TestBounds.ContainsKey(4)&&NativeMethods.TestBounds[4].Left<-30000);
  jump27=(bool)Call(e27,"TopBarJumpToPage","M",1);
  C("a27 прыжок на страницу 1: её окно на экран, страница 0 запаркована",
    jump27&&NativeMethods.TestBounds.ContainsKey(4)&&NativeMethods.TestBounds[4].Left>=0&&
    NativeMethods.TestBounds.ContainsKey(1)&&NativeMethods.TestBounds[1].Left<-30000);
  jump27=(bool)Call(e27,"TopBarJumpToPage","M",0);
  C("a27 прыжок обратно: 1,2,3 на экране, 4 в парке",
    jump27&&NativeMethods.TestBounds.ContainsKey(1)&&NativeMethods.TestBounds[1].Left>=0&&
    NativeMethods.TestBounds.ContainsKey(4)&&NativeMethods.TestBounds[4].Left<-30000);

  NativeMethods.TestParkedWindows.Add(4);
  Call(e27,"RunSyncCore0",0);
  jump27=(bool)Call(e27,"TopBarJumpToPage","M",1);
  C("a27 слепая страница — отказ пейджера (контур честно молчит)",
    jump27==false&&NativeMethods.TestBounds.ContainsKey(1)&&NativeMethods.TestBounds[1].Left>=0);
 }

 NativeMethods.TestReset(-1);
 {
  var e28=New();
  Set(e28,"syncScheduler",new SyncScheduler(5000));
  Set(e28,"heartbeatTimer",new Timer());
  Set(e28,"syntheticDragTimer",new Timer());
  Set(e28,"dropOverlay",new DropOverlayForm());
  var mode28=Get<ModeController>(e28,"modeController");
  var ws28=Get<WorkspaceManager>(e28,"workspace");
  mode28.SetMode(LayoutMode.Cascade);
  NativeMethods.TestEnumerated.AddRange(new List<long>{1,2,3,4});
  Random rng28=new Random(31415);
  LayoutMode[] modes28={LayoutMode.Tiling,LayoutMode.Cascade,LayoutMode.Ribbon,LayoutMode.Off};
  int violations28=0; string trace28="";
  for(int round28=0;round28<300&&violations28<6;round28++)
  {
    int op28=rng28.Next(9);
    string act28="r"+round28+":op"+op28;
    if(op28<=1)
    {
      LayoutMode target28=modes28[rng28.Next(4)];
      if(target28!=mode28.CurrentMode) Call(e28,"SwitchMode",(object)target28);
      act28+="->"+target28;
    }
    else if(op28==2){NativeMethods.TestParked=1+rng28.Next(4);act28+=" min";}
    else if(op28==3){NativeMethods.TestParked=0;act28+=" restore";}
    else if(op28==4)
    {
      if(NativeMethods.TestHidden==0){NativeMethods.TestHidden=1+rng28.Next(4);act28+=" tray#"+NativeMethods.TestHidden;}
      else{NativeMethods.TestHidden=0;act28+=" show";}
    }
    else if(op28==5){NativeMethods.TestForeground=1+rng28.Next(4);act28+=" fg#"+NativeMethods.TestForeground;}
    else if(op28==6)
    {
      long w28=1+rng28.Next(4);
      NativeMethods.TestBounds[w28]=new RectI(50,50,850,650);
      act28+=" war#"+w28;
    }
    else if(op28>=7)
    {
      long w28=1+rng28.Next(4);
      if(NativeMethods.TestParked==0&&NativeMethods.TestHidden==0&&mode28.CurrentMode!=LayoutMode.Off)
      {
        NativeMethods.TestMouseDown=true;
        Call(e28,"WinEventProc",IntPtr.Zero,NativeMethods.EVENT_SYSTEM_MOVESIZESTART,new IntPtr(w28),0,0,(uint)0,(uint)0);
        if(NativeMethods.TestBounds.ContainsKey(w28)) NativeMethods.TestBounds[w28]=new RectI(300,200,1000,800);
        Call(e28,"WinEventProc",IntPtr.Zero,NativeMethods.EVENT_OBJECT_LOCATIONCHANGE,new IntPtr(w28),0,0,(uint)0,(uint)0);
        Call(e28,"WinEventProc",IntPtr.Zero,NativeMethods.EVENT_SYSTEM_MOVESIZEEND,new IntPtr(w28),0,0,(uint)0,(uint)0);
        NativeMethods.TestMouseDown=false;
        act28+=" drag#"+w28;
      }
    }
    Call(e28,"RunSyncCore0",0);
    Call(e28,"RunSyncCore0",0);
    LayoutMode m28=mode28.CurrentMode;
    for(int w28=1;w28<=4;w28++)
    {
      if(!NativeMethods.TestEnumerated.Contains((long)w28)||m28==LayoutMode.Off) continue;
      bool iconic28=NativeMethods.TestParked==w28||NativeMethods.TestParkedWindows.Contains((long)w28);
      bool hidden28=NativeMethods.TestHidden==w28;
      bool enrolled28=ws28.ContainsWindow(w28);
      RectI b28; bool placed28=NativeMethods.TestBounds.TryGetValue((long)w28,out b28);
      if(iconic28||hidden28)
      {
        if(!enrolled28){violations28++;trace28+=act28+" AMNESIA#"+w28+"(parked="+iconic28+",hidden="+hidden28+",prevMode="+mode28.CurrentMode+")";;}
        continue;
      }
      if(m28==LayoutMode.Cascade||m28==LayoutMode.Tiling)
      {
        if(!(placed28&&b28.Left>=0&&b28.Right<=1920&&b28.Top>=0&&b28.Bottom<=1040))
        {violations28++;trace28+=act28+" unplaced#"+w28+";";}
      }
      else if(m28==LayoutMode.Ribbon)
      {
        if(!(placed28&&((b28.Left>=0&&b28.Right<=1920)||b28.Left<-30000)))
        {violations28++;trace28+=act28+" no-slot#"+w28+";";}
      }
    }
  }
  C("a28 кольцевой аудит: 300 раундов, ноль выпадений ("+trace28+")",violations28==0);
 }

 NativeMethods.TestReset(-1);
 {
  var e29=New();
  Set(e29,"syncScheduler",new SyncScheduler(5000));
  Set(e29,"heartbeatTimer",new Timer());
  Set(e29,"syntheticDragTimer",new Timer());
  Set(e29,"dropOverlay",new DropOverlayForm());
  Get<ModeController>(e29,"modeController").SetMode(LayoutMode.Cascade);
  NativeMethods.TestEnumerated.AddRange(new List<long>{1,2,3,4});
  Call(e29,"RunSyncCore0",0);
  RectI before29; NativeMethods.TestBounds.TryGetValue(2,out before29);
  NativeMethods.TestBounds[2]=new RectI(50,50,850,650);
  var sentAt29=Get<Dictionary<long,long>>(e29,"syncSentAt");
  if(sentAt29.ContainsKey(2)) sentAt29[2]-=100000;
  Call(e29,"RunSyncCore0",0);
  RectI after29; bool healed29=NativeMethods.TestBounds.TryGetValue(2,out after29);
  C("a29 война позиций: resend вернул карту на слот (не в «дом» приложения)",
    healed29&&after29.ApproxEquals(before29,2));
 }

 NativeMethods.TestReset(-1);
 {
  var e30=New();
  Set(e30,"syncScheduler",new SyncScheduler(5000));
  Set(e30,"heartbeatTimer",new Timer());
  Set(e30,"syntheticDragTimer",new Timer());
  Set(e30,"dropOverlay",new DropOverlayForm());
  Get<ModeController>(e30,"modeController").SetMode(LayoutMode.Cascade);
  NativeMethods.TestEnumerated.AddRange(new List<long>{1,2,3,4});
  Call(e30,"RunSyncCore0",0);
  RectI slot2_30; NativeMethods.TestBounds.TryGetValue(2,out slot2_30);
  NativeMethods.TestHidden=2;
  Call(e30,"RunSyncCore0",0);
  C("a30 скрытое: слот жив (не забыто)",
    Get<WorkspaceManager>(e30,"workspace").ContainsWindow(2));
  NativeMethods.TestHidden=0;
  Call(e30,"RunSyncCore0",0);
  RectI back2_30; bool backOk30=NativeMethods.TestBounds.TryGetValue(2,out back2_30);
  C("a30 возврат из трея: НА СВОЙ слот, стопка не пересобрана",
    backOk30&&back2_30.ApproxEquals(slot2_30,2)&&NativeMethods.TestBounds.ContainsKey(1)&&
    NativeMethods.TestBounds.ContainsKey(3)&&NativeMethods.TestBounds.ContainsKey(4));
 }

 NativeMethods.TestReset(-1);
 {
  var e31=New();
  Set(e31,"syncScheduler",new SyncScheduler(5000));
  Set(e31,"heartbeatTimer",new Timer());
  Set(e31,"syntheticDragTimer",new Timer());
  Set(e31,"dropOverlay",new DropOverlayForm());
  Get<ModeController>(e31,"modeController").SetMode(LayoutMode.Cascade);
  NativeMethods.TestEnumerated.AddRange(new List<long>{1,2,3,4});
  Call(e31,"RunSyncCore0",0);
  NativeMethods.TestHidden=4;
  Call(e31,"RunSyncCore0",0);
  Call(e31,"SwitchMode",(object)LayoutMode.Tiling);
  C("a31 скрытое переживает смену режима: владение живо (не чужик)",
    Get<WorkspaceManager>(e31,"workspace").ContainsWindow(4));
  NativeMethods.TestParked=2;
  Call(e31,"RunSyncCore0",0);
  Call(e31,"SwitchMode",(object)LayoutMode.Cascade);
  C("a31 свёрнутое переживает смену режима: владение живо",
    Get<WorkspaceManager>(e31,"workspace").ContainsWindow(2)&&
    Get<WorkspaceManager>(e31,"workspace").ContainsWindow(4));
  NativeMethods.TestHidden=0;NativeMethods.TestParked=0;
  Call(e31,"RunSyncCore0",0);
  int placed31=0;
  for(int i=1;i<=4;i++) if(NativeMethods.TestBounds.ContainsKey(i)&&NativeMethods.TestBounds[i].Left>=0&&
    NativeMethods.TestBounds[i].Right<=1920) placed31++;
  C("a31 все ожили — все 4 в раскладке, никто не новичок-чужак",placed31==4);
 }

 NativeMethods.TestReset(-1);
 {
  var e32=New();
  Set(e32,"syncScheduler",new SyncScheduler(5000));
  Set(e32,"heartbeatTimer",new Timer());
  Set(e32,"syntheticDragTimer",new Timer());
  Set(e32,"dropOverlay",new DropOverlayForm());
  Get<Settings>(e32,"settings").TopBarEnabled=true;
  var ctrl32=new TopBarController(e32);
  Set(e32,"topBar",ctrl32);
  Get<ModeController>(e32,"modeController").SetMode(LayoutMode.Tiling);
  NativeMethods.TestEnumerated.AddRange(new List<long>{1,2,3});

  NativeMethods.TestEnumerated.Add(9);
  NativeMethods.TestFullscreen=9;
  NativeMethods.TestClassNames[9]="Progman";
  Call(e32,"RunSyncCore0",0);
  var yielded32=Get<Dictionary<string,bool>>(ctrl32,"yielded");
  C("a32 стол (Progman) — бар НЕ уступает: бронь жива",
    !yielded32.ContainsKey("M")||!yielded32["M"]);

  NativeMethods.TestEnumerated.Add(5);
  NativeMethods.TestFullscreen=5;
  NativeMethods.TestClassNames[5]="Chrome_WidgetWin_1";
  NativeMethods.TestForeground=5;
  Call(e32,"RunSyncCore0",0);
  C("a32 игра — бар уступает экран",yielded32.ContainsKey("M")&&yielded32["M"]);

  NativeMethods.TestFullscreen=0;
  NativeMethods.TestForeground=0;
  NativeMethods.TestEnumerated.Remove(5);
  Call(e32,"RunSyncCore0",0);
  C("a32 игра вышла — бар вернулся на место",
    !yielded32.ContainsKey("M")||!yielded32["M"]);
 }

 NativeMethods.TestReset(-1);
 {
  var e33=New();
  Set(e33,"syncScheduler",new SyncScheduler(5000));
  Set(e33,"heartbeatTimer",new Timer());
  Set(e33,"syntheticDragTimer",new Timer());
  Set(e33,"dropOverlay",new DropOverlayForm());
  Get<ModeController>(e33,"modeController").SetMode(LayoutMode.Cascade);
  NativeMethods.TestEnumerated.AddRange(new List<long>{1,2,3,4});
  Call(e33,"RunSyncCore0",0);
  NativeMethods.TestParked=3;
  Call(e33,"RunSyncCore0",0);
  var ws33=Get<WorkspaceManager>(e33,"workspace");
  int pos3Before=ws33.CascadeStackOrder("M").IndexOf(3);
  NativeMethods.TestPointMonitors[50000000+500]=1;
  Call(e33,"HandleCascadeWheel",120,500,500);
  int pos3After=ws33.CascadeStackOrder("M").IndexOf(3);
  C("a33 свёрнутая карта держит слот (мёртвых шагов колеса нет)",
    pos3After==pos3Before);

  var eB=New();
  Set(eB,"syncScheduler",new SyncScheduler(5000));
  Set(eB,"heartbeatTimer",new Timer());
  Set(eB,"syntheticDragTimer",new Timer());
  Set(eB,"dropOverlay",new DropOverlayForm());
  Get<ModeController>(eB,"modeController").SetMode(LayoutMode.Cascade);
  NativeMethods.TestEnumerated.AddRange(new List<long>{1,2,3,4});
  NativeMethods.TestForeground=0;
  Call(eB,"RunSyncCore0",0);
  NativeMethods.TestParked=3;
  Call(eB,"RunSyncCore0",0);
  NativeMethods.TestPointMonitors[50000000+500]=1;
  Call(eB,"HandleCascadeWheel",120,500,500);
  var orderB=Get<WorkspaceManager>(eB,"workspace").CascadeStackOrder("M");
  var eC=New();
  Set(eC,"syncScheduler",new SyncScheduler(5000));
  Set(eC,"heartbeatTimer",new Timer());
  Set(eC,"syntheticDragTimer",new Timer());
  Set(eC,"dropOverlay",new DropOverlayForm());
  Get<ModeController>(eC,"modeController").SetMode(LayoutMode.Cascade);
  NativeMethods.TestEnumerated.AddRange(new List<long>{1,2,3,4});
  NativeMethods.TestForeground=0;
  Call(eC,"RunSyncCore0",0);
  NativeMethods.TestParked=3;
  Call(eC,"RunSyncCore0",0);
  var wsC=Get<WorkspaceManager>(eC,"workspace");
  wsC.CascadeRotate("M",-1);
  var orderC=wsC.CascadeStackOrder("M");
  bool same=true;
  if(orderB.Count!=orderC.Count) same=false;
  for(int i=0;same&&i<orderB.Count;i++)
    if(orderB[i]!=orderC[i]) same=false;
  C("a33 колесо ≡ стрелки: один глагол — стеки одинаковы",same);
 }

 NativeMethods.TestReset(-1);
 {
  var e41=New();
  Set(e41,"syncScheduler",new SyncScheduler(5000));
  Set(e41,"heartbeatTimer",new Timer());
  Set(e41,"syntheticDragTimer",new Timer());
  Set(e41,"dropOverlay",new DropOverlayForm());
  Get<ModeController>(e41,"modeController").SetMode(LayoutMode.Cascade);

  NativeMethods.TestMonitors.Add(new NativeMethods.RECT{Left=0,Top=0,Right=1920,Bottom=1040});
  NativeMethods.TestMonitors.Add(new NativeMethods.RECT{Left=1920,Top=0,Right=2920,Bottom=1040});
  NativeMethods.TestEnumerated.AddRange(new List<long>{1,2,3,4,5,6});
  for(long id=1;id<=6;id++)
    NativeMethods.TestStyles[id]=NativeMethods.WS_POPUP|NativeMethods.WS_CAPTION|NativeMethods.WS_THICKFRAME|0x10000000;
  NativeMethods.TestForeground=1;
  NativeMethods.TestPointMonitors[900*100000+500]=1;
  Call(e41,"RunSyncCore0",0);
  var ws41=Get<WorkspaceManager>(e41,"workspace");
  var mon41=NativeMethods.EnumerateMonitors();
  var map41=new Dictionary<string,MonitorSpec>();
  foreach(MonitorSpec m41 in mon41) map41[m41.Id]=m41;
  bool kept=true, membersStable=true, depthsUnique=true, rotated=true;
  long prevLeft1=-1;
  for(int k=0;k<12;k++)
  {
    System.Threading.Thread.Sleep(90);
    Call(e41,"HandleCascadeWheel",-120,900,500);
    Call(e41,"RunSyncCore0",0);
    var alive41=new HashSet<long>();
    var specs41=(List<WindowSpec>)Call(e41,"CollectEligibleWindows",map41,alive41);
    if(specs41==null||specs41.Count!=6) kept=false;
    int members41=ws41.CascadeStackOrder("M").Count+ws41.CascadeStackOrder("N").Count;
    if(members41!=6) membersStable=false;
    var offs41=new HashSet<int>();
    for(long id=1;id<=6;id++){RectI b41;if(NativeMethods.TestBounds.TryGetValue(id,out b41))offs41.Add(b41.Left);}
    if(offs41.Count!=6) depthsUnique=false;
    RectI bb41;if(NativeMethods.TestBounds.TryGetValue(1,out bb41))
      if(k>0&&bb41.Left==prevLeft1) rotated=false;
    if(NativeMethods.TestBounds.TryGetValue(1,out bb41)) prevLeft1=bb41.Left;
  }
  C("a41 popup-caption: сбор не теряет карты — «стопка не уменьшается» (12 шагов, 2 круга)",kept);
  C("a41 стеки: 6 членов живут (пересборка «по кругу» не срабатывает)",membersStable);
  C("a41 глубины уникальны и передняя уезжает",depthsUnique&&rotated);
 }

 NativeMethods.TestReset(-1);
 {
  var e43=New();
  Set(e43,"syncScheduler",new SyncScheduler(5000));
  Set(e43,"heartbeatTimer",new Timer());
  Set(e43,"syntheticDragTimer",new Timer());
  Set(e43,"dropOverlay",new DropOverlayForm());
  Get<ModeController>(e43,"modeController").SetMode(LayoutMode.Cascade);
  NativeMethods.TestMonitors.Clear();
  NativeMethods.TestMonitors.Add(new NativeMethods.RECT { Left = 0, Top = 0, Right = 1920, Bottom = 1040 });
  NativeMethods.TestMonitors.Add(new NativeMethods.RECT { Left = 1920, Top = 0, Right = 2920, Bottom = 1040 });
  NativeMethods.TestEnumerated.AddRange(new List<long>{1,2,3,4,5});
  NativeMethods.TestPointMonitors[2400*100000+300]=2;
  NativeMethods.TestForeground=1;
  Call(e43,"RunSyncCore0",0);
  var ws43=Get<WorkspaceManager>(e43,"workspace");
  bool start43=ws43.CascadeStackOrder("M").Count==5;
  Call(e43,"WinEventProcCore",IntPtr.Zero,NativeMethods.EVENT_SYSTEM_MOVESIZESTART,new IntPtr(5),0,0,(uint)0,(uint)0);
  bool latch43=Get<bool>(e43,"isUserInteracting");
  NativeMethods.TestBounds[5]=new RectI(2000,0,2800,600);
  Call(e43,"WinEventProcCore",IntPtr.Zero,NativeMethods.EVENT_OBJECT_LOCATIONCHANGE,new IntPtr(5),0,0,(uint)0,(uint)0);
  Call(e43,"WinEventProcCore",IntPtr.Zero,NativeMethods.EVENT_SYSTEM_MOVESIZEEND,new IntPtr(5),0,0,(uint)0,(uint)0);
  bool unlatch43=!Get<bool>(e43,"isUserInteracting");

  NativeMethods.TestForeground=5;
  Call(e43,"RunSyncCore0",0);
  bool pinned43=ws43.CascadeStackOrder("M").Count==4&&ws43.CascadeStackOrder("N").Count==1&&
    ws43.CascadeStackOrder("N")[0]==5;
  RectI after43; NativeMethods.TestBounds.TryGetValue(5,out after43);
  bool applied43=after43.Left==1920&&after43.Width==1000;

  Call(e43,"RunSyncCore0",0);
  bool stable43=ws43.CascadeStackOrder("N")[0]==5&&ws43.CascadeStackOrder("M").Count==4;

  NativeMethods.TestBounds[2]=new RectI(2100,100,2600,500);
  NativeMethods.TestForeground=1;
  Call(e43,"RunSyncCore0",0);
  bool adopted43=ws43.CascadeStackOrder("M").Count==3&&ws43.CascadeStackOrder("N").Count==2&&
    ws43.CascadeStackOrder("N")[0]==2;
  C("a43 каскад-драг: защёлка жеста ставится ХУКОМ (проводка, не только глагол)",start43&&latch43);
  C("a43 перенос: жест → синк → 5 задней картой N, применено, защёлка снята",
    pinned43&&applied43&&unlatch43);
  C("a43 фокус перетащенного НЕ поднимает его (B09), стоящий фокус стабилен",stable43);
  C("a43 OS-перенос без жеста принят тем же правилом (R4: Win+Shift/«Переместить»)",adopted43);
 }

 NativeMethods.TestReset(-1);
 {
  var e44=New();
  Set(e44,"syncScheduler",new SyncScheduler(5000));
  Set(e44,"heartbeatTimer",new Timer());
  Set(e44,"syntheticDragTimer",new Timer());
  Set(e44,"dropOverlay",new DropOverlayForm());
  Get<ModeController>(e44,"modeController").SetMode(LayoutMode.Tiling);
  NativeMethods.TestEnumerated.AddRange(new List<long>{1,2});
  NativeMethods.TestCloaked=2;
  var mons44=NativeMethods.EnumerateMonitors();
  var map44=new Dictionary<string,MonitorSpec>();
  foreach(var m44 in mons44) map44[m44.Id]=m44;
  var specs44=(List<WindowSpec>)Call(e44,"CollectEligibleWindows",map44,new HashSet<long>());
  bool ghostSkipped=specs44==null||specs44.Count==1;
  var ws44=Get<WorkspaceManager>(e44,"workspace");
  ws44.SyncTiling(mons44,new List<WindowSpec>{
    new WindowSpec(2,"M",300,200,new RectI(100,100,400,300),WindowState.Normal,101)},2);
  bool enrolledBefore44=ws44.ContainsWindow(2);
  var specs44b=(List<WindowSpec>)Call(e44,"CollectEligibleWindows",map44,new HashSet<long>());
  bool kept44=false;
  if(specs44b!=null) foreach(var s44 in specs44b) if(s44.Id==2&&s44.State==WindowState.Cloaked) kept44=true;
  C("a44 cloaked-новичок НЕ зачисляется (пустой стол без «0/6»)",ghostSkipped);
  C("a44 зачисленный cloaked держит слот (D3: амнезия жива)",enrolledBefore44&&kept44);
 }

 {
  Rectangle chip;Rectangle undo;Rectangle ovl;List<Rectangle> cells;
  TopBarForm.ComputeBarLayout(1920,32,80,90,3,false,0,out chip,out undo,out ovl,out cells);
  bool t3=chip.Right==8+80+34&&undo.Width==0&&ovl.Width==0&&cells.Count==3&&
    cells[0].Left==chip.Right+10+90+12&&cells[2].Right<=1920-8&&
    cells[1].Left==cells[0].Left+30;
  TopBarForm.ComputeBarLayout(1920,32,80,90,3,true,2,out chip,out undo,out ovl,out cells);
  bool t3b=undo.Left==1920-24-10&&ovl.Left==1920-10-24-4-32&&cells[2].Right<ovl.Left-4;
  C("a45 T3 раскладка бара: чип→состояние→ячейки монотонно, без ↺ — без зарезервированного места",t3);
  C("a45 T3 с ↺/⚠N: ячейки ДО правого края, порядок согласован",t3b);

  TopBarForm.ComputeBarLayout(320,32,200,60,6,true,1,out chip,out undo,out ovl,out cells);
  bool t4=undo.Width>0&&ovl.Width>0;
  for(int i=0;i<cells.Count;i++)
  {
   if(cells[i].Width>0&&(cells[i].Right>undo.Left-4||cells[i].Right>ovl.Left-4)) t4=false;
   if(cells[i].Width>0&&cells[i].Left<chip.Right) t4=false;
  }
  bool hidden=true;
  for(int i=0;i<cells.Count;i++) if(cells[i].Width==0) hidden=false;
  C("a45 T4 узкий монитор: не влезшие ячейки — Empty (не видны и не кликаются), ↺/⚠N целы",t4&&!hidden);

  NativeMethods.TestReset(-1);
  {
   var e45=New();
   Set(e45,"syncScheduler",new SyncScheduler(5000));
   Set(e45,"heartbeatTimer",new Timer());
   Set(e45,"syntheticDragTimer",new Timer());
   Set(e45,"dropOverlay",new DropOverlayForm());
   Get<ModeController>(e45,"modeController").SetMode(LayoutMode.Tiling);
   NativeMethods.TestEnumerated.Add(1);
   NativeMethods.TestForeground=1;
   Call(e45,"RunSyncCore0",0);
   var ws45=Get<WorkspaceManager>(e45,"workspace");
   bool member45=ws45.ContainsWindow(1);
   NativeMethods.TestNCHit=10;
   Call(e45,"WinEventProcCore",IntPtr.Zero,NativeMethods.EVENT_SYSTEM_MOVESIZESTART,new IntPtr(1),0,0,(uint)0,(uint)0);
   bool resizeIntent45=Get<bool>(e45,"grabIsResizeIntent");
   Call(e45,"CancelActiveInteraction",new object[0]);
   NativeMethods.TestNCHit=1;
   Call(e45,"WinEventProcCore",IntPtr.Zero,NativeMethods.EVENT_SYSTEM_MOVESIZESTART,new IntPtr(1),0,0,(uint)0,(uint)0);
   bool moveIntent45=!Get<bool>(e45,"grabIsResizeIntent");
   Call(e45,"CancelActiveInteraction",new object[0]);
   C("a45 T13 захват границы = ресайз (B06: код HT* из res), захват тела = перенос",
     member45&&resizeIntent45&&moveIntent45);
  }
 }

 NativeMethods.TestReset(-1);
 {
  C("a34 дефолт: WorkspaceManager 30",new WorkspaceManager().RibbonMinRatio==30);
  C("a34 дефолт: Settings 30",new Settings().RibbonMinRatio==30);
  Settings m1=Settings.Parse("version=1\r\nribbon_min_ratio=20\r\n");
  C("a34 миграция v1: старый дефолт 20 → 30 (никем не выбранный)",m1.RibbonMinRatio==30&&m1.IniVersion==2);
  Settings m2=Settings.Parse("version=2\r\nribbon_min_ratio=20\r\n");
  C("a34 v2: явный выбор 20 НЕ трогается",m2.RibbonMinRatio==20);
  Settings m3=Settings.Parse("version=1\r\nribbon_min_ratio=17\r\n");
  C("a34 v1 с явным 17: выбор уважается (только старый дефолт мигрирует)",m3.RibbonMinRatio==17);
 }

 NativeMethods.TestReset(-1);
 {
  var e35=New();
  Set(e35,"syncScheduler",new SyncScheduler(5000));
  Set(e35,"heartbeatTimer",new Timer());
  Set(e35,"syntheticDragTimer",new Timer());
  Set(e35,"dropOverlay",new DropOverlayForm());
  Get<Settings>(e35,"settings").TopBarEnabled=true;
  var ctrl35=new TopBarController(e35);
  Set(e35,"topBar",ctrl35);
  Get<ModeController>(e35,"modeController").SetMode(LayoutMode.Ribbon);
  for(int i=1;i<=11;i++) NativeMethods.TestEnumerated.Add(i);
  Call(e35,"RunSyncCore0",0);
  var ws35=Get<WorkspaceManager>(e35,"workspace");
  int pages35a=ws35.GetRibbonPager("M").Count;
  C("a35 11 окон → страниц больше одной (ёмкость 3 активных)",pages35a>=2);

  for(int i=4;i<=11;i++) NativeMethods.TestEnumerated.Remove(i);
  Call(e35,"RunSyncCore0",0);
  C("a35 домен: опустевшие страницы удалены из ленты",ws35.GetRibbonPager("M").Count==1);
  TopBarForm bar35=Get<Dictionary<string,TopBarForm>>(ctrl35,"bars")["M"];
  object cells35=typeof(TopBarForm).GetField("pageCells",flags).GetValue(bar35);
  int formCells35=((System.Collections.ICollection)cells35).Count;
  C("a35 форма: пейджер сжался (мёртвой ячейки нет)",formCells35==1);
 }

 NativeMethods.TestReset(-1);
 {
  var e49=New();
  Set(e49,"syncScheduler",new SyncScheduler(5000));
  Set(e49,"heartbeatTimer",new Timer());
  Set(e49,"syntheticDragTimer",new Timer());
  Set(e49,"dropOverlay",new DropOverlayForm());
  Get<Settings>(e49,"settings").TopBarEnabled=true;
  var ctrl49=new TopBarController(e49);
  Set(e49,"topBar",ctrl49);
  Get<ModeController>(e49,"modeController").SetMode(LayoutMode.Ribbon);
  for(int i=1;i<=23;i++) NativeMethods.TestEnumerated.Add(i);
  Call(e49,"RunSyncCore0",0);
  var ws49=Get<WorkspaceManager>(e49,"workspace");
  int pages49=ws49.GetRibbonPager("M").Count;
  C("a49 23 окна → много страниц (ёмкость 3)",pages49>3);

  var layout49=PagerModel.Compute(pages49,0,3);
  bool hasRight49=false;
  for(int i=0;i<layout49.Count;i++) if(layout49[i].IsEllipsis&&!layout49[i].EllipsisLeft) hasRight49=true;
  C("a49 пагинация: первая порция + правый «...» (модель, 3 слота)",hasRight49);

  ctrl49.PageEllipsis("M",1);
  int act1_49, tot49;
  ws49.TryGetRibbonPageStats("M",out act1_49,out tot49);
  int ofs49=0;
  var ofsDict49=Get<Dictionary<string,int>>(ctrl49,"windowOfs");
  ofsDict49.TryGetValue("M",out ofs49);
  C("a49 клик правого «...»: активная = первый скрытый (страница порции 2)",
    act1_49-1==Math.Min(0+PagerModel.MaxVisible(pages49,9),pages49-1)&&ofs49>0,
    "act="+act1_49+" ofs="+ofs49);

  ctrl49.PageEllipsis("M",-1);
  ws49.TryGetRibbonPageStats("M",out act1_49,out tot49);
  ofsDict49.TryGetValue("M",out ofs49);
  C("a49 клик левого «...»: порция вернулась, активная — первая скрытая слева",
    act1_49-1==0&&ofs49==0,"act="+act1_49+" ofs="+ofs49);

  var layoutB49=PagerModel.Compute(pages49,ofs49,9);
  C("a49 после возврата: левый «...» исчез (порция 1 без скрытых слева)",layoutB49.Count>0&&!layoutB49[0].IsEllipsis);

  var layoutC49=PagerModel.Compute(5,0,9);
  C("a49 все влезли — ни одного «...»",layoutC49.Count==5&&layoutC49[0].PageIndex==0&&!layoutC49[0].IsEllipsis);
 }

 NativeMethods.TestReset(-1);
 {
  var e50=New();
  Set(e50,"syncScheduler",new SyncScheduler(5000));
  Set(e50,"heartbeatTimer",new Timer());
  Set(e50,"syntheticDragTimer",new Timer());
  Set(e50,"dropOverlay",new DropOverlayForm());
  Get<ModeController>(e50,"modeController").SetMode(LayoutMode.Cascade);
  NativeMethods.TestEnumerated.AddRange(new List<long>{1,2,3});
  NativeMethods.TestForeground=1;
  Call(e50,"RunSyncCore0",0);
  var ws50=Get<WorkspaceManager>(e50,"workspace");
  C("a50 вход: 3 карты в стопке",ws50.CascadeStackOrder("M").Count==3);

  NativeMethods.TestParked=2;
  Call(e50,"RunSyncCore0",0);
  C("a50 свернутая карта держится в стопке (монитор жив)",ws50.CascadeStackOrder("M").Count==3);

  NativeMethods.TestInvalidMonitor=2;
  Call(e50,"RunSyncCore0",0);
  int after50=ws50.CascadeStackOrder("M").Count;
  C("a50 свернутая карта с недоступным монитором НЕ вылетает из стопки (деградация beta8)",after50==3,
    "count="+after50);
  NativeMethods.TestInvalidMonitor=0;
  Call(e50,"RunSyncCore0",0);
  C("a50 монитор вернулся — карта на месте, стопка цел",ws50.CascadeStackOrder("M").Count==3);
 }

 NativeMethods.TestReset(-1);
 {
  var e36=New();
  Set(e36,"syncScheduler",new SyncScheduler(5000));
  Set(e36,"heartbeatTimer",new Timer());
  Set(e36,"syntheticDragTimer",new Timer());
  Set(e36,"dropOverlay",new DropOverlayForm());
  Get<ModeController>(e36,"modeController").SetMode(LayoutMode.Cascade);
  NativeMethods.TestEnumerated.AddRange(new List<long>{1,2,3});
  Call(e36,"RunSyncCore0",0);
  var ws36=Get<WorkspaceManager>(e36,"workspace");
  C("a36 верхнее окно = ПЕРЕДНЯЯ карта (макс-слот)",
    ws36.GetCascadeFrontId("M")==1);
 }

 NativeMethods.TestReset(-1);
 {
  var e37=New();
  Set(e37,"syncScheduler",new SyncScheduler(5000));
  Set(e37,"heartbeatTimer",new Timer());
  Set(e37,"syntheticDragTimer",new Timer());
  Set(e37,"dropOverlay",new DropOverlayForm());
  Get<ModeController>(e37,"modeController").SetMode(LayoutMode.Cascade);
  NativeMethods.TestEnumerated.AddRange(new List<long>{1,2,3});
  NativeMethods.TestForeground=1;
  Call(e37,"RunSyncCore0",0);
  var ws37=Get<WorkspaceManager>(e37,"workspace");
  long frontBefore37=ws37.GetCascadeFrontId("M");
  C("a37 вход: сфокусированное окно — передняя карта",frontBefore37==1);
  Call(e37,"CascadeKeyRotate",1);
  long frontAfter37=ws37.GetCascadeFrontId("M");
  C("a37 ротация сменила переднюю карту",frontAfter37!=frontBefore37&&frontAfter37!=0);

  NativeMethods.TestForeground=frontBefore37;
  Call(e37,"RunSyncCore0",0);
  C("a37 стоящий старый фокус в окне фриза не возвращает старого переднего",
    ws37.GetCascadeFrontId("M")==frontAfter37);
  NativeMethods.TestForeground=frontAfter37;
  Call(e37,"RunSyncCore0",0);
  C("a37 фокус на новом переднем: стабилен",
    ws37.GetCascadeFrontId("M")==frontAfter37);
  Set(e37,"CascadeRotateFreezeUntilMs",0L);
  Call(e37,"RunSyncCore0",0);
  C("a37 после фриза фокус на переднем не двигает стек",
    ws37.GetCascadeFrontId("M")==frontAfter37);
  NativeMethods.TestForeground=frontBefore37;
  Call(e37,"WinEventProc",IntPtr.Zero,NativeMethods.EVENT_SYSTEM_FOREGROUND,new IntPtr(frontBefore37),0,0,(uint)0,(uint)0);
  Call(e37,"RunSyncCore0",0);
  C("a37 клик по шапке поднимает окно (foreground-хук → CascadeMoveToFront)",
    ws37.GetCascadeFrontId("M")==frontBefore37);
 }

 NativeMethods.TestReset(-1);
 {
  var e38=New();
  Set(e38,"syncScheduler",new SyncScheduler(5000));
  Set(e38,"heartbeatTimer",new Timer());
  Set(e38,"syntheticDragTimer",new Timer());
  Set(e38,"dropOverlay",new DropOverlayForm());
  Get<ModeController>(e38,"modeController").SetMode(LayoutMode.Cascade);
  NativeMethods.TestEnumerated.AddRange(new List<long>{1,2,3});
  Call(e38,"RunSyncCore0",0);
  NativeMethods.TestForeground=1;
  Call(e38,"CascadeKeyRotate",1);
  Set(e38,"CascadeRotateFreezeUntilMs",0L);
  Set(e38,"syncSentAt",new Dictionary<long,long>());
  NativeMethods.TestBounds.Clear();
  NativeMethods.TestFailure=3;
  Call(e38,"RunSyncCore0",0);
  int step38=NativeMethods.GetCascadeStepPx();
  C("a38 фолбэк: геометрия применена (задняя — полный рект, шаги целы)",
    NativeMethods.TestBounds.ContainsKey(1)&&NativeMethods.TestBounds[1].Left==0&&
    NativeMethods.TestBounds[1].Width==1920&&
    NativeMethods.TestBounds.ContainsKey(3)&&NativeMethods.TestBounds[3].Left==step38&&
    NativeMethods.TestBounds.ContainsKey(2)&&NativeMethods.TestBounds[2].Left==2*step38);
  long front38=Get<WorkspaceManager>(e38,"workspace").GetCascadeFrontId("M");
  bool z38=NativeMethods.TestSetPosAfter.Count==9;
  for(int p38=0;p38<3&&z38;p38++)
  {
    int b38=p38*3;
    // beta9/золото: IsCascadeZOrderBroken — после ротации кольцо разъехалось со
    // старым порядком стопки → проход 2 (сам вызов ротации) тоже fullZReorder;
    // проход 3 — кольцо починено проходом 2 → лёгкий (front TOP / middle NOZ / back BOTTOM)
    bool fullZ=(p38==0||p38==1);
    for(int q38=0;q38<3&&z38;q38++)
    {
      long id38=NativeMethods.TestFallback[b38+q38];
      bool isFront38=(id38==front38);
      bool isBack38=(q38==2);
      uint wantAfter38=fullZ?1u:(isFront38?0u:(isBack38?1u:0u));
      bool wantNoZ38=fullZ?false:(isFront38||isBack38?false:true);
      if((uint)NativeMethods.TestSetPosAfter[b38+q38]!=wantAfter38) z38=false;
      if(NativeMethods.TestSetPosNoZ[b38+q38]!=wantNoZ38) z38=false;
    }
  }
  C("a38: 1-й весь под HWND_BOTTOM, ротация (beta9 z-чек) тоже fullZ, далее передняя TOP / середина NOZORDER / задняя BOTTOM",z38);
  NativeMethods.TestFailure=-1;
 }

 NativeMethods.TestReset(-1);
 {
  var e39=New();
  Set(e39,"syncScheduler",new SyncScheduler(5000));
  Set(e39,"heartbeatTimer",new Timer());
  Set(e39,"syntheticDragTimer",new Timer());
  Set(e39,"dropOverlay",new DropOverlayForm());
  Get<Settings>(e39,"settings").TopBarEnabled=true;
  var ctrl39=new TopBarController(e39);
  Set(e39,"topBar",ctrl39);
  Get<ModeController>(e39,"modeController").SetMode(LayoutMode.Tiling);
  NativeMethods.TestEnumerated.AddRange(new List<long>{1,2,3});
  var yielded39=Get<Dictionary<string,bool>>(ctrl39,"yielded");

  NativeMethods.TestEnumerated.Add(9);
  NativeMethods.TestFullscreen=9; NativeMethods.TestMaximized=9;
  Call(e39,"RunSyncCore0",0);
  bool y39a; if(!yielded39.TryGetValue("M",out y39a)) y39a=false;
  C("a39 зумед-попап: бар НЕ уступает (maximized ≠ фулскрин)",
    !y39a&&NativeMethods.TestAppBarMsgs.Count==3);

  NativeMethods.TestEnumerated.Add(10);
  NativeMethods.TestFullscreen=10; NativeMethods.TestMaximized=0;
  NativeMethods.TestForeground=10;
  Call(e39,"RunSyncCore0",0);
  bool y39b; if(!yielded39.TryGetValue("M",out y39b)) y39b=false;
  C("a39 настоящий borderless: бар уступает игре",
    y39b);

  NativeMethods.TestEnumerated.Remove(10);
  NativeMethods.TestFullscreen=9; NativeMethods.TestMaximized=9;
  Call(e39,"RunSyncCore0",0);
  bool y39c; if(!yielded39.TryGetValue("M",out y39c)) y39c=false;
  C("a39 игра ушла, зумед-попап остался: бронь возвращена (нет самозакрепления)",
    !y39c);
 }

 NativeMethods.TestReset(-1);
 {
  var e40=New();
  Set(e40,"syncScheduler",new SyncScheduler(5000));
  Set(e40,"heartbeatTimer",new Timer());
  Set(e40,"syntheticDragTimer",new Timer());
  Set(e40,"dropOverlay",new DropOverlayForm());
  var ctrl40=new TopBarController(e40);
  Set(e40,"topBar",ctrl40);
  ctrl40.SetEnabled(true);
  int msgs40=NativeMethods.TestAppBarMsgs.Count;
  TopBarForm bar40=Get<Dictionary<string,TopBarForm>>(ctrl40,"bars")["M"];
  C("a40 бар создан (NEW→QUERYPOS→SETPOS)",msgs40==3&&bar40!=null);
  bar40.OnTaskbarCreated();
  C("a40 TaskbarCreated: бронь перерегистрирована (REMOVE→NEW→QUERYPOS→SETPOS)",
    NativeMethods.TestAppBarMsgs.Count==msgs40+4&&
    NativeMethods.TestAppBarMsgs[msgs40]==NativeMethods.ABM_REMOVE&&
    NativeMethods.TestAppBarMsgs[msgs40+1]==NativeMethods.ABM_NEW&&
    NativeMethods.TestAppBarMsgs[msgs40+2]==NativeMethods.ABM_QUERYPOS&&
    NativeMethods.TestAppBarMsgs[msgs40+3]==NativeMethods.ABM_SETPOS);

  int bars40=Get<Dictionary<string,TopBarForm>>(ctrl40,"bars").Count;
  bar40.OnTaskbarCreated();
  C("a40 повторный бродкаст: цикл повторился, бар ОДИН",
    NativeMethods.TestAppBarMsgs.Count==msgs40+8&&
    Get<Dictionary<string,TopBarForm>>(ctrl40,"bars").Count==bars40);

 {
  var e46=New();
  Set(e46,"syncScheduler",new SyncScheduler(5000));
  Set(e46,"heartbeatTimer",new Timer());
  Set(e46,"syntheticDragTimer",new Timer());
  Set(e46,"dropOverlay",new DropOverlayForm());
  Get<ModeController>(e46,"modeController").SetMode(LayoutMode.Tiling);
  NativeMethods.TestMonitors.Clear();
  NativeMethods.TestMonitors.Add(new NativeMethods.RECT { Left = 0, Top = 0, Right = 1920, Bottom = 1040 });
  NativeMethods.TestMonitors.Add(new NativeMethods.RECT { Left = 1920, Top = 0, Right = 2920, Bottom = 1040 });
  NativeMethods.TestEnumerated.AddRange(new List<long>{1,2});
  NativeMethods.TestBounds[1]=new RectI(4,4,958,1032);
  NativeMethods.TestBounds[2]=new RectI(962,4,1916,1032);
  NativeMethods.TestForeground=1;
  Call(e46,"RunSyncCore0",0);
  var ws46=Get<WorkspaceManager>(e46,"workspace");
  DropTarget dt46=new DropTarget(); dt46.Action=DropAction.SplitRight; dt46.TargetMonitorId="N"; dt46.TargetWindowId=0;
  DropTarget prev46=ws46.PredictPreview(1,dt46);
  C("a46 предпросмотр дропа на ПУСТОЙ монитор существует (TargetWindowId=0)",
    prev46.Action==DropAction.SplitRight&&!prev46.PreviewRect.IsEmpty,
    "action="+prev46.Action+" rect="+prev46.PreviewRect);
  Call(e46,"WinEventProcCore",IntPtr.Zero,NativeMethods.EVENT_SYSTEM_MOVESIZESTART,new IntPtr(1),0,0,(uint)0,(uint)0);
  RectI start46=Get<RectI>(e46,"dragStartRect");
  NativeMethods.TestBounds[1]=new RectI(1960,4,1960+start46.Width,4+start46.Height);
  Call(e46,"WinEventProcCore",IntPtr.Zero,NativeMethods.EVENT_OBJECT_LOCATIONCHANGE,new IntPtr(1),0,0,(uint)0,(uint)0);
  Cursor.Position=new Point(2400,300);
  Point after46=Cursor.Position;
  bool cursorOk46=after46.X>=1920;
  Call(e46,"WinEventProcCore",IntPtr.Zero,NativeMethods.EVENT_SYSTEM_MOVESIZEEND,new IntPtr(1),0,0,(uint)0,(uint)0);
  RectI b46; NativeMethods.TestBounds.TryGetValue(1,out b46);
  Call(e46,"RunSyncCore0",0);
  NativeMethods.TestBounds.TryGetValue(1,out b46);
  C("a46 перенос на пустой N через жест: окно 1 на N после синка",
    !cursorOk46||(ws46.ManagedWindowCount("M")==1&&ws46.ManagedWindowCount("N")==1&&b46.Left>=1920),
    "cursor="+after46+" M="+ws46.ManagedWindowCount("M")+" N="+ws46.ManagedWindowCount("N")+" b="+b46);
  if(cursorOk46)
  {
   Call(e46,"WinEventProcCore",IntPtr.Zero,NativeMethods.EVENT_SYSTEM_MOVESIZESTART,new IntPtr(1),0,0,(uint)0,(uint)0);
   RectI s46b=Get<RectI>(e46,"dragStartRect");
   NativeMethods.TestBounds[1]=new RectI(4,4,4+s46b.Width,4+s46b.Height);
   Call(e46,"WinEventProcCore",IntPtr.Zero,NativeMethods.EVENT_OBJECT_LOCATIONCHANGE,new IntPtr(1),0,0,(uint)0,(uint)0);
   Cursor.Position=new Point(500,300);
   Call(e46,"WinEventProcCore",IntPtr.Zero,NativeMethods.EVENT_SYSTEM_MOVESIZEEND,new IntPtr(1),0,0,(uint)0,(uint)0);
   Call(e46,"RunSyncCore0",0);
   RectI bR46; NativeMethods.TestBounds.TryGetValue(1,out bR46);
   C("a46 обратный перенос N -> M симметричен (своп/сплит — окно 1 снова на M)",
     ws46.ManagedWindowCount("M")==1&&ws46.ManagedWindowCount("N")==1&&bR46.Left<1920,
     "M="+ws46.ManagedWindowCount("M")+" N="+ws46.ManagedWindowCount("N")+" b="+bR46);
  }
 }

 {
  var ws47=new WorkspaceManager();
  List<MonitorSpec> mons47=new List<MonitorSpec>();
  mons47.Add(new MonitorSpec("M",new RectI(0,0,1920,1040),new RectI(0,0,1920,1080),true));
  mons47.Add(new MonitorSpec("V",new RectI(1920,0,3000,1920),new RectI(1920,0,3000,1920),false));
  List<WindowSpec> cards47=new List<WindowSpec>();
  for(int i=1;i<=4;i++) cards47.Add(new WindowSpec(i,"M",160,120,new RectI(0,0,600,400),WindowState.Normal,200+i));
  ws47.ComputeCascade(mons47,cards47,0,24);
  bool stair47=true; string why47="";
  for(int r=0;r<12&&stair47;r++)
  {
   ws47.CascadeRotate("M",1);
   List<WindowPlacement> pl47=ws47.ComputeCascadeCurrent(24);
   if(pl47.Count!=4){stair47=false;why47="count="+pl47.Count;}
   List<int> tops47=new List<int>();
   for(int i=0;i<pl47.Count;i++)tops47.Add(pl47[i].Bounds.Top);
   tops47.Sort();
   for(int i=1;i<tops47.Count&&stair47;i++)
    if(tops47[i]-tops47[i-1]<8){stair47=false;why47="step="+(tops47[i]-tops47[i-1])+" r="+r;}
  }
  C("a47 4 карты, 12 ротаций: полоса заголовка каждой карты видна",stair47,why47);
  var ws47v=new WorkspaceManager();
  List<WindowSpec> v47=new List<WindowSpec>();
  for(int i=1;i<=3;i++) v47.Add(new WindowSpec(i,"V",160,120,new RectI(1920,0,2520,600),WindowState.Normal,300+i));
  ws47v.ComputeCascade(mons47,v47,0,24);
  List<WindowPlacement> plv47=ws47v.ComputeCascadeCurrent(24);
  bool stair47v=plv47.Count==3; string why47v="count="+plv47.Count;
  List<int> topsv47=new List<int>();
  for(int i=0;i<plv47.Count;i++)topsv47.Add(plv47[i].Bounds.Top);
  topsv47.Sort();
  for(int i=1;i<topsv47.Count&&stair47v;i++)
   if(topsv47[i]-topsv47[i-1]<8){stair47v=false;why47v="step="+(topsv47[i]-topsv47[i-1]);}
  C("a47 вертикальный монитор: 3 карты, полосы видны",stair47v,why47v);
 }

 // ===== a48 (beta5, полевое «3-2-1» на быстрой ротации): бэкпрессор не рвёт
 // ни геометрию, ни z; ответный FOREGROUND съедается гейтом; синк в фризе
 // не перетасовывает стек.
 {
  var e48=New();
  Set(e48,"syncScheduler",new SyncScheduler(5000));
  Set(e48,"heartbeatTimer",new Timer());
  Set(e48,"syntheticDragTimer",new Timer());
  Set(e48,"dropOverlay",new DropOverlayForm());
  Get<ModeController>(e48,"modeController").SetMode(LayoutMode.Cascade);
  NativeMethods.TestEnumerated.AddRange(new List<long>{1,2,3,4});
  NativeMethods.TestForeground=1;
  Call(e48,"RunSyncCore0",0);
  var ws48=Get<WorkspaceManager>(e48,"workspace");
  long z0_48=NativeMethods.TestSetPosAfter.Count;
  long r48a=(long)Call(e48,"RotateCascadeAndRender","M",1,1);
  long r48b=(long)Call(e48,"RotateCascadeAndRender","M",1,2);
  C("a48 двойная быстрая ротация: обе живые, передняя = второй результат",
    r48a!=0&&r48b!=0&&ws48.GetCascadeFrontId("M")==r48b);
  bool z48a=NativeMethods.TestSetPosAfter.Count==z0_48+8&&
    NativeMethods.TestSetPosAfter[(int)z0_48]==1&&NativeMethods.TestFallback[(int)z0_48]==r48a&&
    NativeMethods.TestSetPosAfter[(int)z0_48+4]==1&&NativeMethods.TestFallback[(int)z0_48+4]==r48b;
  C("a48 каждая ротация строит полную синхронную цепь (beta9: передняя — первой под HWND_BOTTOM, кольцо чинится)",z48a);
  // полный цикл при «не переваренном» прошлом перемещении: бэкпрессор держал бы — цепь всё равно шлёт все карты
  NativeMethods.TestBounds.Clear();
  long zBefore48=NativeMethods.TestSetPosAfter.Count;
  long r48c=(long)Call(e48,"RotateCascadeAndRender","M",1,4);
  C("a48 полный цикл под бэкпрессором: геометрия перепослана и цепь построена",
    r48c!=0&&NativeMethods.TestBounds.Count==4&&NativeMethods.TestSetPosAfter.Count==zBefore48+4);
  // всё на месте (pending пуст): карты НЕ пропускаются — цепь строится и без смены геометрии
  long zBefore48b=NativeMethods.TestSetPosAfter.Count;
  long r48d=(long)Call(e48,"RotateCascadeAndRender","M",1,4);
  C("a48 пустой pending не пропускает карт: цепь строится и без смены геометрии",
    r48d!=0&&NativeMethods.TestSetPosAfter.Count==zBefore48b+4);
  // ответный FOREGROUND нового фронта съедается гейтом
  long suppressed48=Get<long>(e48,"SuppressedCascadeForegroundHwnd");
  Set(e48,"lastFocusedWindowId",999L);
  Call(e48,"WinEventProcCore",IntPtr.Zero,NativeMethods.EVENT_SYSTEM_FOREGROUND,new IntPtr(r48d),0,0,(uint)0,(uint)0);
  bool gate48=suppressed48==r48d&&Get<long>(e48,"SuppressedCascadeForegroundHwnd")==0&&
    Get<long>(e48,"lastFocusedWindowId")==999;
  C("a48 гейт: ответный FOREGROUND съедается, фокус движка не перезаписан",gate48);
  // синк внутри фриза не перетасовывает стек
  NativeMethods.TestForeground=(int)r48d;
  Call(e48,"RunSyncCore0",0);
  C("a48 синк внутри фриза держит переднюю",ws48.GetCascadeFrontId("M")==r48d);
  Set(e48,"CascadeRotateFreezeUntilMs",0L);
  Call(e48,"RunSyncCore0",0);
  C("a48 после фриза фокус на переднем не двигает стек",ws48.GetCascadeFrontId("M")==r48d);
 }

 // ===== a51 (beta9, золото пользователя): z-кольцо каскада чинится само —
 // fullZReorder запускается и при НЕИЗМЕННОМ счёте карт, если фактическое
 // z-кольцо Win32 разъехалось с порядком стопки (IsCascadeZOrderBroken).
 // Стенд держит модель настоящего z-кольца (SetWindowPos пишет, GW_HWNDPREV читает).
 {
  var e51=New();
  Set(e51,"syncScheduler",new SyncScheduler(5000));
  Set(e51,"heartbeatTimer",new Timer());
  Set(e51,"syntheticDragTimer",new Timer());
  Set(e51,"dropOverlay",new DropOverlayForm());
  Get<ModeController>(e51,"modeController").SetMode(LayoutMode.Cascade);
  NativeMethods.TestEnumerated.AddRange(new List<long>{1,2,3,4});
  Call(e51,"RunSyncCore0",0);
  var ws51=Get<WorkspaceManager>(e51,"workspace");
  long front51=ws51.GetCascadeFrontId("M");
  // сразу после синка кольцо согласовано: повторный синк НЕ делает fullZReorder
  long zBefore51=NativeMethods.TestSetPosAfter.Count;
  NativeMethods.TestBounds.Clear();
  Call(e51,"RunSyncCore0",0);
  // лёгкий проход: ПЕРВЫЙ вызов — передняя под HWND_TOP(0); при fullZReorder
  // передняя шла бы под HWND_BOTTOM(1). Остальные вызовы не важны: задняя
  // легитимно под BOTTOM даже в лёгком проходе.
  bool noFull51=NativeMethods.TestSetPosAfter.Count-zBefore51==4&&(uint)NativeMethods.TestSetPosAfter[(int)zBefore51]==0u;
  C("a51 согласованное кольцо: повторный синк лёгкий (передняя под HWND_TOP, не BOTTOM)",noFull51,
    "firstAfter="+NativeMethods.TestSetPosAfter[(int)zBefore51]);

  // ломаем кольцо вручную (как чужое окно влезло в середину) — счёт карт НЕ меняется
  // порядок в кольце: [front-1 ... front] (нижний..верхний). Разъезжаем: двигаем нижнюю карту вверх
  List<long> ring51=new List<long>(NativeMethods.TestZRing);
  if(ring51.Count==4)
  {
    long victim51=ring51[0];
    NativeMethods.TestZRing.Remove(victim51);
    NativeMethods.TestZRing.Add(victim51); // теперь жертва ВЕРХНЯЯ — кольцо сломано относительно стопки
  }
  long zBefore51b=NativeMethods.TestSetPosAfter.Count;
  NativeMethods.TestBounds.Clear();
  Call(e51,"RunSyncCore0",0);
  // fullZReorder: при том же счёте карт ВСЕ вызовы идут под HWND_BOTTOM(1),
  // ни одного NOZORDER — кольцо пересобирается спереди-назад
  bool full51=NativeMethods.TestSetPosAfter.Count-zBefore51b==4;
  for(int i51=0;i51<4&&full51;i51++)
  {
    if((uint)NativeMethods.TestSetPosAfter[(int)zBefore51b+i51]!=1u) full51=false;
    if(NativeMethods.TestSetPosNoZ[(int)zBefore51b+i51]) full51=false;
  }
  C("a51 разъехавшееся кольцо: fullZReorder при том же счёте карт (все под HWND_BOTTOM, без NOZORDER)",full51,
    "delta="+(NativeMethods.TestSetPosAfter.Count-zBefore51b));
  // кольцо починилось само — повторный синк уже спокойный
  long zBefore51c=NativeMethods.TestSetPosAfter.Count;
  NativeMethods.TestBounds.Clear();
  Call(e51,"RunSyncCore0",0);
  bool healed51=NativeMethods.TestSetPosAfter.Count-zBefore51c==4&&(uint)NativeMethods.TestSetPosAfter[(int)zBefore51c]==0u;
  C("a51 кольцо починено self-heal: следующий синк лёгкий (передняя под HWND_TOP)",healed51,
    "firstAfter="+NativeMethods.TestSetPosAfter[(int)zBefore51c]);
 }
 }
 }
 }
}