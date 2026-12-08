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

        private void SetupTrayIcon()
        {
            ContextMenuStrip menu = new ContextMenuStrip();

            menu.Opening += delegate { menuTargetWindow = ResolveMenuTarget(); };

            menuHotkeyInfo = new ToolStripMenuItem(UiStrings.Text("Cycle Mode (") + activeCycleHotkeyLabel + ")");
            menuHotkeyInfo.Click += delegate(object s, EventArgs e) { CycleMode(); };
            menu.Items.Add((ToolStripItem)menuHotkeyInfo);
            menu.Items.Add((ToolStripItem)new ToolStripSeparator());

            menuOff = new ToolStripMenuItem(UiStrings.Text("Mode: Off (Restore)"));
            menuOff.Click += delegate(object s, EventArgs e) { SwitchMode(LayoutMode.Off); };
            menu.Items.Add((ToolStripItem)menuOff);

            menuCascade = new ToolStripMenuItem(UiStrings.Text("Mode: Cascade"));
            menuCascade.Click += delegate(object s, EventArgs e) { SwitchMode(LayoutMode.Cascade); };
            menu.Items.Add((ToolStripItem)menuCascade);

            menuTiling = new ToolStripMenuItem(UiStrings.Text("Mode: Tiling"));
            menuTiling.Click += delegate(object s, EventArgs e) { SwitchMode(LayoutMode.Tiling); };
            menu.Items.Add((ToolStripItem)menuTiling);

            menuRibbon = new ToolStripMenuItem(UiStrings.Text("Mode: Ribbon"));
            menuRibbon.Click += delegate(object s, EventArgs e) { SwitchMode(LayoutMode.Ribbon); };
            menu.Items.Add((ToolStripItem)menuRibbon);

            menu.Items.Add((ToolStripItem)new ToolStripSeparator());

            menuGap = new ToolStripMenuItem(UiStrings.Text("Gap: ") + workspace.InnerGap + UiStrings.Text("px"));
            menuGap.Click += delegate(object s, EventArgs e)
            {
                int nextGap = WorkspaceManager.NextGap(workspace.InnerGap);
                workspace.InnerGap = nextGap;
                workspace.OuterGap = nextGap / 2;
                settings.Gaps = nextGap;
            try { SettingsStore.Save(settings); }
            catch (Exception ex) { Logger.Write("warn", "settings save failed: " + ex.Message); }
                menuGap.Text = UiStrings.Text("Gap: ") + workspace.InnerGap + UiStrings.Text("px");
                if (modeController.CurrentMode == LayoutMode.Tiling || modeController.CurrentMode == LayoutMode.Ribbon)
                {
                    RunSync(0);
                }
            };
            menu.Items.Add((ToolStripItem)menuGap);

            ToolStripMenuItem ribbonGrid = new ToolStripMenuItem(UiStrings.Text("Ribbon grid"));
            ribbonGrid.DropDownItems.Add((ToolStripItem)BuildRibbonSettingMenu(
                UiStrings.Text("Slots (landscape): "),
                new int[] { 2, 3, 4, 5, 6 },
                delegate() { return workspace.RibbonSlotsH; },
                delegate(int v) { workspace.RibbonSlotsH = v; settings.RibbonSlotsH = v; }));
            ribbonGrid.DropDownItems.Add((ToolStripItem)BuildRibbonSettingMenu(
                UiStrings.Text("Slots (portrait): "),
                new int[] { 1, 2, 3, 4, 5 },
                delegate() { return workspace.RibbonSlotsV; },
                delegate(int v) { workspace.RibbonSlotsV = v; settings.RibbonSlotsV = v; }));
            ribbonGrid.DropDownItems.Add((ToolStripItem)BuildRibbonSettingMenu(
                UiStrings.Text("Min window share: "),
                new int[] { 10, 15, 20, 25, 30, 40, 50 },
                delegate() { return workspace.RibbonMinRatio; },
                delegate(int v) { workspace.RibbonMinRatio = v; settings.RibbonMinRatio = v; },
                "%"));
            menu.Items.Add((ToolStripItem)ribbonGrid);

            ToolStripMenuItem topBarItem = new ToolStripMenuItem(UiStrings.Text("Top bar"));
            topBarItem.Checked = topBar != null && topBar.Enabled;
            topBarItem.Click += delegate(object s2, EventArgs e2)
            {
                ToggleTopBar();
                topBarItem.Checked = topBar != null && topBar.Enabled;
            };
            menu.Items.Add((ToolStripItem)topBarItem);

            ToolStripMenuItem autorunItem = new ToolStripMenuItem(UiStrings.Text("Autostart"));
            autorunItem.Checked = IsAutorunEnabled();
            menu.Opening += delegate
            {
                autorunItem.Checked = IsAutorunEnabled();
            };
            autorunItem.Click += delegate(object s2, EventArgs e2)
            {
                ToggleAutorun();
                autorunItem.Checked = IsAutorunEnabled();
            };
            menu.Items.Add((ToolStripItem)autorunItem);

            ToolStripMenuItem resetItem = new ToolStripMenuItem(UiStrings.Text("Reset Split Proportions (") + (resetHotkeyRegistered ? settings.HotkeyReset : UiStrings.Text("hotkey unavailable")) + ")");
            resetItem.Click += delegate(object s, EventArgs e)
            {

                if (modeController.CurrentMode == LayoutMode.Cascade)
                {
                    if (modeToast != null) modeToast.ShowMessage(UiStrings.Text("Cascade has no split proportions"), Color.FromArgb(0, 120, 215));
                    return;
                }
                if (modeController.CurrentMode == LayoutMode.Tiling) workspace.CaptureUndo(LayoutMode.Tiling);
                workspace.ResetAllRatios();
                if (modeController.CurrentMode == LayoutMode.Tiling || modeController.CurrentMode == LayoutMode.Ribbon)
                {
                    RunSync(0);
                }
            };
            menu.Items.Add((ToolStripItem)resetItem);

            ToolStripMenuItem floatItem = new ToolStripMenuItem(UiStrings.Text("Float/Tile Active Window (") + (floatHotkeyRegistered ? settings.HotkeyFloat : UiStrings.Text("hotkey unavailable")) + ")");
            floatItem.Click += delegate(object s, EventArgs e) { ToggleFloatWindow(menuTargetWindow); };
            menu.Items.Add((ToolStripItem)floatItem);

            ToolStripMenuItem pageSolo = new ToolStripMenuItem(UiStrings.Text("Window to its own page"));
            pageSolo.Click += delegate(object s, EventArgs e) { PageSoloTargetWindow(menuTargetWindow); };
            menu.Opening += delegate { pageSolo.Visible = modeController.CurrentMode == LayoutMode.Ribbon && menuTargetWindow != IntPtr.Zero && workspace.IsRibbonEnrolled(menuTargetWindow.ToInt64()); };
            menu.Items.Add(pageSolo);

            menu.Items.Add((ToolStripItem)new ToolStripSeparator());

            ToolStripMenuItem excludeItem = new ToolStripMenuItem(UiStrings.ExcludeActiveApp);
            excludeItem.Click += delegate(object s, EventArgs e)
            {

                if (menuTargetWindow == IntPtr.Zero) return;
                IntPtr active = menuTargetWindow; uint pid; NativeMethods.GetWindowThreadProcessId(active, out pid);
                string exe = NativeMethods.GetProcessExeName(pid); settings.ExcludeProcess = AddToken(settings.ExcludeProcess, exe); SettingsStore.Save(settings);
                RectI original; long id = active.ToInt64();
                if (modeController.TryGetOriginalBounds(id, out original))
                {
                    List<WindowPlacement> restore = new List<WindowPlacement>(); restore.Add(new WindowPlacement(id, "", NativeMethods.ClampRestoreBounds(original, NativeMethods.EnumerateMonitors())));
                    restoringManagedWindows = true; try { ApplyPlacements(restore, false, 0); } finally { restoringManagedWindows = false; }
                    if (VerifyRestorePlan(restore)) modeController.ForgetWindow(id);
                }
                workspace.RemoveWindow(id); PersistSession(true); ScheduleSync(30);

                if (modeToast != null) modeToast.ShowMessage(exe + " → " + UiStrings.Text("EXCLUDED"), Color.FromArgb(40, 167, 69));
            };
            ToolStripMenuItem exclusions = new ToolStripMenuItem(UiStrings.Text("Do not manage"));
            ToolStripMenuItem excludeWindow = new ToolStripMenuItem(UiStrings.Text("This window (until closed)"));
            excludeWindow.Click += delegate { if (!floatingWindows.Contains(menuTargetWindow.ToInt64())) ToggleFloatWindow(menuTargetWindow); };
            exclusions.DropDownItems.Add(excludeWindow); exclusions.DropDownItems.Add(excludeItem);

            menu.Opening += delegate
            {
                long targetId = menuTargetWindow.ToInt64();
                bool hasTarget = targetId != 0 && NativeMethods.IsWindow(menuTargetWindow);
                floatItem.Text = hasTarget
                    ? UiStrings.Text("Float/Tile Active Window (") + (floatHotkeyRegistered ? settings.HotkeyFloat : UiStrings.Text("hotkey unavailable")) + ") — " + DescribeWindow(menuTargetWindow)
                    : UiStrings.Text("Float/Tile Active Window (") + (floatHotkeyRegistered ? settings.HotkeyFloat : UiStrings.Text("hotkey unavailable")) + ")";
                excludeWindow.Text = hasTarget
                    ? UiStrings.Text("This window (until closed)") + " — " + DescribeWindow(menuTargetWindow)
                    : UiStrings.Text("This window (until closed)");
                excludeItem.Text = hasTarget ? TargetExeLabel(menuTargetWindow) : UiStrings.ExcludeActiveApp;
            };
            menu.Items.Add(exclusions);
            ToolStripMenuItem recover = new ToolStripMenuItem(UiStrings.Text("Retry saved positions recovery"));

            recover.Click += delegate { if (pendingRecovery.Count > 0) { RecoverPendingSession(); if (pendingRecovery.Count == 0) ScheduleSync(30); } else if (modeToast != null) modeToast.ShowMessage(UiStrings.Text("No unfinished recovery"), Color.FromArgb(0, 120, 215)); };
            menu.Items.Add(recover);
            ToolStripMenuItem undo = new ToolStripMenuItem(UiStrings.Text("Undo last layout"));
            undo.Click += delegate { if (modeController.CurrentMode == LayoutMode.Tiling && workspace.UndoLayout()) ApplyPlacements(workspace.ComputeAllCurrentTilingPlacements(), true, 0); };
            menu.Items.Add(undo);

            ToolStripMenuItem about = new ToolStripMenuItem(UiStrings.Text("About") + " SmartMouseTiler " + AppVersion);
            about.Click += delegate { MessageBox.Show("SmartMouseTiler " + AppVersion + "\r\n" + UiStrings.Text("Top bar") + ": " + UiStrings.Text("tray menu"), "SmartMouseTiler " + AppVersion, MessageBoxButtons.OK, MessageBoxIcon.Information); };
            menu.Items.Add(about);
            menu.Items.Add((ToolStripItem)new ToolStripSeparator());
            ToolStripMenuItem exitItem = new ToolStripMenuItem(UiStrings.ExitRestore);
            exitItem.Click += delegate(object s, EventArgs e) { ExitApp(); };
            menu.Items.Add((ToolStripItem)exitItem);

            trayIcon = new NotifyIcon();
            trayIcon.ContextMenuStrip = menu;
            trayIcon.MouseClick += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) CycleMode();
            };
            trayIcon.Visible = true;
        }

        private void ToggleTopBar()
        {
            if (topBar == null) return;
            bool want = !topBar.Enabled;
            topBar.SetEnabled(want);
            settings.TopBarEnabled = want;
            try { SettingsStore.Save(settings); }
            catch (Exception ex) { Logger.Write("warn", "settings save failed: " + ex.Message); }

            RunSync(0);
        }

        internal void CycleModeFromTopBar() { CycleMode(); }

        private void UpdateModeIndicators(bool showToast)
        {
            if (topBar != null) topBar.OnModeChanged();
            LayoutMode mode = modeController.CurrentMode;
            if (menuOff != null) menuOff.Checked = (mode == LayoutMode.Off);
            if (menuCascade != null) menuCascade.Checked = (mode == LayoutMode.Cascade);
            if (menuTiling != null) menuTiling.Checked = (mode == LayoutMode.Tiling);
            if (menuRibbon != null) menuRibbon.Checked = (mode == LayoutMode.Ribbon);

            Color bg;
            string modeLabel;
            if (mode == LayoutMode.Tiling)
            {
                bg = Color.FromArgb(40, 167, 69);
                modeLabel = UiStrings.Text("TILING");
            }
            else if (mode == LayoutMode.Cascade)
            {
                bg = Color.FromArgb(0, 120, 215);
                modeLabel = UiStrings.Text("CASCADE");
            }
            else if (mode == LayoutMode.Ribbon)
            {
                bg = Color.FromArgb(151, 90, 205);
                modeLabel = UiStrings.Text("RIBBON");
            }
            else
            {
                bg = Color.FromArgb(105, 110, 118);
                modeLabel = UiStrings.Text("OFF");
            }

            if (trayIcon != null)
            {
                string tooltip = "SMT " + AppVersion + " [" + modeLabel + "]" + (currentOverflowCount > 0 ? " [" + currentOverflowCount + "]" : "") + " (" + activeCycleHotkeyLabel + ")";
                trayIcon.Text = (tooltip.Length <= 63) ? tooltip : tooltip.Substring(0, 63);
                if (iconMode != mode) { SetTrayIconBitmap(bg, mode); iconMode = mode; }
            }

            if (showToast && modeToast != null)
            {
                modeToast.ShowMessage(UiStrings.Text("MODE: ") + modeLabel, bg);
            }
        }

        private void SetTrayIconBitmap(Color bg, LayoutMode mode)
        {
            using (Bitmap bmp = new Bitmap(16, 16))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.Clear(bg);
                    if (mode == LayoutMode.Tiling)
                    {
                        g.DrawRectangle(Pens.White, 2, 2, 5, 11);
                        g.DrawRectangle(Pens.White, 9, 2, 4, 5);
                        g.DrawRectangle(Pens.White, 9, 9, 4, 4);
                    }
                    else if (mode == LayoutMode.Cascade)
                    {
                        g.DrawRectangle(Pens.White, 2, 2, 7, 7);
                        g.DrawRectangle(Pens.White, 5, 5, 7, 7);
                        g.DrawRectangle(Pens.White, 8, 8, 5, 5);
                    }
                    else if (mode == LayoutMode.Ribbon)
                    {

                        g.DrawRectangle(Pens.White, 1, 2, 6, 11);
                        g.DrawRectangle(Pens.White, 9, 2, 6, 11);
                    }
                    else
                    {
                        g.DrawLine(Pens.White, 4, 4, 11, 11);
                        g.DrawLine(Pens.White, 11, 4, 4, 11);
                    }
                }

                IntPtr newHIcon = bmp.GetHicon();
                Icon oldIcon = trayIcon.Icon;
                trayIcon.Icon = Icon.FromHandle(newHIcon);
                if (oldIcon != null) oldIcon.Dispose();
                if (currentTrayHIcon != IntPtr.Zero)
                {
                    NativeMethods.DestroyIcon(currentTrayHIcon);
                }
                currentTrayHIcon = newHIcon;
            }
        }

        private static string DescribeWindow(IntPtr hWnd)
        {
            uint pid; NativeMethods.GetWindowThreadProcessId(hWnd, out pid);
            string exe = NativeMethods.GetProcessExeName(pid);
            string title = NativeMethods.GetWindowTitle(hWnd);
            if (!string.IsNullOrEmpty(title) && title.Length > 40) title = title.Substring(0, 40) + "…";
            return string.IsNullOrEmpty(title) ? exe : exe + " — " + title;
        }

        private static string TargetExeLabel(IntPtr hWnd)
        {
            uint pid; NativeMethods.GetWindowThreadProcessId(hWnd, out pid);
            if (pid == 0) return UiStrings.ExcludeActiveApp;
            string exe = NativeMethods.GetProcessExeName(pid);
            return exe.Length == 0 ? UiStrings.ExcludeActiveApp : UiStrings.ExcludeActiveApp + " (" + exe + ")";
        }

        private static bool IsShellChromeWindow(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero) return true;
            try
            {
                string cls = NativeMethods.GetWindowClassName(hWnd);
                if (string.IsNullOrEmpty(cls)) return false;
                if (cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd" ||
                    cls == "Progman" || cls == "WorkerW" ||
                    cls == "TrayNotifyWnd" || cls == "NotifyIconOverflowWindow" ||
                    cls == "TopLevelWindowForOverflowXamlIsland" ||
                    cls == "XamlExplorerHostIslandWindow" ||
                    cls == "TaskListThumbnailWnd" || cls == "tooltips_class32") return true;

                uint pid; NativeMethods.GetWindowThreadProcessId(hWnd, out pid);
                if (pid != 0)
                {
                    string exe = NativeMethods.GetProcessExeName(pid);
                    if (string.Equals(exe, "explorer.exe", StringComparison.OrdinalIgnoreCase) &&
                        cls != "CabinetWClass" && cls != "ExploreWClass" && cls != "#32770") return true;

                    if (string.Equals(exe, "StartMenuExperienceHost.exe", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(exe, "SearchHost.exe", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(exe, "ShellExperienceHost.exe", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(exe, "TextInputHost.exe", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(exe, "Widgets.exe", StringComparison.OrdinalIgnoreCase)) return true;
                }
                return false;
            }
            catch (Exception) { return false; }
        }

        private static bool IsOwnProcessWindow(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero) return true;
            uint pid; NativeMethods.GetWindowThreadProcessId(hWnd, out pid);
            return pid != 0 && pid == NativeMethods.GetCurrentProcessId();
        }

        private IntPtr ResolveMenuTarget()
        {
            IntPtr candidate = lastAppForegroundWindow;
            if (candidate == IntPtr.Zero || !NativeMethods.IsWindow(candidate) || IsOwnProcessWindow(candidate))
                candidate = NativeMethods.GetForegroundWindow();
            if (candidate == IntPtr.Zero || IsOwnProcessWindow(candidate) || IsShellChromeWindow(candidate))
                return IntPtr.Zero;
            return candidate;
        }

        private ToolStripMenuItem BuildRibbonSettingMenu(string labelPrefix, int[] values, Func<int> get, Action<int> set, string suffix = "")
        {
            ToolStripMenuItem item = new ToolStripMenuItem(labelPrefix + get() + suffix);
            for (int i = 0; i < values.Length; i++)
            {
                int value = values[i];
                ToolStripMenuItem choice = new ToolStripMenuItem(value.ToString() + suffix);
                choice.Checked = get() == value;
                choice.Click += delegate(object sender, EventArgs e)
                {
                    set(value);
                    try { SettingsStore.Save(settings); }
                    catch (Exception ex) { Logger.Write("warn", "settings save failed: " + ex.Message); }
                    foreach (ToolStripItem sibling in item.DropDownItems)
                    {
                        ToolStripMenuItem mi = sibling as ToolStripMenuItem;
                        if (mi != null) mi.Checked = mi == sender;
                    }
                    item.Text = labelPrefix + get() + suffix;
                    if (modeController.CurrentMode == LayoutMode.Ribbon) RunSync(0);
                };
                item.DropDownItems.Add((ToolStripItem)choice);
            }
            return item;
        }
    }
}
