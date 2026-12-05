using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Text.RegularExpressions;

namespace MapleOverlay
{
    internal sealed class BuffBadge
    {
        internal int Slot;
        internal string Value;
        internal Rectangle Bounds;
        internal Color[] Icon;
    }

    // A badge may mean minutes, seconds or stacks. Start a clock only when the
    // visible tooltip explicitly gives a remaining time. Reuse it while the same
    // icon is still observed at the same slot.
    internal sealed class BuffTimerReader
    {
        private sealed class Clock
        {
            internal Color[] Icon;
            internal DateTime Until;
        }
        private readonly Dictionary<int,Clock> clocks=new Dictionary<int,Clock>();
        private static readonly Regex Remaining=new Regex(
            @"(?:time\s+(?:left|remaining)|remaining\s+(?:time|duration)|剩[余餘](?:时[间間]|時[间間])?)\s*[:：]?\s*(?<time>.+)",
            RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        private static readonly Regex Units=new Regex(
            @"^\s*(?:(?<h>\d{1,2})\s*(?:hours?|hrs?|h|小时|小時))?\s*(?:(?<m>\d{1,3})\s*(?:minutes?|mins?|min|m|分钟|分鐘|分))?\s*(?:(?<s>\d{1,3})\s*(?:seconds?|secs?|s|秒))?\s*[.]?\s*$",
            RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);

        internal static int ReadSeconds(string line)
        {
            Match label=Remaining.Match(line??"");
            if(!label.Success) return -1;
            string value=label.Groups["time"].Value.Trim();
            Match clock=Regex.Match(value,@"^(?:(?<h>\d{1,2}):)?(?<m>\d{1,2}):(?<s>[0-5]\d)$");
            if(!clock.Success) clock=Units.Match(value);
            if(!clock.Success || (!clock.Groups["h"].Success && !clock.Groups["m"].Success && !clock.Groups["s"].Success)) return -1;
            int hours=Number(clock,"h"),minutes=Number(clock,"m"),seconds=Number(clock,"s");
            if((hours>0 && minutes>=60) || (minutes>0 && seconds>=60)) return -1;
            int total=3600*hours+60*minutes+seconds;
            return total<=86400 ? total : -1;
        }

        private static int Number(Match match,string key)
        { return match.Groups[key].Success ? Int32.Parse(match.Groups[key].Value,CultureInfo.InvariantCulture) : 0; }

        internal void Clear() { clocks.Clear(); }
        internal void Observe(BuffBadge badge,int seconds,DateTime sampled)
        {
            if(badge!=null && seconds>=0) clocks[badge.Slot]=new Clock {Icon=badge.Icon,Until=sampled.AddSeconds(seconds)};
        }

        internal static bool SameIcon(Color[] a,Color[] b)
        {
            int close=0;
            for(int i=0;i<a.Length;i++)
                if(Math.Abs(a[i].R-b[i].R)+Math.Abs(a[i].G-b[i].G)+Math.Abs(a[i].B-b[i].B)<85) close++;
            return close>=a.Length*.80;
        }

        internal string Describe(List<BuffBadge> badges,DateTime now)
        {
            List<string> result=new List<string>(); HashSet<int> seen=new HashSet<int>();
            foreach(BuffBadge badge in badges)
            {
                seen.Add(badge.Slot);
                string value="右"+badge.Slot+" "+badge.Value;
                Clock clock;
                if(clocks.TryGetValue(badge.Slot,out clock))
                {
                    if(SameIcon(badge.Icon,clock.Icon) && clock.Until>now)
                    {
                        int seconds=(int)Math.Ceiling((clock.Until-now).TotalSeconds);
                        value+="（约剩 "+seconds/60+":"+(seconds%60).ToString("00")+"）";
                    }
                    else clocks.Remove(badge.Slot);
                }
                result.Add(value);
            }
            foreach(int slot in new List<int>(clocks.Keys)) if(!seen.Contains(slot)) clocks.Remove(slot);
            return String.Join(" · ",result.ToArray());
        }
    }
}
