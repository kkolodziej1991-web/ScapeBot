using System;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace LuaActions {
    public sealed class RuntimeProfileReport {
        public string Version="0.38.0",SavedUtc,CapturedUtc,Session,Status;
        public ProfilerSnapshot Snapshot;
    }
    public static class RuntimeProfileStore {
        static readonly object gate=new object();
        internal static string ReportPath(string root){return Path.Combine(root,"diagnostics","runtime-profile-latest.json");}
        internal static bool HasData(ProfilerSnapshot snapshot){
            if(snapshot==null||snapshot.Categories==null)return false;
            foreach(var row in snapshot.Categories)if(row!=null&&(row.TotalMs>0||row.Count>0||row.ActiveCount>0))return true;
            return false;
        }
        internal static string Save(string root,RuntimeProfileReport report){
            if(report==null||!HasData(report.Snapshot))throw new InvalidOperationException("No runtime measurements available to save.");
            lock(gate){
                string path=ReportPath(root),temporary=path+".tmp";Directory.CreateDirectory(Path.GetDirectoryName(path));
                report.SavedUtc=DateTime.UtcNow.ToString("o");
                string json=new JavaScriptSerializer {MaxJsonLength=2*1024*1024}.Serialize(report);
                try {
                    File.WriteAllText(temporary,json,new UTF8Encoding(false));
                    if(File.Exists(path))File.Replace(temporary,path,null);else File.Move(temporary,path);
                }finally{if(File.Exists(temporary))File.Delete(temporary);}
                return path;
            }
        }
        internal static RuntimeProfileReport Load(string root){
            string path=ReportPath(root);if(!File.Exists(path))return null;
            if(new FileInfo(path).Length>2*1024*1024)throw new InvalidDataException("Runtime profile is too large.");
            var report=new JavaScriptSerializer {MaxJsonLength=2*1024*1024}.Deserialize<RuntimeProfileReport>(File.ReadAllText(path,Encoding.UTF8));
            if(report==null||!HasData(report.Snapshot)||report.Snapshot.Categories.Length>9||report.Snapshot.History==null||report.Snapshot.History.Length>120||report.Snapshot.Details!=null&&report.Snapshot.Details.Length>64)throw new InvalidDataException("Runtime profile has invalid or missing measurements.");
            foreach(var samples in new[]{report.Snapshot.RecentPlanning,report.Snapshot.SlowPlanning})if(samples!=null){
                if(samples.Length>32)throw new InvalidDataException("Too many planning samples.");
                foreach(var sample in samples)if(sample==null||sample.Phases==null||sample.Phases.Length>41)throw new InvalidDataException("Invalid planning phases.");
            }
            return report;
        }

#if TESTS
public static void Test(string root){
            string testRoot=Path.Combine(Path.GetTempPath(),"LuaProfileStore-"+Guid.NewGuid().ToString("N"));
            var collector=new RuntimeProfiler();collector.Enabled=true;using(collector.Begin("Read","world"))System.Threading.Thread.SpinWait(100);
            var report=new RuntimeProfileReport {Session="fixture",Status="stopped",Snapshot=collector.Snapshot()};
            Save(testRoot,report);var restored=Load(testRoot);
            if(restored.Session!="fixture"||restored.Snapshot.Details.Length==0||restored.Snapshot.Details[0].Detail!="world")throw new Exception("Saved runtime profile did not retain named measurements.");
            report.Status="updated";Save(testRoot,report);if(Load(testRoot).Status!="updated")throw new Exception("Atomic runtime profile replacement failed.");
            if(File.Exists(ReportPath(testRoot)+".tmp"))throw new Exception("Runtime profile left an incomplete temporary file.");
            bool rejected=false;try{Save(testRoot,new RuntimeProfileReport {Snapshot=new RuntimeProfiler().Snapshot()});}catch(InvalidOperationException){rejected=true;}
            if(!rejected||Load(testRoot).Status!="updated")throw new Exception("An empty profile overwrote the last meaningful capture.");
            Console.WriteLine("PASS: runtime profile stores/reloads named data atomically and retains the last meaningful capture; no game input");
        }
#endif

    }
}
