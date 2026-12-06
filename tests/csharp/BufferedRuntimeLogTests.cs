using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace LuaActions {
    public static class BufferedRuntimeLogTests {
        static void Check(bool condition,string message) {if(!condition)throw new Exception("Buffered runtime log: "+message);Console.WriteLine("PASS: buffered runtime log "+message);}
        static string TemporaryDirectory() {
            string path=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"LuaActions-log-tests-"+Guid.NewGuid().ToString("N")));
            Directory.CreateDirectory(path);return path;
        }
        static void RemoveFixture(string root) {
            // Fixtures contain only these flat files; never recursively delete.
            foreach(var file in Directory.GetFiles(root))File.Delete(file);
            Directory.Delete(root);
        }
        static string ReadWhileWriting(string path) {
            using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
            using(var reader=new StreamReader(stream))return reader.ReadToEnd();
        }
        static void OrderingAndClose() {
            string root=TemporaryDirectory();
            try {
                string path=Path.Combine(root,BufferedRuntimeLog.LogFileName);
                File.WriteAllText(path,"existing\n");
                using(var log=new BufferedRuntimeLog(root,null,4096,1024*1024,25,null)) {
                    log.Append("first\n");log.Append("second\n");log.Append("third\n",true);
                    Check(log.Flush(5000),"explicit flush persists every queued batch in order");
                    Check(ReadWhileWriting(path)=="existing\nfirst\nsecond\nthird\n","append preserves the existing log and all normal lines");
                    log.Append("shutdown\n");
                }
                Check(File.ReadAllText(path).EndsWith("shutdown\n"),"dispose flushes queued shutdown output");
                using(var exclusive=new FileStream(path,FileMode.Open,FileAccess.ReadWrite,FileShare.None))Check(exclusive.Length>0,"dispose closes the persistent writer handle");
            } finally {RemoveFixture(root);}
        }
        static void NonblockingAndOverflow() {
            string root=TemporaryDirectory();var entered=new ManualResetEvent(false);var release=new ManualResetEvent(false);
            int caller=Thread.CurrentThread.ManagedThreadId,worker=caller;
            try {
                using(var log=new BufferedRuntimeLog(root,null,128,1024*1024,0,delegate {worker=Thread.CurrentThread.ManagedThreadId;entered.Set();release.WaitOne(5000);})) {
                    log.Append("first\n",true);
                    Check(entered.WaitOne(5000) && worker!=caller,"disk work runs on one background worker rather than the app caller");
                    for(int i=0;i<200;i++)log.Append("line "+i+" xxxxxxxxxxxxxxxxxxxx\n");
                    log.Append(new string('z',512));
                    log.Append("last\n");
                    Check(log.PendingCharacters<=128 && !File.Exists(Path.Combine(root,BufferedRuntimeLog.LogFileName)),"a blocked disk writer cannot block append or exceed the pending-text limit");
                    var elapsed=Stopwatch.StartNew();
                    Check(!log.Flush(20) && elapsed.ElapsedMilliseconds<1000,"flush has a bounded timeout while disk work is blocked");
                    release.Set();Check(log.Flush(5000),"writer recovers after a temporarily blocked write");
                }
                string text=File.ReadAllText(Path.Combine(root,BufferedRuntimeLog.LogFileName));
                Check(text.StartsWith("first\n") && text.EndsWith("last\n") && text.Contains("queue overflow: dropped "),"overflow keeps recent output and emits a counted loss notice");
                Check(text.IndexOf("queue overflow:")==text.LastIndexOf("queue overflow:"),"one accumulated overflow reports once rather than flooding the log");
            } finally {release.Set();entered.Dispose();release.Dispose();RemoveFixture(root);}
        }
        static void Rotation() {
            string root=TemporaryDirectory();
            try {
                string path=Path.Combine(root,BufferedRuntimeLog.LogFileName),backup=Path.Combine(root,BufferedRuntimeLog.BackupFileName);
                File.WriteAllText(path,"existing-history\n");
                using(var log=new BufferedRuntimeLog(root,null,4096,48,0,null)) {
                    log.Append("first-generation\n",true);Check(log.Flush(5000),"first bounded generation flushes");
                    log.Append("second-generation\n",true);Check(log.Flush(5000),"size limit rotates before appending the next generation");
                    Check(File.ReadAllText(backup)=="existing-history\nfirst-generation\n" && ReadWhileWriting(path)=="second-generation\n","rotation preserves existing and newly written lines across one backup and the active file");
                    log.Append("third-generation-is-long\n",true);Check(log.Flush(5000),"active file can continue until its next size boundary");
                    log.Append("fourth-generation\n",true);Check(log.Flush(5000),"a later rotation replaces only the previous backup");
                }
                Check(Directory.GetFiles(root).Length==2 && new FileInfo(path).Length<=48 && new FileInfo(backup).Length<=48,"rotation keeps only two bounded files without recursive filesystem operations");
            } finally {RemoveFixture(root);}
        }
        static void BoundedShutdown() {
            string root=TemporaryDirectory();var entered=new ManualResetEvent(false);var release=new ManualResetEvent(false);
            BufferedRuntimeLog log=null;
            try {
                log=new BufferedRuntimeLog(root,null,4096,1024*1024,0,delegate {entered.Set();release.WaitOne(5000);});
                log.Append("blocked shutdown\n",true);Check(entered.WaitOne(5000),"shutdown fixture blocks only its background writer");
                var elapsed=Stopwatch.StartNew();log.Dispose();
                Check(elapsed.ElapsedMilliseconds<1200,"dispose returns within its shutdown budget even when disk work is hung");
                release.Set();var settlement=Stopwatch.StartNew();
                while(!log.WriterExited && settlement.ElapsedMilliseconds<5000)Thread.Sleep(5);
                Check(log.WriterExited && File.ReadAllText(Path.Combine(root,BufferedRuntimeLog.LogFileName))=="blocked shutdown\n","released writer finishes its accepted batch and closes normally after bounded disposal");
                log.Append("after close\n");
                Check(File.ReadAllText(Path.Combine(root,BufferedRuntimeLog.LogFileName))=="blocked shutdown\n","append after disposal is a harmless no-op");
                using(var unopened=new BufferedRuntimeLog(root,null)) { }
                Check(Directory.GetFiles(root).Length==1,"unused logger construction and disposal do not touch the existing log");
            } finally {release.Set();if(log!=null)log.Dispose();entered.Dispose();release.Dispose();RemoveFixture(root);}
        }
        static void FailureDoesNotRetry() {
            string root=TemporaryDirectory();int errors=0,writes=0;
            try {
                string blocked=Path.Combine(root,"not-a-directory");File.WriteAllText(blocked,"fixture");
                using(var log=new BufferedRuntimeLog(blocked,delegate {Interlocked.Increment(ref errors);throw new Exception("UI callback failure");},128,1024,0,delegate {Interlocked.Increment(ref writes);})) {
                    log.Append("cannot save\n",true);
                    Check(!log.Flush(5000),"file-open failure is reported as an unsuccessful flush without throwing into a session");
                    for(int i=0;i<100;i++)log.Append("later\n",true);
                }
                Check(errors==1 && writes==1,"disk failure disables retries and safely contains a throwing error callback");
            } finally {RemoveFixture(root);}
        }
        public static void Run() {OrderingAndClose();NonblockingAndOverflow();Rotation();BoundedShutdown();FailureDoesNotRetry();}
    }
}
