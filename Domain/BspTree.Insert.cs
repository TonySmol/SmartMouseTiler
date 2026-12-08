using System;
using System.Collections.Generic;

namespace SmartMouseTiler
{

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
}
