using System;
using System.IO;
using System.Diagnostics;
using System.Threading;
using MoonSharp.Interpreter;
namespace LuaActions {
 public static class FlightRecorderTests {
  static void Scheduling(Table world,Table state,Table profile,Table action) {
   var recorder=new FlightRecorder();
   if(recorder.CaptureIntervalMs!=500 || !recorder.Enabled || !recorder.ShouldCapture(0))throw new Exception("Lightweight recorder defaults failed");
   if(FlightRecorder.CaptureDelay(500,1,false)!=500 || FlightRecorder.CaptureDelay(200,10,false)!=1000 || FlightRecorder.CaptureDelay(500,24,false)!=2000 || FlightRecorder.CaptureDelay(2000,1,false)!=2000)throw new Exception("Capture cost backoff is not bounded by the configured cadence");
   foreach(int invalid in new[]{-1,0,199,2001,Int32.MaxValue}) {
    bool rejected=false;try {recorder.CaptureIntervalMs=invalid;}catch(ArgumentOutOfRangeException){rejected=true;}
    if(!rejected || recorder.CaptureIntervalMs!=500)throw new Exception("Invalid recorder cadence accepted");
   }
   recorder.Begin(world,state,profile,0,false);recorder.Complete(action,state);
   int original=recorder.Snapshot("").Frames.Length;
   if(original!=1 || recorder.ShouldCapture(199))throw new Exception("Recorder did not reserve the next capture deadline");
   // Null inputs would fail graph construction if the early gate were bypassed.
   recorder.Begin(null,null,null,199,false);recorder.Complete(null,null);
   if(recorder.Snapshot("").Skipped!=0 || recorder.Snapshot("").Frames.Length!=original)throw new Exception("Not-due callback copied or completed a graph");
   if(recorder.ShouldCapture(Double.NaN) || recorder.ShouldCapture(Double.PositiveInfinity) || recorder.ShouldCapture(-1))throw new Exception("Invalid times can schedule recording");
   recorder.Enabled=false;
   recorder.Begin(null,null,null,5000,false);recorder.Complete(null,null);recorder.Event("disabled");
   if(recorder.ShouldCapture(5000) || recorder.Snapshot("").Skipped!=0 || recorder.Snapshot("").Events.Length!=0 || recorder.Snapshot("").Frames.Length!=original)throw new Exception("Disabled recorder performed capture/event work or discarded its retained history");
   recorder.Enabled=true;recorder.Begin(world,state,profile,5000,false);recorder.Enabled=false;recorder.Enabled=true;recorder.Complete(action,state);
   if(recorder.Snapshot("").Frames.Length!=original)throw new Exception("Capture racing disable was committed after re-enable");
   recorder.Begin(world,state,profile,6000,false);recorder.CaptureIntervalMs=2000;recorder.Complete(action,state);
   if(recorder.Snapshot("").Frames.Length!=original || !recorder.ShouldCapture(6000))throw new Exception("Cadence change did not invalidate its in-flight capture");
   recorder.Begin(world,state,profile,6000,false);recorder.Complete(action,state);
   if(recorder.ShouldCapture(7999) || !recorder.ShouldCapture(8000))throw new Exception("Configured maximum cadence not applied");
   recorder.Begin(world,state,profile,40000,false);recorder.Complete(action,state);
   var retained=recorder.Snapshot("").Frames;
   if(retained.Length!=1 || retained[0].At!=40000)throw new Exception("Recorder retained frames outside its 30 second horizon");
   Console.WriteLine("PASS: recorder cadence, cost backoff, disabled fast gate, in-flight invalidation and 30 s expiry");
  }
  static void ConcurrentSettings(Table world,Table state,Table profile,Table action) {
   var recorder=new FlightRecorder();Exception error=null;
   var start=new ManualResetEvent(false);
   var worker=new Thread(delegate() {try {start.WaitOne();for(int i=0;i<1000;i++){recorder.Begin(world,state,profile,i*1000,false);recorder.Complete(action,state);}}catch(Exception e){error=e;}});
   worker.Start();start.Set();
   for(int i=0;i<600;i++) {recorder.Enabled=i%3!=0;recorder.CaptureIntervalMs=i%2==0?200:500;recorder.ShouldCapture(i*1000);var report=recorder.Snapshot("");if(report.Frames.Length>150)throw new Exception("Concurrent recorder snapshot escaped its frame bound");}
   if(!worker.Join(10000))throw new Exception("Recorder settings/snapshot deadlocked capture");start.Dispose();
   if(error!=null)throw new Exception("Concurrent recorder setting failed",error);
   Console.WriteLine("PASS: live cadence/enable changes and snapshots remain safe while the single capture worker runs");
  }
  static void CaptureCounts(Script script) {
   var world=new Table(script);var state=new Table(script);var profile=new Table(script);var action=new Table(script);
   // A minimal data graph isolates scheduling from real terrain-copy pressure.
   // Slow copies are allowed to reduce sampling further, never increase it.
   foreach(int interval in new[]{200,500,2000}) {
    var recorder=new FlightRecorder {CaptureIntervalMs=interval};int completions=0;
    for(int now=0;now<=10000;now+=20) {
     if(!recorder.ShouldCapture(now))continue;
     recorder.Begin(world,state,profile,now,false);recorder.Complete(action,state);completions++;
    }
    var report=recorder.Snapshot("");int upper=10000/interval+1;
    if(report.Frames.Length==0 || report.Frames.Length>upper || report.Frames.Length+report.Skipped!=completions)throw new Exception("Capture count violated the requested cadence");
    for(int i=1;i<report.Frames.Length;i++)if(report.Frames[i].At-report.Frames[i-1].At<interval)throw new Exception("Recorder copied twice before its next scheduled deadline");
    if(interval==2000 && report.Frames.Length!=upper)throw new Exception("Maximum recorder interval lost a due decision");
    Console.WriteLine("PASS: recorder "+interval+" ms cadence = "+report.Frames.Length+" captures per simulated 10 s (maximum "+upper+")");
   }
  }
  public static void Run(string root) {
   var script=new Script(CoreModules.Preset_HardSandbox|CoreModules.Coroutine);
   string library=Runner.LoadHuntLibrary(root);script.DoString(library);
   script.DoString(@"w={player={x=100,y=100,z=7,health=245,maxHealth=245,mana=800},targetId=0,tiles={},creatures={}}
for y=95,105 do for x=93,107 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,blocksSight=false,items={}} end end
p={loot={enabled=false},route={{x=107,y=105,z=7}}};s=Hunt.session();s.alias=s.queue;s.cycle=s");
   var w=script.Globals.Get("w");var s=script.Globals.Get("s");var p=script.Globals.Get("p");
   var graph=FlightGraph.Capture(w,s,p);var restored=graph.Restore(script);
   if(restored[1].Table.Get("alias").Table!=restored[1].Table.Get("queue").Table || restored[1].Table.Get("cycle").Table!=restored[1].Table)throw new Exception("Replay lost aliases");
   var recorder=new FlightRecorder();
   recorder.Begin(w.Table,s.Table,p.Table,0,false);
   var action=script.Call(script.Globals.Get("Hunt").Table.Get("next"),p,s,w,DynValue.NewNumber(0));recorder.Complete(action.Table,s.Table);
   // Terrain graph copies are derived from remembered terrain. They must not
   // inflate recording work, and replay must reconstruct them when absent.
   var compact=FlightGraph.Capture(w,s,p);var terrainGraph=s.Table.Get("terrainGraph").Table;
   if(terrainGraph==null)throw new Exception("Warm route did not build its terrain graph.");
   terrainGraph.Set("recorderTestOnly",DynValue.NewString(new string('x',100000)));
   terrainGraph.Set("recorderClosure",DynValue.NewCallback((context,args)=>DynValue.Nil));
   var withoutCopies=FlightGraph.Capture(w,s,p);
   if(withoutCopies.EstimatedBytes!=compact.EstimatedBytes)throw new Exception("Derived terrain graph was copied into recording.");
   terrainGraph.Set("recorderTestOnly",DynValue.Nil);terrainGraph.Set("recorderClosure",DynValue.Nil);
   var rebuilt=withoutCopies.Restore(script);
   if(!rebuilt[1].Table.Get("terrainGraph").IsNil())throw new Exception("Replay persisted a derived graph instead of rebuilding it.");
   var next=script.Globals.Get("Hunt").Table.Get("next");
   var expected=script.Call(next,p,s,w,DynValue.NewNumber(200));
   var actual=script.Call(next,rebuilt[2],rebuilt[1],rebuilt[0],DynValue.NewNumber(200));
   if(FlightRecorder.Decision(expected.Table,s.Table)!=FlightRecorder.Decision(actual.Table,rebuilt[1].Table))throw new Exception("Rebuilt terrain cache changed replay decisions.");
   Console.WriteLine("PASS: recorder omits derived terrain graphs and replay rebuilds identical route decisions");
   string folder=Path.Combine(Path.GetTempPath(),"flight-test-"+Guid.NewGuid().ToString("N"));
   try {string path=FlightRecorder.Save(folder,recorder.Snapshot(FlightRecorder.Hash(library)));string result=FlightRecorder.Replay(root,path);if(!result.Contains("Matched: 1; changed: 0"))throw new Exception(result);Console.WriteLine(result);}
   finally {if(Directory.Exists(folder))Directory.Delete(folder,true);}
   var samples=new System.Collections.Generic.List<double>();
   for(int i=1;i<=200;i++){var timer=Stopwatch.StartNew();recorder.Begin(w.Table,s.Table,p.Table,i*1000,false);recorder.Complete(action.Table,s.Table);samples.Add(timer.Elapsed.TotalMilliseconds);}
   var report=recorder.Snapshot("");if(report.Frames.Length>31 || report.Frames.Length==0)throw new Exception("Recorder bounds/capture failed");
   for(int i=0;i<2200;i++)recorder.Event("test");if(recorder.Snapshot("").Events.Length>2048)throw new Exception("Event bound failed");
   Scheduling(w.Table,s.Table,p.Table,action.Table);
   ConcurrentSettings(w.Table,s.Table,p.Table,action.Table);
   CaptureCounts(script);
   samples.Sort();Console.WriteLine("Recorder 165-tile fixture: median="+samples[100].ToString("F2")+" ms; p95="+samples[190].ToString("F2")+" ms; retained="+report.Frames.Length);
   var hooked=new FlightRecorder();
   new Runner(new DataOnlySink(),delegate(string text){},new CaveConfig(),null,library) {Recorder=hooked}.Run(@"local p={loot={enabled=false},route={{x=100,y=100,z=7}}};local s=Hunt.session();local w={player={x=100,y=100,z=7,health=245,maxHealth=245,mana=800},targetId=0,tiles={},creatures={}};__flightBefore(w,s,p,0,false);local a=Hunt.next(p,s,w,0);__flightAfter(a,s)",System.Threading.CancellationToken.None);
   if(hooked.Snapshot("").Frames.Length!=1)throw new Exception("Runtime recording callbacks failed");
   Console.WriteLine("All recorder tests passed; no game inputs.");
  }
 }
}
