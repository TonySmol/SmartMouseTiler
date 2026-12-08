using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace SmartMouseTiler
{

    public sealed partial class SmartTilerEngine
    {
        internal LayoutMode TopBarCurrentMode { get { return modeController != null ? modeController.CurrentMode : LayoutMode.Off; } }
        internal WorkspaceManager TopBarWorkspace { get { return workspace; } }
        internal Settings TopBarSettings { get { return settings; } }
        internal int TopBarOverflowCount { get { return currentOverflowCount; } }

        internal string TopBarFrontCardExe(long windowId)
        {
            WindowMetadata md;
            if (windowId == 0) return null;
            if (metadataCache != null && metadataCache.TryGetValue(windowId, out md) && !string.IsNullOrEmpty(md.Exe)) return md.Exe;
            uint pid;
            NativeMethods.GetWindowThreadProcessId(new IntPtr(windowId), out pid);
            return pid == 0 ? null : NativeMethods.GetProcessExeName(pid);
        }

        internal string TopBarPageApps(List<long> windowIds)
        {
            if (windowIds == null || windowIds.Count == 0) return null;
            List<string> apps = new List<string>();
            for (int i = windowIds.Count - 1; i >= 0; i--)
            {
                string exe = TopBarFrontCardExe(windowIds[i]);
                if (string.IsNullOrEmpty(exe)) continue;
                if (exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) exe = exe.Substring(0, exe.Length - 4);
                if (exe.Length > 12) exe = exe.Substring(0, 12);
                if (!apps.Contains(exe)) apps.Add(exe);
                if (apps.Count >= 6) { apps.Add("…"); break; }
            }
            return apps.Count == 0 ? null : string.Join(", ", apps.ToArray());
        }

        internal bool TopBarJumpToPage(string monitorId, int index)
        {
            if (modeController.CurrentMode != LayoutMode.Ribbon) return false;
            if (!workspace.SetPageActiveByIndex(monitorId, index)) return false;
            ParkInactivePageWindows(0);
            ApplyPlacements(workspace.ComputeAllCurrentRibbonPlacements(0), true, 0);
            ReturnForeignPageWindows();
            FocusPageCandidate(monitorId);
            return true;
        }

        internal bool TopBarUndo()
        {
            if (modeController.CurrentMode != LayoutMode.Tiling) return false;
            if (!workspace.UndoLayout()) return false;
            ApplyPlacements(workspace.ComputeAllCurrentTilingPlacements(), true, 0);
            return true;
        }
    }

    internal sealed class TopBarController
    {
        private readonly SmartTilerEngine engine;
        private readonly Dictionary<string, TopBarForm> bars = new Dictionary<string, TopBarForm>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, bool> yielded = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        private readonly HashSet<string> registered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> fullscreenSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> knownMonitors = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private bool enabled;

        internal bool Enabled { get { return enabled; } }

        internal TopBarController(SmartTilerEngine owner)
        {
            engine = owner;
            enabled = owner.TopBarSettings != null && owner.TopBarSettings.TopBarEnabled;
        }

        internal void SetEnabled(bool value)
        {
            if (enabled == value) return;
            enabled = value;
            if (!enabled) RemoveAll();
            else EnsureMonitors(NativeMethods.EnumerateMonitors());
        }

        internal void Shutdown() { RemoveAll(); }

        private void RemoveAll()
        {
            foreach (TopBarForm bar in bars.Values)
            {
                try { NativeMethods.AppBarRemove(bar.Handle); } catch { }

                try { bar.Dispose(); } catch { }
            }
            bars.Clear();
            yielded.Clear();
            registered.Clear();
            knownMonitors.Clear();
            knownGeometry.Clear();
        }

        private readonly Dictionary<string, RectI> knownGeometry = new Dictionary<string, RectI>(StringComparer.OrdinalIgnoreCase);

        internal void EnsureMonitors(List<MonitorSpec> mons)
        {
            if (!enabled) return;
            if (mons == null || mons.Count == 0) return;
            bool changed = false;
            HashSet<string> live = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < mons.Count; i++) live.Add(mons[i].Id);
            if (!live.SetEquals(knownMonitors)) changed = true;
            for (int i = 0; i < mons.Count && !changed; i++)
            {
                RectI prev;
                if (!knownGeometry.TryGetValue(mons[i].Id, out prev) || !prev.Equals(mons[i].FullBounds)) changed = true;
            }
            if (!changed)
            {

                for (int i = 0; i < mons.Count; i++)
                    if (!bars.ContainsKey(mons[i].Id)) CreateBar(mons[i]);
                return;
            }

            foreach (string gone in new List<string>(knownMonitors))
                if (!live.Contains(gone)) RemoveBar(gone);
            for (int i = 0; i < mons.Count; i++)
            {
                RectI prev;
                bool geometryChanged = knownGeometry.TryGetValue(mons[i].Id, out prev) && !prev.Equals(mons[i].FullBounds);
                if (!bars.ContainsKey(mons[i].Id)) CreateBar(mons[i]);
                else if (geometryChanged) ReRegisterBar(mons[i].Id);
            }
            knownMonitors.Clear();
            knownGeometry.Clear();
            for (int i = 0; i < mons.Count; i++)
            {
                knownMonitors.Add(mons[i].Id);
                knownGeometry[mons[i].Id] = mons[i].FullBounds;
            }
        }

        private void ReRegisterBar(string monitorId)
        {
            TopBarForm bar;
            if (!bars.TryGetValue(monitorId, out bar) || bar == null || bar.IsDisposed) return;
            try
            {
                NativeMethods.AppBarRemove(bar.Handle);
                RectI full = new RectI(bar.Left, bar.Top, bar.Left + bar.Width, bar.Top + bar.Height);
                List<MonitorSpec> mons = NativeMethods.EnumerateMonitors();
                for (int i = 0; i < mons.Count; i++)
                    if (string.Equals(mons[i].Id, monitorId, StringComparison.OrdinalIgnoreCase)) { full = mons[i].FullBounds; break; }
                bar.LayoutForMonitor(full);
                RectI reserved = new RectI(full.Left, full.Top, full.Left + full.Width, full.Top + TopBarForm.BarHeightPx);
                RectI final;
                if (NativeMethods.AppBarRegisterTop(bar.Handle, reserved, out final))
                {
                    bar.PlaceAppBarRect(final);
                    registered.Add(monitorId);
                }
                else registered.Remove(monitorId);
                bar.Show();
                if (engine != null) Logger.Write("info", "topbar: re-registered after shell restart on " + monitorId);
            }
            catch (Exception ex) { if (engine != null) Logger.Write("warn", "topbar re-register failed: " + ex.Message); }
        }

        private void RemoveBar(string monitorId)
        {
            TopBarForm bar;
            if (!bars.TryGetValue(monitorId, out bar)) return;
            try { NativeMethods.AppBarRemove(bar.Handle); } catch { }
            try { bar.Dispose(); } catch { }
            bars.Remove(monitorId);
            yielded.Remove(monitorId);
            registered.Remove(monitorId);
            knownGeometry.Remove(monitorId);
        }

        private void CreateBar(MonitorSpec mon)
        {
            string monId = mon.Id;
            TopBarForm bar = new TopBarForm(OnModeChipClick,
                delegate(int index) { if (engine != null) engine.TopBarJumpToPage(monId, index); },
                delegate(int shift) { PageEllipsis(monId, shift); },
                OnUndoClick);

            bar.OnShellRestart = delegate { ReRegisterBar(monId); };
            bar.LayoutForMonitor(mon.FullBounds);
            try
            {
                bar.Show();
                RectI reserved = new RectI(mon.FullBounds.Left, mon.FullBounds.Top,
                    mon.FullBounds.Left + mon.FullBounds.Width, mon.FullBounds.Top + TopBarForm.BarHeightPx);
                RectI final;
                if (NativeMethods.AppBarRegisterTop(bar.Handle, reserved, out final))
                {
                    bar.PlaceAppBarRect(final);
                    registered.Add(mon.Id);
                }

                else if (engine != null) Logger.Write("warn", "topbar: AppBarRegisterTop failed on " + mon.Id + " (will retry)");
            }
            catch (Exception ex)
            {
                try { bar.Dispose(); } catch { }
                if (engine != null) Logger.Write("warn", "topbar create failed: " + ex.Message);
                return;
            }
            bars[mon.Id] = bar;
            yielded[mon.Id] = false;
            RefreshBarContent(mon.Id, bar);
        }

        private void OnModeChipClick()
        {
            if (engine == null) return;
            try { engine.CycleModeFromTopBar(); } catch { }
        }

        private void OnUndoClick()
        {
            if (engine == null) return;
            try { engine.TopBarUndo(); } catch { }
        }

        internal void SyncBegin() { fullscreenSeen.Clear(); }

        internal void NoteFullscreen(string monitorId)
        {
            if (!string.IsNullOrEmpty(monitorId)) fullscreenSeen.Add(monitorId);
        }

        internal void SyncEnd()
        {
            if (!enabled) return;

            foreach (KeyValuePair<string, TopBarForm> kv in new List<KeyValuePair<string, TopBarForm>>(bars))
            {
                if (kv.Value == null || kv.Value.IsDisposed) continue;
                bool wasYielded0;
                if (yielded.TryGetValue(kv.Key, out wasYielded0) && wasYielded0) continue;
                if (registered.Contains(kv.Key)) continue;
                try
                {
                    TopBarForm bar = kv.Value;
                    RectI reserved = new RectI(bar.Left, bar.Top, bar.Left + bar.Width, bar.Top + TopBarForm.BarHeightPx);
                    RectI final;
                    if (NativeMethods.AppBarRegisterTop(bar.Handle, reserved, out final))
                    {
                        bar.PlaceAppBarRect(final);
                        registered.Add(kv.Key);
                        if (engine != null) Logger.Write("info", "topbar: reservation acquired on retry for " + kv.Key);
                    }
                }
                catch { }
            }
            foreach (KeyValuePair<string, TopBarForm> kv in new List<KeyValuePair<string, TopBarForm>>(bars))
            {
                bool fs = fullscreenSeen.Contains(kv.Key);
                bool wasYielded;
                if (!yielded.TryGetValue(kv.Key, out wasYielded)) wasYielded = false;
                if (fs == wasYielded) continue;
                if (fs) YieldBar(kv.Key, kv.Value);
                else RestoreBar(kv.Key, kv.Value);
            }
        }

        private void YieldBar(string monitorId, TopBarForm bar)
        {
            try { NativeMethods.AppBarRemove(bar.Handle); } catch { }
            try { bar.Hide(); } catch { }
            yielded[monitorId] = true;
            registered.Remove(monitorId);
            if (engine != null) Logger.Write("info", "topbar: yielded to fullscreen on " + monitorId);
        }

        private void RestoreBar(string monitorId, TopBarForm bar)
        {
            try
            {
                RectI reserved = new RectI(bar.Left, bar.Top, bar.Left + bar.Width, bar.Top + TopBarForm.BarHeightPx);
                RectI final;
                if (NativeMethods.AppBarRegisterTop(bar.Handle, reserved, out final))
                {
                    bar.PlaceAppBarRect(final);
                    registered.Add(monitorId);
                }
                bar.Show();
                yielded[monitorId] = false;
                if (engine != null) Logger.Write("info", "topbar: restored after fullscreen on " + monitorId);
            }
            catch (Exception ex) { if (engine != null) Logger.Write("warn", "topbar restore failed: " + ex.Message); }
        }

        internal void OnModeChanged() { RefreshContent(); }

        private readonly Dictionary<string, string> lastContentKey = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, List<object[]>> lastCells = new Dictionary<string, List<object[]>>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, int> windowOfs = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        internal bool TopBarPagerOverflow(string monitorId)
        {
            int ofs;
            return windowOfs.TryGetValue(monitorId, out ofs) && ofs > 0;
        }

        internal void PageEllipsis(string monitorId, int shift)
        {
            if (engine == null || engine.TopBarCurrentMode != LayoutMode.Ribbon) return;
            TopBarForm bar;
            if (!bars.TryGetValue(monitorId, out bar) || bar == null || bar.IsDisposed) return;
            var pager = engine.TopBarWorkspace.GetRibbonPager(monitorId);
            int pagerCount = pager.Count;
            if (pagerCount <= 0) return;
            int slots = bar.GetPagerCellSlots(pagerCount);
            int visibleCount = PagerModel.MaxVisible(pagerCount, slots);
            if (visibleCount < 1) visibleCount = 1;
            int ofs = 0;
            windowOfs.TryGetValue(monitorId, out ofs);
            ofs = PagerModel.ClampOffset(pagerCount, ofs);
            int target;
            if (shift > 0)
            {
                target = Math.Min(ofs + visibleCount, pagerCount - 1);
                windowOfs[monitorId] = target;
            }
            else
            {
                int newOfs = Math.Max(0, ofs - visibleCount);
                target = newOfs;
                windowOfs[monitorId] = newOfs;
            }
            if (engine.TopBarJumpToPage(monitorId, target)) RefreshContent();
        }

        internal void RefreshContent()
        {
            if (!enabled) return;

            foreach (KeyValuePair<string, TopBarForm> kv in new List<KeyValuePair<string, TopBarForm>>(bars))
                RefreshBarContent(kv.Key, kv.Value);
        }

        private void RefreshBarContent(string monitorId, TopBarForm bar)
        {

            if (engine == null || bar == null || bar.IsDisposed) return;
            try
            {
            LayoutMode mode = engine.TopBarCurrentMode;
            string label; Color color; string state = "";
            if (mode == LayoutMode.Tiling)
            {
                label = UiStrings.Text("TILING"); color = Color.FromArgb(40, 167, 69);
                int managed = engine.TopBarWorkspace != null ? engine.TopBarWorkspace.ManagedWindowCount(monitorId) : 0;
                int visible = engine.TopBarWorkspace != null ? engine.TopBarWorkspace.ManagedVisibleWindowCount(monitorId) : 0;

                state = UiStrings.Text("windows: ") + visible.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                    "/" + managed.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            else if (mode == LayoutMode.Cascade)
            {
                label = UiStrings.Text("CASCADE"); color = Color.FromArgb(0, 120, 215);
                int cards = engine.TopBarWorkspace != null ? engine.TopBarWorkspace.CascadeCardCount(monitorId) : 0;

                string front = engine.TopBarFrontCardExe(engine.TopBarWorkspace != null ? engine.TopBarWorkspace.GetCascadeFrontId(monitorId) : 0);
                state = UiStrings.Text("cards: ") + cards.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                    (string.IsNullOrEmpty(front) ? "" : " · " + front);
            }
            else if (mode == LayoutMode.Ribbon)
            {
                label = UiStrings.Text("RIBBON"); color = Color.FromArgb(151, 90, 205);
                int page, total;
                if (engine.TopBarWorkspace != null && engine.TopBarWorkspace.TryGetRibbonPageStats(monitorId, out page, out total))
                    state = UiStrings.Text("page ") + page.ToString(System.Globalization.CultureInfo.InvariantCulture) + "/" +
                        total.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            else { label = UiStrings.Text("OFF"); color = Color.FromArgb(105, 110, 118); }
            List<object[]> cells = null;
            int activeIdx = -1;
            List<WorkspaceManager.PageCellInfo> pager = null;
            if (mode == LayoutMode.Ribbon && engine.TopBarWorkspace != null)
            {
                pager = engine.TopBarWorkspace.GetRibbonPager(monitorId);
                int act1, total;
                engine.TopBarWorkspace.TryGetRibbonPageStats(monitorId, out act1, out total);
                activeIdx = act1 - 1;
                cells = new List<object[]>();

                int pagerSlots = bar.GetPagerCellSlots(pager.Count);
                int ofs;
                if (!windowOfs.TryGetValue(monitorId, out ofs)) ofs = 0;
                ofs = PagerModel.ClampOffset(pager.Count, ofs);
                if (activeIdx >= 0 && activeIdx > PagerModel.MaxVisible(pager.Count, pagerSlots) - 1)
                {
                    int start = activeIdx - Math.Max(1, PagerModel.MaxVisible(pager.Count, pagerSlots) - 1);
                    if (start < 0) start = 0;
                    if (ofs < start) ofs = PagerModel.ClampOffset(pager.Count, start);
                }
                windowOfs[monitorId] = ofs;

                List<PageWindowSpec> layout = PagerModel.Compute(pager.Count, ofs, pagerSlots);
                for (int i = 0; i < layout.Count; i++)
                {
                    PageWindowSpec spec = layout[i];
                    if (spec.IsEllipsis)
                        cells.Add(new object[] { -1, 0, false, null, true, spec.EllipsisLeft });
                    else
                        cells.Add(new object[] { spec.PageIndex, pager[spec.PageIndex].TotalWindows, pager[spec.PageIndex].Blind, null, false, false });
                }
            }
            int overflow = engine.TopBarOverflowCount;
            bool undo = false;

            System.Text.StringBuilder key = new System.Text.StringBuilder(96);
            key.Append((int)mode).Append('|').Append(state).Append('|').Append(overflow).Append('|').Append(undo);
            if (pager == null) key.Append("|-");
            else
            {
                for (int i = 0; i < pager.Count; i++)
                {
                    key.Append(pager[i].TotalWindows).Append(',').Append(pager[i].Blind).Append(',');
                    List<long> ids = pager[i].WindowIds;
                    if (ids != null) for (int j = 0; j < ids.Count; j++) key.Append(ids[j]).Append('.');
                    key.Append(';');
                }
            }
            string keyStr = key.ToString();
            string prevKey;
            if (lastContentKey.TryGetValue(monitorId, out prevKey) && prevKey == keyStr) return;
            int ofsNow;
            if (!windowOfs.TryGetValue(monitorId, out ofsNow)) ofsNow = 0;
            if (cells != null && pager != null)
            {
                int leftTipIdx = Math.Max(0, ofsNow - 1);
                int rightTipIdx = Math.Min(ofsNow + Math.Max(1, cells.Count - 1), pager.Count - 1);
                for (int i = 0; i < cells.Count; i++)
                {
                    bool ellL = (bool)cells[i][4] && (bool)cells[i][5];
                    bool ellR = (bool)cells[i][4] && !(bool)cells[i][5];
                    int pageIdx = ellL ? leftTipIdx : (ellR ? rightTipIdx : (int)cells[i][0]);
                    if (pageIdx < 0 || pageIdx >= pager.Count) continue;
                    cells[i][3] = engine.TopBarPageApps(pager[pageIdx].WindowIds);
                }
                key.Append('|').Append(ofsNow);
            }
            else key.Append("|-").Append(ofsNow);
            keyStr = key.ToString();
            if (lastContentKey.TryGetValue(monitorId, out prevKey) && prevKey == keyStr) return;
            lastContentKey[monitorId] = keyStr;
            lastCells[monitorId] = cells;
            bar.SetContent(label, color, state, cells, activeIdx, overflow, undo);
            }
            catch (Exception ex) { if (engine != null) Logger.Write("warn", "topbar refresh failed: " + ex.Message); }
        }
    }
}
