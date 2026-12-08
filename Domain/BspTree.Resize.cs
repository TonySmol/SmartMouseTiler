using System;
using System.Collections.Generic;

namespace SmartMouseTiler
{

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
}
