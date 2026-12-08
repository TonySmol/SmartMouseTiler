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
    public sealed partial class SmartTilerEngine
    {

        private void PostToUi(Action action)
        {
            if (isExiting || uiDispatcher == null || uiDispatcher.IsDisposed) return;
            try { uiDispatcher.BeginInvoke((MethodInvoker)delegate { if (!isExiting) action(); }); }
            catch (InvalidOperationException) { }
        }

        private void OnDisplaySettingsChanged(object sender, EventArgs e)
        {
            PostToUi(delegate { ScheduleSync(120); });
        }

        private void OnSessionEnding(object sender, SessionEndingEventArgs e)
        {
            if (isExiting || uiDispatcher == null || uiDispatcher.IsDisposed) return;
            try
            {
                if (uiDispatcher.InvokeRequired)
                    uiDispatcher.Invoke((MethodInvoker)delegate { if (!isExiting) RestoreManagedWindows(); });
                else RestoreManagedWindows();
            }
            catch (InvalidOperationException) { }
        }

        private void OnDebounceTick(object sender, EventArgs e)
        {
            SafeCallback("debounce", delegate { OnDebounceTickCore(sender, e); });
        }

        private void OnDebounceTickCore(object sender, EventArgs e)
        {
            debounceTimer.Stop();
            if (isExiting || modeController.CurrentMode == LayoutMode.Off) return;
            if (isUserInteracting)
            {

                if (!NativeMethods.IsLeftMouseButtonDown() &&
                    ClockMs - lastInteractionEvidenceMs > 250 &&
                    !NativeMethods.IsWindowInMoveSizeLoop(activeDragHwnd))
                {
                    Logger.Write("warn", "interaction watchdog: lost MOVESIZEEND, hwnd=" + activeDragHwnd + " — gesture cancelled");
                    CancelActiveInteraction();
                    ScheduleSync(75);
                    return;
                }
                ScheduleSync(60);
                return;
            }
            if (NativeMethods.IsLeftMouseButtonDown())
            {
                ScheduleSync(60);
                return;
            }
            RunSync(0);
        }

        private void ScheduleSync(int delayMs)
        {
            if (isExiting || !isInitialized || debounceTimer == null || modeController.CurrentMode == LayoutMode.Off) return;
            if (uiDispatcher != null && uiDispatcher.InvokeRequired)
            {
                PostToUi(delegate { ScheduleSync(delayMs); });
                return;
            }
            debounceTimer.Stop();
            syncScheduler.Request(ClockMs, delayMs);
            debounceTimer.Interval = Math.Max(30, delayMs);
            debounceTimer.Start();
        }

        private DateTime lastOverflowToast = DateTime.MinValue;

        private int currentOverflowCount;

        private void RunSync(int reconcileDepth)
        {
            if (isExiting || modeController.CurrentMode == LayoutMode.Off || pendingRecovery.Count > 0) return;
            if (isUserInteracting || isApplyingLayout || isSynchronizing) return;
            isSynchronizing = true;
            long start = Stopwatch.GetTimestamp();

            long tCollect0 = start; long tLayout0 = 0; long tApply0 = 0; long tApply1 = 0;
            try { RunSyncCore(reconcileDepth, ref tLayout0, ref tApply0, ref tApply1, tCollect0); }
            finally
            {
                isSynchronizing = false; syncScheduler.Completed(ClockMs);
                heartbeatTimer.Stop(); heartbeatTimer.Start();
                double total = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
                if (total >= 100.0)
                {

                    double collect = ((tLayout0 - tCollect0)) * 1000.0 / Stopwatch.Frequency;
                    string split = "";
                    if (tApply1 > 0)
                    {
                        double layout = (tApply0 - tLayout0) * 1000.0 / Stopwatch.Frequency;
                        double apply = (tApply1 - tApply0) * 1000.0 / Stopwatch.Frequency;
                        split = " (collect=" + collect.ToString("F1", System.Globalization.CultureInfo.InvariantCulture)
                              + " layout=" + layout.ToString("F1", System.Globalization.CultureInfo.InvariantCulture)
                              + " apply=" + apply.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + ")";
                    }
                    Logger.Write("debug", "Sync ms=" + total.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + split);
                }
                else Logger.Write("debug", "Sync ms=" + total.ToString("F2", System.Globalization.CultureInfo.InvariantCulture));
            }
        }

        private void RunSyncCore0(int reconcileDepth)
        {
            long tLayout0 = 0, tApply0 = 0, tApply1 = 0;
            RunSyncCore(reconcileDepth, ref tLayout0, ref tApply0, ref tApply1, Stopwatch.GetTimestamp());
        }

        private void RunSyncCore(int reconcileDepth, ref long tLayout0, ref long tApply0, ref long tApply1, long tCollect0)
        {

            List<MonitorSpec> liveMonitors = NativeMethods.EnumerateMonitors();
            if (liveMonitors.Count == 0) return;

            if (topBar != null) { topBar.SyncBegin(); topBar.EnsureMonitors(liveMonitors); }

            Dictionary<string, MonitorSpec> monMap = new Dictionary<string, MonitorSpec>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < liveMonitors.Count; i++)
            {
                monMap[liveMonitors[i].Id] = liveMonitors[i];
            }

            HashSet<long> aliveIds = new HashSet<long>();
            List<WindowSpec> eligible = CollectEligibleWindows(monMap, aliveIds);

            for (int i = 0; i < eligible.Count; i++)
            {
                if (eligible[i].State == WindowState.Normal)
                    modeController.RecordOriginalBoundsOnce(eligible[i].Id, eligible[i].CurrentBounds);
            }

            modeController.PruneDeadWindows(aliveIds);
            PruneDeadCaches(aliveIds);
            PersistSession(false);

            if (modeController.CurrentMode == LayoutMode.Tiling)
            {
                tLayout0 = Stopwatch.GetTimestamp();
                IntPtr fg = NativeMethods.GetForegroundWindow();
                long focusId = (fg != IntPtr.Zero) ? fg.ToInt64() : lastFocusedWindowId;
                SyncResult res = workspace.SyncTiling(liveMonitors, eligible, focusId);
                currentOverflowCount = res.OverflowWindowIds.Count;

                if (currentOverflowCount > 0 && (DateTime.Now - lastOverflowToast).TotalSeconds >= 5)
                {

                    if (trayIcon != null)
                    {
                        trayIcon.BalloonTipTitle = "SmartMouseTiler " + AppVersion;
                        trayIcon.BalloonTipText = UiStrings.Overflow(currentOverflowCount);
                        trayIcon.ShowBalloonTip(3000);
                    }
                    lastOverflowToast = DateTime.Now;
                }
                UpdateModeIndicators(false);
                tApply0 = Stopwatch.GetTimestamp();
                ApplyPlacements(res.Placements, true, reconcileDepth);
                tApply1 = Stopwatch.GetTimestamp();
            }
            else if (modeController.CurrentMode == LayoutMode.Cascade)
            {
                tLayout0 = Stopwatch.GetTimestamp();

                if (ClockMs >= CascadeRotateFreezeUntilMs)
                {
                    int stepPx = NativeMethods.GetCascadeStepPx();
                    List<WindowPlacement> cascadePlacements = workspace.ComputeCascade(liveMonitors, eligible, 0, stepPx);

                    if (workspace.LastCascadeDepthCollisions > 0)
                        Logger.Write("warn", "cascade: depth collisions = " + workspace.LastCascadeDepthCollisions);
                    tApply0 = Stopwatch.GetTimestamp();
                    ApplyPlacements(cascadePlacements, false, 0, true);
                    tApply1 = Stopwatch.GetTimestamp();
                }

                CascadeCardSetDiff(liveMonitors);
            }
            else if (modeController.CurrentMode == LayoutMode.Ribbon)
            {

                tLayout0 = Stopwatch.GetTimestamp();
                IntPtr fgRibbon = NativeMethods.GetForegroundWindow();
                long focusId = (fgRibbon != IntPtr.Zero) ? fgRibbon.ToInt64() : lastFocusedWindowId;
                List<WindowPlacement> ribbonPlacements = workspace.SyncPages(liveMonitors, eligible, focusId);
                tApply0 = Stopwatch.GetTimestamp();

                StripDeviancePass(liveMonitors, eligible, ribbonPlacements);
                long pageDragExclude = isUserInteracting && activeDragHwnd != IntPtr.Zero ? activeDragHwnd.ToInt64() : 0;
                ParkInactivePageWindows(pageDragExclude);
                ApplyPlacements(ribbonPlacements, false, 0);
                ReturnForeignPageWindows();
                tApply1 = Stopwatch.GetTimestamp();
            }

            if (topBar != null) { topBar.SyncEnd(); topBar.RefreshContent(); }

            if (auditSkips.Count > 0)
            {
                List<string> parts = new List<string>();
                foreach (KeyValuePair<long, string> kv in auditSkips)
                    parts.Add("#" + kv.Key.ToString(System.Globalization.CultureInfo.InvariantCulture) + "=" + kv.Value);
                parts.Sort();
                string sig = string.Join(",", parts.ToArray());
                if (sig != lastAuditSignature)
                {
                    Logger.Write("audit", "out-of-layout: " + sig);
                    lastAuditSignature = sig;
                }
            }
            else if (lastAuditSignature != null && lastAuditSignature.Length > 0) { lastAuditSignature = ""; Logger.Write("audit", "out-of-layout: (none)"); }
        }

        internal const int PageParkX = -32000;
        internal const int PageParkY = -32000;

        private void ParkInactivePageWindows(long excludeDragged)
        {
            List<long> park = workspace.GetParkedPageWindowIds(excludeDragged);
            for (int i = 0; i < park.Count; i++)
            {
                IntPtr hwnd = new IntPtr(park[i]);
                if (!NativeMethods.IsWindow(hwnd) || NativeMethods.IsIconic(hwnd)) continue;
                RectI cur = NativeMethods.GetVisualBounds(hwnd);
                if (cur.Left <= PageParkX + 2000 && cur.Top <= PageParkY + 2000) continue;
                try
                {
                    NativeMethods.SetWindowPos(hwnd, IntPtr.Zero, PageParkX, PageParkY, 0, 0,
                        NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);
                }
                catch (Exception ex) { Logger.Write("warn", "page park failed: " + ex.Message); }
            }
        }

        private void UnparkRibbonWindowsToOwners()
        {
            List<long> parked = workspace.GetParkedPageWindowIds(0);
            if (parked.Count == 0) return;
            List<MonitorSpec> live = NativeMethods.EnumerateMonitors();
            if (live.Count == 0) return;
            for (int i = 0; i < parked.Count; i++)
            {
                IntPtr hwnd = new IntPtr(parked[i]);
                if (!NativeMethods.IsWindow(hwnd)) continue;
                RectI cur = NativeMethods.GetVisualBounds(hwnd);
                if (cur.Left > PageParkX + 2000) continue;
                string ownerMonId = null;
                workspace.TryGetMonitorId(parked[i], out ownerMonId);
                MonitorSpec mon = live[0];
                for (int m = 0; m < live.Count; m++)
                    if (live[m].Id == ownerMonId) { mon = live[m]; break; }
                RectI wa = mon.WorkArea;
                try
                {
                    NativeMethods.SetWindowPos(hwnd, IntPtr.Zero, wa.Left + 8, wa.Top + 8, 0, 0,
                        NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);
                }
                catch (Exception ex) { Logger.Write("warn", "mode-exit unpark failed: " + ex.Message); }
            }
        }

        private void ReturnForeignPageWindows()
        {
            List<long> foreign = workspace.GetForeignActivePageWindowIds();
            if (foreign.Count == 0) return;
            List<MonitorSpec> live = NativeMethods.EnumerateMonitors();
            if (live.Count == 0) return;
            for (int i = 0; i < foreign.Count; i++)
            {
                IntPtr hwnd = new IntPtr(foreign[i]);
                if (!NativeMethods.IsWindow(hwnd)) continue;
                RectI cur = NativeMethods.GetVisualBounds(hwnd);
                if (cur.Left > PageParkX + 2000) continue;
                string ownerMonId = null;
                workspace.TryGetMonitorId(foreign[i], out ownerMonId);
                MonitorSpec mon = live[0];
                bool found = false;
                for (int m = 0; m < live.Count; m++)
                    if (live[m].Id == ownerMonId) { mon = live[m]; found = true; break; }
                if (!found) mon = live[0];
                RectI wa = mon.WorkArea;
                try
                {
                    NativeMethods.SetWindowPos(hwnd, IntPtr.Zero, wa.Left, wa.Top, wa.Width, wa.Height,
                        NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);
                }
                catch (Exception ex) { Logger.Write("warn", "page foreign return failed: " + ex.Message); }
            }
        }

        private void StripDeviancePass(List<MonitorSpec> liveMonitors, List<WindowSpec> eligible, List<WindowPlacement> placements)
        {
            if (placements.Count == 0) { stripDeviance.Clear(); return; }
            Dictionary<long, RectI> actualById = new Dictionary<long, RectI>();
            for (int i = 0; i < eligible.Count; i++)
            {
                if (!eligible[i].CurrentBounds.IsEmpty) actualById[eligible[i].Id] = eligible[i].CurrentBounds;
            }
            HashSet<long> currentIds = new HashSet<long>();
            for (int i = 0; i < placements.Count; i++)
            {
                WindowPlacement p = placements[i];
                currentIds.Add(p.Id);
                RectI actual;
                if (!actualById.TryGetValue(p.Id, out actual)) continue;
                if (IsBlacklisted(p.Id) || floatingWindows.Contains(p.Id)) continue;
                if (workspace.IsStripForeign(p.Id)) continue;
                StripDeviance d;
                if (!stripDeviance.TryGetValue(p.Id, out d)) { d = new StripDeviance(); stripDeviance[p.Id] = d; }
                if (!d.Target.Equals(p.Bounds))
                {

                    d.Target = p.Bounds; d.LastRect = actual; d.Landed = false;
                    workspace.StripDevianceTick(p.Id, false);
                    continue;
                }
                if (actual.ApproxEquals(p.Bounds, 2))
                {
                    d.Landed = true; d.LastRect = actual;
                    workspace.StripDevianceTick(p.Id, false);
                    continue;
                }
                if (!d.Landed) { d.LastRect = actual; continue; }
                if (actual.ApproxEquals(d.LastRect, 2)) continue;

                d.LastRect = actual;
                if (!workspace.StripDevianceTick(p.Id, true)) continue;

                workspace.ClearStripDeviance(p.Id);
                d.Landed = false;
                IntPtr hwnd = new IntPtr(p.Id);
                if (!NativeMethods.IsWindow(hwnd)) continue;
                bool parked = true;
                for (int m = 0; m < liveMonitors.Count; m++)
                {
                    RectI b = liveMonitors[m].FullBounds;
                    if (p.Bounds.Left < b.Right && b.Left < p.Bounds.Right && p.Bounds.Top < b.Bottom && b.Top < p.Bounds.Bottom) { parked = false; break; }
                }
                if (parked)
                {

                    try
                    {
                        string ownerMonId = null;
                        workspace.TryGetMonitorId(p.Id, out ownerMonId);
                        RectI wa = liveMonitors[0].WorkArea;
                        for (int m = 0; m < liveMonitors.Count; m++)
                            if (liveMonitors[m].Id == ownerMonId) { wa = liveMonitors[m].WorkArea; break; }
                        NativeMethods.SetWindowPos(hwnd, IntPtr.Zero, wa.Left + 8, wa.Top + 8, 0, 0,
                            NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);
                    }
                    catch { }
                    NativeMethods.ShowWindow(hwnd, NativeMethods.SW_MINIMIZE);
                    Logger.Write("warn", "strip: window " + p.Id + " resists parking 3x — minimized onscreen (slot kept)");
                }
                else
                {
                    workspace.MarkStripForeign(p.Id);
                    Logger.Write("warn", "strip: window " + p.Id + " rejects placement 3x — unmanaged (slot kept)");

                    PostToUi(delegate
                    {
                        if (modeToast != null) modeToast.ShowMessage(UiStrings.Text("STRIP: UNMANAGED"), Color.FromArgb(151, 90, 205));
                    });
                }
            }

            List<long> stale = new List<long>();
            foreach (KeyValuePair<long, StripDeviance> kv in stripDeviance)
            {
                if (!currentIds.Contains(kv.Key)) stale.Add(kv.Key);
            }
            for (int i = 0; i < stale.Count; i++) stripDeviance.Remove(stale[i]);
        }

        private static string AddToken(string list, string value) { return ExclusionRules.Add(list, value); }

        private static bool ContainsToken(string list, string value) { return ExclusionRules.Matches(list, value, false); }

        private Dictionary<long, string> auditSkips = new Dictionary<long, string>();

        private Dictionary<string, HashSet<long>> lastCascadeCardSet = new Dictionary<string, HashSet<long>>();
        private string lastAuditSignature = "";

        private List<WindowSpec> CollectEligibleWindows(Dictionary<string, MonitorSpec> monMap, HashSet<long> aliveIds)
        {
            List<WindowSpec> result = new List<WindowSpec>();
            auditSkips.Clear();

            NativeMethods.EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
            {
                if (!NativeMethods.IsWindow(hWnd)) return true;
                long id = hWnd.ToInt64();
                aliveIds.Add(id);
                uint pid;
                NativeMethods.GetWindowThreadProcessId(hWnd, out pid);
                uint previousPid;
                if (windowProcessIds.TryGetValue(id, out previousPid) && previousPid != pid) ForgetWindowState(id);
                windowProcessIds[id] = pid;

                if (floatingWindows.Contains(id) || IsBlacklisted(id))
                    return true;

                if (pid == 0 || pid == ownProcessId) return true;
                WindowMetadata metadata = ReadMetadata(hWnd, pid);

                if (IsShellProgressDialog(id, metadata))
                {
                    if (workspace.ContainsWindow(id) && !floatingWindows.Contains(id)) FloatDetachedWindow(id, hWnd);
                    return true;
                }

                if ((string.Equals(metadata.Exe, "explorer.exe", StringComparison.OrdinalIgnoreCase) && metadata.ClassName == "#32770") ||
                    ContainsToken(settings.ExcludeClass, metadata.ClassName) || ContainsToken(settings.ExcludeProcess, metadata.Exe) ||
                    ExclusionRules.Matches(settings.ExcludeTitleSubstring, NativeMethods.GetWindowTitle(hWnd), true))
                { workspace.RemoveWindow(id); return true; }

                WindowState state = WindowState.Normal;
                if (NativeMethods.IsIconic(hWnd)) state = WindowState.Minimized;
                else if (NativeMethods.IsZoomed(hWnd)) state = WindowState.Maximized;
                else if (NativeMethods.IsHungAppWindow(hWnd)) state = WindowState.Hung;

                if (state != WindowState.Minimized && state != WindowState.Hung && NativeMethods.IsBorderlessFullscreen(hWnd))
                {

                    bool enrolledFs = workspace.ContainsWindow(id);

                    if (topBar != null && !enrolledFs &&
                        !NativeMethods.IsShellWindow(hWnd) && state != WindowState.Maximized &&
                        NativeMethods.GetForegroundWindow() == hWnd)
                        topBar.NoteFullscreen(NativeMethods.GetMonitorIdForWindow(hWnd));
                    if (enrolledFs && state == WindowState.Normal && IsWhereWePutIt(id, hWnd))
                    {

                    }
                    else if (enrolledFs && (modeController.CurrentMode == LayoutMode.Ribbon || modeController.CurrentMode == LayoutMode.Cascade))
                    {

                        auditSkips[id] = "foreign(fullscreen, slot kept)";
                        state = WindowState.Foreign;
                    }
                    else
                    {

                        return true;
                    }
                }
                if (state != WindowState.Normal && workspace.ContainsWindow(id))
                {
                    string parkedMon = NativeMethods.GetMonitorIdForWindow(hWnd);
                    if ((string.IsNullOrEmpty(parkedMon) || !monMap.ContainsKey(parkedMon)) &&
                        modeController.CurrentMode == LayoutMode.Cascade && workspace.IsCascadeEnrolled(id))
                    {
                        string homeMon;
                        if (workspace.TryGetCascadeHome(id, out homeMon)) parkedMon = homeMon;
                    }
                    if (!string.IsNullOrEmpty(parkedMon) && monMap.ContainsKey(parkedMon))
                    {
                        Size parkedMin;
                        if (!minSizeCache.TryGetValue(id, out parkedMin)) parkedMin = new Size(BspTree.DefaultMinTileWidth, BspTree.DefaultMinTileHeight);

                        bool restoreMax = WindowPolicy.ShouldRestoreMaximized(state, workspace.TileMaximized)
                            && modeController.CurrentMode != LayoutMode.Ribbon

                            || (modeController.CurrentMode == LayoutMode.Ribbon && state == WindowState.Maximized && !workspace.IsRibbonEnrolled(id));
                        if (restoreMax && !NativeMethods.IsHungAppWindow(hWnd))
                        {
                            NativeMethods.ShowWindow(hWnd, NativeMethods.SW_RESTORE);
                            if (!NativeMethods.IsZoomed(hWnd)) state = WindowState.Normal;
                        }
                        if (state == WindowState.Hung) auditSkips[id] = "hung(app busy/frozen, slot kept)";
                        result.Add(new WindowSpec(id, parkedMon, parkedMin.Width, parkedMin.Height, NativeMethods.GetVisualBounds(hWnd), state, (int)pid));
                    }
                    return true;
                }

                if (state == WindowState.Hung || state == WindowState.Minimized)
                {
                    if (modeController.CurrentMode == LayoutMode.Cascade && workspace.IsCascadeEnrolled(id))
                    {
                        string keepMon = NativeMethods.GetMonitorIdForWindow(hWnd);
                        if (string.IsNullOrEmpty(keepMon) || !monMap.ContainsKey(keepMon))
                        {
                            string homeMon;
                            if (workspace.TryGetCascadeHome(id, out homeMon)) keepMon = homeMon;
                        }
                        if (!string.IsNullOrEmpty(keepMon) && monMap.ContainsKey(keepMon))
                        {
                            result.Add(new WindowSpec(id, keepMon, 140, 100, NativeMethods.GetVisualBounds(hWnd), state, (int)pid));
                            return true;
                        }
                    }
                    if (state == WindowState.Hung) return true;
                }
                if (!NativeMethods.IsWindowVisible(hWnd))
                {

                    if (workspace.ContainsWindow(id))
                    {
                        string hiddenMon = NativeMethods.GetMonitorIdForWindow(hWnd);
                        if (!string.IsNullOrEmpty(hiddenMon) && monMap.ContainsKey(hiddenMon))
                        {
                            Size hiddenMin; if (!minSizeCache.TryGetValue(id, out hiddenMin)) hiddenMin = new Size(140, 100);
                            result.Add(new WindowSpec(id, hiddenMon, hiddenMin.Width, hiddenMin.Height, new RectI(), WindowState.Cloaked, (int)pid));
                        }
                        else auditSkips[id] = "hidden(unresolved monitor)";
                    }
                    return true;
                }

                if (NativeMethods.GetWindow(hWnd, NativeMethods.GW_OWNER) != IntPtr.Zero)
                    return true;

                if (metadata.Cloaked)
                {
                    if (workspace.ContainsWindow(id))
                    {
                        string hiddenMon = NativeMethods.GetMonitorIdForWindow(hWnd);
                        if (!string.IsNullOrEmpty(hiddenMon) && monMap.ContainsKey(hiddenMon))
                        {
                            Size hiddenMin; if (!minSizeCache.TryGetValue(id, out hiddenMin)) hiddenMin = new Size(140, 100);
                            result.Add(new WindowSpec(id, hiddenMon, hiddenMin.Width, hiddenMin.Height, new RectI(), WindowState.Cloaked, (int)pid));
                            auditSkips[id] = "cloaked(virtual desktop/suspended, slot kept)";
                        }
                    }
                    return true;
                }

                int style = NativeMethods.GetWindowLong(hWnd, NativeMethods.GWL_STYLE);
                int exStyle = NativeMethods.GetWindowLong(hWnd, NativeMethods.GWL_EXSTYLE);

                if ((style & NativeMethods.WS_CHILD) != 0) return true;
                if ((style & NativeMethods.WS_DISABLED) != 0) return true;
                if ((style & NativeMethods.WS_THICKFRAME) == 0) return true;
                if ((exStyle & NativeMethods.WS_EX_TOOLWINDOW) != 0) return true;
                if ((exStyle & NativeMethods.WS_EX_NOACTIVATE) != 0) return true;
                if ((exStyle & NativeMethods.WS_EX_TOPMOST) != 0) return true;

                string cls = metadata.ClassName;
                if (string.IsNullOrEmpty(cls) || ExcludedClassNames.Contains(cls) || ContainsToken(settings.ExcludeClass, cls))
                    return true;
                if (ContainsToken(settings.ExcludeProcess, metadata.Exe)) return true;

                string title = NativeMethods.GetWindowTitle(hWnd);
                if (string.IsNullOrEmpty(title) || title == "Program Manager" || ExclusionRules.Matches(settings.ExcludeTitleSubstring, title, true))
                    return true;

                string monId = NativeMethods.GetMonitorIdForWindow(hWnd);
                MonitorSpec mon;
                if (string.IsNullOrEmpty(monId) || !monMap.TryGetValue(monId, out mon))
                    return true;

                RectI visual = NativeMethods.GetVisualBounds(hWnd);
                if (visual.IsEmpty || visual.Width < 80 || visual.Height < 60)
                    return true;

                if (WindowPolicy.ShouldRestoreMaximized(state, workspace.TileMaximized) ||
                    (modeController.CurrentMode == LayoutMode.Ribbon && state == WindowState.Maximized))
                {
                    if (!NativeMethods.IsHungAppWindow(hWnd))
                    {
                        NativeMethods.ShowWindow(hWnd, NativeMethods.SW_RESTORE);
                        if (!NativeMethods.IsZoomed(hWnd)) { state = WindowState.Normal; visual = NativeMethods.GetVisualBounds(hWnd); }
                    }
                }
                Size minSize = state == WindowState.Normal ? GetCachedMinSize(hWnd, mon) : new Size(140, 100);
                result.Add(new WindowSpec(id, monId, minSize.Width, minSize.Height, visual, state, (int)pid));
                return true;
            }, IntPtr.Zero);

            foreach (KeyValuePair<long, uint> item in new Dictionary<long, uint>(windowProcessIds))
            {
                IntPtr hwnd = new IntPtr(item.Key); uint pid;
                if (!NativeMethods.IsWindow(hwnd)) { ForgetWindowState(item.Key); continue; }
                NativeMethods.GetWindowThreadProcessId(hwnd, out pid);
                if (pid != item.Value) { ForgetWindowState(item.Key); continue; }
                aliveIds.Add(item.Key);
            }
            HashSet<long> included = new HashSet<long>();
            foreach (WindowSpec spec in result) included.Add(spec.Id);
            foreach (WindowSpec parkedSnapshot in workspace.GetParkedSnapshot())
            {
                WindowSpec parked = parkedSnapshot;
                if (!aliveIds.Contains(parked.Id) || included.Contains(parked.Id)) continue;
                IntPtr hwnd = new IntPtr(parked.Id);
                WindowMetadata metadata = ReadMetadata(hwnd, (uint)parked.ProcessId);
                if (!IsEligibleForTiling(hwnd, metadata, monMap)) { ForgetWindowState(parked.Id); continue; }
                bool minimized = NativeMethods.IsIconic(hwnd);
                bool maximized = NativeMethods.IsZoomed(hwnd);
                bool hung = NativeMethods.IsHungAppWindow(hwnd);
                bool fullscreen = !minimized && !hung && NativeMethods.IsBorderlessFullscreen(hwnd);

                bool fullscreenForBar = fullscreen && !maximized;
                string liveMonitor = NativeMethods.GetMonitorIdForWindow(hwnd);
                if (fullscreenForBar && topBar != null) topBar.NoteFullscreen(liveMonitor);
                bool monitorUnavailable = string.IsNullOrEmpty(liveMonitor) || !monMap.ContainsKey(liveMonitor);
                bool transient = minimized || hung || metadata.Cloaked || fullscreen || monitorUnavailable || (maximized && !workspace.TileMaximized);
                if (transient)
                {
                    parked.State = minimized ? WindowState.Minimized : (maximized ? WindowState.Maximized : (hung ? WindowState.Hung : WindowState.Cloaked));
                    result.Add(parked);
                    continue;
                }
                if (IsEligibleForTiling(hwnd, metadata, monMap))
                {
                    parked.State = WindowState.Cloaked;
                    result.Add(parked);
                    continue;
                }
                ForgetWindowState(parked.Id);
            }
            return result;
        }

        private bool IsEligibleForTiling(IntPtr hwnd, WindowMetadata metadata, Dictionary<string, MonitorSpec> monMap)
        {
            if (hwnd == IntPtr.Zero || !NativeMethods.IsWindow(hwnd)) return false;
            uint pid; NativeMethods.GetWindowThreadProcessId(hwnd, out pid);
            if (pid == 0 || pid == ownProcessId || floatingWindows.Contains(hwnd.ToInt64()) || IsBlacklisted(hwnd.ToInt64())) return false;
            if ((string.Equals(metadata.Exe, "explorer.exe", StringComparison.OrdinalIgnoreCase) && metadata.ClassName == "#32770") ||
                string.IsNullOrEmpty(metadata.ClassName) || ExcludedClassNames.Contains(metadata.ClassName) ||
                ContainsToken(settings.ExcludeClass, metadata.ClassName) || ContainsToken(settings.ExcludeProcess, metadata.Exe) ||
                ExclusionRules.Matches(settings.ExcludeTitleSubstring, NativeMethods.GetWindowTitle(hwnd), true)) return false;
            bool borderlessFullscreen = NativeMethods.IsBorderlessFullscreen(hwnd);
            if (!metadata.Cloaked && !NativeMethods.IsIconic(hwnd) && !NativeMethods.IsHungAppWindow(hwnd) && !borderlessFullscreen)
            {
                if (!NativeMethods.IsWindowVisible(hwnd) || NativeMethods.GetWindow(hwnd, NativeMethods.GW_OWNER) != IntPtr.Zero) return false;
                int style = NativeMethods.GetWindowLong(hwnd, NativeMethods.GWL_STYLE);
                int exStyle = NativeMethods.GetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE);
                if ((style & (NativeMethods.WS_CHILD | NativeMethods.WS_DISABLED)) != 0 || (style & NativeMethods.WS_THICKFRAME) == 0 ||
                    (exStyle & (NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOPMOST)) != 0) return false;
            }
            if (metadata.Cloaked || NativeMethods.IsIconic(hwnd) || NativeMethods.IsHungAppWindow(hwnd) || borderlessFullscreen) return true;
            string monitor = NativeMethods.GetMonitorIdForWindow(hwnd);
            return !string.IsNullOrEmpty(monitor) && monMap.ContainsKey(monitor);
        }

        private void CascadeCardSetDiff(List<MonitorSpec> liveMonitors)
        {
            for (int m = 0; m < liveMonitors.Count; m++)
            {
                string monId = liveMonitors[m].Id;
                List<long> cards = workspace.GetCascadeCardIds(monId);
                HashSet<long> now = new HashSet<long>(cards);
                HashSet<long> prev;
                if (!lastCascadeCardSet.TryGetValue(monId, out prev)) prev = new HashSet<long>();
                bool same = prev.Count == now.Count;
                if (same)
                    foreach (long id in now) if (!prev.Contains(id)) { same = false; break; }
                if (same) { lastCascadeCardSet[monId] = now; continue; }
                List<string> lost = new List<string>(), gained = new List<string>();
                foreach (long id in prev)
                    if (!now.Contains(id))
                    {
                        WindowState st;
                        if (!workspace.TryGetWindowState(id, out st)) st = WindowState.Normal;
                        RectI rc = NativeMethods.GetVisualBounds(new IntPtr(id));
                        string md = null;
                        if (metadataCache != null) { WindowMetadata meta; if (metadataCache.TryGetValue(id, out meta)) md = meta.Exe; }
                        lost.Add(id + "(" + st + (string.IsNullOrEmpty(md) ? "" : " " + md) + " @" + rc.Left + "," + rc.Top + " " + rc.Width + "x" + rc.Height + ")");
                    }
                foreach (long id in now)
                    if (!prev.Contains(id)) gained.Add(id.ToString(System.Globalization.CultureInfo.InvariantCulture));
                Logger.Write("warn", "cascade " + monId + ": cards " + prev.Count + "→" + now.Count +
                    (lost.Count == 0 ? "" : " −[" + string.Join(", ", lost.ToArray()) + "]") +
                    (gained.Count == 0 ? "" : " +[" + string.Join(", ", gained.ToArray()) + "]"));
                lastCascadeCardSet[monId] = now;
            }
        }

        private bool IsWhereWePutIt(long id, IntPtr hwnd)
        {
            RectI sent;
            return syncSentTargets.TryGetValue(id, out sent) &&
                sent.ApproxEquals(NativeMethods.GetVisualBounds(hwnd), 8);
        }

        private bool TryGetCascadeSentBounds(long id, out RectI bounds)
        {
            bounds = default(RectI);
            RectI sent;
            if (!syncSentTargets.TryGetValue(id, out sent)) return false;
            bounds = sent;
            return true;
        }

        private bool CanPosition(long id, uint expectedPid)
        {
            IntPtr hwnd = new IntPtr(id); uint pid;
            if (expectedPid == 0 || !NativeMethods.IsWindow(hwnd)) return false;
            NativeMethods.GetWindowThreadProcessId(hwnd, out pid);
            if (pid != expectedPid || NativeMethods.IsIconic(hwnd) || NativeMethods.IsZoomed(hwnd) || NativeMethods.IsHungAppWindow(hwnd) || !NativeMethods.IsWindowVisible(hwnd)) return false;
            if (!restoringManagedWindows && NativeMethods.IsBorderlessFullscreen(hwnd))
            {

                if (!IsWhereWePutIt(id, hwnd)) return false;
            }

            if (!restoringManagedWindows && (floatingWindows.Contains(id) || IsBlacklisted(id))) return false;
            int cloaked; return NativeMethods.DwmGetWindowAttribute(hwnd, NativeMethods.DWMWA_CLOAKED, out cloaked, sizeof(int)) != 0 || cloaked == 0;
        }
    }
}
