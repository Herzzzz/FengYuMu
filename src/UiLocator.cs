using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace MapleOverlay
{
    // Locates a fixed-size UI template inside a captured frame. MapleStory windows can be
    // dragged anywhere, so positions are never hard-coded: the window is found by its own
    // artwork, and interior elements are then read at fixed offsets from that anchor.
    //
    // A direct full-resolution SAD search is too slow, and a coarse stride misses the match
    // entirely: the inventory title bar differs by 20-40 mean levels one pixel off the true
    // position. So the search runs on a quarter-size pyramid first (which lands within a few
    // pixels), then refines at full resolution in a small window.
    internal static class UiLocator
    {
        internal struct Match
        {
            internal Rectangle Bounds;
            internal int Score;
            internal bool Found;
        }

        internal static Match Find(Bitmap frame, Bitmap template, int threshold)
        {
            if (frame == null || template == null) return new Match();
            if (template.Width < 16 || template.Height < 8) return new Match();
            if (template.Width > frame.Width || template.Height > frame.Height) return new Match();

            Match coarse = new Match();
            int scale = 4;
            using (Bitmap smallFrame = Downscale(frame, scale))
            using (Bitmap smallTemplate = Downscale(template, scale))
            {
                if (smallTemplate.Width >= 4 && smallTemplate.Height >= 2)
                    coarse = Search(smallFrame, smallTemplate, 0, 0,
                        smallFrame.Width - smallTemplate.Width,
                        smallFrame.Height - smallTemplate.Height);
            }
            // The coarse pass only proposes an anchor; its score is meaningless at quarter
            // resolution, so only the refined full-resolution match decides Found.
            if (coarse.Bounds.Width == 0) return new Match();

            int guessX = coarse.Bounds.X * scale;
            int guessY = coarse.Bounds.Y * scale;
            Match refined = Search(frame, template,
                Math.Max(0, guessX - 8), Math.Max(0, guessY - 8),
                Math.Min(frame.Width - template.Width, guessX + 8),
                Math.Min(frame.Height - template.Height, guessY + 8));
            return refined.Score <= threshold ? refined : coarse;
        }

        // Exhaustive colour-SAD search over an inclusive rectangle of anchors.
        private static Match Search(Bitmap frame, Bitmap template, int x0, int y0, int x1, int y1)
        {
            Match result = new Match();
            if (x1 < x0 || y1 < y0) return result;
            byte[] f = Rgb(frame);
            byte[] t = Rgb(template);
            int fw = frame.Width, tw = template.Width, th = template.Height;
            int stride = tw * 3;
            int bestScore = Int32.MaxValue;
            int bestX = x0, bestY = y0;
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    int score = Sad(f, fw, x, y, t, tw, th);
                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestX = x;
                        bestY = y;
                    }
                }
            }
            int pixels = Math.Max(1, tw * th);
            result.Bounds = new Rectangle(bestX, bestY, tw, th);
            result.Score = bestScore / pixels;
            // A real hit is a near-identical patch; the threshold guards against "closest patch
            // is still a different window" when the inventory is closed.
            result.Found = result.Score <= 24;
            return result;
        }

        private static int Sad(byte[] frame, int fw, int ox, int oy, byte[] template, int tw, int th)
        {
            int total = 0;
            int rows = th;
            for (int ty = 0; ty < rows; ty++)
            {
                int fi = ((oy + ty) * fw + ox) * 3;
                int ti = ty * tw * 3;
                int end = ti + tw * 3;
                for (; ti < end; ti++, fi++)
                {
                    int diff = frame[fi] - template[ti];
                    if (diff < 0) diff = -diff;
                    total += diff;
                }
            }
            return total;
        }

        private static Bitmap Downscale(Bitmap source, int factor)
        {
            Bitmap small = new Bitmap(Math.Max(1, source.Width / factor),
                Math.Max(1, source.Height / factor), PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(small))
            {
                g.InterpolationMode = InterpolationMode.Bilinear;
                g.PixelOffsetMode = PixelOffsetMode.HighSpeed;
                g.DrawImage(source, new Rectangle(0, 0, small.Width, small.Height),
                    0, 0, source.Width, source.Height, GraphicsUnit.Pixel);
            }
            return small;
        }

        private static byte[] Rgb(Bitmap bitmap)
        {
            byte[] result = new byte[bitmap.Width * bitmap.Height * 3];
            BitmapData data = null;
            try
            {
                data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height),
                    ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                int stride = data.Stride;
                for (int y = 0; y < bitmap.Height; y++)
                {
                    IntPtr row = IntPtr.Add(data.Scan0, y * stride);
                    int offset = y * bitmap.Width * 3;
                    for (int x = 0; x < bitmap.Width; x++)
                    {
                        int b = System.Runtime.InteropServices.Marshal.ReadByte(row, x * 4);
                        int g = System.Runtime.InteropServices.Marshal.ReadByte(row, x * 4 + 1);
                        int r = System.Runtime.InteropServices.Marshal.ReadByte(row, x * 4 + 2);
                        result[offset + x * 3] = (byte)r;
                        result[offset + x * 3 + 1] = (byte)g;
                        result[offset + x * 3 + 2] = (byte)b;
                    }
                }
            }
            finally
            {
                if (data != null) bitmap.UnlockBits(data);
            }
            return result;
        }
    }
}
