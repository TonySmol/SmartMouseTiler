using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SmartMouseTiler
{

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
}
