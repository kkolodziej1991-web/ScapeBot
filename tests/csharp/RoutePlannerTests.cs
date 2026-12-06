using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace LuaActions
{
    public static class RoutePlannerTests
    {
        static void Check(bool ok,string text) {if(!ok)throw new Exception("FAIL: "+text);Console.WriteLine("PASS: "+text);}
        static PlannerGrid Grid(int z,int width=12,int height=9) {return new PlannerGrid {Z=z,Area=new Rectangle(33300,32280,width,height),Ground=Enumerable.Repeat(true,width*height).ToArray()};}
        static RoutePoint P(int x,int y,int z,string direction="",int? to=null) {return new RoutePoint {X=63300+x,Y=32280+y,Z=z,Direction=direction,ToZ=to,TimeoutMs=3000};}
        static PlannerRequest Request(PlannerGrid grid) {return new PlannerRequest {Area=grid.Area,OffsetX=30000,MinFloor=grid.Z,MaxFloor=grid.Z,StartX=63301,StartY=32281,StartZ=grid.Z,Grids=new Dictionary<int,PlannerGrid>{{grid.Z,grid}},Spawns=new List<PlannerSpawn>{new PlannerSpawn{x=33309,y=32286,z=grid.Z,Name="Fixture"}}};}
        static void PathsValid(PlannerRequest request,PlannerResult result) {
            foreach(var leg in result.Legs)for(int i=0;i<leg.Path.Count;i++) {var point=leg.Path[i];if(!request.Grids[leg.Z].Open(request.Grids[leg.Z].Index(point.X,point.Y)))throw new Exception("Plan crossed blocked tile");if(i>0 && Math.Abs(point.X-leg.Path[i-1].X)+Math.Abs(point.Y-leg.Path[i-1].Y)!=1)throw new Exception("Plan cut corner / jumped tiles");}
        }
        public static void Run(string root) {
            Check(PlannerSource.Slugs("Minotaur, Minotaur Mage,minotaur").SequenceEqual(new[]{"minotaur","minotaur-mage"}),"planner normalizes bounded monster names and removes duplicates");
            bool rejected=false;try{PlannerSource.Slugs("../../secret");}catch(ArgumentException){rejected=true;}Check(rejected,"planner rejects paths/URLs in monster input");
            rejected=false;try{PlannerSource.ParseSpawns("{\"creature\":{\"name\":\"M\"},\"spawns\":[{\"x\":5,\"y\":6,\"z\":44}]}");}catch(InvalidDataException){rejected=true;}Check(rejected,"planner rejects malformed floor coordinates");
            var parsed=PlannerSource.ParseSpawns("{\"creature\":{\"name\":\"M\"},\"spawns\":[{\"x\":33302,\"y\":32281,\"z\":7}]}");Check(parsed.Count==1 && parsed[0].Name=="M","planner imports spawn positions without executing external content");
            Check(!PlannerFloor.SuggestedGround(Color.Yellow) && !PlannerFloor.SuggestedGround(Color.FromArgb(255,51,0)) && !PlannerFloor.SuggestedGround(Color.FromArgb(51,102,153)) && !PlannerFloor.SuggestedGround(Color.Black) && PlannerFloor.SuggestedGround(Color.FromArgb(153,153,153)),"planner excludes candidate stairs, walls, water and unknown pixels");
            var g=Grid(7);for(int y=0;y<7;y++)g.Ground[y*g.Area.Width+5]=false;
            var r=Request(g);var result=ExperimentalRoutePlanner.Build(r,CancellationToken.None);PathsValid(r,result);
            Check(result.Applicable && result.Covered==1 && result.Points.First().X==result.Points.Last().X && result.Points.First().Y==result.Points.Last().Y,"planner routes around a wall and closes a single-floor circuit");
            Check(result.Points.Any(p=>p.Y>=32287),"planner retains intermediate corner anchors instead of a straight line through the wall");
            for(int y=7;y<9;y++)g.Ground[y*g.Area.Width+5]=false;
            result=ExperimentalRoutePlanner.Build(r,CancellationToken.None);Check(result.Covered==0 && result.Uncovered.Count==1 && result.Applicable,"disconnected spawn is explicitly uncovered without blocking an otherwise usable draft");
            r.Spawns=new List<PlannerSpawn>{new PlannerSpawn{x=33305,y=32281,z=7,Name="Wall"}};r.StartX=63304;r.Coverage=6;
            result=ExperimentalRoutePlanner.Build(r,CancellationToken.None);Check(result.Covered==0,"coverage radius never counts a blocked or separated tile through a wall");
            r=Request(Grid(7));r.MaxFloor=8;result=ExperimentalRoutePlanner.Build(r,CancellationToken.None);Check(!result.Applicable && result.Issues.Count>0,"multi-floor generation refuses to invent unrecorded stairs");
            r=Request(Grid(7));r.MaxFloor=8;r.Grids[8]=Grid(8);r.Template=new List<RoutePoint>{P(1,1,7,"RIGHT",8),P(8,5,8,"LEFT",7)};r.Spawns.Add(new PlannerSpawn{x=33303,y=32282,z=8,Name="Other floor"});
            result=ExperimentalRoutePlanner.Build(r,CancellationToken.None);PathsValid(r,result);int row;
            Check(result.Applicable && result.ReusedStairs==2 && result.Covered==2 && RouteDocument.ConnectionIssue(result.Points,out row)==null,"multi-floor draft preserves stairs and closes on the original floor");
            var stairs=result.Points.Where(p=>p.ToZ.HasValue).ToArray();Check(stairs[0].X==63301 && stairs[0].Direction=="RIGHT" && stairs[1].X==63308 && stairs[1].Direction=="LEFT" && stairs[0].TimeoutMs==3000,"recorded stair approaches, direction and timeout remain exact");
            Check(r.Template.Count==2 && r.Template[0].ToZ==8 && r.Template[1].ToZ==7,"draft generation does not mutate the existing route");
            r.Template[1].Direction="ROPE";r.Template[1].ToolItemId=777;
            result=ExperimentalRoutePlanner.Build(r,CancellationToken.None);
            Check(result.Applicable&&result.Points.Any(p=>p.Direction=="ROPE"&&p.ToolItemId==777&&p.ToZ==7),"generated routes preserve the configured rope item on recorded floor changes");
            r.Template[1].Direction="LEFT";r.Template[1].ToolItemId=0;
            r.Crossings.Add(new PlannerCrossing{X=63301,Y=32281,Z=7,ToX=63302,ToY=32281,ToZ=8});
            var landed=ExperimentalRoutePlanner.Build(r,CancellationToken.None);
            Check(landed.ObservedLandings==1 && landed.Legs.First(l=>l.Z==8).Path[0]==new Point(33302,32281),"exactly matching observed crossing supplies a landing for later drafts");
            r.Crossings.Add(new PlannerCrossing{X=63301,Y=32281,Z=7,ToX=63303,ToY=32281,ToZ=8});
            var ambiguous=ExperimentalRoutePlanner.Build(r,CancellationToken.None);
            Check(ambiguous.ObservedLandings==0,"conflicting observed landings are never guessed");
            string profile="-- keep settings\nlocal p={\n route = { {x=63301,y=32281,z=7} }\n}\nHunt.configure(p, {lootDistance=7})";
            var written=ExperimentalRoutePlanner.Apply(profile,profile,result);
            Check(written.Contains("-- keep settings") && written.Contains("lootDistance=7") && RouteDocument.Read(written).Points.Count==result.Points.Count,"applying replaces only the route and round-trips through the existing format");
            rejected=false;try{ExperimentalRoutePlanner.Apply(profile+" ",profile,result);}catch(InvalidOperationException){rejected=true;}Check(rejected,"stale draft cannot overwrite edits made after planning");
            r.Template[1].ToZ=9;result=ExperimentalRoutePlanner.Build(r,CancellationToken.None);Check(!result.Applicable,"draft rejects missing return stairs instead of silently dropping floors");
            var token=new CancellationTokenSource();token.Cancel();rejected=false;try{ExperimentalRoutePlanner.Build(Request(Grid(7)),token.Token);}catch(OperationCanceledException){rejected=true;}Check(rejected,"offline generation supports cancellation");
            r=Request(Grid(7,128,128));r.CoverArea=true;r.Coverage=0;r.Spawns.Clear();result=ExperimentalRoutePlanner.Build(r,CancellationToken.None);Check(!result.Applicable && result.Points.Count>RouteDocument.MaximumPoints,"oversized draft is refused rather than truncating the return route");
            var big=Enumerable.Range(0,RouteDocument.MaximumPoints).Select(i=>P(i,1,7)).ToList();
            string largeProfile=RouteDocument.Read(profile).Write(big);Check(RouteDocument.Read(largeProfile).Points.Count==500,"route editor round-trips the expanded 500-point limit");
            big.Add(P(501,1,7));rejected=false;try{RouteDocument.Read(profile).Write(big);}catch(ArgumentException){rejected=true;}Check(rejected,"route writer still bounds excessive input");
            var lua=new MoonSharp.Interpreter.Script(MoonSharp.Interpreter.CoreModules.Preset_HardSandbox);lua.DoString(Runner.LoadHuntLibrary(root));
            lua.DoString("p={route={}} for i=1,500 do p.route[i]={x=100+i,y=100,z=7} end Hunt.validate(p)");
            rejected=false;try{lua.DoString("p.route[501]={x=602,y=100,z=7} Hunt.validate(p)");}catch(MoonSharp.Interpreter.ScriptRuntimeException e){rejected=e.DecoratedMessage.Contains("1-500");}Check(rejected,"Lua validates 500 points and rejects 501, matching the editor");
            LiveMapFixture(root);
            RoutePlannerForm.TestApplyWorkflow();
        }
        static void LiveMapFixture(string root) {
            string folder=Path.Combine(root,"development","route-planner-fixture");if(!File.Exists(Path.Combine(folder,"floor-5.png")))return;
            var maps=new Dictionary<int,PlannerFloor>();try{
                var r=new PlannerRequest {Area=new Rectangle(33280,32240,65,65),OffsetX=30000,MinFloor=5,MaxFloor=12,Template=RouteDocument.Read(File.ReadAllText(Path.Combine(folder,"recorded-route.lua"))).Points};
                foreach(var slug in new[]{"minotaur","minotaur-guard","minotaur-mage","minotaur-archer"})r.Spawns.AddRange(PlannerSource.ParseSpawns(File.ReadAllText(Path.Combine(folder,slug+".json"))));
                for(int z=5;z<=12;z++){maps[z]=PlannerSource.DecodeFloor(File.ReadAllBytes(Path.Combine(folder,"floor-"+z+".png")),z);r.Grids[z]=PlannerGrid.FromFloor(maps[z],r.Area,null);}
                bool candidate=false;for(int i=0;i<r.Grids[7].Ground.Length;i++){var p=r.Grids[7].Point(i);if((maps[7].ColorAt(p.X,p.Y).ToArgb() & 0xffffff)!=0xffff00)continue;var observations=new Dictionary<string,bool>{{PlannerGrid.Key(p.X,p.Y,7),true}};var checkedGrid=PlannerGrid.FromFloor(maps[7],r.Area,observations);Check(!checkedGrid.Ground[i],"visited candidate stair remains excluded from ordinary walk paths");candidate=true;break;}Check(candidate,"tower fixture includes candidate stair pixels");
                var watch=System.Diagnostics.Stopwatch.StartNew();var result=ExperimentalRoutePlanner.Build(r,CancellationToken.None);PathsValid(r,result);
                Console.WriteLine("Minotaur website fixture: "+result.Summary+" "+watch.ElapsedMilliseconds+" ms; "+String.Join("; ",result.Issues.ToArray()));
                Check(result.Applicable && result.ReusedStairs==18 && result.Covered>150,"actual downloaded tower maps produce a bounded draft preserving all 18 recorded stairs");
                // This is a diagnostic fixture, not proof that website colours match live collision.
                File.WriteAllText(Path.Combine(root,"development","route-planner-preview.txt"),result.Summary+Environment.NewLine+String.Join(Environment.NewLine,result.Issues.ToArray())+Environment.NewLine+"Uncovered: "+String.Join("; ",result.Uncovered.Select(p=>p.Name+" "+p.x+":"+p.y+":"+p.z).ToArray()));
                if(result.Applicable)File.WriteAllText(Path.Combine(root,"development","minotaur-generated-preview.lua"),RouteDocument.Read(File.ReadAllText(Path.Combine(folder,"recorded-route.lua"))).Write(result.Points));
            }finally{foreach(var m in maps.Values)m.Dispose();}
        }
        public static void SmokeTest(string root) {
            string temporary=Path.Combine(Path.GetTempPath(),"route-planner-smoke-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(temporary);
            string source=File.ReadAllText(Path.Combine(root,"scripts","minotaur-world-right1.lua"));
            using(var form=new RoutePlannerForm(temporary,delegate{return source;},delegate(string text){source=text;},delegate{throw new Exception("No client reads in UI smoke test");},delegate{return 0;},delegate{})) {
                form.Show();Application.DoEvents();string file=Path.Combine(root,"development","route-planner-fixture","floor-7.png");
                if(File.Exists(file)){var image=PlannerSource.DecodeFloor(File.ReadAllBytes(file),7);var g=PlannerGrid.FromFloor(image,new Rectangle(33280,32240,65,65),null);var r=new PlannerRequest {Area=g.Area,MinFloor=7,MaxFloor=7,StartX=63301,StartY=32288,StartZ=7,OffsetX=30000,Grids=new Dictionary<int,PlannerGrid>{{7,g}},Spawns=PlannerSource.ParseSpawns(File.ReadAllText(Path.Combine(root,"development","route-planner-fixture","minotaur.json")))};var result=ExperimentalRoutePlanner.Build(r,CancellationToken.None);form.SmokeFixture(image,r.Spawns,result);}
                Application.DoEvents();using(var image=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(image,new Rectangle(Point.Empty,image.Size));image.Save(Path.Combine(root,"route-planner-ui-smoke.png"));}form.Close();
            }
            Console.WriteLine("PASS: experimental route planner UI smoke test (no game inputs)");
        }
    }
}
