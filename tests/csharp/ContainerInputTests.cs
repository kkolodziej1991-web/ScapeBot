using System;
using System.Drawing;
using System.Threading;
using System.Web.Script.Serialization;

namespace LuaActions {
    public static class ContainerInputTests {
        internal sealed class Fixture : IWindowActionSink,IVerifiedContainerDragSink,IContainerData,IVerifiedClickSink {
            public LootOptions Config=new LootOptions {Enabled=true,ItemIds="42",CorpseContainerId=3,DestinationContainerId=5,DestinationBagType=2854,Width=800,Height=600,CloseX=530,CloseY=70,ParentX=490,ParentY=70,CorpseGrid=new LootGrid {X=410,Y=110,Rows=2},BagGrid=new LootGrid {X=610,Y=110,Rows=2}};
            public ContainerUiSnapshot Ui=new ContainerUiSnapshot {ClientBounds=new Rectangle(0,0,800,600)};
            public int Downs,Ups,Cancels,Clicks;public Action OnDestination;public bool Closed;public Point LastClick;
            public bool SimulateTransfer,PrependTransfers,RefreshTransferViews;public Point LastFrom,LastTo;public Action<Point,string> OnClick;
            public Action BeforeClickPress;public int ClickPresses,UiReads;
            public Action AfterClickPress;
            public int WalkCancels;
            public bool CancelWalkAllowed=true;
            public Fixture() {
                Ui.Windows.Add(Window(3,18190,"Dead pirate","A0","A1",410,new[]{new ContainerItem {Id=42,Count=2,Slot=0,Instance="A2"}}));
                Ui.Windows.Add(Window(5,2854,"Backpack","B0","B1",610,new ContainerItem[0]));
                Ui.Windows[0].CloseBounds=new Rectangle(525,65,12,12);Ui.Windows[0].BackBounds=new Rectangle(485,65,12,12);
                Ui.Windows[0].CloseUnobstructed=Ui.Windows[0].BackUnobstructed=true;
            }
            static ContainerUiWindow Window(int id,int type,string name,string instance,string item,int x,ContainerItem[] items) {
                var w=new ContainerUiWindow {Bounds=new Rectangle(x-20,60,155,132),IdentityMatched=true,Container=new ContainerSnapshot {Id=id,ItemId=type,Name=name,Instance=instance,ItemInstance=item,Items=items,Capacity=8,TotalSize=items.Length}};
                for(int i=0;i<8;i++)w.Slots.Add(new ContainerUiSlot {Slot=i,Bounds=new Rectangle(x-15+i%4*34,95+i/4*34,30,30),IdentityMatched=true,Visible=true,Unobstructed=true,ItemId=i<items.Length ? items[i].Id : 0});return w;
            }
            public ContainerUiSnapshot Read(){UiReads++;var json=new JavaScriptSerializer();return json.Deserialize<ContainerUiSnapshot>(json.Serialize(Ui));}
            public ContainerSnapshot[] Containers(){var snapshot=Read();var all=new System.Collections.Generic.List<ContainerSnapshot>();for(int i=0;i<snapshot.Windows.Count;i++)if(i!=0 || !Closed)all.Add(snapshot.Windows[i].Container);return all.ToArray();}
            public static void Items(ContainerUiWindow w,params ContainerItem[] items) {
                w.Container.Items=items;w.Container.TotalSize=items.Length;
                for(int i=0;i<items.Length;i++)items[i].Slot=i;
                foreach(var slot in w.Slots){slot.ItemId=slot.Slot<items.Length ? items[slot.Slot].Id : 0;slot.Count=slot.Slot<items.Length ? items[slot.Slot].Count : 0;}
            }
            public ContainerLootSink Sink(IWindowActionSink inner=null) {var result=new ContainerLootSink(inner ?? this,Read,Config);var copy=Read();result.Bind(copy.Windows[0].Container,copy.Windows[1].Container);return result;}
            public Size ClientSize {get{return new Size(800,600);}}
            public void Check(){}
            public bool TryCancelWalk(){WalkCancels++;return CancelWalkAllowed;}
            public void Key(string key,int hold,CancellationToken token){throw new Exception("Unexpected key");}
            public void Click(int x,int y,string button,CancellationToken token){token.ThrowIfCancellationRequested();Clicks++;LastClick=new Point(x,y);if(OnClick!=null)OnClick(LastClick,button);else Closed=true;}
            public bool CanVerifyClicks {get{return true;}}
            public void ClickVerified(Point point,VerifiedClickKind kind,Action verify,CancellationToken token) {
                Native.ClickGesture(point,delegate(Point p){if(BeforeClickPress!=null)BeforeClickPress();},delegate{ClickPresses++;if(AfterClickPress!=null)AfterClickPress();},
                    delegate(bool completed){if(completed)Click(point.X,point.Y,VerifiedInput.Button(kind),token);},delegate{},Check,delegate{},delegate(Point p){},delegate(int ms){},token,VerifiedInput.HoldMs(kind),verify,20,kind==VerifiedClickKind.TargetAttack?verify:null);
            }
            public bool DragContainer(Point from,Point to,ContainerDragCheck guard,Func<bool> validate,CancellationToken token) {
                LastFrom=from;LastTo=to;
                bool sent=Native.DragGesture(from,to,delegate(Point p){if(p==to && OnDestination!=null)OnDestination();},delegate{Downs++;},delegate{Ups++;},delegate{Cancels++;},Check,delegate{return validate() && guard.Verify();},token);
                if(sent && SimulateTransfer) {
                    var source=new System.Collections.Generic.List<ContainerItem>(Ui.Windows[0].Container.Items);
                    var destination=new System.Collections.Generic.List<ContainerItem>(Ui.Windows[1].Container.Items);
                    foreach(var slot in Ui.Windows[0].Slots)if(slot.Bounds.Contains(from)){destination.Insert(PrependTransfers?0:destination.Count,source[slot.Slot]);source.RemoveAt(slot.Slot);break;}
                    Items(Ui.Windows[0],source.ToArray());Items(Ui.Windows[1],destination.ToArray());
                    if(RefreshTransferViews){Ui.Windows[0].Container.Instance+="-updated";Ui.Windows[1].Container.Instance+="-updated";}
                }
                return sent;
            }
        }
        static void Check(bool condition,string message){if(!condition)throw new Exception(message);Console.WriteLine("PASS: fixed container input "+message);}
        static void Reject(Action action,string message){bool rejected=false;try{action();}catch(InvalidOperationException){rejected=true;}Check(rejected,message);}
        static bool Drag(ContainerLootSink sink,CancellationToken token){return sink.Drag(410,110,610,110,delegate{return true;},token);}
        static void OccupiedSourceWindowTests() {
            foreach(string scenario in new[]{"transfer","missing","ambiguous","cancel","open-corpse"}) {
                var f=new Fixture {Closed=true,SimulateTransfer=true};f.Config.AutomaticSlots=true;f.Config.CorpseContainerId=6;
                var occupied=new ContainerUiWindow {Container=new ContainerSnapshot {Id=6,ItemId=scenario=="open-corpse"?18190:24063,Name=scenario=="open-corpse"?"Dead pirate":"blue quiver",Instance="quiver",ItemInstance="quiver-root",Items=new[]{new ContainerItem {Id=16142,Count=100,Instance="arrows"}},Capacity=4,TotalSize=1}};
                f.Ui.Windows.Add(occupied);
                var log=new System.Collections.Generic.List<string>();int opens=0;
                var session=new SelectiveLootSession(f.Config,f,f.Sink(),log.Add);
                string first=session.Tick("body",18190,0,delegate{opens++;if(scenario!="missing"&&scenario!="cancel")f.Closed=false;if(scenario=="ambiguous")f.Ui.Windows.Add(new ContainerUiWindow {Container=new ContainerSnapshot {Id=7,ItemId=18190,Name="Dead pirate",Instance="other",Items=new ContainerItem[0]}});return true;},delegate{return true;},CancellationToken.None);
                if(scenario=="open-corpse") {
                    Check(first=="deferred"&&opens==0&&f.ClickPresses==0,"already-open corpse still blocks a new automatic transaction");continue;
                }
                Check(first=="pending"&&opens==1&&log.Exists(x=>x.Contains("leaving it untouched")),"occupied quiver window permits one ground-corpse click: "+scenario);
                if(scenario=="cancel") {
                    Check(!session.Cancel(50,CancellationToken.None)&&f.ClickPresses==0,"cancellation never adopts or closes the pre-existing quiver");
                    f.Closed=false;
                    Check(!session.Cancel(100,CancellationToken.None)&&f.Closed&&session.Cancel(200,CancellationToken.None),"late corpse is rebound and closed after cancellation while the quiver stays open");
                } else {
                    session.Tick("body",18190,100,delegate{if(scenario!="missing")throw new Exception("Repeated corpse click");opens++;return true;},delegate{return true;},CancellationToken.None);
                    session.Tick("body",18190,scenario=="transfer"?200:2100,delegate{if(scenario!="missing")throw new Exception("Repeated corpse click");opens++;return true;},delegate{return true;},CancellationToken.None);
                    if(scenario=="transfer") {
                        Check(session.Tick("body",18190,300,delegate{throw new Exception("Repeated corpse click");},delegate{return true;},CancellationToken.None)=="complete"&&session.VerifiedTransfers==1&&log.Exists(x=>x.Contains("6 -> 3")),"occupied quiver assignment rebinds to the new corpse and verifies the transfer");
                    } else Check(f.Downs==0&&f.ClickPresses==0,"missing or ambiguous new corpses never transfer or close any window: "+scenario);
                }
                Check(Array.Exists(f.Containers(),c=>c.Id==6&&c.Instance=="quiver"&&c.Items[0].Count==100),"pre-existing quiver and arrows remain untouched: "+scenario);
            }
        }
        static void OpeningWindowTests() {
            var f=new Fixture {Closed=true,SimulateTransfer=true};f.Config.AutomaticSlots=true;f.Config.CorpseContainerId=6;
            var log=new System.Collections.Generic.List<string>();
            var session=new SelectiveLootSession(f.Config,f,f.Sink(),log.Add);
            Func<long,string> tick=now=>session.Tick("body",18190,now,delegate{f.Closed=false;return true;},delegate{return true;},CancellationToken.None);
            Check(tick(0)=="pending" && tick(100)=="pending" && f.Downs==1,
                "newly opened corpse in window 3 replaces saved window 6 and uses verified slot geometry");
            tick(200);
            Check(tick(300)=="complete" && session.VerifiedTransfers==1 && f.Closed && log.Exists(x=>x.Contains("6 -> 3")),
                "rebound corpse completes only after destination gain and confirmed close");
            foreach(string scenario in new[]{"preexisting","ambiguous","assigned-ambiguous","assigned-wrong-type","wrong-type","manual","covered"}) {
                f=new Fixture {Closed=true,SimulateTransfer=true};f.Config.AutomaticSlots=scenario!="manual";f.Config.CorpseContainerId=6;
                if(scenario=="assigned-ambiguous" || scenario=="assigned-wrong-type")f.Config.CorpseContainerId=3;
                var extra=new ContainerUiWindow {Container=new ContainerSnapshot {Id=7,ItemId=18190,Name="Dead pirate",Instance="other",Items=new ContainerItem[0]}};
                if(scenario=="preexisting")f.Ui.Windows.Add(extra);
                if(scenario=="wrong-type" || scenario=="assigned-wrong-type")f.Ui.Windows[0].Container.ItemId=2854;
                if(scenario=="covered")f.Ui.Windows[1].Slots[0].Unobstructed=false;
                session=new SelectiveLootSession(f.Config,f,f.Sink(),delegate{});
                session.Tick("body",18190,0,delegate{if(scenario!="preexisting")f.Closed=false;if(scenario=="ambiguous" || scenario=="assigned-ambiguous")f.Ui.Windows.Add(extra);return true;},delegate{return true;},CancellationToken.None);
                session.Tick("body",18190,100,delegate{throw new Exception("Repeated open");},delegate{return true;},CancellationToken.None);
                if(scenario!="covered")session.Tick("body",18190,2100,delegate{throw new Exception("Repeated open");},delegate{return true;},CancellationToken.None);
                Check(f.Downs==0 && f.ClickPresses==0,"automatic source discovery sends no transfer or close for "+scenario);
            }
            f=new Fixture {Closed=true};f.Config.AutomaticSlots=true;f.Config.CorpseContainerId=6;
            session=new SelectiveLootSession(f.Config,f,f.Sink(),delegate{});
            session.Tick("body",18190,0,delegate{return true;},delegate{return true;},CancellationToken.None);
            Check(!session.Cancel(50,CancellationToken.None),"interrupted click waits for its source before cleanup");
            f.Closed=false;
            Check(!session.Cancel(100,CancellationToken.None) && f.Closed && f.Downs==0 && session.Cancel(200,CancellationToken.None),
                "late corpse with changed window ID is closed safely during cancellation");
        }
        static void MissingDestinationFallbackTests() {
            foreach(string scenario in new[]{"close","replaced","moved-button"}) {
                var f=new Fixture {Closed=true};f.Config.AutomaticSlots=true;
                var input=f.Sink();f.Ui.Windows.RemoveAt(1);int opens=0;
                var session=new SelectiveLootSession(f.Config,f,input,delegate{});
                Func<long,string> tick=now=>session.Tick("fallback",18190,now,delegate{opens++;f.Closed=false;return true;},delegate{return true;},CancellationToken.None);
                Check(tick(0)=="pending" && opens==1 && f.Downs==0,"automatic basic corpse opening does not require a selected-item destination");
                if(scenario=="replaced")f.BeforeClickPress=delegate{f.Ui.Windows[0].Container.ItemInstance="replaced-before-close";};
                if(scenario=="moved-button")f.BeforeClickPress=delegate{f.Ui.Windows[0].CloseBounds=new Rectangle(510,65,12,12);};
                Check(tick(100)=="pending","missing-destination fallback yields to observation during guarded source cleanup");
                if(scenario=="moved-button") {
                    f.BeforeClickPress=null;
                    Check(tick(200)=="pending" && tick(300)=="basic-only" && f.Closed && opens==1 && f.Downs==0 && f.ClickPresses==1,"rejected fallback close retries only its moved close button and never starts a transfer with a missing destination");
                } else Check(tick(200)==(scenario=="replaced"?"deferred":"basic-only") && opens==1 && f.Downs==0 && session.VerifiedTransfers==0 && (scenario=="replaced"?f.ClickPresses==0&&!f.Closed:f.ClickPresses==1&&f.Closed),
                    scenario=="replaced"?"missing-destination cleanup rejects a corpse-root replacement before mouse-down and never closes the replacement":"missing-destination cleanup closes only its owned corpse through verified native button geometry");
            }
        }
        public static void Run() {
            OccupiedSourceWindowTests();
            OpeningWindowTests();
            MissingDestinationFallbackTests();
            VerifyClickChanges();
            var automatic=new Fixture();automatic.Config.AutomaticSlots=true;automatic.Config.BagGrid.Columns=1;
            Fixture.Items(automatic.Ui.Windows[1],new ContainerItem {Id=99,Count=1,Instance="existing"});
            var autoSink=automatic.Sink();Point from,to;
            Check(autoSink.Transfer(0,1,delegate{return true;},CancellationToken.None,out from,out to) && to==new Point(644,110),"automatic destination slot 2 uses the real second column despite a saved one-column grid");
            automatic=new Fixture();automatic.Config.AutomaticSlots=true;automatic.Config.DestinationBagName="Backpack";automatic.Ui.Windows[1].Container.Id=9;
            autoSink=automatic.Sink();
            Check(autoSink.Transfer(0,0,delegate{return true;},CancellationToken.None,out from,out to) && to==new Point(610,110),"verified container sink adopts an explicitly resolved destination window ID before a new transfer");
            automatic=new Fixture();automatic.Config.AutomaticSlots=true;automatic.Config.CorpseGrid.X=10;automatic.Config.CloseX=10;
            Fixture.Items(automatic.Ui.Windows[0],new ContainerItem {Id=99,Count=1,Instance="unselected"},new ContainerItem {Id=42,Count=1,Instance="wand"});
            automatic.SimulateTransfer=true;autoSink=automatic.Sink();
            var session=new SelectiveLootSession(automatic.Config,automatic,autoSink,delegate{});
            session.BeginOpened(automatic.Ui.Windows[0].Container,automatic.Ui.Windows[1].Container,0);
            Check(session.TickOpened(100,delegate{return true;},CancellationToken.None)=="pending" && automatic.LastFrom==new Point(444,110),"selected item in the second source slot transfers using verified native slot geometry");
            Check(session.TickOpened(200,delegate{return true;},CancellationToken.None)=="pending" && automatic.Closed && automatic.LastClick==new Point(531,71),"automatic cleanup uses the actual corpse close button despite an obsolete calibration");
            Check(session.TickOpened(300,delegate{return true;},CancellationToken.None)=="complete" && session.VerifiedTransfers==1 && automatic.Ui.Windows[1].Container.Count(42)==1,"automatic transfer finishes only after source loss, backpack gain and corpse close");
            automatic=new Fixture();automatic.Config.AutomaticSlots=true;
            Fixture.Items(automatic.Ui.Windows[0],new ContainerItem {Id=3577,Count=2,Slot=0,Instance="corpse-meat"});
            automatic.OnClick=delegate(Point point,string button){if(point!=new Point(410,110) || button!="right")throw new Exception("Wrong corpse food input");Fixture.Items(automatic.Ui.Windows[0],new ContainerItem {Id=3577,Count=1,Slot=0,Instance="corpse-meat"});};
            automatic.BeforeClickPress=delegate{automatic.Ui.Windows[0].Slots[0].Unobstructed=false;};autoSink=automatic.Sink();
            autoSink.UseItem(0,3577,"corpse-meat",delegate{return true;},CancellationToken.None);
            Check(automatic.ClickPresses==1 && automatic.LastClick==new Point(410,110) && automatic.Ui.Windows[0].Container.Count(3577)==1,"verified corpse-food right-click tolerates only the hover tooltip and reaches the exact source slot");
            automatic=new Fixture();automatic.Config.AutomaticSlots=true;autoSink=automatic.Sink();
            automatic.Ui.Windows[1].Slots[0].Unobstructed=false;
            Reject(delegate{Point a,b;autoSink.Transfer(0,0,delegate{return true;},CancellationToken.None,out a,out b);},"automatic slot detection still rejects covered destinations");Check(automatic.Downs==0,"covered automatic target never picks up an item");
            automatic=new Fixture();automatic.Config.AutomaticSlots=true;autoSink=automatic.Sink();
            automatic.OnDestination=delegate{automatic.Ui.Windows[1].Slots[0].Bounds.Offset(0,35);};
            Reject(delegate{Point a,b;autoSink.Transfer(0,0,delegate{return true;},CancellationToken.None,out a,out b);},"automatic drag rejects a slot moving before mouse release");
            Check(automatic.Cancels==1 && automatic.Ups==1,"changed automatic layout cancels and releases the held mouse");
            automatic=new Fixture();automatic.Config.AutomaticSlots=true;automatic.Config.CorpseGrid.X=automatic.Config.BagGrid.X=-1;automatic.Config.CloseX=-1;
            Check(LootSetup.Issues(automatic.Config).Count==0,"automatic setup needs selected items and two assigned windows, without manual pixel calibration");
            automatic=new Fixture();automatic.Config.AutomaticSlots=true;automatic.Config.SearchNestedContainers=true;automatic.Config.BagGrid.Columns=1;automatic.SimulateTransfer=true;
            Fixture.Items(automatic.Ui.Windows[0],new ContainerItem {Id=2853,Count=1,Instance="inner-bag",Container=true});
            Fixture.Items(automatic.Ui.Windows[1],new ContainerItem {Id=99,Count=1,Instance="existing"});
            automatic.OnClick=delegate(Point point,string button) {
                var w=automatic.Ui.Windows[0];
                if(button=="right") {w.Container.ItemId=2853;w.Container.Name="bag";w.Container.Instance="child";w.Container.ItemInstance="child-root";Fixture.Items(w,new ContainerItem {Id=42,Count=1,Instance="wand"});}
                else if(w.BackBounds.Contains(point)) {w.Container.ItemId=18190;w.Container.Name="Dead pirate";w.Container.Instance="A0";w.Container.ItemInstance="A1";Fixture.Items(w,new ContainerItem {Id=2853,Count=1,Instance="inner-bag",Container=true});}
                else if(w.CloseBounds.Contains(point))automatic.Closed=true;
                else throw new Exception("Unexpected nested loot click");
            };
            session=new SelectiveLootSession(automatic.Config,automatic,automatic.Sink(),delegate{});
            session.BeginOpened(automatic.Ui.Windows[0].Container,automatic.Ui.Windows[1].Container,0);
            Check(session.TickOpened(100,delegate{return true;},CancellationToken.None)=="pending" && session.ActivePhase=="AwaitingChild","automatic child opening uses the live bag slot");
            Check(session.TickOpened(200,delegate{return true;},CancellationToken.None)=="pending" && automatic.LastTo==new Point(644,110),"selected item inside an inner bag goes to the actual second backpack slot");
            session.TickOpened(300,delegate{return true;},CancellationToken.None);session.TickOpened(400,delegate{return true;},CancellationToken.None);
            Check(session.TickOpened(500,delegate{return true;},CancellationToken.None)=="complete" && session.VerifiedTransfers==1 && automatic.Closed,"nested automatic looting verifies the transfer, returns to the corpse and closes it");
            automatic=new Fixture();automatic.Config.AutomaticSlots=true;automatic.Ui.Windows[1].Slots[0].Unobstructed=false;
            session=new SelectiveLootSession(automatic.Config,automatic,automatic.Sink(),delegate{});session.BeginOpened(automatic.Ui.Windows[0].Container,automatic.Ui.Windows[1].Container,0);
            Check(session.TickOpened(100,delegate{return true;},CancellationToken.None)=="pending" && session.TickOpened(200,delegate{return true;},CancellationToken.None)=="deferred" && automatic.Closed && automatic.Downs==0 && session.VerifiedTransfers==0,"repeated blocked transfer closes its owned source and leaves the item uncollected, without an orphaned bag");
            automatic=new Fixture();automatic.Config.AutomaticSlots=true;
            session=new SelectiveLootSession(automatic.Config,automatic,automatic.Sink(),delegate{});session.BeginOpened(automatic.Ui.Windows[0].Container,automatic.Ui.Windows[1].Container,100);
            Check(session.ActiveKey=="opened-test" && session.Age(175)==75,"native loot owner and age describe the active transaction");
            session.Cancel(CancellationToken.None);
            Check(automatic.Closed && automatic.Downs==0 && session.ActiveKey=="" && session.Age(500)==0,"interrupted owned container closes without transferring or claiming completion");
            automatic=new Fixture();automatic.Config.AutomaticSlots=true;
            session=new SelectiveLootSession(automatic.Config,automatic,automatic.Sink(),delegate{});session.BeginOpened(automatic.Ui.Windows[0].Container,automatic.Ui.Windows[1].Container,0);
            automatic.Ui.Windows[0].Container.ItemInstance="unrelated-replacement";session.Cancel(CancellationToken.None);
            Check(!automatic.Closed && automatic.Clicks==0,"cancelling an old loot operation does not close a replacement window");
            var capture=new Fixture();
            var first=LootSetup.CapturePoint(capture.Config,capture.Ui,3,new Point(596,96));
            var next=LootSetup.CapturePoint(capture.Config,capture.Ui,4,new Point(657,124));
            Check(first==new Point(610,110) && next==new Point(644,110) && next.X-first.X==34,"manual pointing near opposite slot edges records exact centres and true pitch");
            Check(LootSetup.CapturePoint(capture.Config,capture.Ui,0,new Point(396,96))==new Point(410,110),"manual corpse calibration records its own assigned slot centre");
            Check(LootSetup.CapturePoint(capture.Config,capture.Ui,2,new Point(525,65))==new Point(531,71),"manual close calibration snaps inside the actual corpse close button");
            Reject(delegate {LootSetup.CapturePoint(capture.Config,capture.Ui,3,new Point(410,110));},"manual destination capture rejects a point in the corpse window");
            Reject(delegate {LootSetup.CapturePoint(capture.Config,capture.Ui,4,new Point(610,110));},"second-slot capture rejects the first slot instead of inventing spacing");
            capture.Ui.Windows[1].Slots[0].Visible=false;
            Reject(delegate {LootSetup.CapturePoint(capture.Config,capture.Ui,3,new Point(610,110));},"manual calibration rejects a clipped or scrolled-out first slot");
            capture=new Fixture();capture.Ui.Windows[1].Slots[0].Unobstructed=false;
            Reject(delegate {LootSetup.CapturePoint(capture.Config,capture.Ui,3,new Point(610,110));},"manual calibration rejects covered slots");
            capture=new Fixture();capture.Ui.Windows[1].Container.ItemId=999;
            Reject(delegate {LootSetup.CapturePoint(capture.Config,capture.Ui,3,new Point(610,110));},"manual calibration rejects a replaced destination bag");
            capture=new Fixture();capture.Ui.Windows[0].Container.Name="backpack";capture.Ui.Windows[0].Container.ItemId=2854;
            Reject(delegate {LootSetup.CapturePoint(capture.Config,capture.Ui,0,new Point(410,110));},"manual corpse calibration rejects an own bag in the stale source window");
            capture=new Fixture();capture.Ui.Windows[1].Container.FirstIndex=8;
            Reject(delegate {LootSetup.CapturePoint(capture.Config,capture.Ui,3,new Point(610,110));},"manual calibration requires the first container page");
            var f=new Fixture();var sink=f.Sink();
            Check(Drag(sink,CancellationToken.None) && f.Downs==1 && f.Ups==1 && f.Cancels==0,"verified fixed corpse-to-backpack endpoints permit one simulated transfer");
            f=new Fixture();sink=f.Sink();
            Reject(delegate {sink.Drag(610,110,300,300,delegate{return true;},CancellationToken.None);},"own-backpack to ground coordinates are rejected");Check(f.Downs==0,"wrong source sends no mouse down");
            f=new Fixture();sink=f.Sink();f.Ui.Windows[1].Slots[0].Visible=false;
            Reject(delegate{Drag(sink,CancellationToken.None);},"clipped destination is rejected before pickup");Check(f.Downs==0,"hidden target sends no mouse down");
            f=new Fixture();sink=f.Sink();f.Ui.Windows[0].Container.Items[0].Instance="newItem";
            Reject(delegate{Drag(sink,CancellationToken.None);},"same-type source replacement is rejected");
            f=new Fixture();sink=f.Sink();f.Ui.Windows[0].IdentityMatched=false;f.Ui.Windows[0].Status="Kein sichtbares Containerfenster";
            string reason="";try{Drag(sink,CancellationToken.None);}catch(InvalidOperationException e){reason=e.Message;}
            Check(reason.Contains("Kein sichtbares Containerfenster") && !reason.Contains("geaendert") && f.Downs==0,"missing UI mapping explains its actual cause instead of claiming the corpse changed");
            f=new Fixture();sink=f.Sink();f.Ui.Windows[1].Container.ItemInstance="newBag";
            Reject(delegate{Drag(sink,CancellationToken.None);},"same-type destination replacement is rejected");
            f=new Fixture();sink=f.Sink();f.Ui.Windows[1].Slots[0].Bounds=new Rectangle(610,250,30,30);
            Reject(delegate{Drag(sink,CancellationToken.None);},"moved backpack does not inherit the old target coordinates");
            f=new Fixture();sink=f.Sink();f.OnDestination=delegate {f.Ui.Windows[1].Slots[0].Unobstructed=false;};
            Reject(delegate{Drag(sink,CancellationToken.None);},"new obstruction during drag is checked again before release");Check(f.Downs==1 && f.Cancels==1 && f.Ups==1,"rejected drop cancels and releases held mouse");
            f=new Fixture();sink=f.Sink();
            Reject(delegate{sink.Click(610,70,"left",CancellationToken.None);},"close/back click cannot act on a different container");Check(f.Clicks==0,"wrong header sends no click");
            sink.Click(530,70,"left",CancellationToken.None);Check(f.Clicks==1,"matching corpse close button is accepted");
            f=new Fixture();sink=f.Sink();f.Ui.Windows[0].CloseUnobstructed=false;
            Reject(delegate{sink.Click(530,70,"left",CancellationToken.None);},"covered close button is rejected");
            f=new Fixture();f.Config.ParentX=680;f.Config.ParentY=70;sink=f.Sink();
            sink.ReturnToParent(CancellationToken.None);
            Check(f.Clicks==1 && f.LastClick==new Point(491,71),"automatic parent navigation uses the source window button, ignoring old destination-bag calibration");
            f=new Fixture();f.Config.ParentX=f.Config.ParentY=-1;sink=f.Sink();f.Ui.Windows[0].BackBounds=new Rectangle(460,66,12,12);
            sink.ReturnToParent(CancellationToken.None);
            Check(f.LastClick==new Point(466,72),"automatic back click follows the current source control without a stored coordinate");
            f=new Fixture();sink=f.Sink();f.Ui.Windows[0].BackUnobstructed=false;
            Reject(delegate{sink.ReturnToParent(CancellationToken.None);},"hidden or covered parent arrow blocks navigation");Check(f.Clicks==0,"missing parent arrow never falls back to an unverified pixel");
            f=new Fixture();sink=f.Sink();f.Ui.Windows[0].BackBounds=new Rectangle(650,65,12,12);
            Reject(delegate{sink.ReturnToParent(CancellationToken.None);},"back control outside the corpse window is rejected");
            f=new Fixture();sink=f.Sink();f.Ui.Windows[0].Container.ItemInstance="changed-child";
            Reject(delegate{sink.ReturnToParent(CancellationToken.None);},"replaced source child cannot use an old parent transaction");
            f=new Fixture();sink=f.Sink();using(var cancelled=new CancellationTokenSource()) {
                cancelled.Cancel();bool stopped=false;try{sink.ReturnToParent(cancelled.Token);}catch(OperationCanceledException){stopped=true;}
                Check(stopped && f.Clicks==0,"stop before parent navigation sends no input");
            }
            f=new Fixture();var rune=new RuneHealingSettings {RuneX=410,RuneY=110,SelfX=200,SelfY=200,Width=800,Height=600};
            sink=f.Sink(new RuneGuardSink(f,delegate{return rune;},delegate{}));
            Reject(delegate{Drag(sink,CancellationToken.None);},"verified container path retains healing-rune protection");Check(f.Downs==0,"protected rune is never picked up");
            f=new Fixture();var pause=new PauseSession(delegate{return true;},delegate{return false;},delegate{});
            sink=f.Sink(new PausableSink(f,pause));f.OnDestination=pause.RequestPause;
            bool paused=false;try{Drag(sink,CancellationToken.None);}catch(PauseInterrupted){paused=true;}
            Check(paused && f.Cancels==1 && f.Ups==1,"pause during verified drag cancels the gesture");
            using(var stop=new CancellationTokenSource()) {
                f=new Fixture();sink=f.Sink();f.OnDestination=stop.Cancel;bool cancelled=false;
                try{Drag(sink,stop.Token);}catch(OperationCanceledException){cancelled=true;}
                Check(cancelled && f.Cancels==1 && f.Ups==1,"F8 cancellation during transfer releases mouse");
            }
            Check(!Native.VerifiedDragAvailable,"unrestricted and ground-corpse dragging remain disabled");
        }
        static void VerifyClickChanges() {
            foreach(var kind in new[]{VerifiedClickKind.ContainerOpen,VerifiedClickKind.ContainerClose,VerifiedClickKind.ContainerBack}) {
                for(int mutation=0;mutation<3;mutation++) {
                    var f=new Fixture();f.Config.AutomaticSlots=true;
                    Fixture.Items(f.Ui.Windows[0],new ContainerItem {Id=2853,Count=1,Instance="bag",Container=true});
                    var sink=f.Sink();int change=mutation;
                    f.BeforeClickPress=delegate {
                        var w=f.Ui.Windows[0];
                        if(change==0) {w.Slots[0].Bounds.Offset(0,5);w.CloseBounds.Offset(0,5);w.BackBounds.Offset(0,5);}
                        if(change==1) {w.Slots[0].Unobstructed=false;w.CloseUnobstructed=false;w.BackUnobstructed=false;}
                        if(change==2)w.Container.ItemInstance="replaced-after-positioning";
                    };
                    Reject(delegate {
                        if(kind==VerifiedClickKind.ContainerOpen)sink.OpenChild(0,CancellationToken.None);
                        else if(kind==VerifiedClickKind.ContainerClose)sink.CloseSource(CancellationToken.None);
                        else sink.ReturnToParent(CancellationToken.None);
                    },kind+" rejects late layout/cover/identity change "+mutation);
                    Check(f.ClickPresses==0 && f.Clicks==0,"changed click target receives no mouse press");
                }
            }
            var stable=new Fixture();var stableSink=stable.Sink();stable.UiReads=0;
            stableSink.CloseSource(CancellationToken.None);
            Check(stable.Clicks==1 && stable.UiReads==2,"one initial and one pre-press UI read; successful close has no stale post-click recheck");
            var healing=new Fixture();var rune=new RuneHealingSettings {RuneX=531,RuneY=71,SelfX=200,SelfY=200,Width=800,Height=600};
            var healingSink=healing.Sink(new RuneGuardSink(healing,delegate{return rune;},delegate{}));
            Reject(delegate{healingSink.CloseSource(CancellationToken.None);},"verified close retains rune-slot protection");
            Check(healing.ClickPresses==0,"verified container click cannot bypass the rune guard");
            var paused=new Fixture();var pause=new PauseSession(delegate{return true;},delegate{return false;},delegate{});
            var pausedSink=paused.Sink(new PausableSink(paused,pause));paused.BeforeClickPress=pause.RequestPause;
            bool interrupted=false;try{pausedSink.CloseSource(CancellationToken.None);}catch(PauseInterrupted){interrupted=true;}
            Check(interrupted && paused.ClickPresses==0,"pause after positioning prevents verified click");
            var retry=new Fixture();retry.Config.AutomaticSlots=true;retry.Config.SearchNestedContainers=true;
            Fixture.Items(retry.Ui.Windows[0],new ContainerItem {Id=2853,Count=1,Instance="bag",Container=true});
            var session=new SelectiveLootSession(retry.Config,retry,retry.Sink(),delegate{});
            session.BeginOpened(retry.Ui.Windows[0].Container,retry.Ui.Windows[1].Container,0);
            retry.BeforeClickPress=delegate {retry.Ui.Windows[0].Slots[0].Bounds.Offset(0,5);retry.BeforeClickPress=null;};
            Check(session.TickOpened(100,delegate{return true;},CancellationToken.None)=="pending" && retry.Clicks==0 && session.ActivePhase=="SelectingItem","late child-slot movement retains the owned transaction for recheck");
            Check(session.TickOpened(200,delegate{return true;},CancellationToken.None)=="pending" && retry.Clicks==1 && session.ActivePhase=="AwaitingChild","rejected child click does not mark its bag visited; next tick opens it at the new point");
            var blocked=new Fixture();blocked.Config.AutomaticSlots=true;
            Fixture.Items(blocked.Ui.Windows[0]);
            session=new SelectiveLootSession(blocked.Config,blocked,blocked.Sink(),delegate{});
            session.BeginOpened(blocked.Ui.Windows[0].Container,blocked.Ui.Windows[1].Container,0);
            blocked.BeforeClickPress=delegate{blocked.Ui.Windows[0].CloseUnobstructed=false;};
            Check(session.TickOpened(100,delegate{return true;},CancellationToken.None)=="pending" && session.TickOpened(200,delegate{return true;},CancellationToken.None)=="deferred" && blocked.ClickPresses==0 && session.ActiveKey=="","persistent blocked close defers after two attempts without unbounded retry or false completion");
        }
    }
}
