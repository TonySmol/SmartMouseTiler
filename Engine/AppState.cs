using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SmartMouseTiler
{
    public sealed partial class SmartTilerEngine : ApplicationContext
    {

        public const string AppVersion = "3.6.0-RC1";

        private const int HotkeyIdCycleMode = 1001;

        private const int HotkeyIdToggleFloat = 1002;

        private const int HotkeyIdResetRatios = 1003;

        private const int HotkeyIdMoveLeft = 1010;

        private const int HotkeyIdMoveRight = 1011;

        private const int HotkeyIdMoveUp = 1012;

        private const int HotkeyIdMoveDown = 1013;

        private const int HotkeyIdFocusNext = 1014;

        private const int HotkeyIdFocusPrevious = 1015;

        private const int HotkeyIdSwapLeft = 1020;

        private static readonly HashSet<string> ExcludedClassNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Progman",
            "WorkerW",
            "Shell_TrayWnd",
            "Shell_SecondaryTrayWnd",
            "NotifyIconOverflowWindow",
            "Windows.UI.Core.CoreWindow",
            "ForegroundStaging",
            "MultitaskingViewFrame",
            "Xaml_WindowedPopupClass",
            "CEF-OSC-WIDGET",
            "vguiPopupWindow",
            "Chrome_RenderWidgetHostHWND",
            "Tooltips_class32",
            "TaskListThumbnailWnd",
            "DV2ControlHost",
            "TopLevelWindowForOverflowXamlIsland"
        };

        private readonly uint ownProcessId;

        private Control uiDispatcher;

        private volatile bool isExiting;

        private bool isInitialized;

        private bool isSynchronizing;

        private readonly ModeController modeController = new ModeController();

        private readonly WorkspaceManager workspace = new WorkspaceManager();

        private readonly HashSet<long> floatingWindows = new HashSet<long>();

        private readonly HashSet<long> unmanageableWindows = new HashSet<long>();

        private readonly Dictionary<long, long> unmanageableSince = new Dictionary<long, long>();
        private const long UnmanageableTtlMs = 30000;

        private int callbackFailures;

        private void SafeCallback(string name, Action body)
        {
            try { body(); callbackFailures = 0; }
            catch (Exception ex)
            {
                callbackFailures++;
                Logger.Write("error", "callback " + name + " #" + callbackFailures + ": " + ex);
                if (callbackFailures >= 10)
                {
                    EmergencyRestore();
                    StopAfterFailure();
                }
            }
        }

        private bool IsBlacklisted(long id)
        {
            if (!unmanageableWindows.Contains(id)) return false;
            long since;
            if (!unmanageableSince.TryGetValue(id, out since) || ClockMs - since > UnmanageableTtlMs)
            {
                unmanageableWindows.Remove(id);
                unmanageableSince.Remove(id);
                return false;
            }
            return true;
        }

        private readonly Dictionary<long, Size> minSizeCache = new Dictionary<long, Size>();

        private sealed class MinSizeContext
        {
            public string MonitorId;
            public RectI WorkArea;
            public int Dpi;
            public Size ReportedSize;
            public long NextRefresh;
        }

        private readonly Dictionary<long, MinSizeContext> minSizeContexts = new Dictionary<long, MinSizeContext>();

        private readonly Dictionary<long, uint> windowProcessIds = new Dictionary<long, uint>();

        private sealed class WindowMetadata
        {
            public uint Pid; public string ClassName; public string Exe; public bool Cloaked; public long Refresh;
        }

        private readonly Dictionary<long, WindowMetadata> metadataCache = new Dictionary<long, WindowMetadata>();

        private WindowMetadata ReadMetadata(IntPtr hwnd, uint pid)
        {
            long id = hwnd.ToInt64(); WindowMetadata data; long now = Stopwatch.GetTimestamp();
            if (metadataCache.TryGetValue(id, out data) && data.Pid == pid)
            {

                if (now < data.Refresh) return data;
                int cloaked; data.Cloaked = NativeMethods.DwmGetWindowAttribute(hwnd, NativeMethods.DWMWA_CLOAKED, out cloaked, sizeof(int)) == 0 && cloaked != 0;
                data.Refresh = now + Stopwatch.Frequency * 2L;
                return data;
            }
            long resolveStart = Stopwatch.GetTimestamp();
            data = new WindowMetadata(); data.Pid = pid; data.ClassName = NativeMethods.GetWindowClassName(hwnd);
            data.Exe = NativeMethods.GetProcessExeName(pid);
            int cloaked2; data.Cloaked = NativeMethods.DwmGetWindowAttribute(hwnd, NativeMethods.DWMWA_CLOAKED, out cloaked2, sizeof(int)) == 0 && cloaked2 != 0;
            data.Refresh = now + Stopwatch.Frequency * 2L; metadataCache[id] = data;
            double resolveMs = (Stopwatch.GetTimestamp() - resolveStart) * 1000.0 / Stopwatch.Frequency;
            if (resolveMs >= 50.0)
                Logger.Write("debug", "slow metadata resolve ms=" + resolveMs.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + " pid=" + pid + " exe=" + (data.Exe.Length == 0 ? "?" : data.Exe) + " class=" + data.ClassName);
            return data;
        }

        private sealed class MinSizeRequest
        {
            public long Id; public uint Pid; public MonitorSpec Monitor; public int Dpi;
        }

        private readonly List<MinSizeRequest> minSizeQueue = new List<MinSizeRequest>();

        private readonly HashSet<long> queuedMinSizes = new HashSet<long>();

        private Timer minSizeTimer;

        private readonly SyncScheduler syncScheduler = new SyncScheduler(5000);

        private TopBarController topBar;
        private static long ClockMs { get { return (long)(Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency); } }

        private Size GetCachedMinSize(IntPtr hwnd, MonitorSpec mon)
        {
            long id = hwnd.ToInt64(); long now = Stopwatch.GetTimestamp();
            int dpi = NativeMethods.GetWindowDpi(hwnd); MinSizeContext context; Size size;
            if (!minSizeCache.TryGetValue(id, out size)) size = new Size(140, 100);
            bool sameEnvironment = minSizeContexts.TryGetValue(id, out context) &&
                string.Equals(context.MonitorId, mon.Id, StringComparison.OrdinalIgnoreCase) &&
                context.WorkArea.ApproxEquals(mon.WorkArea, 0) && context.Dpi == dpi;
            if (!sameEnvironment)
            {
                size = new Size(140, 100); minSizeCache[id] = size;
            }

            bool refresh = !sameEnvironment || (context != null && now >= context.NextRefresh);
            if (refresh && queuedMinSizes.Add(id))
            {
                uint pid; NativeMethods.GetWindowThreadProcessId(hwnd, out pid);
                MinSizeRequest request = new MinSizeRequest(); request.Id = id; request.Pid = pid; request.Monitor = mon; request.Dpi = dpi;
                minSizeQueue.Add(request);
            }
            return size;
        }

        private void ProcessMinimumQueue(object sender, EventArgs e)
        {
            if (isExiting || isUserInteracting || isApplyingLayout || isSynchronizing || pendingRecovery.Count > 0 || minSizeQueue.Count == 0) return;
            long start = Stopwatch.GetTimestamp();
            MinSizeRequest request = minSizeQueue[0]; minSizeQueue.RemoveAt(0); queuedMinSizes.Remove(request.Id);
            IntPtr hwnd = new IntPtr(request.Id); uint pid;
            if (!NativeMethods.IsWindow(hwnd) || NativeMethods.IsHungAppWindow(hwnd)) return;
            NativeMethods.GetWindowThreadProcessId(hwnd, out pid);
            if (pid != request.Pid || request.Dpi != NativeMethods.GetWindowDpi(hwnd) ||
                !string.Equals(request.Monitor.Id, NativeMethods.GetMonitorIdForWindow(hwnd), StringComparison.OrdinalIgnoreCase)) return;
            int remaining = 5 - (int)Math.Ceiling((Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency);
            if (remaining <= 0) return;
            int mw, mh;
            if (!NativeMethods.QueryMinTrackSizeBudgeted(hwnd, request.Monitor.WorkArea, (uint)remaining, out mw, out mh)) return;
            NativeMethods.GetWindowThreadProcessId(hwnd, out pid);
            if (!NativeMethods.IsWindow(hwnd) || pid != request.Pid || request.Dpi != NativeMethods.GetWindowDpi(hwnd) ||
                !string.Equals(request.Monitor.Id, NativeMethods.GetMonitorIdForWindow(hwnd), StringComparison.OrdinalIgnoreCase)) return;
            List<MonitorSpec> live = NativeMethods.EnumerateMonitors(); bool valid = false;
            for (int i = 0; i < live.Count; i++) if (string.Equals(live[i].Id, request.Monitor.Id, StringComparison.OrdinalIgnoreCase) && live[i].WorkArea.Equals(request.Monitor.WorkArea)) valid = true;
            if (!valid) return;
            MinSizeContext old; Size size; minSizeCache.TryGetValue(request.Id, out size);
            bool same = minSizeContexts.TryGetValue(request.Id, out old) && old.Dpi == request.Dpi && old.WorkArea.Equals(request.Monitor.WorkArea) && string.Equals(old.MonitorId, request.Monitor.Id, StringComparison.OrdinalIgnoreCase);
            Size next = new Size(same && old.ReportedSize.Width == mw ? Math.Max(mw, size.Width) : mw,
                same && old.ReportedSize.Height == mh ? Math.Max(mh, size.Height) : mh);
            MinSizeContext context = new MinSizeContext(); context.MonitorId = request.Monitor.Id; context.WorkArea = request.Monitor.WorkArea;
            context.Dpi = request.Dpi; context.ReportedSize = new Size(mw, mh); context.NextRefresh = Stopwatch.GetTimestamp() + Stopwatch.Frequency * 5L;
            minSizeCache[request.Id] = next; minSizeContexts[request.Id] = context;
            if (!next.Equals(size)) ScheduleSync(30);
        }

        private sealed class StripDeviance
        {
            public RectI Target;
            public RectI LastRect;
            public bool Landed;
        }

        private readonly Dictionary<long, StripDeviance> stripDeviance = new Dictionary<long, StripDeviance>();

        private readonly Dictionary<string, WheelAccum> ribbonWheelAccum = new Dictionary<string, WheelAccum>();

        private bool isUserInteracting;

        private long swallowMoveEventsUntil;

        private long swallowMoveEventsFor;

        private long lastFloatToggleAt;

        private long lastFloatToggleFor;

        private IntPtr activeDragHwnd = IntPtr.Zero;

        private RectI dragStartRect;

        private RectI lastLiveResizeRect;

        private long lastLiveResizeTimestamp;

        private int liveResizeIntervalMs = 16;

        private bool isApplyingLayout;

        private long lastFocusedWindowId;

        private long lastCascadeFocusId;

        public long SuppressedCascadeForegroundHwnd;

        public long CascadeRotateFreezeUntilMs;

        private IntPtr lastAppForegroundWindow;

        private bool highResTimerActive;

        private Dictionary<long, RectI> liveSentTargets = new Dictionary<long, RectI>();

        private Dictionary<long, long> liveSentAt = new Dictionary<long, long>();

        private long liveResendAfterMs = 150;

        private DragStats dragStats;

        private bool sawLiveResizeTick;

        private bool grabIsResizeIntent;

        private int resizeSizeDrift;

        private RectI lastMotionRect;

        private long interactionStartedAtMs;

        private long lastInteractionEvidenceMs;

        private bool ribbonExcludeDeferred;

        private Dictionary<long, RectI> syncSentTargets = new Dictionary<long, RectI>();

        private Dictionary<long, RectI> observedBounds = new Dictionary<long, RectI>();
        private Dictionary<long, long> syncTargetFirstAt = new Dictionary<long, long>();
        private Dictionary<long, long> minSizeLearnedAt = new Dictionary<long, long>();
        private const long MinSizeTtlMs = 600000;

        private Dictionary<long, long> syncSentAt = new Dictionary<long, long>();

        private long syncResendAfterMs = 600;

        private HotkeyWindow hotkeyWindow;

        private string activeCycleHotkeyLabel = UiStrings.Text("None");

        private bool floatHotkeyRegistered;

        private bool resetHotkeyRegistered;

        private NotifyIcon trayIcon;

        private IntPtr menuTargetWindow;

        private uint activeCycleModifiers;

        private IntPtr currentTrayHIcon = IntPtr.Zero;

        private LayoutMode iconMode = (LayoutMode)(-1);

        private ToolStripMenuItem menuOff;

        private ToolStripMenuItem menuCascade;

        private ToolStripMenuItem menuTiling;

        private ToolStripMenuItem menuRibbon;

        private ToolStripMenuItem menuGap;

        private ToolStripMenuItem menuHotkeyInfo;

        private DropOverlayForm dropOverlay;

        private ModeToastForm modeToast;

        private NativeMethods.WinEventDelegate winEventDelegate;

        private readonly List<IntPtr> winEventHooks = new List<IntPtr>();

        private Timer debounceTimer;

        private Timer heartbeatTimer;

        private Timer syntheticDragTimer;

        private readonly Settings settings;

        public SmartTilerEngine()
        {
            settings = SettingsStore.Load();
            Logger.Configure(settings);
            UiStrings.Language = settings.Language;
            syncScheduler = new SyncScheduler(settings.HeartbeatMs);
            workspace.InnerGap = settings.Gaps;
            workspace.OuterGap = settings.Gaps / 2;
            workspace.TileMaximized = settings.TileMaximized;
            workspace.ReflowOnMinimize = settings.ReflowOnMinimize;

            workspace.RibbonSlotsH = settings.RibbonSlotsH;
            workspace.RibbonSlotsV = settings.RibbonSlotsV;
            workspace.RibbonMinRatio = settings.RibbonMinRatio;

            string initialMode = settings.StartMode == "last" ? settings.LastMode : settings.StartMode;
            modeController.SetMode(initialMode == "off" ? LayoutMode.Off : (initialMode == "cascade" ? LayoutMode.Cascade : (initialMode == "ribbon" ? LayoutMode.Ribbon : LayoutMode.Tiling)));
            ownProcessId = (uint)Process.GetCurrentProcess().Id;
            uiDispatcher = new Control();
            IntPtr dispatcherHandle = uiDispatcher.Handle;

            dropOverlay = new DropOverlayForm();
            modeToast = new ModeToastForm();

            hotkeyWindow = new HotkeyWindow();
            hotkeyWindow.HotkeyPressed += OnHotkeyPressed;
            hotkeyWindow.DisplayChanged += delegate() { ScheduleSync(60); };
            RegisterHotkeys();

            SetupTrayIcon();

            debounceTimer = new Timer();
            debounceTimer.Interval = 70;
            debounceTimer.Tick += OnDebounceTick;

            heartbeatTimer = new Timer();
            heartbeatTimer.Interval = settings.HeartbeatMs;
            heartbeatTimer.Tick += delegate(object s, EventArgs e)
            {
                SafeCallback("heartbeat", delegate
                {
                if (modeController.CurrentMode == LayoutMode.Off) MaintainOffState();
                if (modeController.CurrentMode != LayoutMode.Off && syncScheduler.IsDue(ClockMs) &&
                    !isUserInteracting &&
                    !NativeMethods.IsLeftMouseButtonDown())
                {
                    RunSync(0);
                }
                else if (isUserInteracting && !NativeMethods.IsWindow(activeDragHwnd))
                {
                    CancelActiveInteraction();
                    ScheduleSync(60);
                }
                });
            };
            heartbeatTimer.Start();

            syntheticDragTimer = new Timer();
            syntheticDragTimer.Interval = 25;
            syntheticDragTimer.Tick += OnSyntheticDragTick;

            if (modeController.CurrentMode == LayoutMode.Ribbon || modeController.CurrentMode == LayoutMode.Cascade) StartRibbonWheel();

            Logger.Write("info", "SmartMouseTiler " + AppVersion + " started");
            topBar = new TopBarController(this);
            if (topBar.Enabled) topBar.EnsureMonitors(NativeMethods.EnumerateMonitors());
            minSizeTimer = new Timer(); minSizeTimer.Interval = 25; minSizeTimer.Tick += delegate(object s, EventArgs e) { SafeCallback("minqueue", delegate { ProcessMinimumQueue(s, e); }); }; minSizeTimer.Start();

            try
            {
                bool elevated = false;
                try
                {
                    using (System.Security.Principal.WindowsIdentity wi = System.Security.Principal.WindowsIdentity.GetCurrent())
                        elevated = new System.Security.Principal.WindowsPrincipal(wi).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
                }
                catch (Exception) { }
                System.Diagnostics.Process.GetCurrentProcess().PriorityClass = System.Diagnostics.ProcessPriorityClass.AboveNormal;
                Logger.Write("info", "boot: priority=AboveNormal" + (elevated ? " (elevated)" : ""));
            }
            catch (Exception ex) { Logger.Write("warn", "boot: priority boost failed: " + ex.Message); }
            isInitialized = true;
            InstallWinEventHooks();
            SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
            SystemEvents.SessionEnding += OnSessionEnding;
            pendingRecovery = SessionFiles.Load();

            if (pendingRecovery.Count > 0)
            {
                List<MonitorSpec> bootMonitors = NativeMethods.EnumerateMonitors();
                for (int i = 0; i < pendingRecovery.Count; i++)
                {
                    IntPtr parkedHwnd = new IntPtr(pendingRecovery[i].Hwnd);
                    if (!NativeMethods.IsWindow(parkedHwnd) || NativeMethods.IsIconic(parkedHwnd)) continue;
                    RectI cur = NativeMethods.GetVisualBounds(parkedHwnd);
                    if (cur.Left > -30000) continue;
                    RectI back = NativeMethods.ClampRestoreBounds(pendingRecovery[i].Bounds, bootMonitors);
                    try
                    {
                        NativeMethods.SetWindowPos(parkedHwnd, IntPtr.Zero, back.Left, back.Top, back.Width, back.Height,
                            NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);
                    }
                    catch (Exception ex) { Logger.Write("warn", "boot unpark failed: " + ex.Message); }
                }
            }
            if (pendingRecovery.Count > 0)
            {
                DialogResult recover = MessageBox.Show(UiStrings.Text("A previous session ended unexpectedly. Restore saved window positions?"), "SmartMouseTiler", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (recover == DialogResult.Yes)
                {
                    RecoverPendingSession();
                    if (pendingRecovery.Count > 0) MessageBox.Show(UiStrings.Text("Some windows could not be matched or restored. Automatic tiling remains paused until this is resolved."), "SmartMouseTiler", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                else { pendingRecovery.Clear(); SessionFiles.Delete(); modeController.SetMode(LayoutMode.Off); }
            }
            UpdateModeIndicators(false);
        }

        public void Start() { RunSync(0); }

        public void StopAfterFailure() { ExitApp(); }

        private void ExitApp()
        {
            if (isExiting) return;
            isExiting = true;
            CancelActiveInteraction();

            if (debounceTimer != null) { debounceTimer.Stop(); debounceTimer.Dispose(); }
            if (heartbeatTimer != null) { heartbeatTimer.Stop(); heartbeatTimer.Dispose(); }
            if (syntheticDragTimer != null) { syntheticDragTimer.Stop(); syntheticDragTimer.Dispose(); }
            StopRibbonWheel();
            if (minSizeTimer != null) { minSizeTimer.Stop(); minSizeTimer.Dispose(); }

            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
            SystemEvents.SessionEnding -= OnSessionEnding;

            for (int i = 0; i < winEventHooks.Count; i++)
            {
                NativeMethods.UnhookWinEvent(winEventHooks[i]);
            }
            winEventHooks.Clear();

            if (hotkeyWindow != null)
            {
                NativeMethods.UnregisterHotKey(hotkeyWindow.Handle, HotkeyIdCycleMode);
                NativeMethods.UnregisterHotKey(hotkeyWindow.Handle, HotkeyIdToggleFloat);
                NativeMethods.UnregisterHotKey(hotkeyWindow.Handle, HotkeyIdResetRatios);
                NativeMethods.UnregisterHotKey(hotkeyWindow.Handle, HotkeyIdMoveLeft);
                NativeMethods.UnregisterHotKey(hotkeyWindow.Handle, HotkeyIdMoveRight);
                NativeMethods.UnregisterHotKey(hotkeyWindow.Handle, HotkeyIdMoveUp);
                NativeMethods.UnregisterHotKey(hotkeyWindow.Handle, HotkeyIdMoveDown);
                NativeMethods.UnregisterHotKey(hotkeyWindow.Handle, HotkeyIdFocusNext);
                NativeMethods.UnregisterHotKey(hotkeyWindow.Handle, HotkeyIdFocusPrevious);
                for (int i = 0; i < 4; i++) NativeMethods.UnregisterHotKey(hotkeyWindow.Handle, HotkeyIdSwapLeft + i);
                hotkeyWindow.Dispose();
            }

            if (topBar != null) { topBar.Shutdown(); topBar = null; }

            RestoreManagedWindows();

            if (dropOverlay != null) dropOverlay.Dispose();
            if (modeToast != null) modeToast.Dispose();

            if (trayIcon != null)
            {
                trayIcon.Visible = false;
                if (trayIcon.Icon != null) trayIcon.Icon.Dispose();
                trayIcon.Dispose();
            }
            if (currentTrayHIcon != IntPtr.Zero)
            {
                NativeMethods.DestroyIcon(currentTrayHIcon);
                currentTrayHIcon = IntPtr.Zero;
            }

            if (uiDispatcher != null) uiDispatcher.Dispose();
            Application.Exit();
        }
    }
}
