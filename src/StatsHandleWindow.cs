using System;
using System.Drawing;
using System.Windows.Forms;

namespace MapleOverlay
{
    // Small grab handle pinned to the statistics card's top-left corner. The card itself is
    // click-through (WS_EX_TRANSPARENT), so this handle is the only part of the widget the
    // mouse can interact with: drag it to move the card or right-click for session controls.
    internal sealed class StatsHandleWindow : Form
    {
        private const int WS_EX_TOOLWINDOW = 0x80;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private bool dragging;
        private Point dragStart;
        private Point cardStart;
        private StatsSettingsPanel settings;
        internal StatisticsWindow Card;

        internal StatsHandleWindow()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            Size = new Size(14, 14);
            BackColor = Color.FromArgb(246, 196, 87);
            Cursor = Cursors.SizeAll;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
                return cp;
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (Card == null) return;
            if (e.Button == MouseButtons.Left)
            {
                dragging = true;
                dragStart = PointToScreen(e.Location);
                cardStart = Card.Location;
                Card.Card.CanAutoLayout = false;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!dragging || Card == null) return;
            Point now = PointToScreen(e.Location);
            Point target = new Point(cardStart.X + now.X - dragStart.X, cardStart.Y + now.Y - dragStart.Y);
            Card.Location = target;
            Location = new Point(target.X + 2, target.Y + 2);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            dragging = false;
            base.OnMouseUp(e);
        }

        internal void BindMenu(OverlayForm overlay)
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            ToolStripItem start = menu.Items.Add("开始记录", null, delegate { overlay.StartStatisticsSession(); });
            ToolStripItem pause = menu.Items.Add("暂停", null, delegate { overlay.SetStatisticsControl(true); });
            ToolStripItem stop = menu.Items.Add("结束", null, delegate { overlay.StopStatisticsSession(); });
            menu.Items.Add(new ToolStripSeparator());
            ToolStripItem experience = menu.Items.Add("刷新经验", null, delegate { overlay.RefreshStatisticsNow(); });
            ToolStripItem money = menu.Items.Add("刷新金币", null, delegate { overlay.RefreshStatisticsNow(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("大小 / 透明度…", null, delegate { ShowSettings(); });
            menu.Items.Add("关闭悬浮框", null, delegate { overlay.SetStatisticsWindowVisible(false); });
            menu.Opening += delegate
            {
                HudStatistics stats = overlay.SessionStats;
                start.Enabled = !stats.Enabled;
                pause.Enabled = stop.Enabled = stats.Enabled;
                pause.Text = stats.Paused ? "继续记录" : "暂停";
                experience.Enabled = money.Enabled = stats.Running;
            };
            ContextMenuStrip = menu;
            Disposed += delegate { menu.Dispose(); };
        }
        private void ShowSettings()
        {
            if (settings != null && !settings.IsDisposed)
            {
                settings.Activate();
                return;
            }
            settings = new StatsSettingsPanel(this, Card);
            settings.Show(this);
        }
    }

    // Right-click panel: one trackbar for card scale, one for opacity. Both apply live.
    internal sealed class StatsSettingsPanel : Form
    {
        private const int WS_EX_TOOLWINDOW = 0x80;
        private readonly StatsHandleWindow handle;
        private readonly StatisticsWindow card;
        private const double DefaultScale = 0.75;
        private readonly TrackBar scaleBar = new TrackBar();
        private readonly TrackBar opacityBar = new TrackBar();
        private readonly Size baseSize;

        internal StatsSettingsPanel(StatsHandleWindow handleWindow, StatisticsWindow statisticsCard)
        {
            handle = handleWindow;
            card = statisticsCard;
            baseSize = new Size(StatisticsCard.DesignWidth, Math.Max(1,
                (int)Math.Round(card.Height * StatisticsCard.DesignWidth / (double)Math.Max(1, card.Width))));

            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.FixedToolWindow;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            Text = "统计卡设置";
            ClientSize = new Size(348, 120);
            BackColor = Color.FromArgb(244, 248, 253);
            Location = new Point(handle.Right + 6, handle.Top);

            var rows = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(12, 8, 12, 8),
                ColumnCount = 4,
                RowCount = 2
            };
            rows.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 64));
            rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            rows.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 54));
            rows.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 18));
            rows.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            rows.RowStyles.Add(new RowStyle(SizeType.Percent, 50));

            int scale = (int)Math.Round(card.Width * 100.0 / (baseSize.Width * DefaultScale));
            AddSetting(rows, 0, "大小", scaleBar, 50, 200, 25, scale, ApplyScale);
            AddSetting(rows, 1, "透明度", opacityBar, 20, 100, 10,
                (int)Math.Round(card.Opacity * 100), ApplyOpacity);
            Controls.Add(rows);
        }

        private static void AddSetting(TableLayoutPanel rows, int row, string label, TrackBar slider,
            int minimum, int maximum, int tick, int initial, Action apply)
        {
            rows.Controls.Add(new Label
            {
                Text = label,
                Dock = DockStyle.Fill,
                Margin = Padding.Empty,
                TextAlign = ContentAlignment.MiddleLeft,
                UseMnemonic = false
            }, 0, row);

            slider.AccessibleName = label;
            slider.AutoSize = false;
            slider.Dock = DockStyle.Fill;
            slider.Margin = new Padding(0, 6, 8, 6);
            slider.SetRange(minimum, maximum);
            slider.TickFrequency = tick;
            slider.Value = Math.Max(minimum, Math.Min(maximum, initial));
            rows.Controls.Add(slider, 1, row);

            var number = new NumericUpDown
            {
                AccessibleName = label + "百分比",
                Minimum = minimum,
                Maximum = maximum,
                Value = slider.Value,
                Anchor = AnchorStyles.Left | AnchorStyles.Right,
                Margin = Padding.Empty,
                TextAlign = HorizontalAlignment.Right
            };
            rows.Controls.Add(number, 2, row);
            rows.Controls.Add(new Label
            {
                Text = "%",
                Dock = DockStyle.Fill,
                Margin = Padding.Empty,
                TextAlign = ContentAlignment.MiddleCenter
            }, 3, row);
            slider.ValueChanged += delegate
            {
                number.Value = slider.Value;
                apply();
            };
            number.ValueChanged += delegate { slider.Value = (int)number.Value; };
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Rectangle workArea = Screen.FromControl(handle).WorkingArea;
            int x = Right <= workArea.Right ? Left : handle.Left - Width - 6;
            Location = new Point(
                Math.Max(workArea.Left, Math.Min(x, workArea.Right - Width)),
                Math.Max(workArea.Top, Math.Min(Top, workArea.Bottom - Height)));
        }

        private void ApplyOpacity()
        {
            card.Opacity = opacityBar.Value / 100.0;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_TOOLWINDOW;
                return cp;
            }
        }

        private void ApplyScale()
        {
            double factor = scaleBar.Value / 100.0;
            Size target = new Size(
                Math.Max(80, (int)Math.Round(baseSize.Width * DefaultScale * factor)),
                Math.Max(60, (int)Math.Round(baseSize.Height * DefaultScale * factor)));
            card.Size = target;
            card.Card.CanAutoLayout = false;
            if (handle != null) handle.Location = new Point(card.Left + 2, card.Top + 2);
        }
    }
}
