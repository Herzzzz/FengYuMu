using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;

namespace MapleOverlay
{
    internal sealed class InventoryLayout
    {
        internal Rectangle Window, MesosStrip, QuickSlotStrip, BuffStrip;
        internal bool WindowFound;
    }

    internal static class InventoryReader
    {
        private static readonly object gate=new object();
        private static Bitmap titleBar=EmbeddedTitle();
        private static Rectangle lastTitle;

        private static Bitmap EmbeddedTitle()
        {
            using(Stream stream=typeof(InventoryReader).Assembly.GetManifestResourceStream("MapleOverlay.InventoryTitle.png"))
            {
                if(stream==null) return null;
                using(Bitmap bitmap=new Bitmap(stream)) return new Bitmap(bitmap);
            }
        }

        internal static void Reset(string baseDir)
        {
            lock(gate)
            {
                if(titleBar!=null) titleBar.Dispose();
                titleBar=EmbeddedTitle() ?? UiNumberReader.LoadTemplate(baseDir,"inventory-titlebar.png");
                lastTitle=Rectangle.Empty;
            }
        }

        private static bool HasButtons(Bitmap frame,Rectangle title)
        {
            int red=0,blue=0;
            for(int y=5;y<21;y+=2)
                for(int x=170;x<210;x+=2)
                {
                    Color c=frame.GetPixel(title.Left+x*title.Width/225,title.Top+y*title.Height/25);
                    if(x<195 && c.R-Math.Max(c.G,c.B)>55) red++;
                    if(x>=194 && c.B-c.R>55) blue++;
                }
            return red>=8 && blue>=5;
        }

        internal static InventoryLayout Locate(Bitmap frame)
        { return ReadLayout(frame,GameHud.Find(frame)); }

        internal static InventoryLayout ReadLayout(Bitmap frame,GameHud hud)
        {
            InventoryLayout layout=new InventoryLayout();
            if(frame==null) return layout;
            // GameHud.Scale is measured against the 2560-wide classic HUD, but the title bar
            // template was cut from a 1922x1112 capture. Mixing the two bases shrank the
            // template to 0.75x at full-screen 2560, so the bag was never located and mesos
            // stayed at "待开包". Convert to the template's own base first.
            // GameHud.Scale is measured against the same 1922-wide classic HUD the title bar
            // template was cut from (pitch/74 where 74 is the 1922 bar pitch), so the two are
            // already on the same base and must not be converted again. When the bottom HUD is
            // not recognised (windowed/cropped capture) fall back to the frame width.
            double hudScale=hud.Scale>0 ? hud.Scale : GameHud.FrameScale(frame);
            double scale=hudScale;
            if(hud.Scale>0)
            {
                layout.QuickSlotStrip=hud.Area(251,-147,150,81);
                int width=Math.Min(frame.Width,(int)Math.Ceiling(390*hudScale));
                layout.BuffStrip=new Rectangle(frame.Width-width,0,width,Math.Min(frame.Height,(int)(40*hudScale)+48));
            }
            lock(gate)
            {
                if(titleBar==null) return layout;
                int width=Math.Max(16,(int)Math.Round(titleBar.Width*scale));
                int height=Math.Max(8,(int)Math.Round(titleBar.Height*scale));
                using(Bitmap scaled=new Bitmap(width,height))
                {
                    using(Graphics g=Graphics.FromImage(scaled))
                    {
                        g.InterpolationMode=InterpolationMode.Bilinear;
                        g.DrawImage(titleBar,new Rectangle(0,0,width,height));
                    }
                    int threshold=Math.Abs(scale-1)<.015 ? 24 : 43;
                    UiLocator.Match match=new UiLocator.Match();
                    double usedScale=scale;
                    if(lastTitle.Size==scaled.Size && new Rectangle(Point.Empty,frame.Size).Contains(lastTitle))
                    {
                        using(Bitmap crop=frame.Clone(lastTitle,System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                        {
                            match=UiLocator.Find(crop,scaled,threshold);
                            if(match.Found) match.Bounds=lastTitle;
                        }
                    }
                    if(!match.Found)
                    {
                        // The template is a 1922 capture. At other UI scales it has to be
                        // resampled and gets blurrier, so one fixed scale often scores above
                        // threshold and the bag is declared closed. Try neighbours and keep
                        // the best real hit.
                        double[] tries={scale,scale*0.9,scale*1.1,scale*0.8,scale*1.25};
                        foreach(double candidate in tries)
                        {
                            int w=Math.Max(16,(int)Math.Round(titleBar.Width*candidate));
                            int h=Math.Max(8,(int)Math.Round(titleBar.Height*candidate));
                            if(w>frame.Width || h>frame.Height) continue;
                            using(Bitmap trial=new Bitmap(w,h))
                            {
                                using(Graphics g=Graphics.FromImage(trial))
                                {
                                    g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                                    g.DrawImage(titleBar,new Rectangle(0,0,w,h));
                                }
                                int local=Math.Abs(candidate-1)<.015 ? 24 : 43;
                                UiLocator.Match m=UiLocator.Find(frame,trial,local);
                                if(!m.Found) continue;
                                if(!match.Found || m.Score<match.Score){ match=m; usedScale=candidate; }
                            }
                        }
                    }
                    // The old HasButtons() re-check hard-coded red/blue button pixels against a
                    // 225x25 template; at other resolutions or UI scales the sample landed on
                    // the wrong pixels and vetoed correct matches. UiLocator already prefilters
                    // on the red button, so the template match alone decides here.
                    lastTitle=match.Found ? match.Bounds : Rectangle.Empty;
                    if(!match.Found) return layout;
                    layout.WindowFound=true;
                    // Offsets are measured from the refreshed 206x18 title-bar template cut out
                    // of a live 1920x1080 capture: the mesos footer sits 239 px below the title
                    // top and the window is roughly 246 px tall.
                    layout.Window=new Rectangle(match.Bounds.X,match.Bounds.Y-(int)Math.Round(6*usedScale),
                        Math.Max(1,(int)Math.Round(206*usedScale)),(int)Math.Round(246*usedScale));
                    layout.MesosStrip=new Rectangle(layout.Window.X+(int)Math.Round(5*usedScale),
                        layout.Window.Y+(int)Math.Round(239*usedScale),(int)Math.Round(180*usedScale),(int)Math.Round(22*usedScale));
                }
            }
            return layout;
        }
    }
}
