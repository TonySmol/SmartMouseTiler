using System;
using System.Collections.Generic;

namespace SmartMouseTiler
{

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
}
