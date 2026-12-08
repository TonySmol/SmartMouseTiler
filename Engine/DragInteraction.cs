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

        private void SwallowNextMoveEvents(long id)
        {
            swallowMoveEventsUntil = ClockMs + 400;
            swallowMoveEventsFor = id;
        }

        private void BeginUserInteraction(IntPtr hwnd, bool synthetic)
        {
            isUserInteracting = true;
            activeDragHwnd = hwnd;
            dragStartRect = NativeMethods.GetVisualBounds(hwnd);
            lastLiveResizeRect = dragStartRect;
            lastMotionRect = dragStartRect;
            resizeSizeDrift = 0;
            interactionStartedAtMs = ClockMs;
            sawLiveResizeTick = false;
            lastInteractionEvidenceMs = ClockMs;
            liveResendAfterMs = 150;

            lastLiveResizeTimestamp = 0;
            liveResizeIntervalMs = NativeMethods.GetMonitorRefreshIntervalMs(hwnd);

            liveSentTargets.Clear();
            liveSentAt.Clear();
            dragStats.Reset();
            if (!highResTimerActive)
            {
                NativeMethods.timeBeginPeriod(1);
                highResTimerActive = true;
            }

            if (synthetic || NativeMethods.IsLeftMouseButtonDown())
            {
                syntheticDragTimer.Interval = Math.Max(10, liveResizeIntervalMs + 4);
                syntheticDragTimer.Start();
            }

            Point grabPoint = Cursor.Position;
            grabIsResizeIntent = !synthetic && NativeMethods.IsGrabOnResizeBorder(hwnd, grabPoint.X, grabPoint.Y);

            ribbonExcludeDeferred = modeController.CurrentMode == LayoutMode.Ribbon;
        }

        private void OnSyntheticDragTick(object sender, EventArgs e)
        {
            SafeCallback("syntheticdrag", delegate { OnSyntheticDragTickCore(sender, e); });
        }

        private void OnSyntheticDragTickCore(object sender, EventArgs e)
        {
            if (!isUserInteracting)
            {
                syntheticDragTimer.Stop();
                return;
            }

            if (!NativeMethods.IsLeftMouseButtonDown() || !NativeMethods.IsWindow(activeDragHwnd))
            {
                syntheticDragTimer.Stop();
                IntPtr wnd = activeDragHwnd;
                EndUserInteraction(wnd);
            }
            else
            {
                HandleInteractiveMotion(activeDragHwnd);
            }
        }

        private void HandleInteractiveMotion(IntPtr hwnd)
        {
            if (!NativeMethods.IsWindow(hwnd) || NativeMethods.IsIconic(hwnd) || NativeMethods.IsZoomed(hwnd) ||
                NativeMethods.IsHungAppWindow(hwnd) || NativeMethods.IsBorderlessFullscreen(hwnd))
            {
                CancelActiveInteraction(); ScheduleSync(60); return;
            }

            if (modeController.CurrentMode == LayoutMode.Cascade) { lastInteractionEvidenceMs = ClockMs; return; }
            lastInteractionEvidenceMs = ClockMs;

            long nowTimestamp = Stopwatch.GetTimestamp();
            if (lastLiveResizeTimestamp != 0 &&
                (nowTimestamp - lastLiveResizeTimestamp) * 1000 / Stopwatch.Frequency < liveResizeIntervalMs) return;
            lastLiveResizeTimestamp = nowTimestamp;
            dragStats.Ticks++;

            RectI curRect = NativeMethods.GetVisualBounds(hwnd);
            if (curRect.IsEmpty) return;

            int driftDelta = Math.Abs(curRect.Width - lastMotionRect.Width) +
                             Math.Abs(curRect.Height - lastMotionRect.Height);
            if (driftDelta > 0) resizeSizeDrift += driftDelta;
            lastMotionRect = curRect;

            bool isResizing = sawLiveResizeTick || grabIsResizeIntent || resizeSizeDrift >= 3 ||
                              Math.Abs(curRect.Width - dragStartRect.Width) > 5 ||
                              Math.Abs(curRect.Height - dragStartRect.Height) > 5;
            if (isResizing) sawLiveResizeTick = true;

            if (isResizing)
            {
                dropOverlay.HideOverlay();

                List<WindowPlacement> updated;
                bool liveChanged;
                if (modeController.CurrentMode == LayoutMode.Ribbon)
                {

                    liveResendAfterMs = 80;
                    liveChanged = workspace.HandlePageLiveResize(hwnd.ToInt64(), lastLiveResizeRect, curRect, out updated);
                }
                else
                    liveChanged = workspace.HandleLiveEdgeResize(hwnd.ToInt64(), lastLiveResizeRect, curRect, out updated);
                if (liveChanged)
                {
                    lastLiveResizeRect = curRect;

                    List<WindowPlacement> neighborsOnly = new List<WindowPlacement>();
                    long activeId = hwnd.ToInt64();
                    for (int i = 0; i < updated.Count; i++)
                    {
                        if (updated[i].Id != activeId) neighborsOnly.Add(updated[i]);
                    }

                    ApplyPlacements(neighborsOnly, false, 0, false, true);
                }
            }
            else
            {

                if (grabIsResizeIntent || ClockMs - interactionStartedAtMs < 100) { dropOverlay.HideOverlay(); return; }

                if (ribbonExcludeDeferred)
                {
                    ribbonExcludeDeferred = false;
                    try
                    {
                        List<WindowPlacement> reflowed = workspace.ComputeAllCurrentRibbonPlacements(hwnd.ToInt64());
                        if (reflowed.Count > 0) ApplyPlacements(reflowed, false, 0, false, true);
                    }
                    catch (Exception ex) { Logger.Write("error", "ribbon drag reflow failed: " + ex.Message); }
                }
                Point cursor = Cursor.Position;

                DropTarget dt;
                if (modeController.CurrentMode == LayoutMode.Ribbon)
                    dt = workspace.ResolveDropTarget(hwnd.ToInt64(), cursor.X, cursor.Y);
                else
                    dt = workspace.ComputeDropTarget(hwnd.ToInt64(), cursor.X, cursor.Y);
                if (dt.Action != DropAction.None)
                {
                    dropOverlay.ShowAt(dt.PreviewRect);
                }
                else
                {
                    dropOverlay.HideOverlay();
                }
            }
        }

        private void EndUserInteraction(IntPtr hwnd)
        {
            syntheticDragTimer.Stop();
            dropOverlay.HideOverlay();

            long id = hwnd.ToInt64();

            if (isUserInteracting && activeDragHwnd == hwnd)
            {

            }
            else if (isUserInteracting && NativeMethods.IsLeftMouseButtonDown())
            {

                return;
            }
            bool valid = NativeMethods.IsWindow(hwnd) && !NativeMethods.IsIconic(hwnd) && !NativeMethods.IsZoomed(hwnd) &&
                         !floatingWindows.Contains(id) && !IsBlacklisted(id);
            try
            {

            if (valid && modeController.CurrentMode == LayoutMode.Tiling)
            {
                RectI endRect = NativeMethods.GetVisualBounds(hwnd);

                bool isResize = grabIsResizeIntent || sawLiveResizeTick ||
                                Math.Abs(endRect.Width - dragStartRect.Width) > 5 ||
                                Math.Abs(endRect.Height - dragStartRect.Height) > 5;

                if (isResize)
                {
                    List<WindowPlacement> updated;
                    workspace.HandleLiveEdgeResize(id, lastLiveResizeRect, endRect, out updated);
                    ApplyPlacements(workspace.ComputeAllCurrentTilingPlacements(), true, 0);
                }
                else
                {
                    Point cursor = Cursor.Position;

                    workspace.RefreshMonitors(NativeMethods.EnumerateMonitors());
                    DropTarget dt = workspace.ComputeDropTarget(id, cursor.X, cursor.Y);
                    if (dt.Action != DropAction.None)
                    {
                        workspace.CaptureUndo(); workspace.ApplyDrop(id, dt);
                    }
                    ApplyPlacements(workspace.ComputeAllCurrentTilingPlacements(), true, 0);
                }
            }
            else if (valid && modeController.CurrentMode == LayoutMode.Ribbon)
            {

                RectI endRect = NativeMethods.GetVisualBounds(hwnd);
                bool isResize = grabIsResizeIntent || sawLiveResizeTick ||
                                Math.Abs(endRect.Width - dragStartRect.Width) > 5 ||
                                Math.Abs(endRect.Height - dragStartRect.Height) > 5;

                if (isResize)
                {
                    List<WindowPlacement> updated;
                    workspace.HandlePageLiveResize(id, lastLiveResizeRect, endRect, out updated);
                    ApplyPlacements(workspace.ComputeAllCurrentRibbonPlacements(), true, 0);
                }
                else
                {
                    Point cursor = Cursor.Position;
                    workspace.RefreshMonitors(NativeMethods.EnumerateMonitors());
                    DropTarget dt = workspace.ResolveDropTarget(id, cursor.X, cursor.Y);
                    if (dt.Action != DropAction.None)
                    {
                        workspace.CommitDrop(id, dt);
                    }

                    ApplyPlacements(workspace.ComputeAllCurrentRibbonPlacements(), true, 0);
                }
                ParkInactivePageWindows(0);
                ReturnForeignPageWindows();
                string pageMon = null;
                workspace.TryGetMonitorId(id, out pageMon);
                if (pageMon != null) FocusPageCandidate(pageMon);
            }
            else if (valid && modeController.CurrentMode == LayoutMode.Cascade)
            {
                workspace.CascadeMoveToFront(id);
            }

            }
            finally
            {

                if (valid && modeController.CurrentMode == LayoutMode.Tiling)
                {
                    RectI endRect2 = NativeMethods.GetVisualBounds(hwnd);
                    RectI lastTarget;
                    if (liveSentTargets.TryGetValue(id, out lastTarget))
                    {
                        int dx = Math.Abs(endRect2.Left - lastTarget.Left) + Math.Abs(endRect2.Width - lastTarget.Width);
                        int dy = Math.Abs(endRect2.Top - lastTarget.Top) + Math.Abs(endRect2.Height - lastTarget.Height);
                        dragStats.FinalCatchUpPx = Math.Max(dx, dy);
                    }
                }
                Logger.Write("debug", "drag stats: ticks=" + dragStats.Ticks +
                    " sent=" + dragStats.Sent + " held=" + dragStats.HeldBackpressure +
                    " dup=" + dragStats.SuppressedDup + " catchup=" + dragStats.FinalCatchUpPx + "px" +
                    " moved=" + dragStats.WindowsMoved);
                CancelActiveInteraction();
            }

            ScheduleSync(30);
        }

        private void CancelActiveInteraction()
        {
            if (syntheticDragTimer != null) syntheticDragTimer.Stop();
            if (dropOverlay != null) dropOverlay.HideOverlay();
            isUserInteracting = false;
            activeDragHwnd = IntPtr.Zero;
            sawLiveResizeTick = false;
            grabIsResizeIntent = false;
            resizeSizeDrift = 0;
            ribbonExcludeDeferred = false;
            lastInteractionEvidenceMs = 0;
            liveResendAfterMs = 150;

            if (workspace != null) workspace.ClearLiveResizeCache();

            liveSentTargets.Clear();
            liveSentAt.Clear();
            if (highResTimerActive)
            {
                NativeMethods.timeEndPeriod(1);
                highResTimerActive = false;
            }
        }
    }
}
