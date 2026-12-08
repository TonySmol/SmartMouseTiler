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

        private string lastSessionText = null;

        private bool sessionDurable = true;

        private bool restoringManagedWindows;

        private List<SessionEntry> pendingRecovery = new List<SessionEntry>();

        private void PersistSession(bool force)
        {
            if (pendingRecovery.Count > 0) return;
            List<SessionEntry> entries = new List<SessionEntry>();
            Dictionary<long, RectI> originals = GetOriginalBoundsSnapshot();
            List<long> ids = new List<long>(originals.Keys); ids.Sort();
            foreach (long id in ids)
            {
                IntPtr hwnd = new IntPtr(id); uint pid, expected;
                if (!NativeMethods.IsWindow(hwnd) || !windowProcessIds.TryGetValue(id, out expected)) continue;
                NativeMethods.GetWindowThreadProcessId(hwnd, out pid);
                if (pid != expected || pid == 0) continue;
                entries.Add(new SessionEntry(id, (int)pid, NativeMethods.GetMonitorIdForWindow(hwnd), originals[id]));
            }
            string text = SessionStore.Serialize(entries);
            if (!force && sessionDurable && text == lastSessionText) return;
            sessionDurable = entries.Count == 0 ? SessionFiles.Delete() : SessionFiles.Save(entries);
            if (sessionDurable) lastSessionText = text;
            else
            {
                Logger.Write("error", "Session journal write failed; automatic placement paused.");
                if (modeToast != null) modeToast.ShowMessage(UiStrings.JournalFailed, Color.OrangeRed);
            }
        }

        private void RecoverPendingSession()
        {
            if (pendingRecovery.Count == 0) return;
            List<SessionEntry> remaining = new List<SessionEntry>();
            List<MonitorSpec> monitors = NativeMethods.EnumerateMonitors();
            restoringManagedWindows = true;
            try
            {
                for (int i = 0; i < pendingRecovery.Count; i++)
                {
                    SessionEntry entry = pendingRecovery[i]; IntPtr hwnd = new IntPtr(entry.Hwnd); uint pid;
                    if (!NativeMethods.IsWindow(hwnd)) continue;
                    NativeMethods.GetWindowThreadProcessId(hwnd, out pid);
                    if (pid != (uint)entry.ProcessId) continue;
                    windowProcessIds[entry.Hwnd] = pid;
                    RectI bounds = NativeMethods.ClampRestoreBounds(entry.Bounds, monitors);
                    List<WindowPlacement> plan = new List<WindowPlacement>(); plan.Add(new WindowPlacement(entry.Hwnd, entry.MonitorId, bounds));
                    bool wasMinimized = NativeMethods.IsIconic(hwnd);
                    if (wasMinimized) NativeMethods.ShowWindow(hwnd, NativeMethods.SW_RESTORE);
                    ApplyPlacements(plan, false, 0);
                    NativeMethods.GetWindowThreadProcessId(hwnd, out pid);
                    bool restored = pid == (uint)entry.ProcessId && CanPosition(entry.Hwnd, (uint)entry.ProcessId) && VerifyRestorePlan(plan);
                    if (wasMinimized && NativeMethods.IsWindow(hwnd)) NativeMethods.ShowWindow(hwnd, NativeMethods.SW_MINIMIZE);
                    if (!restored) remaining.Add(entry);
                }
            }
            finally { restoringManagedWindows = false; }
            bool written = remaining.Count == 0 ? SessionFiles.Delete() : SessionFiles.Save(remaining);
            if (written)
            {
                pendingRecovery = remaining; lastSessionText = null; sessionDurable = true;
                if (remaining.Count == 0) PersistSession(true);
            }
            else { sessionDurable = false; Logger.Write("warn", "recovery journal update failed"); }
        }

        private bool VerifyRestorePlan(List<WindowPlacement> plan)
        {
            for (int i=0;i<plan.Count;i++)
            {
                IntPtr hwnd=new IntPtr(plan[i].Id); if(!NativeMethods.IsWindow(hwnd)) return false;
                RectI expected=plan[i].Bounds;
                if(!NativeMethods.GetVisualBounds(hwnd).ApproxEquals(expected,3)) return false;
            }
            return true;
        }

        private Dictionary<long, RectI> GetOriginalBoundsSnapshot()
        {
            return modeController.GetOriginalBoundsSnapshot();
        }

        public void EmergencyRestore()
        {
            try
            {
                if (uiDispatcher != null && uiDispatcher.InvokeRequired) uiDispatcher.Invoke((MethodInvoker)delegate { RestoreManagedWindows(); });
                else RestoreManagedWindows();
            }
            catch (Exception ex) { Logger.Write("fatal", ex.ToString()); }
        }

        private void RestoreManagedWindows()
        {
            if (pendingRecovery.Count > 0) return;

            List<MonitorSpec> monitors = NativeMethods.EnumerateMonitors();
            Dictionary<long, RectI> originals = GetOriginalBoundsSnapshot();
            PersistSession(true);
            restoringManagedWindows = true;
            try
            {
                foreach (KeyValuePair<long, RectI> item in originals)
                {
                    IntPtr hwnd = new IntPtr(item.Key); uint pid, enrolledPid;
                    if (!NativeMethods.IsWindow(hwnd)) { modeController.ForgetWindow(item.Key); continue; }
                    NativeMethods.GetWindowThreadProcessId(hwnd, out pid);
                    if (!windowProcessIds.TryGetValue(item.Key, out enrolledPid) || pid != enrolledPid)
                    { modeController.ForgetWindow(item.Key); continue; }
                    RectI bounds = NativeMethods.ClampRestoreBounds(item.Value, monitors);
                    List<WindowPlacement> plan = new List<WindowPlacement>(); plan.Add(new WindowPlacement(item.Key, "", bounds));
                    ApplyPlacements(plan, false, 0);
                    NativeMethods.GetWindowThreadProcessId(hwnd, out pid);
                    if (pid == enrolledPid && VerifyRestorePlan(plan)) modeController.ForgetWindow(item.Key);
                }
            }
            finally { restoringManagedWindows = false; }
            PersistSession(true);
        }

        private void ForgetWindowState(long id)
        {
            modeController.ForgetWindow(id);
            workspace.RemoveWindow(id);
            minSizeCache.Remove(id);
            minSizeContexts.Remove(id);
            metadataCache.Remove(id);
            queuedMinSizes.Remove(id);
            floatingWindows.Remove(id);
            unmanageableWindows.Remove(id);
            windowProcessIds.Remove(id);
            syncSentTargets.Remove(id);
            syncSentAt.Remove(id);
            if (lastFocusedWindowId == id) lastFocusedWindowId = 0;
            if (activeDragHwnd.ToInt64() == id) CancelActiveInteraction();
        }

        private void MaintainOffState()
        {
            if (isExiting || pendingRecovery.Count > 0) return;
            HashSet<long> alive = new HashSet<long>();
            NativeMethods.EnumWindows(delegate(IntPtr hwnd, IntPtr unused)
            {
                if (!NativeMethods.IsWindow(hwnd)) return true;
                long id = hwnd.ToInt64(); alive.Add(id); uint pid, saved;
                NativeMethods.GetWindowThreadProcessId(hwnd, out pid);
                if (windowProcessIds.TryGetValue(id, out saved) && saved != pid) ForgetWindowState(id);
                return true;
            }, IntPtr.Zero);
            modeController.PruneDeadWindows(alive); PruneDeadCaches(alive); PersistSession(false);
        }

        private void PruneDeadCaches(HashSet<long> aliveIds)
        {
            List<long> dead = new List<long>();
            foreach (long id in minSizeCache.Keys)
            {
                if (!aliveIds.Contains(id)) dead.Add(id);
            }
            for (int i = 0; i < dead.Count; i++)
            {
                minSizeCache.Remove(dead[i]);
                minSizeContexts.Remove(dead[i]);
                observedBounds.Remove(dead[i]);
                syncTargetFirstAt.Remove(dead[i]);
                minSizeLearnedAt.Remove(dead[i]);
                unmanageableSince.Remove(dead[i]);
            }

            dead.Clear();
            foreach (long id in windowProcessIds.Keys) if (!aliveIds.Contains(id)) dead.Add(id);
            for (int i = 0; i < dead.Count; i++) windowProcessIds.Remove(dead[i]);

            List<long> staleMetadata = new List<long>();
            foreach (long id in metadataCache.Keys) if (!aliveIds.Contains(id)) staleMetadata.Add(id);
            for (int i = 0; i < staleMetadata.Count; i++) metadataCache.Remove(staleMetadata[i]);
            int queued = minSizeQueue.Count;
            for (int i = 0; i < queued; i++) { MinSizeRequest request = minSizeQueue[0]; minSizeQueue.RemoveAt(0); if (aliveIds.Contains(request.Id)) minSizeQueue.Add(request); else queuedMinSizes.Remove(request.Id); }

            List<long> deadFloats = new List<long>();
            foreach (long id in floatingWindows)
            {
                IntPtr hwnd = new IntPtr(id);
                if (!NativeMethods.IsWindow(hwnd)) deadFloats.Add(id);
                else { uint pid; NativeMethods.GetWindowThreadProcessId(hwnd, out pid); uint saved; if (windowProcessIds.TryGetValue(id, out saved) && saved != 0 && pid != 0 && saved != pid) deadFloats.Add(id); }
            }
            for (int i = 0; i < deadFloats.Count; i++) floatingWindows.Remove(deadFloats[i]);

            List<long> deadUnmanageable = new List<long>();
            foreach (long id in unmanageableWindows)
            {
                IntPtr hwnd = new IntPtr(id);
                if (!NativeMethods.IsWindow(hwnd)) deadUnmanageable.Add(id);
                else { uint pid; NativeMethods.GetWindowThreadProcessId(hwnd, out pid); uint saved; if (windowProcessIds.TryGetValue(id, out saved) && saved != 0 && pid != 0 && saved != pid) deadUnmanageable.Add(id); }
            }
            for (int i = 0; i < deadUnmanageable.Count; i++) unmanageableWindows.Remove(deadUnmanageable[i]);
        }
    }
}
