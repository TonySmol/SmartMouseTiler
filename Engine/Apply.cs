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

        private int lastCascadeCount = -1;

        private static bool IsCascadeZOrderBroken(List<WindowPlacement> placements)
        {
            if (placements == null || placements.Count < 2) return false;
            HashSet<long> expectedAbove = new HashSet<long>();
            for (int i = placements.Count - 1; i >= 0; i--)
            {
                IntPtr hwnd = new IntPtr(placements[i].Id);
                if (!NativeMethods.IsWindow(hwnd)) continue;
                int foundAbove = 0;
                IntPtr cur = NativeMethods.GetWindow(hwnd, NativeMethods.GW_HWNDPREV);
                int guard = 0;
                while (cur != IntPtr.Zero && guard++ < 500)
                {
                    if (expectedAbove.Contains(cur.ToInt64())) foundAbove++;
                    cur = NativeMethods.GetWindow(cur, NativeMethods.GW_HWNDPREV);
                }
                if (foundAbove != expectedAbove.Count) return true;
                expectedAbove.Add(placements[i].Id);
            }
            return false;
        }

        private void ApplyPlacements(List<WindowPlacement> placements, bool learnEmpiricalMinSize, int reconcileDepth)
        {
            ApplyPlacements(placements, learnEmpiricalMinSize, reconcileDepth, false, false);
        }

        private void ApplyPlacements(List<WindowPlacement> placements, bool learnEmpiricalMinSize, int reconcileDepth, bool orderStacked)
        {
            ApplyPlacements(placements, learnEmpiricalMinSize, reconcileDepth, orderStacked, false);
        }

        private void ApplyPlacements(List<WindowPlacement> placements, bool learnEmpiricalMinSize, int reconcileDepth, bool orderStacked, bool asyncLive)
        {
            ApplyPlacements(placements, learnEmpiricalMinSize, reconcileDepth, orderStacked, asyncLive, false);
        }

        private void ApplyPlacements(List<WindowPlacement> placements, bool learnEmpiricalMinSize, int reconcileDepth, bool orderStacked, bool asyncLive, bool bypassBackpressure)
        {
            if (placements == null || placements.Count == 0) return;
            if (!restoringManagedWindows && (pendingRecovery.Count > 0 || !sessionDurable)) return;

            List<WindowPlacement> pending = new List<WindowPlacement>();
            Dictionary<long, uint> transactionPids = new Dictionary<long, uint>();
            for (int i = 0; i < placements.Count; i++)
            {
                WindowPlacement p = placements[i];
                IntPtr hWnd = new IntPtr(p.Id);
                if (!NativeMethods.IsWindow(hWnd)) continue;
                uint currentPid; NativeMethods.GetWindowThreadProcessId(hWnd, out currentPid);
                uint expectedPid;
                if (!windowProcessIds.TryGetValue(p.Id, out expectedPid) || expectedPid != currentPid) continue;
                if (!asyncLive && !CanPosition(p.Id, expectedPid)) continue;
                transactionPids[p.Id] = expectedPid;

                if (asyncLive)
                {
                    RectI lastSent;
                    if (liveSentTargets.TryGetValue(p.Id, out lastSent))
                    {

                        if (lastSent.ApproxEquals(p.Bounds, 1)) { dragStats.SuppressedDup++; continue; }
                        RectI visual = NativeMethods.GetVisualBounds(hWnd);
                        long sentAt;
                        if (!liveSentAt.TryGetValue(p.Id, out sentAt)) sentAt = 0;
                        bool digested = visual.ApproxEquals(lastSent, 2);
                        bool stale = ClockMs - sentAt >= liveResendAfterMs;
                        if (!digested && !stale) { dragStats.HeldBackpressure++; continue; }
                    }
                    else
                    {
                        RectI cur = NativeMethods.GetVisualBounds(hWnd);
                        if (cur.ApproxEquals(p.Bounds, 1)) { dragStats.SuppressedDup++; continue; }
                    }
                    pending.Add(p);
                    continue;
                }

                RectI cur2 = NativeMethods.GetVisualBounds(hWnd);
                if (!cur2.ApproxEquals(p.Bounds, 2))
                {

                    if (reconcileDepth == 0 && !restoringManagedWindows)
                    {
                        RectI syncSent;
                        if (syncSentTargets.TryGetValue(p.Id, out syncSent) && syncSent.ApproxEquals(p.Bounds, 2))
                        {
                            long sentAt;
                            if (!syncSentAt.TryGetValue(p.Id, out sentAt)) sentAt = 0;
                            RectI visual = NativeMethods.GetVisualBounds(hWnd);
                            bool digested = visual.ApproxEquals(syncSent, 2);
                            bool stale = ClockMs - sentAt >= syncResendAfterMs;
                            if (!bypassBackpressure && !digested && !stale) continue;
                        }
                    }
                    pending.Add(p);
                }
            }

            if (!orderStacked && pending.Count == 0) return;

            isApplyingLayout = true;
            bool accessDeniedHit = false;
            bool batchSucceeded = false;

            Dictionary<long, RectI> applied = new Dictionary<long, RectI>();
            try
            {
                if (orderStacked)
                {
                    bool fullZReorder = (placements.Count != lastCascadeCount) || IsCascadeZOrderBroken(placements);
                    lastCascadeCount = placements.Count;
                    for (int i = placements.Count - 1; i >= 0; i--)
                    {
                        WindowPlacement p = placements[i];
                        uint expectedPid;
                        if (!transactionPids.TryGetValue(p.Id, out expectedPid)) continue;
                        IntPtr hWnd = new IntPtr(p.Id);
                        if (!NativeMethods.IsWindow(hWnd)) continue;
                        if (!CanPosition(p.Id, expectedPid)) continue;
                        int l, t, r, b;
                        NativeMethods.GetDwmBorderInsets(hWnd, out l, out t, out r, out b);
                        IntPtr zTarget;
                        uint zFlag;
                        if (fullZReorder || i == 0)
                        {
                            zTarget = NativeMethods.HWND_BOTTOM;
                            zFlag = 0u;
                        }
                        else if (i == placements.Count - 1)
                        {
                            zTarget = NativeMethods.HWND_TOP;
                            zFlag = 0u;
                        }
                        else
                        {
                            zTarget = IntPtr.Zero;
                            zFlag = NativeMethods.SWP_NOZORDER;
                        }
                        bool ok = NativeMethods.SetWindowPos(hWnd, zTarget,
                            p.Bounds.Left - l, p.Bounds.Top - t,
                            p.Bounds.Width + l + r, p.Bounds.Height + t + b,
                            zFlag | NativeMethods.SWP_NOACTIVATE);
                        if (ok)
                        {
                            applied[p.Id] = p.Bounds;
                        }
                        else if (NativeMethods.LastWin32Error() == NativeMethods.ERROR_ACCESS_DENIED)
                        {
                            unmanageableWindows.Add(p.Id);
                            unmanageableSince[p.Id] = ClockMs;
                            accessDeniedHit = true;
                        }
                    }
                    batchSucceeded = true;
                }
                else
                {
                    IntPtr hdwp = NativeMethods.BeginDeferWindowPos(pending.Count);
                    bool batchOk = (hdwp != IntPtr.Zero);
                    for (int i = 0; batchOk && i < pending.Count; i++)
                    {
                        WindowPlacement p = pending[i];
                        IntPtr hWnd = new IntPtr(p.Id);
                        int l, t, r, b;
                        NativeMethods.GetDwmBorderInsets(hWnd, out l, out t, out r, out b);
                        if (!CanPosition(p.Id, transactionPids[p.Id])) continue;
                        IntPtr next = NativeMethods.DeferWindowPos(hdwp, hWnd, IntPtr.Zero,
                            p.Bounds.Left - l, p.Bounds.Top - t,
                            p.Bounds.Width + l + r, p.Bounds.Height + t + b,
                            NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE | (asyncLive ? NativeMethods.SWP_ASYNCWINDOWPOS : 0));
                        if (next == IntPtr.Zero)
                        {

                            batchOk = false;
                        }
                        else { hdwp = next; applied[p.Id] = p.Bounds; }
                    }
                    batchSucceeded = batchOk && NativeMethods.EndDeferWindowPos(hdwp);
                    if (!batchSucceeded)
                    {

                        for (int i = pending.Count - 1; i >= 0; i--)
                        {
                            WindowPlacement p = pending[i];
                            IntPtr hWnd = new IntPtr(p.Id);
                            int l, t, r, b;
                            NativeMethods.GetDwmBorderInsets(hWnd, out l, out t, out r, out b);
                            if (!CanPosition(p.Id, transactionPids[p.Id])) continue;
                            bool ok = NativeMethods.SetWindowPos(hWnd, IntPtr.Zero,
                                p.Bounds.Left - l, p.Bounds.Top - t,
                                p.Bounds.Width + l + r, p.Bounds.Height + t + b,
                                NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_ASYNCWINDOWPOS);
                            applied[p.Id] = p.Bounds;

                            if (!ok && NativeMethods.LastWin32Error() == NativeMethods.ERROR_ACCESS_DENIED)
                            {
                                unmanageableWindows.Add(p.Id);
                                unmanageableSince[p.Id] = ClockMs;
                                accessDeniedHit = true;
                            }
                        }
                    }
                    }
                }
                finally { isApplyingLayout = false; }

                if (asyncLive)
                {
                    foreach (KeyValuePair<long, RectI> kv in applied)
                    {
                        liveSentTargets[kv.Key] = kv.Value;
                        liveSentAt[kv.Key] = ClockMs;
                    }

                    if (applied.Count > 0)
                    {
                        dragStats.Sent += applied.Count;
                        dragStats.WindowsMoved = Math.Max(dragStats.WindowsMoved, applied.Count);
                }
            }
            else if (reconcileDepth == 0 && !restoringManagedWindows)
            {

                foreach (KeyValuePair<long, RectI> kv in applied)
                {

                    RectI prevTarget;
                    if (!syncSentTargets.TryGetValue(kv.Key, out prevTarget) || !prevTarget.ApproxEquals(kv.Value, 2))
                        syncTargetFirstAt[kv.Key] = ClockMs;
                    syncSentTargets[kv.Key] = kv.Value;
                    syncSentAt[kv.Key] = ClockMs;
                }
            }

            bool learnedMinSize = false;

            if (batchSucceeded && learnEmpiricalMinSize && reconcileDepth < 1)
            {
                for (int i = 0; i < pending.Count; i++)
                {
                    WindowPlacement p = pending[i];
                    if (IsBlacklisted(p.Id)) continue;
                    IntPtr hWnd = new IntPtr(p.Id);
                    if (!CanPosition(p.Id, transactionPids[p.Id])) continue;

                    RectI actual = NativeMethods.GetVisualBounds(hWnd);
                    if (actual.IsEmpty) continue;

                    Size prev;
                    int cachedW = minSizeCache.TryGetValue(p.Id, out prev) ? prev.Width : BspTree.DefaultMinTileWidth;
                    int cachedH = minSizeCache.TryGetValue(p.Id, out prev) ? prev.Height : BspTree.DefaultMinTileHeight;

                    long learnedAt;
                    bool expired = minSizeLearnedAt.TryGetValue(p.Id, out learnedAt) && ClockMs - learnedAt > MinSizeTtlMs;
                    if (expired)
                    {
                        minSizeCache[p.Id] = new Size(BspTree.DefaultMinTileWidth, BspTree.DefaultMinTileHeight);
                        cachedW = BspTree.DefaultMinTileWidth;
                        cachedH = BspTree.DefaultMinTileHeight;
                        minSizeLearnedAt.Remove(p.Id);
                    }
                    RectI prevObs;
                    bool stable = observedBounds.TryGetValue(p.Id, out prevObs) && prevObs.ApproxEquals(actual, 2);
                    observedBounds[p.Id] = actual;
                    long firstAt;
                    bool settled = syncTargetFirstAt.TryGetValue(p.Id, out firstAt) && ClockMs - firstAt > 400;

                    int newW = cachedW;
                    int newH = cachedH;

                    if (stable && settled)
                    {
                        if (actual.Width > p.Bounds.Width + 16 && actual.Width > cachedW)
                            newW = actual.Width;
                        if (actual.Height > p.Bounds.Height + 16 && actual.Height > cachedH)
                            newH = actual.Height;
                        else if (actual.Width < cachedW - 24)
                            newW = Math.Max(BspTree.DefaultMinTileWidth, actual.Width);
                        else if (actual.Height < cachedH - 24)
                            newH = Math.Max(BspTree.DefaultMinTileHeight, actual.Height);
                    }

                    if (newW != cachedW || newH != cachedH)
                    {
                        minSizeCache[p.Id] = new Size(newW, newH);
                        minSizeLearnedAt[p.Id] = ClockMs;
                        learnedMinSize = true;
                    }
                }
            }

            if ((learnedMinSize || accessDeniedHit) && reconcileDepth < 1 && modeController.CurrentMode == LayoutMode.Tiling)
            {

                if (!isUserInteracting && !isApplyingLayout)
                {
                    long rl = 0, ra0 = 0, ra1 = 0;
                    RunSyncCore(reconcileDepth + 1, ref rl, ref ra0, ref ra1, Stopwatch.GetTimestamp());
                }
            }
        }
    }
}
