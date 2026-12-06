using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;

namespace LuaActions
{
    public static class NestedLootTests
    {
        sealed class Node {
            public int Type; public string Name,Identity;
            public Node Parent;
            public List<ContainerItem> Items=new List<ContainerItem>();
            public Dictionary<string,Node> Children=new Dictionary<string,Node>();
        }
        sealed class Fixture : IContainerData,IWindowActionSink,IItemDragSink {
            public bool CanDrag {get {return true;}}
            public Node Root,Current;
            public List<ContainerItem> Bag=new List<ContainerItem>();
            public bool NavigationWorks=true,ParentWorks=true,WrongChild,WrongParent,Full,Unread,WorldValid=true;
            public int Opens,Backs,Closes,Drags,Revision,Reads;
            public Action OnRead;
            public List<string> Log=new List<string>();
            public Size ClientSize {get{return new Size(800,600);}}
            public Fixture() {Root=new Node {Type=123,Name="Dead Dragon",Identity="corpse"};}
            public void Check() {}
            public bool TryCancelWalk(){return true;}
            public void Key(string key,int hold,CancellationToken token){throw new Exception("Unexpected key");}
            public ContainerSnapshot[] Containers() {
                Reads++;if(OnRead!=null)OnRead();
                var dest=new ContainerSnapshot {Id=5,ItemId=456,Name="Backpack",Instance="destination",ItemInstance="dest-item",Capacity=Full ? Bag.Count : 20,TotalSize=Bag.Count,Items=Bag.ToArray()};
                if(Current==null)return new[]{dest};
                for(int i=0;i<Current.Items.Count;i++)Current.Items[i].Slot=i;
                return new[]{dest,new ContainerSnapshot {Id=3,ItemId=Current.Type,Name=Current.Name,Instance="source-"+Revision,ItemInstance=Current.Identity,Capacity=40,TotalSize=Current.Items.Count+(Unread ? 1 : 0),Items=Current.Items.ToArray()}};
            }
            public void Click(int x,int y,string button,CancellationToken token) {
                token.ThrowIfCancellationRequested();
                if(button=="left" && x==500 && y==60) {Closes++;Current=null;return;}
                if(button=="left" && x==480 && y==60) {
                    Backs++;if(ParentWorks) {Current=WrongParent ? new Node {Type=123,Name="Dead Dragon",Identity="wrong-root"} : Current.Parent;Revision++;}return;
                }
                if(button!="right")throw new Exception("Unexpected bag click");
                int slot=(x-400)/34+(y-100)/34*4;
                if(slot<0 || slot>=Current.Items.Count || x!=400+(slot%4)*34 || y!=100+(slot/4)*34)throw new Exception("Wrong bag slot");
                Opens++;
                if(NavigationWorks) {Current=WrongChild ? new Node {Type=999,Name="Unrelated",Identity="wrong"} : Current.Children[Current.Items[slot].Instance];Revision++;}
            }
            public bool Drag(int x,int y,int toX,int toY,Func<bool> validate,CancellationToken token) {
                token.ThrowIfCancellationRequested();if(!validate())return false;
                int slot=(x-400)/34+(y-100)/34*4;
                if(slot<0 || slot>=Current.Items.Count || x!=400+(slot%4)*34 || y!=100+(slot/4)*34 || toX!=600+(Bag.Count%4)*34 || toY!=100+(Bag.Count/4)*34)throw new Exception("Wrong nested transfer projection");
                var item=Current.Items[slot];Current.Items.RemoveAt(slot);Bag.Add(item);Drags++;return true;
            }
        }
        sealed class AutomaticParentSink : IWindowActionSink,IItemDragSink,IContainerParentNavigation {
            readonly Fixture fixture;public int AutomaticBacks;
            public AutomaticParentSink(Fixture fixture){this.fixture=fixture;}
            public bool CanDrag {get{return true;}}
            public Size ClientSize {get{return fixture.ClientSize;}}
            public void Check(){fixture.Check();}
            public bool TryCancelWalk(){return fixture.TryCancelWalk();}
            public void Key(string key,int hold,CancellationToken token){fixture.Key(key,hold,token);}
            public void Click(int x,int y,string button,CancellationToken token){fixture.Click(x,y,button,token);}
            public bool Drag(int x,int y,int tx,int ty,Func<bool> validate,CancellationToken token){return fixture.Drag(x,y,tx,ty,validate,token);}
            public void ReturnToParent(CancellationToken token){AutomaticBacks++;fixture.Click(480,60,"left",token);}
        }
        static Node Child(Node parent,string name) {
            var child=new Node {Type=777,Name="Bag",Identity=name,Parent=parent};
            parent.Items.Add(new ContainerItem {Id=777,Count=1,Instance=name,Container=true});parent.Children[name]=child;return child;
        }
        static void Item(Node node,int id,string identity) {node.Items.Add(new ContainerItem {Id=id,Count=1,Instance=identity});}
        static LootOptions Config() {
            return new LootOptions {Enabled=true,ItemIds="",CorpseContainerId=3,DestinationContainerId=5,DestinationBagType=456,
                Width=800,Height=600,CloseX=500,CloseY=60,ParentX=480,ParentY=60,
                CorpseGrid=new LootGrid {X=400,Y=100},BagGrid=new LootGrid {X=600,Y=100},
                MonsterRules=new List<MonsterLootRule>{new MonsterLootRule {Monster="Dragon",Items=new List<NamedLootItem>{new NamedLootItem {Name="Fixture wand",Slug="fixture-wand",ClientId=42,Selected=true}}}}};
        }
        static LootOptions VariantConfig() {
            var c=Config();c.MonsterRules=new List<MonsterLootRule>{
                new MonsterLootRule {Monster="Troll",Items=new List<NamedLootItem>{new NamedLootItem {Name="base",Slug="base",ClientId=42},new NamedLootItem {Name="gold coin",Slug="gold-coin",ClientId=3031}}},
                new MonsterLootRule {Monster="Twisted Troll",LootNovelItems=true,CompareLootWith="Troll"}};
            return c;
        }
        static SelectiveLootSession Session(Fixture f,LootOptions c=null) {return new SelectiveLootSession(c ?? Config(),f,f,f.Log.Add);}
        static string Tick(SelectiveLootSession s,Fixture f,long now,string monster="Dragon") {
            return s.Tick("root-corpse",123,now,delegate{f.Current=f.Root;f.Revision++;return true;},delegate{return f.WorldValid;},CancellationToken.None,monster);
        }
        static string Finish(SelectiveLootSession s,Fixture f,string monster="Dragon") {
            for(int i=0;i<160;i++){int before=f.Opens+f.Backs+f.Drags+f.Closes;string result=Tick(s,f,i*100,monster);if(f.Opens+f.Backs+f.Drags+f.Closes-before>1)throw new Exception("More than one gesture per tick");if(result=="complete" || result=="deferred")return result;}
            throw new Exception("Unbounded transaction");
        }
        static void Check(bool ok,string message){if(!ok)throw new Exception(message);Console.WriteLine("PASS: nested loot "+message);}
        static void InterruptedParentTests(){foreach(bool wrong in new[]{false,true}){var f=new Fixture {WrongParent=wrong};Child(f.Root,"empty-child");var session=Session(f);long now=0;for(int i=0;i<30&&f.Backs==0;i++){now=i*100;Tick(session,f,now);}if(f.Backs!=1)throw new Exception("Fixture did not reach pending parent navigation.");bool complete=session.Cancel(now+10,CancellationToken.None);if(wrong){Check(complete&&f.Closes==0&&f.Current!=null,"interrupted parent mismatch never closes an unrelated container");}else{Check(!complete&&f.Closes==1&&session.Cancel(now+20,CancellationToken.None),"interrupted confirmed parent is adopted and closed without leaving a blocking corpse window");}}}
        public static void Run() {
            InterruptedParentTests();
            var f=new Fixture();var child=Child(f.Root,"inside");Item(child,42,"wand");Item(child,99,"leave");
            Check(Finish(Session(f),f)=="complete" && f.Opens==1 && f.Backs==1 && f.Drags==1 && f.Bag[0].Id==42 && child.Items.Count==1,"finds a selected Dragon item inside a bag, verifies transfer, returns and closes");
            f=new Fixture();child=Child(f.Root,"variant-inside");Item(child,42,"ordinary-troll-drop");Item(child,99,"elite-drop");
            Check(Finish(Session(f,VariantConfig()),f,"Twisted Troll")=="complete" && f.Opens==1 && f.Backs==1 && f.Drags==1 && f.Bag[0].Id==99 && child.Items.Count==1 && child.Items[0].Id==42,"variant mode searches inner bags and transfers only item types absent from the base table");
            // Fixture IDs are deliberately absent from any client catalog: a
            // rare ore needs no name/ID selection once the death is attributed.
            var minotaurOptions=Config();minotaurOptions.MonsterRules=new List<MonsterLootRule>{
                new MonsterLootRule {Monster="Minotaur",Items=new List<NamedLootItem>{new NamedLootItem {Name="ordinary drop",Slug="ordinary-drop",ClientId=42}}}};
            foreach(bool insideBag in new[]{false,true}) {
                f=new Fixture();f.Root.Name="Dead Minotaur";
                var oreSource=insideBag ? Child(f.Root,"special-inner-bag") : f.Root;
                Item(oreSource,42,"normal-drop");Item(oreSource,99,"attack-ore-fixture");
                Check(Finish(Session(f,minotaurOptions),f,"Savage Minotaur")=="complete" && f.Drags==1 && f.Bag[0].Id==99 && oreSource.Items.Count==1 && oreSource.Items[0].Id==42 &&
                    f.Log.Exists(delegate(string line){return line.StartsWith("Variant loot: Savage Minotaur compared with Minotaur;");}),
                    "Savage Minotaur with a normal corpse name collects an unmapped extra ore with no selected items; nested="+insideBag);
            }
            f=new Fixture();f.Root.Name="Dead Minotaur";Item(f.Root,99,"unselected-normal-item");
            Check(Finish(Session(f,minotaurOptions),f,"Minotaur")=="complete" && f.Drags==0 && f.Root.Items.Count==1,
                "ordinary Minotaur does not inherit special ore selection from a preceding transaction");
            foreach(int oldPoint in new[]{-1,680}) {
                f=new Fixture();var bag=Child(f.Root,"inner");Item(bag,42,"inside-wand");
                var options=Config();options.ParentX=oldPoint;options.ParentY=oldPoint<0 ? -1 : 60;
                var automatic=new AutomaticParentSink(f);var configured=new SelectiveLootSession(options,f,automatic,f.Log.Add);
                Check(Finish(configured,f)=="complete" && f.Opens==1 && automatic.AutomaticBacks==1 && f.Drags==1 && f.Closes==1,"live parent capability opens, loots and returns despite missing/wrong saved back arrow: "+oldPoint);
            }
            f=new Fixture();var nestedRoot=Child(f.Root,"first");Item(Child(nestedRoot,"deeper"),42,"nested-wand");
            var autoOptions=Config();autoOptions.ParentX=autoOptions.ParentY=-1;var autoSink=new AutomaticParentSink(f);
            Check(Finish(new SelectiveLootSession(autoOptions,f,autoSink,f.Log.Add),f)=="complete" && autoSink.AutomaticBacks==2 && f.Drags==1 && f.Closes==1,"automatic parent navigation retains the stack through multiple bag levels");
            f=new Fixture();Item(f.Root,42,"direct");var first=Child(f.Root,"one");Child(first,"empty");Item(first,42,"first-wand");var second=Child(f.Root,"two");var deeper=Child(second,"deeper");Item(deeper,42,"second-wand");
            Check(Finish(Session(f),f)=="complete" && f.Opens==4 && f.Backs==4 && f.Drags==3 && f.Closes==1,"traverses sibling and nested bags once despite direct transfers shifting root slots");
            f=new Fixture();Child(f.Root,"empty");
            Check(Finish(Session(f),f)=="complete" && f.Opens==1 && f.Backs==1 && f.Drags==0,"empty bags are checked and do not create an endless reopening loop");
            f=new Fixture();Child(f.Root,"bag");var config=Config();config.ParentX=-1;config.ParentY=-1;
            Check(Finish(Session(f,config),f)=="deferred" && f.Opens==0 && f.Log.Exists(delegate(string l){return l.Contains("Zurueck");}),"missing back-arrow calibration defers rather than falsely marking a bag empty");
            f=new Fixture();Child(f.Root,"bag");config=Config();config.ParentX=680;config.ParentY=60;
            Check(Finish(Session(f,config),f)=="deferred" && f.Opens==0 && f.Backs==0,"back arrow in destination column cannot navigate the loot backpack");
            config=new LootOptions {Width=1920,Height=1009,CloseX=1908,CloseY=805,CorpseGrid=new LootGrid {X=1772,Y=831,Spacing=33}};
            Check(!config.IsCorpseHeaderPoint(1688,720) && config.IsCorpseHeaderPoint(1875,805),"reported distant back-arrow point is rejected while corpse header point is accepted");
            f=new Fixture {NavigationWorks=false};Child(f.Root,"bag");
            Check(Finish(Session(f),f)=="deferred" && f.Opens==1 && f.Drags==0,"unconfirmed child opening times out without repeated clicks or false completion");
            f=new Fixture {WrongChild=true};Child(f.Root,"bag");
            Check(Finish(Session(f),f)=="deferred" && f.Closes==0 && f.Drags==0,"unrelated opened container is neither adopted nor closed");
            f=new Fixture {WrongParent=true};Child(f.Root,"bag");
            Check(Finish(Session(f),f)=="deferred" && f.Closes==0,"wrong parent with matching corpse type is rejected by its contents");
            f=new Fixture {ParentWorks=false};Child(f.Root,"bag");
            Check(Finish(Session(f),f)=="deferred" && f.Backs==1,"failed back navigation is bounded and never reported as complete");
            f=new Fixture {Full=true};Item(Child(f.Root,"bag"),42,"wand");
            Check(Finish(Session(f),f)=="deferred" && f.Drags==0,"full destination inside a bag still blocks transfers");
            f=new Fixture();Item(Child(f.Root,"bag"),42,"wand");var session=Session(f);
            Tick(session,f,0);Tick(session,f,100);f.Unread=true;
            Check(Tick(session,f,200)=="deferred" && f.Drags==0,"unread child pages cannot be mistaken for a fully checked bag");
            f=new Fixture();var current=f.Root;for(int i=0;i<5;i++)current=Child(current,"level"+i);Item(current,42,"too-deep");
            Check(Finish(Session(f),f)=="deferred" && f.Opens==4,"depth limit retains unfinished loot rather than claiming completion");
            f=new Fixture();for(int i=0;i<17;i++)Child(f.Root,"sibling"+i);
            Check(Finish(Session(f),f)=="deferred" && f.Opens==16,"total bag budget bounds wide container trees");
            f=new Fixture();Item(Child(f.Root,"bag"),42,"wand");session=Session(f);
            Tick(session,f,0);Tick(session,f,100);f.WorldValid=false;
            Check(Tick(session,f,200)=="deferred" && f.Drags==0,"movement or danger before child confirmation prevents transfer");
            f=new Fixture();Item(Child(f.Root,"bag"),42,"wand");session=Session(f);
            Tick(session,f,0,"Dragon Lord");Tick(session,f,100,"Dragon Lord");
            Check(Tick(session,f,200,"Dragon Lord")=="complete" && f.Opens==0 && f.Drags==0,"another monster does not inherit Dragon selection or open unnecessary bags");
            f=new Fixture();Item(Child(f.Root,"food-bag"),3577,"meat");
            session=new SelectiveLootSession(Config(),f,f,f.Log.Add,new Dictionary<int,string>{{3577,"meat"}},10000);
            Check(Finish(session,f,"Dragon Lord")=="complete" && f.Opens==0 && f.Drags==0,"global corpse food does not make an ordinary monster without selected loot search inner bags");
            f=new Fixture();Child(f.Root,"bag");session=Session(f);Tick(session,f,0);
            int reads=f.Reads;f.OnRead=delegate {if(f.Reads==reads+2)f.Root.Items[0]=new ContainerItem {Id=99,Count=1,Instance="changed",Slot=0};};
            Check(Tick(session,f,100)=="deferred" && f.Opens==0,"fresh slot validation rejects a bag replaced just before the click");
            f=new Fixture();Child(f.Root,"bag");session=Session(f);Tick(session,f,0);Tick(session,f,100);
            using(var cts=new CancellationTokenSource()) {cts.Cancel();bool cancelled=false;try{session.Tick("root-corpse",123,200,delegate{return true;},delegate{return true;},cts.Token);}catch(OperationCanceledException){cancelled=true;}Check(cancelled && f.Drags==0 && f.Backs==0,"cancellation between opening and reading a bag emits no further gesture");}
            var copy=Config().Copy();Check(copy.SearchNestedContainers && copy.ParentX==480 && copy.ParentY==60,"bag search and back-arrow calibration persist");
        }
    }
}
