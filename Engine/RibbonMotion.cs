using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SmartMouseTiler
{
    public sealed partial class SmartTilerEngine
    {

        private System.Threading.Thread ribbonWheelThread;
        private NativeMethods.LowLevelMouseProc ribbonWheelProc;
        private IntPtr ribbonWheelHook;
        private volatile bool ribbonWheelRunning;
        private volatile uint ribbonWheelThreadId;

        private void StartRibbonWheel()
        {
            if (ribbonWheelThread != null && ribbonWheelThread.IsAlive) return;
            ribbonWheelRunning = true;
            ribbonWheelProc = RibbonWheelHookProc;
            ribbonWheelThread = new System.Threading.Thread(RibbonWheelPump);
            ribbonWheelThread.IsBackground = true;
            ribbonWheelThread.Name = "smt-ribbon-wheel";
            ribbonWheelThread.Start();
        }

        private void StopRibbonWheel()
        {
            ribbonWheelRunning = false;
            System.Threading.Thread t = ribbonWheelThread;
            if (t != null)
            {
                try { if (ribbonWheelThreadId != 0) NativeMethods.PostThreadMessage(ribbonWheelThreadId, NativeMethods.WM_QUIT, IntPtr.Zero, IntPtr.Zero); }
                catch { }
                try { t.Join(300); }
                catch { }
            }
            ribbonWheelThread = null;
            ribbonWheelHook = IntPtr.Zero;
        }

        private void RibbonWheelPump()
        {
            ribbonWheelThreadId = NativeMethods.GetCurrentThreadId();
            ribbonWheelHook = NativeMethods.SetWindowsHookEx(NativeMethods.WH_MOUSE_LL, ribbonWheelProc, IntPtr.Zero, 0);
            if (ribbonWheelHook == IntPtr.Zero)
            {
                ribbonWheelRunning = false;
                PostToUi(delegate { Logger.Write("warn", "ribbon wheel: LL-hook install failed (GetLastError=" + NativeMethods.LastWin32Error() + ")"); });
                return;
            }
            NativeMethods.MSG msg;
            while (ribbonWheelRunning && NativeMethods.GetMessage(out msg, IntPtr.Zero, 0, 0) > 0) { }
            NativeMethods.UnhookWindowsHookEx(ribbonWheelHook);
            ribbonWheelHook = IntPtr.Zero;
        }

        private bool RibbonWheelWants(out bool page)
        {
            page = false;

            bool ctrl = (NativeMethods.GetAsyncKeyState((int)NativeMethods.VK_CONTROL) & unchecked((short)0x8000)) != 0;
            bool alt = (NativeMethods.GetAsyncKeyState((int)NativeMethods.VK_MENU) & unchecked((short)0x8000)) != 0;
            if (!ctrl || !alt) return false;
            if (modeController.CurrentMode != LayoutMode.Ribbon && modeController.CurrentMode != LayoutMode.Cascade) return false;
            page = (NativeMethods.GetAsyncKeyState((int)NativeMethods.VK_SHIFT) & unchecked((short)0x8000)) != 0;
            return true;
        }

        private IntPtr RibbonWheelHookProc(int code, IntPtr wParam, IntPtr lParam)
        {
            if (code == NativeMethods.HC_ACTION && wParam.ToInt64() == (long)NativeMethods.WM_MOUSEWHEEL)
            {
                try
                {
                    bool page;
                    if (RibbonWheelWants(out page))
                    {
                        NativeMethods.MSLLHOOKSTRUCT info = NativeMethods.ReadMouseLLHook(lParam);
                        int delta = (short)((info.mouseData >> 16) & 0xFFFF);
                        int px = info.pt.X, py = info.pt.Y;

                        PostToUi(delegate { SafeCallback("wheel", delegate
                        {
                            if (modeController.CurrentMode == LayoutMode.Cascade) HandleCascadeWheel(delta, px, py);
                            else HandleRibbonWheel(delta, page, px, py);
                        }); });

                        return (IntPtr)1;
                    }
                }
                catch { }
            }
            return NativeMethods.CallNextHookEx(ribbonWheelHook, code, wParam, lParam);
        }

        private void HandleRibbonWheel(int wheelDelta, bool page, int cursorX, int cursorY)
        {
            if (isExiting || !isInitialized || modeController.CurrentMode != LayoutMode.Ribbon) return;
            try
            {
                string monId = NativeMethods.GetMonitorIdForPoint(cursorX, cursorY);
                if (monId == null || !workspace.HasRibbonStrip(monId)) return;
                WheelAccum accum;
                if (!ribbonWheelAccum.TryGetValue(monId, out accum)) accum = new WheelAccum();
                int steps = accum.Feed(wheelDelta, ClockMs, 120, 400);
                ribbonWheelAccum[monId] = accum;
                if (steps == 0) return;
                int direction = steps > 0 ? -1 : 1;
                int count = steps > 0 ? steps : -steps;
                bool moved = false;
                for (int s = 0; s < count; s++) moved |= workspace.SwitchPage(monId, direction);
                if (!moved) return;
                long exclude = isUserInteracting && activeDragHwnd != IntPtr.Zero ? activeDragHwnd.ToInt64() : 0;
                ParkInactivePageWindows(exclude);
                ApplyPlacements(workspace.ComputeAllCurrentRibbonPlacements(exclude), true, 0);
                ReturnForeignPageWindows();
                FocusPageCandidate(monId);
                if (exclude != 0 && NativeMethods.IsWindow(activeDragHwnd)) HandleInteractiveMotion(activeDragHwnd);
            }
            catch (Exception ex) { Logger.Write("error", "ribbon wheel failed: " + ex.Message); }
        }

        private long lastCascadeWheelMs;

        private void HandleCascadeWheel(int wheelDelta, int cursorX, int cursorY)
        {
            if (isExiting || !isInitialized || modeController.CurrentMode != LayoutMode.Cascade) return;
            if (isUserInteracting) return;
            try
            {
                if (wheelDelta == 0) return;
                long now = ClockMs;
                if (now - lastCascadeWheelMs < 85) return;
                lastCascadeWheelMs = now;
                string monId = NativeMethods.GetMonitorIdForPoint(cursorX, cursorY);
                if (monId == null) return;
                int direction = wheelDelta > 0 ? -1 : 1;
                long newFront = RotateCascadeAndRender(monId, direction, 1);
                if (newFront != 0)
                    Logger.Write("warn", "cascade wheel " + monId + " dir=" + direction + " steps=1" +
                        " front=" + newFront + " cards=" + workspace.CascadeCardCount(monId));
            }
            catch (Exception ex) { Logger.Write("error", "cascade wheel failed: " + ex.Message); }
        }

        private long RotateCascadeAndRender(string monId, int direction, int steps)
        {
            if (string.IsNullOrEmpty(monId) || steps <= 0) return 0;
            long newFront = 0;
            for (int s = 0; s < steps; s++)
                newFront = workspace.CascadeRotate(monId, direction);
            if (newFront == 0) return 0;
            lastFocusedWindowId = newFront;
            lastCascadeFocusId = newFront;
            SuppressedCascadeForegroundHwnd = newFront;
            CascadeRotateFreezeUntilMs = ClockMs + 450;
            workspace.SetCascadeFrontSuppress(newFront);
            if (direction < 0) lastCascadeCount = -1;
            ApplyPlacements(workspace.ComputeCascadeCurrent(NativeMethods.GetCascadeStepPx()), false, 0, true, false, true);
            FocusWindowBestEffort(newFront);
            return newFront;
        }

        private void FocusPageCandidate(string monitorId)
        {
            long cand = workspace.GetPageFocusCandidate(monitorId);
            FocusWindowBestEffort(cand);
        }

        private void FocusWindowBestEffort(long windowId)
        {
            if (windowId == 0) return;
            IntPtr hwnd = new IntPtr(windowId);
            try
            {
                if (NativeMethods.GetForegroundWindow() == hwnd) return;
                NativeMethods.AllowSetForegroundWindow(-1);
                NativeMethods.SetForegroundWindow(hwnd);
                NativeMethods.FLASHWINFO fw = new NativeMethods.FLASHWINFO();
                fw.cbSize = NativeMethods.FlashInfoSize();
                fw.hwnd = hwnd;
                fw.dwFlags = NativeMethods.FLASHW_STOP;
                fw.uCount = 0;
                fw.dwTimeout = 0;
                NativeMethods.FlashWindowEx(ref fw);
            }
            catch (Exception ex) { Logger.Write("warn", "focus failed: " + ex.Message); }
        }

        private void FocusRibbonTile(bool forward)
        {
            if (pendingRecovery.Count > 0) return;
            long fg = NativeMethods.GetForegroundWindow().ToInt64();
            long next = workspace.RibbonNextFocusWindow(fg, forward);
            if (next == 0) return;
            if (workspace.FocusStripWindow(next))
            {
                lastFocusedWindowId = next;
                ParkInactivePageWindows(0);
                ApplyPlacements(workspace.ComputeAllCurrentRibbonPlacements(), true, 0);
                ReturnForeignPageWindows();
                ScheduleSync(75);
            }
            FocusWindowBestEffort(next);
        }
    }
}
