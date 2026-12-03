using System;
using System.Drawing;
using System.Drawing.Imaging;

namespace MapleOverlay
{
    // The bars are fixed-size UI artwork, not stretched with the client. These rectangles are
    // calibrated against a 2560x1440 client and expressed as pixels of the captured frame's
    // long edge so the same code can be re-calibrated per client size without touching logic.
    internal struct GameStatusSnapshot
    {
        internal float HpFill;
        internal float MpFill;
        internal float ExpFill;
        internal bool HpValid;
        internal bool MpValid;
        internal bool ExpValid;
        internal bool Any { get { return HpValid || MpValid || ExpValid; } }
    }

    internal static class GameStatusReader
    {
        private const float ReferenceWidth = 2560f;
        private const float ReferenceHeight = 1440f;

        // Measured from the 2560x1440 reference capture. The bars sit at y≈1408 in the bottom
        // status band and use bright fills, not the dark red/blue of the frame border.
        private static readonly Rectangle ReferenceHp = new Rectangle(940, 1406, 200, 8);
        private static readonly Rectangle ReferenceMp = new Rectangle(1145, 1406, 197, 8);
        private static readonly Rectangle ReferenceExp = new Rectangle(1355, 1406, 220, 10);

        internal static GameStatusSnapshot Read(Bitmap frame)
        {
            GameStatusSnapshot snapshot = new GameStatusSnapshot();
            if (frame == null || frame.Width < 200 || frame.Height < 200) return snapshot;
            float sx = frame.Width / ReferenceWidth;
            float sy = frame.Height / ReferenceHeight;
            snapshot.HpFill = Measure(frame, Scale(ReferenceHp, sx, sy), ColorKind.Red, out snapshot.HpValid);
            snapshot.MpFill = Measure(frame, Scale(ReferenceMp, sx, sy), ColorKind.Blue, out snapshot.MpValid);
            snapshot.ExpFill = Measure(frame, Scale(ReferenceExp, sx, sy), ColorKind.Exp, out snapshot.ExpValid);
            return snapshot;
        }

        private static Rectangle Scale(Rectangle reference, float sx, float sy)
        {
            return new Rectangle(
                (int)Math.Round(reference.X * sx),
                (int)Math.Round(reference.Y * sy),
                Math.Max(1, (int)Math.Round(reference.Width * sx)),
                Math.Max(1, (int)Math.Round(reference.Height * sy)));
        }

        private enum ColorKind { Red, Blue, Exp }

        // Counts the bar's own colour along the horizontal middle rows. A bar that reads below
        // the saturation floor is reported invalid instead of as a confident zero, because a
        // dark frame (loading, minimised) otherwise looks like an empty health bar.
        private static float Measure(Bitmap frame, Rectangle area, ColorKind kind, out bool valid)
        {
            valid = false;
            if (area.Width < 4 || area.Height < 2) return 0f;
            if (area.Right > frame.Width || area.Bottom > frame.Height) area = Rectangle.Intersect(area,
                new Rectangle(0, 0, frame.Width, frame.Height));
            if (area.Width < 4 || area.Height < 2) return 0f;

            BitmapData data = null;
            try
            {
                data = frame.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                int stride = data.Stride;
                int rowStart = area.Height / 2 - 1;
                int rowEnd = area.Height / 2 + 1;
                int filled = 0;
                int sampled = 0;
                for (int y = rowStart; y <= rowEnd; y++)
                {
                    if (y < 0 || y >= area.Height) continue;
                    IntPtr row = IntPtr.Add(data.Scan0, y * stride);
                    for (int x = 0; x < area.Width; x++)
                    {
                        // BGRA byte order in a 32bpp ARGB bitmap on little-endian Windows.
                        int b = System.Runtime.InteropServices.Marshal.ReadByte(row, x * 4);
                        int g = System.Runtime.InteropServices.Marshal.ReadByte(row, x * 4 + 1);
                        int r = System.Runtime.InteropServices.Marshal.ReadByte(row, x * 4 + 2);
                        sampled++;
                        if (Matches(kind, r, g, b)) filled++;
                    }
                }
                if (sampled < 20) return 0f;
                float ratio = filled / (float)sampled;
                // A real bar always shows at least a sliver of colour; all-background means the
                // rectangle no longer covers the bar (wrong UI scale) and must not be trusted.
                valid = ratio >= 0.05f;
                return ratio;
            }
            finally
            {
                if (data != null) frame.UnlockBits(data);
            }
        }

        private static bool Matches(ColorKind kind, int r, int g, int b)
        {
            switch (kind)
            {
                case ColorKind.Red:
                    return r >= 200 && g <= 150 && b <= 150;
                case ColorKind.Blue:
                    return b >= 200 && r <= 145 && g >= 110 && g <= 250;
                default:
                    return g >= 170 && r >= 130 && b <= 130;
            }
        }
    }
}
