using System;
using System.Collections.Generic;
using System.Linq;

namespace LuaActions {
    public sealed class ResponseTimingRow {
        public string Action {get;set;}
        public int Samples {get;set;}
        public int P95Ms {get;set;}
        public int Failures {get;set;}
    }
    // Confirmed client changes only. No cooldown, health threshold or input guard is shortened.
    public sealed class ClientResponsePacing {
        sealed class Samples {public readonly Queue<int> Times=new Queue<int>();public int Failures;public int ConsecutiveFailures;}
        readonly object gate=new object();
        readonly Dictionary<string,Samples> samples=new Dictionary<string,Samples>();
        readonly VirtualLootSpeed baseline;
        public readonly bool Enabled,Background;
        public ClientResponsePacing(bool enabled,bool background,VirtualLootSpeed baseline){Enabled=enabled;Background=background;this.baseline=baseline;}
        public void Record(string action,long elapsed,bool confirmed) {
            if(!Enabled||elapsed<0||elapsed>15000||(action!="Movement"&&action!="Target"&&action!="Window"&&action!="Transfer"))return;
            lock(gate){Samples bucket;if(!samples.TryGetValue(action,out bucket)){bucket=new Samples();samples.Add(action,bucket);}
                if(!confirmed){bucket.Failures++;bucket.ConsecutiveFailures=Math.Min(8,bucket.ConsecutiveFailures+1);return;}
                bucket.ConsecutiveFailures=0;bucket.Times.Enqueue((int)elapsed);while(bucket.Times.Count>32)bucket.Times.Dequeue();
            }
        }
        static int Percentile(Samples bucket){var sorted=bucket.Times.OrderBy(x=>x).ToArray();return sorted.Length==0?0:sorted[Math.Max(0,(int)Math.Ceiling(sorted.Length*.95)-1)];}
        public ResponseTimingRow[] Snapshot(){lock(gate)return samples.OrderBy(x=>x.Key).Select(x=>new ResponseTimingRow {Action=x.Key,Samples=x.Value.Times.Count,P95Ms=Percentile(x.Value),Failures=x.Value.Failures}).ToArray();}
        public VirtualLootSpeed LootSpeed {
            get {if(!Enabled)return baseline;lock(gate){
                var relevant=samples.Where(x=>x.Key=="Window"||x.Key=="Transfer").Select(x=>x.Value).ToArray();
                if(relevant.Any(x=>x.ConsecutiveFailures>=2))return VirtualLootSpeed.Normal;
                if(relevant.Length==0||relevant.Sum(x=>x.Times.Count)<8)return baseline;
                int p95=relevant.Max(x=>Percentile(x));
                return p95<=90?VirtualLootSpeed.Max:p95<=250?VirtualLootSpeed.Fast:VirtualLootSpeed.Normal;
            }}
        }
        public int MovementPollMs {get {if(!Enabled)return 5;lock(gate){Samples bucket;if(!samples.TryGetValue("Movement",out bucket)||bucket.Times.Count<8)return 5;int p95=Percentile(bucket);return p95<=80?2:p95>300?10:5;}}}
        public int TargetRetryMs {get {if(!Enabled)return 250;lock(gate){Samples bucket;if(!samples.TryGetValue("Target",out bucket)||bucket.Times.Count<8)return 250;return Math.Max(150,Math.Min(1000,Percentile(bucket)*2));}}}
        public int LootPollMs {get {return VirtualLootTiming.Poll(LootSpeed);}}
    }
}
