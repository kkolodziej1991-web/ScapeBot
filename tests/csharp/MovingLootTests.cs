using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;

namespace LuaActions {
    internal static class MovingLootTests {
        const string Input="World.loot({x=101,y=100,z=7,id=123,instance='body'},{cx=400,cy=300,step=32,width=800,height=600},true,1,'',false,60000,true)";
        sealed class Client:IClientData,IWorldData,IMapData,IGroundUiData {
            public int X=100,Offset=-8,Direction=1;public double Health=100;public bool Walking=true,HasOffset=true,Stale,Threat,Stacked;
            public Action ReadPlayer;
            public UiWidgetSnapshot Ui=GroundLootInputTests.Scene();
            public ClientInfo Info {get{return new ClientInfo();}}
            public PlayerSnapshot Player(){if(ReadPlayer!=null)ReadPlayer();return new PlayerSnapshot {X=X,Y=100,Z=7,Health=Health,MaxHealth=100,Mana=0,Walking=Walking,HasWalkOffset=HasOffset,WalkOffsetX=Offset,WalkOffsetY=0,WalkDirection=Direction};}
            public string ReadValue(long a,string t){throw new NotSupportedException();}
            public WorldSnapshot World(){return new WorldSnapshot {Player=Player(),Creatures=Threat?new[]{new CreatureSnapshot {Id=17,Kind="monster",Name="Monster",HealthPercent=100,X=100,Y=101,Z=7}}:new CreatureSnapshot[0]};}
            public TileSnapshot Tile(int x,int y,int z){return new TileSnapshot {X=x,Y=y,Z=z,Walkable=true,Items=Stacked?new[]{new TileItem {Id=123,Instance="body",Corpse=true},new TileItem {Id=124,Instance="other",Corpse=true}}:new[]{new TileItem {Id=123,Instance=Stale?"changed":"body",Corpse=true,DragTop=true}}};}
            public UiWidgetSnapshot GroundUi(){return Ui;}
        }
        sealed class Sink:IWindowActionSink,IVerifiedClickSink,IItemDragSink {
            public Action Before,AfterDown;public int Down,Completed,Aborted,Keys;public Point Point;
            public Size ClientSize {get{return new Size(800,600);}}public bool CanVerifyClicks {get{return true;}}public bool CanDrag {get{return true;}}
            public void Check(){}public void Key(string key,int hold,CancellationToken token){Keys++;throw new Exception("Moving loot must not send movement or tool keys.");}
            public void Click(int x,int y,string button,CancellationToken token){token.ThrowIfCancellationRequested();Point=new Point(x,y);Completed++;}
            public bool TryCancelWalk(){return true;}
            public bool Drag(int x,int y,int tx,int ty,Func<bool> valid,CancellationToken token){throw new Exception("Moving loot attempted an item drag.");}
            public void ClickVerified(Point point,VerifiedClickKind kind,Action verify,CancellationToken token){
                if(kind!=VerifiedClickKind.MovingLoot||VerifiedInput.Button(kind)!="right"||VerifiedInput.HoldMs(kind)!=0)throw new Exception("Wrong moving-loot gesture.");
                if(Before!=null)Before();token.ThrowIfCancellationRequested();verify();Point=point;Down++;
                try{if(AfterDown!=null)AfterDown();token.ThrowIfCancellationRequested();verify();Completed++;}catch{Aborted++;throw;}
            }
        }
        static void Check(bool ok,string message){if(!ok)throw new Exception(message);Console.WriteLine("PASS: moving loot "+message);}
        static void Run(Client client,Sink sink,string expected,LootOptions options=null,string input=Input,CancellationToken token=default(CancellationToken)){
            new Runner(sink,delegate{},new CaveConfig(),client,null,null,null,null,null,options).Run("assert("+input+"=="+expected+")",token);
        }
        public static void Tests(string root){
            var client=new Client();var sink=new Sink();Run(client,sink,"'moving-sent'");
            Check(client.Walking&&sink.Completed==1&&sink.Point==new Point(440,300)&&sink.Keys==0,"right-click projects the current camera offset without waiting for walking to finish");
            client=new Client();sink=new Sink();
            new Runner(sink,delegate{},new CaveConfig(),client).Run("assert("+Input+"=='moving-sent');assert(World.state().corpseInputReadyInMs==0)",CancellationToken.None);
            Check(sink.Completed==1&&client.Walking,"a moving right-click does not impose the stationary movement cooldown");
            var projection=MovingLootProjection.Point(new PlayerSnapshot {X=100,Y=100,Z=7,Walking=true,HasWalkOffset=true,WalkOffsetX=8,WalkDirection=1},101,100,7,400,300,64);
            Check(projection==new Point(448,300),"native camera offsets scale with the calibrated tile pitch");
            foreach(string scenario in new[]{"offset","identity","turn","drift","health","threat","stack","covered"}){
                client=new Client();sink=new Sink();
                if(scenario=="offset")client.HasOffset=false;if(scenario=="identity")client.Stale=true;if(scenario=="health")client.Health=10;if(scenario=="threat")client.Threat=true;if(scenario=="stack")client.Stacked=true;
                if(scenario=="turn")sink.Before=delegate{client.Direction=2;};if(scenario=="drift")sink.Before=delegate{client.X=101;};
                if(scenario=="covered")client.Ui.Children.Add(new UiWidgetSnapshot {Address=99,Visible=true,Enabled=true,Bounds=new Rectangle(420,280,50,50),PaddingBounds=new Rectangle(420,280,50,50)});
                Run(client,sink,"'moving-deferred'");Check(sink.Completed==0&&sink.Down==0&&sink.Keys==0,"rejects "+scenario+" before mouse-down");
            }
            foreach(string scenario in new[]{"camera","identity","turn","health"}){
                client=new Client();sink=new Sink();sink.AfterDown=delegate{if(scenario=="camera")client.Offset=16;if(scenario=="identity")client.Stale=true;if(scenario=="turn")client.Direction=2;if(scenario=="health")client.Health=10;};
                Run(client,sink,"'moving-deferred'");Check(sink.Down==1&&sink.Completed==0&&sink.Aborted==1,"rechecks "+scenario+" before completing the click");
            }
            client=new Client();sink=new Sink();Run(client,sink,"false",new LootOptions {Enabled=true});
            Check(sink.Down==0&&sink.Completed==0,"selected-item mode cannot enter the moving right-click path");
            client=new Client();sink=new Sink();
            Run(client,sink,"false",new LootOptions {SpecialLootWhenGoldOnly=true},Input.Replace("id=123,instance='body'","id=123,instance='body',novelMonster=true"));
            Check(client.Walking&&sink.Down==0&&sink.Completed==0,"special-corpse item transfers still wait for stationary input in gold-only mode");
            client=new Client();sink=new Sink();
            new Runner(sink,delegate{},new CaveConfig(),client).Run("assert(not World.skin({x=101,y=100,z=7,id=123,instance='body'},{cx=400,cy=300,step=32,width=800,height=600},'1'))",CancellationToken.None);
            Check(sink.Keys==0&&sink.Down==0&&sink.Completed==0,"skin-tool input remains blocked while walking");
            client=new Client();sink=new Sink();int reads=0;client.ReadPlayer=delegate{if(++reads>=3)client.Walking=false;};
            Run(client,sink,"true",null,Input.Replace(",true)",",false)"));
            Check(!client.Walking&&sink.Down==0&&sink.Completed==1,"disabled mode retains the stationary pass-loot behavior");
            using(var cancel=new CancellationTokenSource()){
                client=new Client();sink=new Sink();sink.AfterDown=cancel.Cancel;bool stopped=false;
                try{Run(client,sink,"'moving-sent'",null,Input,cancel.Token);}catch(OperationCanceledException){stopped=true;}
                Check(stopped&&sink.Completed==0&&sink.Aborted==1,"Stop interrupts an in-flight moving click without reporting success");
            }
            string source=System.IO.File.ReadAllText(System.IO.Path.Combine(root,"scripts","starter.lua"));var settings=HuntSettings.Read(source);
            Check(!settings.RightClickLootWhileMoving,"old profiles default to disabled");settings.RightClickLootWhileMoving=true;
            string enabled=settings.Write(source);Check(HuntSettings.Read(enabled).RightClickLootWhileMoving,"enabled option survives profile serialization");settings.RightClickLootWhileMoving=false;
            Check(!HuntSettings.Read(settings.Write(enabled)).RightClickLootWhileMoving,"option can be disabled again");
        }
    }
}
