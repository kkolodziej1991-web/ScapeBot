using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;

namespace LuaActions {
    public static class RouteToolTests {
        sealed class Client : IClientData,IContainerUiData,IGroundUiData,IMapData,IWorldData {
            public readonly ContainerInputTests.Fixture Input=new ContainerInputTests.Fixture();
            public readonly List<string> Events=new List<string>();
            public UiWidgetSnapshot Ground=GroundLootInputTests.Scene();
            public int X=100,Z=7;public double Health=100;public bool Walking;
            public string TileInstance="rope-spot";
            public Action AfterUse;
            public Client(){ContainerInputTests.Fixture.Items(Input.Ui.Windows[1],new ContainerItem {Id=777,Instance="tool",Count=1});Input.OnClick=delegate(Point p,string button){Events.Add(button+":"+p.X+","+p.Y);if(button=="right"&&AfterUse!=null)AfterUse();};}
            public ClientInfo Info {get{return new ClientInfo();}}
            public PlayerSnapshot Player(){return new PlayerSnapshot {Name="Fixture",X=X,Y=100,Z=Z,Health=Health,MaxHealth=100,Walking=Walking};}
            public string ReadValue(long address,string kind){throw new NotSupportedException();}
            public ContainerUiSnapshot ContainerUi(){return Input.Read();}
            public UiWidgetSnapshot GroundUi(){return Ground;}
            public TileSnapshot Tile(int x,int y,int z){return new TileSnapshot {X=x,Y=y,Z=z,Walkable=true,BlocksSight=false,Items=new[]{new TileItem {Id=384,Instance=TileInstance}}};}
            public WorldSnapshot World(){return new WorldSnapshot {Player=Player(),Creatures=new CreatureSnapshot[0]};}
        }
        static void Check(bool value,string message){if(!value)throw new Exception("Rope up: "+message);Console.WriteLine("PASS: "+message);}
        static bool Use(Client client,RouteToolInput tool=null,int threshold=40){return (tool??new RouteToolInput()).Use(client,client.Input,777,client.Player(),threshold,CancellationToken.None,delegate{});}
        public static void Run(string root){
            var client=new Client();Check(Use(client)&&String.Join("|",client.Events.ToArray())=="right:610,110|left:400,300","rope uses the visible selected tool, then left-clicks the player tile without F2");
            foreach(string scenario in new[]{"missing","covered","ambiguous","walking","low HP"}){
                client=new Client();if(scenario=="missing")ContainerInputTests.Fixture.Items(client.Input.Ui.Windows[1]);
                if(scenario=="covered")client.Input.Ui.Windows[1].Slots[0].Unobstructed=false;
                if(scenario=="ambiguous")ContainerInputTests.Fixture.Items(client.Input.Ui.Windows[1],new ContainerItem {Id=777,Instance="tool",Count=1},new ContainerItem {Id=777,Instance="other",Count=1});
                if(scenario=="walking")client.Walking=true;if(scenario=="low HP")client.Health=30;
                Check(!Use(client)&&client.Events.Count==0,"rope sends no clicks when "+scenario);
            }
            foreach(string scenario in new[]{"movement","floor","health","tool moved","item replaced","spot replaced","map covered"}){
                client=new Client();var current=client;
                current.AfterUse=delegate{
                    if(scenario=="movement")current.X++;if(scenario=="floor")current.Z--;if(scenario=="health")current.Health=60;
                    if(scenario=="tool moved")current.Input.Ui.Windows[1].Slots[0].Bounds.Offset(0,34);
                    if(scenario=="item replaced")current.Input.Ui.Windows[1].Container.Items[0].Instance="replacement";
                    if(scenario=="spot replaced")current.TileInstance="changed";
                    if(scenario=="map covered")current.Ground.Children.Add(new UiWidgetSnapshot {Id="popup",Bounds=new Rectangle(390,290,20,20),PaddingBounds=new Rectangle(390,290,20,20),Visible=true,Enabled=true});
                };
                var tool=new RouteToolInput();bool sent=false;
                try{sent=Use(current,tool,70);}catch(InvalidOperationException){}
                Check(!sent&&current.Events.Count==1&&current.Events[0].StartsWith("right:")&&current.Input.WalkCancels==1,"rope cancels its tool cursor before targeting after "+scenario);
            }
            client=new Client();var stopped=client;
            using(var cancel=new CancellationTokenSource()){
                stopped.AfterUse=delegate{cancel.Cancel();};bool cancelled=false;
                try{new RouteToolInput().Use(stopped,stopped.Input,777,stopped.Player(),40,cancel.Token,delegate{});}catch(OperationCanceledException){cancelled=true;}
                Check(cancelled&&stopped.Events.Count==1&&stopped.Input.WalkCancels==1,"Stop between tool activation and target prevents the left click and cancels the cursor");
            }
            client=new Client();var changedBefore=client;
            client.Input.BeforeClickPress=delegate{changedBefore.Input.Ui.Windows[1].Container.Items[0].Instance="replacement";};
            Check(!Use(client)&&client.Events.Count==0,"tool identity is rechecked immediately before mouse-down");
            client=new Client();var retry=client;var pendingTool=new RouteToolInput();var origin=client.Player();
            client.AfterUse=delegate{retry.X++;};client.Input.CancelWalkAllowed=false;
            Check(!Use(client,pendingTool)&&client.Events.Count==1,"interrupted rope remembers an uncancelled tool cursor");
            client.X=origin.X;client.AfterUse=null;
            Check(!Use(client,pendingTool)&&client.Events.Count==1,"pending cursor cancellation blocks another tool activation");
            client.Input.CancelWalkAllowed=true;
            Check(Use(client,pendingTool)&&client.Events.Count==3,"rope retries only after pending cursor cancellation succeeds");
            string source="local p={\nroute={{x=100,y=100,z=7}}\n}\n-- keep profile\n";
            var point=new RoutePoint {X=100,Y=100,Z=7,Direction="ROPE",ToolItemId=777,ToZ=6,TimeoutMs=3000};
            var saved=RouteDocument.Read(source).Write(new[]{point});var restored=RouteDocument.Read(saved).Points[0];
            Check(restored.Direction=="ROPE"&&restored.ToolItemId==777&&restored.ToZ==6&&saved.Contains("keep profile"),"rope action and selected item survive route save/reload");
            bool invalid=false;try{RouteDocument.Read(saved.Replace("toZ=6","toZ=8"));}catch(ArgumentException){invalid=true;}Check(invalid,"rope cannot be saved as a down-floor transition");
            invalid=false;try{RouteDocument.Read(saved.Replace(", itemId=777",""));}catch(ArgumentException){invalid=true;}Check(invalid,"rope cannot be saved without selecting a tool");
            var recorder=new RouteRecorder();recorder.Observe(new PlayerSnapshot {Name="Fixture",X=100,Y=100,Z=7,Health=100,MaxHealth=100});recorder.Observe(new PlayerSnapshot {Name="Fixture",X=100,Y=100,Z=6,Health=100,MaxHealth=100});recorder.Transitions[0].Action="ROPE";
            invalid=false;try{recorder.Build();}catch(InvalidOperationException){invalid=true;}Check(invalid,"recorded rope transitions require a chosen tool");
            recorder.RopeItemId=777;Check(recorder.Build()[0].ToolItemId==777&&recorder.Build()[0].Direction=="ROPE","confirmed recorded rope transitions retain the chosen tool");
            using(var panel=new RoutePanel(delegate{return source;},delegate(string value){source=value;},delegate{return new PlayerSnapshot {Name="Fixture",X=101,Y=100,Z=7};},delegate{})){
                panel.Reload(source);panel.SetRopeTool(777,"sneaky stabber of eliteness");panel.AddRopeUp();var route=RouteDocument.Read(source);
                Check(route.Points.Count==2&&route.Points[1].ToolItemId==777&&route.Points[1].Direction=="ROPE","Cavebot records a rope point using the selected multi-tool");
            }
            var logs=new List<string>();client=new Client();
            new Runner(client.Input,logs.Add,new CaveConfig(),client,Runner.LoadHuntLibrary(root)).Run("World.state(); assert(World.ropeUp(777,40))",CancellationToken.None);
            Check(client.Events.Count==2,"Lua rope command reaches verified native input");
            new Runner(new DataOnlySink(),logs.Add,new CaveConfig(),null,Runner.LoadHuntLibrary(root)).Run(File.ReadAllText(Path.Combine(root,"tests","rope-route.lua")),CancellationToken.None);
            foreach(string transition in new[]{"key='ROPE',itemId=777,toZ=8","key='ROPE',toZ=6"}){
                bool rejected=false;
                try{new Runner(new DataOnlySink(),logs.Add,new CaveConfig(),null,Runner.LoadHuntLibrary(root)).Run("Hunt.validate({route={{x=100,y=100,z=7,transition={"+transition+"}}}})",CancellationToken.None);}
                catch(MoonSharp.Interpreter.ScriptRuntimeException){rejected=true;}
                Check(rejected,"planner rejects invalid rope transition: "+transition);
            }
            foreach(var log in logs)Console.WriteLine(log);
        }
    }
}
