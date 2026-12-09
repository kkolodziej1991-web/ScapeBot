using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;

namespace LuaActions
{
    public static class SelectiveLootTests
    {
        sealed class Data : IContainerData,IClientData,IWorldData,IMapData
        {
            public bool Open,UnreadPage,Full,FailRead,ApplyTransfer=true,CloseWorks=true,ConsumeFood=true,RefreshGroundOnOpen;
            public int Reads;
            public bool Stacked,OtherOnTop;
            public bool DestinationClosed,DestinationWrongType,DestinationUnreadPage;
            public string BagInstance="bag",BagItemInstance="bag-root",GroundInstance="ground";
            public string CorpseName="Dead pirate";
            public List<ContainerItem> Source=new List<ContainerItem> {Item(42,3,"wanted"),Item(99,1,"leave")};
            public List<ContainerItem> Bag=new List<ContainerItem>();
            public ClientInfo Info {get {return new ClientInfo();}}
            public PlayerSnapshot Player() {return new PlayerSnapshot {X=100,Y=100,Z=7,Health=245,MaxHealth=245};}
            public string ReadValue(long a,string t) {throw new NotSupportedException();}
            public WorldSnapshot World() {return new WorldSnapshot {Player=Player(),Creatures=new CreatureSnapshot[0]};}
            public TileSnapshot Tile(int x,int y,int z) {
                var t=new TileSnapshot {X=x,Y=y,Z=z,Walkable=true,Items=new TileItem[0]};
                if(x==101 && y==100) {
                    var body=new TileItem {Id=18190,Instance=GroundInstance,Container=true,DragTop=Stacked && !OtherOnTop};
                    t.Items=Stacked ? new[]{body,new TileItem {Id=18190,Instance="lower",Container=true,DragTop=OtherOnTop}} : new[]{body};
                }
                return t;
            }
            public ContainerSnapshot[] Containers() {
                Reads++;
                if(FailRead)throw new InvalidOperationException("Fixture container changed");
                for(int i=0;i<Source.Count;i++) Source[i].Slot=i;
                var dest=new ContainerSnapshot {Id=5,ItemId=DestinationWrongType?2853:2854,Name="Backpack",Instance=BagInstance,ItemInstance=BagItemInstance,Capacity=Full ? Bag.Count : 20,TotalSize=Bag.Count+(DestinationUnreadPage?1:0),Items=Bag.ToArray()};
                if(!Open) return DestinationClosed?new ContainerSnapshot[0]:new[]{dest};
                var source=new ContainerSnapshot {Id=3,ItemId=18190,Name=CorpseName,Instance="corpse",Capacity=40,TotalSize=Source.Count+(UnreadPage ? 1 : 0),Items=Source.ToArray()};
                return DestinationClosed?new[]{source}:new[]{dest,source};
            }
            public void Move(int slot) {if(!ApplyTransfer)return;var item=Source[slot];Source.RemoveAt(slot);Bag.Add(Item(item.Id,item.Count,"arrived"));}
            public void Eat(int slot) {if(!ConsumeFood || slot<0 || slot>=Source.Count)return;var item=Source[slot];if(item.Count<=1)Source.RemoveAt(slot);else Source[slot]=Item(item.Id,item.Count-1,item.Instance);}
        }
        sealed class Sink : IWindowActionSink,IItemDragSink
        {
            public bool DragAllowed=true;
            public bool CanDrag {get {return DragAllowed;}}
            public int Drags,Closes,FoodClicks,Opens;public readonly Data Data;public Action BeforeDrop;
            public Sink(Data data) {Data=data;}
            public Size ClientSize {get {return new Size(800,600);}}
            public void Check() {}
            public bool TryCancelWalk() {return true;}
            public void Key(string key,int hold,CancellationToken token) {throw new Exception("Unexpected key");}
            public void Click(int x,int y,string button,CancellationToken token) {token.ThrowIfCancellationRequested();if(x==432 && y==300 && button=="right") {Opens++;Data.Open=true;if(Data.RefreshGroundOnOpen)Data.GroundInstance="refreshed";return;}if(button=="right" && y>=100) {int slot=(x-400)/34+(y-100)/34*4;if(slot<0 || slot>=Data.Source.Count || x!=400+(slot%4)*34 || y!=100+(slot/4)*34)throw new Exception("Bad food projection");FoodClicks++;Data.Eat(slot);return;}if(x!=500 || y!=60 || button!="left")throw new Exception("Bad close projection");Closes++;if(Data.CloseWorks)Data.Open=false;}
            public bool Drag(int x,int y,int tx,int ty,Func<bool> validate,CancellationToken token) {
                token.ThrowIfCancellationRequested();if(!validate())return false;
                if(BeforeDrop!=null)BeforeDrop();if(!validate())return false;
                int slot=(x-400)/34+(y-100)/34*4;
                if(slot<0 || slot>=Data.Source.Count || x!=400+(slot%4)*34 || y!=100+(slot/4)*34 || tx!=600+(Data.Bag.Count%4)*34 || ty!=100+(Data.Bag.Count/4)*34) throw new Exception("Bad slot projection");
                Drags++;Data.Move(slot);return true;
            }
        }
        static ContainerItem Item(int id,int count,string instance) {return new ContainerItem {Id=id,Count=count,Instance=instance,Stackable=count>1};}
        static LootOptions Config() {return new LootOptions {Enabled=true,ItemIds="42",CorpseContainerId=3,DestinationContainerId=5,DestinationBagType=2854,Width=800,Height=600,CloseX=500,CloseY=60,CorpseGrid=new LootGrid {X=400,Y=100},BagGrid=new LootGrid {X=600,Y=100}};}
        static LootOptions VariantConfig() {
            var c=Config();c.ItemIds="";c.MonsterRules=new List<MonsterLootRule>{
                new MonsterLootRule {Monster="Troll",Items=new List<NamedLootItem>{new NamedLootItem {Name="base item",Slug="base-item",ClientId=42},new NamedLootItem {Name="gold coin",Slug="gold-coin",ClientId=3031}}},
                new MonsterLootRule {Monster="Twisted Troll",LootNovelItems=true,CompareLootWith="Troll"}};
            return c;
        }
        static void Check(bool ok,string message) {if(!ok)throw new Exception(message);Console.WriteLine("PASS: "+message);}
        static string Tick(SelectiveLootSession session,Data data,long now) {return session.Tick("tile:body",18190,now,delegate {data.Open=true;return true;},delegate {return true;},CancellationToken.None);}
        static void ConfigPersistence()
        {
            string root=Path.Combine(Path.GetTempPath(),"LuaActions-loot-settings-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            string path=Path.Combine(root,"loot-settings.json");
            try {
                var options=LootOptions.Load(root);
                Check(!options.Enabled && options.CorpseGrid!=null && options.BagGrid!=null,"missing loot settings load editable defaults");
                File.WriteAllText(path,"null");
                options=LootOptions.Load(root);options.Validate();
                Check(!options.Enabled && options.KnownIds().Contains(18190) && options.CorpseGrid.X==-1 && options.BagGrid.X==-1,"JSON null loot settings restore default detection and uncalibrated grids");
                File.WriteAllText(path,"{\"Enabled\":false,\"ItemIds\":\"99, 42\"}");
                options=LootOptions.Load(root);options.Validate();
                Check(options.KnownIds().Contains(18190) && options.PriorityIds()[0]==99 && options.CorpseGrid.Columns==4 && options.BagGrid.Rows==5,"older loot settings preserve priorities and acquire missing grid defaults");
                var draft=Config();draft.CorpseGrid=null;draft.BagGrid=null;draft.KnownCorpseIds="123";draft.ItemIds="99, 42";
                var serializer=new System.Web.Script.Serialization.JavaScriptSerializer();
                File.WriteAllText(path,serializer.Serialize(draft));
                options=LootOptions.Load(root);
                Check(options.Enabled && options.CorpseGrid!=null && options.BagGrid!=null && options.KnownCorpseIds=="123" && options.ItemIds=="99, 42" && options.CorpseContainerId==3 && options.DestinationContainerId==5 && options.CloseX==500 && options.Width==800,"null grids are repaired without discarding an enabled calibration draft");
                bool calibrationRequired=false;
                try {options.Validate();} catch(ArgumentException e) {calibrationRequired=e.Message.IndexOf("Calibrate",StringComparison.OrdinalIgnoreCase)>=0;}
                Check(calibrationRequired,"enabled draft with repaired grids produces calibration guidance instead of a null-reference failure");
                options.Save(root);
                var restored=LootOptions.Load(root);
                string saved=File.ReadAllText(path);
                Check(restored.Enabled && restored.ItemIds=="99, 42" && restored.CorpseGrid.X==-1 && saved.Contains("\"CorpseGrid\"") && saved.Contains("\"DestinationContainerId\""),"incomplete loot drafts round-trip with existing JSON property names");
                var specialOnly=Config();specialOnly.Enabled=false;specialOnly.SpecialLootWhenGoldOnly=true;
                var restoredSpecial=specialOnly.Copy();
                Check(!restoredSpecial.Enabled && restoredSpecial.SpecialLootWhenGoldOnly,"special-only gold mode survives settings copies without enabling ordinary item loot");
                File.WriteAllText(path,"{broken json");
                bool malformedReported=false;
                try {LootOptions.Load(root);} catch(ArgumentException) {malformedReported=true;}
                Check(malformedReported,"malformed loot JSON remains an error for the UI to report");
            }
            finally {
                File.Delete(path);File.Delete(path+".bak");File.Delete(path+".tmp");Directory.Delete(root);
            }
        }
        static void SelectedDestinationReadinessTests()
        {
            var data=new Data();var check=new SelectedLootReadiness(Config(),data);
            Check(check.Check(0,false).Ready && data.Reads==1,"selected-destination hint reads one valid destination");
            data.DestinationWrongType=true;
            Check(check.Check(249,false).Ready && data.Reads==1,"selected-destination hint reuses a bounded 250ms cache without per-decision container scans");
            var wrong=check.Check(250,false);
            Check(!wrong.Ready && wrong.Reason.Contains("expected backpack type 2854") && data.Reads==2,"changed destination type suspends optional item retries after the cache deadline");
            data.DestinationWrongType=false;
            Check(check.Check(500,false).Ready && data.Reads==3,"restored selected destination re-enables retained work without restarting the hunt");
            data.DestinationUnreadPage=true;
            Check(!check.Check(750,false).Ready,"unread destination pages suspend optional item retries");
            data.DestinationUnreadPage=false;data.Full=true;
            Check(!check.Check(1000,false).Ready,"full selected destination suspends optional item retries without blocking initial basic loot");
            data.Full=false;data.DestinationClosed=true;
            Check(!check.Check(1250,false).Ready,"closed selected destination suspends optional item retries");
            data.DestinationClosed=false;data.FailRead=true;
            Check(!check.Check(1500,false).Ready,"unavailable container observation suspends optional item retries without inventing readiness");
            data.FailRead=false;int reads=data.Reads;
            var disabled=Config();disabled.Enabled=false;
            Check(new SelectedLootReadiness(disabled,data).Check(0,false).Ready && data.Reads==reads,"gold-only mode does not read destination containers for a disabled optional transfer feature");
            var changedIndex=Config();changedIndex.DestinationContainerId=9;changedIndex.DestinationBagName="Backpack";
            var activeCheck=new SelectedLootReadiness(changedIndex,data);
            Check(!activeCheck.Check(0,true).Ready && activeCheck.Check(1,false).Ready && activeCheck.Check(1,false).DestinationContainerId==5,"readiness cannot rebind during a transaction but recovers one uniquely matching destination between attempts");
        }
        static void UnavailableDestinationTests()
        {
            foreach(string issue in new[]{"closed","wrong-type","unread-page"}) {
                var data=new Data {DestinationClosed=issue=="closed",DestinationWrongType=issue=="wrong-type",DestinationUnreadPage=issue=="unread-page"};
                var sink=new Sink(data);var logs=new List<string>();var session=new SelectiveLootSession(Config(),data,sink,logs.Add);
                Func<long,string> tick=now=>session.Tick("fallback",18190,now,delegate{sink.Click(432,300,"right",CancellationToken.None);return true;},delegate{return true;},CancellationToken.None);
                Check(tick(0)=="pending" && sink.Opens==1 && sink.Drags==0 && logs.Exists(l=>l.Contains("basic corpse right-click sent")),"unavailable "+issue+" item destination permits one basic corpse right-click without claiming item collection");
                // Recovery cannot change the identity contract in the middle of
                // this opening-only attempt. The next retained attempt may loot.
                data.DestinationClosed=data.DestinationWrongType=data.DestinationUnreadPage=false;
                Check(tick(100)=="pending" && sink.Closes==1 && tick(200)=="basic-only" && sink.Opens==1 && sink.Drags==0 && session.VerifiedTransfers==0 && data.Source.Count==2 && data.Bag.Count==0 && session.ActiveKey=="" && session.BasicLootKey=="fallback","basic-only attempt verifies owned window closure and retains exact click evidence and selected items after "+issue+" destination recovery");
                tick(300);tick(400);tick(500);
                Check(tick(600)=="complete" && sink.Opens==2 && sink.Drags==1 && session.VerifiedTransfers==1,"a later attempt resumes verified selected-item transfers after "+issue+" destination recovery");
            }
            var existing=new Data {Open=true,DestinationClosed=true};var existingSink=new Sink(existing);var existingSession=new SelectiveLootSession(Config(),existing,existingSink,delegate{});
            Check(existingSession.Tick("blocked",18190,0,delegate{throw new Exception("Opened over pre-existing corpse");},delegate{return true;},CancellationToken.None)=="deferred" && existingSink.Opens==0 && existingSink.Closes==0,"missing item destination never permits adopting or closing a pre-existing corpse window");
            var moved=new Data {DestinationClosed=true};var movedSink=new Sink(moved);var movedLog=new List<string>();var movedSession=new SelectiveLootSession(Config(),moved,movedSink,movedLog.Add);
            Check(movedSession.Tick("moved",18190,0,delegate{throw new Exception("Opened after player movement");},delegate{return false;},CancellationToken.None)=="deferred" && movedSink.Opens==0 && !movedLog.Exists(l=>l.Contains("right-click sent")),"basic fallback still requires fresh world validity and never logs an unsent click");
            var active=new Data();var activeSink=new Sink(active);var activeSession=new SelectiveLootSession(Config(),active,activeSink,delegate{});
            Func<long,string> activeTick=now=>activeSession.Tick("active",18190,now,delegate{activeSink.Click(432,300,"right",CancellationToken.None);return true;},delegate{return true;},CancellationToken.None);
            activeTick(0);activeTick(100);active.DestinationClosed=true;
            Check(activeTick(200)=="deferred" && activeSink.Opens==1 && activeSink.Drags==1 && activeSink.Closes==1 && activeSession.VerifiedTransfers==0,"destination loss during an active item transfer defers owned cleanup without a new basic click or false transfer acknowledgement");
            var runtimeData=new Data {DestinationClosed=true};var runtimeSink=new Sink(runtimeData);var runtimeLog=new List<string>();
            new Runner(runtimeSink,runtimeLog.Add,new CaveConfig(),runtimeData,null,null,null,null,null,Config()).Run(@"
local c={x=101,y=100,z=7,id=18190,instance='ground'}
local v={cx=400,cy=300,step=32,width=800,height=600}
assert(World.loot(c,v)=='pending')
assert(c.basicLootSent==true)
bot.wait(100)
assert(World.loot(c,v)=='pending')
assert(World.loot(c,v)=='basic-only')
",CancellationToken.None);
            Check(runtimeSink.Opens==1 && runtimeSink.Drags==0 && runtimeSink.Closes==1 && runtimeData.Source.Count==2 && runtimeLog.Exists(l=>l.Contains("basic corpse right-click sent")),"main hunt dispatch right-clicks one corpse with a missing selected-item destination and keeps its selected loot unverified");
            runtimeData=new Data {DestinationClosed=true};runtimeSink=new Sink(runtimeData);
            new Runner(runtimeSink,delegate{},new CaveConfig(),runtimeData,null,null,null,null,null,Config()).Run(@"
local c={x=101,y=100,z=7,id=18190,instance='ground'}
local v={cx=400,cy=300,step=32,width=800,height=600}
assert(World.loot(c,v)=='pending' and c.basicLootSent==true)
assert(World.cancelLoot()==false)
assert(World.cancelLoot()==true and c.basicLootSent==true)
",CancellationToken.None);
            Check(runtimeSink.Opens==1 && runtimeSink.Closes==1 && runtimeSink.Drags==0 && runtimeData.Source.Count==2,"native interrupted basic cleanup preserves exact Lua corpse click evidence without another open or transfer");
        }
        public static void Run()
        {
            SelectedDestinationReadinessTests();
            UnavailableDestinationTests();
            foreach(bool itemLoot in new[]{true,false}) {
                var ordinaryConfig=Config();ordinaryConfig.Enabled=itemLoot;ordinaryConfig.SpecialLootWhenGoldOnly=true;ordinaryConfig.ItemIds="";
                ordinaryConfig.MonsterRules=new List<MonsterLootRule>{
                    new MonsterLootRule {Monster="Skeleton",Items=new List<NamedLootItem>{new NamedLootItem {Name="bone",Slug="bone",ClientId=42}}},
                    new MonsterLootRule {Monster="Demon Skeleton",Items=new List<NamedLootItem>{new NamedLootItem {Name="throwing star",Slug="throwing-star",ClientId=3287},new NamedLootItem {Name="time ring",Slug="time-ring",ClientId=3053}}}};
                var ordinaryData=new Data {CorpseName="slain skeleton",Source=new List<ContainerItem>{Item(3287,2,"stars"),Item(3053,1,"ring")}};
                var ordinarySink=new Sink(ordinaryData);var ordinarySession=new SelectiveLootSession(ordinaryConfig,ordinaryData,ordinarySink,delegate{});
                Func<long,string> demonTick=now=>ordinarySession.Tick("demon",18190,now,delegate{ordinaryData.Open=true;return true;},delegate{return true;},CancellationToken.None,"Demon Skeleton");
                demonTick(0);demonTick(100);
                Check(demonTick(200)=="complete" && ordinarySink.Drags==0 && ordinaryData.Source.Count==2 && ordinaryData.Bag.Count==0 && ordinarySession.RelevantItems=="",
                    "ordinary Demon Skeleton leaves unchecked stars/ring and creates no collected-item alert; item loot="+itemLoot);
            }
            ConfigPersistence();
            OpenCorpseTests();
            var blockedData=new Data();var blockedSink=new Sink(blockedData) {DragAllowed=false};var savedConfig=Config();var blockedLogs=new List<string>();
            new Runner(blockedSink,blockedLogs.Add,new CaveConfig(),blockedData,null,null,null,null,null,savedConfig).Run(@"
assert(World.loot({x=101,y=100,z=7,id=18190,instance='ground'},
{cx=400,cy=300,step=32,width=800,height=600}) == true)
",CancellationToken.None);
            Check(blockedSink.Drags==0 && blockedSink.Closes==0 && blockedData.Source.Count==2 && savedConfig.Enabled && blockedLogs.Exists(delegate(string l){return l.Contains("gesperrt");}),"blocked item loot falls back explicitly to gold right-click without dragging, container navigation or changing saved selections");
            bool blocked=false;try{new SelectiveLootSession(savedConfig,blockedData,blockedSink,delegate{});}catch(InvalidOperationException e){blocked=e.Message.Contains("gesperrt");}
            Check(blocked && blockedSink.Drags==0,"direct selective session cannot bypass disabled drag capability");
            var destinationSetup=Config();
            destinationSetup.AssignDestination(new ContainerSnapshot {Id=5,ItemId=2854,Name="Backpack"});
            Check(destinationSetup.BagGrid.X==600 && destinationSetup.BagGrid.Spacing==34,"reselecting the same destination preserves its calibration");
            destinationSetup.AssignDestination(new ContainerSnapshot {Id=6,ItemId=2854,Name="Other backpack"});
            Check(destinationSetup.DestinationContainerId==6 && destinationSetup.BagGrid.X==-1 && destinationSetup.BagGrid.Y==-1 && destinationSetup.BagGrid.Spacing==0 && destinationSetup.CorpseGrid.X==400,"different destination cannot inherit stale drop coordinates even with the same bag type");
            Check(!LootSetup.Enable(destinationSetup) && destinationSetup.Copy().DestinationBagName=="Other backpack","changed destination requires recalibration and retains its display name");
            bool wrongDestination=false;try{destinationSetup.AssignDestination(new ContainerSnapshot {Id=3,ItemId=18190,Name="Dead pirate"});}catch(ArgumentException){wrongDestination=true;}
            Check(wrongDestination && destinationSetup.DestinationContainerId==6,"rejecting corpse as destination leaves the chosen backpack intact");
            var rebound=Config();rebound.DestinationBagName="Backpack";
            var reopened=new ContainerSnapshot {Id=9,ItemId=2854,Name="backpack",Instance="new",ItemInstance="new-root",Capacity=20,TotalSize=0,Items=new ContainerItem[0]};
            var reboundLog=new List<string>();
            Check(rebound.ResolveDestination(new[]{reopened},true,reboundLog.Add)==reopened && rebound.DestinationContainerId==9 && reboundLog.Count==1,"closed target window rebinds to the one open bag with matching type and saved name");
            var ambiguous=Config();ambiguous.DestinationBagName="Backpack";
            Check(ambiguous.ResolveDestination(new[]{reopened,new ContainerSnapshot {Id=10,ItemId=2854,Name="Backpack",Items=new ContainerItem[0]}},true,delegate{})==null && ambiguous.DestinationContainerId==5,"multiple identical backpacks remain ambiguous and never change the saved destination");
            Check(ambiguous.ResolveDestination(new[]{reopened},false,delegate{})==null && ambiguous.DestinationContainerId==5,"an active loot transaction never rebinds its destination window");
            foreach(bool destinationFirst in new[]{true,false}) {
                var swapped=Config();var bag=new ContainerSnapshot {Id=3,ItemId=26500,Name="evil backpack"};
                var corpse=new ContainerSnapshot {Id=5,ItemId=6302,Name="dead wyvern"};
                if(destinationFirst) {
                    swapped.AssignDestination(bag);
                    Check(swapped.CorpseContainerId==-1 && swapped.CorpseGrid.X==-1 && swapped.CloseX==-1 && swapped.DestinationContainerId==3,"choosing the reopened backpack releases its obsolete corpse role");
                    swapped.AssignCorpse(corpse);
                } else {
                    swapped.AssignCorpse(corpse);
                    Check(swapped.DestinationContainerId==-1 && swapped.DestinationBagType==0 && swapped.BagGrid.X==-1 && swapped.CorpseContainerId==5,"choosing the newly opened corpse releases its obsolete destination role");
                    swapped.AssignDestination(bag);
                }
                Check(swapped.CorpseContainerId==5 && swapped.DestinationContainerId==3 && swapped.DestinationBagType==26500 && swapped.Enabled && swapped.ItemIds=="42","reversed live window IDs can be reassigned in either order without losing loot preferences");
                Check(swapped.CorpseGrid.X==-1 && swapped.BagGrid.X==-1 && !LootSetup.Enable(swapped),"reassignment still requires calibration before transfers are enabled");
                var mappingJson=new System.Web.Script.Serialization.JavaScriptSerializer();string before=mappingJson.Serialize(swapped);
                bool wrongSource=false;try{swapped.AssignCorpse(bag);}catch(ArgumentException){wrongSource=true;}
                Check(wrongSource && before==mappingJson.Serialize(swapped),"selecting a backpack as corpse cannot clear or damage the valid mapping");
                bool wrongTarget=false;try{swapped.AssignDestination(corpse);}catch(ArgumentException){wrongTarget=true;}
                Check(wrongTarget && before==mappingJson.Serialize(swapped),"selecting an actual corpse as destination preserves the valid mapping");
            }
            var setup=Config();setup.Enabled=false;setup.ItemIds="";
            Check(LootSetup.Enable(setup) && setup.Enabled,"configured setup enables automatic special drops without selecting normal items or defining manual variant rules");
            setup.Enabled=false;
            setup.MonsterRules=new List<MonsterLootRule> {new MonsterLootRule {Monster="Dragon",Items=new List<NamedLootItem>{new NamedLootItem {Name="Fixture",Slug="fixture",Selected=true}}}};
            Check(LootSetup.Issues(setup).Exists(delegate(string issue){return issue.Contains("client names are missing");}) && !LootSetup.Enable(setup),"setup explains missing client catalog names before activation");
            setup.AssignItem("fixture",42);
            Check(LootSetup.Enable(setup) && setup.Enabled,"nested-bag setup uses live parent-button detection without a sixth calibration point");
            setup.ParentX=480;setup.ParentY=60;
            Check(LootSetup.Enable(setup) && setup.Enabled && LootSetup.Issues(setup).Count==0,"complete named loot setup activates through the guided overview");
            setup.Enabled=false;var draft=setup.Copy();
            Check(!draft.Enabled && draft.MonsterRules[0].Items[0].Selected && draft.MonsterRules[0].Items[0].ClientId==42 && draft.ParentX==480,"switching to gold-only preserves selections and calibration for later");
            draft.CorpseContainerId=draft.DestinationContainerId;
            Check(!LootSetup.Enable(draft),"guided setup rejects the same window for corpse and destination");
            draft=setup.Copy();draft.SearchNestedContainers=false;draft.ParentX=-1;draft.ParentY=-1;
            Check(LootSetup.Enable(draft),"direct-item setup does not require the unused back arrow when bag search is disabled");
            foreach(string monster in new[]{"Dragon","Dragon Lord",""}) {
                var namedData=new Data();var namedSink=new Sink(namedData);var namedConfig=Config();namedConfig.ItemIds="";
                namedConfig.MonsterRules=new List<MonsterLootRule> {new MonsterLootRule {Monster="Dragon",Items=new List<NamedLootItem>{new NamedLootItem {Name="Fixture crystal",Slug="fixture-crystal",ClientId=42,Selected=true}}}};
                new Runner(namedSink,delegate{},new CaveConfig(),namedData,null,null,null,null,null,namedConfig).Run(@"
local c={x=101,y=100,z=7,id=18190,instance='ground',targetName='"+monster+@"'}
local v={cx=400,cy=300,step=32,width=800,height=600}
assert(World.loot(c,v)=='pending')
bot.wait(100)
assert(World.loot(c,v)=='pending')
"+(monster=="Dragon" ? "assert(World.loot(c,v)=='pending')\n" : "")+"assert(World.loot(c,v)=='complete')",CancellationToken.None);
                Check(namedSink.Drags==(monster=="Dragon" ? 1 : 0),"named loot runtime transfers only the selected monster's mapped items: "+(monster=="" ? "unknown" : monster));
            }
            var variantData=new Data();var variantSink=new Sink(variantData);var variantSession=new SelectiveLootSession(VariantConfig(),variantData,variantSink,delegate{});
            Func<long,string> variantTick=delegate(long now){return variantSession.Tick("variant",18190,now,delegate{variantData.Open=true;return true;},delegate{return true;},CancellationToken.None,"Twisted Troll");};
            variantTick(0);variantTick(100);variantTick(200);
            Check(variantTick(300)=="complete" && variantSink.Drags==1 && variantData.Bag.Count==1 && variantData.Bag[0].Id==99 && variantData.Source.Count==1 && variantData.Source[0].Id==42,"variant loot transfers only the item type absent from the complete base table");
            var specialOnlyConfig=VariantConfig();specialOnlyConfig.Enabled=false;specialOnlyConfig.SpecialLootWhenGoldOnly=true;
            var specialOnlyData=new Data();specialOnlyData.Source=new List<ContainerItem>{Item(42,1,"ordinary"),Item(99,1,"special")};var specialOnlySink=new Sink(specialOnlyData);
            var specialOnlySession=new SelectiveLootSession(specialOnlyConfig,specialOnlyData,specialOnlySink,delegate{});
            Func<long,string> specialOnlyTick=delegate(long now){return specialOnlySession.Tick("special-only",18190,now,delegate{specialOnlyData.Open=true;return true;},delegate{return true;},CancellationToken.None,"Twisted Troll");};
            specialOnlyTick(0);specialOnlyTick(100);Check(specialOnlySession.RelevantItems=="item 99","opened special corpse exposes the actual selected drop for the overlay without another client read");specialOnlyTick(200);
            Check(specialOnlyTick(300)=="complete" && specialOnlySink.Drags==1 && specialOnlyData.Bag.Count==1 && specialOnlyData.Bag[0].Id==99 && specialOnlyData.Source.Count==1 && specialOnlyData.Source[0].Id==42,"gold-only mode transfers novel special-monster loot while leaving ordinary selected drops untouched");
            specialOnlyData=new Data();var specialOnlyRuntimeSink=new Sink(specialOnlyData);
            new Runner(specialOnlyRuntimeSink,delegate{},new CaveConfig(),specialOnlyData,null,null,null,null,null,specialOnlyConfig).Run(@"
local c={x=101,y=100,z=7,id=18190,instance='ground',targetName='Twisted Troll',novelMonster=true,lootPriority=true}
local v={cx=400,cy=300,step=32,width=800,height=600}
local first=World.loot(c,v);if first~='pending' then error('special-only first='..tostring(first)) end
bot.wait(100)
local second=World.loot(c,v);if second~='pending' then error('special-only second='..tostring(second)) end
local third=World.loot(c,v);if third~='pending' then error('special-only third='..tostring(third)) end
local fourth=World.loot(c,v);if fourth~='complete' then error('special-only fourth='..tostring(fourth)) end",CancellationToken.None);
            Check(specialOnlyRuntimeSink.Drags==1 && specialOnlyData.Bag.Count==1 && specialOnlyData.Bag[0].Id==99 && specialOnlyData.Source.Count==1 && specialOnlyData.Source[0].Id==42,"world runtime dispatches only a marked special corpse to selective loot while global item-loot is off");
            variantData=new Data();variantSink=new Sink(variantData);variantSession=new SelectiveLootSession(VariantConfig(),variantData,variantSink,delegate{});
            Func<long,string> ordinaryTick=delegate(long now){return variantSession.Tick("ordinary",18190,now,delegate{variantData.Open=true;return true;},delegate{return true;},CancellationToken.None,"Troll");};
            ordinaryTick(0);ordinaryTick(100);
            Check(ordinaryTick(200)=="complete" && variantSink.Drags==0 && variantData.Bag.Count==0,"ordinary base corpse does not inherit the preceding variant selection");
            var goblinConfig=Config();goblinConfig.MonsterRules=new List<MonsterLootRule>{new MonsterLootRule {Monster="Goblin",Items=new List<NamedLootItem>{new NamedLootItem {Name="bone club",Slug="bone-club",ClientId=3337},new NamedLootItem {Name="unmapped normal",Slug="unmapped-normal"}}}};
            var goblinData=new Data();goblinData.Source=new List<ContainerItem>{Item(42,1,"general-selected"),Item(3337,1,"normal-goblin"),Item(9001,1,"arcane-ore")};var goblinSink=new Sink(goblinData);
            var goblinSession=new SelectiveLootSession(goblinConfig,goblinData,goblinSink,delegate{});Func<long,string> goblinTick=delegate(long now){return goblinSession.Tick("forsaken",18190,now,delegate{goblinData.Open=true;return true;},delegate{return true;},CancellationToken.None,"Forsaken Goblin");};
            goblinTick(0);goblinTick(100);goblinTick(200);goblinTick(300);
            Check(goblinTick(400)=="complete" && goblinSink.Drags==2 && goblinData.Bag[0].Id==9001 && goblinData.Bag[1].Id==42 && goblinData.Source.Count==1 && goblinData.Source[0].Id==3337,"automatic Forsaken Goblin variant moves novel loot before general selected loot and leaves an unselected normal Goblin drop");
            var unknownBaseConfig=Config();unknownBaseConfig.MonsterRules=new List<MonsterLootRule>();
            var unknownBaseData=new Data();unknownBaseData.Source=new List<ContainerItem>{Item(9101,1,"variant-first"),Item(9102,2,"variant-second")};var unknownBaseSink=new Sink(unknownBaseData);
            var unknownBaseSession=new SelectiveLootSession(unknownBaseConfig,unknownBaseData,unknownBaseSink,delegate{});Func<long,string> unknownBaseTick=delegate(long now){return unknownBaseSession.Tick("chaotic-larva",18190,now,delegate{unknownBaseData.Open=true;return true;},delegate{return true;},CancellationToken.None,"Chaotic Larva");};
            unknownBaseTick(0);unknownBaseTick(100);unknownBaseTick(200);unknownBaseTick(300);
            Check(unknownBaseTick(400)=="complete" && unknownBaseSink.Drags==2 && unknownBaseData.Bag.Count==2 && unknownBaseData.Source.Count==0,"recognized special prefix safely loots every direct item when the normal monster has no saved base table");
            var foodData=new Data();foodData.Source=new List<ContainerItem>{Item(3577,2,"corpse-meat"),Item(42,1,"wanted-after-food")};var foodSink=new Sink(foodData);
            var foodSession=new SelectiveLootSession(Config(),foodData,foodSink,delegate{},new Dictionary<int,string>{{3577,"meat"}},10000);
            Func<long,string> foodTick=delegate(long now){return foodSession.Tick("food-corpse",18190,now,delegate{foodData.Open=true;return true;},delegate{return true;},CancellationToken.None,"Troll");};
            foodTick(0);foodTick(100);foodTick(200);foodTick(300);
            Check(foodTick(400)=="complete" && foodSink.FoodClicks==1 && foodSink.Drags==1 && foodData.Bag[0].Id==42 && foodData.Source.Count==1 && foodData.Source[0].Id==3577 && foodData.Source[0].Count==1,"corpse food is eaten directly before selected loot and is never dragged to the destination");
            foodData=new Data{ConsumeFood=false};foodData.Source=new List<ContainerItem>{Item(3577,1,"full-meat"),Item(42,1,"wanted-after-full")};foodSink=new Sink(foodData);
            foodSession=new SelectiveLootSession(Config(),foodData,foodSink,delegate{},new Dictionary<int,string>{{3577,"meat"}},10000);
            Func<long,string> fullTick=delegate(long now){return foodSession.Tick("full-corpse",18190,now,delegate{foodData.Open=true;return true;},delegate{return true;},CancellationToken.None,"Troll");};
            fullTick(0);fullTick(100);fullTick(1100);fullTick(1200);
            Check(fullTick(1300)=="complete" && foodSink.FoodClicks==1 && foodSink.Drags==1 && foodData.Source.Count==1 && foodData.Source[0].Id==3577,"unconsumed corpse food is tried once, left in place and never blocks the remaining loot transaction");
            var protectedData=new Data();var protectedSink=new Sink(protectedData);
            new Runner(protectedSink,delegate{},new CaveConfig(),protectedData,null,null,null,null,null,Config()).Run(@"
World.runeHealing(true,{runeX=400,runeY=100,selfX=400,selfY=300,width=800,height=600},65,1250,40)
local c={x=101,y=100,z=7,id=18190,instance='ground'}
local v={cx=400,cy=300,step=32,width=800,height=600}
assert(World.loot(c,v)=='pending')
bot.wait(100)
assert(World.loot(c,v)=='pending')
assert(World.loot(c,v)=='deferred')",CancellationToken.None);
            Check(protectedSink.Drags==0 && protectedData.Source.Count==2 && protectedData.Bag.Count==0,"runtime defers a loot grid overlapping the rune without moving any inventory item");
            var data=new Data();var sink=new Sink(data);var session=new SelectiveLootSession(Config(),data,sink,delegate{});
            Check(Tick(session,data,0)=="pending" && sink.Drags==0,"selective loot waits for corpse container opening");
            Check(Tick(session,data,100)=="pending" && sink.Drags==1 && data.Bag[0].Count==3,"selected item stack uses ordinary drag into calibrated bag slot");
            Check(session.RelevantItems=="item 42 x3","selected stack name and count remain available until the corpse transaction result is published");
            Check(session.ObservedCorpseId==18190 && session.ObservedCorpseName=="pirate","confirmed opened root records its corpse type and monster name for visible ground discovery");
            Check(Tick(session,data,200)=="pending" && data.Source.Count==1 && data.Source[0].Id==99 && sink.Closes==1,"selected loot checks source decrease and destination gain, leaves unwanted items and closes corpse");
            Check(Tick(session,data,300)=="complete","only confirmed selected-loot completion returns complete");
            data=new Data {ApplyTransfer=false};sink=new Sink(data);session=new SelectiveLootSession(Config(),data,sink,delegate{});
            Tick(session,data,0);Tick(session,data,100);
            Check(Tick(session,data,500)=="pending" && Tick(session,data,1700)=="deferred" && data.Source.Count==2,"unconfirmed transfer is bounded and never marked looted");
            data=new Data {ApplyTransfer=false};sink=new Sink(data);session=new SelectiveLootSession(Config(),data,sink,delegate{});
            Tick(session,data,0);Tick(session,data,100);data.Source.RemoveAt(0);
            Check(Tick(session,data,1700)=="deferred","source item disappearing without destination gain is not proof of collection");
            data=new Data {Full=true};data.Bag.Add(Item(77,1,"existing"));sink=new Sink(data);session=new SelectiveLootSession(Config(),data,sink,delegate{});
            Tick(session,data,0);Check(Tick(session,data,100)=="deferred" && sink.Drags==0,"full destination defers corpse without dragging");
            data=new Data {UnreadPage=true};sink=new Sink(data);session=new SelectiveLootSession(Config(),data,sink,delegate{});
            Tick(session,data,0);Check(Tick(session,data,100)=="deferred" && sink.Drags==0,"unread corpse pages cannot be declared empty");
            data=new Data();sink=new Sink(data);session=new SelectiveLootSession(Config(),data,sink,delegate{});
            sink.BeforeDrop=delegate {data.Source[0]=Item(99,1,"swapped");};
            Tick(session,data,0);Check(Tick(session,data,100)=="pending" && sink.Drags==0,"slot identity is rechecked before drop");
            data=new Data();sink=new Sink(data);session=new SelectiveLootSession(Config(),data,sink,delegate{});
            Tick(session,data,0);data.BagInstance="reopened";
            Check(Tick(session,data,100)=="deferred" && sink.Drags==0,"replaced destination bag blocks transfer");
            data=new Data {Open=true};sink=new Sink(data);session=new SelectiveLootSession(Config(),data,sink,delegate{});
            Check(Tick(session,data,0)=="deferred" && sink.Drags==0 && sink.Closes==0,"an already-open unrelated corpse window is not adopted or closed");
            data=new Data {CloseWorks=false};data.Source.Clear();sink=new Sink(data);session=new SelectiveLootSession(Config(),data,sink,delegate{});
            Tick(session,data,0);Tick(session,data,100);
            Check(Tick(session,data,1700)=="pending" && sink.Closes==2,"failed close acknowledgement retries the owned window without declaring completion");
            Check(Tick(session,data,2500)=="pending" && sink.Closes==3,"owned completion close is retried at most twice");
            Check(Tick(session,data,3300)=="deferred" && sink.Closes==3,"failed close acknowledgement remains unverified after the bounded retries");
            data=new Data();sink=new Sink(data);session=new SelectiveLootSession(Config(),data,sink,delegate{});
            using(var cancellation=new CancellationTokenSource()) {cancellation.Cancel();bool stopped=false;try {session.Tick("x",18190,0,delegate {throw new Exception("Opened after cancellation");},delegate{return true;},cancellation.Token);}catch(OperationCanceledException){stopped=true;}Check(stopped && sink.Drags==0,"cancelled selective loot emits no input");}
            data=new Data();sink=new Sink(data);session=new SelectiveLootSession(Config(),data,sink,delegate{});
            Check(session.Tick("delayed",18190,0,delegate{return true;},delegate{return true;},CancellationToken.None)=="pending" && !data.Open,"fixture starts a pending corpse click whose window has not appeared yet");
            Check(!session.Cancel(50,CancellationToken.None) && session.ActivePhase=="AwaitingCancelOpen","interrupt retains ownership while a just-clicked corpse window is still arriving");
            data.Open=true;
            Check(!session.Cancel(100,CancellationToken.None) && !data.Open && sink.Closes==1 && session.ActivePhase=="AwaitingCancelClose","late corpse window is adopted and receives one verified close");
            Check(session.Cancel(150,CancellationToken.None) && session.ActiveKey=="","interrupted corpse cleanup completes only after the close is observed");
            data=new Data {CloseWorks=false};sink=new Sink(data);var cleanupLog=new List<string>();session=new SelectiveLootSession(Config(),data,sink,cleanupLog.Add);
            Tick(session,data,0);Tick(session,data,100);
            Check(!session.Cancel(150,CancellationToken.None) && !session.Cancel(900,CancellationToken.None) && !session.Cancel(1650,CancellationToken.None),"failed corpse close cleanup permits only three identity-guarded attempts");
            Check(session.Cancel(2400,CancellationToken.None) && session.ActiveKey=="" && sink.Closes==3 && data.Open && session.VerifiedTransfers==0 && cleanupLog.Exists(l=>l.Contains("cleanup unconfirmed")),"unconfirmed cleanup releases combat movement without claiming collection or closing an unrelated window");
            data=new Data();sink=new Sink(data);cleanupLog=new List<string>();session=new SelectiveLootSession(Config(),data,sink,cleanupLog.Add);
            Tick(session,data,0);data.FailRead=true;bool cleanupReadFailed=false;
            try {session.Cancel(50,CancellationToken.None);}catch(InvalidOperationException){cleanupReadFailed=true;}
            Check(cleanupReadFailed && session.ActiveKey!="" && session.Cancel(2550,CancellationToken.None) && session.ActiveKey=="" && sink.Closes==0 && data.Open && cleanupLog.Exists(l=>l.Contains("cleanup unconfirmed")),"persistent read failure cannot extend interrupted loot cleanup past its independent deadline");
            var config=Config();var copy=config.Copy();config.ItemIds="99";
            var priority=Config();priority.ItemIds="99, 42, 99";
            Check(priority.Copy().PriorityIds()[0]==99 && priority.PriorityIds().Count==2,"loot priority order survives persistence and duplicate IDs");
            data=new Data();sink=new Sink(data);session=new SelectiveLootSession(priority,data,sink,delegate{});
            Tick(session,data,0);Tick(session,data,100);
            Check(data.Bag.Count==1 && data.Bag[0].Id==99 && data.Source[0].Id==42,"highest-priority wanted item is taken before earlier container slots");
            Tick(session,data,200);
            Check(data.Bag.Count==2 && data.Bag[1].Id==42 && sink.Drags==2,"next prioritized transfer uses fresh shifted source and destination slots");
            Tick(session,data,300);Check(Tick(session,data,400)=="complete","priority looting still requires transfer and close verification");
            var json=new System.Web.Script.Serialization.JavaScriptSerializer();
            var legacy=json.Deserialize<LootOptions>("{\"Enabled\":false,\"ItemIds\":\"\"}");legacy.Validate();
            Check(legacy.KnownIds().Contains(18190) && legacy.KnownIds().Contains(6023),"older gold-only settings inherit known corpse types, including Larva, without requiring calibration");
            var custom=new LootOptions {KnownCorpseIds="123, 456, 123"};
            Check(custom.Copy().KnownIds().Count==2 && custom.Copy().KnownIds().Contains(456),"custom known corpse IDs survive settings serialization and deduplicate");
            bool invalidCorpse=false;try {new LootOptions {KnownCorpseIds="0"}.Validate();}catch(ArgumentException){invalidCorpse=true;}
            Check(invalidCorpse,"invalid corpse IDs are rejected even in gold-only mode");
            Check(copy.SelectedIds().Contains(42) && !copy.SelectedIds().Contains(99) && copy.CorpseGrid.X==400,"loot selection and calibration survive serialization without sharing mutable settings");
            data=new Data();sink=new Sink(data);session=new SelectiveLootSession(Config(),data,sink,delegate{});
            sink.BeforeDrop=delegate {data.FailRead=true;};Tick(session,data,0);
            Check(Tick(session,data,100)=="pending" && Tick(session,data,200)=="pending" && Tick(session,data,1700)=="deferred" && sink.Drags==0,"persistent unstable reads defer selected loot after a bounded recovery window without transferring an unknown item");
            data=new Data();sink=new Sink(data);session=new SelectiveLootSession(Config(),data,sink,delegate{});
            Tick(session,data,0);data.FailRead=true;
            Check(Tick(session,data,100)=="pending" && data.Open && sink.Drags==0 && sink.Closes==0,"transient read failure retains the already-open corpse without sending another input");
            data.FailRead=false;Tick(session,data,200);Tick(session,data,300);
            Check(Tick(session,data,400)=="complete" && data.Bag.Count==1 && sink.Drags==1,"recovered container data resumes and completes the original transaction without reopening");
            data=new Data();sink=new Sink(data);session=new SelectiveLootSession(Config(),data,sink,delegate{});
            Tick(session,data,0);Tick(session,data,100);data.FailRead=true;
            Check(Tick(session,data,200)=="pending" && sink.Drags==1,"read failure after a transfer preserves its pending acknowledgement");
            data.FailRead=false;Tick(session,data,300);
            Check(Tick(session,data,400)=="complete" && sink.Drags==1,"late transfer confirmation cannot send a duplicate drag");
            data=new Data();sink=new Sink(data);session=new SelectiveLootSession(Config(),data,sink,delegate{});
            Tick(session,data,0);int reads=data.Reads;
            Check(session.Tick("different corpse",18190,100,delegate {throw new Exception("Opened competing corpse");},delegate {throw new Exception("Unneeded world check");},CancellationToken.None)=="busy" && data.Reads==reads,"competing corpse returns busy without redundant container or world reads");
            Tick(session,data,14900);data.FailRead=true;
            Check(Tick(session,data,15100)=="deferred","read recovery never extends the overall transaction deadline");
            data=new Data {FailRead=true};sink=new Sink(data);session=new SelectiveLootSession(Config(),data,sink,delegate{});
            Check(Tick(session,data,0)=="deferred" && !data.Open && sink.Drags==0,"initial unreadable container data does not invent an open transaction");
            data=new Data();sink=new Sink(data);
            new Runner(sink,delegate{},new CaveConfig(),data,null,null,null,null,null,Config()).Run(@"
local c={x=101,y=100,z=7,id=18190,instance='ground'}
local view={cx=400,cy=300,step=32,width=800,height=600}
assert(#World.containers()==1)
assert(World.loot(c,view)=='pending')
assert(World.loot(c,view)=='pending')
assert(World.state().lootPhase=='AwaitingOpen')
bot.wait(100)
assert(World.loot(c,view)=='pending')
assert(World.loot(c,view)=='pending')
assert(World.loot(c,view)=='complete')",CancellationToken.None);
            Check(sink.Drags==1 && sink.Closes==1 && data.Bag[0].Id==42 && data.Source[0].Id==99,"Lua runtime opens, transfers, verifies and closes selected loot through simulated native dispatch");
            data=new Data {RefreshGroundOnOpen=true};sink=new Sink(data);
            new Runner(sink,delegate{},new CaveConfig(),data,null,null,null,null,null,Config()).Run(@"
local c={x=101,y=100,z=7,id=18190,instance='ground'}
local view={cx=400,cy=300,step=32,width=800,height=600}
assert(World.loot(c,view)=='pending')
bot.wait(100)
assert(World.loot(c,view)=='pending')
assert(World.loot(c,view)=='pending')
assert(World.loot(c,view)=='complete')",CancellationToken.None);
            Check(sink.Drags==1 && sink.Closes==1 && data.GroundInstance=="refreshed","owned corpse window survives a ground-object pointer refresh and completes normally");
            data=new Data();sink=new Sink(data);var discoveredConfig=Config();discoveredConfig.KnownCorpseIds="";
            new Runner(sink,delegate{},new CaveConfig(),data,null,null,null,null,null,discoveredConfig).Run(@"
local c={x=101,y=100,z=7,id=18190,instance='ground'}
local view={cx=400,cy=300,step=32,width=800,height=600}
assert(not World.tile(101,100,7).items[1].knownCorpse)
assert(World.loot(c,view)=='pending')
assert(World.state().lootOwner=='101:100:7:18190:ground')
bot.wait(100)
assert(World.loot(c,view)=='pending')
local item=World.tile(101,100,7).items[1]
assert(item.knownCorpse and item.corpseName=='pirate')
assert(World.state().lootPhase=='AwaitingTransfer')
assert(not World.cancelLoot())
assert(World.state().lootPhase=='AwaitingCancelClose')
assert(World.cancelLoot())
assert(World.state().lootOwner=='')",CancellationToken.None);
            Check(!data.Open && sink.Closes==1,"runtime shares authoritative loot ownership and learns ground corpse types only after opening a named root");
            data=new Data {Stacked=true};sink=new Sink(data);
            new Runner(sink,delegate{},new CaveConfig(),data,null,null,null,null,null,Config()).Run(@"
local c={x=101,y=100,z=7,id=18190,instance='ground'}
local view={cx=400,cy=300,step=32,width=800,height=600}
assert(World.loot(c,view)=='pending')
bot.wait(100)
assert(World.loot(c,view)=='pending')
assert(World.loot(c,view)=='pending')
assert(World.loot(c,view)=='complete')",CancellationToken.None);
            Check(sink.Drags==1 && sink.Closes==1,"identified upper corpse supports full selective-loot transaction without separating first");
            data=new Data {Stacked=true,OtherOnTop=true};sink=new Sink(data);
            new Runner(sink,delegate{},new CaveConfig(),data,null,null,null,null,null,Config()).Run(@"
World.loot({x=101,y=100,z=7,id=18190,instance='ground'},
{cx=400,cy=300,step=32,width=800,height=600})",CancellationToken.None);
            Check(!data.Open && sink.Drags==0,"selective loot cannot open a buried corpse even with same item type above it");
            ReaderTest();
        }
        static void OpenCorpseTests() {
            var data=new Data {Open=true};var sink=new Sink(data);var cfg=Config();cfg.SearchNestedContainers=false;
            var session=new SelectiveLootSession(cfg,data,sink,delegate{});var all=data.Containers();session.BeginOpened(all[1],all[0],0);
            Check(session.TickOpened(100,delegate{return true;},CancellationToken.None)=="pending" && sink.Drags==1,"opened-corpse test transfers from the existing window without reopening it");
            session.TickOpened(200,delegate{return true;},CancellationToken.None);
            Check(session.TickOpened(300,delegate{return true;},CancellationToken.None)=="complete" && session.VerifiedTransfers==1 && sink.Closes==1 && data.Bag.Count==1 && data.Source[0].Id==99,"opened-corpse test confirms arrival, preserves unwanted items and closes only its corpse");
            data.Open=true;data.Source=new List<ContainerItem> {Item(42,1,"next-body-item")};all=data.Containers();session.BeginOpened(all[1],all[0],1000);
            session.TickOpened(1100,delegate{return true;},CancellationToken.None);session.TickOpened(1200,delegate{return true;},CancellationToken.None);
            Check(session.TickOpened(1300,delegate{return true;},CancellationToken.None)=="complete" && sink.Drags==2,"a newly opened corpse reuses the same configured window and destination");
            data=new Data {Open=true};data.Source.Clear();sink=new Sink(data);session=new SelectiveLootSession(cfg,data,sink,delegate{});all=data.Containers();session.BeginOpened(all[1],all[0],0);
            session.TickOpened(100,delegate{return true;},CancellationToken.None);
            Check(session.TickOpened(200,delegate{return true;},CancellationToken.None)=="complete" && session.VerifiedTransfers==0 && sink.Drags==0,"empty-corpse test reports zero transfers and checks close handling");
            data=new Data {Open=true,ApplyTransfer=false};sink=new Sink(data);session=new SelectiveLootSession(cfg,data,sink,delegate{});all=data.Containers();session.BeginOpened(all[1],all[0],0);
            session.TickOpened(100,delegate{return true;},CancellationToken.None);
            Check(session.TickOpened(1700,delegate{return true;},CancellationToken.None)=="deferred" && session.VerifiedTransfers==0,"test never reports success from a drag cursor without target gain");
            data=new Data {Open=true};sink=new Sink(data);session=new SelectiveLootSession(cfg,data,sink,delegate{});all=data.Containers();
            all[1].ItemId=2854;all[1].Name="Backpack";bool rejected=false;
            try{session.BeginOpened(all[1],all[0],0);}catch(InvalidOperationException){rejected=true;}
            Check(rejected && sink.Drags==0 && sink.Closes==0,"test refuses an own backpack assigned as corpse");
            data=new Data {Open=true};sink=new Sink(data);session=new SelectiveLootSession(cfg,data,sink,delegate{});all=data.Containers();session.BeginOpened(all[1],all[0],0);
            sink.BeforeDrop=delegate{data.BagItemInstance="replacement-root";};
            session.TickOpened(100,delegate{return true;},CancellationToken.None);
            Check(sink.Drags==0 && session.VerifiedTransfers==0,"destination root changing inside an unchanged container object prevents drop");
        }
        static void ReaderTest()
        {
            var bytes=new Dictionary<long,byte>();
            Action<long,byte[]> write=delegate(long a,byte[] b) {for(int i=0;i<b.Length;i++)bytes[a+i]=b[i];};
            Action<long,long> ptr=delegate(long a,long v) {write(a,BitConverter.GetBytes(v));};
            Action<long,int> num=delegate(long a,int v) {write(a,BitConverter.GetBytes(v));};
            Func<long,int,byte[]> read=delegate(long a,int n) {var b=new byte[n];for(int i=0;i<n;i++){byte value;if(bytes.TryGetValue(a+i,out value))b[i]=value;}return b;};
            const long image=0x100000,head=1000,node=1100,container=1200,rootItem=1500,deque=2000,block=3000,item=4000;
            ptr(image+0xEFD3B0,head);ptr(image+0xEFD3B8,1);ptr(head+8,node);
            ptr(node,head);ptr(node+16,head);num(node+32,3);ptr(node+40,container);
            ptr(container,image+0xB657E0);num(container+0x24,40);ptr(container+0x28,rootItem);
            write(container+0x38,System.Text.Encoding.UTF8.GetBytes("dead test"));ptr(container+0x48,9);ptr(container+0x50,15);
            num(container+0x5c,1);ptr(container+0x70,deque);ptr(container+0x78,8);ptr(container+0x80,3);ptr(container+0x88,1);
            ptr(rootItem,image+0xB66140);write(rootItem+0x40,BitConverter.GetBytes((ushort)18190));
            ptr(deque+3*8,block);ptr(block,item);ptr(item,image+0xB66140);write(item+0x40,BitConverter.GetBytes((ushort)42));write(item+0x44,BitConverter.GetBytes((ushort)7));
            var result=ContainerReader.Read(read,image,delegate(int id){return id==42;});
            Check(result.Length==1 && result[0].Name=="dead test" && result[0].ItemId==18190 && result[0].Items[0].Count==7,"container reader decodes root identity, name, offset deque and stack count from fixture memory");
            result=ContainerReader.Read(read,image,delegate{return false;},delegate(int id){return id==42;});
            Check(result[0].Items[0].Container && !result[0].Items[0].Stackable,"container item classification uses the client container flag independently of stacking");
            int headers=0;bool rejected=false;
            try {ContainerReader.Read(delegate(long a,int n) {if(a==container && ++headers==2)ptr(container+0x88,2);return read(a,n);},image,delegate{return true;});} catch(InvalidOperationException) {rejected=true;}
            Check(rejected,"container reader rejects a changing snapshot");
            ptr(node+40,0);Check(ContainerReader.Read(read,image,delegate{return true;}).Length==0,"closed/null registry entries are excluded from open containers");
            ptr(image+0xEFD3B8,65);rejected=false;try {ContainerReader.Read(read,image,delegate{return true;});}catch(InvalidOperationException){rejected=true;}
            Check(rejected,"container registry traversal is bounded");
        }
    }
}
