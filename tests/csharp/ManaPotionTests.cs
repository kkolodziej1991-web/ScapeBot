using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;

namespace LuaActions
{
    public static class ManaPotionTests
    {
        sealed class Fixture : IClientData,IWindowActionSink
        {
            public long Time;
            public int Reads, X=100;
            public double Mana=199, MaxMana=500, Health=100;
            public bool Walking, LoseFocus, DropManaOnAction;
            public readonly List<string> Events=new List<string>();
            public ClientInfo Info {get{return new ClientInfo();}}
            public Size ClientSize {get{return new Size(800,600);}}
            public PlayerSnapshot Player() {Reads++;return new PlayerSnapshot {Name="Fixture",X=X,Y=100,Z=7,Health=Health,MaxHealth=100,Mana=Mana,MaxMana=MaxMana,Walking=Walking};}
            public string ReadValue(long address,string type) {throw new NotSupportedException();}
            public void Check() {if(LoseFocus)throw new PauseInterrupted();}
            public bool TryCancelWalk() {Events.Add("cancel");return true;}
            public void Key(string key,int hold,CancellationToken token) {
                token.ThrowIfCancellationRequested();Check();Events.Add(key);
                if(key=="D")X++;
                if(DropManaOnAction && (key=="D" || key=="F"))Mana=50;
            }
            public void Click(int x,int y,string button,CancellationToken token) {token.ThrowIfCancellationRequested();Events.Add(button);}
            public ManaPotionController Controller(Action<PlayerSnapshot,CancellationToken> beforeUse=null) {
                return new ManaPotionController(this,this,delegate{return Time;},delegate{},"F3",200,1000,beforeUse);
            }
            public Runner Runner(Action<string> log=null, string library=null, PauseSession pause=null) {
                return new Runner(this,log ?? delegate{},new CaveConfig(),this,library,pause);
            }
        }
        static void Check(bool value,string message) {if(!value)throw new Exception("FAIL: mana potion "+message);Console.WriteLine("PASS: mana potion "+message);}
        static void Reject(Action action,string message) {
            bool rejected=false;try {action();}catch(ArgumentException){rejected=true;}
            Check(rejected,message);
        }
        public static void Run(string root)
        {
            const string source="local profile={route={{x=100,y=100,z=7}}}\nHunt.run(profile)\n";
            var settings=HuntSettings.Read(source);
            Check(!settings.ManaPotionEnabled,"old profiles leave the new automation off");
            settings.ManaPotionEnabled=true;settings.ManaPotionKey="f4";settings.ManaPotionBelow=175;settings.ManaPotionSeconds=.75m;
            string saved=settings.Write(source);var loaded=HuntSettings.Read(saved);
            Check(loaded.ManaPotionEnabled && loaded.ManaPotionKey=="F4" && loaded.ManaPotionBelow==175 && loaded.ManaPotionSeconds==.75m && loaded.Write(saved)==saved,"hotkey, absolute threshold and interval round-trip without altering the route");
            Reject(delegate {loaded.ManaPotionKey="F8";loaded.Validate();},"stop hotkey is reserved");
            Reject(delegate {loaded.ManaPotionKey="A";loaded.Validate();},"walking hotkeys are reserved");
            Reject(delegate {loaded.ManaPotionKey="F3";loaded.ManaPotionSeconds=.1m;loaded.Validate();},"too short repeat interval is rejected");
            Reject(delegate {loaded.ManaPotionSeconds=1;loaded.ManaPotionBelow=0;loaded.Validate();},"zero mana threshold is rejected");

            var hpSettings=HuntSettings.Read(source);
            Check(!hpSettings.HealthPotionEnabled&&hpSettings.RecoveryPriority=="heal,health,mana","old profiles leave health potions disabled and prefer spell/rune healing");
            hpSettings.HealthPotionEnabled=true;hpSettings.HealthPotionKey="F11";hpSettings.HealthPotionBelow=65;hpSettings.HealthPotionSeconds=.75m;hpSettings.RecoveryPriority="health,heal,mana";
            var hpSaved=hpSettings.Write(source);var hpLoaded=HuntSettings.Read(hpSaved);
            Check(hpLoaded.HealthPotionEnabled&&hpLoaded.HealthPotionKey=="F11"&&hpLoaded.HealthPotionBelow==65&&hpLoaded.HealthPotionSeconds==.75m&&hpLoaded.RecoveryPriority=="health,heal,mana"&&hpLoaded.Write(hpSaved)==hpSaved,"health potion controls and priority round-trip without changing route settings");
            Reject(delegate{hpLoaded.RecoveryPriority="mana,health,heal";hpLoaded.Validate();},"mana cannot be prioritized over healing");
            hpLoaded.RecoveryPriority="heal,health,mana";
            Reject(delegate{hpLoaded.HealthPotionBelow=101;hpLoaded.Validate();},"invalid health potion percentage is rejected");
            var hpFixture=new Fixture {Health=60,Mana=0};
            var hpController=new ManaPotionController(hpFixture,hpFixture,delegate{return hpFixture.Time;},delegate{},"F4",60,1000,null,true);
            Check(!hpController.Check(hpFixture.Player(),CancellationToken.None),"health potion does not trigger at its exact threshold");
            hpFixture.Health=59;Check(hpController.Check(hpFixture.Player(),CancellationToken.None)&&hpFixture.Events[0]=="F4","health potion triggers below HP threshold even with zero mana");
            hpFixture.Time=999;Check(!hpController.Check(hpFixture.Player(),CancellationToken.None),"health potion respects its interval");
            hpFixture.Time=1000;hpFixture.Health=100;Check(!hpController.Check(hpFixture.Player(),CancellationToken.None),"health recovery prevents another potion");
            foreach(var order in HuntSettings.RecoveryOrders){
                var priorityFixture=new Fixture {Health=30};
                priorityFixture.Runner().Run("World.recoverySetup(true); World.healthPotion(true,'F4',60,1000,'"+order+"'); World.healing(true,'2',50,1000); World.manaPotion(true,'F3',200,1000); World.recoverySetup(false); bot.wait(150);",CancellationToken.None);
                Check(priorityFixture.Events.Count>=2&&priorityFixture.Events[0]==(order.StartsWith("health")?"F4":"2")&&priorityFixture.Events.Contains("F4")&&priorityFixture.Events.Contains("2"),"configured healing priority is respected and the other method can act during cooldown: "+order);
                Check(!priorityFixture.Events.Contains("F3"),"mana potion cannot consume the health potion cooldown: "+order);
            }
            var potionOnly=new Fixture {Health=30};
            potionOnly.Runner().Run("World.healthPotion(true,'F4',60,1000); bot.wait(120);",CancellationToken.None);
            Check(String.Join("|",potionOnly.Events)=="F4","potion-only healing runs without enabling rune or spell healing");
            var f=new Fixture {Mana=200};var c=f.Controller();
            c.Check(null,CancellationToken.None);
            Check(f.Events.Count==0,"does not trigger at the exact threshold");
            f.Mana=199;c.Check(f.Player(),CancellationToken.None);
            Check(String.Join("|",f.Events)=="F3","triggers below the threshold using the configured key");
            int reads=f.Reads;f.Time=999;
            for(int i=0;i<200;i++)c.Check(null,CancellationToken.None);
            Check(f.Events.Count==1 && f.Reads==reads,"cooldown does no repeated input or player reads");
            f.Time=1000;c.Check(null,CancellationToken.None);
            Check(f.Events.Count==2,"retries once after its own interval while mana is still low");
            f.Time=2000;f.Mana=250;c.Check(null,CancellationToken.None);
            Check(f.Events.Count==2,"replenished mana stops potion use");
            f.Mana=100;f.MaxMana=100;c.Check(f.Player(),CancellationToken.None);
            Check(f.Events.Count==2,"does not waste potions at full mana even if threshold exceeds maximum");
            f.MaxMana=500;f.Health=0;c.Check(f.Player(),CancellationToken.None);
            f.Health=100;f.Mana=Double.NaN;c.Check(f.Player(),CancellationToken.None);
            f.Mana=100;f.MaxMana=Double.PositiveInfinity;c.Check(f.Player(),CancellationToken.None);
            Check(f.Events.Count==2,"dead player and invalid stats produce no potion input");

            f=new Fixture {Mana=250};c=f.Controller();
            for(int i=0;i<100;i++){f.Time=i;c.Check(null,CancellationToken.None);}
            Check(f.Reads==1,"cached player polling is limited to once per 100 ms");
            f.Mana=50;f.Walking=true;var walking=f.Player();reads=f.Reads;c.Check(walking,CancellationToken.None);
            Check(f.Reads==reads && f.Events.Count==1,"fresh movement snapshot detects low mana without extra reads or stopping the walk");

            f=new Fixture {Health=30};var h=new HealingController(f,f,delegate{return f.Time;},delegate{},"2",50,1000);
            c=f.Controller(h.Check);c.Check(null,CancellationToken.None);
            Check(String.Join("|",f.Events)=="2|F3" && h.BlocksSpells,"healing is sent first and potion follows during its cooldown");
            f=new Fixture();h=new HealingController(f,f,delegate{return f.Time;},delegate{},"2",50,1000);c=f.Controller(h.Check);
            c.Check(null,CancellationToken.None);
            Check(!h.BlocksSpells && f.Events.Count==1,"potion does not start the healing or attack spell cooldown");
            f.Time=1000;h.SpellSent();c.Check(null,CancellationToken.None);
            Check(f.Events.Count==2 && h.BlocksSpells,"attack spell cooldown does not block another due potion");

            f=new Fixture();c=f.Controller();
            using(var cancel=new CancellationTokenSource()) {
                cancel.Cancel();bool stopped=false;try {c.Check(null,cancel.Token);}catch(OperationCanceledException){stopped=true;}
                Check(stopped && f.Events.Count==0 && f.Reads==0,"stop prevents reads and input");
            }
            f.LoseFocus=true;bool paused=false;try {c.Check(null,CancellationToken.None);}catch(PauseInterrupted){paused=true;}
            Check(paused && f.Events.Count==0,"focus/input guard is obeyed");

            f=new Fixture();var runner=f.Runner();
            runner.Run("World.healing(true,'2',50,1000); World.manaPotion(true,'F3',200,1000); assert(World.cast('F')); assert(not World.cast('F'));",CancellationToken.None);
            Check(String.Join("|",f.Events)=="F3|F","runtime potion does not delay an eligible attack or bypass the spell's own cooldown");
            f.Events.Clear();runner.Run("bot.wait(10)",CancellationToken.None);
            Check(f.Events.Count==0,"new run does not inherit enabled potion automation");
            f=new Fixture {Mana=500,DropManaOnAction=true};
            f.Runner().Run("World.healing(true,'2',50,1000); World.manaPotion(true,'F3',200,1000); assert(World.cast('F')); bot.wait(130); assert(not World.cast('F')); World.manaPotion(false);",CancellationToken.None);
            Check(String.Join("|",f.Events)=="F|F3","runtime replenishes mana during an attack cooldown and cooperative wait");
            f=new Fixture {Mana=500,DropManaOnAction=true};
            f.Runner().Run("World.manaPotion(true,'F3',200,1000); assert(World.step('RIGHT',40));",CancellationToken.None);
            Check(String.Join("|",f.Events)=="D|F3","movement polling uses potions even with healing disabled");

            f=new Fixture {Mana=500};var active=f;
            f.Runner(delegate(string message){if(message=="drop"){active.Mana=50;active.Health=30;}}).Run(
                "World.runeHealing(true,{runeX=700,runeY=150,selfX=400,selfY=300,width=800,height=600},65,1250,40); World.manaPotion(true,'F3',200,1000); bot.log('drop'); bot.wait(160);",CancellationToken.None);
            Check(String.Join("|",f.Events)=="right|left|F3","rune use and self-click finish atomically before the potion key");

            var pause=new PauseSession(delegate{return true;},delegate{return false;},delegate{});pause.RequestPause();
            f=new Fixture();f.Runner(null,null,pause).Run("World.manaPotion(true,'F3',200,1000); bot.wait(10);",CancellationToken.None);
            Check(f.Events.Count==0,"paused session sends no automatic potion");
            f=new Fixture();f.Runner().Run("World.manaPotion(false); bot.wait(10)",CancellationToken.None);
            Check(f.Reads==0 && f.Events.Count==0,"disabled runtime performs no potion reads or inputs");

            string library=Runner.LoadHuntLibrary(root);
            f=new Fixture();f.Runner(Console.WriteLine,library).Run(@"
local p={route={{x=100,y=100,z=7}}}
Hunt.configure(p,{manaPotion={enabled=true,key='F3',belowMana=200,intervalMs=750}})
Hunt.validate(p)
assert(p.manaPotion.intervalMs==750)
bot.log('PASS: mana potion Lua configure and validation')",CancellationToken.None);
            foreach(string invalid in new[]{"key='A'","key='F8'","key='ESC'","belowMana=-1","belowMana=0","belowMana=1.5","belowMana=1000001","intervalMs=100","intervalMs=60001"}) {
                bool rejected=false;
                try {f.Runner(null,library).Run("local p={route={{x=100,y=100,z=7}},manaPotion={enabled=true,key='F3',belowMana=200,intervalMs=1000}}; p.manaPotion."+invalid+"; Hunt.validate(p)",CancellationToken.None);}
                catch(MoonSharp.Interpreter.ScriptRuntimeException e) {rejected=e.Message.Contains("Spell") || e.Message.Contains("Mana potion");}
                Check(rejected,"Lua rejects "+invalid);
            }
        }
    }
}
