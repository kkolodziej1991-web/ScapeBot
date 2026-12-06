using System;
using System.IO;
using System.Threading;
using System.Diagnostics;
using System.Collections.Generic;

namespace LuaActions
{
    public static class Tests
    {
        static int passed;
        static void Assert(bool condition, string name) { if (!condition) throw new Exception("FAIL: " + name); passed++; Console.WriteLine("PASS: " + name); }
        static void Reject(string source)
        {
            bool failed = false; var sink = new PreviewSink();
            try { new Runner(sink, delegate { }).Run(source, CancellationToken.None); } catch (Exception) { failed = true; }
            Assert(failed && sink.Keys == 0 && sink.Clicks == 0, "reject " + source);
        }
        static void Cancel(string source)
        {
            using (var cancel = new CancellationTokenSource())
            using (var entered = new ManualResetEvent(false))
            {
                bool stopped = false; Exception error = null;
                var thread = new Thread(delegate()
                {
                    try { new Runner(new PreviewSink(), delegate { entered.Set(); }).Run("bot.log('ready'); " + source, cancel.Token); }
                    catch (OperationCanceledException) { stopped = true; }
                    catch (Exception e) { error = e; }
                });
                thread.IsBackground = true; thread.Start();
                Assert(entered.WaitOne(3000), "script started"); Thread.Sleep(80);
                var watch = Stopwatch.StartNew(); cancel.Cancel();
                Assert(thread.Join(1500) && stopped && error == null, "cancellation: " + source);
                Console.WriteLine("Stop latency: " + watch.ElapsedMilliseconds + " ms");
            }
        }
        sealed class LostFocus : IActionSink
        {
            public int Keys;
            public void Check() { if (Keys > 0) throw new InvalidOperationException("focus lost"); }
            public void Key(string key, int hold, CancellationToken token) { Keys++; }
            public void Click(int x, int y, string button, CancellationToken token) { throw new Exception("unexpected click"); }
        }
        public static void Run(string root)
        {
            InstanceHotkeyTests.Run();
            int arms=0,nestedArms=0;
            var timerHandle=new ManualResetEvent(true);
            using(var precise=new ActionWaitScope(delegate {return timerHandle;},delegate {arms++;return true;})) {
                ActionWaitScope.Wait(5,CancellationToken.None);
                precise.SetActive(false);ActionWaitScope.Wait(1,CancellationToken.None);
                precise.SetActive(true);ActionWaitScope.Wait(5,CancellationToken.None);
                Assert(arms==2,"paused action timer uses ordinary waits; resume restores precise waits");
                var nestedHandle=new ManualResetEvent(true);
                try {using(var nested=new ActionWaitScope(delegate {return nestedHandle;},delegate {nestedArms++;return true;})) {
                    ActionWaitScope.Wait(5,CancellationToken.None);throw new OperationCanceledException();
                }} catch(OperationCanceledException) { }
                ActionWaitScope.Wait(5,CancellationToken.None);
                Assert(nestedArms==1 && arms==3 && nestedHandle.SafeWaitHandle.IsClosed,"failed nested action scope closes its handle and restores the owning scope");
                using(var cancelled=new CancellationTokenSource()) {
                    cancelled.Cancel();bool stopped=false;
                    try {ActionWaitScope.Wait(5,cancelled.Token);}catch(OperationCanceledException){stopped=true;}
                    Assert(stopped && arms==3,"already cancelled precise wait never arms the timer");
                }
                using(var fallback=new ActionWaitScope(delegate {return null;},delegate {throw new Exception("Unexpected timer arm");}))
                    ActionWaitScope.Wait(1,CancellationToken.None);
            }
            Assert(timerHandle.SafeWaitHandle.IsClosed,"action timer handle is released when the run ends");
            using(var precise=new ActionWaitScope())
            using(var stopTimer=new CancellationTokenSource()) {
                stopTimer.CancelAfter(20);bool cancelled=false;var duration=Stopwatch.StartNew();
                try {ActionWaitScope.Wait(1000,stopTimer.Token);}catch(OperationCanceledException){cancelled=true;}
                Assert(cancelled && duration.ElapsedMilliseconds<800,"cancellation interrupts a live timer wait promptly");
            }
            long elapsed=0;int checks=0;var sleeps=new List<int>();
            Runner.CooperativeWait(100,delegate{checks++;elapsed+=2;},delegate{return elapsed;},delegate(int ms,CancellationToken token){sleeps.Add(ms);elapsed+=((ms+15)/16)*16;},CancellationToken.None);
            Assert(elapsed==104 && sleeps.Count==3 && checks==4,"wait deadline counts check time and timer rounding (104 ms rather than 136 ms in fixture)");
            elapsed=0;sleeps.Clear();
            Runner.CooperativeWait(40,delegate{elapsed+=280;},delegate{return elapsed;},delegate(int ms,CancellationToken token){sleeps.Add(ms);elapsed+=ms;},CancellationToken.None);
            Assert(elapsed==280 && sleeps.Count==0,"healing that outlasts a planner wait does not add the wait again");
            elapsed=0;checks=0;sleeps.Clear();
            Runner.CooperativeWait(70,delegate{checks++;},delegate{return elapsed;},delegate(int ms,CancellationToken token){sleeps.Add(ms);elapsed+=ms;},CancellationToken.None);
            Assert(elapsed==70 && String.Join(",",sleeps)=="25,25,20" && checks==4,"deadline wait preserves requested duration and frequent healing checks");
            checks=0;
            Runner.CooperativeWait(0,delegate{checks++;},delegate{return 0;},delegate{throw new Exception("Unexpected sleep");},CancellationToken.None);
            Assert(checks==1,"zero wait still checks safety without sleeping");
            using(var stop=new CancellationTokenSource()) {
                bool cancelled=false;
                try{Runner.CooperativeWait(40,stop.Cancel,delegate{return 0;},delegate{throw new Exception("Unexpected sleep");},stop.Token);}catch(OperationCanceledException){cancelled=true;}
                Assert(cancelled,"cancellation during a wait check prevents the next sleep");
            }
            var sink = new PreviewSink();
            var log = new List<string>();
            new Runner(sink, log.Add).Run("local keys={'SPACE','COMMA','F1'}; for _,k in ipairs(keys) do bot.key(k) end; bot.click(12,34,'right'); bot.wait(1)", CancellationToken.None);
            Assert(sink.Keys == 3 && sink.Clicks == 1, "Lua loops, tables and action order/count");
            Assert(String.Join("|", log.ToArray()) == "Hotkey SPACE|Hotkey COMMA|Hotkey F1|Click right 12, 34", "action sequence and arguments");
            string demo = MainForm.EditorText(File.ReadAllText(Path.Combine(root, "scripts", "demo.lua")));
            Assert(demo.Contains("\r\nfor i") && !demo.Replace("\r\n", "").Contains("\n"), "editor preserves visible Lua line breaks");
            sink = new PreviewSink(); new Runner(sink, delegate { }).Run("bot.stop(); bot.key('SPACE')", CancellationToken.None);
            Assert(sink.Keys == 0, "bot.stop stops remaining actions");
            Reject("bot.key('F8')"); Reject("bot.key('SPACE',-1)"); Reject("bot.wait(0/0)");
            Reject("bot.click(-1,5)"); Reject("bot.click(1,2,'middle')"); Reject("bot.key({})");
            Reject("os.execute('echo no')"); Reject("io.open('test.txt','w')"); Reject("require('test')");
            bool syntax = false; try { Runner.Validate("for x = "); } catch { syntax = true; }
            Assert(syntax, "syntax errors reported");
            Cancel("while true do end"); Cancel("bot.wait(600000)");
            var lost = new LostFocus(); bool focus = false;
            try { new Runner(lost, delegate { }).Run("bot.key('SPACE'); bot.wait(1000); bot.key('COMMA')", CancellationToken.None); } catch (InvalidOperationException) { focus = true; }
            Assert(focus && lost.Keys == 1, "focus loss stops following actions");
            foreach (var file in Directory.GetFiles(Path.Combine(root, "scripts"), "*.lua")) Runner.Validate(File.ReadAllText(file));
            Assert(true, "bundled scripts compile");
            Console.WriteLine(passed + " tests passed. No native input was sent.");
        }
    }
}
