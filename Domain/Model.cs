using System;
using System.Collections.Generic;

namespace SmartMouseTiler
{

    public enum LayoutMode
    {
        Off = 0,
        Cascade = 1,
        Tiling = 2,
        Ribbon = 3
    }

    public enum SplitOrientation
    {
        Vertical = 0,
        Horizontal = 1
    }

    public enum DropAction
    {
        None = 0,
        Swap = 1,
        SplitLeft = 2,
        SplitRight = 3,
        SplitTop = 4,
        SplitBottom = 5,

        PageSwap = 6,
        PageInsertBefore = 7,
        PageInsertAfter = 8,
        PageNewBefore = 9,
        PageNewAfter = 10
    }

    public enum WindowState { Normal, Minimized, Maximized, Hung, Cloaked, Foreign }

    public struct WindowSpec
    {
        public long Id;
        public string MonitorId;
        public int MinWidth;
        public int MinHeight;
        public RectI CurrentBounds;
        public WindowState State;
        public int ProcessId;

        public WindowSpec(long id, string monitorId, int minWidth, int minHeight, RectI currentBounds)
            : this(id, monitorId, minWidth, minHeight, currentBounds, WindowState.Normal, 0)
        {
        }

        public WindowSpec(long id, string monitorId, int minWidth, int minHeight, RectI currentBounds, WindowState state, int processId)
        {
            Id = id;
            MonitorId = monitorId;
            MinWidth = minWidth;
            MinHeight = minHeight;
            CurrentBounds = currentBounds;
            State = state;
            ProcessId = processId;
        }
    }

    public struct WindowPlacement
    {
        public long Id;
        public string MonitorId;
        public RectI Bounds;

        public WindowPlacement(long id, string monitorId, RectI bounds)
        {
            Id = id;
            MonitorId = monitorId;
            Bounds = bounds;
        }
    }

    public struct DropTarget
    {
        public DropAction Action;
        public string TargetMonitorId;
        public long TargetWindowId;
        public RectI PreviewRect;

        public int TargetPageIndex;

        public static DropTarget Empty()
        {
            DropTarget t = new DropTarget();
            t.Action = DropAction.None;
            t.TargetMonitorId = null;
            t.TargetWindowId = 0;
            t.PreviewRect = new RectI(0, 0, 0, 0);
            return t;
        }
    }

    public sealed class SyncResult
    {
        public List<WindowPlacement> Placements = new List<WindowPlacement>();
        public HashSet<long> OverflowWindowIds = new HashSet<long>();
    }

    public enum TileDirection { Left, Right, Up, Down }
}
