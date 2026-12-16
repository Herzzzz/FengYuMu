using System;
using System.Collections.Generic;
using System.Globalization;
using System.Drawing;

namespace MapleOverlay
{
    internal sealed class HudStatistics
    {
        internal bool Enabled=true, Paused;
        // Set by a manual refresh so one long idle gap still counts toward the rate.
        internal bool AllowLongGap;
        internal bool Running { get { return Enabled && !Paused; } }
        internal int Revision;
        internal long ExperienceGain;
        internal decimal NetMesos;
        internal double ExpSeconds, MoneySeconds;
        // Wall time the session has been running, paused time excluded. This is what the
        // "已刷" line reports, which is not the same as ExpSeconds (that only counts
        // intervals where experience was actually sampled).
        private readonly System.Diagnostics.Stopwatch sessionClock = new System.Diagnostics.Stopwatch();
        internal void TickClock() { if (Running) sessionClock.Start(); }
        // Active sampling intervals used by the balance-rate calculation.
        internal double ElapsedSeconds;
        internal const int LiveSeconds=30;

        private sealed class RateWindow
        {
            private struct Sample
            {
                internal DateTime From, To;
                internal decimal Change;
            }
            private readonly Queue<Sample> samples=new Queue<Sample>();

            internal void Clear(){samples.Clear();}

            internal void Add(DateTime from,DateTime to,decimal change)
            {
                Trim(to.AddSeconds(-LiveSeconds));
                if(to>from && (to-from).TotalSeconds<=LiveSeconds)
                    samples.Enqueue(new Sample{From=from,To=to,Change=change});
            }

            private void Trim(DateTime since)
            {
                while(samples.Count>0 && samples.Peek().To<=since)samples.Dequeue();
            }

            internal bool TryRate(DateTime now,out decimal perSecond)
            {
                perSecond=0;
                if(samples.Count==0 || now==DateTime.MinValue)return false;
                DateTime since=now.AddSeconds(-LiveSeconds);
                Trim(since);
                decimal change=0;
                double seconds=0;
                foreach(Sample sample in samples)
                {
                    // A clipped observation contributes in proportion to its overlap.
                    DateTime from=sample.From>since?sample.From:since;
                    DateTime to=sample.To<now?sample.To:now;
                    if(to<=from)continue;
                    double overlap=(to-from).TotalSeconds;
                    seconds+=overlap;
                    change+=sample.Change*(decimal)(overlap/(sample.To-sample.From).TotalSeconds);
                }
                perSecond=seconds<5?0:change/(decimal)seconds;
                return seconds>=5;
            }
        }

        private readonly RateWindow recentExp=new RateWindow();
        private readonly RateWindow recentMoney=new RateWindow();
        private DateTime lastTick, lastExpAt;
        private HudExperience previousExp;
        internal HudExperience CurrentExp;
        private long estimatedGain;
        internal long? Balance;
        internal DateTime BalanceAt;
        private double balanceAtElapsed;
        private bool moneyBaseline;
        internal bool TrackSupplies { get; private set; }
        private sealed class Supply
        {
            internal int Slot=-1, Last, Candidate, Frames;
            internal bool Baseline;
            internal long Used;
            internal double Seconds;
            internal DateTime Seen;
            internal Color[] Icon;
            internal readonly RateWindow Recent=new RateWindow();
            internal void Gap(){Slot=-1;Frames=0;Baseline=false;Icon=null;Recent.Clear();}
        }
        private readonly SortedDictionary<string,Supply> supplies=new SortedDictionary<string,Supply>(StringComparer.Ordinal);
        internal void SetSupplyTracking(bool enabled)
        {
            if(TrackSupplies==enabled)return;
            TrackSupplies=enabled;Revision++;
            foreach(var item in supplies.Values)item.Gap();
        }
        internal void ObserveSupplies(DateTime now,List<HudDigits.SlotReading> readings)
        {
            if(!Running || !TrackSupplies || readings==null)return;
            var unique=new Dictionary<string,HudDigits.SlotReading>();
            var unnamed=new List<HudDigits.SlotReading>();
            foreach(var reading in readings)
            {
                string key=reading.Name;
                if(String.IsNullOrEmpty(key))
                {
                    if(reading.Icon==null)continue;
                    // Some shortcuts mirror the same bag stack. Attribute matching
                    // anonymous icons to one slot, and skip conflicting quantities.
                    var first=unnamed.Find(other=>BuffTimerReader.SameIcon(other.Icon,reading.Icon));
                    if(first==null)
                    {
                        unnamed.Add(reading);
                        first=reading;
                    }
                    key=first.Position+"物品";
                }
                HudDigits.SlotReading otherReading;
                if(!unique.TryGetValue(key,out otherReading))unique.Add(key,reading);
                else if(otherReading!=null && otherReading.Quantity!=reading.Quantity)unique[key]=null;
            }
            foreach(var entry in supplies)
                if(!unique.ContainsKey(entry.Key) || unique[entry.Key]==null)entry.Value.Gap();
            foreach(var entry in unique)
            {
                var reading=entry.Value;
                if(reading==null)continue;
                Supply item;
                if(!supplies.TryGetValue(entry.Key,out item))
                {
                    if(reading.Quantity==0 && String.IsNullOrEmpty(reading.Name))continue;
                    item=new Supply();
                    supplies.Add(entry.Key,item);
                }
                double dt=(now-item.Seen).TotalSeconds;
                bool changedIcon=item.Icon!=null && reading.Icon!=null &&
                    !BuffTimerReader.SameIcon(item.Icon,reading.Icon);
                if(item.Slot!=reading.Slot || changedIcon || dt<0 || dt>10)item.Gap();
                if(item.Icon==null)item.Icon=reading.Icon;
                bool hadBaseline=item.Baseline;
                long usedBefore=item.Used;
                DateTime from=item.Seen;
                if(hadBaseline)item.Seconds+=dt;
                item.Seen=now;item.Slot=reading.Slot;
                if(item.Frames==0 || item.Candidate!=reading.Quantity)
                {
                    // A second, still lower reading also confirms an ongoing decrease.
                    if(hadBaseline && item.Frames>0 && item.Candidate<item.Last && reading.Quantity<item.Candidate)
                    {item.Used+=item.Last-item.Candidate;item.Last=item.Candidate;}
                    item.Candidate=reading.Quantity;item.Frames=1;
                }
                else if(item.Frames==1)
                {
                    if(hadBaseline)item.Used+=Math.Max(0,item.Last-item.Candidate);
                    item.Last=item.Candidate;item.Baseline=true;item.Frames=2;
                }
                if(hadBaseline)item.Recent.Add(from,now,item.Used-usedBefore);
            }
        }
        internal string[] SupplyRows()
        {
            if(!TrackSupplies)return new string[0];
            var rows=new List<string>();
            foreach(var entry in supplies)
            {
                var item=entry.Value;
                if(!item.Baseline && item.Used==0)continue;
                rows.Add(entry.Key+" "+item.Used+" 个  实时 "+LiveRate(item.Recent,60)+"/分 "+LiveRate(item.Recent,3600)+"/时"+
                    "  平均 "+Rate(item.Used,item.Seconds,60)+"/分 "+Rate(item.Used,item.Seconds,3600)+"/时");
            }
            if(rows.Count==0)rows.Add("等待快捷栏物品数量");
            return rows.ToArray();
        }


        internal void Gap()
        {
            foreach(var item in supplies.Values)item.Gap();
            AllowLongGap=false;lastTick=lastExpAt=DateTime.MinValue;
            previousExp=null;estimatedGain=0;recentExp.Clear();recentMoney.Clear();
        }
        internal void BreakBalanceInterval(){moneyBaseline=false;recentMoney.Clear();}
        internal void Start()
        {
            sessionClock.Restart();
            supplies.Clear();Enabled=true;Paused=false;Revision++;Gap();
            CurrentExp=null;Balance=null;BalanceAt=DateTime.MinValue;moneyBaseline=false;
            ExperienceGain=0;NetMesos=0;ExpSeconds=MoneySeconds=ElapsedSeconds=0;
        }
        internal void Stop(){sessionClock.Stop();Enabled=false;Paused=false;Revision++;}
        internal void Pause(){if(Running){sessionClock.Stop();Paused=true;Revision++;}}
        internal void Resume()
        {
            if(!Enabled || !Paused)return;
            sessionClock.Start();Paused=false;Revision++;Gap();BreakBalanceInterval();
        }
        internal void Toggle(){if(Enabled)Stop();else Start();}
        internal void TogglePause(){if(Paused)Resume();else Pause();}

        internal void Observe(DateTime now,HudExperience exp,string reading)
        {
            if(!Running || now<lastTick)return;
            if(lastTick!=DateTime.MinValue)ElapsedSeconds+=(now-lastTick).TotalSeconds;
            lastTick=now;
            ObserveExp(now,exp);
            long amount;
            if(!Int64.TryParse(reading,NumberStyles.None,CultureInfo.InvariantCulture,out amount))return;
            if(moneyBaseline)
            {
                long change=amount-Balance.Value;
                NetMesos+=change;
                recentMoney.Add(BalanceAt,now,change);
                MoneySeconds+=ElapsedSeconds-balanceAtElapsed;
            }
            Balance=amount;BalanceAt=now;balanceAtElapsed=ElapsedSeconds;moneyBaseline=true;
        }
        private void ObserveExp(DateTime now,HudExperience exp)
        {
            if(exp==null)return;
            CurrentExp=exp;estimatedGain=0;
            double elapsed=(now-lastExpAt).TotalSeconds;
            bool continuous=previousExp!=null && elapsed>=0 && (elapsed<=10 || AllowLongGap);
            if(exp.Points<0 && !HasLevel(exp))
            {
                // Without a badge, keep the last verified baseline until an exact read settles it.
                if(continuous && HasLevel(previousExp) && exp.Percent>=previousExp.Percent)
                    estimatedGain=Math.Max(0,AtPercent(previousExp.Level,exp.Percent)-Points(previousExp));
                return;
            }
            if(continuous)
            {
                long delta=Points(exp)-Points(previousExp);
                bool levelUp=HasLevel(previousExp) && exp.Level==previousExp.Level+1;
                if(levelUp)delta+=HudExperience.ToNext[previousExp.Level];
                if(!levelUp && exp.Level!=previousExp.Level)
                {
                    delta=0;
                    recentExp.Clear();
                }
                else if(elapsed<=10)
                    recentExp.Add(lastExpAt,now,Math.Max(0,delta));
                ExperienceGain+=Math.Max(0,delta);
                ExpSeconds+=elapsed;
            }
            else recentExp.Clear();
            lastExpAt=now;previousExp=exp;
            AllowLongGap=false;
        }

        private static bool HasLevel(HudExperience sample)
        {return sample!=null && sample.Level>0 && sample.Level<HudExperience.ToNext.Length;}
        private static long AtPercent(int level,decimal percent)
        {return (long)Math.Round(HudExperience.ToNext[level]*percent/100m);}
        private static long Points(HudExperience sample)
        {return sample.Points>=0 ? sample.Points : AtPercent(sample.Level,sample.Percent);}
        // Amounts are shown in units of 10,000 ("万") once they reach five digits: the raw
        // experience/hour figure runs into the millions and is unreadable at full width.
        internal static string Amount(decimal value)
        {
            decimal abs=Math.Abs(value);
            if(abs>=10000m) return (value/10000m).ToString("0.0",CultureInfo.InvariantCulture)+"万";
            if(abs>=1000m) return value.ToString("#,0",CultureInfo.InvariantCulture);
            return value.ToString("#,0.#",CultureInfo.InvariantCulture);
        }

        internal int Level { get {return CurrentExp!=null && CurrentExp.Level>0 ? CurrentExp.Level : previousExp==null?0:previousExp.Level;} }
        private bool Preview { get {return CurrentExp!=null && CurrentExp.Level==0 && CurrentExp.Points<0 && previousExp!=null &&
            lastTick>=lastExpAt && (lastTick-lastExpAt).TotalSeconds<=10 && CurrentExp.Percent>=previousExp.Percent;} }
        internal bool Estimated {get{return CurrentExp!=null && CurrentExp.Points<0;}}
        internal long Earned {get{return ExperienceGain+(Preview?estimatedGain:0);}}
        private double ObservedSeconds {get{return ExpSeconds+(Preview?(lastTick-lastExpAt).TotalSeconds:0);}}
        private static string Rate(decimal gain,double seconds,int unit)
        {return seconds<1?"—":Amount(gain*unit/(decimal)seconds);}
        internal string ExpRate(int unit){return (Estimated?"约 ":"")+Rate(Earned,ObservedSeconds,unit);}
        internal string MoneyRate(int unit){return Rate(NetMesos,MoneySeconds,unit);}
        private string LiveRate(RateWindow window,int unit)
        {
            decimal perSecond;
            return window.TryRate(lastTick,out perSecond)?Amount(perSecond*unit):"—";
        }
        private bool TryLiveExperience(out decimal perSecond)
        {
            perSecond=0;
            return (lastTick-lastExpAt).TotalSeconds<=10 && recentExp.TryRate(lastTick,out perSecond);
        }
        internal string ExpLiveRate(int unit)
        {
            decimal perSecond;
            return TryLiveExperience(out perSecond)?(Estimated?"约 ":"")+Amount(perSecond*unit):"—";
        }
        internal string MoneyLiveRate(int unit){return LiveRate(recentMoney,unit);}
        internal string Eta { get {
            if(Level<=0 || Level>=HudExperience.ToNext.Length || CurrentExp==null || Earned<=0 || ObservedSeconds<=0)return "—";
            double remaining=CurrentExp.Points>=0?HudExperience.ToNext[Level]-CurrentExp.Points:
                HudExperience.ToNext[Level]*(1-(double)CurrentExp.Percent/100);
            decimal recentPerSecond;
            double perSecond=TryLiveExperience(out recentPerSecond)?(double)recentPerSecond:Earned/ObservedSeconds;
            if(perSecond<=0)return "—";
            double minutes=Math.Ceiling(Math.Max(0,remaining)/perSecond/60);
            if(minutes>999999)return "—";
            return minutes>=60 ? ((int)minutes/60)+"时"+((int)minutes%60)+"分" : minutes+"分";
        } }
        internal string Progress {get{return CurrentExp==null?"—":CurrentExp.Percent.ToString("0.00",CultureInfo.InvariantCulture)+"%";}}
        internal string Net {get{return !Balance.HasValue?"—":(NetMesos>=0?"+":"")+NetMesos.ToString("#,0",CultureInfo.InvariantCulture);}}
        internal string Wallet {get{return Balance.HasValue?Balance.Value.ToString("#,0",CultureInfo.InvariantCulture):"待开背包";}}
        internal string Duration {get{var t=sessionClock.Elapsed;return ((int)t.TotalHours).ToString("00")+":"+t.Minutes.ToString("00")+":"+t.Seconds.ToString("00");}}
        internal string State {get{return !Enabled?"已结束":Paused?"已暂停":"记录中";}}
        internal string Summary()
        {
            return State+" "+Duration+"　Lv. "+Level+"　经验 "+ExpRate(3600)+"/时　"+ExpRate(60)+"/分　近期（实时） "+ExpLiveRate(3600)+"/时　"+ExpLiveRate(60)+"/分"+
                "　升级进度 "+Progress+"　距升级 "+Eta+"　经验 +"+Earned+
                "　金币 "+MoneyRate(3600)+"/时　"+MoneyRate(60)+"/分　净金币 "+Net+"　余额 "+Wallet;
        }
    }
}
