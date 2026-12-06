using System;
using System.Collections.Generic;
namespace LuaActions {
    // Read-only observation: never sends game inputs or edits the active profile.
    public sealed class RecordedTransition {
        public int SampleIndex {get;set;}
        public int FromX {get;set;} public int FromY {get;set;} public int FromZ {get;set;}
        public int ToX {get;set;} public int ToY {get;set;} public int ToZ {get;set;}
        public string Action {get;set;}
        public string Location {get{return FromX+":"+FromY+":"+FromZ+" -> "+ToX+":"+ToY+":"+ToZ;}}
    }
    public sealed class RouteRecorder {
        public const int MaximumSamples=20000;
        readonly List<RoutePoint> samples=new List<RoutePoint>();
        public readonly List<RecordedTransition> Transitions=new List<RecordedTransition>();
        string name;
        public int SampleCount {get{return samples.Count;}}
        public int RopeItemId {get;set;}
        public void Observe(PlayerSnapshot player){
            if(player==null||String.IsNullOrEmpty(player.Name)||player.X<1||player.X>65534||player.Y<1||player.Y>65534||player.Z<0||player.Z>15||player.MaxHealth<=0||player.Health<=0)throw new InvalidOperationException("Recording stopped: character position is unavailable or character is not alive.");
            if(name!=null&&name!=player.Name)throw new InvalidOperationException("Recording stopped: character changed.");
            name=player.Name;
            var next=new RoutePoint {X=player.X,Y=player.Y,Z=player.Z,Radius=2,TimeoutMs=3000};
            if(samples.Count>0){var prior=samples[samples.Count-1];int distance=Math.Max(Math.Abs(next.X-prior.X),Math.Abs(next.Y-prior.Y));
                if(next.Z==prior.Z&&distance==0)return;
                if(Math.Abs(next.Z-prior.Z)>1||distance>8||(next.Z==prior.Z&&distance>1))throw new InvalidOperationException("Recording stopped: position jumped or samples were missed. Stop and review the draft before continuing.");
                if(next.Z!=prior.Z){prior.Radius=0;next.Radius=0;Transitions.Add(new RecordedTransition {SampleIndex=samples.Count-1,FromX=prior.X,FromY=prior.Y,FromZ=prior.Z,ToX=next.X,ToY=next.Y,ToZ=next.Z,Action="Confirm action"});}
            }
            if(samples.Count>=MaximumSamples)throw new InvalidOperationException("Recording sample limit reached. Stop and review the draft.");
            samples.Add(next);
        }
        static RoutePoint Copy(RoutePoint p){return new RoutePoint {X=p.X,Y=p.Y,Z=p.Z,Radius=p.Radius,Direction=p.Direction,ToZ=p.ToZ,TimeoutMs=p.TimeoutMs,ToolItemId=p.ToolItemId};}
        static int Distance(RoutePoint a,RoutePoint b){return Math.Max(Math.Abs(a.X-b.X),Math.Abs(a.Y-b.Y));}
        public List<RoutePoint> Build(){
            if(samples.Count<2)throw new InvalidOperationException("Walk at least one tile before applying a recording.");
            var raw=samples.ConvertAll(Copy);
            foreach(var change in Transitions){var point=raw[change.SampleIndex];string key=change.Action;
                if(key!="UP"&&key!="DOWN"&&key!="LEFT"&&key!="RIGHT"&&key!="F2"&&key!="RIGHT_CLICK_UP"&&key!="ROPE")throw new InvalidOperationException("Confirm every floor-change action before applying the route.");
                if(key=="ROPE"){if(RopeItemId<1||RopeItemId>65535)throw new InvalidOperationException("Select the rope/tool on Cavebot before recording a Rope up action.");point.ToolItemId=RopeItemId;}
                point.Direction=key;point.ToZ=change.ToZ;point.Radius=0;
                // The tile before the action and the first landing are mandatory.
                if(change.SampleIndex>0)raw[change.SampleIndex-1].Radius=0;
            }
            raw[0].Radius=0;raw[raw.Count-1].Radius=0;
            var result=new List<RoutePoint>();result.Add(raw[0]);
            for(int i=1;i<raw.Count-1;i++){
                var before=raw[i-1];var at=raw[i];var after=raw[i+1];var anchor=result[result.Count-1];
                bool straight=at.Z==before.Z&&at.Z==after.Z&&(at.X-before.X)*(after.Y-at.Y)==(at.Y-before.Y)*(after.X-at.X)&&
                    (at.X-before.X)*(after.X-at.X)+(at.Y-before.Y)*(after.Y-at.Y)>0;
                if(at.Radius==0||!String.IsNullOrEmpty(at.Direction)||!straight||Distance(anchor,after)>6)result.Add(at);
            }
            result.Add(raw[raw.Count-1]);
            if(result.Count>RouteDocument.MaximumPoints)throw new InvalidOperationException("Recording contains more than 500 simplified waypoints. Record a shorter route.");
            // Reuse the profile parser's validation for transition constraints.
            RouteDocument.Read("local p={\nroute={}\n}").Write(result);
            int row;var issue=RouteDocument.ConnectionIssue(result,out row);if(issue!=null)throw new InvalidOperationException(issue);
            return result;
        }
    }
}
