using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace LuaActions {
    public static class HuntInsightsTests {
        const string Source="local p={\nroute={{x=100,y=100,z=7},{x=104,y=100,z=7}}\n}\nHunt.run(p)";
        static void Check(bool value,string message){if(!value)throw new Exception("Hunt insights: "+message);Console.WriteLine("PASS: hunt insights "+message);}
        sealed class MovingClient : IClientData,IActionSink {
            public long Time;public bool Sent;
            public ClientInfo Info {get{return new ClientInfo();}}
            public PlayerSnapshot Player(){return new PlayerSnapshot {Name="Fixture",X=Sent&&Time>=60?101:100,Y=100,Z=7,Health=100,MaxHealth=100};}
            public string ReadValue(long address,string kind){throw new NotSupportedException();}
            public void Key(string key,int hold,CancellationToken token){Sent=true;Time+=hold;}
            public void Click(int x,int y,string button,CancellationToken token){throw new Exception("Unexpected mouse input");}
            public void Check(){}
        }
        public static void Run(string assets){
            var disabled=new ClientResponsePacing(false,false,VirtualLootSpeed.Normal);for(int i=0;i<20;i++)disabled.Record("Window",20,true);
            Check(disabled.Snapshot().Length==0&&disabled.LootSpeed==VirtualLootSpeed.Normal&&disabled.MovementPollMs==5&&disabled.TargetRetryMs==250,"disabled timing keeps the original settings and collects nothing");
            var pacing=new ClientResponsePacing(true,false,VirtualLootSpeed.Normal);
            for(int i=0;i<7;i++)pacing.Record("Window",40,true);Check(pacing.LootSpeed==VirtualLootSpeed.Normal,"warm-up never changes speed before eight confirmed responses");
            pacing.Record("Window",40,true);Check(pacing.LootSpeed==VirtualLootSpeed.Max,"fast confirmed window responses select the verified Max timings");
            pacing.Record("Window",2000,false);pacing.Record("Window",3000,false);Check(pacing.LootSpeed==VirtualLootSpeed.Normal,"repeated unconfirmed windows fall back to conservative timings");
            pacing.Record("Window",50,true);Check(pacing.LootSpeed==VirtualLootSpeed.Max,"confirmed recovery can restore faster timing");
            for(int i=0;i<80;i++)pacing.Record("Window",400,true);Check(pacing.LootSpeed==VirtualLootSpeed.Normal&&pacing.Snapshot().First(r=>r.Action=="Window").Samples==32,"slow responses reduce speed and sample memory remains bounded");
            var foreground=new ClientResponsePacing(true,false,VirtualLootSpeed.Normal);var background=new ClientResponsePacing(true,true,VirtualLootSpeed.Normal);
            for(int i=0;i<8;i++){foreground.Record("Window",40,true);background.Record("Window",400,true);foreground.Record("Movement",30,true);foreground.Record("Target",30,true);}
            Check(foreground.LootSpeed==VirtualLootSpeed.Max&&background.LootSpeed==VirtualLootSpeed.Normal,"foreground and background measurements stay independent");
            Check(foreground.MovementPollMs==2&&foreground.TargetRetryMs==150,"fast movement and target samples select bounded polling and retry values");
            int before=foreground.Snapshot().Sum(r=>r.Samples);foreground.Record("Unknown",4,true);foreground.Record("Target",-1,true);foreground.Record("Target",20000,true);Check(foreground.Snapshot().Sum(r=>r.Samples)==before,"invalid or unrelated samples are ignored");
            var moving=new MovingClient();var observed=new ClientResponsePacing(true,false,VirtualLootSpeed.Normal);
            var stepper=new PositionStepper(moving,moving,delegate{return moving.Time;},delegate(int ms,CancellationToken token){moving.Time+=ms;});stepper.ResponseObserved=delegate(long elapsed,bool ok){observed.Record("Movement",elapsed,ok);};stepper.PollInterval=delegate{return observed.MovementPollMs;};
            Check(stepper.Step("RIGHT",40,CancellationToken.None)&&observed.Snapshot().Single().Samples==1,"movement learning records an observed coordinate change");
            var fixture=new ContainerInputTests.Fixture {Closed=true};fixture.Config.AutomaticSlots=true;fixture.Config.ItemIds="99";
            var session=new SelectiveLootSession(fixture.Config,fixture,fixture.Sink(),delegate{});session.ResponseObserved=observed.Record;
            session.Tick("body",18190,0,delegate{fixture.Closed=false;return true;},delegate{return true;},CancellationToken.None);
            Check(!observed.Snapshot().Any(r=>r.Action=="Window"),"sending an opening click alone is not a response sample");
            session.Tick("body",18190,50,delegate{throw new Exception("Repeated open");},delegate{return true;},CancellationToken.None);
            Check(observed.Snapshot().Single(r=>r.Action=="Window").P95Ms==50,"actual adopted corpse window confirms the window response");
            var targetPacing=new ClientResponsePacing(true,false,VirtualLootSpeed.Normal);var pending=new PendingTargetSelection {ResponseObserved=delegate(long elapsed,bool ok){targetPacing.Record("Target",elapsed,ok);},InitialWait=delegate{return 500;}};
            var world=new WorldSnapshot {Player=new PlayerSnapshot {X=100,Y=100,Z=7},Creatures=new[]{new CreatureSnapshot {Id=17,Name="Goblin",Kind="monster",HealthPercent=100,X=101,Y=100,Z=7}}};
            pending.Sent(17,"Goblin",0);Check(pending.Wait(17,"Goblin",7,world,300,delegate{})&&targetPacing.Snapshot().Length==0,"a sent target click does not count as a confirmed target sample");
            world.TargetId=17;pending.Wait(17,"Goblin",7,world,350,delegate{});Check(targetPacing.Snapshot().Single().Samples==1,"selected-ID readback confirms target latency");
            pending.InitialWait=delegate{return 900;};world.TargetId=0;pending.Sent(17,"Goblin",0);pending.Sent(17,"Goblin",1000);Check(pending.Wait(17,"Goblin",7,world,1600,delegate{}),"later retries do not fall below the learned initial response window");
            string root=Path.Combine(assets,"development","insights-test-"+Guid.NewGuid().ToString("N"));var report=new RouteInsights(root);report.Begin(Source,"Fixture",false);
            var frame=new DebugMapFrame {Player=new MapPoint {X=100,Y=100,Z=7},RouteIndex=1};report.Observe(frame,0);report.Log("Movement unconfirmed toward 101:100:7");report.Log("Movement unconfirmed toward 101:100:7");
            Check(report.Snapshot().Problems.Single().Count==1,"repeated log spam is grouped into one incident");
            report.Observe(frame,2500);report.Log("Movement unconfirmed toward 101:100:7");report.Observe(frame,5000);report.Log("Movement unconfirmed toward 101:100:7");
            var snapshot=report.Snapshot();Check(snapshot.Problems.Single().Count==3&&snapshot.Problems[0].Waypoint==1&&snapshot.Waypoints[0].ActiveMs==5000,"repeated problem positions and active waypoint time are aggregated");
            snapshot.Problems[0].Count=999;snapshot.Route[0].X=999;Check(report.Snapshot().Problems[0].Count==3&&report.Snapshot().Route[0].X==100,"UI snapshots cannot mutate the report");
            Check(report.Matches(Source)&&!report.Matches(Source.Replace("x=104","x=105")),"route selection uses a geometry fingerprint and never rewrites the route");
            report.EndAndSave();var restored=new RouteInsights(root);Check(restored.Snapshot().Problems[0].Count==3,"latest route report persists locally");
            restored.Begin(Source,"Fixture",false);restored.Observe(frame,0);Check(restored.Snapshot().Waypoints[0].Visits==2,"the same route and mode accumulate visits across runs");
            restored.Begin(Source,"Fixture",true);Check(restored.Snapshot().Problems.Length==0,"another execution mode starts a separate report");
            for(int i=0;i<300;i++){restored.Observe(frame,i*2500);restored.Log("Movement unconfirmed toward "+(100+i)+":100:7");}Check(restored.Snapshot().Problems.Length==256,"problem storage remains bounded");
            bool busy=false;try{restored.Reset();}catch(InvalidOperationException){busy=true;}Check(busy,"running report cannot be reset mid-session");restored.EndAndSave();restored.Reset();Check(new RouteInsights(root).Snapshot().Problems.Length==0,"reset clears only observations and persists the empty report");
        }
        public static void Smoke(string assets){
            var report=new RouteInsights(Path.Combine(assets,"development","insights-ui"));report.Begin(Source,"Preview character",true);var frame=new DebugMapFrame {Player=new MapPoint {X=100,Y=100,Z=7},RouteIndex=1};
            for(int i=0;i<3;i++){report.Observe(frame,i*2500);report.Log("Movement unconfirmed toward 102:100:7");}report.Log("Loot pending: corpse container did not open in the assigned window 2");
            var pacing=new ClientResponsePacing(true,true,VirtualLootSpeed.Normal);for(int i=0;i<8;i++){pacing.Record("Window",120,true);pacing.Record("Movement",70,true);}
            using(var form=new Form {ClientSize=new Size(850,700),Text="Hunt insights preview"})using(var panel=new HuntInsightsPanel(report)){
                form.Controls.Add(panel);panel.AutomaticTiming=panel.AnalyzeRoute=true;form.Show();panel.RefreshReport(pacing);Application.DoEvents();
                using(var bitmap=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size));bitmap.Save(Path.Combine(assets,"hunt-insights-ui-smoke.png"));}
                panel.SetBusy(true);Check(panel.AutomaticTiming&&panel.AnalyzeRoute,"starting a hunt preserves the selected experimental options");form.Close();
            }
        }
    }
}
