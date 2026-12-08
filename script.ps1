# =======================================================
# 1. ВСТАВЬТЕ ВАШ ИСХОДНЫЙ КОД C# МЕЖДУ КАВЫЧКАМИ @" И "@
# =======================================================
$CSharpCode = @"
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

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
    public sealed class PageWindowSpec
    {
        public bool IsEllipsis;
        public bool EllipsisLeft;
        public int PageIndex = -1;
    }

    public static class PagerModel
    {
        public static int MaxVisible(int pageCount, int slots)
        {
            if (pageCount <= 0 || slots <= 0) return 0;
            if (pageCount <= slots) return pageCount;
            return slots - 1;
        }

        public static int ClampOffset(int pageCount, int firstVisible)
        {
            if (pageCount <= 0) return 0;
            if (firstVisible < 0) return 0;
            if (firstVisible > pageCount - 1) firstVisible = pageCount - 1;
            return firstVisible;
        }

        public static List<PageWindowSpec> Compute(int pageCount, int firstVisible, int slots)
        {
            List<PageWindowSpec> result = new List<PageWindowSpec>();
            if (pageCount <= 0 || slots <= 0) return result;
            if (firstVisible < 0) firstVisible = 0;
            if (firstVisible > pageCount - 1) firstVisible = pageCount - 1;

            if (pageCount <= slots)
            {
                for (int i = 0; i < pageCount; i++)
                    result.Add(new PageWindowSpec { PageIndex = i });
                return result;
            }

            bool hasLeft = firstVisible > 0;
            int room = slots - (hasLeft ? 1 : 0);
            int tail = pageCount - firstVisible;

            if (tail <= room)
            {
                if (hasLeft)
                    result.Add(new PageWindowSpec { IsEllipsis = true, EllipsisLeft = true, PageIndex = firstVisible - 1 });
                for (int i = 0; i < tail; i++)
                    result.Add(new PageWindowSpec { PageIndex = firstVisible + i });
                return result;
            }

            if (room <= 0)
            {
                result.Add(new PageWindowSpec { IsEllipsis = true, EllipsisLeft = hasLeft, PageIndex = firstVisible });
                return result;
            }

            int chipCount = room - 1;
            if (chipCount < 1) chipCount = 1;
            if (hasLeft)
                result.Add(new PageWindowSpec { IsEllipsis = true, EllipsisLeft = true, PageIndex = firstVisible - 1 });
            for (int i = 0; i < chipCount; i++)
                result.Add(new PageWindowSpec { PageIndex = firstVisible + i });
            result.Add(new PageWindowSpec { IsEllipsis = true, PageIndex = firstVisible + chipCount });
            return result;
        }
    }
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
    public sealed class BspNode
    {
        public BspNode Parent;
        public BspNode First;
        public BspNode Second;
        public SplitOrientation Orientation;
        public double Ratio;

        public long WindowId;
        public int MinWidth;
        public int MinHeight;
        public long InsertionSeq;

        public RectI Bounds;

        public bool IsLeaf { get { return First == null && Second == null; } }

        public static BspNode CreateLeaf(long windowId, int minWidth, int minHeight, long seq)
        {
            BspNode n = new BspNode();
            n.WindowId = windowId;
            n.MinWidth = minWidth;
            n.MinHeight = minHeight;
            n.InsertionSeq = seq;
            n.Ratio = 0.5;
            return n;
        }

        public static BspNode CreateSplit(SplitOrientation orientation, double ratio, BspNode first, BspNode second)
        {
            BspNode n = new BspNode();
            n.Orientation = orientation;
            n.Ratio = ratio;
            n.First = first;
            n.Second = second;
            if (first != null) first.Parent = n;
            if (second != null) second.Parent = n;
            return n;
        }

        public BspNode Clone(BspNode parent)
        {
            BspNode copy = new BspNode();
            copy.Parent = parent;
            copy.Orientation = Orientation;
            copy.Ratio = Ratio;
            copy.WindowId = WindowId;
            copy.MinWidth = MinWidth;
            copy.MinHeight = MinHeight;
            copy.InsertionSeq = InsertionSeq;
            copy.Bounds = Bounds;
            if (First != null) copy.First = First.Clone(copy);
            if (Second != null) copy.Second = Second.Clone(copy);
            return copy;
        }
    }

    public sealed partial class BspTree
    {
        public const int DefaultMinTileWidth = 140;

        public const int DefaultMinTileHeight = 100;

        private BspNode root;

        private long nextSeq = 1;

        public BspNode Root { get { return root; } }

        public int Count
        {
            get { return CountLeaves(root); }
        }

        public BspTree Clone()
        {
            BspTree copy = new BspTree();
            copy.nextSeq = nextSeq;
            copy.root = (root != null) ? root.Clone(null) : null;
            return copy;
        }

        public void CopyFrom(BspTree other)
        {
            nextSeq = other.nextSeq;
            root = (other.root != null) ? other.root.Clone(null) : null;
        }

        public bool Contains(long windowId)
        {
            return FindLeaf(root, windowId) != null;
        }

        public BspNode FindLeaf(long windowId)
        {
            return FindLeaf(root, windowId);
        }

        public List<BspNode> GetAllLeaves()
        {
            List<BspNode> list = new List<BspNode>();
            CollectLeaves(root, list);
            return list;
        }

        public void ResetRatios()
        {
            ResetRatiosRecursive(root);
        }

        public bool UpdateMinSize(long windowId, int minWidth, int minHeight)
        {
            BspNode leaf = FindLeaf(root, windowId);
            if (leaf == null) return false;
            int w = SanitizeMinWidth(minWidth);
            int h = SanitizeMinHeight(minHeight);
            if (leaf.MinWidth == w && leaf.MinHeight == h) return false;
            leaf.MinWidth = w;
            leaf.MinHeight = h;
            return true;
        }

        public BspNode FindNearestLeaf(int x, int y, long excludeWindowId, int maxDistance)
        {
            List<BspNode> leaves = GetAllLeaves();
            BspNode best = null;
            long bestDistance = (long)maxDistance * maxDistance + 1;
            for (int i = 0; i < leaves.Count; i++)
            {
                BspNode node = leaves[i];
                if (node.WindowId == excludeWindowId) continue;
                int dx = x < node.Bounds.Left ? node.Bounds.Left - x : (x >= node.Bounds.Right ? x - node.Bounds.Right + 1 : 0);
                int dy = y < node.Bounds.Top ? node.Bounds.Top - y : (y >= node.Bounds.Bottom ? y - node.Bounds.Bottom + 1 : 0);
                long distance = (long)dx * dx + (long)dy * dy;
                if (distance <= (long)maxDistance * maxDistance && (best == null || distance < bestDistance || (distance == bestDistance && node.InsertionSeq < best.InsertionSeq)))
                { best = node; bestDistance = distance; }
            }
            return best;
        }

        public BspNode HitTestLeaf(int x, int y, long excludeWindowId)
        {
            return HitTestLeafRecursive(root, x, y, excludeWindowId);
        }

        private BspNode HitTestLeafRecursive(BspNode node, int x, int y, long excludeWindowId)
        {
            if (node == null) return null;
            if (!node.Bounds.Contains(x, y)) return null;
            if (node.IsLeaf)
            {
                return (node.WindowId == excludeWindowId) ? null : node;
            }
            BspNode hit = HitTestLeafRecursive(node.First, x, y, excludeWindowId);
            if (hit != null) return hit;
            return HitTestLeafRecursive(node.Second, x, y, excludeWindowId);
        }

        private static BspNode FindNearestAncestor(BspNode node, SplitOrientation orientation, bool mustBeInFirstBranch)
        {
            BspNode curr = node;
            while (curr != null && curr.Parent != null)
            {
                BspNode p = curr.Parent;
                if (p.Orientation == orientation)
                {
                    bool isFirst = (p.First == curr);
                    if (isFirst == mustBeInFirstBranch)
                        return p;
                }
                curr = p;
            }
            return null;
        }

        private static BspNode FindLeaf(BspNode node, long windowId)
        {
            if (node == null) return null;
            if (node.IsLeaf) return (node.WindowId == windowId) ? node : null;
            BspNode hit = FindLeaf(node.First, windowId);
            if (hit != null) return hit;
            return FindLeaf(node.Second, windowId);
        }

        private static int CountLeaves(BspNode node)
        {
            if (node == null) return 0;
            if (node.IsLeaf) return 1;
            return CountLeaves(node.First) + CountLeaves(node.Second);
        }

        private static void CollectLeaves(BspNode node, List<BspNode> list)
        {
            if (node == null) return;
            if (node.IsLeaf) { list.Add(node); return; }
            CollectLeaves(node.First, list);
            CollectLeaves(node.Second, list);
        }

        private static void CollectBounds(BspNode node, Dictionary<long, RectI> map)
        {
            if (node == null) return;
            if (node.IsLeaf)
            {
                map[node.WindowId] = node.Bounds;
                return;
            }
            CollectBounds(node.First, map);
            CollectBounds(node.Second, map);
        }

        private static void ResetRatiosRecursive(BspNode node)
        {
            if (node == null || node.IsLeaf) return;
            node.Ratio = 0.5;
            ResetRatiosRecursive(node.First);
            ResetRatiosRecursive(node.Second);
        }

        public static int SanitizeMinWidth(int minWidth)
        {
            return (minWidth > DefaultMinTileWidth) ? minWidth : DefaultMinTileWidth;
        }

        public static int SanitizeMinHeight(int minHeight)
        {
            return (minHeight > DefaultMinTileHeight) ? minHeight : DefaultMinTileHeight;
        }

        private static int ClampInt(int v, int min, int max)
        {
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }
    }
    public sealed partial class BspTree
    {
        public bool TryInsert(long windowId, int minWidth, int minHeight, long preferredTargetId, RectI workArea, int innerGap)
        {
            if (FindLeaf(root, windowId) != null) return true;
            if (workArea.IsEmpty) return false;

            int effMinW = SanitizeMinWidth(minWidth);
            int effMinH = SanitizeMinHeight(minHeight);

            if (effMinW > workArea.Width || effMinH > workArea.Height)
                return false;

            if (root == null)
            {
                root = BspNode.CreateLeaf(windowId, effMinW, effMinH, nextSeq++);
                ComputeBoundsRecursive(root, workArea, innerGap);
                return true;
            }

            ComputeBoundsRecursive(root, workArea, innerGap);

            List<BspNode> candidates = new List<BspNode>();
            BspNode preferred = (preferredTargetId != 0) ? FindLeaf(root, preferredTargetId) : null;
            if (preferred != null) candidates.Add(preferred);
            List<BspNode> others = GetAllLeaves();
            others.Sort(delegate(BspNode a, BspNode b)
            {
                int cmp = b.Bounds.Area.CompareTo(a.Bounds.Area);
                return cmp != 0 ? cmp : a.InsertionSeq.CompareTo(b.InsertionSeq);
            });
            for (int i = 0; i < others.Count; i++) if (others[i] != preferred) candidates.Add(others[i]);

            for (int i = 0; i < candidates.Count; i++)
            {
                BspNode target = candidates[i];
                SplitOrientation primary = (target.Bounds.Width >= target.Bounds.Height)
                    ? SplitOrientation.Vertical
                    : SplitOrientation.Horizontal;
                SplitOrientation secondary = (primary == SplitOrientation.Vertical)
                    ? SplitOrientation.Horizontal
                    : SplitOrientation.Vertical;

                if (TrySplitLeafChecked(target, windowId, effMinW, effMinH, primary, false, workArea, innerGap))
                    return true;
                if (TrySplitLeafChecked(target, windowId, effMinW, effMinH, secondary, false, workArea, innerGap))
                    return true;
            }

            return false;
        }

        public bool TryInsertAtTarget(long windowId, int minWidth, int minHeight, long targetWindowId, SplitOrientation orientation, bool placeFirst, RectI workArea, int innerGap)
        {
            if (FindLeaf(root, windowId) != null) return false;
            if (workArea.IsEmpty) return false;
            int effMinW = SanitizeMinWidth(minWidth);
            int effMinH = SanitizeMinHeight(minHeight);
            if (effMinW > workArea.Width || effMinH > workArea.Height)
                return false;

            if (root == null)
            {
                root = BspNode.CreateLeaf(windowId, effMinW, effMinH, nextSeq++);
                ComputeBoundsRecursive(root, workArea, innerGap);
                return true;
            }

            BspNode target = FindLeaf(root, targetWindowId);
            if (target == null) return false;

            return TrySplitLeafChecked(target, windowId, effMinW, effMinH, orientation, placeFirst, workArea, innerGap);
        }

        private bool TrySplitLeafChecked(BspNode target, long newWindowId, int minW, int minH, SplitOrientation orientation, bool newIsFirst, RectI workArea, int innerGap)
        {
            BspNode parent = target.Parent;
            bool targetWasFirst = (parent != null && parent.First == target);

            BspNode newLeaf = BspNode.CreateLeaf(newWindowId, minW, minH, nextSeq++);
            BspNode split = newIsFirst
                ? BspNode.CreateSplit(orientation, 0.5, newLeaf, target)
                : BspNode.CreateSplit(orientation, 0.5, target, newLeaf);

            split.Parent = parent;
            if (parent == null)
            {
                root = split;
            }
            else if (targetWasFirst)
            {
                parent.First = split;
            }
            else
            {
                parent.Second = split;
            }

            int reqW, reqH;
            GetRequiredMinSize(root, innerGap, out reqW, out reqH);
            if (reqW <= workArea.Width && reqH <= workArea.Height)
            {
                ComputeBoundsRecursive(root, workArea, innerGap);
                return true;
            }

            target.Parent = parent;
            if (parent == null)
            {
                root = target;
            }
            else if (targetWasFirst)
            {
                parent.First = target;
            }
            else
            {
                parent.Second = target;
            }
            return false;
        }
    }
    public sealed partial class BspTree
    {
        public bool Remove(long windowId)
        {
            BspNode leaf = FindLeaf(root, windowId);
            if (leaf == null) return false;

            BspNode parent = leaf.Parent;
            if (parent == null)
            {
                root = null;
                return true;
            }

            BspNode sibling = (parent.First == leaf) ? parent.Second : parent.First;
            BspNode grandParent = parent.Parent;

            sibling.Parent = grandParent;
            if (grandParent == null)
            {
                root = sibling;
            }
            else if (grandParent.First == parent)
            {
                grandParent.First = sibling;
            }
            else
            {
                grandParent.Second = sibling;
            }

            return true;
        }

        public bool SwapLeaves(long idA, long idB)
        {
            if (idA == idB) return false;
            BspNode a = FindLeaf(root, idA);
            BspNode b = FindLeaf(root, idB);
            if (a == null || b == null) return false;

            SwapLeafPayloads(a, b);
            return true;
        }

        public static void SwapLeafPayloads(BspNode a, BspNode b)
        {
            long tmpId = a.WindowId;
            int tmpMinW = a.MinWidth;
            int tmpMinH = a.MinHeight;
            long tmpSeq = a.InsertionSeq;

            a.WindowId = b.WindowId;
            a.MinWidth = b.MinWidth;
            a.MinHeight = b.MinHeight;
            a.InsertionSeq = b.InsertionSeq;

            b.WindowId = tmpId;
            b.MinWidth = tmpMinW;
            b.MinHeight = tmpMinH;
            b.InsertionSeq = tmpSeq;
        }

        public List<long> EnforceBudget(RectI workArea, int innerGap)
        {
            List<long> evicted = new List<long>();
            if (root == null) return evicted;
            if (workArea.IsEmpty)
            {
                List<BspNode> all = GetAllLeaves();
                for (int i = 0; i < all.Count; i++) evicted.Add(all[i].WindowId);
                root = null;
                return evicted;
            }

            while (root != null)
            {
                int reqW, reqH;
                GetRequiredMinSize(root, innerGap, out reqW, out reqH);
                if (reqW <= workArea.Width && reqH <= workArea.Height)
                    break;

                if (TryFlipAnySplitToFit(root, workArea, innerGap))
                    break;

                List<BspNode> leaves = GetAllLeaves();
                BspNode victim = null;
                for (int i = 0; i < leaves.Count; i++)
                {
                    if (leaves[i].MinWidth > workArea.Width || leaves[i].MinHeight > workArea.Height)
                    {
                        victim = leaves[i];
                        break;
                    }
                }
                if (victim == null)
                {
                    victim = leaves[0];
                    for (int i = 1; i < leaves.Count; i++)
                    {
                        if (leaves[i].InsertionSeq > victim.InsertionSeq)
                            victim = leaves[i];
                    }
                }

                evicted.Add(victim.WindowId);
                Remove(victim.WindowId);
            }

            return evicted;
        }

        private bool TryFlipAnySplitToFit(BspNode node, RectI workArea, int innerGap)
        {
            if (node == null || node.IsLeaf) return false;

            SplitOrientation orig = node.Orientation;
            node.Orientation = (orig == SplitOrientation.Vertical)
                ? SplitOrientation.Horizontal
                : SplitOrientation.Vertical;

            int reqW, reqH;
            GetRequiredMinSize(root, innerGap, out reqW, out reqH);
            if (reqW <= workArea.Width && reqH <= workArea.Height)
                return true;

            node.Orientation = orig;
            if (TryFlipAnySplitToFit(node.First, workArea, innerGap)) return true;
            if (TryFlipAnySplitToFit(node.Second, workArea, innerGap)) return true;
            return false;
        }
    }
    public sealed partial class BspTree
    {
        public bool ApplyEdgeResize(long windowId, RectI oldRect, RectI newRect, RectI workArea, int innerGap)
        {
            BspNode leaf = FindLeaf(root, windowId);
            if (leaf == null || root == null) return false;

            ComputeBoundsRecursive(root, workArea, innerGap);
            bool changed = false;

            const int edgeThreshold = 1;
            bool leftMoved = Math.Abs(newRect.Left - oldRect.Left) > edgeThreshold;
            bool rightMoved = Math.Abs(newRect.Right - oldRect.Right) > edgeThreshold;
            bool topMoved = Math.Abs(newRect.Top - oldRect.Top) > edgeThreshold;
            bool bottomMoved = Math.Abs(newRect.Bottom - oldRect.Bottom) > edgeThreshold;

            if (leftMoved && rightMoved && Math.Abs(newRect.Width - oldRect.Width) <= edgeThreshold)
            {
                leftMoved = false;
                rightMoved = false;
            }
            if (topMoved && bottomMoved && Math.Abs(newRect.Height - oldRect.Height) <= edgeThreshold)
            {
                topMoved = false;
                bottomMoved = false;
            }

            if (rightMoved) LocalizeAlignedBoundary(leaf, SplitOrientation.Vertical, true, innerGap);
            if (leftMoved) LocalizeAlignedBoundary(leaf, SplitOrientation.Vertical, false, innerGap);
            if (bottomMoved) LocalizeAlignedBoundary(leaf, SplitOrientation.Horizontal, true, innerGap);
            if (topMoved) LocalizeAlignedBoundary(leaf, SplitOrientation.Horizontal, false, innerGap);
            ComputeBoundsRecursive(root, workArea, innerGap);

            if (rightMoved)
            {
                BspNode anc = FindNearestAncestor(leaf, SplitOrientation.Vertical, true);
                if (anc != null)
                {
                    if (AdjustSplitRatio(anc, newRect.Right - anc.Bounds.Left, anc.Bounds.Width, innerGap, true))
                        changed = true;
                }
            }
            if (leftMoved)
            {
                BspNode anc = FindNearestAncestor(leaf, SplitOrientation.Vertical, false);
                if (anc != null)
                {
                    if (AdjustSplitRatio(anc, newRect.Left - anc.Bounds.Left - innerGap, anc.Bounds.Width, innerGap, true))
                        changed = true;
                }
            }
            if (bottomMoved)
            {
                BspNode anc = FindNearestAncestor(leaf, SplitOrientation.Horizontal, true);
                if (anc != null)
                {
                    if (AdjustSplitRatio(anc, newRect.Bottom - anc.Bounds.Top, anc.Bounds.Height, innerGap, false))
                        changed = true;
                }
            }
            if (topMoved)
            {
                BspNode anc = FindNearestAncestor(leaf, SplitOrientation.Horizontal, false);
                if (anc != null)
                {
                    if (AdjustSplitRatio(anc, newRect.Top - anc.Bounds.Top - innerGap, anc.Bounds.Height, innerGap, false))
                        changed = true;
                }
            }

            if (changed)
            {
                ComputeBoundsRecursive(root, workArea, innerGap);
            }
            return changed;
        }

        private void LocalizeAlignedBoundary(BspNode leaf, SplitOrientation axis, bool first, int gap)
        {
            BspNode split = FindNearestAncestor(leaf, axis, first);
            if (split == null || split.First == null || split.Second == null) return;
            BspNode a = split.First, b = split.Second;
            SplitOrientation cross = axis == SplitOrientation.Vertical ? SplitOrientation.Horizontal : SplitOrientation.Vertical;
            if (a.IsLeaf || b.IsLeaf || a.Orientation != cross || b.Orientation != cross ||
                !a.First.IsLeaf || !a.Second.IsLeaf || !b.First.IsLeaf || !b.Second.IsLeaf) return;
            int edgeA = cross == SplitOrientation.Horizontal ? a.First.Bounds.Bottom : a.First.Bounds.Right;
            int edgeB = cross == SplitOrientation.Horizontal ? b.First.Bounds.Bottom : b.First.Bounds.Right;
            if (edgeA != edgeB) return;
            int axisSpan = axis == SplitOrientation.Vertical ? split.Bounds.Width : split.Bounds.Height;
            int firstExtent = axis == SplitOrientation.Vertical ? a.Bounds.Width : a.Bounds.Height;
            if (axisSpan <= gap) return;
            double axisRatio = (double)firstExtent / (axisSpan - gap);
            int span = cross == SplitOrientation.Horizontal ? split.Bounds.Height : split.Bounds.Width;
            int extent = cross == SplitOrientation.Horizontal ? a.First.Bounds.Height : a.First.Bounds.Width;
            if (span <= gap) return;
            BspNode aa = a.First, ab = a.Second, ba = b.First, bb = b.Second;
            split.Orientation = cross; split.Ratio = (double)extent / (span - gap);
            a.Orientation = axis; b.Orientation = axis; a.Ratio = axisRatio; b.Ratio = axisRatio;
            a.First = aa; a.Second = ba; aa.Parent = a; ba.Parent = a;
            b.First = ab; b.Second = bb; ab.Parent = b; bb.Parent = b;
        }

        private bool AdjustSplitRatio(BspNode split, int desiredFirstSize, int totalSize, int innerGap, bool isVertical)
        {
            int effectiveGap = (totalSize - innerGap >= 2) ? innerGap : 0;
            int avail = totalSize - effectiveGap;
            if (avail <= 0) return false;

            int minFirstW, minFirstH, minSecondW, minSecondH;
            GetRequiredMinSize(split.First, innerGap, out minFirstW, out minFirstH);
            GetRequiredMinSize(split.Second, innerGap, out minSecondW, out minSecondH);

            int minFirst = isVertical ? minFirstW : minFirstH;
            int minSecond = isVertical ? minSecondW : minSecondH;

            int maxFirst = avail - minSecond;
            if (maxFirst < minFirst) return false;

            int clampedFirst = ClampInt(desiredFirstSize, minFirst, maxFirst);
            double newRatio = (double)clampedFirst / (double)avail;
            if (Math.Abs(newRatio - split.Ratio) < 0.0005) return false;

            split.Ratio = newRatio;
            return true;
        }

        public Dictionary<long, RectI> ComputeLayout(RectI workArea, int innerGap)
        {
            Dictionary<long, RectI> result = new Dictionary<long, RectI>();
            if (root == null || workArea.IsEmpty) return result;

            int requiredW, requiredH;
            GetRequiredMinSize(root, Math.Max(0, innerGap), out requiredW, out requiredH);
            if (requiredW > workArea.Width || requiredH > workArea.Height) return result;

            ComputeBoundsRecursive(root, workArea, innerGap);
            CollectBounds(root, result);
            return result;
        }

        public void GetRequiredMinSize(BspNode node, int innerGap, out int minW, out int minH)
        {
            if (node == null)
            {
                minW = 0;
                minH = 0;
                return;
            }
            if (node.IsLeaf)
            {
                minW = node.MinWidth;
                minH = node.MinHeight;
                return;
            }

            int fw, fh, sw, sh;
            GetRequiredMinSize(node.First, innerGap, out fw, out fh);
            GetRequiredMinSize(node.Second, innerGap, out sw, out sh);

            if (node.Orientation == SplitOrientation.Vertical)
            {
                minW = fw + sw + innerGap;
                minH = Math.Max(fh, sh);
            }
            else
            {
                minW = Math.Max(fw, sw);
                minH = fh + sh + innerGap;
            }
        }

        private void ComputeBoundsRecursive(BspNode node, RectI area, int innerGap)
        {
            if (node == null) return;
            node.Bounds = area;

            if (node.IsLeaf) return;

            int minFW, minFH, minSW, minSH;
            GetRequiredMinSize(node.First, innerGap, out minFW, out minFH);
            GetRequiredMinSize(node.Second, innerGap, out minSW, out minSH);

            if (node.Orientation == SplitOrientation.Vertical)
            {
                int gap, firstW, secondW;
                SplitSizes(area.Width, node.Ratio, innerGap, minFW, minSW, out gap, out firstW, out secondW);

                RectI firstRect = RectI.FromXYWH(area.Left, area.Top, firstW, area.Height);
                RectI secondRect = RectI.FromXYWH(area.Left + firstW + gap, area.Top, secondW, area.Height);

                ComputeBoundsRecursive(node.First, firstRect, innerGap);
                ComputeBoundsRecursive(node.Second, secondRect, innerGap);
            }
            else
            {
                int gap, firstH, secondH;
                SplitSizes(area.Height, node.Ratio, innerGap, minFH, minSH, out gap, out firstH, out secondH);

                RectI firstRect = RectI.FromXYWH(area.Left, area.Top, area.Width, firstH);
                RectI secondRect = RectI.FromXYWH(area.Left, area.Top + firstH + gap, area.Width, secondH);

                ComputeBoundsRecursive(node.First, firstRect, innerGap);
                ComputeBoundsRecursive(node.Second, secondRect, innerGap);
            }
        }

        internal static void SplitSizes(int total, double ratio, int innerGap, int minFirst, int minSecond, out int gap, out int first, out int second)
        {
            gap = (total - innerGap >= 2) ? innerGap : 0;
            int avail = total - gap;
            int f;
            if (avail <= 2) f = Math.Max(1, avail / 2);
            else if (minFirst + minSecond <= avail)
            {
                f = ClampInt((int)Math.Round(avail * ratio), minFirst, avail - minSecond);
            }
            else
            {

                int minSum = Math.Max(1, minFirst + minSecond);
                int prop = (int)Math.Round((double)avail * (double)minFirst / (double)minSum);
                f = ClampInt(prop, 1, avail - 1);
            }
            first = f;
            second = avail - f;
        }
    }
    public sealed partial class WorkspaceManager
    {
        private Dictionary<string, BspTree> trees = new Dictionary<string, BspTree>(StringComparer.OrdinalIgnoreCase);

        private Dictionary<string, MonitorSpec> monitors = new Dictionary<string, MonitorSpec>(StringComparer.OrdinalIgnoreCase);

        private Dictionary<long, string> windowMonitor = new Dictionary<long, string>();

        private Dictionary<long, WindowState> windowStates = new Dictionary<long, WindowState>();

        private Dictionary<long, int> windowProcessIds = new Dictionary<long, int>();

        private Dictionary<string, BspTree> undoTrees;

        private Dictionary<long, string> undoOwnership;

        private Dictionary<long, int> undoIdentities;

        public bool ReflowOnMinimize;

        public bool TileMaximized;

        private int layoutGeneration;

        public int LayoutGeneration { get { return layoutGeneration; } }

        public static int NextGap(int gap)
        {
            switch (gap) { case 0: return 4; case 4: return 6; case 6: return 8; case 8: return 12; default: return 0; }
        }

        public int OuterGap = 4;

        public int InnerGap = 6;

        public const int PageEdgeBandPx = 40;

        public RectI GetEffectiveArea(RectI workArea)
        {
            int pad = OuterGap;
            if (pad <= 0) return workArea;
            if (workArea.Width <= pad * 2 + BspTree.DefaultMinTileWidth ||
                workArea.Height <= pad * 2 + BspTree.DefaultMinTileHeight)
            {
                return workArea;
            }
            return new RectI(workArea.Left + pad, workArea.Top + pad, workArea.Right - pad, workArea.Bottom - pad);
        }

        public void ResetAllRatios()
        {
            layoutGeneration++;
            foreach (BspTree tree in trees.Values)
            {
                tree.ResetRatios();
            }
            ResetRibbonRatios();
        }

        public void RemoveWindow(long windowId)
        {
            layoutGeneration++;
            string monitorId;
            BspTree tree;
            if (windowMonitor.TryGetValue(windowId, out monitorId) && trees.TryGetValue(monitorId, out tree)) tree.Remove(windowId);
            windowMonitor.Remove(windowId);
            windowStates.Remove(windowId);
            windowProcessIds.Remove(windowId);
            CascadeRemove(windowId);
            RibbonRemoveWindow(windowId);
        }

        internal List<WindowSpec> GetParkedSnapshot()
        {
            List<WindowSpec> result = new List<WindowSpec>();
            foreach (KeyValuePair<long, string> item in windowMonitor)
            {
                BspTree tree; BspNode leaf; int pid;
                if (!trees.TryGetValue(item.Value, out tree)) continue;
                leaf = tree.FindLeaf(item.Key);
                if (leaf == null) continue;
                windowProcessIds.TryGetValue(item.Key, out pid);
                result.Add(new WindowSpec(item.Key, item.Value, leaf.MinWidth, leaf.MinHeight, leaf.Bounds, WindowState.Cloaked, pid));
            }
            return result;
        }

        private int VisibleCount(BspNode node)
        {
            if (node == null) return 0;
            WindowState state;
            if (node.IsLeaf) return windowStates.TryGetValue(node.WindowId, out state) && state == WindowState.Minimized ? 0 : 1;
            return VisibleCount(node.First) + VisibleCount(node.Second);
        }

        public bool IsWindowParked(long windowId)
        {
            WindowState spec;
            if (!windowStates.TryGetValue(windowId, out spec)) return false;
            return spec == WindowState.Minimized || spec == WindowState.Cloaked ||
                   spec == WindowState.Hung || spec == WindowState.Foreign;
        }

        public int TilingVisibleCount(string monitorId)
        {
            BspTree tree;
            if (monitorId == null || !trees.TryGetValue(monitorId, out tree)) return 0;
            int n = 0;
            List<BspNode> leaves = tree.GetAllLeaves();
            for (int i = 0; i < leaves.Count; i++)
            {
                WindowState st;
                if (windowStates.TryGetValue(leaves[i].WindowId, out st) && st == WindowState.Normal) n++;
            }
            return n;
        }

        public long FindNeighbor(long windowId, TileDirection direction)
        {
            RectI source; string monitorId;
            if (!TryGetTileBounds(windowId, out source) || !windowMonitor.TryGetValue(windowId, out monitorId)) return 0;
            BspTree tree; if (!trees.TryGetValue(monitorId, out tree)) return 0;
            long best = 0; long bestPrimary = long.MaxValue; long bestSecondary = long.MaxValue;
            tree = DisplayTree(tree);
            MonitorSpec monitor; if (monitors.TryGetValue(monitorId, out monitor)) tree.ComputeLayout(GetEffectiveArea(monitor.WorkArea), InnerGap);
            List<BspNode> leaves = tree.GetAllLeaves();
            for (int i=0;i<leaves.Count;i++)
            {
                BspNode node=leaves[i]; if(node.WindowId==windowId || IsWindowParked(node.WindowId))continue;
                RectI r=node.Bounds; int primary,secondary;
                if(direction==TileDirection.Left){if(r.Right>source.Left)continue;primary=source.Left-r.Right;secondary=Math.Abs((r.Top+r.Bottom)-(source.Top+source.Bottom));}
                else if(direction==TileDirection.Right){if(r.Left<source.Right)continue;primary=r.Left-source.Right;secondary=Math.Abs((r.Top+r.Bottom)-(source.Top+source.Bottom));}
                else if(direction==TileDirection.Up){if(r.Bottom>source.Top)continue;primary=source.Top-r.Bottom;secondary=Math.Abs((r.Left+r.Right)-(source.Left+source.Right));}
                else {if(r.Top<source.Bottom)continue;primary=r.Top-source.Bottom;secondary=Math.Abs((r.Left+r.Right)-(source.Left+source.Right));}
                if(primary<bestPrimary || (primary==bestPrimary && secondary<bestSecondary)){best=node.WindowId;bestPrimary=primary;bestSecondary=secondary;}
            }
            return best;
        }

        public void RefreshMonitors(List<MonitorSpec> fresh)
        {
            if (fresh == null) return;
            Dictionary<string, MonitorSpec> monMap = new Dictionary<string, MonitorSpec>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < fresh.Count; i++)
            {
                if (!string.IsNullOrEmpty(fresh[i].Id) && !fresh[i].WorkArea.IsEmpty) monMap[fresh[i].Id] = fresh[i];
            }
            if (monMap.Count > 0) monitors = monMap;
        }

        internal List<MonitorSpec> MonitorsByGeometry()
        {
            List<MonitorSpec> list = new List<MonitorSpec>(monitors.Values);
            list.Sort(delegate(MonitorSpec a, MonitorSpec b)
            {
                int cmp = a.FullBounds.Left.CompareTo(b.FullBounds.Left);
                if (cmp == 0) cmp = a.FullBounds.Top.CompareTo(b.FullBounds.Top);
                return cmp == 0 ? string.CompareOrdinal(a.Id, b.Id) : cmp;
            });
            return list;
        }

        public bool ContainsWindow(long windowId)
        {
            return windowMonitor.ContainsKey(windowId);
        }

        public bool TryGetWindowState(long windowId, out WindowState state)
        {
            return windowStates.TryGetValue(windowId, out state);
        }

        public bool TryGetMonitorId(long windowId, out string monitorId)
        {
            return windowMonitor.TryGetValue(windowId, out monitorId);
        }

        public bool TryGetTileBounds(long windowId, out RectI bounds)
        {
            string monId;
            if (windowMonitor.TryGetValue(windowId, out monId))
            {
                BspTree tree;
                if (trees.TryGetValue(monId, out tree))
                {
                    BspNode leaf = tree.FindLeaf(windowId);
                    if (leaf != null)
                    {
                        if (!IsWindowParked(windowId))
                        {
                            MonitorSpec monitor;
                            if (monitors.TryGetValue(monId, out monitor))
                            {
                                Dictionary<long, RectI> displayed = DisplayTree(tree).ComputeLayout(GetEffectiveArea(monitor.WorkArea), InnerGap);
                                if (displayed.TryGetValue(windowId, out bounds)) return true;
                            }
                        }
                        bounds = leaf.Bounds;
                        return true;
                    }
                }
            }
            bounds = new RectI(0, 0, 0, 0);
            return false;
        }

        public List<WindowPlacement> ComputeAllCurrentTilingPlacements()
        {
            List<WindowPlacement> list = new List<WindowPlacement>();
            foreach (KeyValuePair<string, MonitorSpec> kv in monitors)
            {
                BspTree tree;
                if (!trees.TryGetValue(kv.Key, out tree) || tree.Root == null) continue;
                RectI effArea = GetEffectiveArea(kv.Value.WorkArea);
                List<long> evicted = tree.EnforceBudget(effArea, InnerGap);
                if (evicted.Count > 0) layoutGeneration++;
                for (int i = 0; i < evicted.Count; i++)
                {
                    windowMonitor.Remove(evicted[i]);
                    windowStates.Remove(evicted[i]);

                    windowProcessIds.Remove(evicted[i]);
                }
                Dictionary<long, RectI> layout = DisplayTree(tree).ComputeLayout(effArea, InnerGap);
                foreach (KeyValuePair<long, RectI> cell in layout)
                {
                    WindowState spec;
                    if (windowStates.TryGetValue(cell.Key, out spec) && spec != WindowState.Normal) continue;
                    list.Add(new WindowPlacement(cell.Key, kv.Key, cell.Value));
                }
            }
            return list;
        }

        private BspTree GetOrCreateTree(string monitorId)
        {
            BspTree tree;
            if (!trees.TryGetValue(monitorId, out tree))
            {
                tree = new BspTree();
                trees[monitorId] = tree;
            }
            return tree;
        }
    }
    public sealed partial class WorkspaceManager
    {
        public SyncResult SyncTiling(List<MonitorSpec> liveMonitors, List<WindowSpec> liveWindows, long focusedWindowId)
        {
            SyncResult result = new SyncResult();
            layoutGeneration++;

            SyncShell(liveMonitors, liveWindows);

            List<string> staleMonIds = new List<string>();
            foreach (string monId in trees.Keys)
            {
                if (!monitors.ContainsKey(monId)) staleMonIds.Add(monId);
            }
            for (int i = 0; i < staleMonIds.Count; i++)
                {
                    BspTree stale;
                    if (trees.TryGetValue(staleMonIds[i], out stale))
                    {
                        List<BspNode> leaves = stale.GetAllLeaves();
                        for (int j = 0; j < leaves.Count; j++)
                        {
                            windowMonitor.Remove(leaves[j].WindowId);
                            windowStates.Remove(leaves[j].WindowId);
                            windowProcessIds.Remove(leaves[j].WindowId);
                        }
                    }
                    trees.Remove(staleMonIds[i]);

                }

            Dictionary<long, WindowSpec> liveMap = new Dictionary<long, WindowSpec>();
            for (int i = 0; i < liveWindows.Count; i++)
            {
                WindowSpec w = liveWindows[i];
                if (!string.IsNullOrEmpty(w.MonitorId) && monitors.ContainsKey(w.MonitorId))
                {
                    liveMap[w.Id] = w;
                }
                else
                {
                    string previousMonitor; int previousPid;
                    if (windowMonitor.TryGetValue(w.Id, out previousMonitor) && monitors.ContainsKey(previousMonitor) &&
                        (!windowProcessIds.TryGetValue(w.Id, out previousPid) || previousPid == 0 || w.ProcessId == 0 || previousPid == w.ProcessId))
                    {
                        w.MonitorId = previousMonitor; w.State = WindowState.Cloaked;
                        liveMap[w.Id] = w;
                    }
                }
            }

            List<long> toRemove = new List<long>();
            foreach (KeyValuePair<long, string> kv in windowMonitor)
            {
                WindowSpec live;
                if (!liveMap.TryGetValue(kv.Key, out live)) continue;
                bool moved = !string.Equals(live.MonitorId, kv.Value, StringComparison.OrdinalIgnoreCase);
                if (!moved) continue;
                BspTree rememberedTree;
                trees.TryGetValue(kv.Value, out rememberedTree);
                if (rememberedTree != null && rememberedTree.Contains(kv.Key)) toRemove.Add(kv.Key);
            }
            for (int i = 0; i < toRemove.Count; i++)
            {
                long id = toRemove[i];
                string oldMon = windowMonitor[id];
                BspTree oldTree;
                if (trees.TryGetValue(oldMon, out oldTree)) oldTree.Remove(id);
                windowMonitor.Remove(id);
                windowStates.Remove(id);
                windowProcessIds.Remove(id);

            }

            List<long> staleIds = new List<long>();
            foreach (long id in windowProcessIds.Keys) if (!liveMap.ContainsKey(id)) staleIds.Add(id);
            foreach (long id in staleIds) windowProcessIds.Remove(id);

            foreach (KeyValuePair<long, WindowSpec> kv in liveMap)
            {
                string monId;
                if (windowMonitor.TryGetValue(kv.Key, out monId))
                {
                    BspTree tree;
                    if (trees.TryGetValue(monId, out tree))
                    {
                        if (kv.Value.State == WindowState.Normal) tree.UpdateMinSize(kv.Key, kv.Value.MinWidth, kv.Value.MinHeight);
                    }
                    windowStates[kv.Key] = kv.Value.State;
                    if (kv.Value.ProcessId != 0) windowProcessIds[kv.Key] = kv.Value.ProcessId;
                }
            }

            foreach (KeyValuePair<string, BspTree> kv in trees)
            {
                MonitorSpec mon;
                if (!monitors.TryGetValue(kv.Key, out mon)) continue;
                RectI effArea = GetEffectiveArea(mon.WorkArea);
                List<long> evicted = kv.Value.EnforceBudget(effArea, InnerGap);
                for (int i = 0; i < evicted.Count; i++)
                {
                    long evId = evicted[i];
                    windowMonitor.Remove(evId);
                    windowStates.Remove(evId);
                    windowProcessIds.Remove(evId);
                    result.OverflowWindowIds.Add(evId);
                }
            }

            List<WindowSpec> enrollmentOrder = new List<WindowSpec>();
            bool focusIsNew = false;
            for (int i = 0; i < liveWindows.Count; i++)
                if (liveWindows[i].Id == focusedWindowId && !windowMonitor.ContainsKey(liveWindows[i].Id) &&
                    liveMap.ContainsKey(liveWindows[i].Id) &&
                    (liveWindows[i].State == WindowState.Normal || (liveWindows[i].State == WindowState.Maximized && TileMaximized))) focusIsNew = true;
            if (focusIsNew)
                for (int i = 0; i < liveWindows.Count; i++) if (liveWindows[i].Id == focusedWindowId) enrollmentOrder.Add(liveWindows[i]);
            for (int i = 0; i < liveWindows.Count; i++)
                if (!focusIsNew || liveWindows[i].Id != focusedWindowId) enrollmentOrder.Add(liveWindows[i]);
            Dictionary<string, long> lastNewWindowByMonitor = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < enrollmentOrder.Count; i++)
            {
                WindowSpec win = enrollmentOrder[i];
                if (!liveMap.ContainsKey(win.Id)) continue;
                if (windowMonitor.ContainsKey(win.Id))
                {

                    string rememberedMon = windowMonitor[win.Id];
                    BspTree rememberedTree;
                    bool treeMember = trees.TryGetValue(rememberedMon, out rememberedTree) && rememberedTree.Contains(win.Id);
                    if (treeMember) continue;
                    if (monitors.ContainsKey(rememberedMon)) win.MonitorId = rememberedMon;

                    if (win.State != WindowState.Normal && !(win.State == WindowState.Maximized && TileMaximized)) continue;
                    windowMonitor.Remove(win.Id);
                }
                if (win.State != WindowState.Normal && !(win.State == WindowState.Maximized && TileMaximized)) continue;
                if (result.OverflowWindowIds.Contains(win.Id)) continue;

                BspTree tree = GetOrCreateTree(win.MonitorId);
                RectI effArea = GetEffectiveArea(monitors[win.MonitorId].WorkArea);
                long targetFocus;
                if (!lastNewWindowByMonitor.TryGetValue(win.MonitorId, out targetFocus))
                {
                    targetFocus = 0;
                    string focusMon;
                    if (win.Id != focusedWindowId && focusedWindowId != 0 &&
                        windowMonitor.TryGetValue(focusedWindowId, out focusMon) &&
                        string.Equals(focusMon, win.MonitorId, StringComparison.OrdinalIgnoreCase)) targetFocus = focusedWindowId;
                }

                if (tree.TryInsert(win.Id, win.MinWidth, win.MinHeight, targetFocus, effArea, InnerGap))
                {
                    windowMonitor[win.Id] = win.MonitorId;
                    windowStates[win.Id] = win.State;
                    windowProcessIds[win.Id] = win.ProcessId;

                    lastNewWindowByMonitor[win.MonitorId] = win.Id;
                }
                else
                {
                    result.OverflowWindowIds.Add(win.Id);
                }
            }

            result.Placements = ComputeAllCurrentTilingPlacements();

            return result;
        }

        private void SyncShell(List<MonitorSpec> liveMonitors, List<WindowSpec> liveWindows)
        {

            Dictionary<string, MonitorSpec> monMap = new Dictionary<string, MonitorSpec>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < liveMonitors.Count; i++)
            {
                if (!string.IsNullOrEmpty(liveMonitors[i].Id) && !liveMonitors[i].WorkArea.IsEmpty) monMap[liveMonitors[i].Id] = liveMonitors[i];
            }
            monitors = monMap;

            HashSet<long> liveIds = new HashSet<long>();
            for (int i = 0; i < liveWindows.Count; i++) liveIds.Add(liveWindows[i].Id);

            PagePruneDead(liveIds);
            HashSet<long> dead = new HashSet<long>();
            CollectDeadIds(windowMonitor.Keys, liveIds, dead);
            CollectDeadIds(windowStates.Keys, liveIds, dead);
            CollectDeadIds(windowProcessIds.Keys, liveIds, dead);
            CollectDeadIds(cascadeSpecs.Keys, liveIds, dead);
            CollectDeadCascadeStackIds(liveIds, dead);
            foreach (long id in dead) RemoveWindowEverywhere(id);

            for (int i = 0; i < liveWindows.Count; i++)
            {
                WindowSpec win = liveWindows[i];
                int previousPid;
                if (windowProcessIds.TryGetValue(win.Id, out previousPid) && previousPid != win.ProcessId)
                    RemoveWindowEverywhere(win.Id);
            }

            MigrateDeadCascadeStacks(CascadeChain());
        }

        private static void CollectDeadIds(IEnumerable<long> keys, HashSet<long> liveIds, HashSet<long> dead)
        {
            foreach (long id in keys) if (!liveIds.Contains(id)) dead.Add(id);
        }

        private void CollectDeadCascadeStackIds(HashSet<long> liveIds, HashSet<long> dead)
        {
            foreach (KeyValuePair<string, List<long>> kv in cascadeStacks)
                for (int i = 0; i < kv.Value.Count; i++)
                    if (!liveIds.Contains(kv.Value[i])) dead.Add(kv.Value[i]);
        }

        private void RemoveWindowEverywhere(long id)
        {
            foreach (KeyValuePair<string, BspTree> kv in trees) kv.Value.Remove(id);
            RibbonRemoveWindow(id);
            windowMonitor.Remove(id);
            windowStates.Remove(id);
            windowProcessIds.Remove(id);
            CascadeRemove(id);
        }
    }
    public sealed partial class WorkspaceManager
    {

        private Dictionary<string, List<long>> cascadeStacks = new Dictionary<string, List<long>>(StringComparer.OrdinalIgnoreCase);

        private Dictionary<long, WindowSpec> cascadeSpecs = new Dictionary<long, WindowSpec>();

        private int lastCascadeDepthCollisions;

        private long suppressLiftOnce;

        private Dictionary<long, string> cascadeLastSeenMon = new Dictionary<long, string>(16);

        public int LastCascadeDepthCollisions { get { return lastCascadeDepthCollisions; } }

        public List<WindowPlacement> ComputeCascade(List<MonitorSpec> liveMonitors, List<WindowSpec> liveWindows)
        {
            return ComputeCascade(liveMonitors, liveWindows, 0, CascadeLayout.DefaultStep);
        }

        public List<WindowPlacement> ComputeCascade(List<MonitorSpec> liveMonitors, List<WindowSpec> liveWindows, long focusedWindowId, int stepPx)
        {

            SyncShell(liveMonitors, liveWindows);
            for (int i = 0; i < liveWindows.Count; i++)
            {
                WindowSpec win = liveWindows[i];
                windowProcessIds[win.Id] = win.ProcessId;
                windowStates[win.Id] = win.State;
                cascadeSpecs[win.Id] = win;

                if (IsCascadeEnrolled(win.Id)) windowMonitor[win.Id] = CascadeHomeOf(win.Id);
            }

            ReconcileCascadeHomes(liveWindows);

            for (int i = 0; i < liveWindows.Count; i++)
            {
                if (IsCascadeEnrolled(liveWindows[i].Id)) cascadeLastSeenMon[liveWindows[i].Id] = liveWindows[i].MonitorId;
            }

            if (focusedWindowId != 0 && focusedWindowId != suppressLiftOnce) CascadeMoveToFront(focusedWindowId);
            suppressLiftOnce = 0;

            List<MonitorSpec> chain = CascadeChain();
            MigrateDeadCascadeStacks(chain);
            EnrollNewCards(liveWindows, chain, stepPx);
            return LayoutCascade(stepPx);
        }

        public List<WindowPlacement> ComputeCascadeCurrent(int stepPx)
        {
            return LayoutCascade(stepPx);
        }

        public long CascadeRotate(string monitorId, int direction)
        {
            List<long> stack;
            if (string.IsNullOrEmpty(monitorId) || !cascadeStacks.TryGetValue(monitorId, out stack)) return 0;
            List<int> vis = new List<int>();
            for (int i = 0; i < stack.Count; i++)
            {
                WindowState st;
                if (windowStates.TryGetValue(stack[i], out st) && st == WindowState.Normal) vis.Add(i);
            }
            if (vis.Count < 2) return 0;
            List<long> cards = new List<long>(vis.Count);
            for (int j = 0; j < vis.Count; j++) cards.Add(stack[vis[j]]);
            List<long> rotated;
            if (direction > 0)
            {
                rotated = new List<long>(cards.Count);
                rotated.Add(cards[cards.Count - 1]);
                for (int j = 0; j < cards.Count - 1; j++) rotated.Add(cards[j]);
            }
            else
            {
                rotated = cards.GetRange(1, cards.Count - 1);
                rotated.Add(cards[0]);
            }
            for (int j = 0; j < vis.Count; j++) stack[vis[j]] = rotated[j];
            return rotated[rotated.Count - 1];
        }

        public bool CascadeMoveToFront(long id)
        {
            foreach (KeyValuePair<string, List<long>> kv in cascadeStacks)
            {
                int i = kv.Value.IndexOf(id);
                if (i < 0) continue;
                if (i != kv.Value.Count - 1) { kv.Value.RemoveAt(i); kv.Value.Add(id); }
                return true;
            }
            return false;
        }

        public bool CascadeSetHome(long id, string targetMonitorId)
        {
            if (string.IsNullOrEmpty(targetMonitorId)) return false;
            string sourceMon = null;
            foreach (KeyValuePair<string, List<long>> kv in cascadeStacks)
            {
                if (kv.Value.IndexOf(id) < 0) continue;
                sourceMon = kv.Key;
                break;
            }
            if (sourceMon == null) return false;
            if (string.Equals(sourceMon, targetMonitorId, StringComparison.OrdinalIgnoreCase)) return false;
            cascadeStacks[sourceMon].Remove(id);
            GetOrCreateCascadeStack(targetMonitorId).Insert(0, id);
            windowMonitor[id] = targetMonitorId;
            suppressLiftOnce = id;
            return true;
        }

        private void ReconcileCascadeHomes(List<WindowSpec> liveWindows)
        {
            for (int i = 0; i < liveWindows.Count; i++)
            {
                WindowSpec win = liveWindows[i];
                if (win.State != WindowState.Normal) continue;
                if (!IsCascadeEnrolled(win.Id)) continue;
                if (string.IsNullOrEmpty(win.MonitorId) || !monitors.ContainsKey(win.MonitorId)) continue;
                string homeMon;
                if (!windowMonitor.TryGetValue(win.Id, out homeMon)) continue;
                if (string.Equals(homeMon, win.MonitorId, StringComparison.OrdinalIgnoreCase)) continue;
                string lastSeen;
                if (!cascadeLastSeenMon.TryGetValue(win.Id, out lastSeen)) lastSeen = homeMon;
                if (string.Equals(lastSeen, win.MonitorId, StringComparison.OrdinalIgnoreCase)) continue;
                MonitorSpec home;
                if (monitors.TryGetValue(homeMon, out home))
                {
                    int cx = (win.CurrentBounds.Left + win.CurrentBounds.Right) / 2;
                    int cy = (win.CurrentBounds.Top + win.CurrentBounds.Bottom) / 2;
                    if (home.WorkArea.Contains(cx, cy)) continue;
                }
                CascadeSetHome(win.Id, win.MonitorId);
            }
        }

        internal void CascadeRemove(long id)
        {
            foreach (KeyValuePair<string, List<long>> kv in cascadeStacks) kv.Value.Remove(id);
            cascadeSpecs.Remove(id);
            cascadeLastSeenMon.Remove(id);
        }

        public void SetCascadeFrontSuppress(long id)
        {
            suppressLiftOnce = id;
        }

        public List<long> CascadeStackOrder(string monitorId)
        {
            List<long> result = new List<long>();
            List<long> stack;
            if (!string.IsNullOrEmpty(monitorId) && cascadeStacks.TryGetValue(monitorId, out stack))
                result.AddRange(stack);
            return result;
        }

        public List<string> CascadeStackMonitors()
        {
            return new List<string>(cascadeStacks.Keys);
        }

        private List<MonitorSpec> CascadeChain()
        {
            List<MonitorSpec> chain = MonitorsByGeometry();
            for (int i = 1; i < chain.Count; i++)
            {
                if (chain[i].IsPrimary)
                {
                    MonitorSpec primary = chain[i];
                    chain.RemoveAt(i);
                    chain.Insert(0, primary);
                    break;
                }
            }
            return chain;
        }

        private List<long> GetOrCreateCascadeStack(string monitorId)
        {
            List<long> stack;
            if (!cascadeStacks.TryGetValue(monitorId, out stack))
            {
                stack = new List<long>();
                cascadeStacks[monitorId] = stack;
            }
            return stack;
        }

        private static int CountVisible(List<long> stack, Dictionary<long, WindowState> states)
        {
            if (stack == null) return 0;
            int n = 0;
            for (int i = 0; i < stack.Count; i++)
            {
                WindowState st;
                if (states.TryGetValue(stack[i], out st) && st == WindowState.Normal) n++;
            }
            return n;
        }

        private void EnrollNewCards(List<WindowSpec> liveWindows, List<MonitorSpec> chain, int stepPx)
        {
            if (chain.Count == 0) return;
            for (int i = liveWindows.Count - 1; i >= 0; i--)
            {
                WindowSpec win = liveWindows[i];
                if (win.State != WindowState.Normal) continue;
                if (IsCascadeEnrolled(win.Id)) continue;
                string home = RouteNewCard(win, chain, stepPx);
                List<long> stack = GetOrCreateCascadeStack(home);
                stack.Add(win.Id);
                windowMonitor[win.Id] = home;

                cascadeLastSeenMon[win.Id] = win.MonitorId;
            }
        }

        private string RouteNewCard(WindowSpec win, List<MonitorSpec> chain, int stepPx)
        {
            for (int m = 0; m < chain.Count; m++)
            {
                List<long> stack;
                cascadeStacks.TryGetValue(chain[m].Id, out stack);
                int size = CountVisible(stack, windowStates);
                if (size <= CascadeLayout.MaxDepth(chain[m].WorkArea, win.MinWidth, win.MinHeight, stepPx))
                    return chain[m].Id;
            }
            return chain[chain.Count - 1].Id;
        }

        private void MigrateDeadCascadeStacks(List<MonitorSpec> chain)
        {
            if (chain.Count == 0) return;
            List<string> dead = null;
            foreach (string key in cascadeStacks.Keys)
            {
                if (!monitors.ContainsKey(key))
                {
                    if (dead == null) dead = new List<string>();
                    dead.Add(key);
                }
            }
            if (dead == null) return;
            string target = chain[chain.Count - 1].Id;
            List<long> targetStack = GetOrCreateCascadeStack(target);
            for (int d = 0; d < dead.Count; d++)
            {
                List<long> stack = cascadeStacks[dead[d]];
                targetStack.InsertRange(0, stack);
                for (int i = 0; i < stack.Count; i++) windowMonitor[stack[i]] = target;
                cascadeStacks.Remove(dead[d]);
            }
        }

        private List<WindowPlacement> LayoutCascade(int stepPx)
        {
            List<WindowPlacement> all = new List<WindowPlacement>();
            lastCascadeDepthCollisions = 0;
            List<MonitorSpec> chain = CascadeChain();
            for (int m = 0; m < chain.Count; m++)
            {
                MonitorSpec mon = chain[m];
                List<long> stack;
                if (!cascadeStacks.TryGetValue(mon.Id, out stack)) continue;
                List<WindowSpec> cards = new List<WindowSpec>();
                for (int i = 0; i < stack.Count; i++)
                {
                    long id = stack[i];
                    WindowState st;
                    if (!windowStates.TryGetValue(id, out st) || st != WindowState.Normal) continue;
                    WindowSpec spec;
                    if (!cascadeSpecs.TryGetValue(id, out spec))
                        spec = new WindowSpec(id, mon.Id, 140, 100, new RectI());
                    cards.Add(spec);
                }
                if (cards.Count == 0) continue;
                List<WindowPlacement> slotPlacements = CascadeLayout.Compute(mon.WorkArea, cards, stepPx);
                lastCascadeDepthCollisions += CascadeLayout.DepthCollisions(mon.WorkArea, slotPlacements, stepPx);
                for (int i = 0; i < slotPlacements.Count; i++)
                {
                    WindowPlacement p = slotPlacements[i];
                    p.MonitorId = mon.Id;
                    slotPlacements[i] = p;
                    all.Add(p);
                }
            }
            return all;
        }

        public bool IsCascadeEnrolled(long id)
        {
            foreach (KeyValuePair<string, List<long>> kv in cascadeStacks)
                if (kv.Value.Contains(id)) return true;
            return false;
        }

        private string CascadeHomeOf(long id)
        {
            foreach (KeyValuePair<string, List<long>> kv in cascadeStacks)
                if (kv.Value.Contains(id)) return kv.Key;
            return null;
        }

        public bool TryGetCascadeHome(long id, out string monitorId)
        {
            monitorId = CascadeHomeOf(id);
            return !string.IsNullOrEmpty(monitorId);
        }

        public int ManagedWindowCount(string monitorId)
        {
            BspTree tree;
            if (monitorId == null || !trees.TryGetValue(monitorId, out tree)) return 0;
            return tree.Count;
        }

        public int CascadeCardCount(string monitorId)
        {
            List<long> stack;
            if (monitorId == null || !cascadeStacks.TryGetValue(monitorId, out stack)) return 0;
            return CountVisible(stack, windowStates);
        }

        public int ManagedVisibleWindowCount(string monitorId)
        {
            return TilingVisibleCount(monitorId);
        }

        public List<long> GetCascadeCardIds(string monitorId)
        {
            List<long> ids = new List<long>();
            List<long> stack;
            if (monitorId == null || !cascadeStacks.TryGetValue(monitorId, out stack)) return ids;
            for (int i = 0; i < stack.Count; i++)
            {
                WindowState st;
                if (windowStates.TryGetValue(stack[i], out st) && st == WindowState.Normal) ids.Add(stack[i]);
            }
            return ids;
        }

        public long GetCascadeFrontId(string monitorId)
        {
            List<long> stack;
            if (monitorId == null || !cascadeStacks.TryGetValue(monitorId, out stack)) return 0;
            for (int i = stack.Count - 1; i >= 0; i--)
            {
                WindowState st;
                if (windowStates.TryGetValue(stack[i], out st) && st == WindowState.Normal) return stack[i];
            }
            return 0;
        }
    }
    public sealed partial class WorkspaceManager
    {
        private BspTree liveResizeDisplayed;

        private Dictionary<BspNode, BspNode> liveResizeOrigins;

        private BspTree liveResizeSourceTree;

        private long liveResizeWindowId;

        private string liveResizeMonitorId;

        private int liveResizeGeneration = -1;

        public void ClearLiveResizeCache()
        {
            liveResizeDisplayed = null;
            liveResizeOrigins = null;
            liveResizeSourceTree = null;
            liveResizeWindowId = 0;
            liveResizeMonitorId = null;
            liveResizeGeneration = -1;
        }

        private BspTree DisplayTree(BspTree persistent, out Dictionary<BspNode, BspNode> origins)
        {
            origins = new Dictionary<BspNode, BspNode>();
            if (!ReflowOnMinimize) return persistent;
            bool hasHidden = false;
            foreach (BspNode leaf in persistent.GetAllLeaves())
            {
                WindowState state;
                if (windowStates.TryGetValue(leaf.WindowId, out state) && IsDisplayHidden(state)) { hasHidden = true; break; }
            }
            if (!hasHidden) return persistent;
            BspTree displayed = persistent.Clone();
            MapOrigins(persistent.Root, displayed.Root, origins);
            foreach (BspNode leaf in displayed.GetAllLeaves())
            {
                WindowState state;
                if (windowStates.TryGetValue(leaf.WindowId, out state) && IsDisplayHidden(state)) displayed.Remove(leaf.WindowId);
            }
            return displayed;
        }

        internal static bool IsDisplayHidden(WindowState state)
        {
            if (state == WindowState.Hung || state == WindowState.Cloaked) return true;
            return state == WindowState.Minimized;
        }

        private void CommitDisplayedResize(BspNode displayed, Dictionary<BspNode, BspNode> origins)
        {

            Dictionary<BspNode, BspNode> wrappers = new Dictionary<BspNode, BspNode>();
            CollectDisplayWrappers(displayed, origins, wrappers);
            CommitDisplayNode(displayed, origins, wrappers);
        }

        private void CollectDisplayWrappers(BspNode node, Dictionary<BspNode, BspNode> origins, Dictionary<BspNode, BspNode> wrappers)
        {
            if (node == null) return;
            BspNode original = origins[node], wrapper = original;
            int count = VisibleCount(original);
            while (wrapper.Parent != null && VisibleCount(wrapper.Parent) == count) wrapper = wrapper.Parent;
            wrappers[node] = wrapper;
            CollectDisplayWrappers(node.First, origins, wrappers); CollectDisplayWrappers(node.Second, origins, wrappers);
        }

        private static BspNode CommitDisplayNode(BspNode node, Dictionary<BspNode, BspNode> origins, Dictionary<BspNode, BspNode> wrappers)
        {
            BspNode original = origins[node];
            if (!node.IsLeaf)
            {
                BspNode first = CommitDisplayNode(node.First, origins, wrappers);
                BspNode second = CommitDisplayNode(node.Second, origins, wrappers);
                original.Orientation = node.Orientation; original.Ratio = node.Ratio;
                original.First = first; original.Second = second; first.Parent = original; second.Parent = original;
            }
            return wrappers[node];
        }

        private static void MapOrigins(BspNode original, BspNode copy, Dictionary<BspNode, BspNode> origins)
        {
            if (original == null || copy == null) return;
            origins[copy] = original;
            MapOrigins(original.First, copy.First, origins); MapOrigins(original.Second, copy.Second, origins);
        }

        private BspTree DisplayTree(BspTree persistent)
        { Dictionary<BspNode, BspNode> ignored; return DisplayTree(persistent, out ignored); }

        private BspNode DisplayRoot(BspNode root)
        {
            if (!ReflowOnMinimize || root == null) return root;
            WindowState state;
            if (root.IsLeaf) return windowStates.TryGetValue(root.WindowId, out state) && IsDisplayHidden(state) ? null : root;
            BspNode first = DisplayRoot(root.First), second = DisplayRoot(root.Second);
            return first == null ? second : (second == null ? first : Branch(root, first, second));
        }

        public bool HandleLiveEdgeResize(long windowId, RectI oldRect, RectI newRect, out List<WindowPlacement> updatedMonitorPlacements)
        {
            updatedMonitorPlacements = null;
            if (IsWindowParked(windowId)) return false;
            string monId;
            if (!windowMonitor.TryGetValue(windowId, out monId)) return false;

            MonitorSpec mon;
            BspTree tree;
            if (!monitors.TryGetValue(monId, out mon) || !trees.TryGetValue(monId, out tree))
                return false;

            RectI effArea = GetEffectiveArea(mon.WorkArea);

            BspTree displayed;
            Dictionary<BspNode, BspNode> origins;
            if (liveResizeDisplayed != null && liveResizeWindowId == windowId && liveResizeGeneration == layoutGeneration &&
                string.Equals(liveResizeMonitorId, monId, StringComparison.OrdinalIgnoreCase) && ReferenceEquals(liveResizeSourceTree, tree))
            {
                displayed = liveResizeDisplayed;
                origins = liveResizeOrigins;
            }
            else
            {
                displayed = DisplayTree(tree, out origins);
                liveResizeDisplayed = displayed;
                liveResizeOrigins = origins;
                liveResizeSourceTree = tree;
                liveResizeWindowId = windowId;
                liveResizeMonitorId = monId;
                liveResizeGeneration = layoutGeneration;
            }
            if (!displayed.ApplyEdgeResize(windowId, oldRect, newRect, effArea, InnerGap)) return false;
            if (origins.Count > 0)
            {

                BspTree snapshot = tree.Clone();
                CommitDisplayedResize(displayed.Root, origins);
                List<BspNode> leaves = tree.GetAllLeaves();
                HashSet<long> assigned = new HashSet<long>();

                int monitorWindows = 0;
                foreach (string owner in windowMonitor.Values)
                    if (string.Equals(owner, monId, StringComparison.OrdinalIgnoreCase)) monitorWindows++;
                bool valid = leaves.Count == monitorWindows;
                int requiredWidth, requiredHeight; tree.GetRequiredMinSize(tree.Root, InnerGap, out requiredWidth, out requiredHeight);
                valid &= requiredWidth <= effArea.Width && requiredHeight <= effArea.Height;
                foreach (BspNode leaf in leaves)
                    valid &= assigned.Add(leaf.WindowId) && windowMonitor.ContainsKey(leaf.WindowId);
                if (!valid)
                {

                    tree.CopyFrom(snapshot);
                    ClearLiveResizeCache();
                    return false;
                }
            }

            Dictionary<long, RectI> layout = displayed.ComputeLayout(effArea, InnerGap);
            updatedMonitorPlacements = new List<WindowPlacement>();
            foreach (KeyValuePair<long, RectI> kv in layout)
            {
                WindowState spec;
                if (windowStates.TryGetValue(kv.Key, out spec) && spec != WindowState.Normal) continue;
                updatedMonitorPlacements.Add(new WindowPlacement(kv.Key, monId, kv.Value));
            }
            return true;
        }
    }
    public sealed partial class WorkspaceManager
    {
        public DropTarget ComputeDropTarget(long draggedWindowId, int cursorX, int cursorY)
        {
            WindowState draggedSpec;
            if (windowStates.TryGetValue(draggedWindowId, out draggedSpec) && draggedSpec != WindowState.Normal) return DropTarget.Empty();
            string targetMonId = null;
            MonitorSpec targetMon = new MonitorSpec();

            List<MonitorSpec> monByGeom = MonitorsByGeometry();
            for (int i = 0; i < monByGeom.Count; i++)
            {
                if (monByGeom[i].FullBounds.Contains(cursorX, cursorY) || monByGeom[i].WorkArea.Contains(cursorX, cursorY))
                {
                    targetMonId = monByGeom[i].Id;
                    targetMon = monByGeom[i];
                    break;
                }
            }
            if (targetMonId == null) return DropTarget.Empty();

            BspTree targetTree;
            RectI effArea = GetEffectiveArea(targetMon.WorkArea);
            if (!trees.TryGetValue(targetMonId, out targetTree) || targetTree.Root == null)
            {
                DropTarget emptyMonDrop = new DropTarget();
                emptyMonDrop.Action = DropAction.SplitRight;
                emptyMonDrop.TargetMonitorId = targetMonId;
                emptyMonDrop.TargetWindowId = 0;
                emptyMonDrop.PreviewRect = effArea;
                return BuildExecutableDropPreview(draggedWindowId, emptyMonDrop);
            }

            targetTree = DisplayTree(targetTree);
            targetTree.ComputeLayout(effArea, InnerGap);
            BspNode hit = targetTree.HitTestLeaf(cursorX, cursorY, draggedWindowId);
            bool gapHit = hit == null && targetTree.HitTestLeaf(cursorX, cursorY, 0) == null;
            if (gapHit) hit = targetTree.FindNearestLeaf(cursorX, cursorY, draggedWindowId, 12);
            if (hit == null) return DropTarget.Empty();
            WindowState targetSpec;
            if (windowStates.TryGetValue(hit.WindowId, out targetSpec) && targetSpec != WindowState.Normal) return DropTarget.Empty();

            RectI r = hit.Bounds;
            if (r.IsEmpty) return DropTarget.Empty();

            double nx = (double)(cursorX - r.Left) / (double)r.Width;
            double ny = (double)(cursorY - r.Top) / (double)r.Height;
            const double edgeZone = 0.25;

            double distLeft = nx;
            double distRight = 1.0 - nx;
            double distTop = ny;
            double distBottom = 1.0 - ny;
            double minDist = Math.Min(Math.Min(distLeft, distRight), Math.Min(distTop, distBottom));

            DropTarget dt = new DropTarget();
            dt.TargetMonitorId = targetMonId;
            dt.TargetWindowId = hit.WindowId;

            if (gapHit || minDist >= edgeZone)
            {
                dt.Action = DropAction.Swap;
                dt.PreviewRect = r;
            }
            else if (minDist == distLeft)
            {
                dt.Action = DropAction.SplitLeft;
                dt.PreviewRect = RectI.FromXYWH(r.Left, r.Top, r.Width / 2, r.Height);
            }
            else if (minDist == distRight)
            {
                dt.Action = DropAction.SplitRight;
                int half = r.Width / 2;
                dt.PreviewRect = RectI.FromXYWH(r.Left + half, r.Top, r.Width - half, r.Height);
            }
            else if (minDist == distTop)
            {
                dt.Action = DropAction.SplitTop;
                dt.PreviewRect = RectI.FromXYWH(r.Left, r.Top, r.Width, r.Height / 2);
            }
            else
            {
                dt.Action = DropAction.SplitBottom;
                int half = r.Height / 2;
                dt.PreviewRect = RectI.FromXYWH(r.Left, r.Top + half, r.Width, r.Height - half);
            }

            return BuildExecutableDropPreview(draggedWindowId, dt);
        }

        public DropTarget PredictPreview(long draggedWindowId, DropTarget drop)
        {
            string srcId;
            BspTree src, dst;
            MonitorSpec dstMon;
            if (drop.Action == DropAction.None || IsWindowParked(draggedWindowId) || IsWindowParked(drop.TargetWindowId) ||
                !windowMonitor.TryGetValue(draggedWindowId, out srcId) || !trees.TryGetValue(srcId, out src) ||
                !monitors.TryGetValue(drop.TargetMonitorId ?? "", out dstMon)) return DropTarget.Empty();
            trees.TryGetValue(drop.TargetMonitorId, out dst);
            BspNode dragged = src.FindLeaf(draggedWindowId);
            BspNode target = dst == null ? null : dst.FindLeaf(drop.TargetWindowId);
            if (dragged == null || draggedWindowId == drop.TargetWindowId || (drop.TargetWindowId != 0 && target == null)) return DropTarget.Empty();
            bool same = string.Equals(srcId, drop.TargetMonitorId, StringComparison.OrdinalIgnoreCase);
            if (drop.Action == DropAction.Swap)
            {
                if (target == null) return DropTarget.Empty();
                BspNode virtualSrc = VirtualSwap(src.Root, dragged, target);
                BspNode virtualDst = same ? virtualSrc : VirtualSwap(dst.Root, dragged, target);
                RectI ignored, result;
                if (!PredictBounds(virtualSrc, GetEffectiveArea(monitors[srcId].WorkArea), draggedWindowId, out ignored) ||
                    !PredictBounds(virtualDst, GetEffectiveArea(dstMon.WorkArea), draggedWindowId, out result)) return DropTarget.Empty();
                drop.PreviewRect = result;
            }
            else
            {
                if (drop.Action < DropAction.SplitLeft || drop.Action > DropAction.SplitBottom ||
                    (target == null && dst != null && dst.Root != null)) return DropTarget.Empty();
                BspNode root = same ? VirtualRemove(src.Root, draggedWindowId) : (dst == null ? null : dst.Root);
                BspNode edited = VirtualInsert(root, drop.TargetWindowId, dragged, drop.Action);
                RectI result;
                if (edited == null || !PredictBounds(edited, GetEffectiveArea(dstMon.WorkArea), draggedWindowId, out result)) return DropTarget.Empty();
                drop.PreviewRect = result;
            }
            return drop.PreviewRect.IsEmpty ? DropTarget.Empty() : drop;
        }

        private DropTarget BuildExecutableDropPreview(long draggedWindowId, DropTarget drop) { return PredictPreview(draggedWindowId, drop); }

        private static BspNode Branch(BspNode original, BspNode first, BspNode second)
        {
            if (first == original.First && second == original.Second) return original;
            return new BspNode { First = first, Second = second, Ratio = original.Ratio, Orientation = original.Orientation };
        }

        private static BspNode VirtualRemove(BspNode node, long id)
        {
            if (node == null || node.IsLeaf) return node != null && node.WindowId == id ? null : node;
            BspNode a = VirtualRemove(node.First, id), b = VirtualRemove(node.Second, id);
            return a == null ? b : (b == null ? a : Branch(node, a, b));
        }

        private static BspNode VirtualSwap(BspNode node, BspNode a, BspNode b)
        {
            if (node == null) return null;
            if (node.IsLeaf) return node.WindowId == a.WindowId ? b : (node.WindowId == b.WindowId ? a : node);
            return Branch(node, VirtualSwap(node.First, a, b), VirtualSwap(node.Second, a, b));
        }

        private static BspNode VirtualInsert(BspNode node, long target, BspNode dragged, DropAction action)
        {
            if (node == null) return target == 0 ? dragged : null;
            if (node.IsLeaf)
            {
                if (node.WindowId != target) return node;
                bool first = action == DropAction.SplitLeft || action == DropAction.SplitTop;
                return new BspNode { Ratio = 0.5, Orientation = action == DropAction.SplitLeft || action == DropAction.SplitRight ? SplitOrientation.Vertical : SplitOrientation.Horizontal, First = first ? dragged : node, Second = first ? node : dragged };
            }
            return Branch(node, VirtualInsert(node.First, target, dragged, action), VirtualInsert(node.Second, target, dragged, action));
        }

        private bool PredictBounds(BspNode root, RectI area, long id, out RectI result)
        {
            result = new RectI();
            if (root == null) return false;
            int w, h; BspTree budget = new BspTree(); budget.GetRequiredMinSize(root, InnerGap, out w, out h);
            if (w > area.Width || h > area.Height) return false;
            root = DisplayRoot(root);
            return root == null || PredictPath(root, area, id, budget, out result);
        }

        private bool PredictPath(BspNode node, RectI area, long id, BspTree budget, out RectI result)
        {
            result = new RectI();
            if (node.IsLeaf) { if (node.WindowId == id) result = area; return true; }
            int fw, fh, sw, sh;
            budget.GetRequiredMinSize(node.First, InnerGap, out fw, out fh);
            budget.GetRequiredMinSize(node.Second, InnerGap, out sw, out sh);
            bool vertical = node.Orientation == SplitOrientation.Vertical;

            int gap, first, second;
            BspTree.SplitSizes(vertical ? area.Width : area.Height, node.Ratio, InnerGap,
                vertical ? fw : fh, vertical ? sw : sh, out gap, out first, out second);
            RectI a = vertical ? RectI.FromXYWH(area.Left, area.Top, first, area.Height) : RectI.FromXYWH(area.Left, area.Top, area.Width, first);
            RectI b = vertical ? RectI.FromXYWH(area.Left + first + gap, area.Top, second, area.Height) : RectI.FromXYWH(area.Left, area.Top + first + gap, area.Width, second);
            RectI left, right;
            PredictPath(node.First, a, id, budget, out left); PredictPath(node.Second, b, id, budget, out right);
            result = left.IsEmpty ? right : left;
            return true;
        }

        public bool ApplyDrop(long draggedWindowId, DropTarget drop)
        {
            if (IsWindowParked(draggedWindowId) || (drop.TargetWindowId != 0 && IsWindowParked(drop.TargetWindowId))) return false;
            if ((drop.Action != DropAction.Swap && drop.Action != DropAction.SplitLeft &&
                 drop.Action != DropAction.SplitRight && drop.Action != DropAction.SplitTop &&
                 drop.Action != DropAction.SplitBottom) || string.IsNullOrEmpty(drop.TargetMonitorId))
                return false;

            string srcMonId;
            if (!windowMonitor.TryGetValue(draggedWindowId, out srcMonId))
                return false;

            MonitorSpec dstMon;
            if (!monitors.TryGetValue(drop.TargetMonitorId, out dstMon))
                return false;

            BspTree srcTree;
            if (!trees.TryGetValue(srcMonId, out srcTree))
                return false;

            BspTree dstTree = GetOrCreateTree(drop.TargetMonitorId);
            bool sameMonitor = string.Equals(srcMonId, drop.TargetMonitorId, StringComparison.OrdinalIgnoreCase);

            if (drop.Action != DropAction.Swap && drop.TargetWindowId == draggedWindowId) return false;
            if (drop.Action != DropAction.Swap && drop.TargetWindowId == 0 && dstTree.Root != null) return false;
            if (drop.Action != DropAction.Swap && drop.TargetWindowId != 0 && !dstTree.Contains(drop.TargetWindowId)) return false;

            BspNode draggedLeaf = srcTree.FindLeaf(draggedWindowId);
            if (draggedLeaf == null) return false;

            int draggedMinW = draggedLeaf.MinWidth;
            int draggedMinH = draggedLeaf.MinHeight;

            if (drop.Action == DropAction.Swap)
            {
                if (drop.TargetWindowId == 0 || drop.TargetWindowId == draggedWindowId)
                    return false;

                if (sameMonitor)
                {
                    BspTree swapBackup = srcTree.Clone();
                    if (!srcTree.SwapLeaves(draggedWindowId, drop.TargetWindowId))
                        return false;
                    layoutGeneration++;

                    RectI monArea = GetEffectiveArea(dstMon.WorkArea);
                    int reqW, reqH;
                    srcTree.GetRequiredMinSize(srcTree.Root, InnerGap, out reqW, out reqH);
                    if (reqW <= monArea.Width && reqH <= monArea.Height)
                        return true;

                    srcTree.CopyFrom(swapBackup);
                    return false;
                }

                BspTree srcBackup = srcTree.Clone();
                BspTree dstBackup = dstTree.Clone();

                BspNode srcNode = srcTree.FindLeaf(draggedWindowId);
                BspNode dstNode = dstTree.FindLeaf(drop.TargetWindowId);
                if (srcNode == null || dstNode == null) return false;

                layoutGeneration++;
                BspTree.SwapLeafPayloads(srcNode, dstNode);

                RectI srcArea = GetEffectiveArea(monitors[srcMonId].WorkArea);
                RectI dstArea = GetEffectiveArea(dstMon.WorkArea);
                int sw, sh, dw, dh;
                srcTree.GetRequiredMinSize(srcTree.Root, InnerGap, out sw, out sh);
                dstTree.GetRequiredMinSize(dstTree.Root, InnerGap, out dw, out dh);

                if (sw <= srcArea.Width && sh <= srcArea.Height && dw <= dstArea.Width && dh <= dstArea.Height)
                {
                    windowMonitor[draggedWindowId] = drop.TargetMonitorId;
                    windowMonitor[drop.TargetWindowId] = srcMonId;
                    return true;
                }

                srcTree.CopyFrom(srcBackup);
                dstTree.CopyFrom(dstBackup);
                return false;
            }

            SplitOrientation orient = (drop.Action == DropAction.SplitLeft || drop.Action == DropAction.SplitRight)
                ? SplitOrientation.Vertical
                : SplitOrientation.Horizontal;
            bool placeFirst = (drop.Action == DropAction.SplitLeft || drop.Action == DropAction.SplitTop);

            BspTree srcSnap = srcTree.Clone();
            BspTree dstSnap = sameMonitor ? null : dstTree.Clone();

            layoutGeneration++;
            srcTree.Remove(draggedWindowId);

            RectI targetArea = GetEffectiveArea(dstMon.WorkArea);
            bool inserted = dstTree.TryInsertAtTarget(
                draggedWindowId,
                draggedMinW,
                draggedMinH,
                drop.TargetWindowId,
                orient,
                placeFirst,
                targetArea,
                InnerGap);

            if (inserted)
            {
                windowMonitor[draggedWindowId] = drop.TargetMonitorId;
                return true;
            }

            srcTree.CopyFrom(srcSnap);
            if (!sameMonitor && dstSnap != null)
            {
                dstTree.CopyFrom(dstSnap);
            }
            return false;
        }
    }
    public sealed partial class WorkspaceManager
    {

        private LayoutMode undoMode;

        public void CaptureUndo()
        {
            CaptureUndo(LayoutMode.Tiling);
        }

        public void CaptureUndo(LayoutMode mode)
        {
            undoTrees = new Dictionary<string, BspTree>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, BspTree> item in trees) undoTrees[item.Key] = item.Value.Clone();
            undoOwnership = new Dictionary<long, string>(windowMonitor);
            undoIdentities = new Dictionary<long, int>(windowProcessIds);
            undoMode = mode;
        }

        public bool HasUndoSnapshot { get { return undoTrees != null; } }

        public bool UndoLayout()
        {
            return UndoLayout(undoMode);
        }

        public bool UndoLayout(LayoutMode currentMode)
        {
            if (undoTrees == null) return false;
            if (currentMode != LayoutMode.Tiling) return false;
            int leaves = 0;
            foreach (KeyValuePair<string, BspTree> item in undoTrees) leaves += item.Value.Count;
            int liveLeaves = 0;
            foreach (KeyValuePair<string, BspTree> item in trees) liveLeaves += item.Value.Count;
            if (leaves != liveLeaves) return false;
            foreach (KeyValuePair<long, string> item in undoOwnership)
            {
                int pid, saved;
                if (!windowMonitor.ContainsKey(item.Key) || !windowProcessIds.TryGetValue(item.Key, out pid) ||
                    !undoIdentities.TryGetValue(item.Key, out saved) || pid != saved || !monitors.ContainsKey(item.Value)) return false;
            }
            foreach (KeyValuePair<string, BspTree> item in undoTrees)
            {
                MonitorSpec mon; if (!monitors.TryGetValue(item.Key, out mon)) return false;
                List<BspNode> savedLeaves = item.Value.GetAllLeaves();
                for (int i = 0; i < savedLeaves.Count; i++)
                {
                    string currentMonitor; BspTree current; BspNode leaf;
                    if (!windowMonitor.TryGetValue(savedLeaves[i].WindowId, out currentMonitor) || !trees.TryGetValue(currentMonitor, out current) || (leaf = current.FindLeaf(savedLeaves[i].WindowId)) == null) return false;
                    item.Value.UpdateMinSize(leaf.WindowId, leaf.MinWidth, leaf.MinHeight);
                }
                int w, h; item.Value.GetRequiredMinSize(item.Value.Root, InnerGap, out w, out h);
                RectI area = GetEffectiveArea(mon.WorkArea); if (w > area.Width || h > area.Height) return false;
            }
            trees = undoTrees; windowMonitor = undoOwnership;
            undoTrees = null; undoOwnership = null; undoIdentities = null;
            layoutGeneration++;
            return true;
        }
    }
    public enum PageWindowState { Active, Minimized, Foreign }

    public sealed class PageWindow
    {
        public long WindowId;

        public int Desired;

        public PageWindowState State;

        public bool ManuallyResized;

        public bool Foreign;

        public int DevianceStrikes;

        public PageWindow(long windowId, int desired)
        {
            WindowId = windowId;
            Desired = desired;
            State = PageWindowState.Active;
        }
    }

    public sealed class RibbonPage
    {

        public readonly List<PageWindow> Windows = new List<PageWindow>();

        public int ActiveCount()
        {
            int n = 0;
            for (int i = 0; i < Windows.Count; i++)
                if (Windows[i].State == PageWindowState.Active && !Windows[i].Foreign) n++;
            return n;
        }
    }

    public sealed class MonitorRibbon
    {

        public readonly List<RibbonPage> Pages = new List<RibbonPage>();

        public int Active;

        public long FocusedWindowId;

        public int AxisLen;

        public int MissingCount;
    }

    public struct WheelAccum
    {
        private int accum;
        private long lastAt;

        public int Feed(int delta, long nowMs, int threshold, long decayMs)
        {
            if (threshold < 1) threshold = 1;
            if (lastAt == 0 || nowMs - lastAt > decayMs) accum = 0;
            lastAt = nowMs;
            accum += delta;
            int steps = 0;
            while (accum >= threshold) { steps++; accum -= threshold; }
            while (accum <= -threshold) { steps--; accum += threshold; }
            return steps;
        }
    }
    public sealed partial class WorkspaceManager
    {
        private Dictionary<string, MonitorRibbon> ribbons = new Dictionary<string, MonitorRibbon>(StringComparer.OrdinalIgnoreCase);

        private Dictionary<long, int> ribbonMinWidths = new Dictionary<long, int>();

        private Dictionary<long, int> ribbonMinHeights = new Dictionary<long, int>();

        private Dictionary<long, int> pageMemoryStash = new Dictionary<long, int>();

        private HashSet<long> lastRibbonOwnedIds = new HashSet<long>();

        public int RibbonSlotsH = 3;

        public int RibbonSlotsV = 2;

        public int RibbonMinRatio = 30;

        public bool TryGetRibbonPageStats(string monitorId, out int activePageOneBased, out int pageCount)
        {
            MonitorRibbon strip;
            if (!ribbons.TryGetValue(monitorId, out strip) || strip.Pages.Count == 0)
            {
                activePageOneBased = 0; pageCount = 0; return false;
            }
            pageCount = strip.Pages.Count;
            activePageOneBased = Math.Max(0, Math.Min(strip.Active, strip.Pages.Count - 1)) + 1;
            return true;
        }

        public sealed class PageCellInfo
        {
            public int ActiveWindows;
            public int TotalWindows;
            public bool Blind;

            public List<long> WindowIds = new List<long>();
        }

        public List<PageCellInfo> GetRibbonPager(string monitorId)
        {
            List<PageCellInfo> cells = new List<PageCellInfo>();
            MonitorRibbon strip;
            if (string.IsNullOrEmpty(monitorId) || !ribbons.TryGetValue(monitorId, out strip)) return cells;
            for (int i = 0; i < strip.Pages.Count; i++)
            {
                PageCellInfo c = new PageCellInfo();
                c.TotalWindows = strip.Pages[i].Windows.Count;
                c.ActiveWindows = strip.Pages[i].ActiveCount();
                c.Blind = c.ActiveWindows == 0;
                for (int w = 0; w < strip.Pages[i].Windows.Count; w++)
                    c.WindowIds.Add(strip.Pages[i].Windows[w].WindowId);
                cells.Add(c);
            }
            return cells;
        }

        public bool SetPageActiveByIndex(string monitorId, int index)
        {
            MonitorRibbon ribbon; MonitorSpec mon;
            if (!TryGetRibbon(monitorId, out ribbon, out mon)) return false;
            if (index < 0 || index >= ribbon.Pages.Count) return false;
            if (index == ribbon.Active) return false;
            if (!PageRenderable(ribbon.Pages[index])) return false;
            ribbon.Active = index;
            return true;
        }

        public bool HasRibbonStrip(string monitorId)
        {
            MonitorRibbon ribbon;
            return monitorId != null && ribbons.TryGetValue(monitorId, out ribbon);
        }

        public bool IsRibbonEnrolled(long windowId)
        {
            string monId;
            return TryGetRibbonMonitor(windowId, out monId);
        }

        public List<WindowPlacement> SyncPages(List<MonitorSpec> liveMonitors, List<WindowSpec> liveWindows, long focusId)
        {
            List<WindowPlacement> all = new List<WindowPlacement>();

            SyncShell(liveMonitors, liveWindows);
            Dictionary<string, MonitorSpec> monMap = monitors;

            for (int i = 0; i < liveWindows.Count; i++)
            {
                WindowSpec win = liveWindows[i];
                windowProcessIds[win.Id] = win.ProcessId;
                windowStates[win.Id] = win.State;
                ribbonMinWidths[win.Id] = win.MinWidth > BspTree.DefaultMinTileWidth ? win.MinWidth : BspTree.DefaultMinTileWidth;
                ribbonMinHeights[win.Id] = win.MinHeight > BspTree.DefaultMinTileHeight ? win.MinHeight : BspTree.DefaultMinTileHeight;
                PageWindow w = FindPageWindow(win.Id);
                if (w != null)
                {

                    if (w.Foreign) windowStates[win.Id] = WindowState.Foreign;
                    w.State = MapPageState(win.State, w.Foreign);
                }
            }

            DissolveDeadRibbons(monMap);

            PageOverflowNegotiation();

            Dictionary<string, List<WindowSpec>> perMon = new Dictionary<string, List<WindowSpec>>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < liveWindows.Count; i++)
            {
                WindowSpec spec = liveWindows[i];
                if (string.IsNullOrEmpty(spec.MonitorId) || !monMap.ContainsKey(spec.MonitorId)) continue;
                if (IsRibbonEnrolled(spec.Id))
                {
                    string ownerMon;
                    if (TryGetRibbonMonitor(spec.Id, out ownerMon) && monMap.ContainsKey(ownerMon)) continue;

                    MonitorRibbon ownerRibbon;
                    if (ownerMon != null && ribbons.TryGetValue(ownerMon, out ownerRibbon) && ownerRibbon.MissingCount < 2) continue;
                    RibbonRemoveWindow(spec.Id);
                }
                List<WindowSpec> list;
                if (!perMon.TryGetValue(spec.MonitorId, out list)) { list = new List<WindowSpec>(); perMon[spec.MonitorId] = list; }
                list.Add(spec);
            }
            foreach (KeyValuePair<string, List<WindowSpec>> kv in perMon)
            {
                PageEnrollNew(monMap[kv.Key], kv.Value);
            }

            if (focusId != 0)
            {
                foreach (KeyValuePair<string, MonitorRibbon> kv in ribbons)
                {
                    MonitorRibbon ribbon = kv.Value;
                    if (ribbon.FocusedWindowId == focusId) continue;
                    int idx = PageIndexOfWindow(ribbon, focusId);
                    if (idx < 0) continue;
                    ribbon.FocusedWindowId = focusId;
                    PageWindow w = GetPageWindow(ribbon, idx);
                    if (w != null && IsActivePageWindow(w) && monMap.ContainsKey(kv.Key))
                        ribbon.Active = PageIndexOf(idx, ribbon);
                }
            }

            foreach (KeyValuePair<string, MonitorSpec> kv in monMap)
            {
                if (!ribbons.ContainsKey(kv.Key)) continue;
                all.AddRange(CalculatePageLayout(kv.Key, 0));
            }

            HashSet<long> pageOwned = new HashSet<long>();
            foreach (KeyValuePair<string, MonitorRibbon> kv in ribbons)
            {
                for (int p = 0; p < kv.Value.Pages.Count; p++)
                    for (int i = 0; i < kv.Value.Pages[p].Windows.Count; i++)
                    {
                        long pageId = kv.Value.Pages[p].Windows[i].WindowId;
                        windowMonitor[pageId] = kv.Key;
                        pageOwned.Add(pageId);
                    }
            }
            foreach (long prevId in lastRibbonOwnedIds)
            {
                if (!pageOwned.Contains(prevId)) windowMonitor.Remove(prevId);
            }
            lastRibbonOwnedIds = pageOwned;
            return all;
        }

        private static PageWindowState MapPageState(WindowState state, bool stickyForeign)
        {
            if (stickyForeign) return PageWindowState.Foreign;
            switch (state)
            {
                case WindowState.Minimized: return PageWindowState.Minimized;
                case WindowState.Normal:
                case WindowState.Hung: return PageWindowState.Active;
                default: return PageWindowState.Foreign;
            }
        }

        private void PageEnrollNew(MonitorSpec mon, List<WindowSpec> fresh)
        {
            MonitorRibbon ribbon = GetOrCreateRibbon(mon.Id);
            bool vertical = RibbonIsVertical(mon);
            RectI effArea = GetEffectiveArea(mon.WorkArea);
            for (int i = 0; i < fresh.Count; i++)
            {
                WindowSpec spec = fresh[i];
                PageWindow w = new PageWindow(spec.Id, PageDesiredForNew(spec.Id, vertical, effArea));
                w.State = MapPageState(spec.State, false);
                RibbonPage active = ribbon.Pages.Count > 0 ? ribbon.Pages[ribbon.Active] : null;
                if (active != null && PageCanAccept(vertical, effArea, active, w))
                {

                    int insertAt = active.Windows.Count;
                    for (int a = 0; a < active.Windows.Count; a++)
                    {
                        if (active.Windows[a].WindowId != ribbon.FocusedWindowId) continue;
                        if (IsActivePageWindow(active.Windows[a])) insertAt = a + 1;
                        break;
                    }
                    active.Windows.Insert(insertAt, w);
                }
                else
                {

                    RibbonPage page = new RibbonPage();
                    page.Windows.Add(w);
                    int at = ribbon.Pages.Count > 0 ? ribbon.Active + 1 : 0;
                    if (at > ribbon.Pages.Count) at = ribbon.Pages.Count;
                    ribbon.Pages.Insert(at, page);
                    bool newcomerVisible = spec.State == WindowState.Normal || spec.State == WindowState.Hung ||
                                           spec.State == WindowState.Maximized;
                    if (ribbon.Pages.Count == 1 || newcomerVisible) ribbon.Active = at;
                }

                ribbon.FocusedWindowId = spec.Id;
            }
        }

        private int PageDesiredForNew(long windowId, bool vertical, RectI effArea)
        {
            int axis = vertical ? effArea.Height : effArea.Width;
            if (axis < 1) axis = 1;
            int d;
            int stash;
            if (pageMemoryStash.TryGetValue(windowId, out stash))
            {
                pageMemoryStash.Remove(windowId);
                d = (int)((long)stash * axis / 1000);
            }
            else d = axis / 2;
            int floor = PageWindowFloor(windowId, vertical, effArea);
            if (d < floor) d = floor;
            if (d > axis) d = axis;
            return d;
        }

        private void PagePruneDead(HashSet<long> liveIds)
        {
            foreach (KeyValuePair<string, MonitorRibbon> kv in ribbons)
            {
                MonitorRibbon ribbon = kv.Value;
                for (int p = ribbon.Pages.Count - 1; p >= 0; p--)
                {
                    RibbonPage page = ribbon.Pages[p];
                    for (int i = page.Windows.Count - 1; i >= 0; i--)
                        if (!liveIds.Contains(page.Windows[i].WindowId)) page.Windows.RemoveAt(i);
                    if (page.Windows.Count == 0)
                    {

                        ribbon.Pages.RemoveAt(p);
                        if (p < ribbon.Active) ribbon.Active--;
                        else if (p == ribbon.Active)
                        {
                            if (p >= ribbon.Pages.Count) ribbon.Active = ribbon.Pages.Count - 1;

                            RetargetActiveToRenderable(ribbon);
                        }
                    }
                }
                if (ribbon.Active > ribbon.Pages.Count - 1) ribbon.Active = ribbon.Pages.Count - 1;
                if (ribbon.Active < 0) ribbon.Active = 0;
                if (ribbon.FocusedWindowId != 0 && PageIndexOfWindow(ribbon, ribbon.FocusedWindowId) < 0) ribbon.FocusedWindowId = 0;
            }
            PruneEmptyRibbons();
            List<long> dead = new List<long>();
            foreach (long id in ribbonMinWidths.Keys) if (!liveIds.Contains(id)) dead.Add(id);
            for (int i = 0; i < dead.Count; i++)
            {
                ribbonMinWidths.Remove(dead[i]);
                ribbonMinHeights.Remove(dead[i]);
                windowProcessIds.Remove(dead[i]);
                windowStates.Remove(dead[i]);
                pageMemoryStash.Remove(dead[i]);
            }
        }

        private static void RetargetActiveToRenderable(MonitorRibbon ribbon)
        {
            if (ribbon.Pages.Count == 0) return;
            if (ribbon.Active > ribbon.Pages.Count - 1) ribbon.Active = ribbon.Pages.Count - 1;
            if (ribbon.Active < 0) ribbon.Active = 0;
            if (PageRenderable(ribbon.Pages[ribbon.Active])) return;
            int t = FindRenderablePage(ribbon, ribbon.Active, 1);
            if (t < 0) t = FindRenderablePage(ribbon, ribbon.Active, -1);
            if (t >= 0) ribbon.Active = t;
        }

        private void DissolveDeadRibbons(Dictionary<string, MonitorSpec> monMap)
        {
            List<string> dissolved = new List<string>();
            foreach (KeyValuePair<string, MonitorRibbon> kv in ribbons)
            {
                if (!monMap.ContainsKey(kv.Key))
                {
                    if (kv.Value.MissingCount < int.MaxValue) kv.Value.MissingCount++;
                    if (kv.Value.MissingCount >= 2) dissolved.Add(kv.Key);
                }
                else kv.Value.MissingCount = 0;
            }
            for (int i = 0; i < dissolved.Count; i++)
            {
                MonitorRibbon dead = ribbons[dissolved[i]];
                int axis = dead.AxisLen;
                for (int p = 0; p < dead.Pages.Count; p++)
                    for (int j = 0; j < dead.Pages[p].Windows.Count; j++)
                    {
                        PageWindow w = dead.Pages[p].Windows[j];

                        if (w.ManuallyResized && axis > 0)
                            pageMemoryStash[w.WindowId] = Math.Max(1, Math.Min(1000, (int)((long)w.Desired * 1000 / axis)));
                        else pageMemoryStash.Remove(w.WindowId);
                    }
                ribbons.Remove(dissolved[i]);
            }
        }

        public List<WindowPlacement> ComputeAllCurrentRibbonPlacements()
        {
            return ComputeAllCurrentRibbonPlacements(0);
        }

        public bool TryGetRibbonBounds(long windowId, out RectI bounds)
        {
            bounds = new RectI();
            if (!IsRibbonEnrolled(windowId)) return false;
            foreach (WindowPlacement p in ComputeAllCurrentRibbonPlacements())
            {
                if (p.Id == windowId) { bounds = p.Bounds; return true; }
            }
            return false;
        }

        public List<WindowPlacement> ComputeAllCurrentRibbonPlacements(long excludedWindowId)
        {
            List<WindowPlacement> all = new List<WindowPlacement>();
            foreach (KeyValuePair<string, MonitorSpec> kv in monitors)
            {
                if (ribbons.ContainsKey(kv.Key)) all.AddRange(CalculatePageLayout(kv.Key, excludedWindowId));
            }
            return all;
        }

        private List<WindowPlacement> CalculatePageLayout(string monitorId, long excludedWindowId)
        {
            List<WindowPlacement> result = new List<WindowPlacement>();
            MonitorRibbon ribbon;
            MonitorSpec mon;
            if (monitorId == null || !ribbons.TryGetValue(monitorId, out ribbon) || !monitors.TryGetValue(monitorId, out mon)) return result;
            bool vertical = RibbonIsVertical(mon);
            RectI effArea = GetEffectiveArea(mon.WorkArea);
            int axis = vertical ? effArea.Height : effArea.Width;

            if (ribbon.AxisLen != 0 && ribbon.AxisLen != axis)
            {
                for (int p = 0; p < ribbon.Pages.Count; p++)
                    for (int i = 0; i < ribbon.Pages[p].Windows.Count; i++)
                        if (ribbon.Pages[p].Windows[i].Desired > axis) ribbon.Pages[p].Windows[i].Desired = axis;
            }
            ribbon.AxisLen = axis;
            if (ribbon.Pages.Count == 0) return result;
            RibbonPage page = ribbon.Pages[ribbon.Active];
            if (page == null) return result;

            List<PageWindow> act = ActivePageWindows(page, excludedWindowId);
            List<int> sizes = PageSizes(act, vertical, effArea);
            int start = vertical ? effArea.Top : effArea.Left;
            for (int j = 0; j < act.Count; j++)
            {
                int pos = PageAxisPosition(j, sizes, start);
                if (vertical)
                    result.Add(new WindowPlacement(act[j].WindowId, monitorId, RectI.FromXYWH(effArea.Left, pos, effArea.Width, sizes[j])));
                else
                    result.Add(new WindowPlacement(act[j].WindowId, monitorId, RectI.FromXYWH(pos, effArea.Top, sizes[j], effArea.Height)));
            }
            return result;
        }

        private static List<PageWindow> ActivePageWindows(RibbonPage page, long excludedWindowId)
        {
            List<PageWindow> act = new List<PageWindow>();
            if (page == null) return act;
            for (int i = 0; i < page.Windows.Count; i++)
            {
                PageWindow w = page.Windows[i];
                if (w.WindowId == excludedWindowId) continue;
                if (!IsActivePageWindow(w)) continue;
                act.Add(w);
            }
            return act;
        }

        private static bool IsActivePageWindow(PageWindow w)
        {
            return w.State == PageWindowState.Active && !w.Foreign;
        }

        private List<int> PageSizes(List<PageWindow> act, bool vertical, RectI effArea)
        {
            List<int> sizes = new List<int>();
            int n = act.Count;
            if (n == 0) return sizes;
            int axis = vertical ? effArea.Height : effArea.Width;
            int usable = axis - (n - 1) * InnerGap;
            if (usable < n) usable = n;
            int[] floor = new int[n];
            int[] intent = new int[n];
            long sum = 0, sumFloor = 0;
            for (int i = 0; i < n; i++)
            {
                int f = PageWindowFloor(act[i].WindowId, vertical, effArea);
                if (f > usable) f = usable;
                if (f < 1) f = 1;
                floor[i] = f;
                int d = act[i].Desired;
                if (d < f) d = f;
                if (d > usable) d = usable;
                intent[i] = d;
                sum += d;
                sumFloor += f;
            }

            if (sumFloor > usable)
            {
                long[] nf = new long[n];
                long sumNf = 0;
                for (int i = 0; i < n; i++)
                {
                    nf[i] = (long)usable * floor[i] / sumFloor;
                    if (nf[i] < 1) nf[i] = 1;
                    sumNf += nf[i];
                }
                for (int i = n - 1; i >= 0 && sumNf < usable; i--) { nf[i]++; sumNf++; }
                sum = 0; sumFloor = 0;
                for (int i = 0; i < n; i++)
                {
                    floor[i] = (int)nf[i];
                    if (intent[i] < floor[i]) intent[i] = floor[i];
                    if (intent[i] > usable) intent[i] = usable;
                    sum += intent[i];
                    sumFloor += floor[i];
                }
            }
            if (sum == usable)
            {
                for (int i = 0; i < n; i++) sizes.Add(intent[i]);
                return sizes;
            }
            if (sum > usable)
            {
                long surplus = sum - usable;
                long head = sum - sumFloor;
                for (int i = 0; i < n; i++)
                {
                    int shrink = head > 0 ? (int)((long)surplus * (intent[i] - floor[i]) / head) : 0;
                    int sz = intent[i] - shrink;
                    if (sz < floor[i]) sz = floor[i];
                    sizes.Add(sz);
                }
            }
            else
            {
                for (int i = 0; i < n; i++)
                {
                    int sz = (int)((long)usable * intent[i] / sum);
                    if (sz < floor[i]) sz = floor[i];
                    sizes.Add(sz);
                }
            }

            int diff = usable;
            for (int i = 0; i < n; i++) diff -= sizes[i];
            if (diff > 0) sizes[n - 1] += diff;
            else if (diff < 0)
            {
                int need = -diff;
                for (int i = n - 1; i >= 0 && need > 0; i--)
                {
                    if (sizes[i] > floor[i]) { sizes[i]--; need--; }
                }
            }
            return sizes;
        }

        private int PageAxisPosition(int j, List<int> sizes, int areaStart)
        {
            int pos = areaStart;
            for (int i = 0; i < j; i++) pos += sizes[i] + InnerGap;
            return pos;
        }

        private int PageMaxSlots(bool vertical) { return vertical ? RibbonSlotsV : RibbonSlotsH; }

        private int PageWindowFloor(long windowId, bool vertical, RectI effArea)
        {
            int axis = vertical ? effArea.Height : effArea.Width;
            int m = RibbonMinRatio * axis / 100;
            int specMin = 0;
            if (vertical) { int v; if (ribbonMinHeights.TryGetValue(windowId, out v)) specMin = v; }
            else { int v; if (ribbonMinWidths.TryGetValue(windowId, out v)) specMin = v; }
            if (specMin > m) m = specMin;
            if (BspTree.DefaultMinTileWidth > m) m = BspTree.DefaultMinTileWidth;
            return m;
        }

        private bool PageCanAccept(bool vertical, RectI effArea, RibbonPage page, PageWindow candidate)
        {
            if (page == null) return true;
            int actives = 0;
            long sumFloor = 0;
            for (int i = 0; i < page.Windows.Count; i++)
                if (IsActivePageWindow(page.Windows[i]))
                {
                    actives++;
                    sumFloor += PageWindowFloor(page.Windows[i].WindowId, vertical, effArea);
                }
            if (candidate != null && IsActivePageWindow(candidate))
            {
                actives++;
                sumFloor += PageWindowFloor(candidate.WindowId, vertical, effArea);
            }
            if (actives > PageMaxSlots(vertical)) return false;
            if (actives == 0) return true;
            int axis = vertical ? effArea.Height : effArea.Width;
            int usable = axis - (actives - 1) * InnerGap;
            return sumFloor <= usable;
        }

        private int PageOverflowNegotiation()
        {
            int totalMoved = 0;
            foreach (KeyValuePair<string, MonitorRibbon> kv in ribbons)
            {
                MonitorSpec mon;
                if (!monitors.TryGetValue(kv.Key, out mon)) continue;
                bool vertical = RibbonIsVertical(mon);
                int limit = PageMaxSlots(vertical);
                MonitorRibbon ribbon = kv.Value;
                int movedHere = 0;
                for (int p = ribbon.Pages.Count - 1; p >= 0; p--)
                {
                    RibbonPage page = ribbon.Pages[p];
                    int actives = 0;
                    for (int i = 0; i < page.Windows.Count; i++)
                        if (IsActivePageWindow(page.Windows[i])) actives++;
                    if (actives <= limit) continue;
                    int insertAt = p + 1;
                    RibbonPage dest = null;
                    int destActives = 0;
                    for (int i = page.Windows.Count - 1; i >= 0 && actives > limit; i--)
                    {
                        PageWindow w = page.Windows[i];
                        if (!IsActivePageWindow(w)) continue;
                        if (w.WindowId == ribbon.FocusedWindowId) continue;
                        if (dest == null || destActives >= limit)
                        {
                            dest = new RibbonPage();
                            if (insertAt > ribbon.Pages.Count) insertAt = ribbon.Pages.Count;
                            ribbon.Pages.Insert(insertAt, dest);
                            if (insertAt <= ribbon.Active) ribbon.Active++;
                            insertAt++;
                            destActives = 0;
                        }
                        dest.Windows.Insert(0, w);
                        page.Windows.RemoveAt(i);
                        actives--;
                        destActives++;
                        movedHere++;
                    }
                }
                if (movedHere > 0)
                {
                    layoutGeneration++;
                    totalMoved += movedHere;
                }
            }
            return totalMoved;
        }

        public bool SwitchPage(string monitorId, int delta)
        {
            MonitorRibbon ribbon;
            MonitorSpec mon;
            if (!TryGetRibbon(monitorId, out ribbon, out mon)) return false;
            if (ribbon.Pages.Count == 0 || delta == 0) return false;
            int step = delta > 0 ? 1 : -1;
            int target = FindRenderablePage(ribbon, ribbon.Active + step, step);
            if (target < 0 && !PageRenderable(ribbon.Pages[ribbon.Active]))
                target = FindRenderablePage(ribbon, ribbon.Active - step, -step);
            if (target < 0 || target == ribbon.Active) return false;
            ribbon.Active = target;
            return true;
        }

        private static bool PageRenderable(RibbonPage page)
        {
            if (page == null) return false;
            for (int i = 0; i < page.Windows.Count; i++)
                if (IsActivePageWindow(page.Windows[i])) return true;
            return false;
        }

        private static int FindRenderablePage(MonitorRibbon ribbon, int from, int step)
        {
            for (int p = from; p >= 0 && p < ribbon.Pages.Count; p += step)
                if (PageRenderable(ribbon.Pages[p])) return p;
            return -1;
        }

        public bool PageArrowSwitch(long focusedWindowId, int dx, int dy, bool page, string fallbackMonitorId)
        {
            string monId = null;
            if (windowMonitor.TryGetValue(focusedWindowId, out monId) && !ribbons.ContainsKey(monId)) monId = null;
            if (monId == null) monId = fallbackMonitorId;
            if (monId == null || !ribbons.ContainsKey(monId)) return false;
            MonitorRibbon ribbon;
            MonitorSpec mon;
            if (!TryGetRibbon(monId, out ribbon, out mon)) return false;
            bool vertical = RibbonIsVertical(mon);
            int direction = vertical ? (dy == 0 ? 0 : (dy > 0 ? 1 : -1)) : (dx == 0 ? 0 : (dx > 0 ? 1 : -1));
            if (direction == 0) return false;
            return SwitchPage(monId, direction);
        }

        public long RibbonNextFocusWindow(long currentWindowId, bool forward)
        {
            MonitorRibbon ribbon = null;
            string monId;
            if (currentWindowId != 0 && TryGetRibbonMonitor(currentWindowId, out monId)) ribbons.TryGetValue(monId, out ribbon);
            if (ribbon == null)
            {
                foreach (KeyValuePair<string, MonitorRibbon> kv in ribbons) { ribbon = kv.Value; break; }
            }
            if (ribbon == null || ribbon.Pages.Count == 0) return 0;
            RibbonPage page = ribbon.Pages[ribbon.Active];
            List<PageWindow> act = ActivePageWindows(page, 0);
            if (act.Count == 0) return 0;
            int idx = -1;
            for (int i = 0; i < act.Count; i++) if (act[i].WindowId == currentWindowId) { idx = i; break; }
            if (idx < 0) return act[forward ? 0 : act.Count - 1].WindowId;
            int next = (idx + (forward ? 1 : -1) + act.Count) % act.Count;
            return act[next].WindowId;
        }

        public bool FocusStripWindow(long windowId)
        {
            foreach (KeyValuePair<string, MonitorRibbon> kv in ribbons)
            {
                for (int p = 0; p < kv.Value.Pages.Count; p++)
                {
                    int idx = PageListIndexOfWindow(kv.Value.Pages[p], windowId);
                    if (idx < 0) continue;
                    kv.Value.FocusedWindowId = windowId;
                    if (IsActivePageWindow(kv.Value.Pages[p].Windows[idx])) kv.Value.Active = p;
                    return true;
                }
            }
            return false;
        }

        public List<long> GetParkedPageWindowIds(long excludedWindowId)
        {
            List<long> ids = new List<long>();
            foreach (KeyValuePair<string, MonitorRibbon> kv in ribbons)
            {
                if (!monitors.ContainsKey(kv.Key)) continue;
                for (int p = 0; p < kv.Value.Pages.Count; p++)
                {
                    if (p == kv.Value.Active) continue;
                    for (int i = 0; i < kv.Value.Pages[p].Windows.Count; i++)
                    {
                        PageWindow w = kv.Value.Pages[p].Windows[i];
                        if (w.Foreign) continue;
                        if (w.WindowId == excludedWindowId) continue;
                        ids.Add(w.WindowId);
                    }
                }
            }
            return ids;
        }

        public List<long> GetForeignActivePageWindowIds()
        {
            List<long> ids = new List<long>();
            foreach (KeyValuePair<string, MonitorRibbon> kv in ribbons)
            {
                if (!monitors.ContainsKey(kv.Key)) continue;
                if (kv.Value.Pages.Count == 0) continue;
                RibbonPage page = kv.Value.Pages[kv.Value.Active];
                for (int i = 0; i < page.Windows.Count; i++)
                {
                    PageWindow w = page.Windows[i];
                    if (w.State == PageWindowState.Foreign && !w.Foreign) ids.Add(w.WindowId);
                }
            }
            return ids;
        }

        public bool OnForegroundPageHint(long windowId)
        {
            foreach (KeyValuePair<string, MonitorRibbon> kv in ribbons)
            {
                for (int p = 0; p < kv.Value.Pages.Count; p++)
                {
                    int idx = PageListIndexOfWindow(kv.Value.Pages[p], windowId);
                    if (idx < 0) continue;
                    MonitorRibbon ribbon = kv.Value;
                    bool changed = ribbon.FocusedWindowId != windowId;
                    ribbon.FocusedWindowId = windowId;
                    if (p != ribbon.Active)
                    {
                        ribbon.Active = p;
                        changed = true;
                    }
                    return changed;
                }
            }
            return false;
        }

        public long GetPageFocusCandidate(string monitorId)
        {
            MonitorRibbon ribbon;
            MonitorSpec mon;
            if (!TryGetRibbon(monitorId, out ribbon, out mon)) return 0;
            if (ribbon.Pages.Count == 0) return 0;
            RibbonPage page = ribbon.Pages[ribbon.Active];

            int anchor = PageListIndexOfWindow(page, ribbon.FocusedWindowId);
            if (anchor >= 0 && IsActivePageWindow(page.Windows[anchor])) return page.Windows[anchor].WindowId;
            for (int i = 0; i < page.Windows.Count; i++)
            {
                PageWindow w = page.Windows[i];
                if (w.State == PageWindowState.Active && !w.Foreign) return w.WindowId;
            }
            return 0;
        }

        public DropTarget ResolveDropTarget(long draggedWindowId, int cursorX, int cursorY)
        {
            DropTarget dt = new DropTarget();

            if (!ComputePageDropPlan(draggedWindowId, cursorX, cursorY, ref dt)) return DropTarget.Empty();
            return dt;
        }

        private bool ComputePageDropPlan(long draggedWindowId, int cursorX, int cursorY, ref DropTarget dt)
        {
            MonitorRibbon srcRibbon;
            int srcPageIdx;
            int srcIdxInPage;
            PageWindow w;
            string srcMonId;
            if (!FindPageWindowLocation(draggedWindowId, out srcRibbon, out srcMonId, out srcPageIdx, out srcIdxInPage, out w)) return false;
            if (w.State != PageWindowState.Active || w.Foreign) return false;

            string targetMonId = null;
            MonitorSpec targetMon = new MonitorSpec();
            List<MonitorSpec> monByGeom = MonitorsByGeometry();
            for (int i = 0; i < monByGeom.Count; i++)
            {
                if (monByGeom[i].FullBounds.Contains(cursorX, cursorY)) { targetMonId = monByGeom[i].Id; targetMon = monByGeom[i]; break; }
            }
            if (targetMonId == null) return false;
            MonitorRibbon targetRibbon;
            ribbons.TryGetValue(targetMonId, out targetRibbon);
            bool vertical = RibbonIsVertical(targetMon);
            RectI effArea = GetEffectiveArea(targetMon.WorkArea);
            bool sameMon = string.Equals(srcMonId, targetMonId, StringComparison.OrdinalIgnoreCase);
            int activeIdx = targetRibbon != null && targetRibbon.Pages.Count > 0 ? targetRibbon.Active : -1;

            bool crossPage = !sameMon || srcPageIdx != activeIdx;
            dt.TargetMonitorId = targetMonId;

            int cursorAxis = vertical ? cursorY : cursorX;
            int waStart = vertical ? targetMon.WorkArea.Top : targetMon.WorkArea.Left;
            int waEnd = vertical ? targetMon.WorkArea.Bottom : targetMon.WorkArea.Right;
            if (cursorAxis < waStart + PageEdgeBandPx || cursorAxis >= waEnd - PageEdgeBandPx)
            {
                bool towardStart = cursorAxis < waStart + (waEnd - waStart) / 2;
                int tIdx = activeIdx + (towardStart ? -1 : 1);
                if (targetRibbon != null && tIdx >= 0 && tIdx < targetRibbon.Pages.Count &&
                    PageCanAccept(vertical, effArea, targetRibbon.Pages[tIdx], w))
                {

                    dt.Action = towardStart ? DropAction.PageInsertAfter : DropAction.PageInsertBefore;
                    dt.TargetPageIndex = tIdx;
                    dt.TargetWindowId = towardStart
                        ? LastActiveId(targetRibbon.Pages[tIdx])
                        : FirstActiveId(targetRibbon.Pages[tIdx]);
                    dt.PreviewRect = VirtualPagePreview(draggedWindowId, targetMonId, tIdx, dt.Action, dt.TargetWindowId);
                    return !dt.PreviewRect.IsEmpty;
                }

                dt.Action = towardStart ? DropAction.PageNewBefore : DropAction.PageNewAfter;
                dt.TargetPageIndex = activeIdx;
                dt.PreviewRect = RectI.FromXYWH(effArea.Left, effArea.Top, effArea.Width, effArea.Height);
                return true;
            }

            if (targetRibbon == null || activeIdx < 0)
            {
                if (!crossPage) return false;
                dt.Action = DropAction.PageNewAfter;
                dt.TargetPageIndex = -1;
                dt.PreviewRect = RectI.FromXYWH(effArea.Left, effArea.Top, effArea.Width, effArea.Height);
                return true;
            }
            RibbonPage activePage = targetRibbon.Pages[activeIdx];
            List<PageWindow> act = ActivePageWindows(activePage, draggedWindowId);
            if (act.Count == 0)
            {

                if (crossPage && PageCanAccept(vertical, effArea, activePage, w))
                {
                    dt.Action = DropAction.PageInsertAfter;
                    dt.TargetPageIndex = activeIdx;
                    dt.TargetWindowId = 0;
                    dt.PreviewRect = VirtualPagePreview(draggedWindowId, targetMonId, activeIdx, DropAction.PageInsertAfter, 0);
                    return !dt.PreviewRect.IsEmpty;
                }
                if (!crossPage) return false;
                dt.Action = DropAction.PageNewAfter;
                dt.TargetPageIndex = activeIdx;
                dt.PreviewRect = RectI.FromXYWH(effArea.Left, effArea.Top, effArea.Width, effArea.Height);
                return true;
            }
            List<int> sizes = PageSizes(act, vertical, effArea);
            int start = vertical ? effArea.Top : effArea.Left;
            int hit = -1, bestDist = int.MaxValue;
            for (int j = 0; j < act.Count; j++)
            {
                int pos = PageAxisPosition(j, sizes, start);
                int dist = cursorAxis < pos ? pos - cursorAxis : cursorAxis - (pos + sizes[j]);
                if (dist < bestDist) { bestDist = dist; hit = j; }
            }
            if (hit < 0) return false;
            int hitPos = PageAxisPosition(hit, sizes, start);
            bool firstHalf = cursorAxis < hitPos + sizes[hit] / 2;
            dt.TargetPageIndex = activeIdx;
            dt.TargetWindowId = act[hit].WindowId;

            if (!crossPage)
            {

                dt.Action = DropAction.PageSwap;
                dt.PreviewRect = VirtualPagePreview(draggedWindowId, targetMonId, activeIdx, DropAction.PageSwap, act[hit].WindowId);
                return !dt.PreviewRect.IsEmpty;
            }

            if (PageCanAccept(vertical, effArea, activePage, w))
            {
                dt.Action = firstHalf ? DropAction.PageInsertBefore : DropAction.PageInsertAfter;
                dt.PreviewRect = VirtualPagePreview(draggedWindowId, targetMonId, activeIdx, dt.Action, dt.TargetWindowId);
                return !dt.PreviewRect.IsEmpty;
            }

            dt.Action = firstHalf ? DropAction.PageNewBefore : DropAction.PageNewAfter;
            dt.PreviewRect = RectI.FromXYWH(effArea.Left, effArea.Top, effArea.Width, effArea.Height);
            return true;
        }

        private static long FirstActiveId(RibbonPage page)
        {
            for (int i = 0; i < page.Windows.Count; i++)
                if (IsActivePageWindow(page.Windows[i])) return page.Windows[i].WindowId;
            return 0;
        }

        private static long LastActiveId(RibbonPage page)
        {
            for (int i = page.Windows.Count - 1; i >= 0; i--)
                if (IsActivePageWindow(page.Windows[i])) return page.Windows[i].WindowId;
            return 0;
        }

        private RectI VirtualPagePreview(long draggedWindowId, string targetMonId, int pageIdx, DropAction action, long targetWindowId)
        {
            MonitorSpec mon;
            MonitorRibbon ribbon;
            if (targetMonId == null || !monitors.TryGetValue(targetMonId, out mon) || !ribbons.TryGetValue(targetMonId, out ribbon)) return new RectI();
            PageWindow dragged = FindPageWindow(draggedWindowId);
            if (dragged == null) return new RectI();
            bool vertical = RibbonIsVertical(mon);
            RectI effArea = GetEffectiveArea(mon.WorkArea);
            RibbonPage page = pageIdx >= 0 && pageIdx < ribbon.Pages.Count ? ribbon.Pages[pageIdx] : null;
            List<PageWindow> vList = page != null ? ActivePageWindows(page, draggedWindowId) : new List<PageWindow>();
            int insertPos = VirtualInsertPosition(vList, action, targetWindowId);
            if (action == DropAction.PageSwap && page != null)
            {

                bool targetAfter = true;
                for (int i = 0; i < page.Windows.Count; i++)
                {
                    if (page.Windows[i].WindowId == targetWindowId) { targetAfter = false; break; }
                    if (page.Windows[i].WindowId == draggedWindowId) break;
                }
                if (targetAfter) insertPos++;
            }
            vList.Insert(insertPos, dragged);
            List<int> sizes = PageSizes(vList, vertical, effArea);
            int j = vList.IndexOf(dragged);
            if (j < 0 || j >= sizes.Count) return new RectI();
            int pos = PageAxisPosition(j, sizes, vertical ? effArea.Top : effArea.Left);
            if (vertical) return RectI.FromXYWH(effArea.Left, pos, effArea.Width, sizes[j]);
            return RectI.FromXYWH(pos, effArea.Top, sizes[j], effArea.Height);
        }

        private static int VirtualInsertPosition(List<PageWindow> vList, DropAction action, long targetWindowId)
        {
            if (targetWindowId == 0)
                return action == DropAction.PageInsertBefore || action == DropAction.PageNewBefore ? 0 : vList.Count;
            for (int i = 0; i < vList.Count; i++)
            {
                if (vList[i].WindowId != targetWindowId) continue;
                if (action == DropAction.PageSwap) return i;
                return action == DropAction.PageInsertBefore ? i : i + 1;
            }
            return vList.Count;
        }

        public bool CommitDrop(long draggedWindowId, DropTarget drop)
        {
            if (drop.Action < DropAction.PageSwap) return false;
            if (drop.TargetMonitorId == null || !monitors.ContainsKey(drop.TargetMonitorId)) return false;
            MonitorRibbon srcRibbon;
            int srcPageIdx;
            int srcIdxInPage;
            PageWindow w;
            string srcMonId;
            if (!FindPageWindowLocation(draggedWindowId, out srcRibbon, out srcMonId, out srcPageIdx, out srcIdxInPage, out w)) return false;
            MonitorRibbon targetRibbon = GetOrCreateRibbon(drop.TargetMonitorId);
            MonitorSpec targetMon = monitors[drop.TargetMonitorId];
            bool vertical = RibbonIsVertical(targetMon);
            RectI effArea = GetEffectiveArea(targetMon.WorkArea);
            layoutGeneration++;

            if (!string.Equals(srcMonId, drop.TargetMonitorId, StringComparison.OrdinalIgnoreCase))
                ConvertPageMemory(w, srcRibbon.AxisLen, vertical, effArea);

            w.State = PageWindowState.Active;
            w.Foreign = false;
            w.DevianceStrikes = 0;
            windowStates[draggedWindowId] = WindowState.Normal;

            if (drop.Action == DropAction.PageSwap)
            {

                RibbonPage page = srcRibbon.Pages[srcPageIdx];
                int i = PageListIndexOfWindow(page, draggedWindowId);
                int j = PageListIndexOfWindow(page, drop.TargetWindowId);
                if (i < 0 || j < 0) return false;
                page.Windows[i] = page.Windows[j];
                page.Windows[j] = w;
                srcRibbon.FocusedWindowId = draggedWindowId;
                return true;
            }

            RemovePageWindow(srcRibbon, ref srcPageIdx, w);

            int pageIdx = drop.TargetPageIndex;
            if (drop.Action == DropAction.PageNewBefore || drop.Action == DropAction.PageNewAfter)
            {

                RibbonPage page = new RibbonPage();
                page.Windows.Add(w);
                int at = targetRibbon.Pages.Count > 0 ? targetRibbon.Active : 0;
                if (drop.Action == DropAction.PageNewAfter) at = at + 1;
                if (at > targetRibbon.Pages.Count) at = targetRibbon.Pages.Count;
                if (at < 0) at = 0;
                targetRibbon.Pages.Insert(at, page);
                targetRibbon.Active = at;
                targetRibbon.FocusedWindowId = draggedWindowId;
                return true;
            }

            if (pageIdx < 0 || pageIdx >= targetRibbon.Pages.Count) pageIdx = Math.Max(0, targetRibbon.Pages.Count - 1);
            RibbonPage targetPage = targetRibbon.Pages.Count > 0 ? targetRibbon.Pages[pageIdx] : null;
            if (targetPage == null || !PageCanAccept(vertical, effArea, targetPage, w))
            {

                RibbonPage page = new RibbonPage();
                page.Windows.Add(w);
                int at = pageIdx + 1;
                if (at > targetRibbon.Pages.Count) at = targetRibbon.Pages.Count;
                targetRibbon.Pages.Insert(at, page);
                targetRibbon.Active = at;
                targetRibbon.FocusedWindowId = draggedWindowId;
                return true;
            }
            int insertPos = 0;
            if (drop.TargetWindowId == 0) insertPos = drop.Action == DropAction.PageInsertBefore ? 0 : targetPage.Windows.Count;
            else
            {
                insertPos = targetPage.Windows.Count;
                for (int i = 0; i < targetPage.Windows.Count; i++)
                {
                    if (targetPage.Windows[i].WindowId != drop.TargetWindowId) continue;
                    insertPos = drop.Action == DropAction.PageInsertBefore ? i : i + 1;
                    break;
                }
            }
            targetPage.Windows.Insert(insertPos, w);
            targetRibbon.Active = pageIdx;
            targetRibbon.FocusedWindowId = draggedWindowId;
            return true;
        }

        private void RemovePageWindow(MonitorRibbon ribbon, ref int pageIdx, PageWindow w)
        {
            if (pageIdx < 0 || pageIdx >= ribbon.Pages.Count) return;
            RibbonPage page = ribbon.Pages[pageIdx];
            int idx = page.Windows.IndexOf(w);
            if (idx < 0) return;
            page.Windows.RemoveAt(idx);
            if (ribbon.FocusedWindowId == w.WindowId) ribbon.FocusedWindowId = 0;
            if (page.Windows.Count > 0) return;
            ribbon.Pages.RemoveAt(pageIdx);
            if (pageIdx < ribbon.Active) ribbon.Active--;
            else if (pageIdx == ribbon.Active && pageIdx >= ribbon.Pages.Count) ribbon.Active = ribbon.Pages.Count - 1;
            if (ribbon.Active < 0) ribbon.Active = 0;
            PruneEmptyRibbons();
        }

        private void ConvertPageMemory(PageWindow w, int axisOld, bool verticalNew, RectI effAreaNew)
        {
            int axisNew = verticalNew ? effAreaNew.Height : effAreaNew.Width;
            if (axisNew <= 0) return;
            if (w.ManuallyResized && axisOld > 0)
            {
                long share = (long)w.Desired * axisNew;
                int raw = (int)((share + axisOld / 2) / axisOld);
                int min = PageWindowFloor(w.WindowId, verticalNew, effAreaNew);
                if (raw < min) raw = min;
                if (raw > axisNew) raw = axisNew;
                if (raw < 1) raw = 1;
                w.Desired = raw;
            }
            else
            {
                w.Desired = axisNew / 2;
            }
            if (w.Desired > axisNew) w.Desired = axisNew;
        }

        public bool ExtractWindowToNewPage(long windowId)
        {
            MonitorRibbon ribbon;
            int pageIdx;
            int idxInPage;
            PageWindow w;
            string monId;
            if (!FindPageWindowLocation(windowId, out ribbon, out monId, out pageIdx, out idxInPage, out w)) return false;
            layoutGeneration++;
            RemovePageWindow(ribbon, ref pageIdx, w);
            RibbonPage page = new RibbonPage();
            page.Windows.Add(w);

            int at = pageIdx < ribbon.Pages.Count ? pageIdx + 1 : pageIdx;
            if (at > ribbon.Pages.Count) at = ribbon.Pages.Count;
            if (at < 0) at = 0;
            ribbon.Pages.Insert(at, page);
            ribbon.Active = at;
            ribbon.FocusedWindowId = windowId;
            return true;
        }

        public bool HandlePageLiveResize(long windowId, RectI lastRect, RectI currentRect, out List<WindowPlacement> placements)
        {
            placements = new List<WindowPlacement>();
            MonitorRibbon ribbon;
            int pageIdx;
            int idxInPage;
            PageWindow w;
            string monId;
            if (!FindPageWindowLocation(windowId, out ribbon, out monId, out pageIdx, out idxInPage, out w)) return false;
            if (pageIdx != ribbon.Active || w.State != PageWindowState.Active || w.Foreign) return false;
            if (lastRect.IsEmpty || currentRect.IsEmpty) return false;
            MonitorSpec mon;
            if (!monitors.TryGetValue(monId, out mon)) return false;
            bool vertical = RibbonIsVertical(mon);
            RectI effArea = GetEffectiveArea(mon.WorkArea);
            int axis = vertical ? effArea.Height : effArea.Width;

            List<PageWindow> act = ActivePageWindows(ribbon.Pages[pageIdx], 0);
            int k = -1;
            for (int q = 0; q < act.Count; q++) if (act[q].WindowId == windowId) { k = q; break; }
            if (k < 0) return false;
            List<int> sizes = PageSizes(act, vertical, effArea);
            int usable = axis - (act.Count - 1) * InnerGap;

            int dLeft = vertical ? currentRect.Top - lastRect.Top : currentRect.Left - lastRect.Left;
            int dRight = vertical ? currentRect.Bottom - lastRect.Bottom : currentRect.Right - lastRect.Right;
            int curAlong = vertical ? currentRect.Height : currentRect.Width;
            int dir = Math.Abs(dLeft) > Math.Abs(dRight) ? -1 : 1;

            int floorK = PageWindowFloor(windowId, vertical, effArea);
            int target = curAlong;
            if (target < floorK) target = floorK;

            int j = k + dir;
            if (j < 0 || j >= act.Count) j = k - dir;
            if (j == k || j < 0 || j >= act.Count)
            {
                target = usable;
                sizes[k] = target;
            }
            else
            {
                int floorJ = PageWindowFloor(act[j].WindowId, vertical, effArea);
                int maxK = sizes[k] + sizes[j] - floorJ;
                if (target > maxK) target = maxK;
                if (target < floorK) target = floorK;

                long others = 0;
                for (int q = 0; q < act.Count; q++) if (q != k && q != j) others += sizes[q];
                sizes[k] = target;
                sizes[j] = usable - target - (int)others;
                if (sizes[j] < floorJ)
                {

                    sizes[j] = floorJ;
                    sizes[k] = usable - floorJ - (int)others;
                    if (sizes[k] < floorK) sizes[k] = floorK;
                }
            }

            for (int q = 0; q < act.Count; q++)
            {
                PageWindow node = act[q];
                if (q == k || sizes[q] < node.Desired)
                {
                    int floorQ = PageWindowFloor(node.WindowId, vertical, effArea);
                    node.Desired = sizes[q] < floorQ ? floorQ : sizes[q];
                    node.ManuallyResized = true;
                }
            }

            int start = vertical ? effArea.Top : effArea.Left;
            for (int q = 0; q < act.Count; q++)
            {
                int pos = PageAxisPosition(q, sizes, start);
                if (vertical)
                    placements.Add(new WindowPlacement(act[q].WindowId, monId, RectI.FromXYWH(effArea.Left, pos, effArea.Width, sizes[q])));
                else
                    placements.Add(new WindowPlacement(act[q].WindowId, monId, RectI.FromXYWH(pos, effArea.Top, sizes[q], effArea.Height)));
            }
            return true;
        }

        public bool StripDevianceTick(long windowId, bool deviant)
        {
            PageWindow node = FindPageWindow(windowId);
            if (node == null) return false;
            if (!deviant) { node.DevianceStrikes = 0; return false; }
            node.DevianceStrikes++;
            return node.DevianceStrikes >= 3;
        }

        public void ClearStripDeviance(long windowId)
        {
            PageWindow node = FindPageWindow(windowId);
            if (node != null) node.DevianceStrikes = 0;
        }

        public void MarkStripForeign(long windowId)
        {
            PageWindow node = FindPageWindow(windowId);
            if (node == null) return;
            node.Foreign = true;
            windowStates[windowId] = WindowState.Foreign;
            node.State = PageWindowState.Foreign;
        }

        public bool TryReenrollForeign(long windowId)
        {
            PageWindow node = FindPageWindow(windowId);
            if (node == null || !node.Foreign) return false;
            node.Foreign = false;
            node.DevianceStrikes = 0;
            node.State = PageWindowState.Active;
            windowStates[windowId] = WindowState.Normal;
            MonitorRibbon ribbon;
            int pageIdx;
            int idxInPage;
            string monId;
            if (!FindPageWindowLocation(windowId, out ribbon, out monId, out pageIdx, out idxInPage, out node)) return true;
            bool vertical = false;
            RectI effArea = new RectI();
            MonitorSpec mon;
            if (monitors.TryGetValue(monId, out mon))
            {
                vertical = RibbonIsVertical(mon);
                effArea = GetEffectiveArea(mon.WorkArea);
            }
            if (!PageFitsAfterHeal(vertical, effArea, ribbon.Pages[pageIdx], node))
                ExtractWindowToNewPage(windowId);
            return true;
        }

        private bool PageFitsAfterHeal(bool vertical, RectI effArea, RibbonPage page, PageWindow healed)
        {
            if (page == null) return true;
            int actives = 1;
            long sumFloor = 0;
            for (int i = 0; i < page.Windows.Count; i++)
            {
                PageWindow w = page.Windows[i];
                if (w == healed || !IsActivePageWindow(w)) continue;
                actives++;
                sumFloor += PageWindowFloor(w.WindowId, vertical, effArea);
            }
            if (actives > PageMaxSlots(vertical)) return false;
            int axis = vertical ? effArea.Height : effArea.Width;
            if (axis < 1) axis = 1;
            int usable = axis - (actives - 1) * InnerGap;
            sumFloor += PageWindowFloor(healed.WindowId, vertical, effArea);
            return sumFloor <= usable;
        }

        public int HealAllStickyForeign()
        {
            List<long> ids = new List<long>();
            foreach (KeyValuePair<string, MonitorRibbon> kv in ribbons)
                for (int p = 0; p < kv.Value.Pages.Count; p++)
                    for (int i = 0; i < kv.Value.Pages[p].Windows.Count; i++)
                        if (kv.Value.Pages[p].Windows[i].Foreign)
                            ids.Add(kv.Value.Pages[p].Windows[i].WindowId);
            int healed = 0;
            for (int i = 0; i < ids.Count; i++)
                if (TryReenrollForeign(ids[i])) healed++;
            return healed;
        }

        public bool IsStripForeign(long windowId)
        {
            PageWindow node = FindPageWindow(windowId);
            return node != null && node.Foreign;
        }

        public void ResetRibbonRatios()
        {
            foreach (KeyValuePair<string, MonitorRibbon> kv in ribbons)
            {
                MonitorSpec mon;
                if (!monitors.TryGetValue(kv.Key, out mon)) continue;
                bool vertical = RibbonIsVertical(mon);
                RectI effArea = GetEffectiveArea(mon.WorkArea);
                int axis = vertical ? effArea.Height : effArea.Width;
                for (int p = 0; p < kv.Value.Pages.Count; p++)
                {
                    RibbonPage page = kv.Value.Pages[p];
                    int n = 0;
                    for (int i = 0; i < page.Windows.Count; i++) if (IsActivePageWindow(page.Windows[i])) n++;
                    int def = n > 0 ? (axis - (n - 1) * InnerGap) / n : axis;
                    if (def < 1) def = 1;
                    for (int i = 0; i < page.Windows.Count; i++)
                    {
                        page.Windows[i].Desired = def;
                        page.Windows[i].ManuallyResized = false;
                    }
                }
            }
        }

        public string StripDump(string monitorId)
        {
            MonitorRibbon ribbon;
            if (monitorId == null || !ribbons.TryGetValue(monitorId, out ribbon)) return "<none>";
            System.Text.StringBuilder b = new System.Text.StringBuilder();
            for (int p = 0; p < ribbon.Pages.Count; p++)
            {
                if (p > 0) b.Append('|');
                b.Append('p').Append(p).Append('[');
                for (int i = 0; i < ribbon.Pages[p].Windows.Count; i++)
                {
                    if (i > 0) b.Append(';');
                    PageWindow w = ribbon.Pages[p].Windows[i];
                    b.Append(w.WindowId).Append(':').Append(w.Desired).Append(':')
                        .Append(w.State == PageWindowState.Active ? "A" : (w.State == PageWindowState.Minimized ? "m" : "F"))
                        .Append(w.Foreign ? '!' : '-');
                }
                b.Append(']');
            }
            b.Append("|act=").Append(ribbon.Active).Append("|axis=").Append(ribbon.AxisLen);
            return b.ToString();
        }

        private MonitorRibbon GetOrCreateRibbon(string monitorId)
        {
            MonitorRibbon ribbon;
            if (!ribbons.TryGetValue(monitorId, out ribbon))
            {
                ribbon = new MonitorRibbon();
                ribbons[monitorId] = ribbon;
            }
            return ribbon;
        }

        private bool TryGetRibbon(string monitorId, out MonitorRibbon ribbon, out MonitorSpec mon)
        {
            ribbon = null; mon = new MonitorSpec();
            return monitorId != null && ribbons.TryGetValue(monitorId, out ribbon) && monitors.TryGetValue(monitorId, out mon);
        }

        private static bool RibbonIsVertical(MonitorSpec mon)
        {
            return mon.WorkArea.Height > mon.WorkArea.Width;
        }

        private bool TryGetRibbonMonitor(long windowId, out string monitorId)
        {
            monitorId = null;
            if (windowId == 0) return false;
            foreach (KeyValuePair<string, MonitorRibbon> kv in ribbons)
            {
                if (PageIndexOfWindow(kv.Value, windowId) >= 0) { monitorId = kv.Key; return true; }
            }
            return false;
        }

        private static int PageIndexOf(int flat, MonitorRibbon ribbon)
        {
            int seen = 0;
            for (int p = 0; p < ribbon.Pages.Count; p++)
            {
                if (flat < seen + ribbon.Pages[p].Windows.Count) return p;
                seen += ribbon.Pages[p].Windows.Count;
            }
            return ribbon.Pages.Count - 1;
        }

        private static int PageIndexOfWindow(MonitorRibbon ribbon, long windowId)
        {
            int seen = 0;
            for (int p = 0; p < ribbon.Pages.Count; p++)
            {
                int idx = PageListIndexOfWindow(ribbon.Pages[p], windowId);
                if (idx >= 0) return seen + idx;
                seen += ribbon.Pages[p].Windows.Count;
            }
            return -1;
        }

        private static PageWindow GetPageWindow(MonitorRibbon ribbon, int flat)
        {
            int seen = 0;
            for (int p = 0; p < ribbon.Pages.Count; p++)
            {
                if (flat < seen + ribbon.Pages[p].Windows.Count) return ribbon.Pages[p].Windows[flat - seen];
                seen += ribbon.Pages[p].Windows.Count;
            }
            return null;
        }

        private static int PageListIndexOfWindow(RibbonPage page, long windowId)
        {
            if (windowId == 0) return -1;
            for (int i = 0; i < page.Windows.Count; i++)
                if (page.Windows[i].WindowId == windowId) return i;
            return -1;
        }

        private PageWindow FindPageWindow(long windowId)
        {
            foreach (KeyValuePair<string, MonitorRibbon> kv in ribbons)
            {
                for (int p = 0; p < kv.Value.Pages.Count; p++)
                {
                    int idx = PageListIndexOfWindow(kv.Value.Pages[p], windowId);
                    if (idx >= 0) return kv.Value.Pages[p].Windows[idx];
                }
            }
            return null;
        }

        private bool FindPageWindowLocation(long windowId, out MonitorRibbon ribbon, out string monitorId, out int pageIdx, out int idxInPage, out PageWindow w)
        {
            ribbon = null; monitorId = null; pageIdx = -1; idxInPage = -1; w = null;
            foreach (KeyValuePair<string, MonitorRibbon> kv in ribbons)
            {
                for (int pg = 0; pg < kv.Value.Pages.Count; pg++)
                {
                    int idx = PageListIndexOfWindow(kv.Value.Pages[pg], windowId);
                    if (idx < 0) continue;
                    ribbon = kv.Value; monitorId = kv.Key; pageIdx = pg; idxInPage = idx;
                    w = kv.Value.Pages[pg].Windows[idx];
                    return true;
                }
            }
            return false;
        }

        private void PruneEmptyRibbons()
        {
            List<string> emptyRibbons = new List<string>();
            foreach (KeyValuePair<string, MonitorRibbon> kv in ribbons)
                if (kv.Value.Pages.Count == 0) emptyRibbons.Add(kv.Key);
            for (int i = 0; i < emptyRibbons.Count; i++) ribbons.Remove(emptyRibbons[i]);
        }

        private void RibbonRemoveWindow(long windowId)
        {
            foreach (KeyValuePair<string, MonitorRibbon> kv in ribbons)
            {
                MonitorRibbon ribbon = kv.Value;
                for (int p = 0; p < ribbon.Pages.Count; p++)
                {
                    RibbonPage page = ribbon.Pages[p];
                    int idx = PageListIndexOfWindow(page, windowId);
                    if (idx < 0) continue;
                    page.Windows.RemoveAt(idx);
                    if (page.Windows.Count == 0)
                    {
                        ribbon.Pages.RemoveAt(p);
                        if (p < ribbon.Active) ribbon.Active--;
                        else if (p == ribbon.Active && p >= ribbon.Pages.Count) ribbon.Active = ribbon.Pages.Count - 1;
                        if (ribbon.Active < 0) ribbon.Active = 0;
                    }
                    if (ribbon.FocusedWindowId == windowId) ribbon.FocusedWindowId = 0;
                    break;
                }
            }
            ribbonMinWidths.Remove(windowId);
            ribbonMinHeights.Remove(windowId);
            pageMemoryStash.Remove(windowId);
        }
    }
    public static class WindowPolicy
    {
        public static bool ShouldRestoreMaximized(WindowState state, bool enabled)
        { return enabled && state == WindowState.Maximized; }
    }

    public static class ExclusionRules
    {
        public static bool Matches(string rules, string value, bool substring)
        {
            if (string.IsNullOrEmpty(rules) || string.IsNullOrEmpty(value)) return false;
            string[] tokens = rules.Split(new char[] { ';' });
            for (int i = 0; i < tokens.Length; i++)
            {
                string token = tokens[i].Trim();
                if (token.Length > 0 && (substring ? value.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0 : string.Equals(token, value, StringComparison.OrdinalIgnoreCase))) return true;
            }
            return false;
        }
        public static string Add(string rules, string value)
        { return Matches(rules, value, false) ? rules : (string.IsNullOrEmpty(rules) ? value : rules + ";" + value); }
    }
    public sealed class Settings
    {
        public string StartMode = "last";
        public string LastMode = "tiling";
        public string Language = "auto";
        public int Gaps = 6;
        public bool TileMaximized;
        public bool ReflowOnMinimize = true;
        public int HeartbeatMs = 5000;
        public bool Log;
        public string LogLevel = "info";

        public string HotkeyCycle = "Ctrl+Alt+C";

        public bool TopBarEnabled = false;
        public string HotkeyFloat = "Ctrl+Alt+F";
        public string HotkeyReset = "Ctrl+Alt+R";
        public string ExcludeProcess = "";
        public string ExcludeClass = "";
        public string ExcludeTitleSubstring = "";

        public int RibbonSlotsH = 3;
        public int RibbonSlotsV = 2;
        public int RibbonMinRatio = 30;
        public int IniVersion = 2;

        public static Settings Parse(string text)
        {
            Settings s = new Settings();
            if (string.IsNullOrEmpty(text)) return s;
            string[] lines = text.TrimStart(new char[] { '\uFEFF' }).Replace("\r", "").Split(new char[] { '\n' });
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";")) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq).Trim().ToLowerInvariant();
                string value = line.Substring(eq + 1).Trim();
                int comment = value.IndexOf('#'); if (comment >= 0) value = value.Substring(0, comment).Trim();
                int n;
                switch (key)
                {
                    case "language": if (value == "auto" || value == "ru" || value == "en") s.Language = value; break;
                    case "last_mode": if (value == "off" || value == "cascade" || value == "tiling" || value == "ribbon") s.LastMode = value; break;
                    case "start_mode": if (value == "off" || value == "cascade" || value == "tiling" || value == "ribbon" || value == "last") s.StartMode = value; break;
                    case "gaps": if (int.TryParse(value, out n) && n >= 0 && n <= 16 && n % 2 == 0) s.Gaps = n; break;
                    case "tile_maximized": s.TileMaximized = value == "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase); break;
                    case "reflow_on_minimize": s.ReflowOnMinimize = value == "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase); break;
                    case "heartbeat_ms": if (int.TryParse(value, out n) && n >= 250 && n <= 60000) s.HeartbeatMs = n; break;
                    case "log": s.Log = value == "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase); break;
                    case "log_level": if (value == "info" || value == "debug") s.LogLevel = value; break;
                    case "hotkey_cycle": uint modsHotkeyCycle, keyHotkeyCycle; if (HotkeyParser.TryParse(value, out modsHotkeyCycle, out keyHotkeyCycle)) s.HotkeyCycle = value; break;
                    case "topbar_enabled": s.TopBarEnabled = value == "1"; break;
                    case "version": int.TryParse(value, out s.IniVersion); break;
                    case "hotkey_float": uint modsHotkeyFloat, keyHotkeyFloat; if (HotkeyParser.TryParse(value, out modsHotkeyFloat, out keyHotkeyFloat)) s.HotkeyFloat = value; break;
                    case "hotkey_reset": uint modsHotkeyReset, keyHotkeyReset; if (HotkeyParser.TryParse(value, out modsHotkeyReset, out keyHotkeyReset)) s.HotkeyReset = value; break;
                    case "exclude_process": s.ExcludeProcess = value; break;
                    case "exclude_class": s.ExcludeClass = value; break;
                    case "exclude_title_substring": s.ExcludeTitleSubstring = value; break;
                    case "ribbon_slots_h": if (int.TryParse(value, out n) && n >= 1 && n <= 8) s.RibbonSlotsH = n; break;
                    case "ribbon_slots_v": if (int.TryParse(value, out n) && n >= 1 && n <= 8) s.RibbonSlotsV = n; break;
                    case "ribbon_min_ratio": if (int.TryParse(value, out n) && n >= 5 && n <= 80) s.RibbonMinRatio = n; break;
                }
            }

            if (s.HotkeyCycle == "Win+Shift+T" || s.HotkeyCycle == "Win+Alt+T" || s.HotkeyCycle == "Ctrl+Alt+T") s.HotkeyCycle = "Ctrl+Alt+C";
            if (s.HotkeyFloat == "Win+Shift+F" || s.HotkeyFloat == "Win+Alt+F") s.HotkeyFloat = "Ctrl+Alt+F";
            if (s.HotkeyReset == "Win+Shift+R" || s.HotkeyReset == "Win+Alt+X") s.HotkeyReset = "Ctrl+Alt+R";

            if (s.IniVersion < 2)
            {
                if (s.RibbonMinRatio == 20) s.RibbonMinRatio = 30;
                s.IniVersion = 2;
            }
            return s;
        }
        public string ToText()
        {
            return string.Join("\r\n", new string[] { "version=2", "start_mode=" + StartMode, "last_mode=" + LastMode, "language=" + Language, "gaps=" + Gaps, "tile_maximized=" + (TileMaximized ? "1" : "0"), "reflow_on_minimize=" + (ReflowOnMinimize ? "1" : "0"), "heartbeat_ms=" + HeartbeatMs, "log=" + (Log ? "1" : "0"), "log_level=" + LogLevel, "hotkey_cycle=" + HotkeyCycle, "hotkey_float=" + HotkeyFloat, "hotkey_reset=" + HotkeyReset, "exclude_process=" + ExcludeProcess, "exclude_class=" + ExcludeClass, "exclude_title_substring=" + ExcludeTitleSubstring, "ribbon_slots_h=" + RibbonSlotsH, "ribbon_slots_v=" + RibbonSlotsV, "ribbon_min_ratio=" + RibbonMinRatio, "topbar_enabled=" + (TopBarEnabled ? "1" : "0") }) + "\r\n";
        }
    }

    public static class HotkeyParser
    {
        public static bool TryParse(string value, out uint modifiers, out uint key)
        {
            modifiers = 0; key = 0; if (string.IsNullOrEmpty(value)) return false;
            string[] parts = value.Split(new char[] { '+' });
            for (int i = 0; i < parts.Length; i++)
            {
                string p = parts[i].Trim();
                if (p.Equals("Win", StringComparison.OrdinalIgnoreCase)) modifiers |= 8;
                else if (p.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) || p.Equals("Control", StringComparison.OrdinalIgnoreCase)) modifiers |= 2;
                else if (p.Equals("Alt", StringComparison.OrdinalIgnoreCase)) modifiers |= 1;
                else if (p.Equals("Shift", StringComparison.OrdinalIgnoreCase)) modifiers |= 4;
                else
                {
                    if (key != 0) return false;
                    if (p.Length == 1 && ((p[0] >= 'A' && p[0] <= 'Z') || (p[0] >= 'a' && p[0] <= 'z') || (p[0] >= '0' && p[0] <= '9'))) key = (uint)char.ToUpperInvariant(p[0]);
                    else if (p.StartsWith("F", StringComparison.OrdinalIgnoreCase)) { int n; if (!int.TryParse(p.Substring(1), out n) || n < 1 || n > 24) return false; key = (uint)(0x70 + n - 1); }
                    else return false;
                }
            }
            return key != 0 && modifiers != 0;
        }
    }
    public sealed class SessionEntry
    {
        public long Hwnd;
        public int ProcessId;
        public string MonitorId;
        public RectI Bounds;
        public SessionEntry(long hwnd, int processId, string monitorId, RectI bounds) { Hwnd = hwnd; ProcessId = processId; MonitorId = monitorId ?? ""; Bounds = bounds; }
    }

    public static class SessionStore
    {
        public static string Serialize(IList<SessionEntry> entries)
        {
            System.Text.StringBuilder b = new System.Text.StringBuilder();
            for (int i=0;i<entries.Count;i++) b.Append("v1|hwnd=0x").Append(entries[i].Hwnd.ToString("X8")).Append("|pid=").Append(entries[i].ProcessId).Append("|mon=").Append(entries[i].MonitorId.Replace("|","_")).Append("|rect=").Append(entries[i].Bounds.Left).Append(',').Append(entries[i].Bounds.Top).Append(',').Append(entries[i].Bounds.Width).Append(',').Append(entries[i].Bounds.Height).Append("\r\n");
            return b.ToString();
        }
        public static List<SessionEntry> Parse(string text)
        {
            List<SessionEntry> list=new List<SessionEntry>(); if(string.IsNullOrEmpty(text))return list;
            string[] lines=text.TrimStart(new char[] { '\uFEFF' }).Replace("\r","").Split(new char[] { '\n' });
            for(int i=0;i<lines.Length;i++) { string[] p=lines[i].Split(new char[] { '|' }); if(p.Length!=5||p[0]!="v1"||!p[1].StartsWith("hwnd=0x")||!p[2].StartsWith("pid=")||!p[3].StartsWith("mon=")||!p[4].StartsWith("rect="))continue; try { long hwnd=Convert.ToInt64(p[1].Substring(5),16); int pid=Convert.ToInt32(p[2].Substring(4)); string mon=p[3].Substring(4); string[] r=p[4].Substring(5).Split(new char[] { ',' }); int x=Convert.ToInt32(r[0]),y=Convert.ToInt32(r[1]),w=Convert.ToInt32(r[2]),h=Convert.ToInt32(r[3]); if(hwnd!=0&&pid>0&&w>0&&h>0)list.Add(new SessionEntry(hwnd,pid,mon,RectI.FromXYWH(x,y,w,h))); } catch {} }
            return list;
        }
    }

    public sealed class SyncScheduler
    {
        private readonly int heartbeatMs;
        private long next;
        public SyncScheduler(int heartbeat) { heartbeatMs = heartbeat; }
        public void Completed(long now) { next = now + heartbeatMs; }
        public void Request(long now, int delay) { next = now + Math.Max(30, delay); }
        public bool IsDue(long now) { return now >= next; }
    }

    public static class LogFormat
    {
        public static string Format(DateTime time, string level, string message) { return time.ToString("yyyy-MM-dd HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture) + " " + level.ToUpperInvariant() + " " + message.Replace("\r", " ").Replace("\n", " "); }
    }
    public sealed class ModeController
    {
        private LayoutMode currentMode;
        private Dictionary<long, RectI> originalBounds = new Dictionary<long, RectI>();

        public ModeController()
        {
            currentMode = LayoutMode.Tiling;
        }

        public LayoutMode CurrentMode { get { return currentMode; } }

        public LayoutMode CycleMode()
        {
            switch (currentMode)
            {
                case LayoutMode.Tiling:
                    currentMode = LayoutMode.Off;
                    break;
                case LayoutMode.Off:
                    currentMode = LayoutMode.Cascade;
                    break;
                case LayoutMode.Cascade:
                    currentMode = LayoutMode.Ribbon;
                    break;
                case LayoutMode.Ribbon:
                    currentMode = LayoutMode.Tiling;
                    break;
                default:
                    currentMode = LayoutMode.Off;
                    break;
            }
            return currentMode;
        }

        public bool SetMode(LayoutMode mode)
        {
            if (currentMode == mode) return false;
            currentMode = mode;
            return true;
        }

        public void RecordOriginalBoundsOnce(long windowId, RectI bounds)
        {
            if (bounds.IsEmpty) return;
            if (!originalBounds.ContainsKey(windowId))
            {
                originalBounds[windowId] = bounds;
            }
        }

        public Dictionary<long, RectI> GetOriginalBoundsSnapshot() { return new Dictionary<long, RectI>(originalBounds); }

        public bool TryGetOriginalBounds(long windowId, out RectI bounds)
        {
            return originalBounds.TryGetValue(windowId, out bounds);
        }

        public bool ObserveOffBounds(long windowId, RectI bounds, bool restoring)
        {
            RectI original;
            if (restoring || currentMode != LayoutMode.Off || bounds.IsEmpty ||
                !originalBounds.TryGetValue(windowId, out original) || bounds.ApproxEquals(original, 2)) return false;
            return ForgetWindow(windowId);
        }

        public bool ForgetWindow(long windowId)
        {
            return originalBounds.Remove(windowId);
        }

        public void PruneDeadWindows(HashSet<long> aliveWindowIds)
        {
            List<long> dead = new List<long>();
            foreach (long id in originalBounds.Keys)
            {
                if (!aliveWindowIds.Contains(id)) dead.Add(id);
            }
            for (int i = 0; i < dead.Count; i++)
            {
                originalBounds.Remove(dead[i]);
            }
        }

        public List<WindowPlacement> BuildRestorePlan(HashSet<long> restorableIds)
        {
            List<WindowPlacement> plan = new List<WindowPlacement>();
            foreach (KeyValuePair<long, RectI> kv in originalBounds)
            {
                if (restorableIds.Contains(kv.Key))
                {
                    plan.Add(new WindowPlacement(kv.Key, "", kv.Value));
                }
            }
            return plan;
        }

        public int TrackedCount { get { return originalBounds.Count; } }
    }
    public static class UiStrings
    {
        public static string Language = "auto";
        private static bool Russian { get { return Language == "ru" || (Language == "auto" && System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ru"); } }
        public static string JournalFailed { get { return Russian ? "Не удалось сохранить позиции; раскладка приостановлена" : "Cannot save positions; tiling paused"; } }
        public static string Text(string value)
        {
            switch (value)
            {
                case "None": return Russian ? "Нет" : value;
                case "Unavailable (use tray)": return Russian ? "Недоступно (используйте трей)" : value;
                case "A previous session ended unexpectedly. Restore saved window positions?": return Russian ? "Предыдущий сеанс завершился аварийно. Восстановить исходные позиции окон?" : value;
                case "Some windows could not be matched or restored. Automatic tiling remains paused until this is resolved.": return Russian ? "Часть окон пока не восстановлена. Автоматическая раскладка приостановлена; повторите восстановление через меню." : value;
                case "Mode: Off (Restore)": return Russian ? "Режим: выключено (восстановить окна)" : value;
                case "Mode: Cascade": return Russian ? "Режим: каскад" : value;
                case "Mode: Tiling": return Russian ? "Режим: плитки" : value;
                case "Mode: Ribbon": return Russian ? "Режим: лента" : value;
                case "Do not manage": return Russian ? "Не управлять" : value;
                case "This window (until closed)": return Russian ? "Этим окном (до закрытия)" : value;
                case "Retry saved positions recovery": return Russian ? "Повторить восстановление позиций" : value;
                case "No unfinished recovery": return Russian ? "Незавершённого восстановления нет" : "No unfinished recovery";
                case "Undo last layout": return Russian ? "Отменить последнюю раскладку" : value;

                case "About": return Russian ? "О программе" : value;
                case "tray menu": return Russian ? "меню трея" : value;

                case "Top bar": return Russian ? "Топ-бар" : value;

                case "Cascade home: ": return Russian ? "Каскад-дом: " : value;
                case "primary monitor": return Russian ? "основной монитор" : value;
                case "each monitor": return Russian ? "на каждом мониторе" : value;
                case "cards: ": return Russian ? "карты: " : value;

                case "windows: ": return Russian ? "окна: " : value;
                case "page ": return Russian ? "стр " : value;
                case "WINDOW: TILED": return Russian ? "Окно: плитка" : value;
                case "WINDOW: FLOATING": return Russian ? "Окно: свободное" : value;

                case "Window to its own page": return Russian ? "Окно — на отдельный экран" : value;
                case "STRIP: UNMANAGED": return Russian ? "Окно сопротивляется раскладке — выведено из управления. Кликните его, чтобы вернуть." : "Window resists the layout — unmanaged. Click it to re-include.";
                case "EXCLUDED": return Russian ? "исключено" : "excluded";
                case "MODE: ": return Russian ? "Режим: " : value;
                case "Cycle Mode (": return Russian ? "Переключить режим (" : value;
                case "Gap: ": return Russian ? "Зазор: " : value;
                case "px": return Russian ? " пкс" : value;
                case "Reset Split Proportions (": return Russian ? "Сбросить пропорции (" : value;
                case "Cascade has no split proportions": return Russian ? "В каскаде нет пропорций" : value;
                case "Float/Tile Active Window (": return Russian ? "Свободное окно / плитка (" : value;
                case "hotkey unavailable": return Russian ? "сочетание недоступно" : value;
                case "TILING": return Russian ? "ПЛИТКИ" : value;
                case "CASCADE": return Russian ? "КАСКАД" : value;
                case "RIBBON": return Russian ? "ЛЕНТА" : value;
                case "Ribbon grid": return Russian ? "Сетка ленты" : value;
                case "previous pages": return Russian ? "предыдущие экраны" : "previous pages";
                case "next pages": return Russian ? "следующие экраны" : "next pages";
                case "Autostart": return Russian ? "Автозапуск с Windows" : "Autostart with Windows";
                case "on": return Russian ? "вкл" : "on";
                case "off": return Russian ? "выкл" : "off";
                case "registry error": return Russian ? "ошибка реестра" : "registry error";
                case "Slots (landscape): ": return Russian ? "Окон на экране (гориз.): " : value;
                case "Slots (portrait): ": return Russian ? "Окон на экране (верт.): " : value;
                case "Min window share: ": return Russian ? "Мин. доля окна: " : value;
                case "OFF": return Russian ? "ВЫКЛЮЧЕНО" : value;
                default: return value;
            }
        }
        public static string AlreadyRunning { get { return Russian ? "SmartMouseTiler уже запущен." : "SmartMouseTiler is already running."; } }
        public static string ExitRestore { get { return Russian ? "Выход (восстановить окна)" : "Exit (Restore Windows)"; } }
        public static string ExcludeActiveApp { get { return Russian ? "Исключить активное приложение" : "Exclude Active Application"; } }
        public static string Overflow(int count) { return count <= 0 ? "" : string.Format(Russian ? "Не удалось разместить окон: {0}" : "{0} windows could not be tiled", count); }
    }
    internal static class NativeMethods
    {
        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
        public delegate bool MonitorEnumDelegate(IntPtr hMonitor, IntPtr hdcMonitor, ref RECT lprcMonitor, IntPtr dwData);
        public delegate void WinEventDelegate(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime);
        private delegate bool SetProcessDpiAwarenessContextDelegate(IntPtr value);
        private delegate int SetProcessDpiAwarenessDelegate(int value);

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MINMAXINFO
        {
            public POINT ptReserved;
            public POINT ptMaxSize;
            public POINT ptMaxPosition;
            public POINT ptMinTrackSize;
            public POINT ptMaxTrackSize;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct MONITORINFOEX
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string szDevice;
        }

        public const int GWL_STYLE = -16;
        public const int GWL_EXSTYLE = -20;

        public const int WS_CHILD = 0x40000000;
        public const int WS_DISABLED = 0x08000000;
        public const int WS_CAPTION = 0x00C00000;
        public const int WS_THICKFRAME = 0x00040000;
        public const int WS_POPUP = unchecked((int)0x80000000);

        public const int WS_EX_TOPMOST = 0x00000008;
        public const int WS_EX_TRANSPARENT = 0x00000020;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_EX_NOACTIVATE = 0x08000000;

        public const uint GW_OWNER = 4;
        public const uint GW_HWNDPREV = 3;

        public const uint MONITOR_DEFAULTTONEAREST = 2;

        public const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
        public const int DWMWA_CLOAKED = 14;

        public const int SW_RESTORE = 9;
        public const int SW_MINIMIZE = 6;
        public const uint VK_LEFT = 0x25;
        public const uint VK_UP = 0x26;
        public const uint VK_RIGHT = 0x27;
        public const uint VK_DOWN = 0x28;

        public const uint SWP_NOZORDER = 0x0004;
        public const uint SWP_NOACTIVATE = 0x0010;

        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_ASYNCWINDOWPOS = 0x4000;

        public const uint WM_GETMINMAXINFO = 0x0024;
        public const uint WM_DISPLAYCHANGE = 0x007E;
        public const uint WM_DPICHANGED = 0x02E0;
        public const uint WM_HOTKEY = 0x0312;

        public const uint SMTO_ABORTIFHUNG = 0x0002;

        public const uint MOD_ALT = 0x0001;
        public const uint MOD_CONTROL = 0x0002;
        public const uint MOD_SHIFT = 0x0004;
        public const uint MOD_WIN = 0x0008;
        public const uint MOD_NOREPEAT = 0x4000;

        public const uint VK_C = 0x43;

        public const uint ABM_NEW = 0, ABM_REMOVE = 1, ABM_QUERYPOS = 2, ABM_SETPOS = 3;
        public const uint ABE_TOP = 1;

        public const uint WM_TOPBAR_CALLBACK = 0x0400 + 0x0BAF;
        public const int WM_CLOSE_MSG = 0x0010, WM_SYSCOMMAND_MSG = 0x0112, SC_CLOSE_CMD = 0xF060;

        private static int taskbarCreatedMsg;
        public static int TaskbarCreatedMsg
        {
            get
            {
                if (taskbarCreatedMsg == 0) taskbarCreatedMsg = RegisterWindowMessage("TaskbarCreated");
                return taskbarCreatedMsg;
            }
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int RegisterWindowMessage(string name);
        public const int VK_LBUTTON = 0x01;

        public const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
        public const uint EVENT_SYSTEM_MOVESIZESTART = 0x000A;
        public const uint EVENT_SYSTEM_MOVESIZEEND = 0x000B;
        public const uint EVENT_SYSTEM_MINIMIZESTART = 0x0016;
        public const uint EVENT_SYSTEM_MINIMIZEEND = 0x0017;
        public const uint EVENT_OBJECT_CREATE = 0x8000;
        public const uint EVENT_OBJECT_DESTROY = 0x8001;
        public const uint EVENT_OBJECT_SHOW = 0x8002;
        public const uint EVENT_OBJECT_HIDE = 0x8003;
        public const uint EVENT_OBJECT_LOCATIONCHANGE = 0x800B;
        public const uint EVENT_OBJECT_CLOAKED = 0x8017;
        public const uint EVENT_OBJECT_UNCLOAKED = 0x8018;

        public const uint WINEVENT_OUTOFCONTEXT = 0x0000;
        public const uint WINEVENT_SKIPOWNPROCESS = 0x0002;

        public const int ERROR_ACCESS_DENIED = 5;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr LoadLibrary(string lpFileName);

        [DllImport("kernel32.dll", CharSet = CharSet.Ansi)]
        public static extern IntPtr GetProcAddress(IntPtr hModule, string procName);

        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        [DllImport("user32.dll")]
        public static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr hmodWinEventProc, WinEventDelegate lpfnWinEventProc, uint idProcess, uint idThread, uint dwFlags);

        [DllImport("user32.dll")]
        public static extern bool UnhookWinEvent(IntPtr hWinEventHook);

        [DllImport("user32.dll")]
        public static extern bool EnumWindows(EnumWindowsProc enumProc, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr lprcClip, MonitorEnumDelegate lpfnEnum, IntPtr dwData);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFOEX lpmi);

        [DllImport("user32.dll")]
        public static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

        [DllImport("user32.dll")]
        public static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);

        [DllImport("user32.dll")]
        public static extern IntPtr SetWindowsHookEx(int idHook, LowLevelMouseProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll")]
        public static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll")]
        public static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern int GetMessage(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

        [DllImport("user32.dll")]
        public static extern bool PostThreadMessage(uint idThread, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll")]
        public static extern uint GetCurrentThreadId();

        public delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);

        public const int WH_MOUSE_LL = 14;
        public const int HC_ACTION = 0;
        public const uint WM_MOUSEWHEEL = 0x020A;
        public const uint WM_QUIT = 0x0012;
        public const uint VK_SHIFT = 0x10;
        public const uint VK_CONTROL = 0x11;
        public const uint VK_MENU = 0x12;

        [StructLayout(LayoutKind.Sequential)]
        public struct MSG
        {
            public IntPtr hwnd;
            public uint message;
            public IntPtr wParam;
            public IntPtr lParam;
            public uint time;
            public POINT pt;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MSLLHOOKSTRUCT
        {
            public POINT pt;
            public uint mouseData;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [DllImport("user32.dll")]
        public static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsZoomed(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsHungAppWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr hwnd);

        [DllImport("user32.dll")]
        public static extern bool AllowSetForegroundWindow(int dwProcessId);

        [DllImport("user32.dll")]
        public static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

        public static readonly IntPtr HWND_TOP = IntPtr.Zero;
        public static readonly IntPtr HWND_BOTTOM = new IntPtr(1);

        [StructLayout(LayoutKind.Sequential)]
        public struct FLASHWINFO
        {
            public uint cbSize;
            public IntPtr hwnd;
            public uint dwFlags;
            public uint uCount;
            public uint dwTimeout;
        }

        public const uint FLASHW_STOP = 0;

        [DllImport("user32.dll")]
        public static extern bool FlashWindowEx(ref FLASHWINFO pwfi);

        [DllImport("kernel32.dll")]
        public static extern uint GetCurrentProcessId();

        [DllImport("winmm.dll")]
        public static extern uint timeBeginPeriod(uint ms);

        [DllImport("winmm.dll")]
        public static extern uint timeEndPeriod(uint ms);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetWindowText(IntPtr hWnd, StringBuilder strText, int maxCount);

        [DllImport("user32.dll")]
        public static extern int GetWindowTextLength(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [StructLayout(LayoutKind.Sequential)]
        public struct GUITHREADINFO
        {
            public int cbSize;
            public int flags;
            public IntPtr hwndActive;
            public IntPtr hwndFocus;
            public IntPtr hwndCapture;
            public IntPtr hwndMenuOwner;
            public IntPtr hwndMoveSize;
            public IntPtr hwndCaret;
            public RECT rcCaret;
        }
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool GetGUIThreadInfo(uint idThread, ref GUITHREADINFO lpgui);
        private const int GUI_INMOVESIZE = 0x0100;

        public static bool IsWindowInMoveSizeLoop(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return false;
            try
            {
                uint pid;
                uint tid = GetWindowThreadProcessId(hwnd, out pid);
                if (tid == 0) return false;
                GUITHREADINFO gti = new GUITHREADINFO();
                gti.cbSize = Marshal.SizeOf(typeof(GUITHREADINFO));
                if (!GetGUIThreadInfo(tid, ref gti)) return false;
                return (gti.flags & GUI_INMOVESIZE) != 0;
            }
            catch { return false; }
        }

        public static int GetCascadeStepPx()
        {
            return GetCascadeStepPx(EffectiveCascadeDpi());
        }

        public static int GetCascadeStepPx(int dpi)
        {
            try
            {
                int cap = GetSystemMetricsSafe(NativeMethods.SM_CYCAPTION);
                int frame = GetSystemMetricsSafe(NativeMethods.SM_CYSIZEFRAME);
                int pad = GetSystemMetricsSafe(NativeMethods.SM_CXPADDEDBORDER);
                return CascadeLayout.StepFromMetrics(cap, frame, pad, dpi);
            }
            catch { return 24; }
        }
        private const int SM_CYCAPTION = 4;
        private const int SM_CYSIZEFRAME = 32;
        private const int SM_CXPADDEDBORDER = 92;

        private static int EffectiveCascadeDpi()
        {
            try
            {
                IntPtr fg = GetForegroundWindow();
                if (fg == IntPtr.Zero) return 96;
                int fgDpi = GetWindowDpi(fg);
                if (fgDpi <= 96) return 96;
                uint sys = GetDpiForSystemSafe();
                if (sys < 96) sys = 96;
                return (int)Math.Round((double)fgDpi * 96.0 / sys);
            }
            catch { return 96; }
        }
        [DllImport("user32.dll")]
        private static extern uint GetDpiForSystem();
        private static uint GetDpiForSystemSafe()
        {
            try { return GetDpiForSystem(); } catch { return 96; }
        }
        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int nIndex);
        private static int GetSystemMetricsSafe(int nIndex)
        {
            try { return GetSystemMetrics(nIndex); } catch { return 0; }
        }

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("shell32.dll", SetLastError = true)]
        public static extern IntPtr SHAppBarMessage(uint dwMessage, ref APPBARDATA pData);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr BeginDeferWindowPos(int nNumWindows);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr DeferWindowPos(IntPtr hWinPosInfo, IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool EndDeferWindowPos(IntPtr hWinPosInfo);

        [DllImport("user32.dll")]
        public static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint Msg, IntPtr wParam, ref MINMAXINFO lParam, uint fuFlags, uint uTimeout, out IntPtr lpdwResult);

        [DllImport("user32.dll")]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll")]
        public static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll")]
        public static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("dwmapi.dll")]
        public static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);

        [DllImport("dwmapi.dll")]
        public static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out RECT pvAttribute, int cbAttribute);

        public static void EnableBestDpiAwareness()
        {
            try
            {
                IntPtr user32 = LoadLibrary("user32.dll");
                if (user32 != IntPtr.Zero)
                {
                    IntPtr proc = GetProcAddress(user32, "SetProcessDpiAwarenessContext");
                    if (proc != IntPtr.Zero)
                    {
                        SetProcessDpiAwarenessContextDelegate fn =
                            (SetProcessDpiAwarenessContextDelegate)Marshal.GetDelegateForFunctionPointer(
                                proc, typeof(SetProcessDpiAwarenessContextDelegate));

                        if (fn(new IntPtr(-4))) return;
                    }
                }
            }
            catch { }

            try
            {
                IntPtr shcore = LoadLibrary("shcore.dll");
                if (shcore != IntPtr.Zero)
                {
                    IntPtr proc = GetProcAddress(shcore, "SetProcessDpiAwareness");
                    if (proc != IntPtr.Zero)
                    {
                        SetProcessDpiAwarenessDelegate fn =
                            (SetProcessDpiAwarenessDelegate)Marshal.GetDelegateForFunctionPointer(
                                proc, typeof(SetProcessDpiAwarenessDelegate));

                        if (fn(2) == 0) return;
                    }
                }
            }
            catch { }

            try { SetProcessDPIAware(); } catch { }
        }

        public static bool IsLeftMouseButtonDown()
        {
            return (GetAsyncKeyState(VK_LBUTTON) & 0x8000) != 0;
        }

        public static RectI ToRectI(RECT r)
        {
            return new RectI(r.Left, r.Top, r.Right, r.Bottom);
        }

        public const uint WM_NCHITTEST = 0x0084;
        public const int HTLEFT = 10;
        public const int HTRIGHT = 11;
        public const int HTTOP = 12;
        public const int HTTOPLEFT = 13;
        public const int HTTOPRIGHT = 14;
        public const int HTBOTTOM = 15;
        public const int HTBOTTOMLEFT = 16;
        public const int HTBOTTOMRIGHT = 17;

        [DllImport("user32.dll", EntryPoint = "SendMessageTimeout", SetLastError = true)]
        public static extern IntPtr SendMessageTimeoutIntPtr(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam, uint fuFlags, uint uTimeout, out IntPtr lpdwResult);

        public static bool IsGrabOnResizeBorder(IntPtr hWnd, int screenX, int screenY)
        {
            try
            {
                IntPtr res;
                IntPtr hit = SendMessageTimeoutIntPtr(hWnd, WM_NCHITTEST, IntPtr.Zero,
                    (IntPtr)((screenY << 16) | (screenX & 0xFFFF)), SMTO_ABORTIFHUNG, 30, out res);

                if (hit == IntPtr.Zero) return false;
                int code = (int)(((long)res) & 0xFFFFFFFF);
                return code == HTLEFT || code == HTRIGHT || code == HTTOP || code == HTBOTTOM ||
                       code == HTTOPLEFT || code == HTTOPRIGHT || code == HTBOTTOMLEFT || code == HTBOTTOMRIGHT;
            }
            catch (EntryPointNotFoundException) { return false; }
            catch (DllNotFoundException) { return false; }
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct APPBARDATA
        {
            public int cbSize;
            public IntPtr hWnd;
            public uint uCallbackMessage;
            public uint uEdge;
            public RECT rc;
            public int lParam;
        }

        public static bool AppBarRegisterTop(IntPtr hWnd, RectI proposed, out RectI final)
        {
            final = proposed;
            try
            {
                APPBARDATA abd = new APPBARDATA();
                abd.cbSize = Marshal.SizeOf(typeof(APPBARDATA));
                abd.hWnd = hWnd;
                abd.uCallbackMessage = WM_TOPBAR_CALLBACK;
                abd.uEdge = ABE_TOP;
                abd.rc = new RECT();
                abd.rc.Left = proposed.Left; abd.rc.Top = proposed.Top;
                abd.rc.Right = proposed.Right; abd.rc.Bottom = proposed.Bottom;
                if (SHAppBarMessage(ABM_NEW, ref abd) == IntPtr.Zero) return false;
                SHAppBarMessage(ABM_QUERYPOS, ref abd);
                SHAppBarMessage(ABM_SETPOS, ref abd);
                final = new RectI(abd.rc.Left, abd.rc.Top, abd.rc.Right, abd.rc.Bottom);
                return true;
            }
            catch { return false; }
        }

        public static void AppBarRemove(IntPtr hWnd)
        {
            try
            {
                APPBARDATA abd = new APPBARDATA();
                abd.cbSize = Marshal.SizeOf(typeof(APPBARDATA));
                abd.hWnd = hWnd;
                SHAppBarMessage(ABM_REMOVE, ref abd);
            }
            catch { }
        }

        public static RectI GetVisualBounds(IntPtr hWnd)
        {
            RECT rect;
            if (DwmGetWindowAttribute(hWnd, DWMWA_EXTENDED_FRAME_BOUNDS, out rect, Marshal.SizeOf(typeof(RECT))) == 0)
            {
                RectI dwmRect = ToRectI(rect);
                if (!dwmRect.IsEmpty) return dwmRect;
            }
            if (GetWindowRect(hWnd, out rect))
                return ToRectI(rect);
            return new RectI(0, 0, 0, 0);
        }

        public static void GetDwmBorderInsets(IntPtr hWnd, out int left, out int top, out int right, out int bottom)
        {
            left = 0; top = 0; right = 0; bottom = 0;
            RECT winRect, frameRect;
            if (GetWindowRect(hWnd, out winRect) &&
                DwmGetWindowAttribute(hWnd, DWMWA_EXTENDED_FRAME_BOUNDS, out frameRect, Marshal.SizeOf(typeof(RECT))) == 0)
            {
                left = ClampInset(frameRect.Left - winRect.Left);
                top = ClampInset(frameRect.Top - winRect.Top);
                right = ClampInset(winRect.Right - frameRect.Right);
                bottom = ClampInset(winRect.Bottom - frameRect.Bottom);
            }
        }

        private static int ClampInset(int val)
        {
            if (val < 0) return 0;
            if (val > 32) return 32;
            return val;
        }

        public static bool QueryMinTrackSizeBudgeted(IntPtr hWnd, RectI area, uint timeout, out int minW, out int minH)
        {
            minW = BspTree.DefaultMinTileWidth; minH = BspTree.DefaultMinTileHeight;
            if (timeout == 0 || !IsWindow(hWnd) || IsHungAppWindow(hWnd)) return false;
            try
            {
                MINMAXINFO mmi = new MINMAXINFO();
                mmi.ptMaxSize.X = area.Width; mmi.ptMaxSize.Y = area.Height;
                mmi.ptMinTrackSize.X = minW; mmi.ptMinTrackSize.Y = minH;
                mmi.ptMaxTrackSize.X = area.Width * 2; mmi.ptMaxTrackSize.Y = area.Height * 2;
                IntPtr res;
                if (SendMessageTimeout(hWnd, WM_GETMINMAXINFO, IntPtr.Zero, ref mmi, SMTO_ABORTIFHUNG, timeout, out res) == IntPtr.Zero) return false;
                int l, t, r, b; GetDwmBorderInsets(hWnd, out l, out t, out r, out b);
                if (mmi.ptMinTrackSize.X > 0 && mmi.ptMinTrackSize.X <= area.Width * 2) minW = Math.Max(minW, mmi.ptMinTrackSize.X - l - r);
                if (mmi.ptMinTrackSize.Y > 0 && mmi.ptMinTrackSize.Y <= area.Height * 2) minH = Math.Max(minH, mmi.ptMinTrackSize.Y - t - b);
                return true;
            }
            catch { return false; }
        }

        public static List<MonitorSpec> EnumerateMonitors()
        {
            List<MonitorSpec> list = new List<MonitorSpec>();
            MonitorEnumDelegate callback = delegate(IntPtr hMon, IntPtr hdc, ref RECT lprc, IntPtr data)
            {
                MONITORINFOEX mi = new MONITORINFOEX();
                mi.cbSize = Marshal.SizeOf(typeof(MONITORINFOEX));
                if (GetMonitorInfo(hMon, ref mi))
                {
                    string id = string.IsNullOrEmpty(mi.szDevice) ? ("MON_" + hMon.ToInt64().ToString()) : mi.szDevice;

                    list.Add(new MonitorSpec(id, ToRectI(mi.rcWork), ToRectI(mi.rcMonitor), (mi.dwFlags & 1) != 0));
                }
                return true;
            };
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, callback, IntPtr.Zero);
            return list;
        }

        public static string GetMonitorIdForWindow(IntPtr hWnd)
        {
            IntPtr hMon = MonitorFromWindow(hWnd, MONITOR_DEFAULTTONEAREST);
            if (hMon == IntPtr.Zero) return null;
            MONITORINFOEX mi = new MONITORINFOEX();
            mi.cbSize = Marshal.SizeOf(typeof(MONITORINFOEX));
            if (GetMonitorInfo(hMon, ref mi))
            {
                return string.IsNullOrEmpty(mi.szDevice) ? ("MON_" + hMon.ToInt64().ToString()) : mi.szDevice;
            }
            return null;
        }

        public static string GetMonitorIdForPoint(int x, int y)
        {
            POINT p = new POINT(); p.X = x; p.Y = y;
            IntPtr hMon = MonitorFromPoint(p, MONITOR_DEFAULTTONEAREST);
            if (hMon == IntPtr.Zero) return null;
            MONITORINFOEX mi = new MONITORINFOEX();
            mi.cbSize = Marshal.SizeOf(typeof(MONITORINFOEX));
            if (GetMonitorInfo(hMon, ref mi))
            {
                return string.IsNullOrEmpty(mi.szDevice) ? ("MON_" + hMon.ToInt64().ToString()) : mi.szDevice;
            }
            return null;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string dmDeviceName;
            public short dmSpecVersion;
            public short dmDriverVersion;
            public short dmSize;
            public short dmDriverExtra;
            public int dmFields;
            public int dmPositionX;
            public int dmPositionY;
            public int dmDisplayOrientation;
            public int dmDisplayFixedOutput;
            public short dmColor;
            public short dmDuplex;
            public short dmYResolution;
            public short dmTTOption;
            public short dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string dmFormName;
            public short dmLogPixels;
            public int dmBitsPerPel;
            public int dmPelsWidth;
            public int dmPelsHeight;
            public int dmDisplayFlags;
            public int dmDisplayFrequency;
            public int dmICMMethod;
            public int dmICMIntent;
            public int dmMediaType;
            public int dmDitherType;
            public int dmReserved1;
            public int dmReserved2;
            public int dmPanningWidth;
            public int dmPanningHeight;
        }

        private const uint ENUM_CURRENT_SETTINGS = 0xFFFFFFFF;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern bool EnumDisplaySettings(string lpszDeviceName, uint iModeNum, ref DEVMODE lpDevMode);

        public static int GetMonitorRefreshIntervalMs(IntPtr hWnd)
        {
            try
            {
                string device = GetMonitorIdForWindow(hWnd);
                if (string.IsNullOrEmpty(device)) return 16;
                DEVMODE dm = new DEVMODE();
                dm.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
                if (!EnumDisplaySettings(device, ENUM_CURRENT_SETTINGS, ref dm)) return 16;
                if (dm.dmDisplayFrequency < 30 || dm.dmDisplayFrequency > 1000) return 16;
                int interval = 1000 / dm.dmDisplayFrequency;
                if (interval < 7) interval = 7;
                if (interval > 16) interval = 16;
                return interval;
            }
            catch { return 16; }
        }

        [DllImport("user32.dll", EntryPoint = "GetDpiForWindow")]
        public static extern uint QueryWindowDpi(IntPtr hwnd);

        public static int GetWindowDpi(IntPtr hwnd)
        {
            try { return (int)QueryWindowDpi(hwnd); }
            catch (EntryPointNotFoundException) { return 0; }
        }

        public static RectI ClampRestoreBounds(RectI bounds, List<MonitorSpec> liveMonitors)
        {
            if (bounds.IsEmpty || liveMonitors == null || liveMonitors.Count == 0) return bounds;
            RectI chosen = new RectI();
            long bestOverlap = -1;
            double bestDistance = double.MaxValue;
            for (int i = 0; i < liveMonitors.Count; i++)
            {
                RectI area = liveMonitors[i].WorkArea;
                if (area.IsEmpty) continue;
                if (area.ContainsRect(bounds)) return bounds;
                long overlap = Math.Max(0L, (long)Math.Min(bounds.Right, area.Right) - Math.Max(bounds.Left, area.Left)) *
                               Math.Max(0L, (long)Math.Min(bounds.Bottom, area.Bottom) - Math.Max(bounds.Top, area.Top));
                double cx = ((double)bounds.Left + bounds.Right) / 2.0;
                double cy = ((double)bounds.Top + bounds.Bottom) / 2.0;
                double dx = cx - Math.Max(area.Left, Math.Min(area.Right, cx));
                double dy = cy - Math.Max(area.Top, Math.Min(area.Bottom, cy));
                double distance = dx * dx + dy * dy;
                if (overlap > bestOverlap || (overlap == bestOverlap && distance < bestDistance))
                {
                    chosen = area;
                    bestOverlap = overlap;
                    bestDistance = distance;
                }
            }
            if (chosen.IsEmpty) return bounds;
            int width = Math.Min(bounds.Width, chosen.Width);
            int height = Math.Min(bounds.Height, chosen.Height);
            int x = Math.Max(chosen.Left, Math.Min(bounds.Left, chosen.Right - width));
            int y = Math.Max(chosen.Top, Math.Min(bounds.Top, chosen.Bottom - height));
            return RectI.FromXYWH(x, y, width, height);
        }

        public static bool IsShellWindow(IntPtr hWnd)
        {
            string cls = GetWindowClassName(hWnd);
            return cls == "Progman" || cls == "WorkerW" ||
                cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd";
        }

        public static bool IsBorderlessFullscreen(IntPtr hwnd)
        {
            int style = GetWindowLong(hwnd, GWL_STYLE);
            if ((style & WS_CAPTION) != 0 && (style & WS_POPUP) == 0) return false;
            IntPtr monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
            if (monitor == IntPtr.Zero) return false;
            MONITORINFOEX info = new MONITORINFOEX();
            info.cbSize = Marshal.SizeOf(typeof(MONITORINFOEX));
            if (!GetMonitorInfo(monitor, ref info)) return false;
            RectI bounds = GetVisualBounds(hwnd);
            return !bounds.IsEmpty && bounds.Left <= info.rcMonitor.Left + 2 && bounds.Top <= info.rcMonitor.Top + 2 &&
                bounds.Right >= info.rcMonitor.Right - 2 && bounds.Bottom >= info.rcMonitor.Bottom - 2;
        }

        public static string GetWindowClassName(IntPtr hWnd)
        {
            StringBuilder sb = new StringBuilder(128);
            int len = GetClassName(hWnd, sb, sb.Capacity);
            return (len > 0) ? sb.ToString(0, len) : "";
        }

        private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool QueryFullProcessImageNameW(IntPtr hProcess, uint dwFlags, System.Text.StringBuilder lpExeName, ref uint lpdwSize);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, uint dwProcessId);

        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr hObject);

        public static string GetProcessExeName(uint pid)
        {
            if (pid == 0) return "";
            IntPtr hProcess = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (hProcess == IntPtr.Zero) return "";
            try
            {
                System.Text.StringBuilder sb = new System.Text.StringBuilder(512); uint size = (uint)sb.Capacity;
                if (!QueryFullProcessImageNameW(hProcess, 0, sb, ref size)) return "";
                string path = sb.ToString(0, (int)size);
                int slash = path.LastIndexOf('\\');
                return slash >= 0 ? path.Substring(slash + 1) : path;
            }
            finally { CloseHandle(hProcess); }
        }

        public static string GetWindowTitle(IntPtr hWnd)
        {
            int len = GetWindowTextLength(hWnd);
            if (len <= 0) return "";
            StringBuilder sb = new StringBuilder(len + 1);
            GetWindowText(hWnd, sb, sb.Capacity);
            return sb.ToString();
        }

        public static MSLLHOOKSTRUCT ReadMouseLLHook(IntPtr lParam)
        {
            return (MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(MSLLHOOKSTRUCT));
        }

        public static uint FlashInfoSize()
        {
            return (uint)Marshal.SizeOf(typeof(FLASHWINFO));
        }

        public static int LastWin32Error()
        {
            return Marshal.GetLastWin32Error();
        }
    }

    internal sealed class HotkeyWindow : NativeWindow, IDisposable
    {
        public event Action<int> HotkeyPressed;
        public event Action DisplayChanged;

        public HotkeyWindow()
        {
            CreateParams cp = new CreateParams();
            cp.Caption = "SmartMouseTiler_MsgSink";
            CreateHandle(cp);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == (int)NativeMethods.WM_HOTKEY)
            {
                Action<int> handler = HotkeyPressed;
                if (handler != null) handler(m.WParam.ToInt32());
                return;
            }
            if (m.Msg == (int)NativeMethods.WM_DISPLAYCHANGE || m.Msg == (int)NativeMethods.WM_DPICHANGED)
            {
                Action handler = DisplayChanged;
                if (handler != null) handler();
            }
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            if (Handle != IntPtr.Zero)
            {
                DestroyHandle();
            }
        }
    }

    internal sealed class DropOverlayForm : Form
    {
        private RectI lastRect;

        public DropOverlayForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            BackColor = Color.FromArgb(46, 134, 222);
            Opacity = 0.28;
            DoubleBuffered = true;
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= NativeMethods.WS_EX_TOOLWINDOW |
                              NativeMethods.WS_EX_TRANSPARENT |
                              NativeMethods.WS_EX_NOACTIVATE |
                              NativeMethods.WS_EX_TOPMOST;
                return cp;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (Pen pen = new Pen(Color.FromArgb(255, 255, 255), 3))
            {
                e.Graphics.DrawRectangle(pen, 1, 1, Math.Max(1, Width - 3), Math.Max(1, Height - 3));
            }
        }

        public void ShowAt(RectI rect)
        {
            if (rect.IsEmpty)
            {
                HideOverlay();
                return;
            }
            if (!Visible || !rect.ApproxEquals(lastRect, 1))
            {
                lastRect = rect;
                Bounds = new Rectangle(rect.Left, rect.Top, rect.Width, rect.Height);
                if (!Visible) Show();
                Invalidate();
            }
        }

        public void HideOverlay()
        {
            if (Visible) Hide();
        }
    }

    internal sealed class ModeToastForm : Form
    {
        private Label label;
        private Timer hideTimer;

        public ModeToastForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            BackColor = Color.FromArgb(28, 31, 36);
            Opacity = 0.90;
            Size = new Size(210, 38);

            label = new Label();
            label.Dock = DockStyle.Fill;
            label.TextAlign = ContentAlignment.MiddleCenter;
            label.Font = new Font("Segoe UI", 10, FontStyle.Bold);
            label.ForeColor = Color.White;
            Controls.Add(label);

            hideTimer = new Timer();
            hideTimer.Interval = 1100;
            hideTimer.Tick += delegate(object s, EventArgs e)
            {
                hideTimer.Stop();
                Hide();
            };
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= NativeMethods.WS_EX_TOOLWINDOW |
                              NativeMethods.WS_EX_TRANSPARENT |
                              NativeMethods.WS_EX_NOACTIVATE |
                              NativeMethods.WS_EX_TOPMOST;
                return cp;
            }
        }

        public void ShowMessage(string text, Color accent)
        {
            label.Text = text;
            label.ForeColor = accent;

            List<MonitorSpec> monitors = NativeMethods.EnumerateMonitors();
            string active = NativeMethods.GetMonitorIdForWindow(NativeMethods.GetForegroundWindow());
            RectI area = new RectI(0, 0, 640, 480);
            if (monitors.Count > 0) area = monitors[0].WorkArea;
            for (int i = 0; i < monitors.Count; i++) if (string.Equals(monitors[i].Id, active, StringComparison.OrdinalIgnoreCase)) { area = monitors[i].WorkArea; break; }
            Location = new Point(area.Left + Math.Max(0, (area.Width - Width) / 2), area.Top + 16);

            hideTimer.Stop();
            if (!Visible) Show();
            hideTimer.Start();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (hideTimer != null) { hideTimer.Stop(); hideTimer.Dispose(); }
                if (label != null) { label.Dispose(); }
            }
            base.Dispose(disposing);
        }
    }    public sealed partial class SmartTilerEngine : ApplicationContext
    {

        public const string AppVersion = "3.6.0-RC1";

        private const int HotkeyIdCycleMode = 1001;

        private const int HotkeyIdToggleFloat = 1002;

        private const int HotkeyIdResetRatios = 1003;

        private const int HotkeyIdMoveLeft = 1010;

        private const int HotkeyIdMoveRight = 1011;

        private const int HotkeyIdMoveUp = 1012;

        private const int HotkeyIdMoveDown = 1013;

        private const int HotkeyIdFocusNext = 1014;

        private const int HotkeyIdFocusPrevious = 1015;

        private const int HotkeyIdSwapLeft = 1020;

        private static readonly HashSet<string> ExcludedClassNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Progman",
            "WorkerW",
            "Shell_TrayWnd",
            "Shell_SecondaryTrayWnd",
            "NotifyIconOverflowWindow",
            "Windows.UI.Core.CoreWindow",
            "ForegroundStaging",
            "MultitaskingViewFrame",
            "Xaml_WindowedPopupClass",
            "CEF-OSC-WIDGET",
            "vguiPopupWindow",
            "Chrome_RenderWidgetHostHWND",
            "Tooltips_class32",
            "TaskListThumbnailWnd",
            "DV2ControlHost",
            "TopLevelWindowForOverflowXamlIsland"
        };

        private readonly uint ownProcessId;

        private Control uiDispatcher;

        private volatile bool isExiting;

        private bool isInitialized;

        private bool isSynchronizing;

        private readonly ModeController modeController = new ModeController();

        private readonly WorkspaceManager workspace = new WorkspaceManager();

        private readonly HashSet<long> floatingWindows = new HashSet<long>();

        private readonly HashSet<long> unmanageableWindows = new HashSet<long>();

        private readonly Dictionary<long, long> unmanageableSince = new Dictionary<long, long>();
        private const long UnmanageableTtlMs = 30000;

        private int callbackFailures;

        private void SafeCallback(string name, Action body)
        {
            try { body(); callbackFailures = 0; }
            catch (Exception ex)
            {
                callbackFailures++;
                Logger.Write("error", "callback " + name + " #" + callbackFailures + ": " + ex);
                if (callbackFailures >= 10)
                {
                    EmergencyRestore();
                    StopAfterFailure();
                }
            }
        }

        private bool IsBlacklisted(long id)
        {
            if (!unmanageableWindows.Contains(id)) return false;
            long since;
            if (!unmanageableSince.TryGetValue(id, out since) || ClockMs - since > UnmanageableTtlMs)
            {
                unmanageableWindows.Remove(id);
                unmanageableSince.Remove(id);
                return false;
            }
            return true;
        }

        private readonly Dictionary<long, Size> minSizeCache = new Dictionary<long, Size>();

        private sealed class MinSizeContext
        {
            public string MonitorId;
            public RectI WorkArea;
            public int Dpi;
            public Size ReportedSize;
            public long NextRefresh;
        }

        private readonly Dictionary<long, MinSizeContext> minSizeContexts = new Dictionary<long, MinSizeContext>();

        private readonly Dictionary<long, uint> windowProcessIds = new Dictionary<long, uint>();

        private sealed class WindowMetadata
        {
            public uint Pid; public string ClassName; public string Exe; public bool Cloaked; public long Refresh;
        }

        private readonly Dictionary<long, WindowMetadata> metadataCache = new Dictionary<long, WindowMetadata>();

        private WindowMetadata ReadMetadata(IntPtr hwnd, uint pid)
        {
            long id = hwnd.ToInt64(); WindowMetadata data; long now = Stopwatch.GetTimestamp();
            if (metadataCache.TryGetValue(id, out data) && data.Pid == pid)
            {

                if (now < data.Refresh) return data;
                int cloaked; data.Cloaked = NativeMethods.DwmGetWindowAttribute(hwnd, NativeMethods.DWMWA_CLOAKED, out cloaked, sizeof(int)) == 0 && cloaked != 0;
                data.Refresh = now + Stopwatch.Frequency * 2L;
                return data;
            }
            long resolveStart = Stopwatch.GetTimestamp();
            data = new WindowMetadata(); data.Pid = pid; data.ClassName = NativeMethods.GetWindowClassName(hwnd);
            data.Exe = NativeMethods.GetProcessExeName(pid);
            int cloaked2; data.Cloaked = NativeMethods.DwmGetWindowAttribute(hwnd, NativeMethods.DWMWA_CLOAKED, out cloaked2, sizeof(int)) == 0 && cloaked2 != 0;
            data.Refresh = now + Stopwatch.Frequency * 2L; metadataCache[id] = data;
            double resolveMs = (Stopwatch.GetTimestamp() - resolveStart) * 1000.0 / Stopwatch.Frequency;
            if (resolveMs >= 50.0)
                Logger.Write("debug", "slow metadata resolve ms=" + resolveMs.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + " pid=" + pid + " exe=" + (data.Exe.Length == 0 ? "?" : data.Exe) + " class=" + data.ClassName);
            return data;
        }

        private sealed class MinSizeRequest
        {
            public long Id; public uint Pid; public MonitorSpec Monitor; public int Dpi;
        }

        private readonly List<MinSizeRequest> minSizeQueue = new List<MinSizeRequest>();

        private readonly HashSet<long> queuedMinSizes = new HashSet<long>();

        private Timer minSizeTimer;

        private readonly SyncScheduler syncScheduler = new SyncScheduler(5000);

        private TopBarController topBar;
        private static long ClockMs { get { return (long)(Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency); } }

        private Size GetCachedMinSize(IntPtr hwnd, MonitorSpec mon)
        {
            long id = hwnd.ToInt64(); long now = Stopwatch.GetTimestamp();
            int dpi = NativeMethods.GetWindowDpi(hwnd); MinSizeContext context; Size size;
            if (!minSizeCache.TryGetValue(id, out size)) size = new Size(140, 100);
            bool sameEnvironment = minSizeContexts.TryGetValue(id, out context) &&
                string.Equals(context.MonitorId, mon.Id, StringComparison.OrdinalIgnoreCase) &&
                context.WorkArea.ApproxEquals(mon.WorkArea, 0) && context.Dpi == dpi;
            if (!sameEnvironment)
            {
                size = new Size(140, 100); minSizeCache[id] = size;
            }

            bool refresh = !sameEnvironment || (context != null && now >= context.NextRefresh);
            if (refresh && queuedMinSizes.Add(id))
            {
                uint pid; NativeMethods.GetWindowThreadProcessId(hwnd, out pid);
                MinSizeRequest request = new MinSizeRequest(); request.Id = id; request.Pid = pid; request.Monitor = mon; request.Dpi = dpi;
                minSizeQueue.Add(request);
            }
            return size;
        }

        private void ProcessMinimumQueue(object sender, EventArgs e)
        {
            if (isExiting || isUserInteracting || isApplyingLayout || isSynchronizing || pendingRecovery.Count > 0 || minSizeQueue.Count == 0) return;
            long start = Stopwatch.GetTimestamp();
            MinSizeRequest request = minSizeQueue[0]; minSizeQueue.RemoveAt(0); queuedMinSizes.Remove(request.Id);
            IntPtr hwnd = new IntPtr(request.Id); uint pid;
            if (!NativeMethods.IsWindow(hwnd) || NativeMethods.IsHungAppWindow(hwnd)) return;
            NativeMethods.GetWindowThreadProcessId(hwnd, out pid);
            if (pid != request.Pid || request.Dpi != NativeMethods.GetWindowDpi(hwnd) ||
                !string.Equals(request.Monitor.Id, NativeMethods.GetMonitorIdForWindow(hwnd), StringComparison.OrdinalIgnoreCase)) return;
            int remaining = 5 - (int)Math.Ceiling((Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency);
            if (remaining <= 0) return;
            int mw, mh;
            if (!NativeMethods.QueryMinTrackSizeBudgeted(hwnd, request.Monitor.WorkArea, (uint)remaining, out mw, out mh)) return;
            NativeMethods.GetWindowThreadProcessId(hwnd, out pid);
            if (!NativeMethods.IsWindow(hwnd) || pid != request.Pid || request.Dpi != NativeMethods.GetWindowDpi(hwnd) ||
                !string.Equals(request.Monitor.Id, NativeMethods.GetMonitorIdForWindow(hwnd), StringComparison.OrdinalIgnoreCase)) return;
            List<MonitorSpec> live = NativeMethods.EnumerateMonitors(); bool valid = false;
            for (int i = 0; i < live.Count; i++) if (string.Equals(live[i].Id, request.Monitor.Id, StringComparison.OrdinalIgnoreCase) && live[i].WorkArea.Equals(request.Monitor.WorkArea)) valid = true;
            if (!valid) return;
            MinSizeContext old; Size size; minSizeCache.TryGetValue(request.Id, out size);
            bool same = minSizeContexts.TryGetValue(request.Id, out old) && old.Dpi == request.Dpi && old.WorkArea.Equals(request.Monitor.WorkArea) && string.Equals(old.MonitorId, request.Monitor.Id, StringComparison.OrdinalIgnoreCase);
            Size next = new Size(same && old.ReportedSize.Width == mw ? Math.Max(mw, size.Width) : mw,
                same && old.ReportedSize.Height == mh ? Math.Max(mh, size.Height) : mh);
            MinSizeContext context = new MinSizeContext(); context.MonitorId = request.Monitor.Id; context.WorkArea = request.Monitor.WorkArea;
            context.Dpi = request.Dpi; context.ReportedSize = new Size(mw, mh); context.NextRefresh = Stopwatch.GetTimestamp() + Stopwatch.Frequency * 5L;
            minSizeCache[request.Id] = next; minSizeContexts[request.Id] = context;
            if (!next.Equals(size)) ScheduleSync(30);
        }

        private sealed class StripDeviance
        {
            public RectI Target;
            public RectI LastRect;
            public bool Landed;
        }

        private readonly Dictionary<long, StripDeviance> stripDeviance = new Dictionary<long, StripDeviance>();

        private readonly Dictionary<string, WheelAccum> ribbonWheelAccum = new Dictionary<string, WheelAccum>();

        private bool isUserInteracting;

        private long swallowMoveEventsUntil;

        private long swallowMoveEventsFor;

        private long lastFloatToggleAt;

        private long lastFloatToggleFor;

        private IntPtr activeDragHwnd = IntPtr.Zero;

        private RectI dragStartRect;

        private RectI lastLiveResizeRect;

        private long lastLiveResizeTimestamp;

        private int liveResizeIntervalMs = 16;

        private bool isApplyingLayout;

        private long lastFocusedWindowId;

        private long lastCascadeFocusId;

        public long SuppressedCascadeForegroundHwnd;

        public long CascadeRotateFreezeUntilMs;

        private IntPtr lastAppForegroundWindow;

        private bool highResTimerActive;

        private Dictionary<long, RectI> liveSentTargets = new Dictionary<long, RectI>();

        private Dictionary<long, long> liveSentAt = new Dictionary<long, long>();

        private long liveResendAfterMs = 150;

        private DragStats dragStats;

        private bool sawLiveResizeTick;

        private bool grabIsResizeIntent;

        private int resizeSizeDrift;

        private RectI lastMotionRect;

        private long interactionStartedAtMs;

        private long lastInteractionEvidenceMs;

        private bool ribbonExcludeDeferred;

        private Dictionary<long, RectI> syncSentTargets = new Dictionary<long, RectI>();

        private Dictionary<long, RectI> observedBounds = new Dictionary<long, RectI>();
        private Dictionary<long, long> syncTargetFirstAt = new Dictionary<long, long>();
        private Dictionary<long, long> minSizeLearnedAt = new Dictionary<long, long>();
        private const long MinSizeTtlMs = 600000;

        private Dictionary<long, long> syncSentAt = new Dictionary<long, long>();

        private long syncResendAfterMs = 600;

        private HotkeyWindow hotkeyWindow;

        private string activeCycleHotkeyLabel = UiStrings.Text("None");

        private bool floatHotkeyRegistered;

        private bool resetHotkeyRegistered;

        private NotifyIcon trayIcon;

        private IntPtr menuTargetWindow;

        private uint activeCycleModifiers;

        private IntPtr currentTrayHIcon = IntPtr.Zero;

        private LayoutMode iconMode = (LayoutMode)(-1);

        private ToolStripMenuItem menuOff;

        private ToolStripMenuItem menuCascade;

        private ToolStripMenuItem menuTiling;

        private ToolStripMenuItem menuRibbon;

        private ToolStripMenuItem menuGap;

        private ToolStripMenuItem menuHotkeyInfo;

        private DropOverlayForm dropOverlay;

        private ModeToastForm modeToast;

        private NativeMethods.WinEventDelegate winEventDelegate;

        private readonly List<IntPtr> winEventHooks = new List<IntPtr>();

        private Timer debounceTimer;

        private Timer heartbeatTimer;

        private Timer syntheticDragTimer;

        private readonly Settings settings;

        public SmartTilerEngine()
        {
            settings = SettingsStore.Load();
            Logger.Configure(settings);
            UiStrings.Language = settings.Language;
            syncScheduler = new SyncScheduler(settings.HeartbeatMs);
            workspace.InnerGap = settings.Gaps;
            workspace.OuterGap = settings.Gaps / 2;
            workspace.TileMaximized = settings.TileMaximized;
            workspace.ReflowOnMinimize = settings.ReflowOnMinimize;

            workspace.RibbonSlotsH = settings.RibbonSlotsH;
            workspace.RibbonSlotsV = settings.RibbonSlotsV;
            workspace.RibbonMinRatio = settings.RibbonMinRatio;

            string initialMode = settings.StartMode == "last" ? settings.LastMode : settings.StartMode;
            modeController.SetMode(initialMode == "off" ? LayoutMode.Off : (initialMode == "cascade" ? LayoutMode.Cascade : (initialMode == "ribbon" ? LayoutMode.Ribbon : LayoutMode.Tiling)));
            ownProcessId = (uint)Process.GetCurrentProcess().Id;
            uiDispatcher = new Control();
            IntPtr dispatcherHandle = uiDispatcher.Handle;

            dropOverlay = new DropOverlayForm();
            modeToast = new ModeToastForm();

            hotkeyWindow = new HotkeyWindow();
            hotkeyWindow.HotkeyPressed += OnHotkeyPressed;
            hotkeyWindow.DisplayChanged += delegate() { ScheduleSync(60); };
            RegisterHotkeys();

            SetupTrayIcon();

            debounceTimer = new Timer();
            debounceTimer.Interval = 70;
            debounceTimer.Tick += OnDebounceTick;

            heartbeatTimer = new Timer();
            heartbeatTimer.Interval = settings.HeartbeatMs;
            heartbeatTimer.Tick += delegate(object s, EventArgs e)
            {
                SafeCallback("heartbeat", delegate
                {
                if (modeController.CurrentMode == LayoutMode.Off) MaintainOffState();
                if (modeController.CurrentMode != LayoutMode.Off && syncScheduler.IsDue(ClockMs) &&
                    !isUserInteracting &&
                    !NativeMethods.IsLeftMouseButtonDown())
                {
                    RunSync(0);
                }
                else if (isUserInteracting && !NativeMethods.IsWindow(activeDragHwnd))
                {
                    CancelActiveInteraction();
                    ScheduleSync(60);
                }
                });
            };
            heartbeatTimer.Start();

            syntheticDragTimer = new Timer();
            syntheticDragTimer.Interval = 25;
            syntheticDragTimer.Tick += OnSyntheticDragTick;

            if (modeController.CurrentMode == LayoutMode.Ribbon || modeController.CurrentMode == LayoutMode.Cascade) StartRibbonWheel();

            Logger.Write("info", "SmartMouseTiler " + AppVersion + " started");
            topBar = new TopBarController(this);
            if (topBar.Enabled) topBar.EnsureMonitors(NativeMethods.EnumerateMonitors());
            minSizeTimer = new Timer(); minSizeTimer.Interval = 25; minSizeTimer.Tick += delegate(object s, EventArgs e) { SafeCallback("minqueue", delegate { ProcessMinimumQueue(s, e); }); }; minSizeTimer.Start();

            try
            {
                bool elevated = false;
                try
                {
                    using (System.Security.Principal.WindowsIdentity wi = System.Security.Principal.WindowsIdentity.GetCurrent())
                        elevated = new System.Security.Principal.WindowsPrincipal(wi).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
                }
                catch (Exception) { }
                System.Diagnostics.Process.GetCurrentProcess().PriorityClass = System.Diagnostics.ProcessPriorityClass.AboveNormal;
                Logger.Write("info", "boot: priority=AboveNormal" + (elevated ? " (elevated)" : ""));
            }
            catch (Exception ex) { Logger.Write("warn", "boot: priority boost failed: " + ex.Message); }
            isInitialized = true;
            InstallWinEventHooks();
            SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
            SystemEvents.SessionEnding += OnSessionEnding;
            pendingRecovery = SessionFiles.Load();

            if (pendingRecovery.Count > 0)
            {
                List<MonitorSpec> bootMonitors = NativeMethods.EnumerateMonitors();
                for (int i = 0; i < pendingRecovery.Count; i++)
                {
                    IntPtr parkedHwnd = new IntPtr(pendingRecovery[i].Hwnd);
                    if (!NativeMethods.IsWindow(parkedHwnd) || NativeMethods.IsIconic(parkedHwnd)) continue;
                    RectI cur = NativeMethods.GetVisualBounds(parkedHwnd);
                    if (cur.Left > -30000) continue;
                    RectI back = NativeMethods.ClampRestoreBounds(pendingRecovery[i].Bounds, bootMonitors);
                    try
                    {
                        NativeMethods.SetWindowPos(parkedHwnd, IntPtr.Zero, back.Left, back.Top, back.Width, back.Height,
                            NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);
                    }
                    catch (Exception ex) { Logger.Write("warn", "boot unpark failed: " + ex.Message); }
                }
            }
            if (pendingRecovery.Count > 0)
            {
                DialogResult recover = MessageBox.Show(UiStrings.Text("A previous session ended unexpectedly. Restore saved window positions?"), "SmartMouseTiler", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (recover == DialogResult.Yes)
                {
                    RecoverPendingSession();
                    if (pendingRecovery.Count > 0) MessageBox.Show(UiStrings.Text("Some windows could not be matched or restored. Automatic tiling remains paused until this is resolved."), "SmartMouseTiler", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                else { pendingRecovery.Clear(); SessionFiles.Delete(); modeController.SetMode(LayoutMode.Off); }
            }
            UpdateModeIndicators(false);
        }

        public void Start() { RunSync(0); }

        public void StopAfterFailure() { ExitApp(); }

        private void ExitApp()
        {
            if (isExiting) return;
            isExiting = true;
            CancelActiveInteraction();

            if (debounceTimer != null) { debounceTimer.Stop(); debounceTimer.Dispose(); }
            if (heartbeatTimer != null) { heartbeatTimer.Stop(); heartbeatTimer.Dispose(); }
            if (syntheticDragTimer != null) { syntheticDragTimer.Stop(); syntheticDragTimer.Dispose(); }
            StopRibbonWheel();
            if (minSizeTimer != null) { minSizeTimer.Stop(); minSizeTimer.Dispose(); }

            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
            SystemEvents.SessionEnding -= OnSessionEnding;

            for (int i = 0; i < winEventHooks.Count; i++)
            {
                NativeMethods.UnhookWinEvent(winEventHooks[i]);
            }
            winEventHooks.Clear();

            if (hotkeyWindow != null)
            {
                NativeMethods.UnregisterHotKey(hotkeyWindow.Handle, HotkeyIdCycleMode);
                NativeMethods.UnregisterHotKey(hotkeyWindow.Handle, HotkeyIdToggleFloat);
                NativeMethods.UnregisterHotKey(hotkeyWindow.Handle, HotkeyIdResetRatios);
                NativeMethods.UnregisterHotKey(hotkeyWindow.Handle, HotkeyIdMoveLeft);
                NativeMethods.UnregisterHotKey(hotkeyWindow.Handle, HotkeyIdMoveRight);
                NativeMethods.UnregisterHotKey(hotkeyWindow.Handle, HotkeyIdMoveUp);
                NativeMethods.UnregisterHotKey(hotkeyWindow.Handle, HotkeyIdMoveDown);
                NativeMethods.UnregisterHotKey(hotkeyWindow.Handle, HotkeyIdFocusNext);
                NativeMethods.UnregisterHotKey(hotkeyWindow.Handle, HotkeyIdFocusPrevious);
                for (int i = 0; i < 4; i++) NativeMethods.UnregisterHotKey(hotkeyWindow.Handle, HotkeyIdSwapLeft + i);
                hotkeyWindow.Dispose();
            }

            if (topBar != null) { topBar.Shutdown(); topBar = null; }

            RestoreManagedWindows();

            if (dropOverlay != null) dropOverlay.Dispose();
            if (modeToast != null) modeToast.Dispose();

            if (trayIcon != null)
            {
                trayIcon.Visible = false;
                if (trayIcon.Icon != null) trayIcon.Icon.Dispose();
                trayIcon.Dispose();
            }
            if (currentTrayHIcon != IntPtr.Zero)
            {
                NativeMethods.DestroyIcon(currentTrayHIcon);
                currentTrayHIcon = IntPtr.Zero;
            }

            if (uiDispatcher != null) uiDispatcher.Dispose();
            Application.Exit();
        }
    }    public sealed partial class SmartTilerEngine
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
    }    public sealed partial class SmartTilerEngine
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
    internal sealed class TopBarForm : Form
    {
        public const int BarHeightPx = 32;

        private const int ChipX = 8;
        private const int ChipPadX = 34;
        private const int StateGap = 10;
        private const int StatePad = 12;
        private const int CellW = 26;
        private const int CellH = 18;
        private const int CellGap = 4;
        private const int UndoW = 24;
        private const int UndoRightPad = 10;
        private const int OverflowW = 32;
        private const int OverflowGap = 4;

        private readonly Action onModeClick;
        private readonly Action<int> onCellClick;
        private readonly Action<int> onEllipsisClick;
        private readonly Action onUndoClick;
        private string modeLabel = "";
        private Color modeColor = Color.FromArgb(105, 110, 118);
        private string stateText = "";
        private List<PageCellWindow> pageCells = new List<PageCellWindow>();
        private Rectangle chipRect = Rectangle.Empty;
        private Rectangle undoRect = Rectangle.Empty;
        private Rectangle overflowRect = Rectangle.Empty;
        private int overflowCount = 0;
        private bool undoAvailable;
        private int hoverCell = -1;
        private bool hoverUndo;

        internal Action OnShellRestart;

        private sealed class PageCellWindow
        {
            public Rectangle Rect;
            public bool Active;
            public bool Blind;
            public int Windows;
            public string Tooltip;
            public bool IsEllipsis;
            public bool EllipsisLeft;
            public int PageIdx;
        }

        private sealed class CellTooltipForm : Form
        {
            private string text = "";
            internal CellTooltipForm()
            {
                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                StartPosition = FormStartPosition.Manual;
                TopMost = true;
                BackColor = Color.FromArgb(24, 24, 28);
                Font = new Font("Segoe UI", 9f, FontStyle.Regular, GraphicsUnit.Point);
            }
            protected override CreateParams CreateParams
            {
                get
                {
                    CreateParams cp = base.CreateParams;
                    const long WS_POPUP_STYLE = 0x80000000L;
                    cp.Style = unchecked((int)WS_POPUP_STYLE);
                    cp.ExStyle |= 0x00000080  | 0x08000000 ;
                    return cp;
                }
            }
            protected override bool ShowWithoutActivation { get { return true; } }

            internal void ShowFor(string tip, Point anchorBelow)
            {
                if (string.IsNullOrEmpty(tip)) { Hide(); return; }
                if (text != tip) { text = tip; Invalidate(); }
                Size sz = TextRenderer.MeasureText(text, Font);
                int w = sz.Width + 20, h = sz.Height + 10;
                Bounds = new Rectangle(anchorBelow.X, anchorBelow.Y + 2, w, h);
                if (!Visible) Show();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(228, 230, 235)))
                    e.Graphics.DrawString(text, Font, b, 10, 5);
                using (Pen p = new Pen(Color.FromArgb(86, 86, 96)))
                    e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            }
        }

        private CellTooltipForm cellTooltip;

        internal TopBarForm(Action modeClickHandler, Action<int> cellClickHandler, Action<int> ellipsisClickHandler, Action undoClickHandler)
        {
            onModeClick = modeClickHandler;
            onCellClick = cellClickHandler;
            onEllipsisClick = ellipsisClickHandler;
            onUndoClick = undoClickHandler;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            MinimumSize = Size.Empty;
            MaximizeBox = false;
            MinimizeBox = false;
            ControlBox = false;
            DoubleBuffered = true;
            BackColor = Color.FromArgb(37, 37, 43);
            ForeColor = Color.FromArgb(196, 198, 204);
            Font = new Font("Segoe UI", 9.75f, FontStyle.Regular, GraphicsUnit.Point);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                const long WS_POPUP_STYLE = 0x80000000L;
                cp.Style = unchecked((int)WS_POPUP_STYLE);
                cp.ExStyle |= 0x00000080  | 0x08000000  | 0x00000008 ;
                return cp;
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NativeMethods.WM_CLOSE_MSG) return;
            if (m.Msg == NativeMethods.WM_SYSCOMMAND_MSG && (m.WParam.ToInt64() & 0xFFF0) == NativeMethods.SC_CLOSE_CMD) return;
            if (m.Msg == NativeMethods.TaskbarCreatedMsg) OnTaskbarCreated();
            base.WndProc(ref m);
        }

        internal void OnTaskbarCreated()
        {
            if (OnShellRestart != null) OnShellRestart();
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        internal static void ComputeBarLayout(int width, int height, int modeLabelWidth, int stateTextWidth,
            int cellCount, bool undoAvail, int overflow,
            out Rectangle chip, out Rectangle undo, out Rectangle overflowR, out List<Rectangle> cells)
        {
            cells = new List<Rectangle>(cellCount > 0 ? cellCount : 1);
            if (width <= 0 || height <= 0)
            {
                chip = Rectangle.Empty; undo = Rectangle.Empty; overflowR = Rectangle.Empty;
                for (int i = 0; i < cellCount; i++) cells.Add(Rectangle.Empty);
                return;
            }
            int chipW = (modeLabelWidth > 0 ? modeLabelWidth : 0) + ChipPadX;
            chip = new Rectangle(ChipX, 5, chipW, height - 10);
            undo = undoAvail ? new Rectangle(width - UndoW - UndoRightPad, 5, UndoW, height - 10) : Rectangle.Empty;

            int overflowRightPad = UndoRightPad + (undoAvail ? UndoW + OverflowGap : 0);
            overflowR = overflow > 0
                ? new Rectangle(width - overflowRightPad - OverflowW, 5, OverflowW, height - 10)
                : Rectangle.Empty;
            int room = width - 8;
            if (undo.Width > 0 && undo.Left - 4 < room) room = undo.Left - 4;
            if (overflowR.Width > 0 && overflowR.Left - 4 < room) room = overflowR.Left - 4;
            int x = chip.Right + StateGap;
            if (stateTextWidth > 0) x += stateTextWidth + StatePad;
            for (int i = 0; i < cellCount; i++)
            {
                Rectangle r = new Rectangle(x, (height - CellH) / 2, CellW, CellH);
                if (r.Right > room) r = Rectangle.Empty;
                cells.Add(r);
                x += CellW + CellGap;
            }
        }

        private void RecomputeLayout()
        {
            if (Width <= 0 || Height <= 0) return;
            int labelW = 0, stateW = 0;
            try
            {
                using (Graphics g = CreateGraphics())
                {
                    if (!string.IsNullOrEmpty(modeLabel)) labelW = (int)Math.Ceiling(g.MeasureString(modeLabel, Font).Width);
                    if (!string.IsNullOrEmpty(stateText)) stateW = (int)Math.Ceiling(g.MeasureString(stateText, Font).Width);
                }
            }
            catch { labelW = modeLabel.Length * 8; stateW = stateText.Length * 8; }
            Rectangle chip, undo, overflowR;
            List<Rectangle> cells;
            ComputeBarLayout(Width, Height, labelW, stateW, pageCells.Count, undoAvailable, overflowCount,
                out chip, out undo, out overflowR, out cells);
            chipRect = chip; undoRect = undo; overflowRect = overflowR;
            for (int i = 0; i < pageCells.Count && i < cells.Count; i++) pageCells[i].Rect = cells[i];
        }

        internal int GetPagerCellSlots(int cellCount)
        {
            int labelW = 0, stateW = 0;
            try
            {
                using (Graphics g = CreateGraphics())
                {
                    if (!string.IsNullOrEmpty(modeLabel)) labelW = (int)Math.Ceiling(g.MeasureString(modeLabel, Font).Width);
                    if (!string.IsNullOrEmpty(stateText)) stateW = (int)Math.Ceiling(g.MeasureString(stateText, Font).Width);
                }
            }
            catch { labelW = modeLabel.Length * 8; stateW = stateText.Length * 8; }
            int chipW = (labelW > 0 ? labelW : 0) + ChipPadX;
            int overflowRightPad = UndoRightPad + (undoAvailable ? UndoW + OverflowGap : 0);
            int room = Width - 8;
            if (overflowCount > 0 && overflowRightPad + OverflowW < room) room -= overflowRightPad + OverflowW;
            int x = ChipX + chipW + StateGap + stateW + StatePad;
            int slots = 0;
            for (int i = 0; i < cellCount; i++)
            {
                if (x + CellW > room) break;
                slots++;
                x += CellW + CellGap;
            }
            return slots;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            RecomputeLayout();
            Invalidate();
        }

        internal void SetContent(string label, Color color, string state, List<object[]> cells, int activeIndex, int overflow, bool undoAvail)
        {
            bool changed = modeLabel != label || stateText != state || modeColor != color ||
                overflowCount != overflow || undoAvailable != undoAvail;
            if (cells == null || cells.Count != pageCells.Count) changed = true;
            else
            {
                for (int i = 0; i < cells.Count && !changed; i++)
                {
                    object[] c = cells[i];
                    string tip = c.Length > 3 ? (string)c[3] : null;
                    bool isEll = c.Length > 4 && (bool)c[4];
                    bool ellLeft = c.Length > 5 && (bool)c[5];
                    if ((int)c[1] != pageCells[i].Windows || (bool)c[2] != pageCells[i].Blind ||
                        tip != pageCells[i].Tooltip || isEll != pageCells[i].IsEllipsis || ellLeft != pageCells[i].EllipsisLeft ||
                        (!isEll && (int)c[0] == activeIndex) != pageCells[i].Active) changed = true;
                }
            }
            modeLabel = label; stateText = state; modeColor = color;
            overflowCount = overflow;
            undoAvailable = undoAvail;

            pageCells = new List<PageCellWindow>();
            if (cells != null)
            {
                for (int i = 0; i < cells.Count; i++)
                {
                    PageCellWindow w = new PageCellWindow();
                    w.Tooltip = cells[i].Length > 3 ? (string)cells[i][3] : null;
                    w.IsEllipsis = cells[i].Length > 4 && (bool)cells[i][4];
                    w.EllipsisLeft = cells[i].Length > 5 && (bool)cells[i][5];
                    w.Active = !w.IsEllipsis && (int)cells[i][0] == activeIndex;
                    w.Blind = (bool)cells[i][2];
                    w.Windows = (int)cells[i][1];
                    w.PageIdx = (int)cells[i][0];
                    pageCells.Add(w);
                }
            }
            RecomputeLayout();
            if (hoverCell >= pageCells.Count) { hoverCell = -1; HideCellTooltip(); }
            if (changed) Invalidate();
        }

        internal void LayoutForMonitor(RectI monitorFullBounds)
        {
            Bounds = new Rectangle(monitorFullBounds.Left, monitorFullBounds.Top, monitorFullBounds.Width, BarHeightPx);
        }

        internal void PlaceAppBarRect(RectI reserved)
        {
            Bounds = new Rectangle(reserved.Left, reserved.Top, reserved.Width, reserved.Height);
        }

        private static GraphicsPath Rounded(Rectangle r, int rad)
        {
            var p = new GraphicsPath();
            int d = rad * 2;
            if (r.Width <= d || r.Height <= d)
            {
                p.AddRectangle(r);
                return p;
            }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            SizeF label = g.MeasureString(modeLabel, Font);
            using (GraphicsPath chipPath = Rounded(chipRect, 4))
            {
                using (SolidBrush chip = new SolidBrush(Color.FromArgb(58, 58, 66)))
                    g.FillPath(chip, chipPath);
                using (Pen border = new Pen(Color.FromArgb(150, modeColor)))
                    g.DrawPath(border, chipPath);
            }
            using (SolidBrush dot = new SolidBrush(modeColor))
                g.FillEllipse(dot, chipRect.Left + 10, chipRect.Top + (chipRect.Height - 8) / 2, 8, 8);
            using (SolidBrush txt = new SolidBrush(Color.FromArgb(237, 238, 241)))
                g.DrawString(modeLabel, Font, txt, chipRect.Left + 24, (Height - label.Height) / 2 + 1);

            int cursorX = chipRect.Right + 10;
            if (!string.IsNullOrEmpty(stateText))
            {
                using (SolidBrush st = new SolidBrush(Color.FromArgb(184, 186, 192)))
                    g.DrawString(stateText, Font, st, cursorX, (Height - Font.Height) / 2 + 1);
                cursorX += (int)g.MeasureString(stateText, Font).Width + 12;
            }

            using (Font small = new Font(Font.FontFamily, 7.5f, FontStyle.Regular, GraphicsUnit.Point))
            {
                for (int i = 0; i < pageCells.Count; i++)
                {
                    PageCellWindow w = pageCells[i];
                    using (GraphicsPath cellPath = Rounded(w.Rect, 3))
                    {
                        if (w.IsEllipsis)
                        {
                            using (SolidBrush fill = new SolidBrush(i == hoverCell ? Color.FromArgb(74, 74, 84) : Color.FromArgb(56, 56, 64)))
                                g.FillPath(fill, cellPath);
                            using (Pen border = new Pen(i == hoverCell ? Color.FromArgb(190, modeColor) : Color.FromArgb(120, 122, 130)))
                                g.DrawPath(border, cellPath);
                            using (SolidBrush dots = new SolidBrush(Color.FromArgb(205, 207, 213)))
                            {
                                int dotsGap = 6;
                                int totalW = dotsGap * 2 + 2 * 3;
                                int startX = w.Rect.Left + (w.Rect.Width - totalW) / 2;
                                int cy = w.Rect.Top + w.Rect.Height / 2;
                                for (int d = 0; d < 3; d++)
                                    g.FillEllipse(dots, startX + d * dotsGap, cy - 1, 2, 2);
                            }
                        }
                        else
                        {
                        if (w.Active)
                        {
                            using (SolidBrush acc = new SolidBrush(modeColor)) g.FillPath(acc, cellPath);
                        }
                        else if (w.Windows > 0 && !w.Blind)
                        {
                            using (SolidBrush fill = new SolidBrush(Color.FromArgb(56, 56, 64))) g.FillPath(fill, cellPath);
                        }
                        using (Pen pen = new Pen(i == hoverCell ? Color.FromArgb(190, modeColor) :
                            w.Blind ? Color.FromArgb(122, 122, 132) : Color.FromArgb(86, 86, 96)))
                        {
                            if (w.Blind) pen.DashStyle = DashStyle.Dash;
                            g.DrawPath(pen, cellPath);
                        }
                        }

                        if (!w.IsEllipsis)
                        {
                        string cnt = w.Windows > 0 ? w.Windows.ToString(System.Globalization.CultureInfo.InvariantCulture) : "·";
                        using (SolidBrush cntBrush = new SolidBrush(
                            w.Active ? Color.White : w.Blind ? Color.FromArgb(128, 130, 138) : Color.FromArgb(205, 207, 213)))
                        {
                            SizeF cs = g.MeasureString(cnt, small);
                            g.DrawString(cnt, small, cntBrush,
                                w.Rect.Left + (w.Rect.Width - cs.Width) / 2,
                                w.Rect.Top + (w.Rect.Height - cs.Height) / 2);
                        }
                        }
                    }
                }
            }

            if (overflowRect != Rectangle.Empty)
            {
                using (GraphicsPath p = Rounded(overflowRect, 3))
                {
                    using (SolidBrush fill = new SolidBrush(Color.FromArgb(70, 56, 26)))
                        g.FillPath(fill, p);
                    using (Pen border = new Pen(Color.FromArgb(214, 158, 46)))
                        g.DrawPath(border, p);
                }
                string warn = "!" + overflowCount.ToString(System.Globalization.CultureInfo.InvariantCulture);
                using (SolidBrush wb = new SolidBrush(Color.FromArgb(228, 181, 92)))
                {
                    SizeF ws = g.MeasureString(warn, Font);
                    g.DrawString(warn, Font, wb,
                        overflowRect.Left + (overflowRect.Width - ws.Width) / 2,
                        (Height - ws.Height) / 2 + 1);
                }
            }
            if (undoRect != Rectangle.Empty)
            {
                using (GraphicsPath p = Rounded(undoRect, 3))
                {
                    using (SolidBrush fill = new SolidBrush(hoverUndo
                        ? Color.FromArgb(74, 74, 84) : Color.FromArgb(54, 54, 62)))
                        g.FillPath(fill, p);
                    using (Pen border = new Pen(Color.FromArgb(120, 122, 130)))
                        g.DrawPath(border, p);
                }
                using (SolidBrush u = new SolidBrush(Color.FromArgb(190, 192, 199)))
                {
                    SizeF us = g.MeasureString("↺", Font);
                    g.DrawString("↺", Font, u,
                        undoRect.Left + (undoRect.Width - us.Width) / 2,
                        (Height - us.Height) / 2 + 1);
                }
            }

            using (Pen edge = new Pen(Color.FromArgb(62, 62, 70)))
                g.DrawLine(edge, 0, Height - 1, Width, Height - 1);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;

            if (chipRect.Contains(e.Location) && onModeClick != null) { onModeClick(); return; }
            if (undoRect.Contains(e.Location) && onUndoClick != null) { onUndoClick(); return; }
            if (overflowRect.Contains(e.Location)) return;
            for (int i = 0; i < pageCells.Count; i++)
                if (pageCells[i].Rect.Contains(e.Location))
                {
                    if (pageCells[i].IsEllipsis)
                    {
                        if (onEllipsisClick != null) onEllipsisClick(pageCells[i].EllipsisLeft ? -1 : 1);
                    }
                    else if (onCellClick != null) onCellClick(pageCells[i].PageIdx);
                    return;
                }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (hoverCell >= pageCells.Count) { hoverCell = -1; HideCellTooltip(); }
            bool hand = chipRect.Contains(e.Location) || undoRect.Contains(e.Location);
            int hov = -1;
            for (int i = 0; i < pageCells.Count; i++)
                if (pageCells[i].Rect.Contains(e.Location)) { hov = i; hand = true; }
            bool hovUndo = undoRect.Contains(e.Location);
            if (hov != hoverCell || hovUndo != hoverUndo) { hoverCell = hov; hoverUndo = hovUndo; Invalidate(); }
            Cursor = hand ? Cursors.Hand : Cursors.Default;
            if (hov >= 0)
            {
                string tip = pageCells[hov].Tooltip;
                if (pageCells[hov].IsEllipsis)
                    tip = pageCells[hov].EllipsisLeft ? UiStrings.Text("previous pages") : UiStrings.Text("next pages");
                if (cellTooltip == null) cellTooltip = new CellTooltipForm();
                cellTooltip.ShowFor(tip,
                    new Point(pageCells[hov].Rect.Left, Bottom));
            }
            else HideCellTooltip();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hoverCell != -1 || hoverUndo) { hoverCell = -1; hoverUndo = false; Invalidate(); }
            Cursor = Cursors.Default;
            HideCellTooltip();
        }

        private void HideCellTooltip()
        {
            if (cellTooltip != null && cellTooltip.Visible) cellTooltip.Hide();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && cellTooltip != null) { cellTooltip.Dispose(); cellTooltip = null; }
            base.Dispose(disposing);
        }
    }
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
    }    public sealed partial class SmartTilerEngine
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
    }    public sealed partial class SmartTilerEngine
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
    }    public sealed partial class SmartTilerEngine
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
    }    public sealed partial class SmartTilerEngine
    {

        private void PostToUi(Action action)
        {
            if (isExiting || uiDispatcher == null || uiDispatcher.IsDisposed) return;
            try { uiDispatcher.BeginInvoke((MethodInvoker)delegate { if (!isExiting) action(); }); }
            catch (InvalidOperationException) { }
        }

        private void OnDisplaySettingsChanged(object sender, EventArgs e)
        {
            PostToUi(delegate { ScheduleSync(120); });
        }

        private void OnSessionEnding(object sender, SessionEndingEventArgs e)
        {
            if (isExiting || uiDispatcher == null || uiDispatcher.IsDisposed) return;
            try
            {
                if (uiDispatcher.InvokeRequired)
                    uiDispatcher.Invoke((MethodInvoker)delegate { if (!isExiting) RestoreManagedWindows(); });
                else RestoreManagedWindows();
            }
            catch (InvalidOperationException) { }
        }

        private void OnDebounceTick(object sender, EventArgs e)
        {
            SafeCallback("debounce", delegate { OnDebounceTickCore(sender, e); });
        }

        private void OnDebounceTickCore(object sender, EventArgs e)
        {
            debounceTimer.Stop();
            if (isExiting || modeController.CurrentMode == LayoutMode.Off) return;
            if (isUserInteracting)
            {

                if (!NativeMethods.IsLeftMouseButtonDown() &&
                    ClockMs - lastInteractionEvidenceMs > 250 &&
                    !NativeMethods.IsWindowInMoveSizeLoop(activeDragHwnd))
                {
                    Logger.Write("warn", "interaction watchdog: lost MOVESIZEEND, hwnd=" + activeDragHwnd + " — gesture cancelled");
                    CancelActiveInteraction();
                    ScheduleSync(75);
                    return;
                }
                ScheduleSync(60);
                return;
            }
            if (NativeMethods.IsLeftMouseButtonDown())
            {
                ScheduleSync(60);
                return;
            }
            RunSync(0);
        }

        private void ScheduleSync(int delayMs)
        {
            if (isExiting || !isInitialized || debounceTimer == null || modeController.CurrentMode == LayoutMode.Off) return;
            if (uiDispatcher != null && uiDispatcher.InvokeRequired)
            {
                PostToUi(delegate { ScheduleSync(delayMs); });
                return;
            }
            debounceTimer.Stop();
            syncScheduler.Request(ClockMs, delayMs);
            debounceTimer.Interval = Math.Max(30, delayMs);
            debounceTimer.Start();
        }

        private DateTime lastOverflowToast = DateTime.MinValue;

        private int currentOverflowCount;

        private void RunSync(int reconcileDepth)
        {
            if (isExiting || modeController.CurrentMode == LayoutMode.Off || pendingRecovery.Count > 0) return;
            if (isUserInteracting || isApplyingLayout || isSynchronizing) return;
            isSynchronizing = true;
            long start = Stopwatch.GetTimestamp();

            long tCollect0 = start; long tLayout0 = 0; long tApply0 = 0; long tApply1 = 0;
            try { RunSyncCore(reconcileDepth, ref tLayout0, ref tApply0, ref tApply1, tCollect0); }
            finally
            {
                isSynchronizing = false; syncScheduler.Completed(ClockMs);
                heartbeatTimer.Stop(); heartbeatTimer.Start();
                double total = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
                if (total >= 100.0)
                {

                    double collect = ((tLayout0 - tCollect0)) * 1000.0 / Stopwatch.Frequency;
                    string split = "";
                    if (tApply1 > 0)
                    {
                        double layout = (tApply0 - tLayout0) * 1000.0 / Stopwatch.Frequency;
                        double apply = (tApply1 - tApply0) * 1000.0 / Stopwatch.Frequency;
                        split = " (collect=" + collect.ToString("F1", System.Globalization.CultureInfo.InvariantCulture)
                              + " layout=" + layout.ToString("F1", System.Globalization.CultureInfo.InvariantCulture)
                              + " apply=" + apply.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + ")";
                    }
                    Logger.Write("debug", "Sync ms=" + total.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + split);
                }
                else Logger.Write("debug", "Sync ms=" + total.ToString("F2", System.Globalization.CultureInfo.InvariantCulture));
            }
        }

        private void RunSyncCore0(int reconcileDepth)
        {
            long tLayout0 = 0, tApply0 = 0, tApply1 = 0;
            RunSyncCore(reconcileDepth, ref tLayout0, ref tApply0, ref tApply1, Stopwatch.GetTimestamp());
        }

        private void RunSyncCore(int reconcileDepth, ref long tLayout0, ref long tApply0, ref long tApply1, long tCollect0)
        {

            List<MonitorSpec> liveMonitors = NativeMethods.EnumerateMonitors();
            if (liveMonitors.Count == 0) return;

            if (topBar != null) { topBar.SyncBegin(); topBar.EnsureMonitors(liveMonitors); }

            Dictionary<string, MonitorSpec> monMap = new Dictionary<string, MonitorSpec>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < liveMonitors.Count; i++)
            {
                monMap[liveMonitors[i].Id] = liveMonitors[i];
            }

            HashSet<long> aliveIds = new HashSet<long>();
            List<WindowSpec> eligible = CollectEligibleWindows(monMap, aliveIds);

            for (int i = 0; i < eligible.Count; i++)
            {
                if (eligible[i].State == WindowState.Normal)
                    modeController.RecordOriginalBoundsOnce(eligible[i].Id, eligible[i].CurrentBounds);
            }

            modeController.PruneDeadWindows(aliveIds);
            PruneDeadCaches(aliveIds);
            PersistSession(false);

            if (modeController.CurrentMode == LayoutMode.Tiling)
            {
                tLayout0 = Stopwatch.GetTimestamp();
                IntPtr fg = NativeMethods.GetForegroundWindow();
                long focusId = (fg != IntPtr.Zero) ? fg.ToInt64() : lastFocusedWindowId;
                SyncResult res = workspace.SyncTiling(liveMonitors, eligible, focusId);
                currentOverflowCount = res.OverflowWindowIds.Count;

                if (currentOverflowCount > 0 && (DateTime.Now - lastOverflowToast).TotalSeconds >= 5)
                {

                    if (trayIcon != null)
                    {
                        trayIcon.BalloonTipTitle = "SmartMouseTiler " + AppVersion;
                        trayIcon.BalloonTipText = UiStrings.Overflow(currentOverflowCount);
                        trayIcon.ShowBalloonTip(3000);
                    }
                    lastOverflowToast = DateTime.Now;
                }
                UpdateModeIndicators(false);
                tApply0 = Stopwatch.GetTimestamp();
                ApplyPlacements(res.Placements, true, reconcileDepth);
                tApply1 = Stopwatch.GetTimestamp();
            }
            else if (modeController.CurrentMode == LayoutMode.Cascade)
            {
                tLayout0 = Stopwatch.GetTimestamp();

                if (ClockMs >= CascadeRotateFreezeUntilMs)
                {
                    int stepPx = NativeMethods.GetCascadeStepPx();
                    List<WindowPlacement> cascadePlacements = workspace.ComputeCascade(liveMonitors, eligible, 0, stepPx);

                    if (workspace.LastCascadeDepthCollisions > 0)
                        Logger.Write("warn", "cascade: depth collisions = " + workspace.LastCascadeDepthCollisions);
                    tApply0 = Stopwatch.GetTimestamp();
                    ApplyPlacements(cascadePlacements, false, 0, true);
                    tApply1 = Stopwatch.GetTimestamp();
                }

                CascadeCardSetDiff(liveMonitors);
            }
            else if (modeController.CurrentMode == LayoutMode.Ribbon)
            {

                tLayout0 = Stopwatch.GetTimestamp();
                IntPtr fgRibbon = NativeMethods.GetForegroundWindow();
                long focusId = (fgRibbon != IntPtr.Zero) ? fgRibbon.ToInt64() : lastFocusedWindowId;
                List<WindowPlacement> ribbonPlacements = workspace.SyncPages(liveMonitors, eligible, focusId);
                tApply0 = Stopwatch.GetTimestamp();

                StripDeviancePass(liveMonitors, eligible, ribbonPlacements);
                long pageDragExclude = isUserInteracting && activeDragHwnd != IntPtr.Zero ? activeDragHwnd.ToInt64() : 0;
                ParkInactivePageWindows(pageDragExclude);
                ApplyPlacements(ribbonPlacements, false, 0);
                ReturnForeignPageWindows();
                tApply1 = Stopwatch.GetTimestamp();
            }

            if (topBar != null) { topBar.SyncEnd(); topBar.RefreshContent(); }

            if (auditSkips.Count > 0)
            {
                List<string> parts = new List<string>();
                foreach (KeyValuePair<long, string> kv in auditSkips)
                    parts.Add("#" + kv.Key.ToString(System.Globalization.CultureInfo.InvariantCulture) + "=" + kv.Value);
                parts.Sort();
                string sig = string.Join(",", parts.ToArray());
                if (sig != lastAuditSignature)
                {
                    Logger.Write("audit", "out-of-layout: " + sig);
                    lastAuditSignature = sig;
                }
            }
            else if (lastAuditSignature != null && lastAuditSignature.Length > 0) { lastAuditSignature = ""; Logger.Write("audit", "out-of-layout: (none)"); }
        }

        internal const int PageParkX = -32000;
        internal const int PageParkY = -32000;

        private void ParkInactivePageWindows(long excludeDragged)
        {
            List<long> park = workspace.GetParkedPageWindowIds(excludeDragged);
            for (int i = 0; i < park.Count; i++)
            {
                IntPtr hwnd = new IntPtr(park[i]);
                if (!NativeMethods.IsWindow(hwnd) || NativeMethods.IsIconic(hwnd)) continue;
                RectI cur = NativeMethods.GetVisualBounds(hwnd);
                if (cur.Left <= PageParkX + 2000 && cur.Top <= PageParkY + 2000) continue;
                try
                {
                    NativeMethods.SetWindowPos(hwnd, IntPtr.Zero, PageParkX, PageParkY, 0, 0,
                        NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);
                }
                catch (Exception ex) { Logger.Write("warn", "page park failed: " + ex.Message); }
            }
        }

        private void UnparkRibbonWindowsToOwners()
        {
            List<long> parked = workspace.GetParkedPageWindowIds(0);
            if (parked.Count == 0) return;
            List<MonitorSpec> live = NativeMethods.EnumerateMonitors();
            if (live.Count == 0) return;
            for (int i = 0; i < parked.Count; i++)
            {
                IntPtr hwnd = new IntPtr(parked[i]);
                if (!NativeMethods.IsWindow(hwnd)) continue;
                RectI cur = NativeMethods.GetVisualBounds(hwnd);
                if (cur.Left > PageParkX + 2000) continue;
                string ownerMonId = null;
                workspace.TryGetMonitorId(parked[i], out ownerMonId);
                MonitorSpec mon = live[0];
                for (int m = 0; m < live.Count; m++)
                    if (live[m].Id == ownerMonId) { mon = live[m]; break; }
                RectI wa = mon.WorkArea;
                try
                {
                    NativeMethods.SetWindowPos(hwnd, IntPtr.Zero, wa.Left + 8, wa.Top + 8, 0, 0,
                        NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);
                }
                catch (Exception ex) { Logger.Write("warn", "mode-exit unpark failed: " + ex.Message); }
            }
        }

        private void ReturnForeignPageWindows()
        {
            List<long> foreign = workspace.GetForeignActivePageWindowIds();
            if (foreign.Count == 0) return;
            List<MonitorSpec> live = NativeMethods.EnumerateMonitors();
            if (live.Count == 0) return;
            for (int i = 0; i < foreign.Count; i++)
            {
                IntPtr hwnd = new IntPtr(foreign[i]);
                if (!NativeMethods.IsWindow(hwnd)) continue;
                RectI cur = NativeMethods.GetVisualBounds(hwnd);
                if (cur.Left > PageParkX + 2000) continue;
                string ownerMonId = null;
                workspace.TryGetMonitorId(foreign[i], out ownerMonId);
                MonitorSpec mon = live[0];
                bool found = false;
                for (int m = 0; m < live.Count; m++)
                    if (live[m].Id == ownerMonId) { mon = live[m]; found = true; break; }
                if (!found) mon = live[0];
                RectI wa = mon.WorkArea;
                try
                {
                    NativeMethods.SetWindowPos(hwnd, IntPtr.Zero, wa.Left, wa.Top, wa.Width, wa.Height,
                        NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);
                }
                catch (Exception ex) { Logger.Write("warn", "page foreign return failed: " + ex.Message); }
            }
        }

        private void StripDeviancePass(List<MonitorSpec> liveMonitors, List<WindowSpec> eligible, List<WindowPlacement> placements)
        {
            if (placements.Count == 0) { stripDeviance.Clear(); return; }
            Dictionary<long, RectI> actualById = new Dictionary<long, RectI>();
            for (int i = 0; i < eligible.Count; i++)
            {
                if (!eligible[i].CurrentBounds.IsEmpty) actualById[eligible[i].Id] = eligible[i].CurrentBounds;
            }
            HashSet<long> currentIds = new HashSet<long>();
            for (int i = 0; i < placements.Count; i++)
            {
                WindowPlacement p = placements[i];
                currentIds.Add(p.Id);
                RectI actual;
                if (!actualById.TryGetValue(p.Id, out actual)) continue;
                if (IsBlacklisted(p.Id) || floatingWindows.Contains(p.Id)) continue;
                if (workspace.IsStripForeign(p.Id)) continue;
                StripDeviance d;
                if (!stripDeviance.TryGetValue(p.Id, out d)) { d = new StripDeviance(); stripDeviance[p.Id] = d; }
                if (!d.Target.Equals(p.Bounds))
                {

                    d.Target = p.Bounds; d.LastRect = actual; d.Landed = false;
                    workspace.StripDevianceTick(p.Id, false);
                    continue;
                }
                if (actual.ApproxEquals(p.Bounds, 2))
                {
                    d.Landed = true; d.LastRect = actual;
                    workspace.StripDevianceTick(p.Id, false);
                    continue;
                }
                if (!d.Landed) { d.LastRect = actual; continue; }
                if (actual.ApproxEquals(d.LastRect, 2)) continue;

                d.LastRect = actual;
                if (!workspace.StripDevianceTick(p.Id, true)) continue;

                workspace.ClearStripDeviance(p.Id);
                d.Landed = false;
                IntPtr hwnd = new IntPtr(p.Id);
                if (!NativeMethods.IsWindow(hwnd)) continue;
                bool parked = true;
                for (int m = 0; m < liveMonitors.Count; m++)
                {
                    RectI b = liveMonitors[m].FullBounds;
                    if (p.Bounds.Left < b.Right && b.Left < p.Bounds.Right && p.Bounds.Top < b.Bottom && b.Top < p.Bounds.Bottom) { parked = false; break; }
                }
                if (parked)
                {

                    try
                    {
                        string ownerMonId = null;
                        workspace.TryGetMonitorId(p.Id, out ownerMonId);
                        RectI wa = liveMonitors[0].WorkArea;
                        for (int m = 0; m < liveMonitors.Count; m++)
                            if (liveMonitors[m].Id == ownerMonId) { wa = liveMonitors[m].WorkArea; break; }
                        NativeMethods.SetWindowPos(hwnd, IntPtr.Zero, wa.Left + 8, wa.Top + 8, 0, 0,
                            NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);
                    }
                    catch { }
                    NativeMethods.ShowWindow(hwnd, NativeMethods.SW_MINIMIZE);
                    Logger.Write("warn", "strip: window " + p.Id + " resists parking 3x — minimized onscreen (slot kept)");
                }
                else
                {
                    workspace.MarkStripForeign(p.Id);
                    Logger.Write("warn", "strip: window " + p.Id + " rejects placement 3x — unmanaged (slot kept)");

                    PostToUi(delegate
                    {
                        if (modeToast != null) modeToast.ShowMessage(UiStrings.Text("STRIP: UNMANAGED"), Color.FromArgb(151, 90, 205));
                    });
                }
            }

            List<long> stale = new List<long>();
            foreach (KeyValuePair<long, StripDeviance> kv in stripDeviance)
            {
                if (!currentIds.Contains(kv.Key)) stale.Add(kv.Key);
            }
            for (int i = 0; i < stale.Count; i++) stripDeviance.Remove(stale[i]);
        }

        private static string AddToken(string list, string value) { return ExclusionRules.Add(list, value); }

        private static bool ContainsToken(string list, string value) { return ExclusionRules.Matches(list, value, false); }

        private Dictionary<long, string> auditSkips = new Dictionary<long, string>();

        private Dictionary<string, HashSet<long>> lastCascadeCardSet = new Dictionary<string, HashSet<long>>();
        private string lastAuditSignature = "";

        private List<WindowSpec> CollectEligibleWindows(Dictionary<string, MonitorSpec> monMap, HashSet<long> aliveIds)
        {
            List<WindowSpec> result = new List<WindowSpec>();
            auditSkips.Clear();

            NativeMethods.EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
            {
                if (!NativeMethods.IsWindow(hWnd)) return true;
                long id = hWnd.ToInt64();
                aliveIds.Add(id);
                uint pid;
                NativeMethods.GetWindowThreadProcessId(hWnd, out pid);
                uint previousPid;
                if (windowProcessIds.TryGetValue(id, out previousPid) && previousPid != pid) ForgetWindowState(id);
                windowProcessIds[id] = pid;

                if (floatingWindows.Contains(id) || IsBlacklisted(id))
                    return true;

                if (pid == 0 || pid == ownProcessId) return true;
                WindowMetadata metadata = ReadMetadata(hWnd, pid);

                if (IsShellProgressDialog(id, metadata))
                {
                    if (workspace.ContainsWindow(id) && !floatingWindows.Contains(id)) FloatDetachedWindow(id, hWnd);
                    return true;
                }

                if ((string.Equals(metadata.Exe, "explorer.exe", StringComparison.OrdinalIgnoreCase) && metadata.ClassName == "#32770") ||
                    ContainsToken(settings.ExcludeClass, metadata.ClassName) || ContainsToken(settings.ExcludeProcess, metadata.Exe) ||
                    ExclusionRules.Matches(settings.ExcludeTitleSubstring, NativeMethods.GetWindowTitle(hWnd), true))
                { workspace.RemoveWindow(id); return true; }

                WindowState state = WindowState.Normal;
                if (NativeMethods.IsIconic(hWnd)) state = WindowState.Minimized;
                else if (NativeMethods.IsZoomed(hWnd)) state = WindowState.Maximized;
                else if (NativeMethods.IsHungAppWindow(hWnd)) state = WindowState.Hung;

                if (state != WindowState.Minimized && state != WindowState.Hung && NativeMethods.IsBorderlessFullscreen(hWnd))
                {

                    bool enrolledFs = workspace.ContainsWindow(id);

                    if (topBar != null && !enrolledFs &&
                        !NativeMethods.IsShellWindow(hWnd) && state != WindowState.Maximized &&
                        NativeMethods.GetForegroundWindow() == hWnd)
                        topBar.NoteFullscreen(NativeMethods.GetMonitorIdForWindow(hWnd));
                    if (enrolledFs && state == WindowState.Normal && IsWhereWePutIt(id, hWnd))
                    {

                    }
                    else if (enrolledFs && (modeController.CurrentMode == LayoutMode.Ribbon || modeController.CurrentMode == LayoutMode.Cascade))
                    {

                        auditSkips[id] = "foreign(fullscreen, slot kept)";
                        state = WindowState.Foreign;
                    }
                    else
                    {

                        return true;
                    }
                }
                if (state != WindowState.Normal && workspace.ContainsWindow(id))
                {
                    string parkedMon = NativeMethods.GetMonitorIdForWindow(hWnd);
                    if ((string.IsNullOrEmpty(parkedMon) || !monMap.ContainsKey(parkedMon)) &&
                        modeController.CurrentMode == LayoutMode.Cascade && workspace.IsCascadeEnrolled(id))
                    {
                        string homeMon;
                        if (workspace.TryGetCascadeHome(id, out homeMon)) parkedMon = homeMon;
                    }
                    if (!string.IsNullOrEmpty(parkedMon) && monMap.ContainsKey(parkedMon))
                    {
                        Size parkedMin;
                        if (!minSizeCache.TryGetValue(id, out parkedMin)) parkedMin = new Size(BspTree.DefaultMinTileWidth, BspTree.DefaultMinTileHeight);

                        bool restoreMax = WindowPolicy.ShouldRestoreMaximized(state, workspace.TileMaximized)
                            && modeController.CurrentMode != LayoutMode.Ribbon

                            || (modeController.CurrentMode == LayoutMode.Ribbon && state == WindowState.Maximized && !workspace.IsRibbonEnrolled(id));
                        if (restoreMax && !NativeMethods.IsHungAppWindow(hWnd))
                        {
                            NativeMethods.ShowWindow(hWnd, NativeMethods.SW_RESTORE);
                            if (!NativeMethods.IsZoomed(hWnd)) state = WindowState.Normal;
                        }
                        if (state == WindowState.Hung) auditSkips[id] = "hung(app busy/frozen, slot kept)";
                        result.Add(new WindowSpec(id, parkedMon, parkedMin.Width, parkedMin.Height, NativeMethods.GetVisualBounds(hWnd), state, (int)pid));
                    }
                    return true;
                }

                if (state == WindowState.Hung || state == WindowState.Minimized)
                {
                    if (modeController.CurrentMode == LayoutMode.Cascade && workspace.IsCascadeEnrolled(id))
                    {
                        string keepMon = NativeMethods.GetMonitorIdForWindow(hWnd);
                        if (string.IsNullOrEmpty(keepMon) || !monMap.ContainsKey(keepMon))
                        {
                            string homeMon;
                            if (workspace.TryGetCascadeHome(id, out homeMon)) keepMon = homeMon;
                        }
                        if (!string.IsNullOrEmpty(keepMon) && monMap.ContainsKey(keepMon))
                        {
                            result.Add(new WindowSpec(id, keepMon, 140, 100, NativeMethods.GetVisualBounds(hWnd), state, (int)pid));
                            return true;
                        }
                    }
                    if (state == WindowState.Hung) return true;
                }
                if (!NativeMethods.IsWindowVisible(hWnd))
                {

                    if (workspace.ContainsWindow(id))
                    {
                        string hiddenMon = NativeMethods.GetMonitorIdForWindow(hWnd);
                        if (!string.IsNullOrEmpty(hiddenMon) && monMap.ContainsKey(hiddenMon))
                        {
                            Size hiddenMin; if (!minSizeCache.TryGetValue(id, out hiddenMin)) hiddenMin = new Size(140, 100);
                            result.Add(new WindowSpec(id, hiddenMon, hiddenMin.Width, hiddenMin.Height, new RectI(), WindowState.Cloaked, (int)pid));
                        }
                        else auditSkips[id] = "hidden(unresolved monitor)";
                    }
                    return true;
                }

                if (NativeMethods.GetWindow(hWnd, NativeMethods.GW_OWNER) != IntPtr.Zero)
                    return true;

                if (metadata.Cloaked)
                {
                    if (workspace.ContainsWindow(id))
                    {
                        string hiddenMon = NativeMethods.GetMonitorIdForWindow(hWnd);
                        if (!string.IsNullOrEmpty(hiddenMon) && monMap.ContainsKey(hiddenMon))
                        {
                            Size hiddenMin; if (!minSizeCache.TryGetValue(id, out hiddenMin)) hiddenMin = new Size(140, 100);
                            result.Add(new WindowSpec(id, hiddenMon, hiddenMin.Width, hiddenMin.Height, new RectI(), WindowState.Cloaked, (int)pid));
                            auditSkips[id] = "cloaked(virtual desktop/suspended, slot kept)";
                        }
                    }
                    return true;
                }

                int style = NativeMethods.GetWindowLong(hWnd, NativeMethods.GWL_STYLE);
                int exStyle = NativeMethods.GetWindowLong(hWnd, NativeMethods.GWL_EXSTYLE);

                if ((style & NativeMethods.WS_CHILD) != 0) return true;
                if ((style & NativeMethods.WS_DISABLED) != 0) return true;
                if ((style & NativeMethods.WS_THICKFRAME) == 0) return true;
                if ((exStyle & NativeMethods.WS_EX_TOOLWINDOW) != 0) return true;
                if ((exStyle & NativeMethods.WS_EX_NOACTIVATE) != 0) return true;
                if ((exStyle & NativeMethods.WS_EX_TOPMOST) != 0) return true;

                string cls = metadata.ClassName;
                if (string.IsNullOrEmpty(cls) || ExcludedClassNames.Contains(cls) || ContainsToken(settings.ExcludeClass, cls))
                    return true;
                if (ContainsToken(settings.ExcludeProcess, metadata.Exe)) return true;

                string title = NativeMethods.GetWindowTitle(hWnd);
                if (string.IsNullOrEmpty(title) || title == "Program Manager" || ExclusionRules.Matches(settings.ExcludeTitleSubstring, title, true))
                    return true;

                string monId = NativeMethods.GetMonitorIdForWindow(hWnd);
                MonitorSpec mon;
                if (string.IsNullOrEmpty(monId) || !monMap.TryGetValue(monId, out mon))
                    return true;

                RectI visual = NativeMethods.GetVisualBounds(hWnd);
                if (visual.IsEmpty || visual.Width < 80 || visual.Height < 60)
                    return true;

                if (WindowPolicy.ShouldRestoreMaximized(state, workspace.TileMaximized) ||
                    (modeController.CurrentMode == LayoutMode.Ribbon && state == WindowState.Maximized))
                {
                    if (!NativeMethods.IsHungAppWindow(hWnd))
                    {
                        NativeMethods.ShowWindow(hWnd, NativeMethods.SW_RESTORE);
                        if (!NativeMethods.IsZoomed(hWnd)) { state = WindowState.Normal; visual = NativeMethods.GetVisualBounds(hWnd); }
                    }
                }
                Size minSize = state == WindowState.Normal ? GetCachedMinSize(hWnd, mon) : new Size(140, 100);
                result.Add(new WindowSpec(id, monId, minSize.Width, minSize.Height, visual, state, (int)pid));
                return true;
            }, IntPtr.Zero);

            foreach (KeyValuePair<long, uint> item in new Dictionary<long, uint>(windowProcessIds))
            {
                IntPtr hwnd = new IntPtr(item.Key); uint pid;
                if (!NativeMethods.IsWindow(hwnd)) { ForgetWindowState(item.Key); continue; }
                NativeMethods.GetWindowThreadProcessId(hwnd, out pid);
                if (pid != item.Value) { ForgetWindowState(item.Key); continue; }
                aliveIds.Add(item.Key);
            }
            HashSet<long> included = new HashSet<long>();
            foreach (WindowSpec spec in result) included.Add(spec.Id);
            foreach (WindowSpec parkedSnapshot in workspace.GetParkedSnapshot())
            {
                WindowSpec parked = parkedSnapshot;
                if (!aliveIds.Contains(parked.Id) || included.Contains(parked.Id)) continue;
                IntPtr hwnd = new IntPtr(parked.Id);
                WindowMetadata metadata = ReadMetadata(hwnd, (uint)parked.ProcessId);
                if (!IsEligibleForTiling(hwnd, metadata, monMap)) { ForgetWindowState(parked.Id); continue; }
                bool minimized = NativeMethods.IsIconic(hwnd);
                bool maximized = NativeMethods.IsZoomed(hwnd);
                bool hung = NativeMethods.IsHungAppWindow(hwnd);
                bool fullscreen = !minimized && !hung && NativeMethods.IsBorderlessFullscreen(hwnd);

                bool fullscreenForBar = fullscreen && !maximized;
                string liveMonitor = NativeMethods.GetMonitorIdForWindow(hwnd);
                if (fullscreenForBar && topBar != null) topBar.NoteFullscreen(liveMonitor);
                bool monitorUnavailable = string.IsNullOrEmpty(liveMonitor) || !monMap.ContainsKey(liveMonitor);
                bool transient = minimized || hung || metadata.Cloaked || fullscreen || monitorUnavailable || (maximized && !workspace.TileMaximized);
                if (transient)
                {
                    parked.State = minimized ? WindowState.Minimized : (maximized ? WindowState.Maximized : (hung ? WindowState.Hung : WindowState.Cloaked));
                    result.Add(parked);
                    continue;
                }
                if (IsEligibleForTiling(hwnd, metadata, monMap))
                {
                    parked.State = WindowState.Cloaked;
                    result.Add(parked);
                    continue;
                }
                ForgetWindowState(parked.Id);
            }
            return result;
        }

        private bool IsEligibleForTiling(IntPtr hwnd, WindowMetadata metadata, Dictionary<string, MonitorSpec> monMap)
        {
            if (hwnd == IntPtr.Zero || !NativeMethods.IsWindow(hwnd)) return false;
            uint pid; NativeMethods.GetWindowThreadProcessId(hwnd, out pid);
            if (pid == 0 || pid == ownProcessId || floatingWindows.Contains(hwnd.ToInt64()) || IsBlacklisted(hwnd.ToInt64())) return false;
            if ((string.Equals(metadata.Exe, "explorer.exe", StringComparison.OrdinalIgnoreCase) && metadata.ClassName == "#32770") ||
                string.IsNullOrEmpty(metadata.ClassName) || ExcludedClassNames.Contains(metadata.ClassName) ||
                ContainsToken(settings.ExcludeClass, metadata.ClassName) || ContainsToken(settings.ExcludeProcess, metadata.Exe) ||
                ExclusionRules.Matches(settings.ExcludeTitleSubstring, NativeMethods.GetWindowTitle(hwnd), true)) return false;
            bool borderlessFullscreen = NativeMethods.IsBorderlessFullscreen(hwnd);
            if (!metadata.Cloaked && !NativeMethods.IsIconic(hwnd) && !NativeMethods.IsHungAppWindow(hwnd) && !borderlessFullscreen)
            {
                if (!NativeMethods.IsWindowVisible(hwnd) || NativeMethods.GetWindow(hwnd, NativeMethods.GW_OWNER) != IntPtr.Zero) return false;
                int style = NativeMethods.GetWindowLong(hwnd, NativeMethods.GWL_STYLE);
                int exStyle = NativeMethods.GetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE);
                if ((style & (NativeMethods.WS_CHILD | NativeMethods.WS_DISABLED)) != 0 || (style & NativeMethods.WS_THICKFRAME) == 0 ||
                    (exStyle & (NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOPMOST)) != 0) return false;
            }
            if (metadata.Cloaked || NativeMethods.IsIconic(hwnd) || NativeMethods.IsHungAppWindow(hwnd) || borderlessFullscreen) return true;
            string monitor = NativeMethods.GetMonitorIdForWindow(hwnd);
            return !string.IsNullOrEmpty(monitor) && monMap.ContainsKey(monitor);
        }

        private void CascadeCardSetDiff(List<MonitorSpec> liveMonitors)
        {
            for (int m = 0; m < liveMonitors.Count; m++)
            {
                string monId = liveMonitors[m].Id;
                List<long> cards = workspace.GetCascadeCardIds(monId);
                HashSet<long> now = new HashSet<long>(cards);
                HashSet<long> prev;
                if (!lastCascadeCardSet.TryGetValue(monId, out prev)) prev = new HashSet<long>();
                bool same = prev.Count == now.Count;
                if (same)
                    foreach (long id in now) if (!prev.Contains(id)) { same = false; break; }
                if (same) { lastCascadeCardSet[monId] = now; continue; }
                List<string> lost = new List<string>(), gained = new List<string>();
                foreach (long id in prev)
                    if (!now.Contains(id))
                    {
                        WindowState st;
                        if (!workspace.TryGetWindowState(id, out st)) st = WindowState.Normal;
                        RectI rc = NativeMethods.GetVisualBounds(new IntPtr(id));
                        string md = null;
                        if (metadataCache != null) { WindowMetadata meta; if (metadataCache.TryGetValue(id, out meta)) md = meta.Exe; }
                        lost.Add(id + "(" + st + (string.IsNullOrEmpty(md) ? "" : " " + md) + " @" + rc.Left + "," + rc.Top + " " + rc.Width + "x" + rc.Height + ")");
                    }
                foreach (long id in now)
                    if (!prev.Contains(id)) gained.Add(id.ToString(System.Globalization.CultureInfo.InvariantCulture));
                Logger.Write("warn", "cascade " + monId + ": cards " + prev.Count + "→" + now.Count +
                    (lost.Count == 0 ? "" : " −[" + string.Join(", ", lost.ToArray()) + "]") +
                    (gained.Count == 0 ? "" : " +[" + string.Join(", ", gained.ToArray()) + "]"));
                lastCascadeCardSet[monId] = now;
            }
        }

        private bool IsWhereWePutIt(long id, IntPtr hwnd)
        {
            RectI sent;
            return syncSentTargets.TryGetValue(id, out sent) &&
                sent.ApproxEquals(NativeMethods.GetVisualBounds(hwnd), 8);
        }

        private bool TryGetCascadeSentBounds(long id, out RectI bounds)
        {
            bounds = default(RectI);
            RectI sent;
            if (!syncSentTargets.TryGetValue(id, out sent)) return false;
            bounds = sent;
            return true;
        }

        private bool CanPosition(long id, uint expectedPid)
        {
            IntPtr hwnd = new IntPtr(id); uint pid;
            if (expectedPid == 0 || !NativeMethods.IsWindow(hwnd)) return false;
            NativeMethods.GetWindowThreadProcessId(hwnd, out pid);
            if (pid != expectedPid || NativeMethods.IsIconic(hwnd) || NativeMethods.IsZoomed(hwnd) || NativeMethods.IsHungAppWindow(hwnd) || !NativeMethods.IsWindowVisible(hwnd)) return false;
            if (!restoringManagedWindows && NativeMethods.IsBorderlessFullscreen(hwnd))
            {

                if (!IsWhereWePutIt(id, hwnd)) return false;
            }

            if (!restoringManagedWindows && (floatingWindows.Contains(id) || IsBlacklisted(id))) return false;
            int cloaked; return NativeMethods.DwmGetWindowAttribute(hwnd, NativeMethods.DWMWA_CLOAKED, out cloaked, sizeof(int)) != 0 || cloaked == 0;
        }
    }    public sealed partial class SmartTilerEngine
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
    }    public sealed partial class SmartTilerEngine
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
    public struct DragStats
    {
        public int Ticks;
        public int Sent;
        public int HeldBackpressure;
        public int SuppressedDup;
        public int FinalCatchUpPx;
        public int WindowsMoved;
        public void Reset() { Ticks = 0; Sent = 0; HeldBackpressure = 0; SuppressedDup = 0; FinalCatchUpPx = 0; WindowsMoved = 0; }
    }
    public sealed partial class SmartTilerEngine
    {

        private const string AutorunRegKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string AutorunValueName = "SmartMouseTiler";

        private bool AutorunRegistryGetValue(out string existing)
        {
            existing = null;
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(AutorunRegKey, false))
                {
                    if (key == null) return true;
                    object raw = key.GetValue(AutorunValueName);
                    if (raw != null) existing = raw.ToString();
                }
                return true;
            }
            catch { return false; }
        }

        private string BuildAutorunCommand()
        {
            try
            {
                string exePath;
                using (Process proc = Process.GetCurrentProcess())
                {
                    exePath = proc.MainModule.FileName;
                }
                string procName = System.IO.Path.GetFileNameWithoutExtension(exePath).ToLowerInvariant();
                if (procName == "powershell" || procName == "pwsh")
                {
                    string home = PortableStore.LocalDirectory;
                    if (string.IsNullOrEmpty(home)) home = System.IO.Path.GetDirectoryName(exePath);
                    string ps1 = System.IO.Path.Combine(home, "script.ps1");
                    return "powershell.exe -NoProfile -ExecutionPolicy Bypass -STA -WindowStyle Hidden -File \"" + ps1 + "\"";
                }
                return "\"" + exePath + "\"";
            }
            catch
            {
                return null;
            }
        }

        internal bool IsAutorunEnabled()
        {
            string existing;
            if (!AutorunRegistryGetValue(out existing)) return false;
            return !string.IsNullOrEmpty(existing);
        }

        internal bool SetAutorunEnabled(bool enable)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(AutorunRegKey))
                {
                    if (key == null) return false;
                    if (enable)
                    {
                        string command = BuildAutorunCommand();
                        if (string.IsNullOrEmpty(command)) return false;
                        key.SetValue(AutorunValueName, command, RegistryValueKind.String);
                    }
                    else
                    {
                        if (key.GetValue(AutorunValueName) != null) key.DeleteValue(AutorunValueName);
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                Logger.Write("warn", "autorun registry write failed: " + ex.Message);
                return false;
            }
        }

        private void ToggleAutorun()
        {
            bool want = !IsAutorunEnabled();
            bool ok = SetAutorunEnabled(want);
            string label = UiStrings.Text("Autostart");
            if (modeToast != null)
                modeToast.ShowMessage(label + ": " + (ok ? (want ? UiStrings.Text("on") : UiStrings.Text("off")) : UiStrings.Text("registry error")), Color.FromArgb(0, 120, 215));
            Logger.Write("info", "autorun " + (want ? "on" : "off") + (ok ? "" : " FAILED"));
        }
    }
    public static class PortableStore
    {
        private static readonly string root = ResolveRoot();

        private static string ResolveRoot()
        {

            try
            {
                string home = Environment.GetEnvironmentVariable("SMT_HOME");
                if (!string.IsNullOrEmpty(home) && System.IO.Directory.Exists(home)) return home;
            }
            catch { }

            try
            {
                System.Reflection.Assembly entry = System.Reflection.Assembly.GetEntryAssembly();
                if (entry != null && !string.IsNullOrEmpty(entry.Location))
                    return System.IO.Path.GetDirectoryName(entry.Location);
            }
            catch { }

            try { return System.IO.Path.GetDirectoryName(System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName); }
            catch { return System.IO.Directory.GetCurrentDirectory(); }
        }

        private static bool IsProtectedSystemDirectory(string candidate)
        {
            if (string.IsNullOrEmpty(candidate)) return true;
            string path;
            try { path = System.IO.Path.GetFullPath(candidate).TrimEnd('\\', '/').ToUpperInvariant(); }
            catch { return true; }
            string windir;
            try { windir = Environment.GetEnvironmentVariable("SystemRoot"); } catch { windir = null; }
            if (string.IsNullOrEmpty(windir))
            {
                try { windir = Environment.GetFolderPath(Environment.SpecialFolder.Windows); } catch { windir = null; }
            }
            if (!string.IsNullOrEmpty(windir))
            {
                string windows = System.IO.Path.GetFullPath(windir).TrimEnd('\\', '/').ToUpperInvariant();
                if (path.Equals(windows, StringComparison.Ordinal)) return true;
                if (path.StartsWith(windows + "\\", StringComparison.Ordinal)) return true;
            }
            string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            if (!string.IsNullOrEmpty(programFiles))
            {
                string pf = System.IO.Path.GetFullPath(programFiles).TrimEnd('\\', '/').ToUpperInvariant();
                if (path.Equals(pf, StringComparison.Ordinal)) return true;
                if (path.StartsWith(pf + "\\", StringComparison.Ordinal)) return true;
            }
            string programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            if (!string.IsNullOrEmpty(programFilesX86))
            {
                string pfx86 = System.IO.Path.GetFullPath(programFilesX86).TrimEnd('\\', '/').ToUpperInvariant();
                if (path.Equals(pfx86, StringComparison.Ordinal)) return true;
                if (path.StartsWith(pfx86 + "\\", StringComparison.Ordinal)) return true;
            }
            return false;
        }

        public static string LocalDirectory
        {
            get
            {
                if (IsProtectedSystemDirectory(root)) return null;
                return root;
            }
        }

        public static string Combine(string fileName)
        {
            string dir = LocalDirectory;
            return dir == null ? null : System.IO.Path.Combine(dir, fileName);
        }

    }

    public static class SettingsStore
    {
        public static string FilePath { get { return PortableStore.Combine("settings.ini"); } }
        public static Settings Load()
        {
            try
            {
                string path = FilePath;
                if (path == null || !System.IO.File.Exists(path)) return new Settings();
                return Settings.Parse(System.IO.File.ReadAllText(path, new System.Text.UTF8Encoding(false, true)));
            }
            catch (Exception ex) { Logger.Write("warn", "Cannot read settings: " + ex.Message); return new Settings(); }
        }
        public static bool Save(Settings settings)
        {
            try
            {
                string path = FilePath;
                if (path == null) return false;
                string tmp = path + ".tmp";
                System.IO.File.WriteAllText(tmp, settings.ToText(), new System.Text.UTF8Encoding(false));
                if (System.IO.File.Exists(path)) System.IO.File.Replace(tmp, path, null); else System.IO.File.Move(tmp, path);
                return true;
            }
            catch (Exception ex) { Logger.Write("warn", "Cannot save settings: " + ex.Message); return false; }
        }
    }

    public static class SessionFiles
    {
        public static string FilePath { get { return PortableStore.Combine("session.txt"); } }
        public static List<SessionEntry> Load()
        {
            try
            {
                string path = FilePath;
                if (path == null || !System.IO.File.Exists(path)) return new List<SessionEntry>();
                return SessionStore.Parse(System.IO.File.ReadAllText(path, new System.Text.UTF8Encoding(false, true)));
            }
            catch { return new List<SessionEntry>(); }
        }
        public static bool Save(IList<SessionEntry> entries)
        {
            try
            {
                string path = FilePath;
                if (path == null) return false;
                string tmp = path + ".tmp";
                System.IO.File.WriteAllText(tmp, SessionStore.Serialize(entries), new System.Text.UTF8Encoding(false));
                if (System.IO.File.Exists(path)) System.IO.File.Replace(tmp, path, null); else System.IO.File.Move(tmp, path);
                return true;
            }
            catch { return false; }
        }
        public static bool Delete()
        {
            try
            {
                string path = FilePath;
                if (path == null || !System.IO.File.Exists(path)) return true;
                System.IO.File.Delete(path);
                return true;
            }
            catch { return false; }
        }
    }

    public sealed class Logger
    {
        private static bool enabled;
        private static bool debug;
        private static readonly object gate = new object();

        private static readonly Dictionary<string, long> lastKeyMs = new Dictionary<string, long>(64);
        public static void Configure(Settings settings) { enabled = settings.Log; debug = settings.LogLevel == "debug"; }
        public static string Format(DateTime time, string level, string message) { return LogFormat.Format(time, level, message); }
        public static void Write(string level, string message)
        {

            if (level == "debug" && !debug) return;
            if (!enabled && level != "warn" && level != "error" && level != "fatal") return;
            try
            {
                string key = level;
                if (message != null)
                {
                    int sp = message.IndexOf(' ');
                    key = sp > 0 ? message.Substring(0, sp) : message;
                    if (key.Length > 24) key = key.Substring(0, 24);
                }
                long now = DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond;
                long last;
                lock (gate)
                {
                    if (lastKeyMs.TryGetValue(key, out last) && now - last < 50) return;
                    lastKeyMs[key] = now;
                }
                string path = PortableStore.Combine("smt.log");
                if (path != null) Append(path, Format(DateTime.Now, level, message));
            }
            catch { }
        }
        public static void Append(string path, string line)
        {
            lock (gate)
            {
                string dir = System.IO.Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !System.IO.Directory.Exists(dir)) return;
                string row = line + Environment.NewLine;
                if (System.IO.File.Exists(path) && new System.IO.FileInfo(path).Length + Encoding.UTF8.GetByteCount(row) > 524288)
                {
                    string old = path + ".1"; if (System.IO.File.Exists(old)) System.IO.File.Delete(old);
                    System.IO.File.Move(path, old);
                }
                System.IO.File.AppendAllText(path, row, new UTF8Encoding(false));
            }
        }
    }

    public static class Program
    {
        [STAThread]
        public static void Main()
        {

            using (System.Threading.Mutex instance = new System.Threading.Mutex(false, @"Local\SmartMouseTiler.Engine"))
            {
                bool acquired = false;
                try
                {
                    try { acquired = instance.WaitOne(0, false); }
                    catch (System.Threading.AbandonedMutexException) { acquired = true; }
                    if (!acquired)
                    {

                        MessageBox.Show(
                            UiStrings.AlreadyRunning + "\r\n\r\n" +
                            "Не запущена версия " + SmartTilerEngine.AppVersion + ".\r\n" +
                            "Наведите курсор на значок SmartMouseTiler в трее — в подсказке видно ВЕРСИЮ работающей копии.\r\n" +
                            "Если она старая: удалите её из автозагрузки (в Диспетчере задач → Автозагрузка, или в СТАРОЙ папке через autorun.bat → [3]), затем запустите эту.",
                            "SmartMouseTiler " + SmartTilerEngine.AppVersion, MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                    }
                    NativeMethods.EnableBestDpiAwareness();
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                    SmartTilerEngine engine = null;
                    System.Threading.ThreadExceptionEventHandler uiFailure = delegate(object sender, System.Threading.ThreadExceptionEventArgs e)
                    {
                        Logger.Write("error", e.Exception.ToString());
                        if (engine != null) { engine.EmergencyRestore(); engine.StopAfterFailure(); }
                        else Application.Exit();
                    };
                    UnhandledExceptionEventHandler fatalFailure = delegate(object sender, UnhandledExceptionEventArgs e)
                    {
                        Logger.Write("fatal", Convert.ToString(e.ExceptionObject));
                        if (engine != null) engine.EmergencyRestore();
                    };
                    Application.ThreadException += uiFailure;
                    AppDomain.CurrentDomain.UnhandledException += fatalFailure;
                    try { engine = new SmartTilerEngine(); engine.Start(); Application.Run(engine); }
                    catch (Exception ex)
                    {
                        Logger.Write("fatal", ex.ToString());
                        if (engine != null) engine.EmergencyRestore();
                        MessageBox.Show(ex.Message, "SmartMouseTiler", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                    finally
                    {
                        Application.ThreadException -= uiFailure;
                        AppDomain.CurrentDomain.UnhandledException -= fatalFailure;
                    }
                }
                finally { if (acquired) instance.ReleaseMutex(); }
            }
        }
    }
}
"@

# Portable policy: SMT_HOME pins the config folder to THIS script's folder.
# The engine is compiled in memory here, so without this hint it would see
# powershell.exe (System32) as its home and keep storage disabled.
try {
    $env:SMT_HOME = $PSScriptRoot
    if (-not $env:SMT_HOME) {
        $env:SMT_HOME = Get-Location -PSProvider FileSystem | Select-Object -First 1 | ForEach-Object { $_.Path }
    }
} catch { }

try {
    Add-Type -TypeDefinition $CSharpCode -ReferencedAssemblies @("System.Windows.Forms", "System.Drawing") -ErrorAction Stop
    [SmartMouseTiler.Program]::Main()
} catch {
    $startupError = $_.Exception.ToString()
    # Portable policy: the startup log is written next to THIS script, never to
    # any profile or system folder. If the folder is read-only the log is
    # silently skipped and the error is still shown to the user.
    $directory = $env:SMT_HOME
    try {
        $log = Join-Path $directory 'startup.log'
        if ((Test-Path $log) -and (Get-Item $log).Length -ge 524288) { Move-Item $log ($log + '.1') -Force }
        [IO.File]::AppendAllText($log, ((Get-Date -Format 'yyyy-MM-dd HH:mm:ss.fff') + ' ERROR ' + $startupError + [Environment]::NewLine), (New-Object Text.UTF8Encoding($false)))
    } catch { }
    try {
        Add-Type -AssemblyName System.Windows.Forms -ErrorAction Stop
        [Windows.Forms.MessageBox]::Show($startupError, 'SmartMouseTiler startup failed') | Out-Null
    } catch { }
    exit 1
}