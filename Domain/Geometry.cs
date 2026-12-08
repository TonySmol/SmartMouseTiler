using System;
using System.Collections.Generic;

namespace SmartMouseTiler
{

    public struct RectI
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;

        public RectI(int left, int top, int right, int bottom)
        {
            Left = left;
            Top = top;
            Right = right;
            Bottom = bottom;
        }

        public static RectI FromXYWH(int x, int y, int width, int height)
        {
            return new RectI(x, y, x + width, y + height);
        }

        public int Width { get { return Right - Left; } }
        public int Height { get { return Bottom - Top; } }
        public long Area { get { return (Width > 0 && Height > 0) ? (long)Width * (long)Height : 0L; } }
        public bool IsEmpty { get { return Width <= 0 || Height <= 0; } }

        public bool Contains(int x, int y)
        {
            return x >= Left && x < Right && y >= Top && y < Bottom;
        }

        public bool ContainsRect(RectI other)
        {
            return !other.IsEmpty &&
                   other.Left >= Left &&
                   other.Top >= Top &&
                   other.Right <= Right &&
                   other.Bottom <= Bottom;
        }

        public bool Intersects(RectI other)
        {
            if (IsEmpty || other.IsEmpty) return false;
            return Left < other.Right && Right > other.Left &&
                   Top < other.Bottom && Bottom > other.Top;
        }

        public bool ApproxEquals(RectI other, int tolerance)
        {
            return Math.Abs(Left - other.Left) <= tolerance &&
                   Math.Abs(Top - other.Top) <= tolerance &&
                   Math.Abs(Right - other.Right) <= tolerance &&
                   Math.Abs(Bottom - other.Bottom) <= tolerance;
        }

        public override string ToString()
        {
            return string.Format("({0},{1},{2}x{3})", Left, Top, Width, Height);
        }
    }

    public struct MonitorSpec
    {
        public string Id;
        public RectI WorkArea;
        public RectI FullBounds;

        public bool IsPrimary;

        public MonitorSpec(string id, RectI workArea, RectI fullBounds)
        {
            Id = id; WorkArea = workArea; FullBounds = fullBounds; IsPrimary = false;
        }

        public MonitorSpec(string id, RectI workArea, RectI fullBounds, bool isPrimary)
        {
            Id = id; WorkArea = workArea; FullBounds = fullBounds; IsPrimary = isPrimary;
        }
    }

    public static class CascadeLayout
    {
        public const int DefaultStep = 24;

        public static int StepFromMetrics(int captionPx, int sizeFramePx, int paddedBorderPx, int dpi)
        {
            if (captionPx < 0) captionPx = 0;
            if (sizeFramePx < 0) sizeFramePx = 0;
            if (paddedBorderPx < 0) paddedBorderPx = 0;
            if (dpi <= 0) dpi = 96;
            long step = (long)(captionPx + sizeFramePx + paddedBorderPx) * dpi / 96;
            if (step < 16) return 16;
            if (step > 64) return 64;
            return (int)step;
        }

        public static List<WindowPlacement> Compute(RectI workArea, List<WindowSpec> windows)
        {
            return Compute(workArea, windows, DefaultStep);
        }

        public static int MaxDepth(RectI workArea, WindowSpec win, int stepPx)
        {
            return MaxDepth(workArea, win.MinWidth, win.MinHeight, stepPx);
        }

        public static int MaxDepth(RectI workArea, int minWidth, int minHeight, int stepPx)
        {
            if (stepPx < 1) stepPx = DefaultStep;
            int minW = minWidth > 1 ? minWidth : 1;
            int minH = minHeight > 1 ? minHeight : 1;
            int byW = (workArea.Width - minW) / stepPx;
            int byH = (workArea.Height - minH) / stepPx;
            int maxD = byW < byH ? byW : byH;
            return maxD < 0 ? -1 : maxD;
        }

        public static int DepthCollisions(RectI workArea, List<WindowPlacement> placements, int stepPx)
        {
            if (placements == null || placements.Count < 2) return 0;
            if (stepPx < 1) stepPx = DefaultStep;
            int unit = int.MaxValue;
            for (int i = 1; i < placements.Count; i++)
            {
                int delta = placements[i].Bounds.Left - placements[i - 1].Bounds.Left;
                if (delta > 0 && delta < unit) unit = delta;
            }
            if (unit == int.MaxValue) unit = stepPx;
            HashSet<int> depths = new HashSet<int>();
            int collisions = 0;
            for (int i = 0; i < placements.Count; i++)
            {
                int d = (placements[i].Bounds.Left - workArea.Left) / unit;
                if (!depths.Add(d)) collisions++;
            }
            return collisions;
        }

        public static List<WindowPlacement> Compute(RectI workArea, List<WindowSpec> windows, int stepPx)
        {
            List<WindowPlacement> placements = new List<WindowPlacement>();
            if (workArea.IsEmpty || windows == null || windows.Count == 0)
                return placements;
            if (stepPx < 1) stepPx = DefaultStep;

            int step = stepPx;
            for (int i = 1; i < windows.Count; i++)
            {
                WindowSpec w = windows[i];
                int minW = w.MinWidth > 1 ? w.MinWidth : 1;
                int minH = w.MinHeight > 1 ? w.MinHeight : 1;
                int byW = (workArea.Width - minW) / i;
                int byH = (workArea.Height - minH) / i;
                int s = byW < byH ? byW : byH;
                if (s < step) step = s;
            }
            if (step < 1) step = 1;

            for (int i = 0; i < windows.Count; i++)
            {
                WindowSpec win = windows[i];
                int off = i * step;
                int w = workArea.Width - off;
                int h = workArea.Height - off;

                if (w < 1) w = 1;
                if (h < 1) h = 1;

                int x = workArea.Left + off; if (x > workArea.Right - w) x = workArea.Right - w;
                int y = workArea.Top + off; if (y > workArea.Bottom - h) y = workArea.Bottom - h;
                placements.Add(new WindowPlacement(win.Id, win.MonitorId, RectI.FromXYWH(x, y, w, h)));
            }

            return placements;
        }
    }
}
