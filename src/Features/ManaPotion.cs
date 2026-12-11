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
        readonly string key; readonly bool healthPotion;readonly Func<bool> allowed;
        internal int Interval {get{return interval;}}
        readonly int threshold, interval;
        long nextRead, nextUse;

        internal ManaPotionController(IClientData client, IActionSink sink, Func<long> now,
            Action<string> log, string key, int threshold, int interval,
            Action<PlayerSnapshot,CancellationToken> beforeUse,bool healthPotion=false,Func<bool> allowed=null)
        {
            this.allowed=allowed;this.healthPotion=healthPotion;this.key=HuntSettings.Key(key);
            if(threshold<1 || threshold>(healthPotion?100:1000000) || interval<250 || interval>60000)
                throw new ArgumentException("Mana-Trank: Grenze 1-1000000 Mana, Abstand 0.25-60 s.");
            this.client=client;this.sink=sink;this.now=now;this.log=log;
            this.threshold=threshold;this.interval=interval;this.beforeUse=beforeUse;
        }

        internal bool Check(PlayerSnapshot snapshot, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            long time=now();
            // No memory/UI scan during the interval. Reuse movement/world
            // snapshots where available; otherwise poll player stats at 10 Hz.
            if(time<nextUse || (snapshot==null && time<nextRead))return false;
            sink.Check();
            var p=snapshot ?? client.Player();nextRead=time+100;
            if(p==null || !Finite(p.Health) || !Finite(p.MaxHealth) || p.Health<=0 || p.MaxHealth<=0 ||
                p.Health>p.MaxHealth || (!healthPotion && (!Finite(p.Mana) || !Finite(p.MaxMana) || p.Mana<0 || p.MaxMana<=0)) ||
                (!healthPotion && (p.Mana>=p.MaxMana || p.Mana>=threshold)) || (healthPotion && p.Health*100/p.MaxHealth>=threshold))return false;
            // A fresh HP drop must be handled first, even when the regular
            // healing poll was cached. The complete heal gesture returns here.
            if(beforeUse!=null)beforeUse(p,token);
            if(allowed!=null&&!allowed())return false;
            token.ThrowIfCancellationRequested();sink.Check();
            sink.Key(key,15,token);
            nextUse=now()+interval;
            log((healthPotion?"Heil-Trank":"Mana-Trank")+": Taste "+key+" gesendet ("+(healthPotion?"HP "+Math.Round(p.Health*100/p.MaxHealth,1)+" %":"Mana "+Math.Round(p.Mana)+"/"+Math.Round(p.MaxMana))+", unter "+threshold+").");
            return true;
        }

        static bool Finite(double value) {return !Double.IsNaN(value) && !Double.IsInfinity(value);}
    }
}
