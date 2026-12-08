using System;
using System.Collections.Generic;

namespace SmartMouseTiler
{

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
}
