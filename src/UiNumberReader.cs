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

        internal static string ParseAmount(string text)
        {
            string value=(text ?? "").Trim().Replace('，', ',');
            // Preserve the complete field, including a zero balance. A partial or
            // malformed thousands group must not silently become a different sum.
            if (!System.Text.RegularExpressions.Regex.IsMatch(value,@"^(?:0|[1-9][0-9]{0,17}|[1-9][0-9]{0,2}(?:,[0-9]{3}){1,5})$")) return "";
            return value.Replace(",","");
        }

        // A single good read is enough to accept a balance (the caller used to require two
        // identical frames, which an opened-and-closed bag never provided). Rejecting the
        // obviously short reads is enough guard against a partially recognised strip.
        internal static bool IsPlausibleAmount(string value)
        {
            if (String.IsNullOrEmpty(value)) return false;
            if (value.Length < 4 || value.Length > 18) return false;
            foreach (char c in value)
                if (c < '0' || c > '9') return false;
            return true;
        }

        internal static Bitmap MoneyField(Bitmap frame, Rectangle strip)
        {
            if (strip.Width<70 || strip.Height<12) return null;
            // The strip handed in is already aligned to the bag's mesos footer (the caller
            // locates it from the title bar template). Older code demanded a white background
            // row here, but the current client draws that footer on grey, so searching for
            // white rejected every real frame. Crop the strip as-is instead.
            Rectangle field=new Rectangle(strip.X,strip.Y,
                Math.Max(1,strip.Width),Math.Max(1,strip.Height));
            if (!new Rectangle(Point.Empty,frame.Size).Contains(field)) return null;
            return frame.Clone(field, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        }

        private static bool PaperRow(Bitmap frame,Rectangle field,int y)
        {
            int white=0,total=0;
            for(int x=field.Left;x<field.Right;x+=2)
            {
                Color c=frame.GetPixel(x,y); total++;
                if(Math.Min(c.R,Math.Min(c.G,c.B))>=245) white++;
            }
            return white>=total*.52;
        }

        // Native black game font on the white currency field. Each dictionary key
        // covers an entire glyph. Other fonts and fractional scales use the OCR path.
        internal static readonly string[] MoneyGlyphs={
            ".###./#...#/#...#/#...#/#...#/#...#/#...#/.###.",
            ".#./##./.#./.#./.#./.#./.#./###",
            ".###./#...#/....#/...#./..#../.#.../#..../#####",
            ".###./#...#/....#/..##./....#/....#/#...#/.###.",
            "...#./..##./.#.#./#..#./#####/...#./...#./...#.",
            "#####/#..../#..../####./....#/....#/#...#/.###.",
            "..##./.#.../#..../####./#...#/#...#/#...#/.###.",
            "#####/....#/...#./...#./..#../..#../.#.../.#...",
            ".###./#...#/#...#/.###./#...#/#...#/#...#/.###.",
            ".###./#...#/#...#/#...#/.####/....#/...#./.##..",
            ".#/.#/.#/#."
        };

        internal static string ReadNativeAmount(Bitmap field)
        {
            bool[,] ink=new bool[field.Width,field.Height];
            bool[] occupied=new bool[field.Width]; int paper=0;
            byte[,] gray=new byte[field.Width,field.Height];
            for(int x=0;x<field.Width;x++)
                for(int y=0;y<field.Height;y++)
                {
                    Color c=field.GetPixel(x,y);
                    if(Math.Min(c.R,Math.Min(c.G,c.B))>225) paper++;
                    gray[x,y]=Math.Max(c.R,Math.Max(c.G,c.B));
                    if(gray[x,y]<151) { ink[x,y]=true; occupied[x]=true; }
                }
            if(paper<field.Width*field.Height*.68) return "";
            string result="";
            for(int x=0;x<field.Width;x++)
            {
                if(!occupied[x]) continue;
                int start=x,top=field.Height,bottom=-1;
                while(x<field.Width && occupied[x])
                {
                    for(int y=0;y<field.Height;y++) if(ink[x,y]) {top=Math.Min(top,y);bottom=Math.Max(bottom,y);}
                    x++;
                }
                var shape=new System.Text.StringBuilder();
                for(int y=top;y<=bottom;y++)
                {
                    if(y>top) shape.Append('/');
                    for(int j=start;j<x;j++) shape.Append(ink[j,y]?'#':'.');
                }
                int digit=Array.IndexOf(MoneyGlyphs,shape.ToString());
                if(digit<0) digit=ScaledMoneyGlyph(gray,start,top,x-start,bottom-top+1,field.Width/141.0);
                if(digit<0) return "";
                result+=digit==10 ? ',' : (char)('0'+digit);
            }
            return ParseAmount(result);
        }

        private static int ScaledMoneyGlyph(byte[,] field,int left,int top,int width,int height,double scale)
        {
            return MatchGlyph(field,left,top,width,height,scale,MoneyGlyphs);
        }

        internal static int MatchGlyph(byte[,] field,int left,int top,int width,int height,double scale,string[] patterns)
        {
            int winner=-1; double best=255,second=255;
            for(int n=0;n<patterns.Length;n++)
            {
                string[] rows=patterns[n].Split('/');
                if(Math.Abs(width-rows[0].Length*scale)>1.7 || Math.Abs(height-rows.Length*scale)>2) continue;
                double cx=left+(width-1)*.5,cy=top+(height-1)*.5;
                double match=255;
                for(int sy=-3;sy<=3;sy++)
                    for(int sx=-3;sx<=3;sx++)
                    {
                        double sum=0; int count=0;
                        for(int y=Math.Max(0,top-1);y<Math.Min(field.GetLength(1),top+height+1);y++)
                            for(int x=Math.Max(0,left-1);x<Math.Min(field.GetLength(0),left+width+1);x++)
                            {
                                double u=(x-cx-sx*.25)/scale+(rows[0].Length-1)*.5;
                                double v=(y-cy-sy*.25)/scale+(rows.Length-1)*.5;
                                int ix=(int)Math.Floor(u),iy=(int)Math.Floor(v);
                                double ink=0;
                                for(int j=iy;j<=iy+1;j++)
                                    for(int i=ix;i<=ix+1;i++)
                                        if(j>=0 && i>=0 && j<rows.Length && i<rows[j].Length && rows[j][i]=='#')
                                            ink+=(1-Math.Abs(u-i))*(1-Math.Abs(v-j));
                                sum+=Math.Abs(field[x,y]-255*(1-ink)); count++;
                            }
                        match=Math.Min(match,sum/count);
                    }
                if(match<best) {second=best;best=match;winner=n;}
                else second=Math.Min(second,match);
            }
            return best<36 && second-best>4 ? winner : -1;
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
