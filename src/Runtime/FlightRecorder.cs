using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Web.Script.Serialization;
using System.Threading;
using MoonSharp.Interpreter;

namespace LuaActions {
    // Flat graph preserves shared corpse references and cycles without Lua source.
    public struct FlightValue { public int Kind,Reference; public double Number; public string Text; }
    public struct FlightEdge { public FlightValue Key,Value; }
    public sealed class FlightNode { public List<FlightEdge> Edges=new List<FlightEdge>(); }
    public sealed class FlightGraph {
        public FlightValue[] Roots;
        public List<FlightNode> Nodes=new List<FlightNode>();
        public long EstimatedBytes;
        public static FlightGraph Capture(params DynValue[] roots) {
            var result=new FlightGraph();var ids=new Dictionary<Table,int>();var tables=new List<Table>();
            Func<DynValue,FlightValue> value=delegate(DynValue v) {
                var a=new FlightValue();
                if(v.Type==DataType.Nil || v.Type==DataType.Void)return a;
                if(v.Type==DataType.Number){a.Kind=1;a.Number=v.Number;}
                else if(v.Type==DataType.String){a.Kind=2;a.Text=v.String;result.EstimatedBytes+=v.String.Length*2+24;}
                else if(v.Type==DataType.Boolean){a.Kind=3;a.Number=v.Boolean ? 1 : 0;}
                else if(v.Type==DataType.Table){a.Kind=4;int id;if(!ids.TryGetValue(v.Table,out id)){id=tables.Count;ids.Add(v.Table,id);tables.Add(v.Table);result.Nodes.Add(new FlightNode());}a.Reference=id;}
                else throw new InvalidOperationException("Replay snapshot contains executable/non-data value: "+v.Type);
                return a;
            };
            result.Roots=new FlightValue[roots.Length];for(int i=0;i<roots.Length;i++)result.Roots[i]=value(roots[i]);
            int entries=0;var budget=Stopwatch.StartNew();
            for(int i=0;i<tables.Count;i++)foreach(var pair in tables[i].Pairs) {
                // Derived caches are rebuilt from recorded terrain. Serializing
                // their duplicate graphs would undo the planning-time savings.
                // Rebuilt sight caches may also contain closures; never persist code.
                if(pair.Key.Type==DataType.String && (pair.Key.String=="_shotChecks" || pair.Key.String=="terrainGraph" || pair.Key.String=="_terrainGraph"))continue;
                if(++entries>60000 || tables.Count>16000)throw new InvalidOperationException("Replay snapshot exceeds capture limit");
                if(entries%256==0 && budget.ElapsedMilliseconds>12)throw new InvalidOperationException("Replay capture time budget exceeded");
                result.Nodes[i].Edges.Add(new FlightEdge {Key=value(pair.Key),Value=value(pair.Value)});result.EstimatedBytes+=112;
            }
            return result;
        }
        public DynValue[] Restore(Script script) {
            if(Nodes==null || Nodes.Count>16000 || Roots==null || Roots.Length!=3)throw new InvalidDataException("Invalid replay graph");
            var tables=new Table[Nodes.Count];for(int i=0;i<tables.Length;i++)tables[i]=new Table(script);
            Func<FlightValue,DynValue> value=delegate(FlightValue v) {
                switch(v.Kind){case 0:return DynValue.Nil;case 1:return DynValue.NewNumber(v.Number);case 2:return DynValue.NewString(v.Text??"");case 3:return DynValue.NewBoolean(v.Number!=0);case 4:if(v.Reference<0 || v.Reference>=tables.Length)throw new InvalidDataException("Invalid replay reference");return DynValue.NewTable(tables[v.Reference]);default:throw new InvalidDataException("Invalid replay scalar");}
            };
            int count=0;for(int i=0;i<Nodes.Count;i++)foreach(var e in Nodes[i].Edges){if(++count>60000)throw new InvalidDataException("Replay graph too large");tables[i].Set(value(e.Key),value(e.Value));}
            var roots=new DynValue[Roots.Length];for(int i=0;i<roots.Length;i++)roots[i]=value(Roots[i]);return roots;
        }
    }
    public sealed class FlightFrame { public double At; public long RecordedAt; public bool Resume; public FlightGraph Graph; public string Expected; public double CaptureMs; }
    public sealed class FlightEvent { public long At; public string Text; }
    public sealed class FlightReport {
        public int Format=1;
        public string Version="0.38.0",SavedUtc,LibraryHash;
        public int Skipped;
        public FlightFrame[] Frames;
        public FlightEvent[] Events;
    }
    public sealed class FlightRecorder {
        readonly object gate=new object();readonly Queue<FlightFrame> frames=new Queue<FlightFrame>();readonly Queue<FlightEvent> events=new Queue<FlightEvent>();
        readonly Stopwatch clock=Stopwatch.StartNew();
        FlightFrame pending;long bytes;double nextAt;int skipped,epoch;
        volatile bool enabled=true;
        int captureIntervalMs=500;
        public bool Enabled {
            get {return enabled;}
            set {lock(gate){if(enabled==value)return;enabled=value;epoch++;pending=null;if(value)nextAt=0;}}
        }
        // 2 Hz retains a useful decision/context history without copying the
        // loaded terrain five times per second. Full diagnostics can opt in to
        // 200 ms; a slower interval never changes the hunt or its safety checks.
        public int CaptureIntervalMs {
            get {return Thread.VolatileRead(ref captureIntervalMs);}
            set {
                if(value<200 || value>2000)throw new ArgumentOutOfRangeException("value","Capture interval must be between 200 and 2000 ms.");
                lock(gate){if(captureIntervalMs==value)return;Interlocked.Exchange(ref captureIntervalMs,value);epoch++;pending=null;nextAt=0;}
            }
        }
        static bool ValidTime(double now){return !Double.IsNaN(now)&&!Double.IsInfinity(now)&&now>=0;}
        // This is a query, not a reservation. Begin rechecks under the gate, so
        // the optional caller hint cannot bypass scheduling or a live disable.
        public bool ShouldCapture(double now) {
            if(!enabled || !ValidTime(now))return false;
            lock(gate)return enabled&&now>=nextAt;
        }
        internal static double CaptureDelay(int interval,double elapsed,bool failed) {
            return elapsed>4 || failed ? Math.Min(2000,Math.Max(interval,Math.Ceiling(elapsed*100))) : interval;
        }
        public void Begin(Table world,Table state,Table profile,double now,bool resume) {
            if(!enabled)return;
            int generation,interval;
            lock(gate) {
                pending=null;if(!enabled || !ValidTime(now) || now<nextAt)return;
                generation=epoch;interval=captureIntervalMs;nextAt=now+interval;
            }
            var sw=Stopwatch.StartNew();
            FlightFrame frame=null;
            try {frame=new FlightFrame {At=now,RecordedAt=clock.ElapsedMilliseconds,Resume=resume,Graph=FlightGraph.Capture(DynValue.NewTable(world),DynValue.NewTable(state),DynValue.NewTable(profile))};frame.CaptureMs=sw.Elapsed.TotalMilliseconds;}
            catch(Exception) { }
            double elapsed=sw.Elapsed.TotalMilliseconds;
            lock(gate) {
                if(!enabled || generation!=epoch)return;
                if(frame==null)skipped++;
                pending=frame;
                // Expensive/failed copies back off toward roughly 1% capture
                // duty, capped at 2 s. This also reduces repeated allocations
                // when a snapshot is too large; there are no sleeps or reads.
                nextAt=now+CaptureDelay(interval,elapsed,frame==null);
            }
        }
        public static string Decision(Table action,Table state) {
            Func<Table,string,string> scalar=(t,k)=>t==null ? "" : t.Get(k).ToPrintString();
            var c=action.Get("corpse").Table;var spell=action.Get("spell").Table;
            return String.Join("|",new[]{scalar(action,"kind"),scalar(action,"key"),scalar(action,"targetId"),scalar(action,"reason"),scalar(c,"id"),scalar(c,"instance"),scalar(c,"x"),scalar(c,"y"),scalar(c,"z"),scalar(spell,"key"),scalar(spell,"targetId"),scalar(state.Get("focus").Table,"id"),scalar(state,"index"),scalar(state,"round")});
        }
        public void Complete(Table action,Table state) {
            if(!enabled)return;
            FlightFrame frame;int generation;
            lock(gate){frame=pending;pending=null;generation=epoch;}if(frame==null)return;
            frame.Expected=Decision(action,state);
            lock(gate){if(!enabled || generation!=epoch)return;frames.Enqueue(frame);bytes+=frame.Graph.EstimatedBytes;while(frames.Count>150 || bytes>64L*1024*1024 || frames.Count>0 && frame.At-frames.Peek().At>30000)bytes-=frames.Dequeue().Graph.EstimatedBytes;}
        }
        public void Event(string text) {
            if(!enabled || text==null)return;long now=clock.ElapsedMilliseconds;
            lock(gate){if(!enabled)return;events.Enqueue(new FlightEvent {At=now,Text=text.Length>1500 ? text.Substring(0,1500) : text});while(events.Count>2048 || events.Count>0 && now-events.Peek().At>30000)events.Dequeue();}
        }
        public FlightReport Snapshot(string hash) {lock(gate)return new FlightReport {SavedUtc=DateTime.UtcNow.ToString("o"),LibraryHash=hash,Skipped=skipped,Frames=frames.ToArray(),Events=events.ToArray()};}
        public static string Hash(string library) {using(var sha=System.Security.Cryptography.SHA256.Create())return BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(library))).Replace("-","");}
        static JavaScriptSerializer Json(){return new JavaScriptSerializer {MaxJsonLength=256*1024*1024,RecursionLimit=100};}
        public static string Save(string root,FlightReport report) {
            if(report.Frames.Length==0 && report.Events.Length==0)throw new InvalidOperationException("Noch keine Jagd-Aufzeichnung vorhanden. LIVE starten und kurz warten.");
            string folder=Path.Combine(root,"diagnostics");Directory.CreateDirectory(folder);
            string path=Path.Combine(folder,"problem-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+"-"+Guid.NewGuid().ToString("N").Substring(0,6)+".json.gz");
            string temp=path+".tmp";
            try {using(var stream=File.Create(temp))using(var zip=new GZipStream(stream,CompressionMode.Compress))using(var writer=new StreamWriter(zip))writer.Write(Json().Serialize(report));File.Move(temp,path);return path;}
            finally {if(File.Exists(temp))File.Delete(temp);}
        }
        public static string Replay(string root,string path) {
            if(new FileInfo(path).Length>64L*1024*1024)throw new InvalidDataException("Replay file too large");
            string json;using(var file=File.OpenRead(path))using(var zip=new GZipStream(file,CompressionMode.Decompress))using(var reader=new StreamReader(zip)) {
                var b=new System.Text.StringBuilder();var chars=new char[8192];int n;while((n=reader.Read(chars,0,chars.Length))>0){if(b.Length+n>256*1024*1024)throw new InvalidDataException("Replay expands beyond limit");b.Append(chars,0,n);}json=b.ToString();
            }
            var report=Json().Deserialize<FlightReport>(json);if(report==null || report.Format!=1 || report.Frames==null || report.Frames.Length>150)throw new InvalidDataException("Unsupported replay format");
            string library=Runner.LoadHuntLibrary(root);int same=0,different=0;var output=new System.Text.StringBuilder();
            output.AppendLine("Independent sampled decisions; no game connection or inputs. Events are observations, not a simulated server.");
            output.AppendLine("Library matches recording: "+(Hash(library)==report.LibraryHash));
            foreach(var f in report.Frames) {
                var script=new Script(CoreModules.Preset_HardSandbox | CoreModules.Coroutine);script.DoString(library);
                var roots=f.Graph.Restore(script);var hunt=script.Globals.Get("Hunt").Table;
                var routine=script.CreateCoroutine(hunt.Get(f.Resume ? "resume" : "next")).Coroutine;routine.AutoYieldCounter=10000;
                var timer=Stopwatch.StartNew();var answer=routine.Resume(roots[2],roots[1],roots[0],DynValue.NewNumber(f.At));
                while(routine.State!=CoroutineState.Dead){if(timer.ElapsedMilliseconds>2000)throw new InvalidDataException("Replay decision exceeded time limit");answer=routine.Resume();}
                string actual=Decision(answer.Table,roots[1].Table);
                if(actual==f.Expected)same++;else {different++;output.AppendLine(f.At+" ms: recorded "+f.Expected+" -> replay "+actual);}
            }
            output.AppendLine("Matched: "+same+"; changed: "+different+"; skipped captures: "+report.Skipped);return output.ToString();
        }
    }
}
