using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;

namespace LuaActions
{
    public static class HealingSafetyTests
    {
        sealed class Fixture : IClientData,IWorldData,IMapData,IWindowActionSink,IItemDragSink,IRuneClickSink,IVerifiedClickSink,IContainerUiData,IGroundUiData
        {
            public bool CanDrag {get {return true;}}
            public double Health=100;
            public int X=100,WorldReads,TileReads;
            public Action BeforeTileRead,BeforeWorldRead;
            public bool HasTarget;
            public Action<string> AfterKey;
            public bool Walking,CancelAllowed=true;public int WalkX,WalkY,WalkDirection;public bool HasOffset;
            public Action AfterClick;
            public Action<VerifiedClickKind> BeforeClickPress;
            public uint TargetId=17;
            public readonly List<string> Events=new List<string>();
            public ContainerUiSnapshot Ui;
            public UiWidgetSnapshot Ground;
            public ClientInfo Info {get {return new ClientInfo();}}
            public PlayerSnapshot Player() {return new PlayerSnapshot {X=X,Y=100,Z=7,Health=Health,MaxHealth=100,Mana=0,Walking=Walking,WalkOffsetX=WalkX,WalkOffsetY=WalkY,WalkDirection=WalkDirection,HasWalkOffset=HasOffset};}
            public WorldSnapshot World() {WorldReads++;if(BeforeWorldRead!=null)BeforeWorldRead();return new WorldSnapshot {Player=Player(),TargetId=TargetId,Creatures=HasTarget ? new[]{new CreatureSnapshot {Id=17,Name="Minotaur",Kind="monster",X=102,Y=100,Z=7,HealthPercent=100}} : new CreatureSnapshot[0]};}
            public TileSnapshot Tile(int x,int y,int z) {TileReads++;if(BeforeTileRead!=null)BeforeTileRead();return new TileSnapshot {X=x,Y=y,Z=z,Walkable=true,BlocksSight=false};}
            public string ReadValue(long address,string type) {throw new NotSupportedException();}
            public ContainerUiSnapshot ContainerUi() {if(Ui==null)throw new InvalidOperationException("No UI fixture");return Ui;}
            public UiWidgetSnapshot GroundUi() {if(Ground==null)throw new InvalidOperationException("No map fixture");return Ground;}
            public Size ClientSize {get {return new Size(800,600);}}
            public void Check() {}
            public bool TryCancelWalk() {Events.Add("cancel");if(CancelAllowed)TargetId=0;return CancelAllowed;}
            public void Key(string key,int hold,CancellationToken token) {token.ThrowIfCancellationRequested();Events.Add(key);if(AfterKey!=null)AfterKey(key);}
            public void Click(int x,int y,string button,CancellationToken token) {token.ThrowIfCancellationRequested();Events.Add(button+":"+x+","+y);if(AfterClick!=null)AfterClick();}
            public void RuneClick(int x,int y,string button,CancellationToken token) {Click(x,y,button,token);}
            public bool CanVerifyClicks {get{return true;}}
            public void ClickVerified(Point point,VerifiedClickKind kind,Action verify,CancellationToken token) {
                Native.ClickGesture(point,delegate(Point p){if(BeforeClickPress!=null)BeforeClickPress(kind);},delegate{},
                    delegate(bool complete){if(complete)Click(point.X,point.Y,VerifiedInput.Button(kind),token);},delegate{},Check,delegate{},delegate(Point p){},delegate(int ms){},token,VerifiedInput.HoldMs(kind),verify);
            }
            public bool Drag(int x,int y,int tx,int ty,Func<bool> validate,CancellationToken token) {token.ThrowIfCancellationRequested();if(!validate())return false;Events.Add("drag");return true;}
        }
        const string Setup="World.runeHealing(true,{runeX=700,runeY=150,selfX=400,selfY=300,width=800,height=600},65,1250,40); ";
        static RuneHealingSettings Rune() {return new RuneHealingSettings {RuneX=700,RuneY=150,SelfX=400,SelfY=300,Width=800,Height=600};}
        static UiWidgetSnapshot Map() {
            var root=new UiWidgetSnapshot {Id="root",Bounds=new Rectangle(0,0,800,600),PaddingBounds=new Rectangle(0,0,800,600),Visible=true,Enabled=true};
            root.Children.Add(new UiWidgetSnapshot {Id="gameMapPanel",Bounds=new Rectangle(100,50,600,500),PaddingBounds=new Rectangle(100,50,600,500),Visible=true,Enabled=true,IsMap=true,Address=10});return root;
        }
        static ContainerUiWindow RuneWindow(int id,int x) {
            var item=new ContainerItem {Id=3160,Count=12,Slot=2,Instance="rune"+id};
            var container=new ContainerSnapshot {Id=id,ItemId=2854,Name="Backpack",Instance="bag"+id,ItemInstance="root"+id,FirstIndex=0,Capacity=4,TotalSize=1,Items=new[]{item}};
            var window=new ContainerUiWindow {Container=container,IdentityMatched=true,Bounds=new Rectangle(x-10,80,160,90),ContentBounds=new Rectangle(x-10,80,160,90)};
            for(int i=0;i<4;i++)window.Slots.Add(new ContainerUiSlot {Slot=i,ItemId=i==2 ? 3160 : 0,Count=i==2 ? 12 : 0,Bounds=new Rectangle(x+i*34,100,30,30),IdentityMatched=true,Visible=true,Unobstructed=true});
            return window;
        }
        static RuneHealingSettings DynamicRune(int containerId=5) {return new RuneHealingSettings {RuneX=783,RuneY=115,SelfX=400,SelfY=300,Width=800,Height=600,RuneItemId=3160,RuneContainerId=containerId,RuneContainerType=2854,RuneContainerName="Backpack",RuneSlot=2,AutoSelf=true};}
        static void Check(bool value,string message) {if(!value)throw new Exception(message);Console.WriteLine("PASS: "+message);}
        public static void ProtectiveHold(string root)
        {
            foreach(bool recover in new[]{false,true}) {
                var f=new Fixture {Health=30,TargetId=0};int heals=0;
                using(var stopped=new CancellationTokenSource()) {
                    stopped.CancelAfter(6000);
                    bool cancelled=false;
                    var runner=new Runner(f,delegate(string message) {
                        if(!message.StartsWith("Heilung:"))return;
                        if(++heals<3)return;
                        if(recover)f.Health=100;else stopped.Cancel();
                    },new CaveConfig(),f,Runner.LoadHuntLibrary(root));
                    try {runner.Run("Hunt.run({route={{x=100,y=100,z=7}}})",stopped.Token);}
                    catch(OperationCanceledException) {cancelled=true;}
                    Check(heals==3 && cancelled!=recover && f.Events.Count==3 && f.Events.TrueForAll(e=>e=="2"),
                        recover ? "critical hold keeps healing beyond 1.5 seconds and completes the route after observed recovery" :
                        "sustained critical HP keeps healing beyond 1.5 seconds, sends no offense/movement and still honors Stop");
                }
            }
        }
        public static void Run()
        {
            MouseSafetyTests.Run();
            {
                var test=new Fixture {Health=60};long clock=0;
                var runeGuard=new HealingController(test,test,()=>clock,delegate{},"",50,1250,Rune());
                runeGuard.Check(test.Player(),CancellationToken.None);
                Check(runeGuard.BlocksCast && !runeGuard.BlocksMovement && !runeGuard.BlocksSpells && test.Events.Count==0,
                    "60% reserves a 50% rune without premature healing or stopping movement");
                test.Health=95;runeGuard.Check(test.Player(),CancellationToken.None);
                Check(!runeGuard.BlocksCast,"healthy player can cast");
                clock=100;test.Health=84;runeGuard.Check(test.Player(),CancellationToken.None);
                clock=350;test.Health=73;runeGuard.Check(test.Player(),CancellationToken.None);
                Check(runeGuard.BlocksCast,"two recent hits reserve the shared cooldown above the fixed buffer");
                clock=1350;runeGuard.Check(test.Player(),CancellationToken.None);
                Check(!runeGuard.BlocksCast,"old hits age out and offense resumes");
                test.Health=49;runeGuard.Check(test.Player(),CancellationToken.None);
                Check(runeGuard.Uses==1 && runeGuard.BlocksCast,"crossing threshold still triggers immediate rune use");
                var lateDrop=new Fixture {HasTarget=true};
                lateDrop.BeforeTileRead=delegate {lateDrop.Health=74;};
                new Runner(lateDrop,delegate{},new CaveConfig(),lateDrop).Run(Setup+"assert(not World.cast('F',17,3))",CancellationToken.None);
                Check(lateDrop.TileReads>0 && lateDrop.Events.Count==0,"HP drop during target validation suppresses the damage key");
                var near=new Fixture {Health=75};
                new Runner(near,delegate(string msg){if(msg=="hit")near.Health=64;},new CaveConfig(),near)
                    .Run(Setup+"assert(not World.cast('F'));bot.log('hit');assert(not World.cast('F'))",CancellationToken.None);
                Check(String.Join("|",near.Events.ToArray())=="right:700,150|left:400,300","reserved cooldown remains available for the next hit");
            }
            var walkingFixture=new Fixture {Walking=true,Ground=Map(),Ui=new ContainerUiSnapshot {ClientBounds=new Rectangle(0,0,800,600)}};walkingFixture.Ui.Windows.Add(RuneWindow(5,600));var walkingRune=DynamicRune();walkingRune.AllowWalking=true;Check(walkingRune.Use(walkingFixture,walkingFixture,CancellationToken.None)&&walkingFixture.Events.Contains("left:400,300")&&!walkingFixture.Events.Contains("cancel"),"opt-in walking UH uses live map centre without cancelling movement");walkingFixture.Events.Clear();walkingRune.AllowWalking=false;Check(!walkingRune.Use(walkingFixture,walkingFixture,CancellationToken.None)&&walkingFixture.Events.Count==0,"stationary-only rune use remains the default");
            foreach(var kind in new[]{VerifiedClickKind.RuneUse,VerifiedClickKind.RuneSelf}) {
                var late=new Fixture {Health=60};late.BeforeClickPress=delegate(VerifiedClickKind action){if(action==kind)late.Walking=true;};
                var guarded=new RuneGuardSink(late,delegate{return Rune();},delegate{});
                Check(!Rune().Use(late,guarded,CancellationToken.None) && !late.Events.Contains("left:400,300"),"movement during positioning aborts "+kind+" before a stale click");
                Check(kind==VerifiedClickKind.RuneUse ? late.Events.Count==0 && late.TargetId==17 : late.Events.Contains("cancel"),"only an already-armed rune cursor needs cleanup; rejecting the initial press preserves attack focus");
            }
            var directions=new[]{new Point(0,-1),new Point(1,0),new Point(0,1),new Point(-1,0),new Point(1,-1),new Point(1,1),new Point(-1,1),new Point(-1,-1)};
            for(int direction=0;direction<8;direction++)foreach(int phase in new[]{-32,-16,0,16,32}){
                walkingFixture.Events.Clear();walkingFixture.WalkDirection=direction;walkingFixture.WalkX=phase;walkingFixture.WalkY=phase;walkingFixture.HasOffset=true;walkingRune.AllowWalking=true;walkingRune.MovingTilePitch=64;
                var expected=new Point(400+directions[direction].X*64,300+directions[direction].Y*64);
                Check(walkingRune.Use(walkingFixture,walkingFixture,CancellationToken.None)&&walkingFixture.Events.Contains("left:"+expected.X+","+expected.Y),"walking UH aims ahead in direction "+direction+" across animation phase "+phase);
            }
            walkingFixture.Walking=false;walkingFixture.WalkX=32;walkingFixture.WalkY=32;walkingFixture.Events.Clear();Check(walkingRune.Use(walkingFixture,walkingFixture,CancellationToken.None)&&walkingFixture.Events.Contains("left:400,300"),"UH returns to centre when walking stops despite residual offsets");
            walkingFixture.Walking=true;walkingFixture.WalkDirection=99;walkingFixture.Events.Clear();Check(!walkingRune.Use(walkingFixture,walkingFixture,CancellationToken.None)&&!walkingFixture.Events.Exists(e=>e.StartsWith("left:")),"invalid direction aborts the moving self click");
            walkingFixture.WalkDirection=1;walkingFixture.Events.Clear();walkingFixture.BeforeClickPress=delegate(VerifiedClickKind kind){if(kind==VerifiedClickKind.RuneSelfMoving)walkingFixture.WalkDirection=3;};Check(!walkingRune.Use(walkingFixture,walkingFixture,CancellationToken.None)&&!walkingFixture.Events.Exists(e=>e.StartsWith("left:")),"turning during positioning rejects a stale forward click");walkingFixture.BeforeClickPress=null;
            var f=new Fixture();long now=0;
            var healer=new HealingController(f,f,delegate {return now;},delegate{},"",65,1250,Rune());
            healer.Check(CancellationToken.None);healer.SpellSent();f.Health=60;
            now=100;healer.Check(f.Player(),CancellationToken.None);
            Check(healer.BlocksSpells && !healer.BlocksMovement && f.Events.Count==0,"low HP reserves healing while the shared spell cooldown still permits retreat");
            now=999;healer.Check(f.Player(),CancellationToken.None);
            Check(f.Events.Count==0,"no rune input is wasted before the attack spell's one-second cooldown expires");
            now=1000;healer.Check(f.Player(),CancellationToken.None);
            Check(String.Join("|",f.Events.ToArray())=="right:700,150|left:400,300" && healer.BlocksSpells,"rune healing wins as soon as the shared cooldown expires");
            f.Health=100;now=2250;healer.Check(f.Player(),CancellationToken.None);
            Check(!healer.BlocksSpells,"attack spells are released after HP recovery and the healing cooldown");

            f=new Fixture();var fresh=f;
            new Runner(f,delegate(string message) {if(message=="drop")fresh.Health=60;},new CaveConfig(),f).Run(Setup+"bot.log('drop'); assert(not World.cast('F'))",CancellationToken.None);
            Check(String.Join("|",f.Events.ToArray())=="right:700,150|left:400,300","runtime fresh HP check heals instead of sending an already planned attack spell");
            f=new Fixture();
            new Runner(f,delegate{},new CaveConfig(),f).Run(Setup+"assert(World.cast('F')); assert(not World.cast('F')); assert(not World.cast('^'))",CancellationToken.None);
            Check(String.Join("|",f.Events.ToArray())=="F","runtime records attack cooldown and blocks further attack/light spells during it");

            foreach(bool configuredHealing in new[]{false,true}) {
                f=new Fixture();fresh=f;bool stopped=false;
                try {
                    new Runner(f,delegate(string message){if(message=="death")fresh.Health=0;},new CaveConfig(),f).Run(
                        (configuredHealing ? Setup : "")+"bot.log('death'); World.cast('F')",CancellationToken.None);
                } catch(PlayerSafetyException) {stopped=true;}
                Check(stopped && f.Events.Count==0,"a death after planning stops the pending spell with healing "+(configuredHealing?"enabled":"disabled"));
            }
            f=new Fixture {Health=35};
            new Runner(f,delegate{},new CaveConfig(),f).Run("World.healing(true,'F1',30,1000,40);assert(not World.cast('F'))",CancellationToken.None);
            Check(f.Events.Count==0,"critical HP blocks a pending offensive spell even when its configured healing threshold is lower");
            f=new Fixture();fresh=f;f.BeforeWorldRead=delegate{fresh.Health=0;};bool acquisitionStopped=false;
            try {
                new Runner(f,delegate{},new CaveConfig(),f) {PreciseTargeting=true}.Run(Setup+
                    "World.acquireTarget({id=17,name='Minotaur',x=102,y=100,z=7},{width=800,height=600,cx=400,cy=300,step=32},3,{17})",CancellationToken.None);
            } catch(PlayerSafetyException) {acquisitionStopped=true;}
            Check(acquisitionStopped && f.Events.Count==0,"keyboard acquisition checks fresh world HP despite the healing poll cache");
            f=new Fixture {HasTarget=true,TargetId=99};fresh=f;
            f.AfterKey=delegate(string key){if(key=="COMMA"){fresh.TargetId=0;fresh.Health=0;}};
            acquisitionStopped=false;
            try {FastTargeting.Try(f,f,f,17,"Minotaur",3,new HashSet<uint>{17},delegate{return 0;},delegate{},CancellationToken.None,
                delegate(PlayerSnapshot player){PlayerSafety.RequireAlive(player);return player.Health*100/player.MaxHealth>=40;});}
            catch(PlayerSafetyException) {acquisitionStopped=true;}
            Check(acquisitionStopped && String.Join("|",f.Events.ToArray())=="COMMA","death after clearing an old target prevents the pending SPACE attack");
            foreach(bool configuredHealing in new[]{false,true}) {
                f=new Fixture {HasTarget=true};fresh=f;
                f.BeforeWorldRead=delegate{fresh.Health=0;};bool stopped=false;
                try {new Runner(f,delegate{},new CaveConfig(),f).Run((configuredHealing?Setup:"")+"World.cast('F',17,3)",CancellationToken.None);}
                catch(PlayerSafetyException) {stopped=true;}
                Check(stopped && f.Events.Count==0,"the final spell-target world read stops a newly observed death with healing "+(configuredHealing?"enabled":"disabled"));
            }
            foreach(bool atPress in new[]{false,true}) {
                f=new Fixture {HasTarget=true,TargetId=0,Ground=Map()};fresh=f;bool stopped=false;
                if(atPress)f.BeforeClickPress=delegate(VerifiedClickKind kind){if(kind==VerifiedClickKind.TargetAttack)fresh.Health=0;};
                else f.BeforeWorldRead=delegate{fresh.Health=0;};
                try {
                    new Runner(f,delegate{},new CaveConfig(),f) {PreciseTargeting=true}.Run(
                        "World.selectTarget({id=17,name='Minotaur',x=102,y=100,z=7},{width=800,height=600,cx=400,cy=300,step=32},3)",CancellationToken.None);
                } catch(PlayerSafetyException) {stopped=true;}
                Check(stopped && f.Events.Count==0,"exact target selection propagates death instead of treating it as a UI retry "+(atPress?"at mouse press":"at initial observation"));
            }
            f=new Fixture {Ground=Map()};fresh=f;bool selfClickStopped=false;
            try {new Runner(f,delegate(string message){if(message=="death")fresh.Health=0;},new CaveConfig(),f).Run("bot.log('death');World.rightClickPlayer()",CancellationToken.None);}
            catch(PlayerSafetyException) {selfClickStopped=true;}
            Check(selfClickStopped && f.Events.Count==0,"right-click floor transition propagates death instead of treating it as a UI retry");
            foreach(double invalid in new[]{-1d,101d,Double.NaN,Double.PositiveInfinity}) {
                f=new Fixture {Health=invalid};bool stopped=false;
                try {new HealingController(f,f,delegate{return 0;},delegate{},"F1",65,1000).Check(CancellationToken.None);}
                catch(PlayerSafetyException) {stopped=true;}
                Check(stopped && f.Events.Count==0,"unusable HP "+invalid+" cannot release healing priority or send input");
            }
            foreach(bool terrainFailure in new[]{false,true}) {
                f=new Fixture();fresh=f;
                f.BeforeTileRead=delegate {
                    if(fresh.TileReads!=(terrainFailure?1:221))return;
                    fresh.Health=60;
                    if(terrainFailure)throw new InvalidOperationException("Changed tile fixture");
                    fresh.X++;
                };
                f.BeforeWorldRead=delegate {
                    if(fresh.WorldReads==2 && !fresh.Events.Contains("left:400,300"))throw new Exception("Map retry began before critical HP was handled.");
                };
                new Runner(f,delegate{},new CaveConfig(),f).Run(Setup+"World.state()",CancellationToken.None);
                Check(f.WorldReads==2 && f.Events.Contains("left:400,300"),terrainFailure ?
                    "terrain-read failure checks fresh HP and heals before retrying the map" :
                    "movement-invalidated terrain still handles the final critical HP before retry");
            }
            f=new Fixture();fresh=f;f.BeforeTileRead=delegate {if(fresh.TileReads==221){fresh.Health=0;fresh.X++;}};
            bool deathStopped=false;
            try {new Runner(f,delegate{},new CaveConfig(),f).Run("World.state()",CancellationToken.None);}
            catch(PlayerSafetyException) {deathStopped=true;}
            Check(deathStopped && f.WorldReads==1 && f.Events.Count==0,"death during a moving map read stops immediately without terrain retry or input");

            f=new Fixture {Health=60,Walking=true};
            Check(!Rune().Use(f,f,CancellationToken.None) && f.Events.Count==0,"rune use waits for a stable player before cursor cleanup");
            f=new Fixture {Health=60,CancelAllowed=false};
            var repeatedRune=Rune();
            Check(repeatedRune.Use(f,f,CancellationToken.None) && repeatedRune.Use(f,f,CancellationToken.None) && f.TargetId==17 && !f.Events.Contains("cancel"),"normal repeated rune healing preserves selected target without ESC cleanup");
            f=new Fixture {Health=60};
            using(var cancel=new CancellationTokenSource()) {
                cancel.Cancel();bool rejected=false;
                try {Rune().Use(f,f,cancel.Token);} catch(OperationCanceledException) {rejected=true;}
                Check(rejected && f.Events.Count==0,"stop before rune use prevents all input");
            }
            f=new Fixture {Health=60,CancelAllowed=false};var interruptedRune=Rune();var interrupted=f;
            f.AfterClick=delegate{interrupted.Walking=true;};
            Check(!interruptedRune.Use(f,f,CancellationToken.None) && String.Join("|",f.Events.ToArray())=="right:700,150|cancel","aborted rune use attempts cursor cleanup and never sends the self click");
            f.Walking=false;f.AfterClick=null;f.Events.Clear();
            Check(!interruptedRune.Use(f,f,CancellationToken.None) && String.Join("|",f.Events.ToArray())=="cancel","failed cleanup is remembered and blocks the next rune click until cleared");
            f.CancelAllowed=true;f.Events.Clear();
            Check(interruptedRune.Use(f,f,CancellationToken.None) && String.Join("|",f.Events.ToArray())=="cancel|right:700,150|left:400,300","successful recovery cleanup permits a fresh rune gesture");

            f=new Fixture();var rune=Rune();var guard=new RuneGuardSink(f,delegate {return rune;},delegate{});
            Check(!guard.Drag(700,150,400,300,delegate {return true;},CancellationToken.None) &&
                !guard.Drag(718,168,400,300,delegate {return true;},CancellationToken.None) &&
                !guard.Drag(400,300,700,150,delegate {return true;},CancellationToken.None) && f.Events.Count==0,
                "rune-slot drag sources, nearby slot pixels and overlapping destinations produce no mouse input");
            bool blocked=false;try {guard.Click(700,150,"left",CancellationToken.None);} catch(InvalidOperationException) {blocked=true;}
            Check(blocked && f.Events.Count==0,"ordinary left clicks cannot pick up the protected rune");
            blocked=false;try {guard.LootClick(700,150,CancellationToken.None);} catch(InvalidOperationException) {blocked=true;}
            Check(blocked && f.Events.Count==0,"a miscalibrated corpse click cannot arm the healing rune");
            foreach(var wrong in new[]{"left","RIGHT","invalid"}) {
                blocked=false;try{guard.RuneClick(700,150,wrong,CancellationToken.None);}catch(InvalidOperationException){blocked=true;}
                Check(blocked && f.Events.Count==0,"rune slot rejects unexpected button "+wrong);
            }
            blocked=false;try{guard.RuneClick(600,150,"right",CancellationToken.None);}catch(InvalidOperationException){blocked=true;}
            Check(blocked && f.Events.Count==0,"rune use cannot right-click a different inventory position");
            blocked=false;try{guard.RuneClick(600,150,"left",CancellationToken.None);}catch(InvalidOperationException){blocked=true;}
            Check(blocked && f.Events.Count==0,"healing self-click is restricted to its calibrated target");
            Check(guard.Drag(432,300,400,300,delegate {return true;},CancellationToken.None),"ordinary corpse drags away from the rune remain available");
            f.Events.Clear();
            var pause=new PauseSession(delegate {return true;},delegate {return false;},delegate{});
            guard=new RuneGuardSink(new PausableSink(f,pause),delegate {return rune;},delegate{});
            f.Health=60;
            Check(rune.Use(f,guard,CancellationToken.None) && String.Join("|",f.Events.ToArray())=="right:700,150|left:400,300","protected and pausable rune input retains right-use and left-target order without ESC or any drag");

            var dynamicFixture=new Fixture {Health=60,Ground=Map(),Ui=new ContainerUiSnapshot {ClientBounds=new Rectangle(0,0,800,600)}};
            dynamicFixture.Ui.Windows.Add(RuneWindow(5,620));
            var captured=RuneHealingSettings.Capture(dynamicFixture.Ui,dynamicFixture.Ground,new Point(693,115));
            Check(captured.Dynamic && captured.RuneItemId==3160 && captured.RuneContainerId==5 && captured.RuneSlot==2 && captured.RuneX==703 && captured.SelfX==400 && captured.SelfY==300,"F10 capture binds the hovered item identity and derives self from the live map centre");
            var dynamicRune=DynamicRune();var dynamicGuard=new RuneGuardSink(dynamicFixture,delegate{return dynamicRune;},delegate{});
            Check(dynamicRune.Use(dynamicFixture,dynamicGuard,CancellationToken.None) && String.Join("|",dynamicFixture.Events.ToArray())=="right:703,115|left:400,300","dynamic rune use resolves the current item slot and automatic self target");
            Check(dynamicRune.LastTiming.Contains("verifySlot=") && dynamicRune.LastTiming.Contains("verifySelf=") &&
                dynamicRune.LastTiming.Contains("armWait="),"rune timing separates both verifications and the remaining arm wait");
            Check(VerifiedInput.HoldMs(VerifiedClickKind.RuneUse,true)==40 && VerifiedInput.HoldMs(VerifiedClickKind.RuneSelf,true)==35 &&
                VerifiedInput.HoldMs(VerifiedClickKind.TargetAttack,true)==VerifiedInput.HoldMs(VerifiedClickKind.TargetAttack),
                "virtual hunt reduces rune holds by 50 ms without changing attack clicks");
            dynamicFixture.Events.Clear();
            int selfReads=0;
            dynamicRune.CalibrationValidator=delegate {if(++selfReads==2)throw new InvalidOperationException("map covered");};
            Check(!dynamicRune.Use(dynamicFixture,dynamicGuard,CancellationToken.None) && selfReads==2 &&
                String.Join("|",dynamicFixture.Events.ToArray())=="right:703,115|cancel" && dynamicRune.LastTiming==null,
                "changed map after arm-time preparation cancels before self click");
            dynamicRune.CalibrationValidator=null;
            dynamicFixture.TargetId=17; // The preceding simulated cursor cancellation clears attack focus.
            dynamicFixture.Events.Clear();dynamicFixture.Ui.Windows[0].Container.Id=7;dynamicRune.RuneContainerId=5;
            Check(dynamicRune.Use(dynamicFixture,dynamicGuard,CancellationToken.None) && dynamicRune.RuneContainerId==7 && dynamicFixture.Events[0]=="right:703,115","dynamic rune safely rebinds a uniquely matching reopened backpack");
            dynamicFixture.Events.Clear();dynamicFixture.BeforeClickPress=delegate(VerifiedClickKind kind){if(kind==VerifiedClickKind.RuneUse)dynamicFixture.Ui.Windows[0].Slots[2].Bounds.Offset(-34,0);};
            Check(!dynamicRune.Use(dynamicFixture,dynamicGuard,CancellationToken.None) && dynamicFixture.Events.Count==0 && dynamicFixture.TargetId==17,"rune slot movement during positioning cancels before mouse-down and preserves attack focus");
            dynamicFixture.BeforeClickPress=null;dynamicFixture.Ui.Windows.Add(RuneWindow(8,500));dynamicRune.RuneContainerId=99;
            Check(dynamicRune.Use(dynamicFixture,dynamicGuard,CancellationToken.None) && dynamicRune.RuneContainerId==7,"multiple rune backpacks select the lowest available window ID consistently");
            dynamicFixture.Events.Clear();dynamicFixture.Ui.Windows[0].Container.ItemId=2853;dynamicFixture.Ui.Windows[0].Container.Name="Bag";
            Check(dynamicRune.Use(dynamicFixture,dynamicGuard,CancellationToken.None)&&dynamicRune.RuneContainerId==7,"recorded healing rune works in a different backpack type and name");
            dynamicFixture.Events.Clear();dynamicFixture.Ui.Windows[0].Slots[2].ItemId=0;
            Check(dynamicRune.Use(dynamicFixture,dynamicGuard,CancellationToken.None)&&dynamicRune.RuneContainerId==8&&dynamicFixture.Events[0]=="right:583,115","depleted backpack falls back to another open backpack without recapturing");
            dynamicFixture.Events.Clear();dynamicFixture.Ui.Windows[0].Slots[2].ItemId=3160;
            Check(dynamicRune.Use(dynamicFixture,dynamicGuard,CancellationToken.None)&&dynamicRune.RuneContainerId==8,"current usable rune backpack stays preferred when another becomes available");
            dynamicFixture.Events.Clear();dynamicFixture.Ui.Windows[1].Container.Name="dead cyclops";
            Check(dynamicRune.Use(dynamicFixture,dynamicGuard,CancellationToken.None)&&dynamicRune.RuneContainerId==7,"rune search excludes corpse windows while considering all open backpacks");
            dynamicFixture.Events.Clear();dynamicFixture.Ui.Windows[0].Slots[2].Unobstructed=false;
            Check(!dynamicRune.Use(dynamicFixture,dynamicGuard,CancellationToken.None)&&dynamicFixture.Events.Count==0,"covered rune and corpse alternatives produce no input");
            dynamicFixture.BeforeClickPress=null;dynamicFixture.Ui.Windows.Clear();var replacementWindow=RuneWindow(5,620);dynamicFixture.Ui.Windows.Add(replacementWindow);
            replacementWindow.Slots[2].ItemId=0;replacementWindow.Slots[0].ItemId=3160;dynamicRune=DynamicRune();dynamicGuard=new RuneGuardSink(dynamicFixture,delegate{return dynamicRune;},delegate{});dynamicFixture.Events.Clear();
            Check(dynamicRune.Use(dynamicFixture,dynamicGuard,CancellationToken.None)&&dynamicRune.RuneSlot==0&&dynamicFixture.Events[0]=="right:635,115","depleted saved rune slot adopts another visible rune in the assigned backpack");
            dynamicFixture.Events.Clear();replacementWindow.Slots[0].Unobstructed=false;
            Check(!dynamicRune.Use(dynamicFixture,dynamicGuard,CancellationToken.None)&&dynamicFixture.Events.Count==0,"replacement rune must remain unobstructed");
            replacementWindow.Slots[0].Unobstructed=true;replacementWindow.Slots[0].ItemId=3152;
            Check(!dynamicRune.Use(dynamicFixture,dynamicGuard,CancellationToken.None)&&dynamicFixture.Events.Count==0,"replacement never substitutes a different rune type");
            Console.WriteLine("Healing safety tests passed; fake input only.");
        }
    }
}
