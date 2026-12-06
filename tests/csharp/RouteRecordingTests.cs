using System;
using System.IO;
using System.Threading;
namespace LuaActions {
    public static class RouteRecordingTests {
        static void Check(bool value,string name){if(!value)throw new Exception("Route recording: "+name);Console.WriteLine("PASS: "+name);}
        static PlayerSnapshot P(int x,int y=100,int z=7){return new PlayerSnapshot {Name="Fixture",X=x,Y=y,Z=z,Health=100,MaxHealth=100};}
        static bool Reject(Action action){try{action();return false;}catch(InvalidOperationException){return true;}catch(ArgumentException){return true;}}
        public static void Run(string root){
            var record=new RouteRecorder();for(int x=100;x<=124;x++)record.Observe(P(x));for(int y=101;y<=106;y++)record.Observe(P(124,y));
            var points=record.Build();Check(points.Count<12&&points[0].Radius==0&&points[points.Count-1].Radius==0,"movement is simplified with exact endpoints");
            Check(points.Exists(delegate(RoutePoint p){return p.X==124&&p.Y==100;}),"turns survive simplification");
            Check(points.Exists(delegate(RoutePoint p){return p.Radius==2;}),"recorded walking anchors opt into flexible replay");
            int count=record.SampleCount;record.Observe(P(124,106));Check(record.SampleCount==count,"standing still does not add route nodes");
            Check(Reject(delegate{record.Observe(P(130,106));})&&record.SampleCount==count,"missed samples stop instead of drawing a path through unknown corners");
            var changed=P(125,106);changed.Name="Other";Check(Reject(delegate{record.Observe(changed);}),"recording cannot switch characters");
            var stairs=new RouteRecorder();stairs.Observe(P(100));stairs.Observe(P(101));stairs.Observe(P(102));stairs.Observe(P(102,101,8));stairs.Observe(P(103,101,8));
            Check(stairs.Transitions.Count==1&&Reject(delegate{stairs.Build();}),"observed floor changes require confirmation");
            stairs.Transitions[0].Action="DOWN";var path=stairs.Build();Check(path.Exists(delegate(RoutePoint p){return p.Direction=="DOWN"&&p.X==102&&p.Y==100&&p.Z==7&&p.ToZ==8&&p.Radius==0;}),"confirmed stairs retain exact source and destination floor");
            Check(path.Exists(delegate(RoutePoint p){return p.X==102&&p.Y==101&&p.Z==8&&p.Radius==0;}),"landing cannot be simplified away");
            stairs.Transitions[0].Action="F2";Check(Reject(delegate{stairs.Build();}),"up-only tool actions cannot be used for a down transition");
            var up=new RouteRecorder();up.Observe(P(100));up.Observe(P(101));up.Observe(P(101,100,6));up.Transitions[0].Action="RIGHT_CLICK_UP";Check(up.Build()[1].Direction=="RIGHT_CLICK_UP","confirmed ladder/use action survives recording");
            up.Transitions[0].Action="F2";Check(up.Build()[1].Direction=="F2","confirmed existing F2 up action survives recording");
            up.Transitions[0].Action="ROPE";up.RopeItemId=777;Check(up.Build()[1].Direction=="ROPE"&&up.Build()[1].ToolItemId==777,"confirmed rope action preserves the selected multi-tool while recording");
            string source="local p={\nroute={{x=90,y=90,z=7}}\n}\n-- keep settings and comments\n";
            string saved=RouteDocument.Read(source).Write(points);var restored=RouteDocument.Read(saved);Check(restored.Points.Count==points.Count&&restored.Points[1].Radius==2&&saved.Contains("keep settings and comments"),"flexible radius round-trips without changing the surrounding profile");
            Check(RouteDocument.Read(source).Points[0].Radius==0,"existing route points stay exact");
            bool invalidRadius=false;try{RouteDocument.Read(source.Replace("z=7}","z=7,radius=1.5}"));}catch(ArgumentException){invalidRadius=true;}Check(invalidRadius,"fractional route radius is rejected by the editor");
            RouteRecordingForm.Test(root);
            new Runner(new DataOnlySink(),Console.WriteLine,new CaveConfig(),null,Runner.LoadHuntLibrary(root)).Run(File.ReadAllText(Path.Combine(root,"tests","recorded-route.lua")),CancellationToken.None);
        }
    }
}
