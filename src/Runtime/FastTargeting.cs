using System;
using System.Collections.Generic;
using System.Threading;

namespace LuaActions {
    // A sent click is not a selected-ID acknowledgement. Give the client time
    // to publish selection before another SPACE/right-click can toggle it off.
    internal sealed class PendingTargetSelection {
        uint id;
        string name;
        int attempts;
        long sentAt,retryAt;
        bool reported;
        internal Action<long,bool> ResponseObserved;
        internal Func<int> InitialWait;
        public bool Active {get {return id!=0;}}
        public bool Wait(uint wanted,string wantedName,int z,WorldSnapshot world,long now,Action<string> log) {
            if(!Active)return false;
            if(world.TargetId==id&&ResponseObserved!=null)ResponseObserved(now-sentAt,true);
            if(id!=wanted||name!=wantedName||world.TargetId==id||TargetSelection.Current(world,id,name,z)==null) {
                id=0;attempts=0;return false;
            }
            if(now<retryAt)return true;
            if(!reported) {
                reported=true;
                if(ResponseObserved!=null)ResponseObserved(now-sentAt,false);
                log("Target selection not confirmed: "+name+" ("+id+") after "+(now-sentAt)+" ms; observed selected ID "+world.TargetId+". Retrying with a bounded delay; check this client's F6 calibration and attack controls if this persists.");
            }
            return false;
        }
        public void Sent(uint wanted,string wantedName,long now) {
            attempts=id==wanted&&name==wantedName?Math.Min(3,attempts+1):1;
            id=wanted;name=wantedName;sentAt=now;reported=false;
            int initial=InitialWait==null?250:Math.Max(150,Math.Min(1000,InitialWait()));
            retryAt=now+Math.Max(initial,attempts==1?initial:attempts==2?500:1000);
        }
    }
    internal static class FastTargeting {
        public static bool CombatChanged(WorldSnapshot before,WorldSnapshot after) {
            if(before==null||before.TargetId!=after.TargetId||before.Player.X!=after.Player.X||before.Player.Y!=after.Player.Y||before.Player.Z!=after.Player.Z)return true;
            if(before.Player.Walking!=after.Player.Walking || before.Player.Health!=after.Player.Health ||
                before.Player.MaxHealth!=after.Player.MaxHealth || before.Player.Mana!=after.Player.Mana ||
                before.Creatures.Length!=after.Creatures.Length)return true;
            // A reordered list also wakes the planner. Stable polls allocate no lookup table.
            for(int i=0;i<before.Creatures.Length;i++) {
                var a=before.Creatures[i];var b=after.Creatures[i];
                if(a.Id!=b.Id || a.Removed!=b.Removed || a.Kind!=b.Kind || a.Name!=b.Name ||
                    a.X!=b.X || a.Y!=b.Y || a.Z!=b.Z || a.HealthPercent!=b.HealthPercent)return true;
            }
            return false;
        }
        public static void ObserveWait(int ms,WorldSnapshot baseline,Func<WorldSnapshot> read,Action check,Func<long> now,Action<int,CancellationToken> wait,CancellationToken token) {
            long deadline=now()+ms;
            while(true){token.ThrowIfCancellationRequested();check();if(CombatChanged(baseline,read()))return;long remaining=deadline-now();if(remaining<=0)return;wait((int)Math.Min(5,remaining),token);}
        }
        static int Distance(WorldSnapshot w,CreatureSnapshot c){return Math.Max(Math.Abs(w.Player.X-c.X),Math.Abs(w.Player.Y-c.Y));}
        static int Nearest(WorldSnapshot w){int d=Int32.MaxValue;foreach(var c in w.Creatures)if(c.Kind=="monster"&&!c.Removed&&c.HealthPercent>0&&c.Z==w.Player.Z)d=Math.Min(d,Distance(w,c));return d;}
        static bool Eligible(WorldSnapshot w,CreatureSnapshot c,IMapData map,int range,HashSet<uint> allowed){return c!=null&&allowed.Contains(c.Id)&&c.Kind=="monster"&&!c.Removed&&c.HealthPercent>0&&c.Z==w.Player.Z&&(range==0||Distance(w,c)<=range)&&TargetSelection.ClearSight(map,w.Player,c);}
        static uint Selected(WorldSnapshot w,IMapData map,int range,HashSet<uint> allowed){foreach(var c in w.Creatures)if(c.Id==w.TargetId&&Distance(w,c)==Nearest(w)&&Eligible(w,c,map,range,allowed))return c.Id;return 0;}
        internal static bool CanAttackOnPass(WorldSnapshot w,IMapData map,uint wanted,string name) {
            return w.TargetId==0 && w.Player.Walking && CanAcquire(w,map,wanted,name,1,new HashSet<uint>{wanted});
        }
        static bool CanAcquire(WorldSnapshot w,IMapData map,uint wanted,string name,int range,HashSet<uint> allowed) {
            var goal=TargetSelection.Current(w,wanted,name,w.Player.Z);
            if(!Eligible(w,goal,map,range,allowed)||Distance(w,goal)!=Nearest(w))return false;
            // SPACE may choose any distance tie. Every tied monster must be
            // eligible before using the keyboard path; priorities allow only their ID.
            foreach(var c in w.Creatures)if(c.Kind=="monster"&&!c.Removed&&c.HealthPercent>0&&c.Z==w.Player.Z&&Distance(w,c)==Nearest(w)&&!Eligible(w,c,map,range,allowed))return false;
            return true;
        }
        public static uint Try(IWorldData data,IMapData map,IActionSink sink,uint wanted,string name,int range,HashSet<uint> allowed,Func<long> now,Action<int,CancellationToken> wait,CancellationToken token,Func<PlayerSnapshot,bool> playerReady=null,Action<long,bool> responseObserved=null) {
            sink.Check();token.ThrowIfCancellationRequested();var w=data.World();
            if(playerReady!=null&&!playerReady(w.Player))return 0;
            if(!CanAcquire(w,map,wanted,name,range,allowed))return 0;
            uint selected=Selected(w,map,range,allowed);if(selected!=0)return selected;
            if(w.TargetId!=0) {
                sink.Key("COMMA",10,token);long clearDeadline=now()+100;
                while(true) {
                    token.ThrowIfCancellationRequested();sink.Check();w=data.World();
                    if(playerReady!=null&&!playerReady(w.Player))return 0;
                    if(w.TargetId==0)break;
                    if(now()>=clearDeadline)return 0;wait(1,token);
                }
                if(!CanAcquire(w,map,wanted,name,range,allowed))return 0;
            }
            // Restore the original key holds. A 3 ms down/up pair can finish
            // before a client frame processes the binding's pressed-key state.
            long sentAt=now();sink.Key("SPACE",15,token);long deadline=now()+100;
            while(true){token.ThrowIfCancellationRequested();sink.Check();w=data.World();if(playerReady!=null&&!playerReady(w.Player))return 0;selected=Selected(w,map,range,allowed);if(selected!=0){if(responseObserved!=null)responseObserved(now()-sentAt,true);return selected;}
                if(w.TargetId!=0){sink.Key("COMMA",10,token);return 0;}
                if(now()>=deadline)return 0;wait(1,token);
            }
        }
    }
}
