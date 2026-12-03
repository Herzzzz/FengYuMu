using System;
using System.Drawing;

namespace MapleOverlay
{
    // Reads the movable inventory window and the fixed HUD extras.
    //
    // Window position is never hard-coded: the title bar is located by template match, and
    // the mesos strip is then taken at a fixed offset from that anchor. The quick-slot strip
    // and the buff row are fixed HUD elements, so they are taken relative to the frame edge.
    internal sealed class InventoryLayout
    {
        internal Rectangle Window;
        internal Rectangle MesosStrip;
        internal Rectangle QuickSlotStrip;
        internal Rectangle BuffStrip;
        internal bool WindowFound;

        // Offsets are measured against the 1922x1112 capture the template came from.
        internal const int MesosOffsetY = 265;
        internal const int MesosHeight = 24;
    }

    internal static class InventoryReader
    {
        private static Bitmap titleBar;

        internal static void Reset(string baseDir)
        {
            if (titleBar != null) { titleBar.Dispose(); titleBar = null; }
            if (baseDir != null) titleBar = UiNumberReader.LoadTemplate(baseDir, "inventory-titlebar.png");
        }

        internal static InventoryLayout Locate(Bitmap frame)
        {
            InventoryLayout layout = new InventoryLayout();
            if (frame == null || titleBar == null) return layout;

            // Scale the template when the frame is not the reference size, so the same asset
            // serves every client resolution instead of requiring a second capture set.
            float sx = frame.Width / 1922f;
            float sy = frame.Height / 1112f;
            using (Bitmap scaled = Scale(titleBar, sx, sy))
            {
                UiLocator.Match match = UiLocator.Find(frame, scaled, 24);
                if (!match.Found) return layout;
                layout.WindowFound = true;
                layout.Window = new Rectangle(match.Bounds.X,
                    match.Bounds.Y - (int)Math.Round(6 * sy),
                    match.Bounds.Width, (int)Math.Round(310 * sy));
                layout.MesosStrip = new Rectangle(
                    layout.Window.X + (int)Math.Round(5 * sx),
                    layout.Window.Y + (int)Math.Round(InventoryLayout.MesosOffsetY * sy),
                    (int)Math.Round(210 * sx),
                    Math.Max(8, (int)Math.Round(InventoryLayout.MesosHeight * sy)));
            }

            // Fixed HUD strips: quick slots sit at the bottom-right, buffs along the top-right.
            layout.QuickSlotStrip = new Rectangle(
                (int)Math.Round(frame.Width * 0.684f),
                (int)Math.Round(frame.Height * 0.815f),
                (int)Math.Round(frame.Width * 0.145f),
                (int)Math.Round(frame.Height * 0.157f));
            layout.BuffStrip = new Rectangle(
                (int)Math.Round(frame.Width * 0.965f),
                (int)Math.Round(frame.Height * 0.030f),
                (int)Math.Round(frame.Width * 0.032f),
                (int)Math.Round(frame.Height * 0.045f));
            return layout;
        }

        private static Bitmap Scale(Bitmap source, float sx, float sy)
        {
            int w = Math.Max(4, (int)Math.Round(source.Width * sx));
            int h = Math.Max(2, (int)Math.Round(source.Height * sy));
            Bitmap result = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
            using (Graphics g = Graphics.FromImage(result))
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.Bilinear;
                g.DrawImage(source, new Rectangle(0, 0, w, h));
            }
            return result;
        }

        // Cheap presence check for the buff row: the icons are saturated artwork against the
        // mostly dark top edge. Returns the fraction of colourful pixels.
        internal static float BuffPresence(Bitmap frame, Rectangle strip)
        {
            if (frame == null) return 0f;
            Rectangle area = Rectangle.Intersect(strip, new Rectangle(0, 0, frame.Width, frame.Height));
            if (area.Width < 4 || area.Height < 4) return 0f;
            System.Drawing.Imaging.BitmapData data = null;
            try
            {
                data = frame.LockBits(area, System.Drawing.Imaging.ImageLockMode.ReadOnly,
                    System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                int total = 0, colourful = 0;
                for (int y = 0; y < area.Height; y++)
                {
                    IntPtr row = IntPtr.Add(data.Scan0, y * data.Stride);
                    for (int x = 0; x < area.Width; x++)
                    {
                        int b = System.Runtime.InteropServices.Marshal.ReadByte(row, x * 4);
                        int g = System.Runtime.InteropServices.Marshal.ReadByte(row, x * 4 + 1);
                        int r = System.Runtime.InteropServices.Marshal.ReadByte(row, x * 4 + 2);
                        int max = Math.Max(r, Math.Max(g, b));
                        int min = Math.Min(r, Math.Min(g, b));
                        total++;
                        if (max >= 90 && max - min >= 50) colourful++;
                    }
                }
                return total == 0 ? 0f : colourful / (float)total;
            }
            finally
            {
                if (data != null) frame.UnlockBits(data);
            }
        }
    }
}
