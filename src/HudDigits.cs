using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace MapleOverlay
{
    // Classic World draws quantity and buff badges with a black outline and a
    // nine-row white-to-blue gradient. Only their ink and outline are invariant;
    // item graphics showing through holes in a numeral must not affect the score.
    internal static class HudDigits
    {
        private sealed class Glyph
        {
            internal int Width;
            internal List<Point> Ink=new List<Point>(), Outline=new List<Point>();
            internal Glyph(string rows)
            {
                string[] pattern=rows.Split('/');
                Width=pattern[0].Length;
                HashSet<Point> edge=new HashSet<Point>();
                for(int y=0;y<pattern.Length;y++)
                    for(int x=0;x<Width;x++)
                        if(pattern[y][x]=='#')
                        {
                            Point p=new Point(x,y); Ink.Add(p);
                            edge.Add(new Point(x-1,y)); edge.Add(new Point(x+1,y));
                            edge.Add(new Point(x,y-1)); edge.Add(new Point(x,y+1));
                        }
                edge.ExceptWith(Ink); Outline.AddRange(edge);
            }
        }

        private static readonly Glyph[] Numbers={
            new Glyph(".####./#....#/#....#/#....#/#....#/#....#/#....#/#....#/.####."),
            new Glyph("..#/###/..#/..#/..#/..#/..#/..#/..#"),
            new Glyph(".####./#....#/.....#/.....#/....#./..##../.#..../#...../######"),
            new Glyph(".####./#....#/.....#/.....#/..###./.....#/.....#/#....#/.####."),
            new Glyph("....#./...##./..#.#./.#..#./#...#./######/....#./....#./....#."),
            new Glyph("######/#...../#...../#####./.....#/.....#/.....#/#....#/.####."),
            new Glyph("..###./.#..../#...../#####./#....#/#....#/#....#/#....#/.####."),
            new Glyph("######/.....#/....#./....#./...#../...#../..#.../..#.../..#..."),
            new Glyph(".####./#....#/#....#/#....#/.####./#....#/#....#/#....#/.####."),
            new Glyph(".####./#....#/#....#/#....#/#....#/.#####/.....#/.....#/.####.")
        };
        private static readonly int[] Reds={255,255,255,255,238,221,187,170,153};
        private static readonly int[] Greens={255,255,255,255,255,238,221,204,204};

        private struct Sample
        {
            internal int X,Y,R,G,B;
        }

        // Compare against the glyph as the game scales it. Sampling only the
        // centers of native pixels loses the thin crossbar of an 8 at 0.94x.
        [ThreadStatic] private static Dictionary<int,Sample[]> samples;
        [ThreadStatic] private static int sampleScale;
        private static Sample[] Raster(int digit,double scale,int phase)
        {
            int step=(int)Math.Round(scale*128);
            if(samples==null || sampleScale!=step)
            { samples=new Dictionary<int,Sample[]>(); sampleScale=step; }
            int key=digit*16+phase;
            Sample[] cached;
            if(samples.TryGetValue(key,out cached)) return cached;
            scale=step/128.0;
            Glyph glyph=Numbers[digit];
            int[,] mask=new int[glyph.Width+2,11];
            foreach(Point p in glyph.Ink) mask[p.X+1,p.Y+1]=2;
            foreach(Point p in glyph.Outline) mask[p.X+1,p.Y+1]=1;
            List<Sample> result=new List<Sample>();
            double ox=(phase%4)*.25,oy=(phase/4)*.25;
            for(int y=(int)Math.Floor(-scale);y<=Math.Ceiling(10*scale);y++)
                for(int x=(int)Math.Floor(-scale);x<=Math.Ceiling((glyph.Width+1)*scale);x++)
                {
                    double u=(x-ox)/scale,v=(y-oy)/scale;
                    int ix=(int)Math.Floor(u),iy=(int)Math.Floor(v);
                    double weight=0,r=0,g=0,b=0;
                    for(int j=0;j<2;j++)
                        for(int i=0;i<2;i++)
                        {
                            int px=ix+i,py=iy+j;
                            if(px< -1 || py< -1 || px>glyph.Width || py>9 || mask[px+1,py+1]==0) continue;
                            double w=(1-Math.Abs(u-px))*(1-Math.Abs(v-py));
                            weight+=w;
                            if(mask[px+1,py+1]==2) { r+=w*Reds[py]; g+=w*Greens[py]; b+=w*255; }
                        }
                    if(weight>=.85) result.Add(new Sample {X=x,Y=y,R=(int)(r/weight),G=(int)(g/weight),B=(int)(b/weight)});
                }
            return samples[key]=result.ToArray();
        }

        private sealed class Patch
        {
            private byte[] pixels;
            private Rectangle area;
            internal Patch(Bitmap frame,Rectangle bounds)
            {
                area=Rectangle.Intersect(bounds,new Rectangle(Point.Empty,frame.Size));
                if(area.IsEmpty || area.Width<=0 || area.Height<=0) return;
                BitmapData data=frame.LockBits(area,ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
                try
                {
                    int pitch=area.Width*4; pixels=new byte[pitch*area.Height];
                    for(int y=0;y<area.Height;y++)
                        Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),pixels,y*pitch,pitch);
                }
                finally { frame.UnlockBits(data); }
            }

            private int Offset(int x,int y)
            { return area.Contains(x,y) ? ((y-area.Top)*area.Width+x-area.Left)*4 : -1; }

            // Bright stroke immediately beside a dark outline is a stronger
            // discriminator than brightness alone on a white quickslot tile.
            internal double Error(int digit,double x,double y,double scale)
            {
                int qx=(int)Math.Round(x*4),qy=(int)Math.Round(y*4);
                int left=qx>>2,top=qy>>2;
                Sample[] stencil=Raster(digit,scale,(qx&3)+4*(qy&3));
                int sum=0,limit=52*3*stencil.Length;
                foreach(Sample point in stencil)
                {
                    int i=Offset(left+point.X,top+point.Y);
                    if(i<0) return 255;
                    sum+=Math.Abs(pixels[i]-point.B)+Math.Abs(pixels[i+1]-point.G)+Math.Abs(pixels[i+2]-point.R);
                    if(sum>limit) return 255;
                }
                return (double)sum/(3*stencil.Length);
            }

            internal bool HasDigitInk(double x,double y,double scale,bool leading)
            {
                int hits=0;
                for(int dx=0;dx<6;dx++)
                    for(int dy=7;dy<=8;dy++)
                    {
                        int i=Offset((int)Math.Round(x+dx*scale),(int)Math.Round(y+dy*scale));
                        if(i>=0 && pixels[i]>(leading?100:220) && pixels[i]-pixels[i+2]>(leading?14:58) &&
                            pixels[i+1]-pixels[i+2]>(leading?3:16) && pixels[i+1]>(leading?72:173)) { if(leading || ++hits>=3) return true; }
                    }
                return false;
            }
        }

        private static string At(Patch patch,double x,double y,double scale,bool badge,out double quality)
        {
            string digits=""; quality=0; int advance=0;
            while(advance<31)
            {
                double left=x+advance*scale, best=255, runner=255; int winner=-1;
                for(int n=0;n<Numbers.Length;n++)
                {
                    double score=patch.Error(n,left,y,scale);
                    if(score<best) { runner=best; best=score; winner=n; }
                    else if(score<runner) runner=score;
                }
                if(winner<0 || best>(winner==1?(badge?27:23):36) || runner-best<(best<17?1.0:4.0))
                {
                    if(patch.HasDigitInk(left,y,scale,false)) return "";
                    break;
                }
                quality+=best; digits+=(char)('0'+winner);
                advance+=Numbers[winner].Width+2;
            }
            if(digits.Length>1 && digits[0]=='0') return "";
            if(digits.Length>0) quality/=digits.Length;
            return digits;
        }

        private static string Near(Patch patch,int x,int minY,int maxY,double scale,out int bestY,bool badge=false)
        {
            bestY=minY;
            string best=""; double bestScore=64;
            int radius=(int)Math.Ceiling(scale*1.5);
            for(int y=minY;y<=maxY;y++)
                for(int dx=-radius;dx<=radius;dx++)
                {
                    // Every digit has ink in its last two gradient rows.
                    if(!patch.HasDigitInk(x+dx,y,scale,true)) continue;
                    bool fractional=Math.Abs(scale-Math.Round(scale))>.025;
                    for(int phase=0;phase<(fractional?16:1);phase++)
                    {
                        double score;
                        string value=At(patch,x+dx+.25*(phase%4),y+.25*(phase/4),scale,badge,out score);
                        score+=Math.Abs(dx)*1.25;
                        if(maxY-minY<12) score+=Math.Abs(y-(minY+maxY)*0.5);
                        if(value.Length>0 && score<bestScore)
                        { best=value; bestScore=score; bestY=y; }
                    }
                }
            return best;
        }

        private static readonly Bitmap Potions=LoadPotions();
        private static Bitmap LoadPotions()
        {
            using(var stream=typeof(HudDigits).Assembly.GetManifestResourceStream("MapleOverlay.HudPotionIcons.png"))
            {
                if(stream==null) return null;
                using(Bitmap source=new Bitmap(stream)) return new Bitmap(source);
            }
        }

        private static string PotionName(Bitmap frame,int x,int y,double scale)
        {
            if(Potions==null) return "";
            string[] names={"红药","蓝药","橙药","柠檬"};
            double best=38; string name="";
            for(int kind=0;kind<names.Length;kind++)
            {
                double score=Double.MaxValue;int yellow=0;
                int jitter=kind==3?1:0;
                for(int dy=-jitter;dy<=jitter;dy++)
                    for(int dx=-jitter;dx<=jitter;dx++) {
                        int total=0;int brightYellow=0;
                        for(int v=0;v<13;v++)
                            for(int u=0;u<18;u++) {
                                int px=x+(int)Math.Round((6+u+dx)*scale);
                                int py=y+(int)Math.Round((v-10+dy)*scale);
                                if(px<0 || py<0 || px>=frame.Width || py>=frame.Height)return "";
                                Color p=frame.GetPixel(px,py), r=Potions.GetPixel(u,v+13*kind);
                                if(p.R>185 && p.G>175 && p.B<100 && Math.Abs(p.R-p.G)<65)brightYellow++;
                                total+=Math.Abs(p.R-r.R)+Math.Abs(p.G-r.G)+Math.Abs(p.B-r.B);
                            }
                        double distance=total/(18*13*3.0);
                        if(distance<score){score=distance;yellow=brightYellow;}
                    }
                // The bright yellow core persists through fractional scaling.
                if(kind==3 && yellow>=50 && score<61 && name=="")return names[kind];
                if(score<best) {best=score;name=names[kind];}
            }
            return name;
        }

        internal sealed class SlotReading
        {
            internal int Slot, Quantity;
            internal string Name;
            internal System.Drawing.Color[] Icon;
            internal string Position {get{return SlotNames[Slot];}}
        }
        private static readonly string[] SlotNames={"上1","上2","上3","上4","下1","下2","下3","下4"};
        internal static string QuickSlots(Bitmap frame,GameHud hud)
        { return FormatSlots(ReadSlots(frame,hud)); }

        internal static string FormatSlots(List<SlotReading> slots)
        {
            return String.Join(" · ",slots.ConvertAll(delegate(SlotReading item) {
                return SlotNames[item.Slot]+item.Name+" "+item.Quantity;
            }));
        }

        internal static List<SlotReading> ReadSlots(Bitmap frame,GameHud hud)
        {
            List<SlotReading> rows=new List<SlotReading>();
            if(hud.Scale==0) return rows;
            Patch patch=new Patch(frame,hud.Area(250,-147,153,81));
            for(int i=0;i<8;i++)
            {
                int y=hud.Y(-119+34*(i/4)), radius=(int)Math.Ceiling(2*hud.Scale);
                int foundY;
                string value=Near(patch,hud.X(258+35*(i%4)),y-radius,y+radius,hud.Scale,out foundY);
                int quantity;
                if(!Int32.TryParse(value,out quantity))continue;
                int cellX=hud.X(258+35*(i%4));
                rows.Add(new SlotReading
                {
                    Slot=i, Quantity=quantity, Name=PotionName(frame,cellX,foundY,hud.Scale),
                    Icon=ReadSlotIcon(frame,cellX,y,hud.Scale)
                });
            }
            return rows;
        }

        // Sample the icon above the quantity, using the slot coordinates rather than the
        // digit match, whose alignment can shift when the number changes.
        private static Color[] ReadSlotIcon(Bitmap frame,int x,int quantityTop,double scale)
        {
            Rectangle region=Rectangle.FromLTRB(
                x+(int)Math.Round(4*scale),quantityTop-(int)Math.Round(15*scale),
                x+(int)Math.Round(28*scale),quantityTop-(int)Math.Round(3*scale));
            if(region.Width<6 || region.Height<4 ||
                !new Rectangle(Point.Empty,frame.Size).Contains(region))return null;
            const int columns=8,rows=5;
            var samples=new Color[columns*rows];
            int colored=0,dark=0;
            for(int row=0;row<rows;row++)
                for(int col=0;col<columns;col++)
                {
                    Color color=frame.GetPixel(
                        region.Left+(2*col+1)*region.Width/(2*columns),
                        region.Top+(2*row+1)*region.Height/(2*rows));
                    samples[row*columns+col]=color;
                    int max=Math.Max(color.R,Math.Max(color.G,color.B));
                    int min=Math.Min(color.R,Math.Min(color.G,color.B));
                    if(max-min>=24 && min<210)colored++;
                    if(max<155)dark++;
                }
            // A plain empty quickslot can still show a number. Require visible artwork.
            return colored>=3 || dark>=4 ? samples : null;
        }

        private static int BuffTop(Bitmap frame,int left,double scale)
        {
            // The thin blue-grey top rim is shared by the buff tiles. Check the
            // horizontal edge and its contrast to the pixels just above the tile.
            // This also handles captures that include a Windows title bar.
            int best=-1; double bestError=73;
            int gap=Math.Max(1,(int)Math.Round(2*scale));
            for(int y=gap;y<Math.Min(frame.Height-1,48+12*scale);y++)
            {
                int error=0,contrast=0;
                for(int dx=6;dx<=24;dx+=3)
                {
                    int x=left+(int)Math.Round(dx*scale);
                    if(x<0 || x>=frame.Width) return -1;
                    Color rim=frame.GetPixel(x,y), above=frame.GetPixel(x,y-gap);
                    error+=Math.Abs(rim.R-154)+Math.Abs(rim.G-168)+Math.Abs(rim.B-182);
                    contrast+=Math.Abs(rim.R-above.R)+Math.Abs(rim.G-above.G)+Math.Abs(rim.B-above.B);
                }
                if(contrast<7*95) continue;
                if(error/7.0<bestError) {bestError=error/7.0;best=y;}
            }
            return best;
        }

        internal static List<BuffBadge> Buffs(Bitmap frame,GameHud hud)
        {
            List<BuffBadge> badges=new List<BuffBadge>();
            if(hud.Scale==0) return badges;
            double scale=hud.Scale;
            int left=Math.Max(0,frame.Width-(int)Math.Ceiling(390*scale));
            int bottom=Math.Min(frame.Height,(int)Math.Ceiling(39*scale)+48);
            Patch patch=new Patch(frame,new Rectangle(left,0,frame.Width-left,bottom));
            int rowRim=-1;
            for(int slot=0;slot<12;slot++)
            {
                int x=frame.Width-(int)Math.Round((35+32*slot)*scale);
                int y;
                int rim=BuffTop(frame,x,scale);
                if(rim<0) continue;
                if(rowRim<0) rowRim=rim;
                int baseline=rowRim+(int)Math.Round(20*scale);
                string value=Near(patch,x,baseline-2,baseline+2,scale,out y,true);
                if(value.Length==0) continue;
                Rectangle tile=new Rectangle(x-(int)Math.Round(scale),y-(int)Math.Round(21*scale),
                    (int)Math.Round(32*scale),(int)Math.Round(32*scale));
                if(!new Rectangle(Point.Empty,frame.Size).Contains(tile)) continue;
                Color[] signature=new Color[25];
                for(int j=0;j<25;j++)
                    signature[j]=frame.GetPixel(tile.Left+tile.Width*(2+j%5*6)/32,
                        tile.Top+tile.Height*(2+j/5*4)/32);
                badges.Add(new BuffBadge {Slot=slot+1,Value=value,Bounds=tile,Icon=signature});
            }
            return badges;
        }
    }
}
