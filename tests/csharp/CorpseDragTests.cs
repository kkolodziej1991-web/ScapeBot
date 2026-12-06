using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;

namespace LuaActions
{
    public static class CorpseDragTests
    {
        class Map : IClientData,IWorldData,IMapData
        {
            public int X=100;
            public bool Walking,Covered,DestinationOccupied,Stale,NotTop;
            public double Health=245;
            public ClientInfo Info { get { return new ClientInfo(); } }
            public PlayerSnapshot Player() { return new PlayerSnapshot { X=X,Y=100,Z=7,Health=Health,MaxHealth=245,Walking=Walking }; }
            public string ReadValue(long address,string type) { throw new NotSupportedException(); }
            public WorldSnapshot World() { return new WorldSnapshot { Player=Player(),Creatures=new[] {
                new CreatureSnapshot {Kind="self",X=X,Y=100,Z=7,HealthPercent=100},
                new CreatureSnapshot {Kind="monster",X=Covered ? 101 : 104,Y=100,Z=7,HealthPercent=100}
            } }; }
            public TileSnapshot Tile(int x,int y,int z) {
                var t=new TileSnapshot { X=x,Y=y,Z=z,Walkable=true };
                if(x==101 && y==100) t.Items=new[]{new TileItem {Id=123,Instance=Stale ? "changed" : "body",Container=true,DragTop=!NotTop}};
                if(x==100 && y==100 && DestinationOccupied) t.Items=new[]{new TileItem {Id=1987,Instance="bag",Container=true}};
                return t;
            }
        }
        sealed class GroundMap : Map,IGroundUiData,IContainerData {
            public UiWidgetSnapshot Ui=GroundLootInputTests.Scene();
            public bool ContainerOpen;
            public UiWidgetSnapshot GroundUi(){return Ui;}
            public ContainerSnapshot[] Containers(){return ContainerOpen ? new[]{new ContainerSnapshot {Id=3}} : new ContainerSnapshot[0];}
        }
        sealed class Sink : IWindowActionSink,IItemDragSink,IVerifiedGroundDragSink
        {
            public bool DragAllowed=true;
            public bool CanDrag {get {return DragAllowed;}}
            public readonly List<string> Events=new List<string>();
            public Action AfterDown;
            public Action AtDestination;
            public Size ClientSize { get { return new Size(800,600); } }
            public void Check() { }
            public bool TryCancelWalk() { Events.Add("cancelWalk"); return true; }
            public void Key(string key,int hold,CancellationToken token) { throw new Exception("Unexpected key"); }
            public void Click(int x,int y,string button,CancellationToken token) { throw new Exception("Unexpected click"); }
            public bool DragGround(Point from,Point to,GroundDragCheck guard,Func<bool> validate,CancellationToken token) {
                return Drag(from.X,from.Y,to.X,to.Y,delegate{return guard.Verify() && validate();},token);
            }
            public bool Drag(int x,int y,int toX,int toY,Func<bool> validate,CancellationToken token) {
                if(x!=432 || y!=300 || toX!=400 || toY!=300) throw new Exception("Incorrect drag projection");
                return Native.DragGesture(new Point(x,y),new Point(toX,toY),delegate(Point p) { Events.Add("move:"+p.X+","+p.Y); if(p.X==toX && p.Y==toY && AtDestination!=null) AtDestination(); },
                    delegate { Events.Add("down"); if(AfterDown!=null) AfterDown(); },delegate { Events.Add("up"); },
                    delegate { Events.Add("cancel"); },Check,validate,token);
            }
        }
        const string Input="World.moveCorpse({x=101,y=100,z=7,id=123,instance='body'},{cx=400,cy=300,step=32,width=800,height=600},{x=100,y=100,z=7})";
        static void Check(bool ok,string message) { if(!ok) throw new Exception(message); Console.WriteLine("PASS: "+message); }
        public static void Run()
        {
            GroundLootInputTests.Run();
            var groundMap=new GroundMap();var groundSink=new Sink {DragAllowed=false};
            string processed=Input.Replace("instance='body'","instance='body',looted=true");
            new Runner(groundSink,delegate{},new CaveConfig(),groundMap).Run("assert("+processed+")",CancellationToken.None);
            Check(groundSink.Events.Contains("down") && groundSink.Events[groundSink.Events.Count-1]=="up","runtime uses the verified map path while generic dragging stays disabled");
            groundSink=new Sink {DragAllowed=false};
            new Runner(groundSink,delegate{},new CaveConfig(),groundMap).Run("assert(not "+Input+");assert(not "+processed.Replace("looted=true","looted=true,lootPending=true")+")",CancellationToken.None);
            Check(groundSink.Events.Count==0,"verified ground runtime rejects unprocessed corpses and pending transfers");
            groundSink=new Sink();groundMap.ContainerOpen=true;
            var groundOptions=new LootOptions {Enabled=true,CorpseContainerId=3};
            new Runner(groundSink,delegate{},new CaveConfig(),groundMap,null,null,null,null,null,groundOptions).Run("assert(not "+processed+")",CancellationToken.None);
            Check(!groundSink.Events.Contains("down"),"an open configured corpse container blocks separation before mouse-down");
            groundSink=new Sink();groundMap.ContainerOpen=false;groundSink.AfterDown=delegate{groundMap.ContainerOpen=true;};
            new Runner(groundSink,delegate{},new CaveConfig(),groundMap,null,null,null,null,null,groundOptions).Run("assert(not "+processed+")",CancellationToken.None);
            Check(groundSink.Events.Contains("cancel") && groundSink.Events[groundSink.Events.Count-1]=="up","corpse window reopening during separation cancels before drop");
            groundMap=new GroundMap();groundSink=new Sink();groundMap.Ui.Children[0].IsMap=false;
            new Runner(groundSink,delegate{},new CaveConfig(),groundMap).Run("assert(not "+processed+")",CancellationToken.None);
            Check(!groundSink.Events.Contains("down"),"runtime refuses ground input when actual map UI cannot be verified");
            bool called=false;
            bool sent=Native.Drag(IntPtr.Zero,new Point(1607,753),new Point(947,423),delegate {called=true;},delegate {called=true;return true;},CancellationToken.None);
            Check(!Native.VerifiedDragAvailable && !sent && !called,"production drag entry rejects inventory-to-ground coordinates before any validation callback or Windows input");
            var blockedMap=new Map();var blockedSink=new Sink {DragAllowed=false};var blockedLogs=new List<string>();
            new Runner(blockedSink,blockedLogs.Add,new CaveConfig(),blockedMap).Run("assert(not "+Input+"); assert(not "+Input+")",CancellationToken.None);
            Check(blockedSink.Events.Count==0 && blockedLogs.Count==1,"disabled corpse dragging sends no input and logs once across retries");
            var blockedPause=new PauseSession(delegate {return true;},delegate {return false;},delegate{});
            var wrapper=new RuneGuardSink(new PausableSink(blockedSink,blockedPause),delegate {return null;},delegate{});
            called=false;
            Check(!wrapper.CanDrag && !wrapper.Drag(1607,753,947,423,delegate {called=true;return true;},CancellationToken.None) && !called && blockedSink.Events.Count==0,"pause and healing wrappers preserve the drag prohibition without pressing a mouse button");
            var map=new Map(); var sink=new Sink();
            new Runner(sink,delegate{},new CaveConfig(),map).Run("assert("+Input+")",CancellationToken.None);
            Check(sink.Events.Contains("down") && !sink.Events.Contains("cancel") && sink.Events[sink.Events.Count-1]=="up","corpse drag projects adjacent tile onto player tile and releases mouse");
            map=new Map();sink=new Sink();
            new Runner(sink,delegate{},new CaveConfig(),map).Run("World.runeHealing(true,{runeX=432,runeY=300,selfX=400,selfY=300,width=800,height=600},65,1250,40); assert(not "+Input+")",CancellationToken.None);
            Check(sink.Events.Count==0,"runtime blocks a corpse projection onto the protected rune before mouse-down");
            foreach(var invalid in new[]{new Map {Covered=true},new Map {DestinationOccupied=true},new Map {Walking=true},new Map {Stale=true},new Map {NotTop=true},new Map {Health=0},new Map {X=99}}) {
                sink=new Sink();
                new Runner(sink,delegate{},new CaveConfig(),invalid).Run("assert(not "+Input+")",CancellationToken.None);
                if(sink.Events.Contains("down")) throw new Exception("Invalid drag emitted button down");
            }
            Console.WriteLine("PASS: corpse drag rejects covered source, occupied destination, walking, stale identity, non-top item, low HP and changed player position");
            map=new Map(); sink=new Sink(); sink.AfterDown=delegate {map.Stale=true;};
            new Runner(sink,delegate{},new CaveConfig(),map).Run("assert(not "+Input+")",CancellationToken.None);
            Check(sink.Events[sink.Events.Count-2]=="cancel" && sink.Events[sink.Events.Count-1]=="up","changed item before drop cancels gesture and releases mouse");
            map=new Map(); sink=new Sink(); sink.AtDestination=delegate {map.DestinationOccupied=true;};
            new Runner(sink,delegate{},new CaveConfig(),map).Run("assert(not "+Input+")",CancellationToken.None);
            Check(sink.Events[sink.Events.Count-2]=="cancel" && sink.Events[sink.Events.Count-1]=="up","destination becoming occupied during final drag movement is rechecked before release");
            map=new Map(); sink=new Sink();
            var pause=new PauseSession(delegate {return true;},delegate {return false;},delegate{});
            sink.AfterDown=pause.RequestPause;
            new Runner(new PausableSink(sink,pause),delegate{},new CaveConfig(),map,null,pause).Run("assert(not "+Input+")",CancellationToken.None);
            Check(pause.Requested && sink.Events[sink.Events.Count-2]=="cancel" && sink.Events[sink.Events.Count-1]=="up","pause during drag unwinds cursor and mouse before returning to Lua");
            using(var stop=new CancellationTokenSource()) {
                map=new Map(); sink=new Sink(); sink.AfterDown=stop.Cancel;
                bool cancelled=false;
                try {new Runner(sink,delegate{},new CaveConfig(),map).Run(Input,stop.Token);} catch(OperationCanceledException) {cancelled=true;}
                Check(cancelled && sink.Events[sink.Events.Count-2]=="cancel" && sink.Events[sink.Events.Count-1]=="up","stop during drag cancels without leaving left mouse held");
            }
            bool rejected=false;
            try {new Runner(new DataOnlySink(),delegate{},new CaveConfig(),new Map()).Run(Input,CancellationToken.None);} catch(InvalidOperationException) {rejected=true;}
            Check(rejected,"data-only mode cannot drag corpses; all drag tests use simulated inputs");
        }
    }
}
