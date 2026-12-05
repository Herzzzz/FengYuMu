using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace MapleOverlay
{
    // Locate two pieces of footer artwork independently of the title, its position and the HUD.
    internal sealed class MesosFooterReader
    {
        internal sealed class Reading
        {
            internal bool Found;
            internal string Balance = "";
            internal Point Center;
            internal double ExactX,ExactY;
            internal double Scale;
        }

        private sealed class Pixels
        {
            internal readonly int Width, Height, Stride;
            internal readonly byte[] Data;
            internal Pixels(Bitmap frame)
            {
                Width = frame.Width; Height = frame.Height;
                BitmapData bits = frame.LockBits(new Rectangle(0, 0, Width, Height),
                    ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                try
                {
                    Stride = Width * 4; Data = new byte[Stride * Height];
                    if (bits.Stride == Stride) Marshal.Copy(bits.Scan0, Data, 0, Data.Length);
                    else for (int y = 0; y < Height; y++)
                        Marshal.Copy(IntPtr.Add(bits.Scan0, y * bits.Stride), Data, y * Stride, Stride);
                }
                finally { frame.UnlockBits(bits); }
            }
            internal bool Gold(int p)
            {
                return Data[p+2]-Data[p]>35 && Data[p+1]-Data[p]>25 && Data[p+2]>=Data[p+1]-4;
            }
            internal int Gray(int x, int y)
            {
                int p = y * Stride + x * 4;
                return (Data[p] + 2 * Data[p+1] + Data[p+2]) >> 2;
            }
            internal double Sample(double x, double y)
            {
                int ix=(int)x, iy=(int)y;
                double fx=x-ix, fy=y-iy;
                return (1-fy)*((1-fx)*Gray(ix,iy)+fx*Gray(ix+1,iy))+
                    fy*((1-fx)*Gray(ix,iy+1)+fx*Gray(ix+1,iy+1));
            }
        }

        private sealed class Patch
        {
            private readonly double[] values;
            private readonly int width, height, dx, dy;
            private readonly double norm;
            internal Patch(Bitmap tile, Rectangle source, int xOffset, int yOffset)
            {
                width=source.Width; height=source.Height; dx=xOffset; dy=yOffset;
                values=new double[width*height]; double sum=0;
                for(int i=0;i<values.Length;i++)
                {
                    Color c=tile.GetPixel(source.X+i%width,source.Y+i/width);
                    values[i]=(c.R+2*c.G+c.B)/4.0; sum+=values[i];
                }
                for(int i=0;i<values.Length;i++){values[i]-=sum/values.Length;norm+=values[i]*values[i];}
            }
            internal double Match(Pixels p,double cx,double cy,double scale)
            {
                double sum=0,squares=0,product=0;
                for(int y=0,i=0;y<height;y++)
                    for(int x=0;x<width;x++,i++)
                    {
                        double v=p.Sample(cx+(dx+x)*scale,cy+(dy+y)*scale);
                        sum+=v;squares+=v*v;product+=values[i]*v;
                    }
                double variance=squares-sum*sum/values.Length;
                return variance>values.Length*12 ? product/Math.Sqrt(variance*norm) : 0;
            }
        }

        private static readonly Patch coin, label;
        static MesosFooterReader()
        {
            using(Stream s=typeof(MesosFooterReader).Assembly.GetManifestResourceStream("MapleOverlay.MesosFooter.png"))
            using(Bitmap bmp=new Bitmap(s))
            {
                coin=new Patch(bmp,new Rectangle(0,0,15,15),-7,-6);
                label=new Patch(bmp,new Rectangle(16,0,30,8),156,-3);
            }
        }

        private Reading previous;
        internal Reading Read(Bitmap frame,double hudScale)
        {
            var p=new Pixels(frame);
            if(previous!=null)
            {
                var cached=TryAt(p,previous.ExactX,previous.ExactY,previous.Scale);
                if(cached!=null && cached.Balance.Length>0)return cached;
            }
            var scales=new List<double>();
            foreach(double s in new[]{1.0,hudScale,frame.Width/1920.0,.75,1.25,1.5,2.0,.8,1.125,1.75,2.5,3.0})
            {
                if(s<.6 || s>4 || scales.Exists(delegate(double v){return Math.Abs(v-s)<.002;}))continue;
                scales.Add(s);
            }
            Reading located=null;
            for(int y=5;y<p.Height-5;y+=2)
            {
                int end=(y+1)*p.Stride, i=y*p.Stride;
                while(i<end)
                {
                    if(!p.Gold(i)){i+=4;continue;}
                    int begin=i;
                    do {i+=4;} while(i<end && p.Gold(i));
                    int length=(i-begin)/4;
                    if(length<5 || length>44)continue;
                    int mid=((begin-y*p.Stride)/4)+(length/2);
                    foreach(double scale in scales)
                    {
                        if(length<8*scale-1 || length>11*scale+1)continue;
                        // A flat black rim immediately above and below the gold centre.
                        if(mid<9*scale || mid+(187*scale)+2>=p.Width || y<10*scale || y+10*scale+2>=p.Height)continue;
                        int rim=(int)Math.Round(6*scale);
                        if(p.Gold((y-rim)*p.Stride+mid*4) && p.Gold((y+rim)*p.Stride+mid*4))continue;
                        // The amount field has parallel dark edges, 15 source pixels apart.
                        int fx=mid+(int)Math.Round(42*scale);
                        if(p.Gray(fx,y)-Math.Min(p.Gray(fx,y-(int)Math.Round(7*scale)),p.Gray(fx,y+(int)Math.Round(8*scale)))<13 &&
                           p.Gray(fx,y)-Math.Min(p.Gray(fx,y-(int)Math.Round(6*scale)),p.Gray(fx,y+(int)Math.Round(7*scale)))<13 &&
                           p.Gray(fx,y)-Math.Min(p.Gray(fx,y-(int)Math.Round(8*scale)),p.Gray(fx,y+(int)Math.Round(9*scale)))<13)continue;
                        for(int oy=-1;oy<=1;oy++)
                            for(int ox=-1;ox<=1;ox++)
                            {
                                var hit=TryAt(p,mid+ox,y+oy,scale);
                                if(hit==null)continue;
                                located=hit;
                                if(hit.Balance.Length>0){previous=hit;return hit;}
                            }
                    }
                }
            }
            previous=located;
            return located ?? new Reading();
        }

        private static Reading TryAt(Pixels p,double x,double y,double scale)
        {
            if(x-8*scale<0 || y-8*scale<0 || x+187*scale+2>=p.Width || y+10*scale+2>=p.Height)return null;
            double rough=label.Match(p,x,y,scale);
            if(rough<.42 || coin.Match(p,x,y,scale)<.50)return null;
            double best=0, bx=x,by=y;
            foreach(double dy in shifts)foreach(double dx in shifts)
            {
                double labelScore=label.Match(p,x+dx,y+dy,scale);
                if(labelScore<(scale<.95?.54:.67))continue;
                double coinScore=coin.Match(p,x+dx,y+dy,scale);
                if(coinScore<(scale<.95?.60:.64))continue;
                double score=labelScore+.5*coinScore;
                if(score>best){bx=x+dx;by=y+dy;best=score;}
            }
            if(best==0)return null;
            return new Reading { Found=true, Center=new Point((int)Math.Round(bx),(int)Math.Round(by)),
                ExactX=bx,ExactY=by,Scale=scale,Balance=Decode(p,bx,by,scale) };
        }
        private static readonly double[] shifts={0,-.40,.40};

        // Every digit occupies a six-pixel cell, including a narrow 1. Read from the right
        // edge so a grouping comma, a blank leading cell and an unreadable glyph are distinct.
        private static string Decode(Pixels p,double cx,double cy,double s)
        {
            int right=149, digits=0; bool expectComma=false;
            var result=new StringBuilder();
            while(right>=15 && digits<19)
            {
                bool comma=expectComma;
                int width=comma?2:5;
                int left=right-width+1;
                // The comma has two spare pixels to its right in its four-pixel cell.
                if(comma)left--;
                double[,] cell=new double[width,10];
                double peak=0;
                for(int y=0;y<10;y++)
                    for(int x=0;x<width;x++)
                    {
                        double gx=cx+(left+x)*s,gy=cy+(y-3)*s;
                        double v=p.Sample(gx,gy),bg=v;
                        for(int j=-2;j<=2;j+=2)
                            for(int i=-2;i<=2;i+=2)bg=Math.Max(bg,p.Sample(gx+i*s,gy+j*s));
                        cell[x,y]=bg-v;peak=Math.Max(peak,bg-v);
                    }
                if(peak<(s<1?20:35))
                {
                    if(digits==0 || !ClearLeft(p,cx,cy,s,right))return "";
                    break;
                }
                int winner=-1;double best=-1,second=-1;
                for(int n=comma?10:0;n<=(comma?10:9);n++)
                {
                    string[] rows=UiNumberReader.MoneyGlyphs[n].Split('/');
                    int x0=width==5 && n==1?1:0, y0=comma?6:0;
                    double on=0,off=0,sq=0;int ink=0,count=width*10;
                    for(int y=0;y<10;y++)for(int x=0;x<width;x++)
                    {
                        double v=cell[x,y];sq+=v*v;
                        if(y>=y0 && y-y0<rows.Length && x>=x0 && x-x0<rows[0].Length && rows[y-y0][x-x0]=='#')
                        {on+=v;ink++;}else off+=v;
                    }
                    double sum=on+off,variance=sq-sum*sum/count;
                    double score=variance<=0?0:(on-sum*ink/count)/Math.Sqrt(variance*ink*(1.0-ink/(double)count));
                    if(s<1.01 && (s<.99 || Math.Abs(cx-Math.Round(cx))>.05 || Math.Abs(cy-Math.Round(cy))>.05))
                        score=ForwardScore(p,cx,cy,s,left,width,rows,x0,y0);
                    if(score>best){second=best;best=score;winner=n;}else second=Math.Max(second,score);
                }
                if(best<(s<1?.68:.70) || best-second<.048)return "";
                if(comma){result.Insert(0,',');right-=4;}
                else {result.Insert(0,(char)('0'+winner));digits++;right-=6;}
                expectComma=!comma && digits%3==0;
            }
            return UiNumberReader.ParseAmount(result.ToString());
        }
        private static double ForwardScore(Pixels p,double cx,double cy,double s,int left,int width,string[] rows,int x0,int y0)
        {
            double xx=0,yy=0,xy=0,sx=0,sy=0; int count=0;
            int l=(int)Math.Ceiling(cx+(left-.48)*s),r=(int)Math.Floor(cx+(left+width-.52)*s);
            for(int iy=(int)Math.Ceiling(cy-3.6*s);iy<=cy+6.55*s;iy++)
                for(int ix=l;ix<=r;ix++)
                {
                    double u=(ix-cx)/s-left-x0, v=(iy-cy)/s+3-y0;
                    double ink=0;
                    for(int y=(int)Math.Floor(v)-1;y<=v+1.5;y++)
                        for(int x=(int)Math.Floor(u)-1;x<=u+1.5;x++)
                            if(y>=0 && y<rows.Length && x>=0 && x<rows[0].Length && rows[y][x]=='#')
                                ink+=Math.Max(0,1-Math.Abs(x-u)*s)*Math.Max(0,1-Math.Abs(y-v)*s);
                    double bg=(p.Sample(ix,cy-5*s)+p.Sample(ix,cy+7*s))*.5;
                    double observed=bg-p.Gray(ix,iy);
                    sx+=ink;sy+=observed;xx+=ink*ink;yy+=observed*observed;xy+=ink*observed;count++;
                }
            double variance=(xx-sx*sx/count)*(yy-sy*sy/count);
            return variance>0?(xy-sx*sy/count)/Math.Sqrt(variance):0;
        }
        private static bool ClearLeft(Pixels p,double cx,double cy,double s,int right)
        {
            for(int x=12;x<=right;x++)
            {
                double gx=cx+x*s, bg=Math.Max(p.Sample(gx,cy-5*s),p.Sample(gx,cy+7*s));
                int ink=0;
                for(int y=-3;y<=4;y++)if(bg-p.Sample(gx,cy+y*s)>60)ink++;
                if(ink>=3)return false;
            }
            return true;
        }
    }
}
