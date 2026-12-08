using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Runtime.Serialization;
using System.Windows.Forms;
using SmartMouseTiler;
class LifecycleTests
{
    static int passed, failed;
    static BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
    static void Check(string name, bool ok) { Console.WriteLine((ok ? "ok " : "FAIL ") + name); if (ok) passed++; else failed++; }
    static void Set(object e, string n, object v) { e.GetType().GetField(n, fields).SetValue(e, v); }
    static T Get<T>(object e, string n) { return (T)e.GetType().GetField(n, fields).GetValue(e); }
    static object Call(object e, string n, params object[] a)
    {
        foreach (var m in e.GetType().GetMethods(BindingFlags.Instance | BindingFlags.NonPublic))
            if (m.Name == n && m.GetParameters().Length == a.Length) return m.Invoke(e, a);
        return e.GetType().GetMethod(n, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(e, a);
    }
    static SmartTilerEngine New()
    {
        NativeMethods.TestReset(-1);
        var e = (SmartTilerEngine)FormatterServices.GetUninitializedObject(typeof(SmartTilerEngine));
        foreach (var f in typeof(SmartTilerEngine).GetFields(fields)) if (f.FieldType.IsGenericType && !f.FieldType.IsInterface) f.SetValue(e, Activator.CreateInstance(f.FieldType));
        Set(e, "modeController", new ModeController()); Set(e, "workspace", new WorkspaceManager()); Set(e, "settings", new Settings()); Set(e, "sessionDurable", true); Set(e, "isInitialized", true);
        Set(e, "syncScheduler", new SyncScheduler(5000)); Set(e, "debounceTimer", new Timer()); Set(e, "heartbeatTimer", new Timer());
        return e;
    }
    static void Metadata(SmartTilerEngine e, long id, string cls, string exe)
    {
        Type t = typeof(SmartTilerEngine).GetNestedType("WindowMetadata", BindingFlags.NonPublic);
        object m = Activator.CreateInstance(t);
        t.GetField("Pid").SetValue(m, (uint)(100 + id)); t.GetField("ClassName").SetValue(m, cls); t.GetField("Exe").SetValue(m, exe); t.GetField("Refresh").SetValue(m, long.MaxValue);
        Get<IDictionary>(e, "metadataCache")[id] = m;
    }
    static List<MonitorSpec> Monitors() { return new List<MonitorSpec> { new MonitorSpec("M", new RectI(0,0,1920,1040), new RectI(0,0,1920,1040)) }; }
    static List<WindowSpec> Collect(SmartTilerEngine e) { return (List<WindowSpec>)Call(e, "CollectEligibleWindows", new Dictionary<string,MonitorSpec> { { "M", Monitors()[0] } }, new HashSet<long>()); }
    static void Event(SmartTilerEngine e, uint kind) { Call(e, "WinEventProc", IntPtr.Zero, kind, new IntPtr(1), 0, 0, (uint)0, (uint)0); }
    static void Close(SmartTilerEngine e) { Get<Timer>(e,"debounceTimer").Dispose(); Get<Timer>(e,"heartbeatTimer").Dispose(); }
    static int Main()
    {
        foreach (string[] item in new[] { new[] { "#32770", "explorer.exe", "0" }, new[] { "#32770", "other.exe", "1" }, new[] { "CabinetWClass", "explorer.exe", "1" } })
        {
            var e = New(); Metadata(e,1,item[0],item[1]); NativeMethods.TestEnumerated.Add(1);
            Check("classification " + item[0] + " " + item[1], Collect(e).Count == int.Parse(item[2])); Close(e);
        }
        foreach (LayoutMode mode in new[] { LayoutMode.Tiling, LayoutMode.Cascade })
        foreach (uint kind in new[] { NativeMethods.EVENT_SYSTEM_FOREGROUND, NativeMethods.EVENT_OBJECT_LOCATIONCHANGE, NativeMethods.EVENT_SYSTEM_MINIMIZESTART, NativeMethods.EVENT_SYSTEM_MINIMIZEEND })
        {
            var e = New(); Get<ModeController>(e,"modeController").SetMode(mode); Event(e,kind);
            Check("event schedules " + mode + " " + kind, Get<Timer>(e,"debounceTimer").Enabled); Close(e);
        }
        foreach (LayoutMode target in new[] { LayoutMode.Cascade, LayoutMode.Tiling })
        {
            var e = New(); Get<ModeController>(e,"modeController").SetMode(LayoutMode.Off); NativeMethods.TestMouseDown = true; NativeMethods.TestEnumerated.Add(1);
            Call(e,"SwitchMode", target);
            bool trayApplied = target == LayoutMode.Cascade
                ? NativeMethods.TestFallback.Count == 1
                : NativeMethods.TestCommitted == 1;
            Check("explicit tray mode applies while button down " + target, trayApplied); Close(e);
        }
        foreach (bool tracked in new[] { false, true })
        {
            var e = New(); var w = Get<WorkspaceManager>(e,"workspace"); w.TileMaximized = true;
            if (tracked) w.SyncTiling(Monitors(),new List<WindowSpec> { new WindowSpec(1,"M",140,100,new RectI(0,0,1000,800),WindowState.Normal,101) },1);
            Metadata(e,1,"#32770","explorer.exe"); NativeMethods.TestEnumerated.Add(1); NativeMethods.TestMaximized=1;
            var result=Collect(e); Check("Explorer auxiliary never restored tracked=" + tracked, NativeMethods.TestShowCalls.Count==0 && result.Count==0); Close(e);
        }
        {
            var e = New(); Set(e,"windowProcessIds",new Dictionary<long,uint> { {1,101} });
            NativeMethods.TestStyles[1] = NativeMethods.WS_POPUP; NativeMethods.TestFullscreen=1;
            Call(e,"ApplyPlacements", new List<WindowPlacement> { new WindowPlacement(1,"M",new RectI(20,20,820,620)) }, false,0);
            Check("fullscreen entered between snapshot and placement never moves", NativeMethods.TestCommitted==0 && NativeMethods.TestFallback.Count==0);
            Close(e);
        }
        {
            var e = New(); var w = Get<WorkspaceManager>(e,"workspace");
            w.ReflowOnMinimize=true;
            var normal=new List<WindowSpec>(); for(int i=1;i<=3;i++) { normal.Add(new WindowSpec(i,"M",140,100,new RectI(0,0,1000,800),WindowState.Normal,100+i)); NativeMethods.TestEnumerated.Add(i); }
            w.SyncTiling(Monitors(),normal,1); RectI original; w.TryGetTileBounds(1,out original);
            NativeMethods.TestParked=1; var result=w.SyncTiling(Monitors(),Collect(e),2);
            Check("minimized remains enrolled without placement",w.ContainsWindow(1) && !result.Placements.Exists(delegate(WindowPlacement p){return p.Id==1;}));
            NativeMethods.TestParked=0; w.SyncTiling(Monitors(),Collect(e),1); RectI restored; w.TryGetTileBounds(1,out restored);
            Check("minimize restore recovers original tile",restored.Equals(original));
            NativeMethods.TestMaximized=1; result=w.SyncTiling(Monitors(),Collect(e),2);

            WindowState stMax; w.TryGetWindowState(1,out stMax);
            Check("maximize stays enrolled without restore or placement",stMax==WindowState.Maximized && NativeMethods.TestShowCalls.Count==0 && !result.Placements.Exists(delegate(WindowPlacement p){return p.Id==1;}));
            w.TileMaximized=true; var maximized=Collect(e); Check("tile-maximized option restores enrolled normal window",NativeMethods.TestShowCalls.Count==1 && maximized.Exists(delegate(WindowSpec s){return s.Id==1 && s.State==WindowState.Normal;}));
            NativeMethods.TestStyles[1]=NativeMethods.WS_POPUP; NativeMethods.TestBounds[1]=new RectI(0,0,1920,1040);
            result=w.SyncTiling(Monitors(),Collect(e),2);
            Check("fullscreen retains enrolled identity without placement",w.ContainsWindow(1) && w.IsWindowParked(1) && !result.Placements.Exists(delegate(WindowPlacement p){return p.Id==1;}));
            NativeMethods.TestMaximized=1; int showCalls=NativeMethods.TestShowCalls.Count; Collect(e);
            Check("fullscreen never SW_RESTORE even when tile-maximized enabled",NativeMethods.TestShowCalls.Count==showCalls);
            NativeMethods.TestMaximized=0; NativeMethods.TestStyles.Clear(); NativeMethods.TestFullscreen=0; NativeMethods.TestBounds[1]=new RectI(100,100,1100,900);
            w.SyncTiling(Monitors(),Collect(e),1); w.TryGetTileBounds(1,out restored);
            Check("fullscreen to windowed reuses enrolled tile",!w.IsWindowParked(1) && restored.Equals(original));
            Close(e);
        }
        {

            var e=New(); Set(e,"isUserInteracting",true); Set(e,"activeDragHwnd",new IntPtr(1));
            Set(e,"lastInteractionEvidenceMs",0L);
            Call(e,"OnDebounceTick",null,EventArgs.Empty);
            Check("watchdog cancels stuck gesture (lost MOVESIZEEND)",Get<bool>(e,"isUserInteracting")==false);
            Check("watchdog reschedules sync after cancel",Get<Timer>(e,"debounceTimer").Enabled);
            Close(e);
        }
        {

            var e=New(); Set(e,"windowProcessIds",new Dictionary<long,uint>{{1,101}});
            Set(e,"swallowMoveEventsFor",1L); Set(e,"swallowMoveEventsUntil",(long)int.MaxValue);
            var t=Get<Timer>(e,"debounceTimer"); t.Stop();
            Event(e,NativeMethods.EVENT_OBJECT_LOCATIONCHANGE);
            Check("swallow still eats LOCATIONCHANGE noise",!t.Enabled);
            Event(e,NativeMethods.EVENT_SYSTEM_MOVESIZEEND);
            Check("swallow passes MOVESIZEEND through (sync scheduled)",t.Enabled);
            Close(e);
        }
        {
            var e=New(); NativeMethods.TestEnumerated.Add(1); NativeMethods.TestMouseDown=true;
            Event(e,NativeMethods.EVENT_SYSTEM_MINIMIZEEND); Call(e,"OnDebounceTick",null,EventArgs.Empty);
            Check("debounce preserves pending lifecycle event while button held",Get<Timer>(e,"debounceTimer").Enabled && NativeMethods.TestCommitted==0);
            NativeMethods.TestMouseDown=false; Call(e,"OnDebounceTick",null,EventArgs.Empty);
            Check("pending lifecycle sync applies immediately after button release",NativeMethods.TestCommitted==1 && !Get<Timer>(e,"debounceTimer").Enabled);
            Close(e);
        }
        foreach (bool fullscreen in new[] { false, true })
        {
            var e=New(); var workspace=Get<WorkspaceManager>(e,"workspace");
            workspace.SyncTiling(Monitors(),new List<WindowSpec>{new WindowSpec(1,"M",140,100,new RectI(0,0,1000,800),WindowState.Normal,101)},1);
            RectI before; workspace.TryGetTileBounds(1,out before); Set(e,"dragStartRect",before);
            if(fullscreen){NativeMethods.TestStyles[1]=NativeMethods.WS_POPUP;NativeMethods.TestFullscreen=1;}else NativeMethods.TestMaximized=1;
            bool safe=true;try{Call(e,"HandleInteractiveMotion",new IntPtr(1));}catch(TargetInvocationException){safe=false;}
            RectI after;workspace.TryGetTileBounds(1,out after);
            Check("state transition during gesture is not interpreted as tile resize fullscreen="+fullscreen,safe&&after.Equals(before));Close(e);
        }
        Console.WriteLine("PASS=" + passed + " FAIL=" + failed); return failed==0?0:1;
    }
}
