using System;
using System.Collections.Generic;

namespace SmartMouseTiler
{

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
}
