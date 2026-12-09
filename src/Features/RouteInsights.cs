using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace LuaActions {
    public sealed class RouteInsightRow {
        public int Waypoint {get;set;}public int X {get;set;}public int Y {get;set;}public int Z {get;set;}
        public string Problem {get;set;}public int Count {get;set;}public string LastMessage {get;set;}public string Suggestion {get;set;}
        public string Position {get{return X+":"+Y+":"+Z;}}
    }
    public sealed class WaypointInsight {
        public int Waypoint {get;set;}public int Visits {get;set;}public long ActiveMs {get;set;}
        public double ActiveSeconds {get{return Math.Round(ActiveMs/1000.0,1);}}
    }
    public sealed class RouteInsightSnapshot {
        public string RouteKey,Character,SavedUtc;public bool Background;
        public MapPoint[] Route=new MapPoint[0];public RouteInsightRow[] Problems=new RouteInsightRow[0];public WaypointInsight[] Waypoints=new WaypointInsight[0];
    }
    public sealed class RouteInsights {
        readonly object gate=new object();readonly string path;
        RouteInsightSnapshot report=new RouteInsightSnapshot();
        readonly Dictionary<string,RouteInsightRow> problems=new Dictionary<string,RouteInsightRow>();
        readonly Dictionary<string,long> seen=new Dictionary<string,long>();
        readonly Dictionary<int,WaypointInsight> waypoints=new Dictionary<int,WaypointInsight>();
        bool active;MapPoint player;int waypoint;long lastTime;
        public RouteInsights(string root){path=Path.Combine(root,"diagnostics","route-insights-latest.json");try{if(File.Exists(path)&&new FileInfo(path).Length<=512*1024){var loaded=new JavaScriptSerializer().Deserialize<RouteInsightSnapshot>(File.ReadAllText(path,Encoding.UTF8));if(loaded!=null&&loaded.Route!=null&&loaded.Route.Length<=500&&loaded.Problems!=null&&loaded.Problems.Length<=256&&loaded.Waypoints!=null&&loaded.Waypoints.Length<=500)Restore(loaded);}}catch(Exception){}}
        void Restore(RouteInsightSnapshot loaded){report=loaded;problems.Clear();waypoints.Clear();foreach(var row in loaded.Problems)if(row!=null)problems[Key(row)]=row;foreach(var row in loaded.Waypoints)if(row!=null)waypoints[row.Waypoint]=row;}
        static string Key(RouteInsightRow row){return row.Problem+"|"+row.Position;}
        public bool Matches(string source){try{var points=RouteDocument.Read(source).Points;string key=FlightRecorder.Hash(String.Join("|",points.Select(p=>p.X+":"+p.Y+":"+p.Z+":"+p.Direction+":"+p.ToZ+":"+p.Radius+":"+p.ToolItemId)));lock(gate)return key==report.RouteKey;}catch(ArgumentException){return false;}}
        public void Begin(string source,string character,bool background){
            var points=RouteDocument.Read(source).Points;
            var canonical=String.Join("|",points.Select(p=>p.X+":"+p.Y+":"+p.Z+":"+p.Direction+":"+p.ToZ+":"+p.Radius+":"+p.ToolItemId));
            string key=FlightRecorder.Hash(canonical);
            lock(gate){if(report.RouteKey!=key||report.Character!=character||report.Background!=background)Restore(new RouteInsightSnapshot {RouteKey=key,Character=character,Background=background,Route=points.Select(p=>new MapPoint {X=p.X,Y=p.Y,Z=p.Z}).ToArray()});seen.Clear();player=null;waypoint=0;lastTime=0;active=true;}
        }
        public void Observe(DebugMapFrame frame,long time){if(frame==null||frame.Player==null)return;lock(gate){if(!active)return;
            if(waypoint>0&&waypoints.ContainsKey(waypoint)&&time>=lastTime)waypoints[waypoint].ActiveMs+=Math.Min(10000,time-lastTime);
            int next=frame.RouteIndex;if(next>=1&&next<=report.Route.Length){WaypointInsight row;if(!waypoints.TryGetValue(next,out row)){row=new WaypointInsight {Waypoint=next};waypoints.Add(next,row);}if(next!=waypoint)row.Visits++;}
            waypoint=next;player=new MapPoint {X=frame.Player.X,Y=frame.Player.Y,Z=frame.Player.Z};lastTime=time;
        }}
        public void Log(string message){if(String.IsNullOrEmpty(message))return;lock(gate){if(!active||player==null)return;
            string kind=null,suggestion=null;
            if(message.StartsWith("Movement unconfirmed",StringComparison.Ordinal)||message.StartsWith("Movement timeout",StringComparison.Ordinal)){kind="Movement";suggestion="Check the tile or narrow passage; consider a reviewed extra waypoint.";}
            else if(message.StartsWith("Loot pending: corpse container did not open",StringComparison.Ordinal)){kind="Corpse opening";suggestion="Check the corpse click and whether its window can open visibly.";}
            else if(message.StartsWith("Loot interaction interrupted",StringComparison.Ordinal)||message.StartsWith("Loot cleanup pending",StringComparison.Ordinal)){kind="Loot interrupted";suggestion="Review movement or changing container contents at this position.";}
            else if(message.StartsWith("Target selection timed out",StringComparison.Ordinal)||message.StartsWith("Target selection not confirmed",StringComparison.Ordinal)){kind="Target selection";suggestion="Check view calibration, coverage and attack controls.";}
            else return;
            var match=Regex.Match(message,@"(?<!\d)(\d{1,5})[:,](\d{1,5})[:,](\d{1,2})(?!\d)");
            int x=player.X,y=player.Y,z=player.Z;if(match.Success){x=Int32.Parse(match.Groups[1].Value);y=Int32.Parse(match.Groups[2].Value);z=Int32.Parse(match.Groups[3].Value);}
            if(x>65534||y>65534||z>15)return;
            var item=new RouteInsightRow {Waypoint=waypoint,X=x,Y=y,Z=z,Problem=kind,LastMessage=message.Length>240?message.Substring(0,240):message,Suggestion=suggestion};
            string key=Key(item);long previous;if(seen.TryGetValue(key,out previous)&&lastTime-previous<2000)return;
            RouteInsightRow row;if(!problems.TryGetValue(key,out row)){if(problems.Count>=256)return;row=item;problems.Add(key,row);}row.Count=Math.Min(100000,row.Count+1);row.LastMessage=item.LastMessage;seen[key]=lastTime;
        }}
        public RouteInsightSnapshot Snapshot(){lock(gate)return new RouteInsightSnapshot {RouteKey=report.RouteKey,Character=report.Character,Background=report.Background,SavedUtc=report.SavedUtc,Route=report.Route.Select(p=>new MapPoint {X=p.X,Y=p.Y,Z=p.Z}).ToArray(),Problems=problems.Values.OrderByDescending(r=>r.Count).Select(r=>new RouteInsightRow {Waypoint=r.Waypoint,X=r.X,Y=r.Y,Z=r.Z,Problem=r.Problem,Count=r.Count,LastMessage=r.LastMessage,Suggestion=r.Suggestion}).ToArray(),Waypoints=waypoints.Values.OrderBy(r=>r.Waypoint).Select(r=>new WaypointInsight {Waypoint=r.Waypoint,Visits=r.Visits,ActiveMs=r.ActiveMs}).ToArray()};}
        public void Reset(){lock(gate){if(active)throw new InvalidOperationException("Stop the hunt before resetting its report.");Restore(new RouteInsightSnapshot {RouteKey=report.RouteKey,Character=report.Character,Background=report.Background,Route=report.Route});seen.Clear();player=null;waypoint=0;lastTime=0;}EndAndSave();}
        public void EndAndSave(){lock(gate)active=false;var snapshot=Snapshot();if(String.IsNullOrEmpty(snapshot.RouteKey))return;snapshot.SavedUtc=DateTime.UtcNow.ToString("o");Directory.CreateDirectory(Path.GetDirectoryName(path));string temp=path+".tmp";File.WriteAllText(temp,new JavaScriptSerializer().Serialize(snapshot),new UTF8Encoding(false));if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);lock(gate)report.SavedUtc=snapshot.SavedUtc;}
    }
}
