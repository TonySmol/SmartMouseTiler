using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace SmartMouseTiler
{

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
    }
}
