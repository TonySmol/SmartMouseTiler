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

        private void RegisterHotkeys()
        {
            uint cycleMods, cycleKey, floatMods, floatKey, resetMods, resetKey;
            bool cycleParsed = HotkeyParser.TryParse(settings.HotkeyCycle, out cycleMods, out cycleKey);
            bool floatParsed = HotkeyParser.TryParse(settings.HotkeyFloat, out floatMods, out floatKey);
            bool resetParsed = HotkeyParser.TryParse(settings.HotkeyReset, out resetMods, out resetKey);

            if (cycleParsed && NativeMethods.RegisterHotKey(hotkeyWindow.Handle, HotkeyIdCycleMode, cycleMods | NativeMethods.MOD_NOREPEAT, cycleKey)) activeCycleHotkeyLabel = settings.HotkeyCycle;
            else if (NativeMethods.RegisterHotKey(hotkeyWindow.Handle, HotkeyIdCycleMode, NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT, NativeMethods.VK_C)) activeCycleHotkeyLabel = "Ctrl+Alt+C";
            else if (NativeMethods.RegisterHotKey(hotkeyWindow.Handle, HotkeyIdCycleMode, NativeMethods.MOD_ALT | NativeMethods.MOD_SHIFT | NativeMethods.MOD_NOREPEAT, NativeMethods.VK_C)) activeCycleHotkeyLabel = "Alt+Shift+C";
            else if (NativeMethods.RegisterHotKey(hotkeyWindow.Handle, HotkeyIdCycleMode, NativeMethods.MOD_WIN | NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT, NativeMethods.VK_C)) activeCycleHotkeyLabel = "Win+Alt+C";
            else activeCycleHotkeyLabel = UiStrings.Text("Unavailable (use tray)");
            floatHotkeyRegistered = floatParsed && NativeMethods.RegisterHotKey(hotkeyWindow.Handle, HotkeyIdToggleFloat, floatMods | NativeMethods.MOD_NOREPEAT, floatKey);
            resetHotkeyRegistered = resetParsed && NativeMethods.RegisterHotKey(hotkeyWindow.Handle, HotkeyIdResetRatios, resetMods | NativeMethods.MOD_NOREPEAT, resetKey);
            uint unusedKey;
            if (!HotkeyParser.TryParse(activeCycleHotkeyLabel, out activeCycleModifiers, out unusedKey)) activeCycleModifiers = cycleMods;

            if (activeCycleModifiers == 0) return;

            NativeMethods.RegisterHotKey(hotkeyWindow.Handle, HotkeyIdMoveLeft, activeCycleModifiers | NativeMethods.MOD_NOREPEAT, NativeMethods.VK_LEFT);
            NativeMethods.RegisterHotKey(hotkeyWindow.Handle, HotkeyIdMoveRight, activeCycleModifiers | NativeMethods.MOD_NOREPEAT, NativeMethods.VK_RIGHT);
            NativeMethods.RegisterHotKey(hotkeyWindow.Handle, HotkeyIdMoveUp, activeCycleModifiers | NativeMethods.MOD_NOREPEAT, NativeMethods.VK_UP);
            NativeMethods.RegisterHotKey(hotkeyWindow.Handle, HotkeyIdMoveDown, activeCycleModifiers | NativeMethods.MOD_NOREPEAT, NativeMethods.VK_DOWN);

            uint swapMods = activeCycleModifiers | NativeMethods.MOD_SHIFT;
            if (swapMods == activeCycleModifiers) swapMods |= NativeMethods.MOD_CONTROL;
            uint[] directions = new uint[] { NativeMethods.VK_LEFT, NativeMethods.VK_RIGHT, NativeMethods.VK_UP, NativeMethods.VK_DOWN };
            for (int i = 0; i < directions.Length; i++) NativeMethods.RegisterHotKey(hotkeyWindow.Handle, HotkeyIdSwapLeft + i, swapMods | NativeMethods.MOD_NOREPEAT, directions[i]);

            NativeMethods.RegisterHotKey(hotkeyWindow.Handle, HotkeyIdFocusNext, activeCycleModifiers | NativeMethods.MOD_NOREPEAT, 0x22);
            NativeMethods.RegisterHotKey(hotkeyWindow.Handle, HotkeyIdFocusPrevious, activeCycleModifiers | NativeMethods.MOD_NOREPEAT, 0x21);
        }

        private void OnHotkeyPressed(int id)
        {
            if (id == HotkeyIdCycleMode)
            {
                CycleMode();
            }
            else if (id == HotkeyIdToggleFloat)
            {
                ToggleFloatActiveWindow();
            }
            else if (id == HotkeyIdResetRatios)
            {

                if (modeController.CurrentMode == LayoutMode.Cascade)
                {
                    if (modeToast != null) modeToast.ShowMessage(UiStrings.Text("Cascade has no split proportions"), Color.FromArgb(0, 120, 215));
                    return;
                }
                if (modeController.CurrentMode == LayoutMode.Tiling) workspace.CaptureUndo(LayoutMode.Tiling);
                workspace.ResetAllRatios();
                if (modeController.CurrentMode == LayoutMode.Tiling) RunSync(0);
            }
            else if (id >= HotkeyIdMoveLeft && id <= HotkeyIdMoveDown) MoveFocusedWindow(id, false);
            else if (id >= HotkeyIdSwapLeft && id < HotkeyIdSwapLeft + 4) MoveFocusedWindow(HotkeyIdMoveLeft + id - HotkeyIdSwapLeft, true);
            else if (id == HotkeyIdFocusNext || id == HotkeyIdFocusPrevious) FocusTile(id == HotkeyIdFocusNext);
        }

        private void FocusTile(bool forward)
        {

            if (modeController.CurrentMode == LayoutMode.Ribbon) { FocusRibbonTile(forward); return; }

            if (modeController.CurrentMode == LayoutMode.Cascade) { CascadeKeyRotate(forward ? 1 : -1); return; }
            if (modeController.CurrentMode != LayoutMode.Tiling || pendingRecovery.Count > 0) return;
            List<WindowPlacement> tiles = workspace.ComputeAllCurrentTilingPlacements();
            tiles.Sort(delegate(WindowPlacement a, WindowPlacement b)
            {
                int cmp = string.Compare(a.MonitorId, b.MonitorId, StringComparison.OrdinalIgnoreCase);
                if (cmp == 0) cmp = a.Bounds.Top.CompareTo(b.Bounds.Top);
                if (cmp == 0) cmp = a.Bounds.Left.CompareTo(b.Bounds.Left);
                return cmp == 0 ? a.Id.CompareTo(b.Id) : cmp;
            });
            if (tiles.Count == 0) return;
            long id = NativeMethods.GetForegroundWindow().ToInt64(); int current = -1;
            for (int i = 0; i < tiles.Count; i++) if (tiles[i].Id == id) { current = i; break; }
            int next = current < 0 ? 0 : (current + (forward ? 1 : tiles.Count - 1)) % tiles.Count;
            FocusWindowBestEffort(tiles[next].Id);
        }

        private void MoveFocusedWindow(int id, bool swap)
        {

            if (modeController.CurrentMode == LayoutMode.Ribbon)
            {

                int dx = id == HotkeyIdMoveLeft ? -1 : (id == HotkeyIdMoveRight ? 1 : 0);
                int dy = id == HotkeyIdMoveUp ? -1 : (id == HotkeyIdMoveDown ? 1 : 0);
                long fg = NativeMethods.GetForegroundWindow().ToInt64();
                string monId = null;
                workspace.TryGetMonitorId(fg, out monId);
                if (monId == null)
                {
                    Point pt = Cursor.Position;
                    monId = NativeMethods.GetMonitorIdForPoint(pt.X, pt.Y);
                }
                if (monId == null) return;
                if (!workspace.PageArrowSwitch(fg, dx, dy, swap, monId)) return;
                long exclude = isUserInteracting && activeDragHwnd != IntPtr.Zero ? activeDragHwnd.ToInt64() : 0;
                ParkInactivePageWindows(exclude);
                ApplyPlacements(workspace.ComputeAllCurrentRibbonPlacements(exclude), true, 0);
                ReturnForeignPageWindows();
                FocusPageCandidate(monId);
                return;
            }

            if (modeController.CurrentMode == LayoutMode.Cascade)
            {
                if (swap) return;
                int dx = id == HotkeyIdMoveLeft ? -1 : (id == HotkeyIdMoveRight ? 1 : 0);
                int dy = id == HotkeyIdMoveUp ? -1 : (id == HotkeyIdMoveDown ? 1 : 0);
                CascadeKeyRotate(dx + dy > 0 ? 1 : -1);
                return;
            }
            if (modeController.CurrentMode != LayoutMode.Tiling) return;
            IntPtr foreground = NativeMethods.GetForegroundWindow(); if (foreground == IntPtr.Zero) return;
            long focused = foreground.ToInt64();
            TileDirection direction = id == HotkeyIdMoveLeft ? TileDirection.Left : (id == HotkeyIdMoveRight ? TileDirection.Right : (id == HotkeyIdMoveUp ? TileDirection.Up : TileDirection.Down));
            long neighbor = workspace.FindNeighbor(focused, direction); if (neighbor == 0) return;
            string monitor; if (!workspace.TryGetMonitorId(neighbor, out monitor)) return;
            DropTarget target = new DropTarget(); target.Action = swap ? DropAction.Swap : (direction == TileDirection.Left ? DropAction.SplitLeft : direction == TileDirection.Right ? DropAction.SplitRight : direction == TileDirection.Up ? DropAction.SplitTop : DropAction.SplitBottom); target.TargetMonitorId = monitor; target.TargetWindowId = neighbor;
            workspace.CaptureUndo();
            if (workspace.ApplyDrop(focused, target)) ApplyPlacements(workspace.ComputeAllCurrentTilingPlacements(), true, 0);
        }

        private void CascadeKeyRotate(int direction)
        {
            if (pendingRecovery.Count > 0) return;
            long fg = NativeMethods.GetForegroundWindow().ToInt64();
            string monId = null;
            workspace.TryGetMonitorId(fg, out monId);
            if (monId == null)
            {
                Point pt = Cursor.Position;
                monId = NativeMethods.GetMonitorIdForPoint(pt.X, pt.Y);
            }
            if (monId == null) return;
            long newFront = RotateCascadeAndRender(monId, direction, 1);
            if (newFront != 0)
                Logger.Write("warn", "cascade key " + monId + " dir=" + direction + " front=" + newFront);
        }

        private void CycleMode()
        {
            LayoutMode prev = modeController.CurrentMode;
            LayoutMode next = modeController.CycleMode();
            ApplyModeTransition(next, prev);
        }

        private void SwitchMode(LayoutMode target)
        {
            LayoutMode prev = modeController.CurrentMode;
            if (modeController.SetMode(target))
            {
                ApplyModeTransition(target, prev);
            }
            else
            {
                UpdateModeIndicators(true);
            }
        }

        private void ApplyModeTransition(LayoutMode mode, LayoutMode prevMode)
        {
            settings.LastMode = mode == LayoutMode.Off ? "off" :
                (mode == LayoutMode.Cascade ? "cascade" : (mode == LayoutMode.Ribbon ? "ribbon" : "tiling"));
            try { SettingsStore.Save(settings); }
            catch (Exception ex) { Logger.Write("warn", "settings save failed: " + ex.Message); }
            CancelActiveInteraction();

            if (prevMode == LayoutMode.Ribbon && mode != LayoutMode.Ribbon)
            {
                int healedForeign = workspace.HealAllStickyForeign();
                if (healedForeign > 0) Logger.Write("info", "ribbon exit: healed " + healedForeign + " foreign window(s)");
                UnparkRibbonWindowsToOwners();
            }

            if (mode == LayoutMode.Ribbon || mode == LayoutMode.Cascade) StartRibbonWheel(); else StopRibbonWheel();

            if (mode == LayoutMode.Cascade) lastCascadeFocusId = 0;
            UpdateModeIndicators(true);

            if (mode == LayoutMode.Off)
            {
                RestoreManagedWindows();
            }
            else
            {
                RunSync(0);
            }
        }

        private void PageSoloTargetWindow(IntPtr target)
        {
            if (modeController.CurrentMode != LayoutMode.Ribbon) return;
            long id = target == IntPtr.Zero ? 0 : target.ToInt64();
            if (id == 0 || !workspace.IsRibbonEnrolled(id)) return;
            if (!workspace.ExtractWindowToNewPage(id)) return;
            string monId = null;
            workspace.TryGetMonitorId(id, out monId);
            ParkInactivePageWindows(0);
            ApplyPlacements(workspace.ComputeAllCurrentRibbonPlacements(), true, 0);
            ReturnForeignPageWindows();
            if (monId != null) FocusPageCandidate(monId);
            ScheduleSync(75);
        }

        private void ToggleFloatActiveWindow()
        {
            ToggleFloatWindow(NativeMethods.GetForegroundWindow());
        }

        private static bool IsShellProgressDialog(long id, WindowMetadata metadata)
        {
            if (!string.Equals(metadata.Exe, "explorer.exe", StringComparison.OrdinalIgnoreCase)) return false;
            if (string.Equals(metadata.ClassName, "OperationStatusWindow", StringComparison.OrdinalIgnoreCase)) return true;
            if (metadata.ClassName == "#32770")
            {
                string title = NativeMethods.GetWindowTitle(new IntPtr(id));
                if (!string.IsNullOrEmpty(title))
                {
                    for (int i = 0; i < title.Length; i++)
                    {
                        if (title[i] >= '0' && title[i] <= '9' && i + 1 < title.Length && title[i + 1] == '%') return true;
                    }
                }
            }
            return false;
        }

        private void FloatDetachedWindow(long id, IntPtr hWnd)
        {
            floatingWindows.Add(id);
            workspace.RemoveWindow(id);
            if (modeToast != null) modeToast.ShowMessage(UiStrings.Text("WINDOW: FLOATING"), Color.FromArgb(230, 145, 56));
        }

        private void ToggleFloatWindow(IntPtr fg)
        {
            if (fg == IntPtr.Zero || !NativeMethods.IsWindow(fg)) return;
            long id = fg.ToInt64();

            if (lastFloatToggleAt > 0 && ClockMs - lastFloatToggleAt < 350 && lastFloatToggleFor == id) return;
            lastFloatToggleAt = ClockMs; lastFloatToggleFor = id;
            if (floatingWindows.Contains(id))
            {
                floatingWindows.Remove(id);
                if (modeToast != null) modeToast.ShowMessage(UiStrings.Text("WINDOW: TILED"), Color.FromArgb(40, 167, 69));
            }
            else
            {
                floatingWindows.Add(id);
                RectI orig;
                if (modeController.TryGetOriginalBounds(id, out orig))
                {
                    List<WindowPlacement> one = new List<WindowPlacement>();
                    orig = NativeMethods.ClampRestoreBounds(orig, NativeMethods.EnumerateMonitors());
                    one.Add(new WindowPlacement(id, "", orig));
                    restoringManagedWindows = true;
                    try { ApplyPlacements(one, false, 0); } finally { restoringManagedWindows = false; }
                    if (VerifyRestorePlan(one)) modeController.ForgetWindow(id);
                    PersistSession(true);
                }

                workspace.RemoveWindow(id);

                SwallowNextMoveEvents(id);
                if (modeToast != null) modeToast.ShowMessage(UiStrings.Text("WINDOW: FLOATING"), Color.FromArgb(230, 145, 56));
            }
            if (modeController.CurrentMode != LayoutMode.Off)
            {
                RunSync(0);
            }
        }
    }
}
