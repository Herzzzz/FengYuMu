using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace MapleOverlay
{
    internal sealed class HudSessionLog
    {
        private readonly string directory;
        private string file, previous;
        internal HudSessionLog(string directory){this.directory=directory;}
        internal void Start()
        {
            Directory.CreateDirectory(directory);
            file=Path.Combine(directory,"游戏状态-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+"-"+Guid.NewGuid().ToString("N").Substring(0,6)+".tsv");
            File.WriteAllText(file,"本机时间\t采样状态\t经验点数\t经验进度%\t背包\t金币余额\t统计"+Environment.NewLine,new UTF8Encoding(true));
            previous=null;
        }
        internal void Stop(){file=null;previous=null;}
        internal void Gap(){if(file!=null && previous!=null)Append("采样中断\t\t\t\t\t");}
        internal void Record(HudExperience exp,bool found,string balance,string summary)
        {
            if(file==null)return;
            Append(String.Join("\t",new[]{ "已采样",exp==null || exp.Points<0?"":exp.Points.ToString(CultureInfo.InvariantCulture),
                exp==null?"":exp.Percent.ToString(CultureInfo.InvariantCulture),found?"已打开":"未见余额栏",balance,summary }));
        }
        private void Append(string values)
        {
            if(values==previous)return;
            File.AppendAllText(file,DateTimeOffset.Now.ToString("o")+"\t"+values+Environment.NewLine,Encoding.UTF8);
            previous=values;
        }
    }
}

