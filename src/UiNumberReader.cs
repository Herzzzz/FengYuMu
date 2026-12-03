using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;

namespace MapleOverlay
{
    // Reads the numbers that live inside movable in-game windows. The window is located by its
    // own title bar artwork (UiLocator), never by a fixed coordinate, then the number strip is
    // cut and enlarged for the OCR helper: the in-game digits are ~10x11 pixels and neither
    // Paddle nor Windows OCR reads them at native size.
    internal static class UiNumberReader
    {
        internal const float DigitScale = 8f;

        internal static Bitmap LoadTemplate(string baseDir, string name)
        {
            try
            {
                string path = Path.Combine(Path.Combine(baseDir, "assets"), name);
                if (!File.Exists(path)) return null;
                using (Image image = Image.FromFile(path)) return new Bitmap(image);
            }
            catch { return null; }
        }

        // Cut a strip out of the frame and enlarge it so the OCR model sees digits big enough
        // to recognise. Returns null when the strip falls outside the frame.
        internal static Bitmap CropForOcr(Bitmap frame, Rectangle area, float scale)
        {
            if (frame == null) return null;
            area = Rectangle.Intersect(area, new Rectangle(0, 0, frame.Width, frame.Height));
            if (area.Width < 4 || area.Height < 4) return null;
            int w = Math.Max(1, (int)Math.Round(area.Width * scale));
            int h = Math.Max(1, (int)Math.Round(area.Height * scale));
            Bitmap result = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
            using (Graphics g = Graphics.FromImage(result))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(frame, new Rectangle(0, 0, w, h), area,
                    GraphicsUnit.Pixel);
            }
            return result;
        }
    }
}
