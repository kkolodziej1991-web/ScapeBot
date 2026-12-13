using System;
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace LuaActions {
    internal enum TradeInputPart { MoveMessage, ButtonMessage, WindowCheck, OwnershipCheck, ControlsCheck }
    // Scoped to the helper's input thread and only enabled for a MAX sequence.
    internal sealed class TradeInputTiming : IDisposable {
        [ThreadStatic] static TradeInputTiming current;
        readonly TradeInputTiming previous;
        readonly Func<long> clock;
        readonly long frequency,started;
        internal readonly long[] Counts=new long[5],Ticks=new long[5],MaxTicks=new long[5];
        long elapsed;bool disposed;
        internal TradeInputTiming():this(Stopwatch.GetTimestamp,Stopwatch.Frequency){}
        internal TradeInputTiming(Func<long> clock,long frequency){
            this.clock=clock;this.frequency=frequency;started=clock();previous=current;current=this;
        }
        internal static Scope Measure(TradeInputPart part){return new Scope(current,part);}
        internal struct Scope : IDisposable {
            readonly TradeInputTiming owner;readonly int part;readonly long started;
            internal Scope(TradeInputTiming owner,TradeInputPart part){this.owner=owner;this.part=(int)part;started=owner==null?0:owner.clock();}
            public void Dispose(){if(owner==null)return;long time=Math.Max(0,owner.clock()-started);owner.Counts[part]++;owner.Ticks[part]+=time;owner.MaxTicks[part]=Math.Max(owner.MaxTicks[part],time);}
        }
        public void Dispose(){if(disposed)return;elapsed=Math.Max(0,clock()-started);current=previous;disposed=true;}
        string Milliseconds(long ticks){return (ticks*1000.0/frequency).ToString("F3",CultureInfo.InvariantCulture);}
        internal string Report(string heading="Trade MAX breakdown"){
            string[] names={"move messages","button messages","window checks","ownership checks","controls checks"};
            var result=new StringBuilder(heading+": elapsed="+Milliseconds(disposed?elapsed:clock()-started)+" ms");long measured=0;
            for(int i=0;i<names.Length;i++){
                measured+=Ticks[i];result.Append("; "+names[i]+"="+Counts[i]+" / "+Milliseconds(Ticks[i])+" ms (avg "+(Counts[i]==0?"0.000":(Ticks[i]*1000.0/frequency/Counts[i]).ToString("F3",CultureInfo.InvariantCulture))+", max "+Milliseconds(MaxTicks[i])+")");
            }
            result.Append("; other="+Milliseconds(Math.Max(0,(disposed?elapsed:clock()-started)-measured))+" ms. Window handling only; not server acknowledgement.");
            return result.ToString();
        }
    }
}
