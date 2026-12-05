using System.Drawing;
using System.Windows.Forms;

namespace MapleOverlay
{
    // The overlay form is a TransparencyKey window, so child controls cannot carry an alpha
    // fill (anything not exactly the key colour paints solid). StatisticsCard therefore lives
    // in its own borderless layered form whose whole-window Opacity supplies the requested
    // ~60% transparency while the card keeps drawing its normal opaque colours.
    internal sealed class StatisticsWindow : Form
    {
        internal readonly StatisticsCard Card = new StatisticsCard();
        private const int WS_EX_TRANSPARENT = 0x20;
        private const int WS_EX_TOOLWINDOW = 0x80;
        private const int WS_EX_NOACTIVATE = 0x08000000;

        // The card deliberately ignores the mouse: hover and clicks must reach the game
        // underneath. Only StatsHandleWindow (a separate 14x14 form) is interactive.
        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
                return cp;
            }
        }
        internal StatisticsWindow()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.Black;
            Opacity = 0.6;
            Card.Dock = DockStyle.Fill;
            Controls.Add(Card);
        }
    }
}
