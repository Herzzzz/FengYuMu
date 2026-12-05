using System;
using System.Drawing;
using System.Text;
using System.Globalization;
using System.Text.RegularExpressions;

namespace MapleOverlay
{
    internal sealed class HudExperience
    {
        internal long Points;
        internal decimal Percent;
        // Published CW level -> EXP to next level, 1..99. Level 100 is the end of this table.
        // https://maplescanner.com/classic/gms/en/exp/
        internal static readonly long[] ToNext={
            0L, 15L, 34L, 57L, 92L, 135L, 372L, 560L, 840L, 1242L,
            1716L, 2360L, 3216L, 4200L, 5460L, 7050L, 8840L, 11040L, 13716L, 16680L,
            20216L, 24402L, 28980L, 34320L, 40512L, 47216L, 54900L, 63666L, 73080L, 83720L,
            95700L, 108480L, 122760L, 138666L, 155540L, 174216L, 194832L, 216600L, 240500L, 266682L,
            294216L, 324240L, 356916L, 391160L, 428280L, 468450L, 510420L, 555680L, 604416L, 655200L,
            709716L, 748608L, 789631L, 832902L, 878545L, 926689L, 977471L, 1031036L, 1087536L, 1147132L,
            1209994L, 1276301L, 1346242L, 1420016L, 1497832L, 1579913L, 1666492L, 1757815L, 1854143L, 1955750L,
            2062925L, 2175973L, 2295216L, 2420993L, 2553663L, 2693603L, 2841212L, 2996910L, 3161140L, 3334370L,
            3517093L, 3709829L, 3913127L, 4127566L, 4353756L, 4592341L, 4844001L, 5109452L, 5389449L, 5684790L,
            11938059L, 25069923L, 52646838L, 110558359L, 232172553L, 487562361L, 1023880958L, 2150150011L, 4515315023L, 9482161548L
        };
        internal int Level;
        internal static int ResolveLevel(long points,decimal percent)
        {
            if(points<=0 || percent<=0)return 0;
            int level=0;
            for(int i=1;i<ToNext.Length;i++) {
                if(points>=ToNext[i] || Math.Abs(100m*points/ToNext[i]-percent)>0.0101m) continue;
                if(level!=0)return 0;
                level=i;
            }
            return level;
        }
        // White seven-pixel game font. The green brackets delimit the percentage.
        private static readonly string[] Glyphs={
            ".###./#...#/#...#/#...#/#...#/#...#/.###.",".#/##/.#/.#/.#/.#/.#",
            ".###./#...#/....#/...#./..#../.#.../#####",".###./#...#/....#/..##./....#/#...#/.###.",
            "...#./..##./.#.#./#..#./#####/...#./...#.","#####/#..../#..../.###./....#/#...#/.###.",
            ".###./#...#/#..../####./#...#/#...#/.###.","#####/....#/....#/....#/...#./..#../..#..",
            ".###./#...#/#...#/.###./#...#/#...#/.###.",".###./#...#/#...#/.####/....#/#...#/.###.",
            ".#/#.","#","#....#/.#..#./#..#../..#.../.#..#./#..#.#/#....#"
        };

        private static readonly bool[,,] Font = BuildFont();
        private static bool[,,] BuildFont()
        {
            bool[,,] mask=new bool[13,9,8];
            for(int i=0;i<13;i++) {
                string[] lines=Glyphs[i].Split('/');
                int left=i==1||i==10?2:i==11?3:1;
                for(int y=0;y<lines.Length;y++)
                    for(int x=0;x<lines[y].Length;x++)
                        mask[i,8-lines.Length+y,left+x]=lines[y][x]=='#';
            }
            return mask;
        }

        private static double Pixel(int digit,int x,int y)
        { return x>=0 && x<8 && y>=0 && y<9 && Font[digit,y,x]?1:0; }

        private static double Error(float[,] image,double x,double y,double scale,int digit)
        {
            int width=digit<10?6:digit==10?5:4;
            int l=(int)Math.Ceiling(x-.45*scale),r=(int)Math.Ceiling(x+(width-.5)*scale);
            int t=(int)Math.Ceiling(y-.4*scale),b=(int)Math.Ceiling(y+6.55*scale);
            if(l<0 || t<0 || r>image.GetLength(0) || b>image.GetLength(1) || r<=l || b<=t)return 1;
            double sum=0;
            for(int j=t;j<b;j++) {
                double v=(j-y)/scale+1;int iy=(int)Math.Floor(v);v-=iy;
                for(int k=l;k<r;k++) {
                    double u=(k-x)/scale+1;int ix=(int)Math.Floor(u);u-=ix;
                    double ink=(1-v)*((1-u)*Pixel(digit,ix,iy)+u*Pixel(digit,ix+1,iy))+
                        v*((1-u)*Pixel(digit,ix,iy+1)+u*Pixel(digit,ix+1,iy+1));
                    sum+=Math.Abs(image[k,j]-ink);
                }
            }
            return sum/((r-l)*(b-t));
        }

        private static string Decode(float[,] image,string format,double x,double y,double scale,ref double score)
        {
            StringBuilder result=new StringBuilder();
            foreach(char symbol in format) {
                double best=1,second=1;int winner=-1;
                int start=symbol==','?10:symbol=='.'?11:0, end=start==0?9:start;
                for(int i=start;i<=end;i++) {
                    double error=Error(image,x,y,scale,i);
                    if(error<best){second=best;best=error;winner=i;}else second=Math.Min(second,error);
                }
                if(best>0.19 || second-best<0.012)return null;
                result.Append(winner<10?(char)('0'+winner):symbol);
                score+=best;x+=(winner<10?6:winner==10?5:4)*scale;
            }
            return result.ToString();
        }

        // Exact text pixels change only when experience changes. The shared single-entry
        // cache also covers failed reads, so an unchanged obstructed HUD is cheap.
        private static readonly object CacheLock=new object();
        private static ulong lastHash;
        private static double lastScale;
        private static HudExperience last;
                internal Rectangle LevelCaption;

        internal static HudExperience Read(Bitmap frame,GameHud hud)
        {
            HudExperience points=ReadPoints(frame,hud);
            if(points!=null && points.Points>=0 && points.Level>0)return points;
            HudExperience percent=ReadBracketPercent(frame,hud);
            if(percent!=null)return percent;
            return points!=null && points.Points>=0 ? points : null;
        }

        private static bool IsBracket(Color c)
        {
            return c.G-c.B>55 && c.G-c.R>20;
        }

        // Use the brackets and percentage glyphs in the measured HUD. The amount may be
        // absent at any level, so the opening bracket is also allowed immediately after EXP.
        private static HudExperience ReadBracketPercent(Bitmap frame,GameHud hud)
        {
            double scale=hud.Scale;
            if(scale<=0)return null;
            Rectangle box=Rectangle.Intersect(new Rectangle(Point.Empty,frame.Size),hud.Area(61,-50,155,66));
            if(box.Width<30 || box.Height<8)return null;
            if(!new Rectangle(Point.Empty,frame.Size).Contains(box))return null;
            var ink=new float[box.Width,box.Height];
            var green=new bool[box.Width,box.Height];
            for(int x=0;x<box.Width;x++)
                for(int y=0;y<box.Height;y++)
                {
                    Color c=frame.GetPixel(box.X+x,box.Y+y);
                    green[x,y]=IsBracket(c);
                    int white=Math.Min(c.R,Math.Min(c.G,c.B));
                    ink[x,y]=Math.Max(0,Math.Min(1,(white-90)/165f));
                }

            double best=Double.MaxValue;
            decimal percent=-1;
            int winningTop=0;
            foreach(int count in new[]{2,1,3})
            {
                int distance=(int)Math.Round((30+6*count)*scale);
                string format=new string('0',count)+".00";
                for(int y=0;y<box.Height;y++)
                    for(int x=2;x+distance+2<box.Width;x++)
                    {
                        if(!BracketAt(green,box,x,y,scale,false))continue;
                        for(int right=x+distance-1;right<=x+distance+1;right++)
                        {
                            if(!BracketAt(green,box,right,y,scale,true))continue;
                            foreach(double dy in phases)
                                foreach(double dx in phases)
                                {
                                    double start=x+4*scale+dx;
                                    double score=0;
                                    string value=Decode(ink,format,start,y+dy,scale,ref score);
                                    decimal number;
                                    if(value==null || !Decimal.TryParse(value,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out number)
                                        || number>100 || (count>1 && value[0]=='0'))continue;
                                    // Verify the % glyph as well as the closing bracket.
                                    double symbol=PercentError(ink,start+(count*6+16)*scale,y+dy,scale);
                                    score=score/format.Length+symbol*.55;
                                    if(symbol>.26 || score>=best)continue;
                                    best=score;percent=number;winningTop=box.Top+y;
                                }
                        }
                    }
            }
            if(percent<0 || best>.19)return null;
            hud.Bottom=winningTop+(int)Math.Round(29*scale);
            return new HudExperience {Points=-1,Percent=percent,Level=ReadLevel(frame,hud),LevelCaption=hud.Area(-395,-27,77,22)};
        }

        private static readonly double[] phases={0,-.35,.35,-.65,.65};
        private static bool BracketAt(bool[,] green,Rectangle box,int x,int y,double s,bool closing)
        {
            int bottom=y+(int)Math.Round(6*s),mid=y+(int)Math.Round(3*s);
            if(x<2 || x>=box.Width-2 || y<0 || bottom>=box.Height)return false;
            if(!green[x,mid])return false;
            int wing=x+(closing?-1:1)*Math.Max(1,(int)Math.Round(s));
            int topHits=0,bottomHits=0;
            for(int i=-1;i<=1;i++)
            {
                if(y+i>=0 && green[wing,y+i])topHits++;
                if(bottom+i<box.Height && green[wing,bottom+i])bottomHits++;
            }
            return topHits>0 && bottomHits>0 && !green[wing,mid];
        }

        private static double PercentError(float[,] ink,double x,double y,double scale)
        {
            // The percent mark uses the shared seven-row font but extends past the digit cell.
            double error=0;
            for(int row=0;row<7;row++)
                for(int col=1;col<8;col++)
                {
                    int px=(int)Math.Round(x+col*scale),py=(int)Math.Round(y+row*scale);
                    if(px<0 || px>=ink.GetLength(0) || py<0 || py>=ink.GetLength(1))return 1;
                    error+=Math.Abs(ink[px,py]-Pixel(12,col,row+1));
                }
            return error/49;
        }

        private static readonly string[] LevelFont={
            ".#####./##...##/##...##/##...##/##...##/##...##/.#####.",
            "..###../.####../...##../...##../...##../...##../.######",
            ".#####./##...##/.....##/..####./.##..../##...../#######",
            "######./.....##/.....##/.#####./.....##/.....##/######.",
            "##...##/##...##/##...##/#######/.....##/.....##/.....##",
            "#######/##...../##...../.#####./.....##/##...##/.#####.",
            ".#####./##...##/##...../######./##...##/##...##/.#####.",
            "#######/.....##/....##./...##../..##.../..##.../..##...",
            ".#####./##...##/##...##/.#####./##...##/##...##/.#####.",
            ".#####./##...##/##...##/.######/.....##/##...##/.#####."
        };

        private static bool Orange(Color c)
        {
            return c.R>200 && c.R-c.G>45 && c.G-c.B>55;
        }

        private static int ReadLevel(Bitmap frame,GameHud hud)
        {
            double scale=hud.Scale;
            Rectangle box=hud.Area(-362,-27,48,20);
            if(!new Rectangle(Point.Empty,frame.Size).Contains(box))return 0;
            int left=box.Right,right=-1,firstY=box.Bottom;
            for(int x=box.Left;x<box.Right;x++)
            {
                int top;
                if(!OrangeColumn(frame,box,x,scale,out top))continue;
                left=Math.Min(left,x);right=x;firstY=Math.Min(firstY,top);
            }
            double extent=(right-left+1)/scale;
            int count=(int)Math.Round((extent+1)/12);
            if(firstY+11*scale+2>=frame.Height || count<1 || count>3 || Math.Abs(extent-(12*count-1))>2)return 0;
            int value=0;
            for(int i=0;i<count;i++)
            {
                int digit=LevelDigit(frame,left+(int)Math.Round(i*12*scale),firstY,scale);
                if(digit<0 || (i==0 && digit==0))return 0;
                value=value*10+digit;
            }
            return value>100?0:value;
        }

        private static bool OrangeColumn(Bitmap frame,Rectangle box,int x,double scale,out int top)
        {
            top=box.Bottom;int hits=0;
            for(int y=box.Top;y<box.Bottom;y++)
                if(Orange(frame.GetPixel(x,y))){top=Math.Min(top,y);hits++;}
            return hits>=Math.Max(3,(int)Math.Round(4*scale));
        }

        private static readonly double[] levelPhases={0,-.5,.5,-1,1};
        private static int LevelDigit(Bitmap frame,int left,int top,double s)
        {
            int digit=-1;
            double best=Double.MaxValue,second=Double.MaxValue;
            for(int n=0;n<LevelFont.Length;n++)
            {
                string[] pattern=LevelFont[n].Split('/');
                double error=Double.MaxValue;
                foreach(double dy in levelPhases)
                    foreach(double dx in levelPhases)
                    {
                        double cost=0;
                        for(int row=0;row<7;row++)
                            for(int col=0;col<7;col++)
                            {
                                Color c=frame.GetPixel((int)Math.Round(left+(col+2.5)*s-.5+dx),(int)Math.Round(top+(row+3.5)*s-.5+dy));
                                double white=Math.Max(0,Math.Min(1,(Math.Min(c.G,c.B)-35)/155.0));
                                cost+=Math.Abs(white-(pattern[row][col]=='#'?1:0));
                            }
                        error=Math.Min(error,cost);
                    }
                if(error<best){second=best;best=error;digit=n;}else second=Math.Min(second,error);
            }
            return best<=8 && second-best>=1.25 ? digit : -1;
        }

        private static HudExperience ReadPoints(Bitmap frame,GameHud hud)
        {
            double s=hud.Scale;
            if(s<=0)return null;
            Rectangle box=hud.Area(62,-34,132,15);
            if(!new Rectangle(Point.Empty,frame.Size).Contains(box))return null;
            float[,] ink=new float[box.Width,box.Height];int first=-1,lastBracket=-1;
            ulong hash=14695981039346656037UL;
            for(int x=0;x<box.Width;x++) {
                int bracket=0;
                for(int y=0;y<box.Height;y++) {
                    Color c=frame.GetPixel(box.X+x,box.Y+y);
                    if(c.G-c.B>55 && c.G-c.R>20)bracket++;
                    int white=Math.Min(c.R,Math.Min(c.G,c.B));
                    ink[x,y]=Math.Max(0,Math.Min(1,(white-65)/190f));
                    hash=unchecked((hash^(uint)c.ToArgb())*1099511628211UL);
                }
                if(x>6*s && bracket>=Math.Max(2,(int)(2*s))) {
                    if(first<0)first=x;
                    else if(x-first>9*s && (lastBracket<0 || x-lastBracket<=3*s))lastBracket=x;
                }
            }
            if(first<0 || lastBracket<0)return null;
            lock(CacheLock) { if(lastHash==hash && lastScale==s)return last; }
            int digits=0,commas=0;
            for(int n=1;n<=12;n++) {
                int c=(n-1)/3;
                if(Math.Abs(first/s-(6+6*n+5*c))<=2.3){digits=n;commas=c;break;}
            }
            int pct=(int)Math.Round(((lastBracket-first)/s-18)/6);
            if(digits==0 || pct<3 || pct>5)return null;
            string pattern=((long)Math.Pow(10,digits-1)).ToString("#,0",CultureInfo.InvariantCulture);
            string percent=new string('0',pct-2)+".00";
            double best=Double.MaxValue;
            HudExperience found=null, percentOnly=null;
            double bestPercent=Double.MaxValue;
            double x0=hud.CenterX+66*s-box.Left,y0=hud.Bottom-29*s-box.Top;
            // Fractional UI scales shift a glyph by up to a pixel relative to the rim.
            double[] phases={0,-.5,.5,-1,1,-1.5,1.5,-2,2};
            foreach(double dy in phases)foreach(double dx in phases) {
                double score=0;
                string amount=Decode(ink,pattern,x0+dx,y0+dy,s,ref score);
                double amountScore=score;score=0;
                string fraction=Decode(ink,percent,x0+(6*digits+5*commas+6)*s+dx,y0+dy,s,ref score);
                if(fraction==null)continue;
                long points;decimal value;
                if(!Decimal.TryParse(fraction,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out value) || value>100)continue;
                if(score<bestPercent){bestPercent=score;percentOnly=new HudExperience{Points=-1,Percent=value};}
                score+=amountScore;
                if(amount==null || score>=best || !Int64.TryParse(UiNumberReader.ParseAmount(amount),out points))continue;
                int level=ResolveLevel(points,value);
                best=score;found=new HudExperience {Points=points,Percent=value,Level=level};
                if(score<.015)break;
            }
            if(found==null && percentOnly!=null && percentOnly.Percent>=100)percentOnly=null;
            if(found==null)found=percentOnly;
            lock(CacheLock){lastHash=hash;lastScale=s;last=found;}
            return found;
        }
    }
}
