using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace SmartMouseTiler
{

    internal static class NativeMethods
    {
        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
        public delegate bool MonitorEnumDelegate(IntPtr hMonitor, IntPtr hdcMonitor, ref RECT lprcMonitor, IntPtr dwData);
        public delegate void WinEventDelegate(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime);
        private delegate bool SetProcessDpiAwarenessContextDelegate(IntPtr value);
        private delegate int SetProcessDpiAwarenessDelegate(int value);

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MINMAXINFO
        {
            public POINT ptReserved;
            public POINT ptMaxSize;
            public POINT ptMaxPosition;
            public POINT ptMinTrackSize;
            public POINT ptMaxTrackSize;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct MONITORINFOEX
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string szDevice;
        }

        public const int GWL_STYLE = -16;
        public const int GWL_EXSTYLE = -20;

        public const int WS_CHILD = 0x40000000;
        public const int WS_DISABLED = 0x08000000;
        public const int WS_CAPTION = 0x00C00000;
        public const int WS_THICKFRAME = 0x00040000;
        public const int WS_POPUP = unchecked((int)0x80000000);

        public const int WS_EX_TOPMOST = 0x00000008;
        public const int WS_EX_TRANSPARENT = 0x00000020;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_EX_NOACTIVATE = 0x08000000;

        public const uint GW_OWNER = 4;
        public const uint GW_HWNDPREV = 3;

        public const uint MONITOR_DEFAULTTONEAREST = 2;

        public const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
        public const int DWMWA_CLOAKED = 14;

        public const int SW_RESTORE = 9;
        public const int SW_MINIMIZE = 6;
        public const uint VK_LEFT = 0x25;
        public const uint VK_UP = 0x26;
        public const uint VK_RIGHT = 0x27;
        public const uint VK_DOWN = 0x28;

        public const uint SWP_NOZORDER = 0x0004;
        public const uint SWP_NOACTIVATE = 0x0010;

        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_ASYNCWINDOWPOS = 0x4000;

        public const uint WM_GETMINMAXINFO = 0x0024;
        public const uint WM_DISPLAYCHANGE = 0x007E;
        public const uint WM_DPICHANGED = 0x02E0;
        public const uint WM_HOTKEY = 0x0312;

        public const uint SMTO_ABORTIFHUNG = 0x0002;

        public const uint MOD_ALT = 0x0001;
        public const uint MOD_CONTROL = 0x0002;
        public const uint MOD_SHIFT = 0x0004;
        public const uint MOD_WIN = 0x0008;
        public const uint MOD_NOREPEAT = 0x4000;

        public const uint VK_C = 0x43;

        public const uint ABM_NEW = 0, ABM_REMOVE = 1, ABM_QUERYPOS = 2, ABM_SETPOS = 3;
        public const uint ABE_TOP = 1;

        public const uint WM_TOPBAR_CALLBACK = 0x0400 + 0x0BAF;
        public const int WM_CLOSE_MSG = 0x0010, WM_SYSCOMMAND_MSG = 0x0112, SC_CLOSE_CMD = 0xF060;

        private static int taskbarCreatedMsg;
        public static int TaskbarCreatedMsg
        {
            get
            {
                if (taskbarCreatedMsg == 0) taskbarCreatedMsg = RegisterWindowMessage("TaskbarCreated");
                return taskbarCreatedMsg;
            }
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int RegisterWindowMessage(string name);
        public const int VK_LBUTTON = 0x01;

        public const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
        public const uint EVENT_SYSTEM_MOVESIZESTART = 0x000A;
        public const uint EVENT_SYSTEM_MOVESIZEEND = 0x000B;
        public const uint EVENT_SYSTEM_MINIMIZESTART = 0x0016;
        public const uint EVENT_SYSTEM_MINIMIZEEND = 0x0017;
        public const uint EVENT_OBJECT_CREATE = 0x8000;
        public const uint EVENT_OBJECT_DESTROY = 0x8001;
        public const uint EVENT_OBJECT_SHOW = 0x8002;
        public const uint EVENT_OBJECT_HIDE = 0x8003;
        public const uint EVENT_OBJECT_LOCATIONCHANGE = 0x800B;
        public const uint EVENT_OBJECT_CLOAKED = 0x8017;
        public const uint EVENT_OBJECT_UNCLOAKED = 0x8018;

        public const uint WINEVENT_OUTOFCONTEXT = 0x0000;
        public const uint WINEVENT_SKIPOWNPROCESS = 0x0002;

        public const int ERROR_ACCESS_DENIED = 5;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr LoadLibrary(string lpFileName);

        [DllImport("kernel32.dll", CharSet = CharSet.Ansi)]
        public static extern IntPtr GetProcAddress(IntPtr hModule, string procName);

        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        [DllImport("user32.dll")]
        public static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr hmodWinEventProc, WinEventDelegate lpfnWinEventProc, uint idProcess, uint idThread, uint dwFlags);

        [DllImport("user32.dll")]
        public static extern bool UnhookWinEvent(IntPtr hWinEventHook);

        [DllImport("user32.dll")]
        public static extern bool EnumWindows(EnumWindowsProc enumProc, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr lprcClip, MonitorEnumDelegate lpfnEnum, IntPtr dwData);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFOEX lpmi);

        [DllImport("user32.dll")]
        public static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

        [DllImport("user32.dll")]
        public static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);

        [DllImport("user32.dll")]
        public static extern IntPtr SetWindowsHookEx(int idHook, LowLevelMouseProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll")]
        public static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll")]
        public static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern int GetMessage(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

        [DllImport("user32.dll")]
        public static extern bool PostThreadMessage(uint idThread, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll")]
        public static extern uint GetCurrentThreadId();

        public delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);

        public const int WH_MOUSE_LL = 14;
        public const int HC_ACTION = 0;
        public const uint WM_MOUSEWHEEL = 0x020A;
        public const uint WM_QUIT = 0x0012;
        public const uint VK_SHIFT = 0x10;
        public const uint VK_CONTROL = 0x11;
        public const uint VK_MENU = 0x12;

        [StructLayout(LayoutKind.Sequential)]
        public struct MSG
        {
            public IntPtr hwnd;
            public uint message;
            public IntPtr wParam;
            public IntPtr lParam;
            public uint time;
            public POINT pt;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MSLLHOOKSTRUCT
        {
            public POINT pt;
            public uint mouseData;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [DllImport("user32.dll")]
        public static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsZoomed(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsHungAppWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr hwnd);

        [DllImport("user32.dll")]
        public static extern bool AllowSetForegroundWindow(int dwProcessId);

        [DllImport("user32.dll")]
        public static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

        public static readonly IntPtr HWND_TOP = IntPtr.Zero;
        public static readonly IntPtr HWND_BOTTOM = new IntPtr(1);

        [StructLayout(LayoutKind.Sequential)]
        public struct FLASHWINFO
        {
            public uint cbSize;
            public IntPtr hwnd;
            public uint dwFlags;
            public uint uCount;
            public uint dwTimeout;
        }

        public const uint FLASHW_STOP = 0;

        [DllImport("user32.dll")]
        public static extern bool FlashWindowEx(ref FLASHWINFO pwfi);

        [DllImport("kernel32.dll")]
        public static extern uint GetCurrentProcessId();

        [DllImport("winmm.dll")]
        public static extern uint timeBeginPeriod(uint ms);

        [DllImport("winmm.dll")]
        public static extern uint timeEndPeriod(uint ms);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetWindowText(IntPtr hWnd, StringBuilder strText, int maxCount);

        [DllImport("user32.dll")]
        public static extern int GetWindowTextLength(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [StructLayout(LayoutKind.Sequential)]
        public struct GUITHREADINFO
        {
            public int cbSize;
            public int flags;
            public IntPtr hwndActive;
            public IntPtr hwndFocus;
            public IntPtr hwndCapture;
            public IntPtr hwndMenuOwner;
            public IntPtr hwndMoveSize;
            public IntPtr hwndCaret;
            public RECT rcCaret;
        }
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool GetGUIThreadInfo(uint idThread, ref GUITHREADINFO lpgui);
        private const int GUI_INMOVESIZE = 0x0100;

        public static bool IsWindowInMoveSizeLoop(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return false;
            try
            {
                uint pid;
                uint tid = GetWindowThreadProcessId(hwnd, out pid);
                if (tid == 0) return false;
                GUITHREADINFO gti = new GUITHREADINFO();
                gti.cbSize = Marshal.SizeOf(typeof(GUITHREADINFO));
                if (!GetGUIThreadInfo(tid, ref gti)) return false;
                return (gti.flags & GUI_INMOVESIZE) != 0;
            }
            catch { return false; }
        }

        public static int GetCascadeStepPx()
        {
            return GetCascadeStepPx(EffectiveCascadeDpi());
        }

        public static int GetCascadeStepPx(int dpi)
        {
            try
            {
                int cap = GetSystemMetricsSafe(NativeMethods.SM_CYCAPTION);
                int frame = GetSystemMetricsSafe(NativeMethods.SM_CYSIZEFRAME);
                int pad = GetSystemMetricsSafe(NativeMethods.SM_CXPADDEDBORDER);
                return CascadeLayout.StepFromMetrics(cap, frame, pad, dpi);
            }
            catch { return 24; }
        }
        private const int SM_CYCAPTION = 4;
        private const int SM_CYSIZEFRAME = 32;
        private const int SM_CXPADDEDBORDER = 92;

        private static int EffectiveCascadeDpi()
        {
            try
            {
                IntPtr fg = GetForegroundWindow();
                if (fg == IntPtr.Zero) return 96;
                int fgDpi = GetWindowDpi(fg);
                if (fgDpi <= 96) return 96;
                uint sys = GetDpiForSystemSafe();
                if (sys < 96) sys = 96;
                return (int)Math.Round((double)fgDpi * 96.0 / sys);
            }
            catch { return 96; }
        }
        [DllImport("user32.dll")]
        private static extern uint GetDpiForSystem();
        private static uint GetDpiForSystemSafe()
        {
            try { return GetDpiForSystem(); } catch { return 96; }
        }
        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int nIndex);
        private static int GetSystemMetricsSafe(int nIndex)
        {
            try { return GetSystemMetrics(nIndex); } catch { return 0; }
        }

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("shell32.dll", SetLastError = true)]
        public static extern IntPtr SHAppBarMessage(uint dwMessage, ref APPBARDATA pData);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr BeginDeferWindowPos(int nNumWindows);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr DeferWindowPos(IntPtr hWinPosInfo, IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool EndDeferWindowPos(IntPtr hWinPosInfo);

        [DllImport("user32.dll")]
        public static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint Msg, IntPtr wParam, ref MINMAXINFO lParam, uint fuFlags, uint uTimeout, out IntPtr lpdwResult);

        [DllImport("user32.dll")]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll")]
        public static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll")]
        public static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("dwmapi.dll")]
        public static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);

        [DllImport("dwmapi.dll")]
        public static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out RECT pvAttribute, int cbAttribute);

        public static void EnableBestDpiAwareness()
        {
            try
            {
                IntPtr user32 = LoadLibrary("user32.dll");
                if (user32 != IntPtr.Zero)
                {
                    IntPtr proc = GetProcAddress(user32, "SetProcessDpiAwarenessContext");
                    if (proc != IntPtr.Zero)
                    {
                        SetProcessDpiAwarenessContextDelegate fn =
                            (SetProcessDpiAwarenessContextDelegate)Marshal.GetDelegateForFunctionPointer(
                                proc, typeof(SetProcessDpiAwarenessContextDelegate));

                        if (fn(new IntPtr(-4))) return;
                    }
                }
            }
            catch { }

            try
            {
                IntPtr shcore = LoadLibrary("shcore.dll");
                if (shcore != IntPtr.Zero)
                {
                    IntPtr proc = GetProcAddress(shcore, "SetProcessDpiAwareness");
                    if (proc != IntPtr.Zero)
                    {
                        SetProcessDpiAwarenessDelegate fn =
                            (SetProcessDpiAwarenessDelegate)Marshal.GetDelegateForFunctionPointer(
                                proc, typeof(SetProcessDpiAwarenessDelegate));

                        if (fn(2) == 0) return;
                    }
                }
            }
            catch { }

            try { SetProcessDPIAware(); } catch { }
        }

        public static bool IsLeftMouseButtonDown()
        {
            return (GetAsyncKeyState(VK_LBUTTON) & 0x8000) != 0;
        }

        public static RectI ToRectI(RECT r)
        {
            return new RectI(r.Left, r.Top, r.Right, r.Bottom);
        }

        public const uint WM_NCHITTEST = 0x0084;
        public const int HTLEFT = 10;
        public const int HTRIGHT = 11;
        public const int HTTOP = 12;
        public const int HTTOPLEFT = 13;
        public const int HTTOPRIGHT = 14;
        public const int HTBOTTOM = 15;
        public const int HTBOTTOMLEFT = 16;
        public const int HTBOTTOMRIGHT = 17;

        [DllImport("user32.dll", EntryPoint = "SendMessageTimeout", SetLastError = true)]
        public static extern IntPtr SendMessageTimeoutIntPtr(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam, uint fuFlags, uint uTimeout, out IntPtr lpdwResult);

        public static bool IsGrabOnResizeBorder(IntPtr hWnd, int screenX, int screenY)
        {
            try
            {
                IntPtr res;
                IntPtr hit = SendMessageTimeoutIntPtr(hWnd, WM_NCHITTEST, IntPtr.Zero,
                    (IntPtr)((screenY << 16) | (screenX & 0xFFFF)), SMTO_ABORTIFHUNG, 30, out res);

                if (hit == IntPtr.Zero) return false;
                int code = (int)(((long)res) & 0xFFFFFFFF);
                return code == HTLEFT || code == HTRIGHT || code == HTTOP || code == HTBOTTOM ||
                       code == HTTOPLEFT || code == HTTOPRIGHT || code == HTBOTTOMLEFT || code == HTBOTTOMRIGHT;
            }
            catch (EntryPointNotFoundException) { return false; }
            catch (DllNotFoundException) { return false; }
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct APPBARDATA
        {
            public int cbSize;
            public IntPtr hWnd;
            public uint uCallbackMessage;
            public uint uEdge;
            public RECT rc;
            public int lParam;
        }

        public static bool AppBarRegisterTop(IntPtr hWnd, RectI proposed, out RectI final)
        {
            final = proposed;
            try
            {
                APPBARDATA abd = new APPBARDATA();
                abd.cbSize = Marshal.SizeOf(typeof(APPBARDATA));
                abd.hWnd = hWnd;
                abd.uCallbackMessage = WM_TOPBAR_CALLBACK;
                abd.uEdge = ABE_TOP;
                abd.rc = new RECT();
                abd.rc.Left = proposed.Left; abd.rc.Top = proposed.Top;
                abd.rc.Right = proposed.Right; abd.rc.Bottom = proposed.Bottom;
                if (SHAppBarMessage(ABM_NEW, ref abd) == IntPtr.Zero) return false;
                SHAppBarMessage(ABM_QUERYPOS, ref abd);
                SHAppBarMessage(ABM_SETPOS, ref abd);
                final = new RectI(abd.rc.Left, abd.rc.Top, abd.rc.Right, abd.rc.Bottom);
                return true;
            }
            catch { return false; }
        }

        public static void AppBarRemove(IntPtr hWnd)
        {
            try
            {
                APPBARDATA abd = new APPBARDATA();
                abd.cbSize = Marshal.SizeOf(typeof(APPBARDATA));
                abd.hWnd = hWnd;
                SHAppBarMessage(ABM_REMOVE, ref abd);
            }
            catch { }
        }

        public static RectI GetVisualBounds(IntPtr hWnd)
        {
            RECT rect;
            if (DwmGetWindowAttribute(hWnd, DWMWA_EXTENDED_FRAME_BOUNDS, out rect, Marshal.SizeOf(typeof(RECT))) == 0)
            {
                RectI dwmRect = ToRectI(rect);
                if (!dwmRect.IsEmpty) return dwmRect;
            }
            if (GetWindowRect(hWnd, out rect))
                return ToRectI(rect);
            return new RectI(0, 0, 0, 0);
        }

        public static void GetDwmBorderInsets(IntPtr hWnd, out int left, out int top, out int right, out int bottom)
        {
            left = 0; top = 0; right = 0; bottom = 0;
            RECT winRect, frameRect;
            if (GetWindowRect(hWnd, out winRect) &&
                DwmGetWindowAttribute(hWnd, DWMWA_EXTENDED_FRAME_BOUNDS, out frameRect, Marshal.SizeOf(typeof(RECT))) == 0)
            {
                left = ClampInset(frameRect.Left - winRect.Left);
                top = ClampInset(frameRect.Top - winRect.Top);
                right = ClampInset(winRect.Right - frameRect.Right);
                bottom = ClampInset(winRect.Bottom - frameRect.Bottom);
            }
        }

        private static int ClampInset(int val)
        {
            if (val < 0) return 0;
            if (val > 32) return 32;
            return val;
        }

        public static bool QueryMinTrackSizeBudgeted(IntPtr hWnd, RectI area, uint timeout, out int minW, out int minH)
        {
            minW = BspTree.DefaultMinTileWidth; minH = BspTree.DefaultMinTileHeight;
            if (timeout == 0 || !IsWindow(hWnd) || IsHungAppWindow(hWnd)) return false;
            try
            {
                MINMAXINFO mmi = new MINMAXINFO();
                mmi.ptMaxSize.X = area.Width; mmi.ptMaxSize.Y = area.Height;
                mmi.ptMinTrackSize.X = minW; mmi.ptMinTrackSize.Y = minH;
                mmi.ptMaxTrackSize.X = area.Width * 2; mmi.ptMaxTrackSize.Y = area.Height * 2;
                IntPtr res;
                if (SendMessageTimeout(hWnd, WM_GETMINMAXINFO, IntPtr.Zero, ref mmi, SMTO_ABORTIFHUNG, timeout, out res) == IntPtr.Zero) return false;
                int l, t, r, b; GetDwmBorderInsets(hWnd, out l, out t, out r, out b);
                if (mmi.ptMinTrackSize.X > 0 && mmi.ptMinTrackSize.X <= area.Width * 2) minW = Math.Max(minW, mmi.ptMinTrackSize.X - l - r);
                if (mmi.ptMinTrackSize.Y > 0 && mmi.ptMinTrackSize.Y <= area.Height * 2) minH = Math.Max(minH, mmi.ptMinTrackSize.Y - t - b);
                return true;
            }
            catch { return false; }
        }

        public static List<MonitorSpec> EnumerateMonitors()
        {
            List<MonitorSpec> list = new List<MonitorSpec>();
            MonitorEnumDelegate callback = delegate(IntPtr hMon, IntPtr hdc, ref RECT lprc, IntPtr data)
            {
                MONITORINFOEX mi = new MONITORINFOEX();
                mi.cbSize = Marshal.SizeOf(typeof(MONITORINFOEX));
                if (GetMonitorInfo(hMon, ref mi))
                {
                    string id = string.IsNullOrEmpty(mi.szDevice) ? ("MON_" + hMon.ToInt64().ToString()) : mi.szDevice;

                    list.Add(new MonitorSpec(id, ToRectI(mi.rcWork), ToRectI(mi.rcMonitor), (mi.dwFlags & 1) != 0));
                }
                return true;
            };
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, callback, IntPtr.Zero);
            return list;
        }

        public static string GetMonitorIdForWindow(IntPtr hWnd)
        {
            IntPtr hMon = MonitorFromWindow(hWnd, MONITOR_DEFAULTTONEAREST);
            if (hMon == IntPtr.Zero) return null;
            MONITORINFOEX mi = new MONITORINFOEX();
            mi.cbSize = Marshal.SizeOf(typeof(MONITORINFOEX));
            if (GetMonitorInfo(hMon, ref mi))
            {
                return string.IsNullOrEmpty(mi.szDevice) ? ("MON_" + hMon.ToInt64().ToString()) : mi.szDevice;
            }
            return null;
        }

        public static string GetMonitorIdForPoint(int x, int y)
        {
            POINT p = new POINT(); p.X = x; p.Y = y;
            IntPtr hMon = MonitorFromPoint(p, MONITOR_DEFAULTTONEAREST);
            if (hMon == IntPtr.Zero) return null;
            MONITORINFOEX mi = new MONITORINFOEX();
            mi.cbSize = Marshal.SizeOf(typeof(MONITORINFOEX));
            if (GetMonitorInfo(hMon, ref mi))
            {
                return string.IsNullOrEmpty(mi.szDevice) ? ("MON_" + hMon.ToInt64().ToString()) : mi.szDevice;
            }
            return null;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string dmDeviceName;
            public short dmSpecVersion;
            public short dmDriverVersion;
            public short dmSize;
            public short dmDriverExtra;
            public int dmFields;
            public int dmPositionX;
            public int dmPositionY;
            public int dmDisplayOrientation;
            public int dmDisplayFixedOutput;
            public short dmColor;
            public short dmDuplex;
            public short dmYResolution;
            public short dmTTOption;
            public short dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string dmFormName;
            public short dmLogPixels;
            public int dmBitsPerPel;
            public int dmPelsWidth;
            public int dmPelsHeight;
            public int dmDisplayFlags;
            public int dmDisplayFrequency;
            public int dmICMMethod;
            public int dmICMIntent;
            public int dmMediaType;
            public int dmDitherType;
            public int dmReserved1;
            public int dmReserved2;
            public int dmPanningWidth;
            public int dmPanningHeight;
        }

        private const uint ENUM_CURRENT_SETTINGS = 0xFFFFFFFF;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern bool EnumDisplaySettings(string lpszDeviceName, uint iModeNum, ref DEVMODE lpDevMode);

        public static int GetMonitorRefreshIntervalMs(IntPtr hWnd)
        {
            try
            {
                string device = GetMonitorIdForWindow(hWnd);
                if (string.IsNullOrEmpty(device)) return 16;
                DEVMODE dm = new DEVMODE();
                dm.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
                if (!EnumDisplaySettings(device, ENUM_CURRENT_SETTINGS, ref dm)) return 16;
                if (dm.dmDisplayFrequency < 30 || dm.dmDisplayFrequency > 1000) return 16;
                int interval = 1000 / dm.dmDisplayFrequency;
                if (interval < 7) interval = 7;
                if (interval > 16) interval = 16;
                return interval;
            }
            catch { return 16; }
        }

        [DllImport("user32.dll", EntryPoint = "GetDpiForWindow")]
        public static extern uint QueryWindowDpi(IntPtr hwnd);

        public static int GetWindowDpi(IntPtr hwnd)
        {
            try { return (int)QueryWindowDpi(hwnd); }
            catch (EntryPointNotFoundException) { return 0; }
        }

        public static RectI ClampRestoreBounds(RectI bounds, List<MonitorSpec> liveMonitors)
        {
            if (bounds.IsEmpty || liveMonitors == null || liveMonitors.Count == 0) return bounds;
            RectI chosen = new RectI();
            long bestOverlap = -1;
            double bestDistance = double.MaxValue;
            for (int i = 0; i < liveMonitors.Count; i++)
            {
                RectI area = liveMonitors[i].WorkArea;
                if (area.IsEmpty) continue;
                if (area.ContainsRect(bounds)) return bounds;
                long overlap = Math.Max(0L, (long)Math.Min(bounds.Right, area.Right) - Math.Max(bounds.Left, area.Left)) *
                               Math.Max(0L, (long)Math.Min(bounds.Bottom, area.Bottom) - Math.Max(bounds.Top, area.Top));
                double cx = ((double)bounds.Left + bounds.Right) / 2.0;
                double cy = ((double)bounds.Top + bounds.Bottom) / 2.0;
                double dx = cx - Math.Max(area.Left, Math.Min(area.Right, cx));
                double dy = cy - Math.Max(area.Top, Math.Min(area.Bottom, cy));
                double distance = dx * dx + dy * dy;
                if (overlap > bestOverlap || (overlap == bestOverlap && distance < bestDistance))
                {
                    chosen = area;
                    bestOverlap = overlap;
                    bestDistance = distance;
                }
            }
            if (chosen.IsEmpty) return bounds;
            int width = Math.Min(bounds.Width, chosen.Width);
            int height = Math.Min(bounds.Height, chosen.Height);
            int x = Math.Max(chosen.Left, Math.Min(bounds.Left, chosen.Right - width));
            int y = Math.Max(chosen.Top, Math.Min(bounds.Top, chosen.Bottom - height));
            return RectI.FromXYWH(x, y, width, height);
        }

        public static bool IsShellWindow(IntPtr hWnd)
        {
            string cls = GetWindowClassName(hWnd);
            return cls == "Progman" || cls == "WorkerW" ||
                cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd";
        }

        public static bool IsBorderlessFullscreen(IntPtr hwnd)
        {
            int style = GetWindowLong(hwnd, GWL_STYLE);
            if ((style & WS_CAPTION) != 0 && (style & WS_POPUP) == 0) return false;
            IntPtr monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
            if (monitor == IntPtr.Zero) return false;
            MONITORINFOEX info = new MONITORINFOEX();
            info.cbSize = Marshal.SizeOf(typeof(MONITORINFOEX));
            if (!GetMonitorInfo(monitor, ref info)) return false;
            RectI bounds = GetVisualBounds(hwnd);
            return !bounds.IsEmpty && bounds.Left <= info.rcMonitor.Left + 2 && bounds.Top <= info.rcMonitor.Top + 2 &&
                bounds.Right >= info.rcMonitor.Right - 2 && bounds.Bottom >= info.rcMonitor.Bottom - 2;
        }

        public static string GetWindowClassName(IntPtr hWnd)
        {
            StringBuilder sb = new StringBuilder(128);
            int len = GetClassName(hWnd, sb, sb.Capacity);
            return (len > 0) ? sb.ToString(0, len) : "";
        }

        private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool QueryFullProcessImageNameW(IntPtr hProcess, uint dwFlags, System.Text.StringBuilder lpExeName, ref uint lpdwSize);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, uint dwProcessId);

        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr hObject);

        public static string GetProcessExeName(uint pid)
        {
            if (pid == 0) return "";
            IntPtr hProcess = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (hProcess == IntPtr.Zero) return "";
            try
            {
                System.Text.StringBuilder sb = new System.Text.StringBuilder(512); uint size = (uint)sb.Capacity;
                if (!QueryFullProcessImageNameW(hProcess, 0, sb, ref size)) return "";
                string path = sb.ToString(0, (int)size);
                int slash = path.LastIndexOf('\\');
                return slash >= 0 ? path.Substring(slash + 1) : path;
            }
            finally { CloseHandle(hProcess); }
        }

        public static string GetWindowTitle(IntPtr hWnd)
        {
            int len = GetWindowTextLength(hWnd);
            if (len <= 0) return "";
            StringBuilder sb = new StringBuilder(len + 1);
            GetWindowText(hWnd, sb, sb.Capacity);
            return sb.ToString();
        }

        public static MSLLHOOKSTRUCT ReadMouseLLHook(IntPtr lParam)
        {
            return (MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(MSLLHOOKSTRUCT));
        }

        public static uint FlashInfoSize()
        {
            return (uint)Marshal.SizeOf(typeof(FLASHWINFO));
        }

        public static int LastWin32Error()
        {
            return Marshal.GetLastWin32Error();
        }
    }

}
