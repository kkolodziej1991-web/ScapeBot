using System;
using System.Threading;

namespace LuaActions
{
    // Runs on the existing input worker at action boundaries. Its timer is
    // independent of HealingController's shared spell/rune cooldown.
    internal sealed class ManaPotionController
    {
        readonly IClientData client;
        readonly IActionSink sink;
        readonly Func<long> now;
        readonly Action<string> log;
        readonly Action<PlayerSnapshot,CancellationToken> beforeUse;
        readonly string key;
        readonly int threshold, interval;
        long nextRead, nextUse;

        internal ManaPotionController(IClientData client, IActionSink sink, Func<long> now,
            Action<string> log, string key, int threshold, int interval,
            Action<PlayerSnapshot,CancellationToken> beforeUse)
        {
            this.key=HuntSettings.Key(key);
            if(threshold<1 || threshold>1000000 || interval<250 || interval>60000)
                throw new ArgumentException("Mana-Trank: Grenze 1-1000000 Mana, Abstand 0.25-60 s.");
            this.client=client;this.sink=sink;this.now=now;this.log=log;
            this.threshold=threshold;this.interval=interval;this.beforeUse=beforeUse;
        }

        internal void Check(PlayerSnapshot snapshot, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            long time=now();
            // No memory/UI scan during the interval. Reuse movement/world
            // snapshots where available; otherwise poll player stats at 10 Hz.
            if(time<nextUse || (snapshot==null && time<nextRead))return;
            sink.Check();
            var p=snapshot ?? client.Player();nextRead=time+100;
            if(p==null || !Finite(p.Health) || !Finite(p.MaxHealth) || p.Health<=0 || p.MaxHealth<=0 ||
                !Finite(p.Mana) || !Finite(p.MaxMana) || p.Mana<0 || p.MaxMana<=0 ||
                p.Mana>=p.MaxMana || p.Mana>=threshold)return;
            // A fresh HP drop must be handled first, even when the regular
            // healing poll was cached. The complete heal gesture returns here.
            if(beforeUse!=null)beforeUse(p,token);
            token.ThrowIfCancellationRequested();sink.Check();
            sink.Key(key,15,token);
            nextUse=now()+interval;
            log("Mana-Trank: Taste "+key+" gesendet (Mana "+Math.Round(p.Mana)+"/"+Math.Round(p.MaxMana)+", unter "+threshold+").");
        }

        static bool Finite(double value) {return !Double.IsNaN(value) && !Double.IsInfinity(value);}
    }
}
