using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace MapleOverlay
{
    internal struct GameStatusSnapshot
    {
        internal float HpFill, MpFill, ExpFill;
        internal bool HpValid, MpValid, ExpValid;
        internal bool Any { get { return HpValid || MpValid || ExpValid; } }
    }

    // The HUD scales independently of the capture resolution. The adjacent Cash Shop,
    // Menu and Short Cut buttons give three regularly spaced anchors even at zero HP.
    internal struct GameHud
    {
        internal double Scale, CenterX;
        internal int Bottom;
        internal int X(double offset) { return (int)Math.Round(CenterX + offset * Scale); }
        internal int Y(double offset) { return Bottom + (int)Math.Round(offset * Scale); }
        internal Rectangle Area(double x, double y, double w, double h)
        {
            return Rectangle.FromLTRB(X(x), Y(y), X(x+w), Y(y+h));
        }

        // Single source of truth for UI scale. The classic HUD is authored at 1922 wide; when
        // the bottom bar cannot be recognised, width is the only reliable fallback. Everything
        // that maps authored pixel offsets onto a live frame should come through here.
        // When the bottom-bar detector misses (map changes alter the surrounding artwork),
        // fall back to a synthetic HUD so experience/digits still get a chance to read. The
        // classic HUD is bottom-centred, so centre-x and the frame bottom are safe anchors.
        internal static GameHud Fallback(Bitmap frame)
        {
            if(frame==null || frame.Width<320) return new GameHud();
            return new GameHud {
                Scale = FrameScale(frame),
                CenterX = frame.Width*0.5,
                // The classic bar bottom rim sits a few pixels above the frame edge. Using
                // frame.Height directly shifted every Area() box downward, which broke the
                // experience strip whenever the fallback path was active.
                Bottom = frame.Height-(int)Math.Round(7*FrameScale(frame))
            };
        }
        internal static double FrameScale(Bitmap frame)
        {
            return frame!=null && frame.Width>0 ? frame.Width/1922.0 : 1.0;
        }

        internal static GameHud Find(Bitmap frame)
        {
            if (frame == null || frame.Width < 320 || frame.Height < 32) return new GameHud();
            Rectangle band = new Rectangle(0,frame.Height-32,frame.Width,32);
            BitmapData bits = frame.LockBits(band,ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
            try
            {
                byte[] row = new byte[band.Width*4];
                List<Rectangle> runs = new List<Rectangle>();
                for (int y=31;y>=0;y--)
                {
                    Marshal.Copy(IntPtr.Add(bits.Scan0,y*bits.Stride),row,0,row.Length);
                    runs.Clear();
                    int start=0, previous=0;
                    for (int x=0;x<=band.Width;x++)
                    {
                        int category=0;
                        if (x<band.Width)
                        {
                            int b=row[4*x],g=row[4*x+1],r=row[4*x+2];
                            if (r>135 && g<38 && b>18 && b<105) category=1;
                            if (r<42 && g>65 && g<165 && b>135) category=2;
                        }
                        if (category==previous) continue;
                        if (previous!=0 && x-start>=30) runs.Add(new Rectangle(start,previous,x-start,1));
                        start=x; previous=category;
                    }
                    for(int i=2;i<runs.Count;i++)
                    {
                        Rectangle a=runs[i-2], b=runs[i-1], c=runs[i];
                        if (a.Y!=1 || b.Y!=2 || c.Y!=2) continue;
                        double ac=a.X+(a.Width-1)*0.5, bc=b.X+(b.Width-1)*0.5, cc=c.X+(c.Width-1)*0.5;
                        double pitch=(cc-ac)/2, scale=pitch/74;
                        if(scale<0.55 || scale>4 || Math.Abs(bc-ac-pitch)>2*scale ||
                            Math.Abs(a.Width-c.Width)>5*scale || a.Width<pitch*.82 || a.Width>pitch) continue;
                        double center=ac-210.0*scale;
                        // On the centered classic HUD the much longer baseline reduces
                        // the effect of one-pixel rounding at fractional UI scales.
                        if(Math.Abs(center-frame.Width*.5)<3*scale)
                        { center=frame.Width*.5; scale=(ac-center)/210.0; }
                        return new GameHud { Scale=scale,CenterX=center,
                            Bottom=band.Top+y+(int)Math.Round(3*scale) };
                    }
                }
                return new GameHud();
            }
            finally { frame.UnlockBits(bits); }
        }
    }

    internal static class GameStatusReader
    {
        internal static GameStatusSnapshot Read(Bitmap frame)
        { return MeasureHud(frame,GameHud.Find(frame)); }

        internal static GameStatusSnapshot MeasureHud(Bitmap frame,GameHud hud)
        {
            GameStatusSnapshot result=new GameStatusSnapshot();
            if (hud.Scale==0) return result;
            result.HpFill=Bar(frame,hud,-180,105,0,out result.HpValid);
            result.MpFill=Bar(frame,hud,-72,105,1,out result.MpValid);
            result.ExpFill=Bar(frame,hud,41,114,2,out result.ExpValid);
            return result;
        }

        private static bool HasBarBorder(Bitmap frame,GameHud hud,int left,int right)
        {
            // The upper rim stays light even at zero. A grey panel covering a bar
            // should invalidate the reading, rather than reporting a confident 0%.
            int gap=Math.Max(2,(int)Math.Round(2.5*hud.Scale));
            for(int y=hud.Y(-21); y<=hud.Y(-17);y++)
            {
                if(y<gap || y>=frame.Height) continue;
                int edges=0;
                for(int i=1;i<=8;i++)
                {
                    int x=left+(right-left)*i/9;
                    Color rim=frame.GetPixel(x,y),outside=frame.GetPixel(x,y-gap);
                    if(Math.Min(rim.R,Math.Min(rim.G,rim.B))>167 &&
                        rim.R+rim.G+rim.B-outside.R-outside.G-outside.B>150) edges++;
                }
                if(edges>=6) return true;
            }
            return false;
        }

        private static float Bar(Bitmap frame,GameHud hud,int left,int width,int kind,out bool valid)
        {
            valid=false;
            int x0=hud.X(left), x1=hud.X(left+width), y=hud.Y(-13);
            if (x0<0 || x1>frame.Width || x1<=x0 || y<0 || y>=frame.Height) return 0;
            if(!HasBarBorder(frame,hud,x0,x1)) return 0;
            int filled=0, recognized=0;
            for (int x=x0;x<x1;x++)
            {
                Color c=frame.GetPixel(x,y);
                bool ink = kind==0 ? c.R>140 && c.R-c.G>95 && c.R-c.B>90 :
                    kind==1 ? c.B>135 && c.B-c.R>80 && c.G-c.R>50 :
                    c.G>135 && c.R>100 && c.G-c.B>80;
                if(ink) { filled++; recognized++; }
                else if (c.R>=75 && Math.Abs(c.R-c.G)<15 && Math.Abs(c.B-c.G)<15) recognized++;
            }
            valid=recognized>=(x1-x0)*.95;
            return (float)filled/(x1-x0);
        }
    }
}
