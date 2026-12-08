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

        private void InstallWinEventHooks()
        {
            winEventDelegate = new NativeMethods.WinEventDelegate(WinEventProc);
            uint flags = NativeMethods.WINEVENT_OUTOFCONTEXT | NativeMethods.WINEVENT_SKIPOWNPROCESS;

            AddHook(NativeMethods.EVENT_SYSTEM_FOREGROUND, NativeMethods.EVENT_SYSTEM_FOREGROUND, flags);
            AddHook(NativeMethods.EVENT_SYSTEM_MOVESIZESTART, NativeMethods.EVENT_SYSTEM_MOVESIZEEND, flags);
            AddHook(NativeMethods.EVENT_SYSTEM_MINIMIZESTART, NativeMethods.EVENT_SYSTEM_MINIMIZEEND, flags);
            AddHook(NativeMethods.EVENT_OBJECT_CREATE, NativeMethods.EVENT_OBJECT_HIDE, flags);
            AddHook(NativeMethods.EVENT_OBJECT_LOCATIONCHANGE, NativeMethods.EVENT_OBJECT_LOCATIONCHANGE, flags);
            AddHook(NativeMethods.EVENT_OBJECT_CLOAKED, NativeMethods.EVENT_OBJECT_UNCLOAKED, flags);
        }

        private void AddHook(uint minEvent, uint maxEvent, uint flags)
        {
            IntPtr h = NativeMethods.SetWinEventHook(minEvent, maxEvent, IntPtr.Zero, winEventDelegate, 0, 0, flags);
            if (h != IntPtr.Zero) winEventHooks.Add(h);
        }

        private void WinEventProc(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
        {

            SafeCallback("winevent:" + eventType, delegate { WinEventProcCore(hWinEventHook, eventType, hwnd, idObject, idChild, dwEventThread, dwmsEventTime); });
        }

        private void WinEventProcCore(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
        {
            if (isExiting || !isInitialized || idObject != 0 || hwnd == IntPtr.Zero) return;

            if (eventType == NativeMethods.EVENT_OBJECT_DESTROY)
            {

                long deadId = hwnd.ToInt64();
                bool dead = !NativeMethods.IsWindow(hwnd);
                if (!dead)
                {
                    uint recordedPid;
                    if (windowProcessIds.TryGetValue(deadId, out recordedPid))
                    {
                        uint pidNow;
                        if (NativeMethods.GetWindowThreadProcessId(hwnd, out pidNow) != 0 && pidNow != recordedPid) dead = true;
                    }
                }
                if (dead) ForgetWindowState(deadId);

                if (isUserInteracting && activeDragHwnd == hwnd) CancelActiveInteraction();
                ScheduleSync(75);
                return;
            }

            if (eventType == NativeMethods.EVENT_OBJECT_CLOAKED || eventType == NativeMethods.EVENT_OBJECT_UNCLOAKED) metadataCache.Remove(hwnd.ToInt64());

            if (eventType == NativeMethods.EVENT_OBJECT_LOCATIONCHANGE &&
                swallowMoveEventsUntil > ClockMs && hwnd.ToInt64() == swallowMoveEventsFor)
                return;

            if (eventType == NativeMethods.EVENT_SYSTEM_FOREGROUND)
            {
                long fgId = hwnd.ToInt64();

                if (fgId != 0 && fgId == SuppressedCascadeForegroundHwnd)
                {
                    SuppressedCascadeForegroundHwnd = 0;
                    if (ClockMs < CascadeRotateFreezeUntilMs) return;
                }

                if (hwnd != IntPtr.Zero && NativeMethods.IsWindow(hwnd) && !IsShellChromeWindow(hwnd))
                    lastAppForegroundWindow = hwnd;
                if (workspace.ContainsWindow(fgId) || workspace.IsCascadeEnrolled(fgId))
                {
                    lastFocusedWindowId = fgId;
                }

                if (unmanageableWindows.Contains(fgId))
                {
                    long since;
                    if (!unmanageableSince.TryGetValue(fgId, out since) || ClockMs - since > 3000)
                    {
                        unmanageableWindows.Remove(fgId);
                        unmanageableSince.Remove(fgId);
                        Logger.Write("info", "unmanageable retry on focus id=" + fgId);
                    }
                }
                if (workspace.TryReenrollForeign(fgId)) Logger.Write("info", "Foreign re-enrolled on focus id=" + fgId);

                if (modeController.CurrentMode == LayoutMode.Cascade && ClockMs >= CascadeRotateFreezeUntilMs)
                {
                    workspace.CascadeMoveToFront(fgId);
                }

                workspace.OnForegroundPageHint(fgId);
                ScheduleSync(75);
                return;
            }

            if (modeController.CurrentMode == LayoutMode.Off)
            {
                if (eventType == NativeMethods.EVENT_SYSTEM_MOVESIZEEND ||
                    (eventType == NativeMethods.EVENT_OBJECT_LOCATIONCHANGE && NativeMethods.IsLeftMouseButtonDown()))
                {
                    if (modeController.ObserveOffBounds(hwnd.ToInt64(), NativeMethods.GetVisualBounds(hwnd), restoringManagedWindows)) PersistSession(true);
                }
                return;
            }

            if (eventType == NativeMethods.EVENT_SYSTEM_MOVESIZESTART)
            {

                bool gestureMode = modeController.CurrentMode == LayoutMode.Tiling ||
                    modeController.CurrentMode == LayoutMode.Ribbon ||
                    modeController.CurrentMode == LayoutMode.Cascade;
                if (gestureMode && workspace.ContainsWindow(hwnd.ToInt64()))
                {
                    BeginUserInteraction(hwnd, false);
                }
                return;
            }

            if (eventType == NativeMethods.EVENT_SYSTEM_MOVESIZEEND)
            {
                if (isUserInteracting && hwnd == activeDragHwnd)
                {
                    EndUserInteraction(hwnd);
                }
                else
                {
                    ScheduleSync(80);
                }
                return;
            }

            if (eventType == NativeMethods.EVENT_OBJECT_LOCATIONCHANGE)
            {
                if (isApplyingLayout) return;
                if (modeController.CurrentMode != LayoutMode.Tiling && modeController.CurrentMode != LayoutMode.Ribbon)
                {

                    if (isUserInteracting && hwnd == activeDragHwnd) return;
                    ScheduleSync(75);
                    return;
                }

                if (isUserInteracting && hwnd == activeDragHwnd)
                {
                    HandleInteractiveMotion(hwnd);
                    return;
                }

                if (!isUserInteracting &&
                    NativeMethods.IsLeftMouseButtonDown() &&
                    hwnd == NativeMethods.GetForegroundWindow() &&
                    workspace.ContainsWindow(hwnd.ToInt64()))
                {
                    RectI managedBounds;
                    bool known = modeController.CurrentMode == LayoutMode.Tiling
                        ? workspace.TryGetTileBounds(hwnd.ToInt64(), out managedBounds)
                        : (modeController.CurrentMode == LayoutMode.Ribbon
                            ? workspace.TryGetRibbonBounds(hwnd.ToInt64(), out managedBounds)
                            : TryGetCascadeSentBounds(hwnd.ToInt64(), out managedBounds));
                    if (known)
                    {
                        RectI liveBounds = NativeMethods.GetVisualBounds(hwnd);
                        if (!liveBounds.IsEmpty && !liveBounds.ApproxEquals(managedBounds, 4))
                        {
                            BeginUserInteraction(hwnd, true);
                            dragStartRect = managedBounds;
                            lastLiveResizeRect = managedBounds;
                            if (modeController.CurrentMode != LayoutMode.Cascade) HandleInteractiveMotion(hwnd);
                        }
                    }
                }
                if (!isUserInteracting) ScheduleSync(75);
                return;
            }

            if (eventType == NativeMethods.EVENT_SYSTEM_MINIMIZEEND ||
                eventType == NativeMethods.EVENT_OBJECT_UNCLOAKED)
            {

                if (!isUserInteracting && !isApplyingLayout)
                {
                    ScheduleSync(30);
                }
                return;
            }

            if (eventType == NativeMethods.EVENT_SYSTEM_MINIMIZESTART ||
                eventType == NativeMethods.EVENT_OBJECT_CREATE ||
                eventType == NativeMethods.EVENT_OBJECT_SHOW ||
                eventType == NativeMethods.EVENT_OBJECT_HIDE ||
                eventType == NativeMethods.EVENT_OBJECT_CLOAKED)
            {
                if (!isUserInteracting && !isApplyingLayout)
                {
                    ScheduleSync(75);
                }
            }
        }
    }
}
