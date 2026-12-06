using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using MoonSharp.Interpreter;

namespace LuaActions
{
    // Owned by the hunt worker. Lua tables never cross threads; disk writes happen after inputs stop.
    public sealed class AdaptiveStore
    {
        public sealed class Entry
        {
            public int x,y,z,n,visits;
            public string context;
            public double loss,shots;
            [ScriptIgnore] public string Key { get { return x+":"+y+":"+z+"|"+context; } }
            [ScriptIgnore] public bool Valid { get { return x>=0 && x<=65534 && y>=0 && y<=65534 && z>=0 && z<=15 && n>=0 && n<=10000 && visits>=0 && visits<=10000 && context!=null && context.Length<=2048 && !Double.IsNaN(loss) && loss>=0 && loss<=200 && !Double.IsNaN(shots) && shots>=0 && shots<=1; } }
        }
        public sealed class Document { public int version=1; public List<Entry> entries=new List<Entry>(); }
        readonly string directory;
        readonly Action<string> log;
        readonly Dictionary<string,Table> bound=new Dictionary<string,Table>();
        public AdaptiveStore(string root,Action<string> log) { directory=Path.Combine(root,"adaptive-hunt");this.log=log; }
        string Filename(string context)
        {
            if(context==null || context.Length>32768) throw new ArgumentException("Learning context too long");
            using(var sha=SHA256.Create()) return Path.Combine(directory,BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(context))).Replace("-","").ToLowerInvariant()+".json");
        }
        static JavaScriptSerializer Serializer() { return new JavaScriptSerializer { MaxJsonLength=524288,RecursionLimit=12 }; }
        static void Set(Table t,string key,double n) { t.Set(key,DynValue.NewNumber(n)); }
        public Table Bind(Script script,string context)
        {
            string path=Filename(context);Table existing;
            if(bound.TryGetValue(path,out existing)) return existing;
            var result=new Table(script);
            try {
                if(File.Exists(path)) {
                    if(new FileInfo(path).Length>524288) throw new InvalidDataException("Learning file too large");
                    var doc=Serializer().Deserialize<Document>(File.ReadAllText(path));
                    if(doc==null || doc.version!=1 || doc.entries==null || doc.entries.Count>512) throw new InvalidDataException("Invalid learning document");
                    foreach(var e in doc.entries) {
                        if(e==null || !e.Valid) throw new InvalidDataException("Invalid learning entry");
                        var t=new Table(script);Set(t,"x",e.x);Set(t,"y",e.y);Set(t,"z",e.z);Set(t,"n",e.n);Set(t,"visits",e.visits);Set(t,"loss",e.loss);Set(t,"shots",e.shots);t.Set("context",DynValue.NewString(e.context));result.Set(e.Key,DynValue.NewTable(t));
                    }
                }
            } catch(Exception e) { result=new Table(script);log("Learning starts fresh: "+e.Message); }
            // At most a few live distance/profile variants per worker; never accept unlimited script contexts.
            if(bound.Count>=8) throw new InvalidOperationException("Too many learning contexts");
            bound[path]=result;return result;
        }
        static double N(Table t,string key) { var v=t.Get(key);if(v.Type!=DataType.Number || Double.IsInfinity(v.Number) || Double.IsNaN(v.Number)) throw new InvalidDataException("Invalid learning number");return v.Number; }
        static int I(Table t,string key) { double n=N(t,key);if(n!=Math.Floor(n) || n<Int32.MinValue || n>Int32.MaxValue) throw new InvalidDataException("Invalid learning integer");return (int)n; }
        public void Save()
        {
            foreach(var pair in bound) try {
                var doc=new Document();
                foreach(var v in pair.Value.Values) {
                    if(doc.entries.Count>=512 || v.Type!=DataType.Table) throw new InvalidDataException("Invalid learning entries");
                    var t=v.Table;var c=t.Get("context");
                    var e=new Entry {x=I(t,"x"),y=I(t,"y"),z=I(t,"z"),n=I(t,"n"),visits=I(t,"visits"),loss=N(t,"loss"),shots=N(t,"shots"),context=c.Type==DataType.String ? c.String : null};
                    if(!e.Valid) throw new InvalidDataException("Invalid learning entry");doc.entries.Add(e);
                }
                Directory.CreateDirectory(directory);
                string temp=pair.Key+".tmp";
                File.WriteAllText(temp,Serializer().Serialize(doc),new UTF8Encoding(false));
                if(File.Exists(pair.Key)) File.Replace(temp,pair.Key,null);else File.Move(temp,pair.Key);
                log("Learning saved: "+doc.entries.Count+" tile/encounter records.");
            } catch(Exception e) { log("Learning could not be saved: "+e.Message); }
            bound.Clear();
        }
        public static void Reset(string root)
        {
            string directory=Path.Combine(root,"adaptive-hunt");if(!Directory.Exists(directory)) return;
            foreach(string path in Directory.GetFiles(directory,"*.json")) if(Regex.IsMatch(Path.GetFileName(path),"^[a-f0-9]{64}\\.json$")) File.Delete(path);
        }

#if TESTS
public static void Test(string root)
        {
            string testRoot=Path.Combine(root,"adaptive-test-"+Guid.NewGuid().ToString("N"));
            string dir=Path.Combine(testRoot,"adaptive-hunt");
            Directory.CreateDirectory(dir);
            var messages=new List<string>();
            Action<string> log=delegate(string line) { messages.Add(line);if(line=="during" && Directory.GetFiles(dir,"*.json").Length!=0) throw new Exception("Learning saved during action loop"); };
            var store=new AdaptiveStore(testRoot,log);
            var runner=new Runner(new PreviewSink(),log,new CaveConfig(),null,null,null,null,null,null,null,store);
            runner.Run("local t=World.learning('../route');t.record={x=100,y=101,z=7,context='6/3/1/Test',n=8,visits=3,loss=1,shots=0.5};bot.log('during');bot.stop()",System.Threading.CancellationToken.None);
            var files=Directory.GetFiles(dir,"*.json");
            if(files.Length!=1 || Path.GetFileName(files[0]).Length!=69) throw new Exception("Learning storage path not scoped/hashed");
            bool stopped=false;
            try { runner.Run("local t=World.learning('../route');assert(t['100:101:7|6/3/1/Test'].n==8);t['100:101:7|6/3/1/Test'].n=9;error('expected stop')",System.Threading.CancellationToken.None); }
            catch(ScriptRuntimeException e) { stopped=e.Message.Contains("expected stop"); }
            if(!stopped) throw new Exception("Expected script stop missing");
            runner.Run("local t=World.learning('../route');assert(t['100:101:7|6/3/1/Test'].n==9)",System.Threading.CancellationToken.None);
            runner.Run("local t=World.learning('another route');assert(next(t)==nil)",System.Threading.CancellationToken.None);
            File.WriteAllText(files[0],"null");
            runner.Run("local t=World.learning('../route');assert(next(t)==nil)",System.Threading.CancellationToken.None);
            File.WriteAllText(files[0],"{\"version\":1,\"entries\":[{\"x\":-1}]}");
            runner.Run("local t=World.learning('../route');assert(next(t)==nil)",System.Threading.CancellationToken.None);
            if(!messages.Exists(delegate(string l) { return l.StartsWith("Learning starts fresh:"); })) throw new Exception("Invalid learning data was not reported");
            string sentinel=Path.Combine(dir,"keep.json");File.WriteAllText(sentinel,"unrelated");Reset(testRoot);
            if(Directory.GetFiles(dir).Length!=1 || !File.Exists(sentinel)) throw new Exception("Reset changed unrelated files");
            File.Delete(sentinel);Directory.Delete(dir);Directory.Delete(testRoot);
            Console.WriteLine("PASS: learning survives normal/error stops; route scopes, bounded validation, corrupt-file recovery, reset isolation, no disk writes in action loop");
        }
#endif

    }
    public sealed partial class Runner
    {
        public static string LoadHuntLibrary(string root) { return GroundHazards.LuaDefinitions()+File.ReadAllText(Path.Combine(root,"lib","TerrainSafety.lua"))+"\n"+File.ReadAllText(Path.Combine(root,"lib","AdaptiveHunt.lua"))+"\n"+File.ReadAllText(Path.Combine(root,"lib","FloorRecovery.lua"))+"\n"+File.ReadAllText(Path.Combine(root,"lib","SpellTargets.lua"))+"\n"+File.ReadAllText(Path.Combine(root,"lib","CorpseLifecycle.lua"))+"\n"+File.ReadAllText(Path.Combine(root,"lib","Hunt.lua"))+"\n"+File.ReadAllText(Path.Combine(root,"lib","GameplayLoot.lua")); }
    }
}
