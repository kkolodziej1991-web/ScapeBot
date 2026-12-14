using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace LuaActions
{
    public static class WorldTests
    {
        public static void Benchmark(string root)
        {
            // Real waits, no input: compare the same process before/during a
            // scoped high-resolution timer. Report distributions, not promises.
            using(var precise=new ActionWaitScope()) {
                Console.WriteLine("High-resolution action timer available="+precise.Available);
                foreach(bool enabled in new[]{false,true}) {
                    precise.SetActive(enabled);
                    foreach(int delay in new[]{5,10,15}) {
                        var samples=new List<double>();
                        for(int i=0;i<48;i++) {var watch=System.Diagnostics.Stopwatch.StartNew();ActionWaitScope.Wait(delay,CancellationToken.None);samples.Add(watch.Elapsed.TotalMilliseconds);}
                        samples.Sort();Console.WriteLine("Timer precision="+enabled+", requested="+delay+" ms: median="+samples[24].ToString("F2",System.Globalization.CultureInfo.InvariantCulture)+" ms; p95="+samples[45].ToString("F2",System.Globalization.CultureInfo.InvariantCulture)+" ms");
                    }
                }
            }
            ContainerUiTests.Benchmark();
            var runner = new Runner(new DataOnlySink(), Console.WriteLine, new CaveConfig(), new Fake { TargetId = 0, MissingCorpse = true }, Runner.LoadHuntLibrary(root));
            runner.Run(File.ReadAllText(Path.Combine(root,"tests","adaptive-performance.lua")),CancellationToken.None);
            runner.Run(File.ReadAllText(Path.Combine(root,"tests","performance-hotpaths.lua")),CancellationToken.None);
            runner.Run(File.ReadAllText(Path.Combine(root,"tests","edge-performance.lua")),CancellationToken.None);
            runner.Run(File.ReadAllText(Path.Combine(root,"tests","navigation-performance.lua")),CancellationToken.None);
            runner.Run(File.ReadAllText(Path.Combine(root,"tests","route-cache-performance.lua")),CancellationToken.None);
            runner.Run(@"local w={player={x=100,y=100,z=7,health=245,maxHealth=245,mana=800},targetId=0,tiles={},creatures={}}
local bodies={}
for y=95,105 do for x=93,107 do
 local t={x=x,y=y,z=7,walkable=true,blocksSight=false,items={}};w.tiles[#w.tiles+1]=t
 if x>=102 and #bodies<32 then local c={x=x,y=y,z=7,id=123,instance='dense'..(#bodies+1),expires=100000};bodies[#bodies+1]=c;t.items={{id=123,instance=c.instance,corpse=true}} end
end end
for _,strict in ipairs({false,true}) do
 local p={loot={enabled=true,mode='rightClick'},lootDistance=10,lootBeforeRoute=strict,route={{x=107,y=105,z=7}}};local samples={}
 for i=1,30 do local s=Hunt.session();for _,c in ipairs(bodies) do s.queue[#s.queue+1]=c end;local start=World.now();local a=Hunt.next(p,s,w,0);assert(a.kind=='step');samples[i]=World.now()-start end
 table.sort(samples);bot.log('32-corpse fixture, strict='..tostring(strict)..': median='..samples[15]..' ms; p95='..samples[29]..' ms')
end",CancellationToken.None);
            runner.Run(@"local w={player={x=100,y=100,z=7,health=245,maxHealth=245,mana=800},targetId=0,tiles={},creatures={},healingBlocksMovement=true}
local p={loot={enabled=true},route={{x=105,y=100,z=7}}};local s=Hunt.session();s.completedCorpses={}
for y=95,105 do for x=93,107 do
 local items={};for i=1,4 do local key=x..':'..y..':'..i;items[i]={id=18190,instance=key,container=true,knownCorpse=true};s.handled[key..':18190']=true
 s.completedCorpses[#s.completedCorpses+1]={x=x,y=y,z=7,id=18190,instance=key,looted=true,expires=600000,rememberUntil=3600000}
 end
 w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,items=items}
end end
for _,enabled in ipairs({false,true}) do
 p.loot.enabled=enabled;local samples={}
 for i=1,100 do local start=World.now();Hunt.next(p,s,w,i*250);assert(#s.queue==0);samples[i]=World.now()-start end
 table.sort(samples);bot.log('165 tiles / 660 handled corpse items, ground scan='..tostring(enabled)..': median='..samples[50]..' ms; p95='..samples[95]..' ms')
end",CancellationToken.None);
            runner.Run(@"World.healing(true); local w=World.state(); w.creatures={}
local p={targets={'Minotaur'},route={{x=111,y=104,z=7}},skin={enabled=false}}
local samples={}
for i=1,10 do
 local start=World.now(); Hunt.next(p,Hunt.session(),w,start); samples[i]=World.now()-start
end
table.sort(samples)
bot.log('Planner fixture: median='..samples[5]..' ms; max='..samples[10]..' ms')", CancellationToken.None);
            runner.Run(@"local w={player={x=100,y=100,z=7,health=245,maxHealth=245,mana=800},targetId=17,tiles={},creatures={}}
for y=95,105 do for x=93,107 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,blocksSight=false,items={}} end end
for i=1,12 do w.creatures[i]={id=16+i,name='Monster',kind='monster',healthPercent=100,removed=false,x=102+(i-1)%3,y=98+math.floor((i-1)/3),z=7} end
local p={experimentalKiting=true,kiteDistance=3,attackRange=6,route={{x=105,y=100,z=7}}}
local samples={}
for i=1,30 do local start=World.now(); Hunt.next(p,Hunt.session(),w,start); samples[i]=World.now()-start end
table.sort(samples)
bot.log('12-monster kiting fixture: median='..samples[15]..' ms; p95='..samples[29]..' ms; max='..samples[30]..' ms')",CancellationToken.None);
            runner.Run(@"local w={player={x=100,y=100,z=7,health=245,maxHealth=245,mana=800},targetId=17,tiles={},creatures={}}
for y=95,105 do for x=93,107 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,blocksSight=false,items={}} end end
for i=1,12 do w.creatures[i]={id=16+i,name='Monster',kind='monster',healthPercent=100,removed=false,x=104+(i-1)%3,y=98+math.floor((i-1)/3),z=7} end
local bodies={}
for i=1,3 do local c={x=102,y=100+i,z=7,id=123,instance='body'..i,expires=100000}; bodies[i]=c; for _,t in ipairs(w.tiles) do if t.x==c.x and t.y==c.y then t.items={{id=123,instance=c.instance,corpse=true}} end end end
local p={experimentalKiting=true,kiteDistance=3,attackRange=6,lootDistance=6,loot={enabled=true,mode='rightClick'},route={{x=107,y=100,z=7}}}
local samples={}
for i=1,30 do local s=Hunt.session(); s.queue={bodies[1],bodies[2],bodies[3]}; local start=World.now(); Hunt.next(p,s,w,start); samples[i]=World.now()-start end
table.sort(samples)
bot.log('Combat plus loot fixture: median='..samples[15]..' ms; p95='..samples[29]..' ms; max='..samples[30]..' ms')",CancellationToken.None);
        }
        sealed class Fake : IClientData, IWorldData, IMapData
        {
            public uint TargetId = 17;
            public bool MissingCorpse;
            public bool Covered;
            public bool SelfOnCorpse;
            public bool SmallBody;
            public bool Stacked;
            public bool CorpseOnTop, OtherOnTop;
            public bool NoCreatures;
            public int TileFailures, TileReads, WorldFailures;
            public bool InvalidTilePointer;
            public bool BlockDiagonalSides;
            public bool LavaDestination;
            public bool SightBlocked;
            public double Health=245, Mana=0;
            public int X=100, Y=100, Z=7;
            public bool Walking;
            public Action OnPlayerRead;
            public Action OnTileRead;
            public ClientInfo Info { get { return new ClientInfo(); } }
            public PlayerSnapshot Player() { if(OnPlayerRead!=null) OnPlayerRead();return new PlayerSnapshot { Name = "Fixture", X = X, Y = Y, Z = Z, Health = Health, MaxHealth = 245, Mana=Mana, Walking=Walking }; }
            public string ReadValue(long a, string t) { throw new NotSupportedException(); }
            public WorldSnapshot World() { if(WorldFailures>0) {WorldFailures--;throw new InvalidOperationException("Creature collection changed.");}return new WorldSnapshot { Player = Player(), TargetId = TargetId, Creatures = SelfOnCorpse ? new[]{new CreatureSnapshot {Id=99,Name="Fixture",Kind="self",X=X,Y=Y,Z=Z,HealthPercent=100}} : NoCreatures ? new CreatureSnapshot[0] : new[] { new CreatureSnapshot { Id = 17, Name = "Minotaur", Kind = "monster", X = Covered ? 101 : 102, Y = 100, Z = 7, HealthPercent = 80 } } }; }
            public TileSnapshot Tile(int x, int y, int z) {
                TileReads++;
                if(OnTileRead!=null)OnTileRead();
                if (TileFailures-- > 0) {
                    if (InvalidTilePointer) ClientData.ReadForAdapter(delegate(long a,int n) { throw new ArgumentOutOfRangeException("address","Ungueltiger Lesebereich."); },0,72,"Tile item");
                    throw new InvalidOperationException("Tile changed during read.");
                }
                bool blockedDiagonalSide=BlockDiagonalSides && ((x==101 && y==100) || (x==100 && y==99));
                var result = new TileSnapshot { X = x, Y = y, Z = z, Walkable = x != 99 && !blockedDiagonalSide, BlocksSight=false, Items = MissingCorpse ? new TileItem[0] : new[] { new TileItem { Id = 123, Instance = "ABCD", Corpse = !SmallBody, Container = SmallBody } } };
                if(LavaDestination && x==101 && y==100)result.Items=new[]{new TileItem {Id=22675}};
                if(SightBlocked&&x==101&&y==100){result.BlocksSight=true;result.Walkable=false;}
                if (Stacked && !MissingCorpse) result.Items=new[] { result.Items[0], new TileItem { Id=124,Instance="UPPER",Corpse=true,Container=true } };
                if (!MissingCorpse && CorpseOnTop) result.Items[0].DragTop=true;
                if (!MissingCorpse && Stacked && OtherOnTop) result.Items[1].DragTop=true;
                return result;
            }
        }
        sealed class BatchedMap : IClientData,IWorldData,IMapData,IMapObservationData {
            public readonly Fake Source=new Fake();public int BatchReads,Failures;
            public ClientInfo Info {get{return Source.Info;}}
            public PlayerSnapshot Player(){return Source.Player();}
            public string ReadValue(long address,string kind){return Source.ReadValue(address,kind);}
            public WorldSnapshot World(){return Source.World();}
            public TileSnapshot Tile(int x,int y,int z){throw new Exception("State scan bypassed batch observation.");}
            public TileSnapshot[] ReadArea(int left,int top,int right,int bottom,int z,CancellationToken token){
                BatchReads++;if(Failures-->0)throw new InvalidOperationException("Map block replaced during observation.");
                var tiles=new List<TileSnapshot>();for(int y=top;y<=bottom;y++)for(int x=left;x<=right;x++){token.ThrowIfCancellationRequested();tiles.Add(Source.Tile(x,y,z));}return tiles.ToArray();
            }
        }
        sealed class TargetMap : IClientData,IWorldData,IMapData,IGroundUiData {
            public readonly Fake Source=new Fake {TargetId=0};
            public readonly UiWidgetSnapshot Ui=GroundLootInputTests.Scene();
            public Action<WorldSnapshot> OnWorld;
            public ClientInfo Info {get{return Source.Info;}}
            public PlayerSnapshot Player(){return Source.Player();}
            public WorldSnapshot World(){var w=Source.World();if(OnWorld!=null)OnWorld(w);return w;}
            public TileSnapshot Tile(int x,int y,int z){return Source.Tile(x,y,z);}
            public string ReadValue(long address,string kind){return Source.ReadValue(address,kind);}
            public UiWidgetSnapshot GroundUi(){return Ui;}
        }
        static void ExactSelectionTests(string root) {
            const string target="{id=17,name='Minotaur',x=102,y=100,z=7}";
            const string view="{width=800,height=600,cx=400,cy=300,step=32}";
            foreach(string scenario in new[]{"success","already","wall","moves","new-wall","covered","centre-covered","shifted-map","moved-target","map-unavailable","already-before-press","player","ambiguous","moves-after-press","wall-after-press"}) {
                var data=new TargetMap();var sink=new ContainerInputTests.Fixture();
                sink.OnClick=delegate(System.Drawing.Point point,string button){int expectedX=scenario=="shifted-map"?504:scenario=="moved-target"?496:464;if(point!=new System.Drawing.Point(expectedX,300)||button!="right")throw new Exception("Wrong exact monster click.");data.Source.TargetId=17;};
                if(scenario=="already")data.Source.TargetId=17;
                if(scenario=="wall")data.Source.SightBlocked=true;
                if(scenario=="moves")sink.BeforeClickPress=delegate{data.Source.X=101;};
                if(scenario=="new-wall")sink.BeforeClickPress=delegate{data.Source.SightBlocked=true;};
                if(scenario=="moves-after-press")sink.AfterClickPress=delegate{data.Source.X=101;};
                if(scenario=="wall-after-press")sink.AfterClickPress=delegate{data.Source.SightBlocked=true;};
                if(scenario=="already-before-press")sink.BeforeClickPress=delegate{data.Source.TargetId=17;};
                if(scenario=="covered")sink.BeforeClickPress=delegate{data.Ui.Children.Add(new UiWidgetSnapshot {Id="popup",Bounds=new System.Drawing.Rectangle(450,285,30,30),PaddingBounds=new System.Drawing.Rectangle(450,285,30,30),Visible=true,Enabled=true});};
                if(scenario=="centre-covered")data.Ui.Children.Add(new UiWidgetSnapshot {Id="centre-overlay",Bounds=new System.Drawing.Rectangle(385,285,30,30),PaddingBounds=new System.Drawing.Rectangle(385,285,30,30),Visible=true,Enabled=true});
                if(scenario=="shifted-map"){data.Ui.Children[0].Bounds.Offset(40,0);data.Ui.Children[0].PaddingBounds.Offset(40,0);}
                if(scenario=="moved-target")data.OnWorld=w=>w.Creatures[0].X=103;
                if(scenario=="map-unavailable")data.Ui.Children[0].Visible=false;
                if(scenario=="player")data.OnWorld=w=>w.Creatures[0].Kind="player";
                if(scenario=="ambiguous")data.OnWorld=w=>w.Creatures=new[]{w.Creatures[0],new CreatureSnapshot {Id=18,Name="Other",Kind="monster",HealthPercent=100,X=102,Y=100,Z=7}};
                bool clicked=scenario=="success"||scenario=="centre-covered"||scenario=="shifted-map"||scenario=="moved-target";
                bool expected=clicked||scenario=="already";
                new Runner(sink,delegate{},new CaveConfig(),data,Runner.LoadHuntLibrary(root)) {PreciseTargeting=true}.Run("assert(World.selectTarget("+target+","+view+",6)=="+(expected?"true":"false")+")",CancellationToken.None);
                if(sink.ClickPresses!=(clicked||scenario.EndsWith("after-press")?1:0)||sink.Clicks!=(clicked?1:0))throw new Exception("Exact selection input guard failed: "+scenario);
                Console.WriteLine("PASS: exact selection "+scenario+" preserves identity, sight, map and no-toggle guards");
            }
            var blocked=new Fake {SightBlocked=true,Mana=200};var spellInput=new WindowSink();
            new Runner(spellInput,delegate{},new CaveConfig(),blocked,Runner.LoadHuntLibrary(root)).Run("assert(not World.cast('F',17,6))",CancellationToken.None);
            if(spellInput.Actions.Count!=0)throw new Exception("Blocked spell still sent an attack key.");
            Console.WriteLine("PASS: cast input rechecks fresh line of sight and skips wall-blocked targets");
        }
        static void PendingSelectionTests(string root) {
            var data=new TargetMap();var pending=new PendingTargetSelection();var messages=new List<string>();
            Action<string> log=messages.Add;
            pending.Sent(17,"Minotaur",0);
            for(int time=0;time<250;time+=5)if(!pending.Wait(17,"Minotaur",7,data.World(),time,log))throw new Exception("Unconfirmed selection must wait before another input.");
            if(messages.Count!=0||pending.Wait(17,"Minotaur",7,data.World(),250,log)||messages.Count!=1)throw new Exception("Confirmation timeout must report the observed selected ID.");
            pending.Wait(17,"Minotaur",7,data.World(),251,log);
            if(messages.Count!=1||!messages[0].Contains("observed selected ID 0"))throw new Exception("Timeout must be logged once per sent attempt.");
            pending.Sent(17,"Minotaur",250);
            if(!pending.Wait(17,"Minotaur",7,data.World(),749,log)||pending.Wait(17,"Minotaur",7,data.World(),750,log))throw new Exception("Second unconfirmed attempt needs a 500 ms acknowledgement window.");
            pending.Sent(17,"Minotaur",750);
            if(!pending.Wait(17,"Minotaur",7,data.World(),1749,log)||pending.Wait(17,"Minotaur",7,data.World(),1750,log))throw new Exception("Persistent failure must back off to a bounded one-second window.");
            data.Source.TargetId=17;
            if(pending.Wait(17,"Minotaur",7,data.World(),1751,log)||pending.Active)throw new Exception("Observed selection must clear the pending retry immediately.");
            data.Source.TargetId=0;pending.Sent(17,"Minotaur",1800);
            if(!pending.Wait(17,"Minotaur",7,data.World(),2049,log)||pending.Wait(17,"Minotaur",7,data.World(),2050,log))throw new Exception("Confirmed selection must reset the failure backoff.");
            Console.WriteLine("PASS: delayed target confirmation suppresses repeated input; persistent failures back off and log observed IDs without claiming success");
            foreach(string change in new[]{"candidate","floor","dead","removed","missing","name"}) {
                data=new TargetMap();pending=new PendingTargetSelection();pending.Sent(17,"Minotaur",0);
                var world=data.World();uint wanted=17;string name="Minotaur";int z=7;
                if(change=="candidate")wanted=18;
                if(change=="floor"){world.Player.Z=8;z=8;}
                if(change=="dead")world.Creatures[0].HealthPercent=0;
                if(change=="removed")world.Creatures[0].Removed=true;
                if(change=="missing")world.Creatures=new CreatureSnapshot[0];
                if(change=="name")name="Other";
                if(pending.Wait(wanted,name,z,world,10,log)||pending.Active)throw new Exception("Stale selection wait retained after "+change);
            }
            Console.WriteLine("PASS: changed candidate, floor, death, removal or identity clears stale selection waits");
            data=new TargetMap();var sink=new ContainerInputTests.Fixture();sink.OnClick=delegate{};
            var runner=new Runner(sink,delegate{},new CaveConfig(),data,Runner.LoadHuntLibrary(root)) {PreciseTargeting=true};
            const string target="{id=17,name='Minotaur',x=102,y=100,z=7}";
            const string view="{width=800,height=600,cx=400,cy=300,step=32}";
            string selection=target+","+view+",6";
            runner.Run("assert(World.selectTarget("+selection+")); for i=1,5 do assert(World.acquireTarget("+selection+")); assert(World.selectTarget("+selection+")); end",CancellationToken.None);
            if(sink.Clicks!=1||sink.ClickPresses!=1)throw new Exception("Runner sent repeated clicks before selected-ID acknowledgement.");
            data.Source.TargetId=17;
            runner.Run("assert(World.acquireTarget("+selection+")==17); assert(World.selectTarget("+selection+"))",CancellationToken.None);
            if(sink.Clicks!=1)throw new Exception("Confirmed target was toggled by another click.");
            Console.WriteLine("PASS: actual acquireTarget/selectTarget dispatch sends one click while awaiting confirmation and keeps an acknowledged target selected");
        }
        static void FastSelectionTests() {
            {
                var data=new Fake();var baseline=data.World();long time=0;int checks=0;
                FastTargeting.ObserveWait(40,baseline,delegate{var w=data.World();if(time>=3)w.Creatures[0].HealthPercent=0;return w;},delegate{checks++;},delegate{return time;},delegate(int ms,CancellationToken token){time+=ms;},CancellationToken.None);
                if(time!=5||checks!=2)throw new Exception("Target death did not interrupt the combat wait at its next observation.");
                Console.WriteLine("PASS: target death at 3 ms interrupts a 40 ms wait at 5 ms (8x shorter programmed wait)");
                time=0;FastTargeting.ObserveWait(17,baseline,data.World,delegate{},delegate{return time;},delegate(int ms,CancellationToken token){time+=ms;},CancellationToken.None);
                if(time!=17)throw new Exception("Unchanged combat skipped its bounded wait.");
                foreach(Action<WorldSnapshot> change in new Action<WorldSnapshot>[] {
                    w=>w.Player.Health--,w=>w.Player.Mana--,w=>w.Player.Walking=!w.Player.Walking,
                    w=>w.Creatures[0].X++,w=>w.Creatures[0].HealthPercent--,w=>w.TargetId++,
                    w=>w.Creatures=new CreatureSnapshot[0]
                }) {
                    time=0;
                    FastTargeting.ObserveWait(40,baseline,delegate{var w=data.World();if(time>=7)change(w);return w;},
                        delegate{},delegate{return time;},delegate(int ms,CancellationToken token){time+=ms;},CancellationToken.None);
                    if(time!=10)throw new Exception("Combat change failed to wake the next observation.");
                }
                Console.WriteLine("PASS: movement, vitals, damage and target changes wake the planner on the next poll");
                using(var stop=new CancellationTokenSource()){stop.Cancel();bool cancelled=false;try{FastTargeting.ObserveWait(40,baseline,data.World,delegate{},delegate{return time;},delegate{},stop.Token);}catch(OperationCanceledException){cancelled=true;}if(!cancelled)throw new Exception("Combat wait ignored stop.");}
                Console.WriteLine("PASS: combat observation waits retain unchanged-scene deadlines and cancellation");
            }
            {
                var map=new TargetMap();var w=map.World();
                var mob=w.Creatures[0];mob.X=w.Player.X+1;mob.Y=w.Player.Y;
                Func<bool> eligible=()=>FastTargeting.CanAttackOnPass(w,map,mob.Id,mob.Name);
                w.Player.Walking=true;
                if(!eligible())throw new Exception("Adjacent attack unavailable during approach");
                w.TargetId=99;
                if(eligible())throw new Exception("Optional attack would replace an active target");
                w.TargetId=0;w.Player.Walking=false;
                if(eligible())throw new Exception("Optional attack delayed a settled step");
                w.Player.Walking=true;mob.X++;
                if(eligible())throw new Exception("Optional attack accepted a distant monster");
                mob.X--;w.Creatures=new[]{mob,new CreatureSnapshot {Id=18,Kind="monster",HealthPercent=100,X=w.Player.X,Y=w.Player.Y+1,Z=w.Player.Z}};
                if(eligible())throw new Exception("Optional attack allowed ambiguous keyboard selection");
                Console.WriteLine("PASS: optional attacks require movement, no target and a unique adjacent monster");
            }
            foreach(string scenario in new[]{"initial","replace","already","walking","walking-distant","blocked-nearest","wrong","timeout","tie","blocked-tie","late","late-clear","clear-timeout","changed-before-space"}) {
                var data=new TargetMap();var input=new WindowSink();long time=0;
                var allowed=new System.Collections.Generic.HashSet<uint> {17};
                if(scenario=="replace"||scenario=="late-clear"||scenario=="clear-timeout"||scenario=="changed-before-space")data.Source.TargetId=99;
                if(scenario=="already")data.Source.TargetId=17;
                if(scenario=="walking")data.Source.Walking=true;
                if(scenario=="walking-distant"){data.Source.Walking=true;data.OnWorld=w=>w.Creatures[0].X=106;}
                if(scenario=="tie"||scenario=="blocked-tie"||scenario=="blocked-nearest") {
                    allowed.Add(18);
                    if(scenario!="tie")data.Source.SightBlocked=true;
                    data.OnWorld=w=>{if(scenario!="tie"){w.Creatures[0].X=100;w.Creatures[0].Y=scenario=="blocked-nearest"?103:102;}
                        w.Creatures=new[]{w.Creatures[0],new CreatureSnapshot {Id=18,Name="Other",Kind="monster",HealthPercent=100,X=scenario=="tie"?100:102,Y=scenario=="tie"?102:100,Z=7}};};
                }
                if(scenario=="late"||scenario=="late-clear"||scenario=="changed-before-space")data.OnWorld=delegate(WorldSnapshot w) {
                    if(scenario=="late"&&input.Actions.Contains("SPACE")&&time>=60)w.TargetId=data.Source.TargetId=17;
                    if(scenario=="late-clear"&&input.Actions.Contains("COMMA")&&!input.Actions.Contains("SPACE")&&time>=40)w.TargetId=data.Source.TargetId=0;
                    if(scenario=="changed-before-space"&&input.Actions.Contains("COMMA")){w.TargetId=data.Source.TargetId=0;data.Source.SightBlocked=true;}
                };
                input.AfterKey=delegate {string key=input.Actions[input.Actions.Count-1];
                    if(key=="COMMA"&&input.LastHold>=10&&scenario!="late-clear"&&scenario!="clear-timeout")data.Source.TargetId=0;
                    if(key=="SPACE"&&input.LastHold>=15&&scenario!="timeout"&&scenario!="late")data.Source.TargetId=scenario=="wrong"?99u:scenario=="tie"?18u:17u;};
                uint id=FastTargeting.Try(data,data,input,17,"Minotaur",scenario=="walking-distant"?0:6,allowed,delegate{return time;},delegate(int ms,CancellationToken token){time+=ms;},CancellationToken.None);
                bool fallback=scenario=="blocked-nearest"||scenario=="blocked-tie"||scenario=="wrong"||scenario=="timeout"||scenario=="clear-timeout"||scenario=="changed-before-space";
                if(id!=(fallback?0u:scenario=="tie"?18u:17u))throw new Exception("Fast targeting result mismatch: "+scenario);
                string expected=scenario=="replace"||scenario=="late-clear"?"COMMA|SPACE":scenario=="wrong"?"SPACE|COMMA":scenario=="clear-timeout"||scenario=="changed-before-space"?"COMMA":scenario=="already"||scenario=="blocked-nearest"||scenario=="blocked-tie"?"":"SPACE";
                if(String.Join("|",input.Actions.ToArray())!=expected||time>101)throw new Exception("Fast targeting sequence/budget mismatch: "+scenario);
                if(scenario=="late"&&time!=60||scenario=="late-clear"&&time!=40)throw new Exception("Delayed client response was not observed.");
                Console.WriteLine("PASS: fast targeting "+scenario+" confirms eligible IDs without a map UI scan");
            }
        }
        sealed class WindowSink : IWindowActionSink, IDiagonalActionSink, ILootClickSink, IItemDragSink
        {
            // This fixture represents the simulated selective-loot capability;
            // live inputs use the disabled production policy instead.
            public bool CanDrag {get {return true;}}
            public bool Drag(int x,int y,int tx,int ty,Func<bool> validate,CancellationToken token) {throw new Exception("Unexpected simulated drag");}
            public readonly List<string> Actions = new List<string>();
            public int LastHold;
            public Action AfterKey;
            public Action AfterClick;
            public System.Drawing.Size ClientSize { get { return new System.Drawing.Size(800, 600); } }
            public bool ControlsHeld;
            public int LootClicks;
            public void Check() { if (ControlsHeld) throw new ControlsHeldException(); }
            public void Key(string key, int hold, CancellationToken token) { token.ThrowIfCancellationRequested(); LastHold=hold;Actions.Add(key); if (AfterKey != null) AfterKey(); }
            public void Chord(string horizontal,string vertical,int hold,CancellationToken token) { token.ThrowIfCancellationRequested(); Actions.Add(horizontal+"+"+vertical); if(AfterKey!=null)AfterKey(); }
            public void Click(int x, int y, string button, CancellationToken token) { token.ThrowIfCancellationRequested(); Actions.Add(button + ":" + x + "," + y); if (AfterClick!=null) AfterClick(); }
            public void LootClick(int x,int y,CancellationToken token) { LootClicks++; Click(x,y,"right",token); }
            public bool TryCancelWalk() { Actions.Add("cancel"); return true; }
        }
        static void PassLootTests()
        {
            const string input="World.loot({x=101,y=100,z=7,id=123,instance='ABCD'},{cx=400,cy=300,step=32,width=800,height=600},true,3)";
            var map=new Fake {Walking=true,NoCreatures=true};var window=new WindowSink();int reads=0;
            map.OnPlayerRead=delegate { if(++reads>=3) map.Walking=false; };
            var afterClick=new System.Diagnostics.Stopwatch();
            window.AfterClick=delegate { if(map.Walking) throw new Exception("Pass loot clicked during animation");afterClick.Start(); };
            window.AfterKey=delegate {if(afterClick.ElapsedMilliseconds<100)throw new Exception("Movement violated the post-click minimum");map.X++;};
            new Runner(window,delegate{},new CaveConfig(),map).Run("assert("+input+");assert(World.state().corpseInputReadyInMs>0);assert(World.step('RIGHT',40))",CancellationToken.None);
            if(window.LootClicks!=1 || String.Join("|",window.Actions.ToArray())!="right:432,300|D") throw new Exception("Pass loot did not use exactly one click followed by the requested route step");
            Console.WriteLine("PASS: pass loot settles movement, exposes its pending deadline, and enforces the 100 ms minimum before the next step");
            foreach(string scenario in new[]{"drift","threat","missing","health","selected","timeout","cancel","focus"}) {
                map=new Fake {Walking=true,NoCreatures=true};window=new WindowSink();reads=0;
                using(var cancel=new CancellationTokenSource()) {
                    map.OnPlayerRead=delegate {
                        if(++reads<3) return;
                        if(scenario!="timeout") map.Walking=false;
                        if(scenario=="drift") map.X=101;
                        if(scenario=="threat") map.NoCreatures=false;
                        if(scenario=="missing") map.MissingCorpse=true;
                        if(scenario=="health") map.Health=10;
                        if(scenario=="cancel") cancel.Cancel();
                        if(scenario=="focus") window.ControlsHeld=true;
                    };
                    try {
                        new Runner(window,delegate{},new CaveConfig(),map,null,null,null,null,null,scenario=="selected" ? new LootOptions {Enabled=true} : null).Run("assert(not "+input+")",cancel.Token);
                        if(scenario=="cancel" || scenario=="focus") throw new Exception("Expected pass loot interruption missing");
                    } catch(OperationCanceledException) { if(scenario!="cancel") throw; }
                      catch(ControlsHeldException) { if(scenario!="focus") throw; }
                    if(window.Actions.Count!=0) throw new Exception("Pass loot emitted input in "+scenario);
                }
            }
            Console.WriteLine("PASS: pass loot rejects position drift, new threats, missing corpses, low HP, selected-item mode, stalled movement, cancellation and focus/input interruption");
        }
        public static void Run(string root)
        {
            new Runner(new DataOnlySink(),Console.WriteLine,new CaveConfig(),null,Runner.LoadHuntLibrary(root)).Run(File.ReadAllText(Path.Combine(root,"tests","cover-detour.lua")),CancellationToken.None);
            FastSelectionTests();
            ExactSelectionTests(root);
            PendingSelectionTests(root);
            var changedVitals=new Fake {Mana=100};
            changedVitals.OnTileRead=delegate{if(changedVitals.TileReads==221){changedVitals.Health=120;changedVitals.Mana=10;changedVitals.Walking=true;}};
            new Runner(new DataOnlySink(),delegate{},new CaveConfig(),changedVitals,Runner.LoadHuntLibrary(root)).Run(
                "local w=World.state();assert(w.player.health==120 and w.player.mana==10 and w.player.walking,'final vitals must replace pre-map values');assert(w.observedAtMs>=w.observationSpanMs and w.observationSpanMs>=0,'observation timing must be consistent')",CancellationToken.None);
            Console.WriteLine("PASS: final player health/mana/walking changes during terrain scanning reach the decision snapshot");
            var batched=new BatchedMap {Failures=1};
            new Runner(new DataOnlySink(),delegate{},new CaveConfig(),batched,Runner.LoadHuntLibrary(root)).Run(
                "local w=World.state();assert(#w.tiles==221 and w.tiles[1].x==92 and w.tiles[1].y==94 and w.tiles[221].x==108 and w.tiles[221].y==106,'batch observations must preserve the complete visible area and order')",CancellationToken.None);
            if(batched.BatchReads!=2||batched.Source.TileReads!=221)throw new Exception("Failed map observation must retry the complete batch.");
            Console.WriteLine("PASS: batch map observations preserve all 221 tiles and retry a changed block before returning state");
            PassLootTests();
            HealingSafetyTests.ProtectiveHold(root);
            var logs = new List<string>(); var sink = new PreviewSink();
            var runner = new Runner(sink, logs.Add, new CaveConfig(), new Fake(), Runner.LoadHuntLibrary(root));
            try {
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","world-hunt.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","attackable-targets.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","combat-first.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","blinking-hunt.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","player-greeting.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","quiet-light.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","quiet-spells.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","diagonal-route.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","navigation-work.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","terrain-cache.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","route-cache.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","protective-hold.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","nearest-waypoint.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","floor-recovery.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","spell-target-count.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","spell-priority.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","spell-highest-health.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","spell-monster-exclusions.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","foreign-escape.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","lava-safety.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","loot-revisit.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","selected-loot-readiness.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","loot-interrupt-retry.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","loot-approach-commitment.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","loot-approach-traversal.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","special-loot-priority.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","special-corpse-identity.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","damage-field-approach.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","strict-loot.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","corpse-drag.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","loot-coordination.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","stack-cooldown.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","skinned-stacks.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","loot-ownership.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","cooperative-actions.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","selected-loot.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","ground-corpses.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","corpse-reload.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","corpse-decay.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","pass-loot.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","diagonal-kiting.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","focus-target.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","focus-pursuit.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","target-priority.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","corpse-lifecycle.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","target-acquisition.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","edge-targets.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","post-combat-waits.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","loot-floor-reporting.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","dragon-skin.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","loot-search-parity.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","wait-diagnostics.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","adaptive-hunt.lua")),CancellationToken.None);
                runner.Run(File.ReadAllText(Path.Combine(root,"tests","hunt-rework.lua")),CancellationToken.None);
            }
            catch (MoonSharp.Interpreter.InterpreterException e) { throw new Exception(e.DecoratedMessage, e); }
            foreach (var line in logs) Console.WriteLine(line);
            var timingClient=new Fake {Mana=200};var timingSink=new WindowSink();
            var timingClock=System.Diagnostics.Stopwatch.StartNew();long clicked=-1,skinKey=-1;
            timingSink.AfterClick=delegate {if(clicked<0)clicked=timingClock.ElapsedMilliseconds;};
            timingSink.AfterKey=delegate {if(timingSink.Actions[timingSink.Actions.Count-1]=="1")skinKey=timingClock.ElapsedMilliseconds;};
            var timingRunner=new Runner(timingSink,delegate{},new CaveConfig(),timingClient,Runner.LoadHuntLibrary(root));
timingRunner.Run(@"local c={x=101,y=100,z=7,id=123,instance='ABCD'}
local v={width=800,height=600,cx=400,cy=300,step=32}
assert(World.loot(c,v))
assert(World.cast('F',17))
assert(not World.cast('G',18))
assert(World.skin(c,v,'1'))",CancellationToken.None);
            if(skinKey-clicked<100 || String.Join("|",timingSink.Actions.ToArray())!="right:432,300|F|1|left:432,300")throw new Exception("Cooperative corpse input lost its minimum delay, spell target guard or atomic skin pair.");
            Console.WriteLine("PASS: post-loot spell and skin preserve the 100 ms mouse/movement deadline and exact key/click order; stale spell target rejected");
            var maximumSink=new WindowSink();
            var maximumRunner=new Runner(maximumSink,delegate{},new CaveConfig(),new Fake(),Runner.LoadHuntLibrary(root)) {ExperimentalLootSpeed=VirtualLootSpeed.Max};
            maximumRunner.Run(@"local c={x=101,y=100,z=7,id=123,instance='ABCD'}
local v={width=800,height=600,cx=400,cy=300,step=32}
assert(World.loot(c,v));local w=World.state();assert(w.corpseInputReadyInMs==0 and w.lootPollMs==2)
assert(World.skin(c,v,'1'))
local s=Hunt.session();c.expires=100000;s.queue={c}
Hunt.result({loot={enabled=true}},s,{kind='loot',corpse=c},'pending',100,w)
assert(c.retryAt==102 and s.corpseHold.untilTime==102 and c.lootPending and not c.lootVerified,'Max only accelerates polling; pending loot is not verified')",CancellationToken.None);
            if(String.Join("|",maximumSink.Actions.ToArray())!="right:432,300|1|left:432,300")throw new Exception("Maximum corpse timing lost its tool/target order.");
            Console.WriteLine("PASS: maximum corpse mode removes the artificial gap, uses 2 ms pending polls, preserves skin order and never invents verification");
            timingSink.Actions.Clear();timingClient.Walking=true;
            timingRunner.Run("assert(World.cast('F',17))",CancellationToken.None);
            if(String.Join("|",timingSink.Actions.ToArray())!="F")throw new Exception("Walking blocked an independent attack-spell key.");
            Console.WriteLine("PASS: attack spell can use the keyboard during walking without mouse input");
            timingSink.Actions.Clear();timingClient.WorldFailures=1;
            timingRunner.Run("assert(not World.cast('G',17));assert(World.cast('F',17))",CancellationToken.None);
            if(String.Join("|",timingSink.Actions.ToArray())!="F")throw new Exception("A changing target collection sent a stale spell or prevented recovery.");
            Console.WriteLine("PASS: a transient target recheck failure skips the optional spell and permits recovery on the next turn");
            timingSink.Actions.Clear();
            timingRunner.Run("assert(not World.cast('G',17,1)); assert(World.cast('F',17,2))",CancellationToken.None);
            if(String.Join("|",timingSink.Actions.ToArray())!="F")throw new Exception("Spell range was not rechecked against the selected creature's fresh coordinates.");
            Console.WriteLine("PASS: chosen spell target must still be selected, alive and inside its spell range at input time");
            var feedbackRunner=new Runner(new PreviewSink(),Console.WriteLine,new CaveConfig(),new Fake {NoCreatures=true,MissingCorpse=true,TargetId=0});
            feedbackRunner.Run(@"World.state();assert(not World.step('RIGHT',40));local w=World.state()
assert(w.failedStep and w.failedStep.x==100 and w.failedStep.key=='RIGHT' and w.failedStep.sequence==1)
assert(World.state().failedStep==nil)
assert(not World.step('LEFT',40));local blocked=World.state();assert(blocked.failedStep and blocked.failedStep.key=='LEFT' and blocked.failedStep.sequence==2)
assert(not World.step('UP',40,true));assert(World.state().failedStep==nil)
bot.log('PASS: native movement feedback reaches Lua once; map-guarded inputs and stairs are distinguished')",CancellationToken.None);
            var diagonalClient=new Fake {NoCreatures=true,MissingCorpse=true,TargetId=0,BlockDiagonalSides=true};
            var skillingClient=new Fake {Health=100,NoCreatures=true,MissingCorpse=true,TargetId=0};
            var skillingSink=new WindowSink();var castTimes=new List<long>();var skillClock=System.Diagnostics.Stopwatch.StartNew();
            using(var skillCancel=new CancellationTokenSource(7000)) {
                skillingSink.AfterKey=delegate {
                    string key=skillingSink.Actions[skillingSink.Actions.Count-1];
                    if(key=="2")skillingClient.Health=245;
                    else if(key=="F"){castTimes.Add(skillClock.ElapsedMilliseconds);skillingClient.Health=100;if(castTimes.Count==2)skillCancel.Cancel();}
                    else throw new Exception("Skilling emitted an unrelated action: "+key);
                };
                try {new Runner(skillingSink,Console.WriteLine,new CaveConfig(),skillingClient).Run(new SkillingSettings {SpellKey="F",HealKey="2",IntervalSeconds=2,HealBelowPercent=70}.Script(),skillCancel.Token);}
                catch(OperationCanceledException){}
            }
            if(String.Join("|",skillingSink.Actions.ToArray())!="2|F|2|F" || castTimes.Count!=2 || castTimes[1]-castTimes[0]<2000)
                throw new Exception("Skilling must heal first, repeat on interval and emit no movement/food inputs.");
            Console.WriteLine("PASS: skilling heals below threshold before casting and respects repeat interval; cancellation stops the loop");
            var lavaClient=new Fake {NoCreatures=true,MissingCorpse=true,TargetId=0,LavaDestination=true};
            var lavaSink=new WindowSink();
            var lavaRunner=new Runner(lavaSink,Console.WriteLine,new CaveConfig(),lavaClient);
            lavaRunner.Run("World.state();assert(not World.step('RIGHT',40));assert(not World.step('RIGHT',40,true));",CancellationToken.None);
            if(lavaSink.Actions.Count!=0)throw new Exception("Native guard walked onto lava without emergency permission.");
            lavaSink.AfterKey=delegate {lavaClient.X=101;};
            lavaRunner.Run("World.state();assert(World.step('RIGHT',40,false,false,true));",CancellationToken.None);
            if(lavaSink.Actions.Count!=1)throw new Exception("Emergency lava step did not emit exactly one input.");
            Console.WriteLine("PASS: native lava guard blocks ordinary and recorded stair steps; explicit emergency step remains possible");
            var diagonalSink=new WindowSink();
            var diagonalRunner=new Runner(diagonalSink,Console.WriteLine,new CaveConfig(),diagonalClient);
            diagonalRunner.Run("World.state();assert(not World.step('UP_RIGHT',40,false,false),'automatic diagonal should reject blocked sides');assert(#World.state().creatures==0,'fixture creatures')",CancellationToken.None);
            if(diagonalSink.Actions.Count!=0)throw new Exception("Automatic diagonal crossed a blocked corner.");
            diagonalSink.AfterKey=delegate {diagonalClient.X=101;diagonalClient.Y=99;};
            diagonalRunner.Run("World.state();assert(World.step('UP_RIGHT',40,false,true),'explicit diagonal should use free destination')",CancellationToken.None);
            if(String.Join("|",diagonalSink.Actions.ToArray())!="D+W")throw new Exception("Explicit route diagonal did not cross the walkable diagonal choke exactly once.");
            Console.WriteLine("PASS: explicit route diagonal uses its walkable destination through blocked side tiles; automatic diagonals remain conservative");
            var corpseOptions=new LootOptions {Enabled=false,KnownCorpseIds="123"};
            var groundRunner=new Runner(new DataOnlySink(),Console.WriteLine,new CaveConfig(),new Fake {SmallBody=true,NoCreatures=true,TargetId=0},Runner.LoadHuntLibrary(root),null,null,null,null,corpseOptions);
            corpseOptions.KnownCorpseIds="";
            groundRunner.Run("local w=World.state(); assert(w.tiles[1].items[1].knownCorpse==true); bot.log('PASS: saved corpse IDs reach Lua with selective loot disabled and without container calibration')",CancellationToken.None);
            var disabledRunner=new Runner(new DataOnlySink(),Console.WriteLine,new CaveConfig(),new Fake {SmallBody=true},null,null,null,null,null,corpseOptions);
            disabledRunner.Run("assert(not World.state().tiles[1].items[1].knownCorpse); bot.log('PASS: clearing known corpse IDs disables extra recognition')",CancellationToken.None);
            corpseOptions.LearnedCorpses=new System.Collections.Generic.List<LearnedCorpse> {new LearnedCorpse {Id=123,Monster="New Beast",ContainerName="dead new beast",Skin="not-skinnable",Tool="3"}};
            var learnedRunner=new Runner(new DataOnlySink(),Console.WriteLine,new CaveConfig(),new Fake {SmallBody=true,NoCreatures=true,TargetId=0},Runner.LoadHuntLibrary(root),null,null,null,null,corpseOptions);
            learnedRunner.Run("local w=World.state();assert(w.tiles[1].items[1].knownCorpse and w.tiles[1].items[1].corpseName=='New Beast');assert(w.learnedCorpses[123].skin=='not-skinnable' and w.learnedCorpses[123].tool=='3');bot.log('PASS: learned type, species, skin state and tool reach the planner without item-loot enabled')",CancellationToken.None);
            bool rejected = false;
            try { runner.Run("Hunt.validate({targets={'Minotaur'},route={}})", CancellationToken.None); }
            catch (MoonSharp.Interpreter.ScriptRuntimeException) { rejected = true; }
            if (!rejected) throw new Exception("Empty route was accepted.");
            Console.WriteLine("PASS: empty route rejected before input");
            foreach (string invalid in new[] {
                "{targets={'Minotaur'},route={{x=100,y=100,z=7},{x=100,y=100,z=8}}}",
                "{targets={'Minotaur'},route={{x=100,y=100,z=7,transition={key='DOWN',to={x=100,y=101,z=9}}}}}",
                "{targets={'Minotaur'},route={{x=100,y=100,z=7,transition={key='SPACE',to={x=100,y=101,z=8}}}}}",
                "{targets={'Minotaur'},rounds=2,route={{x=100,y=100,z=7,transition={key='DOWN',to={x=100,y=101,z=8}}}}}"
            })
            {
                rejected = false;
                try { runner.Run("Hunt.validate(" + invalid + ")", CancellationToken.None); }
                catch (MoonSharp.Interpreter.ScriptRuntimeException) { rejected = true; }
                if (!rejected) throw new Exception("Invalid stair route accepted: " + invalid);
            }
            Console.WriteLine("PASS: missing transition, skipped floor, invalid direction and missing loop-return stairs rejected");
            if (sink.Keys != 0 || sink.Clicks != 0) throw new Exception("Planner tests unexpectedly emitted input.");
            var changing = new Fake { TileFailures = 2 };
            new Runner(sink, delegate { }, new CaveConfig(), changing).Run("assert(#World.state().tiles==221)", CancellationToken.None);
            if (changing.TileReads != 223 || sink.Keys != 0 || sink.Clicks != 0) throw new Exception("Transient map retry emitted input or returned a partial map.");
            Console.WriteLine("PASS: transient tile changes retry the entire snapshot without input");
            var invalidPointer=new Fake { TileFailures=2,InvalidTilePointer=true };
            new Runner(sink,delegate { },new CaveConfig(),invalidPointer).Run("assert(#World.state().tiles==221)",CancellationToken.None);
            if (invalidPointer.TileReads!=223 || sink.Keys!=0 || sink.Clicks!=0) throw new Exception("Invalid pointer did not retry a full world snapshot without inputs.");
            Console.WriteLine("PASS: invalid tile-pointer ranges retry without partial maps or gameplay inputs");
            foreach(int edge in new[]{0,65534}) {
                var clipped=new Fake {X=edge,Y=edge,NoCreatures=true,MissingCorpse=true};
                new Runner(sink,delegate{},new CaveConfig(),clipped).Run("local w=World.state(); assert(#w.tiles==63); for _,t in ipairs(w.tiles) do assert(t.x>=0 and t.x<=65534 and t.y>=0 and t.y<=65534) end",CancellationToken.None);
            }
            Console.WriteLine("PASS: expanded world reads clamp both coordinate boundaries without invalid tile requests");
            var centre=new PlayerSnapshot {X=100,Y=100,Z=7};
            if(!WorldReadArea.Contains(centre,92,94,7) || !WorldReadArea.Contains(centre,108,106,7) ||
                WorldReadArea.Contains(centre,100,93,7) || WorldReadArea.Contains(centre,109,100,7) ||
                WorldReadArea.Contains(centre,100,100,8) || WorldReadArea.Contains(centre,Int32.MinValue,100,7))
                throw new Exception("Creature read boundary includes an invalid or out-of-area position.");
            Console.WriteLine("PASS: shared creature/terrain read bounds retain corners and exclude distant/off-floor entries");
            changing = new Fake { TileFailures = 10 }; rejected = false;
            try { new Runner(sink, delegate { }, new CaveConfig(), changing).Run("World.state(); bot.key('SPACE')", CancellationToken.None); }
            catch (InvalidOperationException e) { rejected = e.Message.Contains("Tile changed during read"); }
            if (!rejected || changing.TileReads != 3 || sink.Keys != 0) throw new Exception("Persistent map failures were hidden or did not stop input.");
            Console.WriteLine("PASS: persistent map failure is bounded and includes its actual cause");
            const string skin = "return World.skin({x=101,y=100,z=7,id=123,instance='ABCD'},{cx=400,cy=300,step=32,width=800,height=600},'1')";
            var window = new WindowSink(); var client = new Fake { TargetId = 0 };
            var skinRunner = new Runner(window, delegate { }, new CaveConfig(), client);
            skinRunner.Run(skin, CancellationToken.None);
            if (String.Join("|", window.Actions.ToArray()) != "1|left:432,300") throw new Exception("Skin key/click order or world projection incorrect.");
            Console.WriteLine("PASS: skin uses key 1 and projected adjacent tile without cancelling autoattack");
            window.Actions.Clear(); client.TargetId = 17;
            skinRunner.Run(skin, CancellationToken.None);
            if (String.Join("|", window.Actions.ToArray()) != "1|left:432,300") throw new Exception("Active combat prevented skin input.");
            Console.WriteLine("PASS: active combat does not starve adjacent corpse skinning");
            window.Actions.Clear(); client.Covered = true;
            skinRunner.Run(skin, CancellationToken.None);
            if (window.Actions.Count != 0) throw new Exception("Corpse covered by a living creature received input.");
            Console.WriteLine("PASS: living creature over corpse blocks the use gesture");
            client.Covered = false;
            const string loot = "return World.loot({x=101,y=100,z=7,id=123,instance='ABCD'},{cx=400,cy=300,step=32,width=800,height=600})";
            skinRunner.Run(loot, CancellationToken.None);
            if (String.Join("|", window.Actions.ToArray()) != "right:432,300") throw new Exception("Loot right-click incorrect or cancelled combat.");
            Console.WriteLine("PASS: loot right-click uses the corpse position without cancelling combat");
            if(window.LootClicks!=1) throw new Exception("Loot-only click dispatch affected skin input or was bypassed.");
            var underfootWindow=new WindowSink();var underfootClient=new Fake {X=101,TargetId=0,SelfOnCorpse=true};
            var underfootRunner=new Runner(underfootWindow,delegate{},new CaveConfig(),underfootClient);
            underfootRunner.Run(loot,CancellationToken.None);
            if(String.Join("|",underfootWindow.Actions.ToArray())!="right:400,300")throw new Exception("Underfoot loot did not project to the verified player tile.");
            underfootWindow.Actions.Clear();underfootRunner.Run(skin,CancellationToken.None);
            if(underfootWindow.Actions.Count!=0)throw new Exception("Underfoot loot change enabled a skin click on the player.");
            underfootClient.SelfOnCorpse=false;underfootClient.Covered=true;underfootRunner.Run(loot,CancellationToken.None);
            if(underfootWindow.Actions.Count!=0)throw new Exception("Underfoot loot ignored a living creature sharing the player tile.");
            Console.WriteLine("PASS: underfoot loot ignores only the actual self creature while skin and other-creature cover remain blocked");
            window.Actions.Clear();
            var lootPause=new PauseSession(delegate {return true;},delegate {return false;},delegate{});
            new Runner(new PausableSink(window,lootPause),delegate{},new CaveConfig(),client).Run(loot,CancellationToken.None);
            if(window.LootClicks!=2) throw new Exception("Pause wrapper bypassed loot-only click timing.");
            Console.WriteLine("PASS: loot-only click dispatch survives pause wrapper while skin retains normal click dispatch");
            window.Actions.Clear(); client.Stacked=true;
            skinRunner.Run(loot, CancellationToken.None);
            if (window.Actions.Count!=0) throw new Exception("Individual loot falsely accepted an ambiguous stack.");
            client.CorpseOnTop=true;
            skinRunner.Run(loot,CancellationToken.None);
            if (String.Join("|",window.Actions.ToArray())!="right:432,300") throw new Exception("Identified upper corpse did not open directly.");
            window.Actions.Clear(); client.CorpseOnTop=false; client.OtherOnTop=true;
            skinRunner.Run(loot,CancellationToken.None);
            if(window.Actions.Count!=0) throw new Exception("Lower corpse received a click through another top item.");
            client.CorpseOnTop=true;client.OtherOnTop=false;
            window.AfterKey=delegate {client.CorpseOnTop=false;client.OtherOnTop=true;};
            skinRunner.Run(skin,CancellationToken.None);
            if(String.Join("|",window.Actions.ToArray())!="1|cancel") throw new Exception("Top identity changed after skin key but still received click.");
            window.AfterKey=null; window.Actions.Clear();client.OtherOnTop=false;
            Console.WriteLine("PASS: identified upper corpse opens directly; buried or freshly covered corpse cannot receive use input");
            skinRunner.Run(loot.Replace("World.loot(","World.lootStack("),CancellationToken.None);
            if (String.Join("|",window.Actions.ToArray())!="right:432,300") throw new Exception("Stack-specific input did not click the top usable tile.");
            window.Actions.Clear(); client.Covered=true;
            skinRunner.Run(loot.Replace("World.loot(","World.lootStack("),CancellationToken.None);
            if (window.Actions.Count!=0) throw new Exception("Covered stack was clicked.");
            client.Covered=false; client.Stacked=false;
            Console.WriteLine("PASS: explicit stack click dispatch retains occupancy guards and individual loot remains strict");
            window.Actions.Clear(); client.SmallBody = true;
            skinRunner.Run(loot, CancellationToken.None); skinRunner.Run(skin, CancellationToken.None);
            if (String.Join("|", window.Actions.ToArray()) != "right:432,300|1|left:432,300") throw new Exception("Small container body was rejected by the input adapter.");
            Console.WriteLine("PASS: loot and skin accept the revalidated container body without lying-corpse flag");
            client.SmallBody = false;
            window.Actions.Clear(); client.MissingCorpse = true;
            skinRunner.Run(loot, CancellationToken.None);
            if (window.Actions.Count != 0) throw new Exception("Missing corpse received loot input.");
            Console.WriteLine("PASS: loot rejects a stale corpse before right-clicking");
            skinRunner.Run(skin, CancellationToken.None);
            if (window.Actions.Count != 0) throw new Exception("Missing corpse received an input.");
            Console.WriteLine("PASS: skin revalidates corpse identity before input");
            client.MissingCorpse = false; window.AfterKey = delegate { client.MissingCorpse = true; };
            skinRunner.Run(skin, CancellationToken.None);
            if (String.Join("|", window.Actions.ToArray()) != "1|cancel") throw new Exception("Changed corpse received a click.");
            Console.WriteLine("PASS: corpse disappearing after hotkey cancels without a click");
            window.Actions.Clear(); client.MissingCorpse = false;
            using (var cancellation = new CancellationTokenSource())
            {
                window.AfterKey = cancellation.Cancel; bool cancelled = false;
                try { skinRunner.Run(skin, cancellation.Token); } catch (OperationCanceledException) { cancelled = true; }
                if (!cancelled || String.Join("|", window.Actions.ToArray()) != "1|cancel") throw new Exception("Skin cancellation failed to clear cursor.");
            }
            Console.WriteLine("PASS: stop between hotkey and click clears cursor without clicking");
            rejected = false;
            try { new Runner(new DataOnlySink(), delegate { }, new CaveConfig(), client).Run(skin, CancellationToken.None); }
            catch (InvalidOperationException) { rejected = true; }
            if (!rejected) throw new Exception("Data-only mode accepted skin input.");
            Console.WriteLine("PASS: data-only mode cannot skin");
            rejected = false;
            try { new Runner(new DataOnlySink(), delegate { }, new CaveConfig(), client).Run(loot, CancellationToken.None); }
            catch (InvalidOperationException) { rejected = true; }
            if (!rejected) throw new Exception("Data-only mode accepted loot input.");
            Console.WriteLine("PASS: data-only mode cannot loot");
            var stopped = new PreviewSink();
            new Runner(stopped, delegate { }, new CaveConfig(), new Fake(), Runner.LoadHuntLibrary(root)).Run(@"local p={targetMode='listed',targets={'Dragon'},route={{x=103,y=100,z=7}}};local a=Hunt.next(p,Hunt.session(),World.state(),0);assert(a.kind=='key' and a.key=='COMMA')", CancellationToken.None);
            if (stopped.Keys != 0 || stopped.Clicks != 0) throw new Exception("Unexpected target planner test sent input unexpectedly.");
            Console.WriteLine("PASS: unexpected target is cleared and the hunt remains active");
            var healWindow=new WindowSink(); var healClient=new Fake();
            var healRunner=new Runner(healWindow,delegate { },new CaveConfig(),healClient,Runner.LoadHuntLibrary(root));
            healWindow.AfterKey=delegate { healClient.Health=100; };
            healRunner.Run("World.healing(true); bot.key('G',15); bot.wait(250); assert(not World.cast('F'))",CancellationToken.None);
            if (String.Join("|",healWindow.Actions.ToArray())!="G|2") throw new Exception("Healing did not run during wait or failed to suppress offensive spell.");
            Console.WriteLine("PASS: runtime heals during waits and blocks competing spell input");
            healWindow.Actions.Clear();
            healRunner.Run("bot.wait(150)",CancellationToken.None);
            if (healWindow.Actions.Count!=0) throw new Exception("Healing leaked into the next script.");
            Console.WriteLine("PASS: completed script cannot leave healing enabled for another run");
            healClient.Health=245;
            healRunner.Run("World.healing(true); " + skin.Replace("return ","local sent=") + "; bot.wait(150)",CancellationToken.None);
            if (String.Join("|",healWindow.Actions.ToArray())!="1|left:432,300|2") throw new Exception("Healing interrupted the skin targeting cursor or failed afterward.");
            Console.WriteLine("PASS: HP loss during skinning completes the key/click pair before healing");
            healWindow.Actions.Clear(); healWindow.AfterKey=null; healClient.Health=80;
            healRunner.Run("World.healing(true); local p={route={{x=103,y=100,z=7}}};local s=Hunt.session();for i=1,4 do local a=Hunt.next(p,s,World.state(p),i*1000);assert(a.kind=='wait' and a.protectiveHold and not a.spell);bot.wait(25) end",CancellationToken.None);
            if (String.Join("|",healWindow.Actions.ToArray())!="2") throw new Exception("Critical HP hold must keep healing available and suppress all hunting input.");
            healWindow.Actions.Clear(); healRunner.Run("bot.wait(150)",CancellationToken.None);
            if (healWindow.Actions.Count!=0) throw new Exception("Healing leaked after protective hold ended.");
            Console.WriteLine("PASS: critical HP retains protective hold and healing, and completed scripts reset the healer");
            healRunner.Run("World.healing(false); bot.wait(150)",CancellationToken.None);
            if (healWindow.Actions.Count!=0) throw new Exception("Disabled healing sent a key.");
            rejected=false;
            try { new Runner(new DataOnlySink(),delegate { },new CaveConfig(),healClient).Run("World.healing(true)",CancellationToken.None); }
            catch (InvalidOperationException) { rejected=true; }
            if (!rejected) throw new Exception("Data-only mode accepted healing input.");
            Console.WriteLine("PASS: disabled healing and data-only mode cannot send healing input");
            healWindow.Actions.Clear(); healClient.NoCreatures=true; healClient.TargetId=0; healClient.Health=80;
            healWindow.AfterKey=delegate { healClient.Health=245; };
            healRunner.Run("Hunt.run({route={{x=100,y=100,z=7}}})",CancellationToken.None);
            if (String.Join("|",healWindow.Actions.ToArray())!="2") throw new Exception("Observed healing still caused an emergency stop.");
            Console.WriteLine("PASS: actual HP recovery after the heal key lets the hunt finish without an emergency stop");
            healWindow.Actions.Clear(); healWindow.AfterKey=null; healClient.Health=80; rejected=false;
            try { healRunner.Run("Hunt.run({healing={enabled=false},route={{x=100,y=100,z=7}}})",CancellationToken.None); }
            catch (InvalidOperationException e) { rejected=e.Message.Contains("HP below"); }
            if (!rejected || String.Join("|",healWindow.Actions.ToArray())!="ESC") throw new Exception("Disabled healing did not retain the immediate HP stop.");
            Console.WriteLine("PASS: disabling healing retains the immediate emergency stop without heal inputs");
            var rune=new RuneHealingSettings { RuneX=700,RuneY=150,SelfX=400,SelfY=300,Width=800,Height=600 };
            var hybridClient=new Fake { Health=110,Mana=201,Walking=true };
            var hybridWindow=new WindowSink(); long hybridTime=0;
            var hybrid=new HealingController(hybridClient,hybridWindow,delegate { return hybridTime; },delegate { },"2",50,1250,rune,200);
            hybrid.Check(CancellationToken.None);
            if (String.Join("|",hybridWindow.Actions.ToArray())!="2" || hybrid.BlocksMovement) throw new Exception("Mana above 200 must use the healing key even while walking.");
            hybridClient.Mana=200; hybridTime=1250; hybrid.Check(CancellationToken.None);
            if (hybridWindow.Actions.Count!=1 || !hybrid.BlocksMovement) throw new Exception("At exactly 200 mana rune fallback must wait for settlement.");
            hybridClient.Walking=false; hybrid.Check(hybridClient.Player(),CancellationToken.None);
            if (String.Join("|",hybridWindow.Actions.ToArray())!="2|right:700,150|left:400,300") throw new Exception("Rune fallback click order failed.");
            hybridClient.Mana=201; hybridTime=1300; hybrid.Check(hybridClient.Player(),CancellationToken.None);
            if (hybridWindow.Actions.Count!=3 || !hybrid.BlocksMovement) throw new Exception("Switching mana must retain shared cooldown and rune settle hold.");
            hybridTime=2500; hybrid.Check(CancellationToken.None);
            if (String.Join("|",hybridWindow.Actions.ToArray())!="2|right:700,150|left:400,300|2") throw new Exception("Regenerated mana must switch back to the healing key.");
            hybridClient.Health=245; hybridTime=3750; hybrid.Check(CancellationToken.None);
            if (hybridWindow.Actions.Count!=4) throw new Exception("Hybrid healing must respect HP threshold.");
            var hybridRunner=new Runner(hybridWindow,delegate { },new CaveConfig(),hybridClient,Runner.LoadHuntLibrary(root));
            hybridClient.Health=110; hybridClient.Mana=0; hybridClient.TargetId=0; hybridClient.NoCreatures=true; hybridWindow.Actions.Clear();
            hybridRunner.Run("Hunt.run({route={{x=100,y=100,z=7}},healing={enabled=true,mode='hybrid',key='2',manaAbove=200,belowPercent=50,cooldownMs=1250,rune={runeX=700,runeY=150,selfX=400,selfY=300,width=800,height=600}}})",CancellationToken.None);
            if (String.Join("|",hybridWindow.Actions.ToArray())!="right:700,150|left:400,300") throw new Exception("Lua hybrid configuration did not reach the rune controller.");
            Console.WriteLine("PASS: hybrid healing mana boundary, walking, shared cooldown, recovery and Lua configuration");
            var runeWindow=new WindowSink(); var runeClient=new Fake { Health=110,NoCreatures=true,TargetId=0 }; long runeTime=0;
            var runeHealer=new HealingController(runeClient,runeWindow,delegate { return runeTime; },delegate { },"",50,1250,rune);
            runeHealer.Check(CancellationToken.None);
            if (String.Join("|",runeWindow.Actions.ToArray())!="right:700,150|left:400,300" || !runeHealer.BlocksMovement) throw new Exception("Rune healing did not right-click item then left-click self with a short movement hold.");
            runeTime=1249; runeHealer.Check(CancellationToken.None);
            if (runeWindow.Actions.Count!=2 || runeHealer.BlocksMovement) throw new Exception("Rune retry fired too soon or kept movement held throughout cooldown.");
            runeTime=1250; runeHealer.Check(runeClient.Player(),CancellationToken.None);
            if (runeWindow.Actions.Count!=4) throw new Exception("Rune heal was not retried after configured cooldown.");
            Console.WriteLine("PASS: rune healer clicks item then self without a hotkey or mana requirement and respects cooldown");
            runeWindow.Actions.Clear(); runeClient.Walking=true;
            if (rune.Use(runeClient,runeWindow,CancellationToken.None) || runeWindow.Actions.Count!=0) throw new Exception("Rune targeted while walking.");
            runeClient.Walking=false; runeWindow.AfterClick=delegate { runeClient.X++; };
            if (rune.Use(runeClient,runeWindow,CancellationToken.None) || String.Join("|",runeWindow.Actions.ToArray())!="right:700,150|cancel") throw new Exception("Movement between rune clicks did not cancel the cursor.");
            Console.WriteLine("PASS: rune use defers while walking and cancels if position changes between clicks");
            runeWindow.Actions.Clear(); runeWindow.AfterClick=null; rune.Width=801; rejected=false;
            try { rune.Use(runeClient,runeWindow,CancellationToken.None); } catch (InvalidOperationException) { rejected=true; }
            if (!rejected || runeWindow.Actions.Count!=0) throw new Exception("Mismatched rune calibration emitted a click.");
            rune.Width=800;
            using (var runeStop=new CancellationTokenSource()) {
                runeWindow.AfterClick=runeStop.Cancel; bool cancelled=false;
                try { rune.Use(runeClient,runeWindow,runeStop.Token); } catch (OperationCanceledException) { cancelled=true; }
                if (!cancelled || String.Join("|",runeWindow.Actions.ToArray())!="right:700,150|cancel") throw new Exception("Rune cancellation did not clear the targeting cursor.");
            }
            Console.WriteLine("PASS: rune calibration mismatch and stop prevent the self click");
            runeWindow.Actions.Clear(); runeWindow.AfterClick=null; var runePause=new PauseSession(delegate { return true; },delegate { return false; },delegate { });
            runeWindow.AfterClick=runePause.RequestPause; rejected=false;
            try { rune.Use(runeClient,new PausableSink(runeWindow,runePause),CancellationToken.None); } catch (PauseInterrupted) { rejected=true; }
            if (!rejected || String.Join("|",runeWindow.Actions.ToArray())!="right:700,150|cancel") throw new Exception("Pause during rune gesture did not clean the cursor.");
            runeWindow.Actions.Clear(); runeWindow.AfterClick=null;
            const string runeScript="World.runeHealing(true,{runeX=700,runeY=150,selfX=400,selfY=300,width=800,height=600},50,1250,40); assert(World.state().healingBlocksMovement); assert(not World.cast('F'))";
            new Runner(runeWindow,delegate { },new CaveConfig(),runeClient).Run(runeScript,CancellationToken.None);
            if (String.Join("|",runeWindow.Actions.ToArray())!="right:700,150|left:400,300") throw new Exception("Rune runtime allowed a conflicting spell or unexpected key.");
            rejected=false; try { new Runner(new DataOnlySink(),delegate { },new CaveConfig(),runeClient).Run(runeScript,CancellationToken.None); } catch (InvalidOperationException) { rejected=true; }
            if (!rejected) throw new Exception("Data-only mode accepted rune input.");
            Console.WriteLine("PASS: rune runtime coordinates spell priority, pause cleanup and data-only isolation");
            Console.WriteLine("World hunt tests passed; fixture data, no gameplay inputs.");
            var moveWindow=new WindowSink(); var moveClient=new Fake { TargetId=0 };
            var moveRunner=new Runner(moveWindow,delegate { },new CaveConfig(),moveClient);
            moveClient.Walking=true;moveClient.NoCreatures=true;
            moveRunner.Run("World.state(); local start=World.now(); assert(not World.step('RIGHT',40)); assert(World.now()-start<500)",CancellationToken.None);
            if(moveWindow.Actions.Count!=0)throw new Exception("Route settlement queued a movement key before the animation finished.");
            Console.WriteLine("PASS: empty-route movement yields for a fresh monster scan instead of blocking until animation settlement");
            moveClient.Walking=false;moveClient.NoCreatures=false;
            moveRunner.Run("World.state(); assert(not World.step('LEFT',40))",CancellationToken.None);
            if (moveWindow.Actions.Count!=0) throw new Exception("World.step sent movement into blocked terrain.");
            moveClient.Covered=true;
            moveRunner.Run("World.state(); assert(not World.step('RIGHT',40))",CancellationToken.None);
            if (moveWindow.Actions.Count!=0) throw new Exception("World.step sent movement into a live creature.");
            Console.WriteLine("PASS: movement adapter rechecks blocked terrain and creature occupancy before input");
            moveClient.Covered=false; moveWindow.AfterKey=delegate { moveClient.X=102; };
            moveRunner.Run("World.state(); bot.key('G'); assert(not World.step('RIGHT',40))",CancellationToken.None);
            if (String.Join("|",moveWindow.Actions.ToArray())!="G") throw new Exception("Stale world position emitted a movement key.");
            Console.WriteLine("PASS: movement adapter rejects a plan after the character position changes");
            moveWindow.Actions.Clear(); moveClient.X=100; moveWindow.AfterKey=delegate { moveClient.X=99; moveClient.Z=8; };
            moveRunner.Run("World.state(); assert(World.step('LEFT',40,true))",CancellationToken.None);
            if (String.Join("|",moveWindow.Actions.ToArray())!="A") throw new Exception("Explicit stair input was blocked by normal terrain filtering.");
            Console.WriteLine("PASS: explicit stairs retain their intentional floor-changing input");
            var f2Window=new WindowSink(); var f2Client=new Fake { TargetId=0,NoCreatures=true };
            var f2Runner=new Runner(f2Window,delegate { },new CaveConfig(),f2Client);
            f2Runner.Run("World.state(); assert(World.step('F2',40,true))",CancellationToken.None);
            if (String.Join("|",f2Window.Actions.ToArray())!="F2") throw new Exception("F2 transition must send exactly F2, not a movement key.");
            f2Window.Actions.Clear(); f2Client.Walking=true;
            f2Runner.Run("World.state(); assert(not World.step('F2',40,true))",CancellationToken.None);
            if (f2Window.Actions.Count!=0) throw new Exception("F2 must wait for settled position.");
            var disabledSkinWindow=new WindowSink();
            var disabledSkinRunner=new Runner(disabledSkinWindow,delegate { },new CaveConfig(),new Fake(),null,null,delegate { return false; });
            disabledSkinRunner.Run("local w=World.state(); assert(w.skinEnabled==false); "+skin.Replace("return ","assert(not ")+")",CancellationToken.None);
            if (disabledSkinWindow.Actions.Count!=0) throw new Exception("Live skin switch must block skin input at runtime.");
            Console.WriteLine("PASS: F2 route input and walking guard; live skin override prevents gestures");
            int distanceReads=0;
            var distanceRunner=new Runner(new DataOnlySink(),delegate { },new CaveConfig(),new Fake(),null,null,null,delegate { return ++distanceReads==1 ? 4 : 6; });
            distanceRunner.Run("assert(World.state().kiteDistance==4); assert(World.state().kiteDistance==6)",CancellationToken.None);
            Console.WriteLine("PASS: live distance setting refreshes in world snapshots without gameplay input");
            var busyWindow=new WindowSink { ControlsHeld=true };
            var busySession=new PauseSession(delegate { return true; },delegate { return false; },delegate { });
            bool interrupted=false;
            try { new PausableSink(busyWindow,busySession).Check(); } catch (PauseInterrupted) { interrupted=true; }
            if (!interrupted || !busySession.Requested || busyWindow.Actions.Count!=0) throw new Exception("Held controls must pause without ending the session or sending inputs.");
            Console.WriteLine("PASS: held controls interrupt into pause instead of a fatal input error");
            using (var acknowledged=new ManualResetEvent(false))
            using (var stopPause=new CancellationTokenSource()) {
                int focus=1, released=0; Exception failure=null;
                var pauseWindow=new WindowSink(); var pauseClient=new Fake { TargetId=0 };
                var session=new PauseSession(delegate { return Volatile.Read(ref focus)==1; },delegate { return false; },delegate(string message) { if (message.StartsWith("PAUSE:")) acknowledged.Set(); },delegate { return Volatile.Read(ref released)==1; });
                var gated=new PausableSink(pauseWindow,session);
                pauseWindow.AfterKey=delegate { session.RequestPause(); };
                var pauseRunner=new Runner(gated,delegate { },new CaveConfig(),pauseClient,null,session);
                var thread=new Thread(delegate() {
                    try { pauseRunner.Run("local start=World.now(); " + skin.Replace("return ","local sent=") + "; assert(not sent); assert(World.checkpoint()); assert(World.now()-start<1000); bot.key('G')",stopPause.Token); }
                    catch (Exception e) { failure=e; }
                });
                thread.Start();
                try {
                    if (!acknowledged.WaitOne(2000)) throw new Exception("Pause was not acknowledged after the interrupted skin gesture.");
                    if (String.Join("|",pauseWindow.Actions.ToArray())!="1|cancel") throw new Exception("Pause left a skin cursor or clicked a stale corpse.");
                    pauseClient.X=104; Volatile.Write(ref focus,0); session.RequestResume();
                    if (thread.Join(1100) || pauseWindow.Actions.Count!=2) throw new Exception("Resume issued input without game focus.");
                    pauseWindow.AfterKey=null; Volatile.Write(ref focus,1);
                    if (thread.Join(400) || pauseWindow.Actions.Count!=2) throw new Exception("Resume ignored held return-to-window click.");
                    Volatile.Write(ref released,1);
                    if (thread.Join(100) || pauseWindow.Actions.Count!=2) throw new Exception("Resume skipped release settling time.");
                    if (!thread.Join(2000)) throw new Exception("Resume did not wake the action runner.");
                    if (failure!=null) throw new Exception("Pause/resume failed.",failure);
                    if (String.Join("|",pauseWindow.Actions.ToArray())!="1|cancel|G") throw new Exception("Unexpected inputs across pause/resume.");
                } finally { stopPause.Cancel(); thread.Join(2000); }
                Console.WriteLine("PASS: pause clears skin cursor, emits no paused input and resumes only with focus");
            }
            using (var acknowledged=new ManualResetEvent(false))
            using (var cancellation=new CancellationTokenSource()) {
                var pauseWindow=new WindowSink(); var pauseClient=new Fake { TargetId=0 }; Exception failure=null;
                var session=new PauseSession(delegate { return false; },delegate { return false; },delegate { acknowledged.Set(); });
                var gated=new PausableSink(pauseWindow,session);
                var pauseRunner=new Runner(gated,delegate { },new CaveConfig(),pauseClient,Runner.LoadHuntLibrary(root),session);
                var thread=new Thread(delegate() { try { pauseRunner.Run("Hunt.run({route={{x=103,y=100,z=7}}})",cancellation.Token); } catch (OperationCanceledException) { } catch (Exception e) { failure=e; } });
                thread.Start();
                try {
                    if (!acknowledged.WaitOne(2000)) throw new Exception("Focus loss did not pause the hunt.");
                    cancellation.Cancel();
                    if (!thread.Join(1000) || failure!=null || pauseWindow.Actions.Count!=0) throw new Exception("Stop did not cancel a paused hunt without inputs.",failure);
                } finally { cancellation.Cancel(); thread.Join(2000); }
                Console.WriteLine("PASS: focus loss pauses a hunt and STOP cancels the paused session without input");
            }
            using (var acknowledged=new ManualResetEvent(false))
            using (var cancellation=new CancellationTokenSource()) {
                var pauseWindow=new WindowSink(); var pauseClient=new Fake { TargetId=0, NoCreatures=true }; Exception failure=null;
                var session=new PauseSession(delegate { return true; },delegate { return false; },delegate(string message) { if (message.StartsWith("PAUSE:")) acknowledged.Set(); });
                pauseWindow.AfterKey=delegate {
                    string key=pauseWindow.Actions[pauseWindow.Actions.Count-1];
                    if (key=="D") pauseClient.X++;
                    if (pauseWindow.Actions.Count==1) session.RequestPause();
                };
                var pauseRunner=new Runner(new PausableSink(pauseWindow,session),delegate { },new CaveConfig(),pauseClient,Runner.LoadHuntLibrary(root),session);
                var thread=new Thread(delegate() { try { pauseRunner.Run("Hunt.run({route={{x=100,y=100,z=7},{x=103,y=100,z=7}}})",cancellation.Token); } catch (Exception e) { failure=e; } });
                thread.Start();
                try {
                    if (!acknowledged.WaitOne(2000)) throw new Exception("Moving hunt did not acknowledge pause.");
                    pauseClient.X=102; pauseClient.Health=110; // Manual movement and damage while paused.
                    if (thread.Join(150) || String.Join("|",pauseWindow.Actions.ToArray())!="D") throw new Exception("Paused hunt emitted movement or healing input.");
                    session.RequestResume();
                    if (!thread.Join(2000)) throw new Exception("Resumed hunt did not complete its current waypoint.");
                    if (failure!=null) throw new Exception("Hunt resume failed.",failure);
                    if (String.Join("|",pauseWindow.Actions.ToArray())!="D|2|D") throw new Exception("Resume replayed the old route, lost healing or sent a stale action.");
                } finally { cancellation.Cancel(); thread.Join(2000); }
                Console.WriteLine("PASS: moving hunt resumes its saved waypoint from manual position; healing is suspended until resume");
            }
        }
    }
}
