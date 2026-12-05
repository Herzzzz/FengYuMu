using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace MapleOverlay
{
    internal sealed class StatisticsCard : Control
    {
        internal const int DesignWidth=332, DesignHeight=301;
        private static readonly Color Surface=Color.FromArgb(29,31,33), Line=Color.FromArgb(56,60,64),
            Ink=Color.FromArgb(238,239,240), Quiet=Color.FromArgb(164,175,184),
            Gold=Color.FromArgb(246,196,87), Mint=Color.FromArgb(119,211,164);
        private readonly Font normal=new Font("Microsoft YaHei UI",11,FontStyle.Regular,GraphicsUnit.Pixel),
            medium=new Font("Microsoft YaHei UI",12,FontStyle.Bold,GraphicsUnit.Pixel),
            number=new Font("Segoe UI",24,FontStyle.Bold,GraphicsUnit.Pixel),
            secondary=new Font("Segoe UI",17,FontStyle.Bold,GraphicsUnit.Pixel);
        private readonly StringFormat near=new StringFormat(StringFormat.GenericTypographic),
            far=new StringFormat(StringFormat.GenericTypographic);
        private readonly Bitmap leaf;
        private HudStatistics stats=new HudStatistics();
        private string balanceStatus="首次开背包读取";
        // Once the player drags or resizes the card it stops snapping back to the anchor
        // corner; the overlay only repositions cards still in auto-layout mode.
        internal bool CanAutoLayout=true;
        private bool dragging, resizing;
        private Point dragStart, windowStart;
        private Size resizeStart;
        private const int GripSize=12;
        internal StatisticsCard()
        {
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
            BackColor=Surface; AccessibleRole=AccessibleRole.StaticText; AccessibleName="经验与金币统计";
            far.Alignment=StringAlignment.Far;near.FormatFlags|=StringFormatFlags.NoWrap;far.FormatFlags|=StringFormatFlags.NoWrap;
            using(var stream=typeof(StatisticsCard).Assembly.GetManifestResourceStream("MapleOverlay.StatisticsLeaf.png"))
            using(var image=new Bitmap(stream))leaf=new Bitmap(image);
            Size=new Size(DesignWidth,DesignHeight);
        }
        internal void UpdateData(HudStatistics session,string status)
        {
            string summary=session.Summary()+"　"+status+" "+String.Join(" · ",session.SupplyRows());
            if(Object.ReferenceEquals(stats,session) && Text==summary)return;
            stats=session;balanceStatus=status;Text=summary;AccessibleDescription=summary;Invalidate();
        }
        internal static int ContentHeight(HudStatistics stats){return DesignHeight+(stats.TrackSupplies?18+17*stats.SupplyRows().Length:0);}
        internal static Size Fit(int width,int height,int contentHeight=DesignHeight)
        {
            double scale=Math.Min(width/(double)DesignWidth,height/(double)contentHeight);
            return new Size(Math.Max(1,(int)(DesignWidth*scale)),Math.Max(1,(int)(contentHeight*scale)));
        }
        private static GraphicsPath Outline(float x,float y,float w,float h,float r)
        {
            var path=new GraphicsPath();float d=r*2;
            path.AddArc(x,y,d,d,180,90);path.AddArc(x+w-d,y,d,d,270,90);
            path.AddArc(x+w-d,y+h-d,d,d,0,90);path.AddArc(x,y+h-d,d,d,90,90);path.CloseFigure();return path;
        }
        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if(Width<15 || Height<15)return;
            using(var path=Outline(0,0,Width,Height,7*Width/(float)DesignWidth))
            {
                Region previous=Region;Region=new Region(path);if(previous!=null)previous.Dispose();
            }
        }
        private void Write(Graphics g,string text,Font font,Color color,int x,int y,int w,int h,bool right=false)
        {
            using(var brush=new SolidBrush(color))
                g.DrawString(text,font,brush,new RectangleF(x,y,w,h),right?far:near);
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if(e.Button!=MouseButtons.Left)return;
            Form form=FindForm();
            if(form==null)return;
            CanAutoLayout=false;
            if(e.X>=Width-GripSize && e.Y>=Height-GripSize)
            {
                resizing=true;resizeStart=form.Size;dragStart=e.Location;
            }
            else
            {
                dragging=true;windowStart=form.Location;dragStart=e.Location;
            }
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Form form=FindForm();
            if(form==null)return;
            if(dragging)
                form.Location=new Point(windowStart.X+e.X-dragStart.X,windowStart.Y+e.Y-dragStart.Y);
            else if(resizing)
                form.Size=new Size(Math.Max(150,resizeStart.Width+e.X-dragStart.X),
                    Math.Max(110,resizeStart.Height+e.Y-dragStart.Y));
            else
                Cursor=(e.X>=Width-GripSize && e.Y>=Height-GripSize) ? Cursors.SizeNWSE : Cursors.SizeAll;
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            dragging=false;resizing=false;
            base.OnMouseUp(e);
        }
        // Wheel over the card changes the whole window's opacity in 5% steps.
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            Form form=FindForm();
            if(form==null)return;
            double next=form.Opacity+(e.Delta>0 ? 0.05 : -0.05);
            form.Opacity=Math.Max(0.2,Math.Min(1.0,next));
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g=e.Graphics;g.Clear(Surface);g.ScaleTransform(Width/(float)DesignWidth,Height/(float)ContentHeight(stats));
            g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            using(var border=new Pen(Line))using(var path=Outline(.5f,.5f,DesignWidth-1,ContentHeight(stats)-1,7))
            {
                g.DrawPath(border,path);
                foreach(int y in new[]{35,169,247,270})g.DrawLine(border,12,y,320,y);
            }
            g.DrawImage(leaf,12,7,23,23);
            Write(g,stats.Level>0?"Lv. "+stats.Level+"  ·  刷怪统计":"刷怪统计",medium,Ink,42,10,174,20);
            using(var dot=new SolidBrush(stats.Running?Mint:Gold))g.FillEllipse(dot,266,15,6,6);
            Write(g,stats.State,normal,stats.Running?Mint:Gold,275,10,45,18,true);
            Write(g,"经验 · 整场平均",medium,Ink,13,41,143,18);
            Write(g,"经验 · 实时（近 "+HudStatistics.LiveSeconds+" 秒）",normal,Quiet,169,42,150,18);
            Write(g,stats.ExpRate(3600)+" /时",number,Gold,12,55,152,34);
            Write(g,stats.ExpLiveRate(3600)+" /时",secondary,Ink,169,58,150,29);
            Write(g,stats.ExpRate(60)+" /分",normal,Quiet,13,92,152,19);
            Write(g,stats.ExpLiveRate(60)+" /分",normal,Quiet,169,92,150,19);
            Write(g,"升级进度",normal,Quiet,13,115,65,18);
            Write(g,"距升级 "+stats.Eta,normal,Quiet,89,115,123,18);
            Write(g,stats.Progress,medium,Gold,236,114,83,18,true);
            double percent=stats.CurrentExp==null?0:Math.Max(0,Math.Min(100,(double)stats.CurrentExp.Percent));
            using(var track=new SolidBrush(Line))using(var fill=new SolidBrush(Gold))
                for(int i=0;i<10;i++){float x=13+i*30.6f;g.FillRectangle(track,x,136,29,5);
                    float fraction=(float)Math.Max(0,Math.Min(1,percent/10-i));if(fraction>0)g.FillRectangle(fill,x,136,29*fraction,5);}
            Write(g,"本场经验 +"+HudStatistics.Amount(stats.Earned),normal,Ink,13,146,306,18);
            Write(g,"金币 · 整场平均",medium,Ink,13,175,143,18);
            Write(g,"金币 · 实时（近 "+HudStatistics.LiveSeconds+" 秒）",normal,Quiet,169,176,150,18);
            Write(g,stats.MoneyRate(3600)+" /时",number,Gold,12,189,152,32);
            Write(g,stats.MoneyLiveRate(3600)+" /时",secondary,Ink,169,193,150,27);
            Write(g,stats.MoneyRate(60)+" /分",normal,Quiet,13,220,152,20);
            Write(g,stats.MoneyLiveRate(60)+" /分",normal,Quiet,169,220,150,20);
            Write(g,"余额  "+stats.Wallet,normal,Ink,13,251,170,19);
            Write(g,"净金币  "+stats.Net,normal,stats.NetMesos<0?Color.LightSalmon:Ink,179,251,141,19,true);
            Write(g,"已刷  "+stats.Duration,normal,Quiet,13,277,122,17);
            Write(g,balanceStatus,normal,Quiet,139,277,181,17,true);
            if(stats.TrackSupplies)
            {
                Write(g,"快捷栏消耗估算",medium,Gold,13,299,306,18);
                int y=317;
                foreach(string row in stats.SupplyRows()){Write(g,row,normal,Ink,13,y,306,17);y+=17;}
            }
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing){normal.Dispose();medium.Dispose();number.Dispose();secondary.Dispose();near.Dispose();far.Dispose();leaf.Dispose();}
            base.Dispose(disposing);
        }
    }
}

