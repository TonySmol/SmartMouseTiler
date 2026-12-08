#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Isolated native fault tests: every P/Invoke replaced or blocked.
3.6.0-beta3 (аудит B25): стаб-конструктор переписан по генератору,
проверенному в песочнице: (а) регекс гасит и private/internal extern;
(б) стаб несёт ВСЕ поля состояния, которые требуют тесты (TestMonitors,
TestPointMonitors, TestNCHit, ...); (в) SendMessageTimeoutIntPtr кладёт
код HT* в lpdwResult (B06-симметрия: стаб имел ту же ошибку, что код).
Требует src/-партиции: сперва tools/New-Partitions.ps1 (или Build.ps1)."""
from pathlib import Path
import re, subprocess, sys, os
root = Path(__file__).resolve().parents[1]
build = Path(sys.argv[1]) if len(sys.argv) > 1 else root / 'build-test-native'
build.mkdir(parents=True, exist_ok=True)
source = (root / 'src/SmartMouseTiler.Interop.cs').read_text(encoding='utf-8-sig')

source = (root/'Adapters/WindowSystem.cs').read_text(encoding='utf-8-sig')
bodies = {
        'MonitorFromPoint':'{long k=(long)pt.X*100000+pt.Y;int v;return TestPointMonitors.TryGetValue(k,out v)?new IntPtr(v):IntPtr.Zero;}',
        # 3.1.0-alpha2: LL-хук колеса ленты. Насос под стабом сразу выходит
        # (GetMessage=0), хук «ставится» безвредно; колесо тестируется прямым
        # вызовом HandleRibbonWheel.
        'SetWindowsHookEx':'return new IntPtr(1);','UnhookWindowsHookEx':'return true;','CallNextHookEx':'return IntPtr.Zero;',
        'GetMessage':'{lpMsg=default(MSG);return 0;}','PostThreadMessage':'return true;','GetCurrentThreadId':'return 1234;',
'RegisterWindowMessage':'return 0xC0DE;',
        'IsWindow':'return !TestDead.Contains(hWnd.ToInt64());', 'IsWindowVisible':'return hWnd.ToInt64()!=TestHidden || TestCloaked==hWnd.ToInt64();',
'IsIconic':'return hWnd.ToInt64()==TestParked || TestParkedWindows.Contains(hWnd.ToInt64());', 'IsZoomed':'return hWnd.ToInt64()==TestMaximized;', 'IsHungAppWindow':'return false;',
'GetWindowThreadProcessId':'{uint ov;lpdwProcessId=TestPidOverride.TryGetValue(hWnd.ToInt64(),out ov)?ov:(uint)(100+hWnd.ToInt64()+(hWnd.ToInt64()==TestReused?1000:0));return 1;}',
'GetWindowRect':'RectI v;if(hWnd.ToInt64()==TestFullscreen)v=new RectI(0,0,1920,1040);else if(!TestBounds.TryGetValue(hWnd.ToInt64(),out v))v=new RectI(0,0,1000,800);lpRect=new RECT();lpRect.Left=v.Left;lpRect.Top=v.Top;lpRect.Right=v.Right;lpRect.Bottom=v.Bottom;return true;',
'BeginDeferWindowPos':'TestQueued.Clear();if(TestReuseAtBegin!=0)TestReused=TestReuseAtBegin;return TestFailure==0?IntPtr.Zero:new IntPtr(10);',
'DeferWindowPos':'TestDeferCount++;if(TestFailure==TestDeferCount){TestQueued.Clear();return IntPtr.Zero;}TestQueued.Add(new WindowPlacement(hWnd.ToInt64(),"M",RectI.FromXYWH(x,y,cx,cy)));TestDeferInsertAfter.Add(hWndInsertAfter.ToInt64());TestDeferNoZorder.Add((uFlags&SWP_NOZORDER)!=0);return new IntPtr(10);',
'EndDeferWindowPos':'if(TestFailure==3){TestQueued.Clear();return false;}foreach(WindowPlacement p in TestQueued)if(!TestFrozen.Contains(p.Id))TestBounds[p.Id]=p.Bounds;TestCommitted=TestQueued.Count;return true;',
'SetWindowPos':'{TestFallback.Add(hWnd.ToInt64());TestSetPosAfter.Add(hWndInsertAfter.ToInt64());TestSetPosNoZ.Add((uFlags&SWP_NOZORDER)!=0);RectI v;if(cx==0&&cy==0){if(!TestBounds.TryGetValue(hWnd.ToInt64(),out v))v=new RectI(0,0,1000,800);TestBounds[hWnd.ToInt64()]=RectI.FromXYWH(X,Y,v.Width,v.Height);}else TestBounds[hWnd.ToInt64()]=RectI.FromXYWH(X,Y,cx,cy);return true;}',
'RegisterHotKey':'TestHotkeyCallCount++;if(TestHotkeyCallCount<=TestHotkeyFailFirst)return false;TestHotkeyIds.Add(id);TestHotkeyMods.Add((int)(fsModifiers & ~MOD_NOREPEAT));TestHotkeyKeys.Add((int)vk);return true;',
'UnregisterHotKey':'return true;',
'DwmGetWindowAttribute':'pvAttribute=hwnd.ToInt64()==TestCloaked?1:0;return 0;',
'EnumDisplayMonitors':'if(TestMonitors.Count>0){for(int i=0;i<TestMonitors.Count;i++){RECT r=TestMonitors[i];lpfnEnum(new IntPtr(i+1),IntPtr.Zero,ref r,IntPtr.Zero);}return true;}RECT d=new RECT();d.Right=1920;d.Bottom=1040;lpfnEnum(new IntPtr(1),IntPtr.Zero,ref d,IntPtr.Zero);return true;',
'GetMonitorInfo':'long h=hMonitor.ToInt64();if(h==2&&TestMonitors.Count>=2){lpmi.szDevice="N";RECT n=TestMonitors[1];lpmi.rcMonitor=n;lpmi.rcWork=n;}else{lpmi.szDevice="M";RECT m=new RECT();m.Right=1920;m.Bottom=1040;if(TestMonitors.Count>=1)m=TestMonitors[0];lpmi.rcMonitor=m;lpmi.rcWork=m;lpmi.dwFlags=1;}return true;',
'MonitorFromWindow':'long mfw=hwnd.ToInt64();if(mfw==TestInvalidMonitor)return IntPtr.Zero;if(TestMonitors.Count>1){RectI mv;if(!TestBounds.TryGetValue(mfw,out mv))mv=new RectI(0,0,1000,800);long mcx=(mv.Left+mv.Right)/2,mcy=(mv.Top+mv.Bottom)/2;for(int mi=0;mi<TestMonitors.Count;mi++){RECT mr=TestMonitors[mi];if(mcx>=mr.Left&&mcx<mr.Right&&mcy>=mr.Top&&mcy<mr.Bottom)return new IntPtr(mi+1);}}return new IntPtr(1);','GetAsyncKeyState':'return (TestKeys.Contains(vKey)||(vKey==1&&TestMouseDown))?unchecked((short)0x8000):(short)0;', 'GetWindow':'return hWnd.ToInt64()==TestOwner?new IntPtr(99):IntPtr.Zero;',
'GetForegroundWindow':'return TestForeground!=0?(IntPtr)TestForeground:IntPtr.Zero;',
'GetWindowLong':'int style;if(TestStyles.TryGetValue(hWnd.ToInt64(),out style)&&nIndex==GWL_STYLE)return style;if(hWnd.ToInt64()==TestFullscreen&&nIndex==GWL_STYLE)return WS_POPUP;return nIndex==GWL_STYLE?WS_THICKFRAME|WS_CAPTION:0;',
'GetClassName':'{string c;c=TestClassNames.TryGetValue(hWnd.ToInt64(),out c)?c:"TestWindow";lpClassName.Append(c);return c.Length;}', 'GetWindowTextLength':'{string w;return TestTitles.TryGetValue(hWnd.ToInt64(),out w)?w.Length:4;}', 'GetWindowText':'{string w;strText.Append(TestTitles.TryGetValue(hWnd.ToInt64(),out w)?w:"Test");return strText.Length;}',
'ShowWindow':'TestShowCalls.Add(hWnd.ToInt64());if(nCmdShow==SW_RESTORE){if(TestParked==hWnd.ToInt64())TestParked=0;TestParkedWindows.Remove(hWnd.ToInt64());}else if(nCmdShow==SW_MINIMIZE){if(TestParked==0)TestParked=hWnd.ToInt64();else TestParkedWindows.Add(hWnd.ToInt64());}TestMaximized=0;return true;',
'EnumWindows':'foreach(long id in TestEnumerated)enumProc(new IntPtr(id),IntPtr.Zero);return true;', 'QueryWindowDpi':'return 96;', 'EnumDisplaySettings':'lpDevMode.dmDisplayFrequency=TestRefreshHz;return true;', 'timeBeginPeriod':'return 0;','timeEndPeriod':'return 0;','GetCurrentProcessId':'return 1234;',
'SendMessageTimeout':'TestQueryTimeout=uTimeout;TestQueryCalls++;if(TestReuseDuringQuery!=0)TestReused=TestReuseDuringQuery;lpdwResult=IntPtr.Zero;if(TestMinTrackMode==1){RectI v;if(!TestBounds.TryGetValue(hWnd.ToInt64(),out v))v=new RectI(0,0,1000,800);lParam.ptMinTrackSize.X=v.Width;lParam.ptMinTrackSize.Y=v.Height;}else{lParam.ptMinTrackSize.X=300;lParam.ptMinTrackSize.Y=200;}return new IntPtr(1);',
# 3.0.0-alpha4: GetProcessExeName path (QueryFullProcessImageNameW instead of
# the Process API). Deterministic stubs: any live pid resolves to "test.exe".
'OpenProcess':'return dwProcessId==0?IntPtr.Zero:new IntPtr(dwProcessId);',
'QueryFullProcessImageNameW':'{string n;n=TestExeNames.TryGetValue(hProcess.ToInt64(),out n)?n:"test.exe";lpExeName.Append(n);lpdwSize=(uint)n.Length;return true;}',
'CloseHandle':'return true;',
# 3.0.0-rc1: NCHITTEST-заглушка (аудит alpha6: имя не было в словаре → бросающий
# стаб, и путь классификации захвата был непокрыт). Возвращает TestNCHit (HTCLIENT
# по умолчанию → «не граница»); тесты могут выставить HTLEFT и покрыть ветку.
'SendMessageTimeoutIntPtr':'lpdwResult=new IntPtr(TestNCHit);return new IntPtr(1);',  # beta3/B06: HT-код в lpdwResult, возврат = BOOL
# RC3/T1: форсинг фокуса и гашение таскбар-вспышки. SetForegroundWindow
# раньше НЕ был в словаре — кидал исключение, проглатывалось try/catch
# фокуса; тесты листания проходили «молча». Теперь честный успех+смена
# фокуса; FlashWindowEx запоминает последний вызов и FLASHW_STOP-гашения.
'SetForegroundWindow':'{if(hwnd!=IntPtr.Zero)TestForeground=hwnd.ToInt64();return true;}',
'FlashWindowEx':'{if(pwfi.hwnd==IntPtr.Zero)return false;TestFlashLast=pwfi.hwnd.ToInt64();if(pwfi.dwFlags==FLASHW_STOP)TestFlashStops.Add(pwfi.hwnd.ToInt64());return true;}',
# RC3: шаг каскада — реальные SM-метрики Win10@96dpi (23+4=27); блок-стаб
# давал 0 → кламп 16, тесты каскада разъезжались с реальностью.
'GetSystemMetrics':'{if(nIndex==4)return 23;if(nIndex==32)return 4;return 0;}',
# alpha5/C15: AppBar топ-бара — запись вызовов (NEW/REMOVE/QUERYPOS/
# SETPOS), граней и ректов; успех (1) — регистрация всегда проходит
'SHAppBarMessage':'TestAppBarMsgs.Add(dwMessage);TestAppBarEdges.Add(pData.uEdge);TestAppBarHwnds.Add(pData.hWnd.ToInt64());TestAppBarRects.Add(new RectI(pData.rc.Left,pData.rc.Top,pData.rc.Right,pData.rc.Bottom));return (IntPtr)1;'
}
count = 0
def replace(m):
    global count
    count += 1
    result, name, args = m.group(1), m.group(2), m.group(3)
    body = bodies.get(name, 'throw new InvalidOperationException("Blocked native call: ' + name + '");')
    if name == 'DwmGetWindowAttribute' and 'out RECT' in args:
        body = 'GetWindowRect(hwnd,out pvAttribute);return 0;'
    return 'public static ' + result + ' ' + name + '(' + args + ') { ' + body + ' }'

# alpha4: private/internal extern declarations (GetProcessExeName helpers) must
# be stubbed too — the assert below requires zero [DllImport] left in source.
source = re.sub(r'\[DllImport\([^\n]*\)\]\s*(?:private|internal|public) static extern ([\w]+) (\w+)\(([^;]*)\);', replace, source)
assert count > 20 and '[DllImport' not in source and ' extern ' not in source
marker = '    internal static class NativeMethods\n    {'
assert marker in source
source = source.replace(marker, marker + '''
        public static int TestFailure,TestDeferCount,TestCommitted,TestQueryCalls;
        public static bool TestMouseDown;
        public static Dictionary<long,int> TestStyles=new Dictionary<long,int>();
        public static uint TestQueryTimeout;
        public static int TestNCHit=1;
        public static long TestParked,TestReused,TestReuseAtBegin,TestReuseDuringQuery,TestMaximized,TestCloaked,TestHidden,TestOwner,TestInvalidMonitor,TestFullscreen;
        public static List<long> TestFallback=new List<long>(),TestShowCalls=new List<long>(),TestEnumerated=new List<long>();
        public static HashSet<long> TestDead=new HashSet<long>(),TestParkedWindows=new HashSet<long>();
        public static List<WindowPlacement> TestQueued=new List<WindowPlacement>();
        // alpha9/M1: прямой SetWindowPos фолбэка — якорь z и флаг NOZORDER
        public static List<long> TestSetPosAfter=new List<long>();
        public static List<bool> TestSetPosNoZ=new List<bool>();
        public static Dictionary<long,RectI> TestBounds=new Dictionary<long,RectI>();
        public static HashSet<long> TestFrozen=new HashSet<long>();
        public static HashSet<int> TestKeys=new HashSet<int>();
        public static int TestRefreshHz=144; public static void TestReset(int failure) { TestFailure=failure;TestMouseDown=false;TestStyles.Clear();TestParkedWindows.Clear();TestDeferCount=0;TestCommitted=0;TestQueryCalls=0;TestQueryTimeout=0;TestNCHit=1;TestParked=0;TestReused=0;TestReuseAtBegin=0;TestReuseDuringQuery=0;TestMaximized=0;TestCloaked=0;TestHidden=0;TestOwner=0;TestInvalidMonitor=0;TestFullscreen=0;TestFallback.Clear();TestQueued.Clear();TestBounds.Clear();TestDead.Clear();TestShowCalls.Clear();TestEnumerated.Clear();TestHotkeyIds.Clear();TestHotkeyMods.Clear();TestHotkeyKeys.Clear();TestHotkeyCallCount=0;TestHotkeyFailFirst=0;TestDeferInsertAfter.Clear();TestDeferNoZorder.Clear();TestSetPosAfter.Clear();TestSetPosNoZ.Clear();TestPidOverride.Clear();TestExeNames.Clear();TestPointMonitors.Clear();TestClassNames.Clear();TestTitles.Clear();TestForeground=0;TestRefreshHz=144;TestFrozen.Clear();TestKeys.Clear();TestFlashStops.Clear();TestFlashLast=0;TestAppBarMsgs.Clear();TestAppBarEdges.Clear();TestAppBarHwnds.Clear();TestAppBarRects.Clear();TestMinTrackMode=0;TestMonitors.Clear(); }
        public static List<int> TestHotkeyIds=new List<int>(),TestHotkeyMods=new List<int>(),TestHotkeyKeys=new List<int>();
        public static List<long> TestDeferInsertAfter=new List<long>();
        public static List<bool> TestDeferNoZorder=new List<bool>();
        public static int TestHotkeyCallCount,TestHotkeyFailFirst;
        public static Dictionary<long,uint> TestPidOverride=new Dictionary<long,uint>();
        public static long TestForeground;
        public static List<long> TestFlashStops=new List<long>();
        public static long TestFlashLast;
        public static Dictionary<long,string> TestClassNames=new Dictionary<long,string>();
        public static Dictionary<long,string> TestExeNames=new Dictionary<long,string>();
        public static Dictionary<long,int> TestPointMonitors=new Dictionary<long,int>();
        public static Dictionary<long,string> TestTitles=new Dictionary<long,string>();
        public static List<uint> TestAppBarMsgs=new List<uint>(),TestAppBarEdges=new List<uint>();
        public static List<long> TestAppBarHwnds=new List<long>();
        public static List<RectI> TestAppBarRects=new List<RectI>();
        // beta5 (a40/a41): мульти-монитор и «динамический минимум»
        public static int TestMinTrackMode=0; // 0=конст 300x200; 1=мин=текущий размер (динамические приложения)
        public static List<RECT> TestMonitors=new List<RECT>(); // пусто = один M 1920x1040 (совместимость)
''')
stub = build/'StubInterop.cs'; stub.write_text(source, encoding='utf-8')

engine = (root / 'src/SmartMouseTiler.Engine.cs').read_text(encoding='utf-8-sig')
old = 'string home = Environment.GetEnvironmentVariable("SMT_HOME");'
assert engine.count(old) == 1
engine = engine.replace(old, 'string home = @"' + str(build / 'data') + '";')
eng = build / 'Engine.cs'; eng.write_text(engine, encoding='utf-8')
(build / 'data').mkdir(exist_ok=True)

c = os.environ.get('SMC_CSC', r'C:/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe')
if not Path(c).exists():
    c = r'C:/Windows/Microsoft.NET/Framework/v4.0.30319/csc.exe'
for test in ('NativeTests', 'LifecycleTests'):
    args = [c, '/nologo', '/langversion:5', '/warn:4', '/warnaserror+', '/target:exe',
            '/main:' + test, '/out:' + str(build / (test + '.exe')),
            '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll',
            str(root / 'src/SmartMouseTiler.Core.cs'), str(stub), str(eng),
            str(root / 'tests' / (test + '.cs'))]
    r = subprocess.run(args, capture_output=True, encoding='mbcs', errors='replace')
    print(r.stdout + r.stderr, end='')
    if r.returncode:
        sys.exit(r.returncode)
    run = build / (test + '.ps1')
    run.write_text("& '" + str(build / (test + '.exe')) + "'\n", encoding='utf-8')
    p = subprocess.run(['powershell.exe', '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', str(run)],
                       capture_output=True, encoding='mbcs', errors='replace')
    print(p.stdout + p.stderr, end='')
    if p.returncode:
        sys.exit(p.returncode)
print('ALL_NATIVE_IMPORTS_BLOCKED=' + str(count))
