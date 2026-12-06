using System;
using System.Threading;

namespace LuaActions
{
    public static class RuntimeProfilerTests
    {
        sealed class Clock
        {
            public double Value;
            public int Reads;
            public double Now() { Reads++; return Value; }
        }
        static void Check(bool value, string description)
        { if (!value) throw new Exception("Profiler: " + description); Console.WriteLine("PASS: profiler " + description); }
        static void Near(double actual, double expected, string description)
        { Check(Math.Abs(actual - expected) < 0.00001, description + " (" + actual + " ms)"); }
        static ProfilerCategorySnapshot Row(ProfilerSnapshot snapshot, string category)
        { foreach (var row in snapshot.Categories) if (row.Category == category) return row; throw new Exception("Missing profiler category " + category); }
        static ProfilerDetailSnapshot Detail(ProfilerSnapshot snapshot, string category, string detail)
        { foreach (var row in snapshot.Details) if (row.Category == category && row.Detail == detail) return row; throw new Exception("Missing profiler detail " + category + ": " + detail); }

        public static void Run()
        {
            var clock = new Clock();
            var profiler = new RuntimeProfiler(clock.Now);
            bool disabledScopes = true;
            for (int i = 0; i < 100; i++) disabledScopes &= profiler.Begin("Lua") == null;
            Check(disabledScopes, "disabled Begin returns no scope");
            Check(clock.Reads == 0, "disabled instrumentation never reads the clock");
            Check(!profiler.Snapshot().Enabled && clock.Reads == 0, "disabled snapshot preserves zero clock activity");
            profiler.Enabled = true;
            var lua = profiler.Begin("Lua"); clock.Value = 10;
            var read = profiler.Begin("Read"); clock.Value = 30; read.Dispose();
            clock.Value = 40; lua.Dispose();
            var snapshot = profiler.Snapshot();
            Near(Row(snapshot, "Lua").TotalMs, 20, "nested Lua time excludes child Read time");
            Near(Row(snapshot, "Read").TotalMs, 20, "nested Read time is counted once");
            Near(Row(snapshot, "Lua").AverageMs, 20, "completed-call average is exclusive");
            Check(Row(snapshot, "Lua").Count == 1 && Row(snapshot, "Read").Count == 1, "completed calls are counted independently");

            profiler.Reset(); clock.Value = 50; lua = profiler.Begin("Lua");
            clock.Value = 60; read = profiler.Begin("Read");
            clock.Value = 70; lua.Dispose(); clock.Value = 80; read.Dispose();
            snapshot = profiler.Snapshot();
            Near(Row(snapshot, "Lua").TotalMs, 10, "out-of-order parent disposal does not double count the child");
            Near(Row(snapshot, "Read").TotalMs, 20, "out-of-order child can complete without resurrecting its parent");

            profiler.Reset(); var stale = profiler.Begin("Loot"); clock.Value = 90; profiler.Reset();
            int readsBeforeStale = clock.Reads; stale.Dispose();
            Check(clock.Reads == readsBeforeStale, "reset invalidates in-flight scopes without another clock read");
            read = profiler.Begin("Read"); clock.Value = 110; read.Dispose();
            snapshot = profiler.Snapshot();
            Near(Row(snapshot, "Loot").TotalMs, 0, "reset discards old scope contributions");
            Near(Row(snapshot, "Read").TotalMs, 20, "new scopes after reset retain their own epoch");

            stale = profiler.Begin("Movement"); clock.Value = 120; profiler.Enabled = false;
            readsBeforeStale = clock.Reads; stale.Dispose();
            Check(clock.Reads == readsBeforeStale && profiler.Begin("Read") == null, "disabled stale scopes cannot resume collection");
            profiler.Enabled = true;
            snapshot = profiler.Snapshot();
            Near(Row(snapshot, "Movement").TotalMs, 0, "re-enabling starts a fresh measurement session");

            profiler.Reset(); var active = profiler.Begin("Healing"); clock.Value = 370;
            snapshot = profiler.Snapshot();
            Near(Row(snapshot, "Healing").TotalMs, 250, "active scopes appear before they finish");
            Check(Row(snapshot, "Healing").Count == 0 && Row(snapshot, "Healing").ActiveCount == 1, "active calls are distinct from completed statistics");
            clock.Value = 620; active.Dispose(); snapshot = profiler.Snapshot();
            Near(Row(snapshot, "Healing").TotalMs, 500, "snapshots do not double count active time on disposal");
            Near(Row(snapshot, "Healing").MaxMs, 500, "maximum call duration is exclusive elapsed time");

            profiler.Reset(); var loot = profiler.Begin("Loot"); clock.Value = 1370; loot.Dispose();
            snapshot = profiler.Snapshot();
            Check(snapshot.History.Length == 4, "250 ms bins include the current partial bucket");
            for (int i = 0; i < 3; i++) Near(snapshot.History[i].Milliseconds[4], 250, "long calls partition time across bucket " + i);
            clock.Value = 32370; snapshot = profiler.Snapshot();
            Check(snapshot.History.Length == 120 && snapshot.Categories.Length == 9, "history and category storage stay fixed and bounded");
            Near(Row(snapshot, "Loot").TotalMs, 0, "expired work leaves the rolling five-second totals");
            double oldTime = 0; foreach (var point in snapshot.History) oldTime += point.Milliseconds[4];
            Near(oldTime, 0, "expired ring slots cannot reappear as current history");

            var longClock = new Clock();
            var longProfiler = new RuntimeProfiler(longClock.Now); longProfiler.Enabled = true;
            var longCall = longProfiler.Begin("Read"); longClock.Value = 6250; longCall.Dispose();
            var longSnapshot = longProfiler.Snapshot();
            Check(longSnapshot.WindowMs <= 5000 && Row(longSnapshot, "Read").Count == 1, "long calls are counted by completion within the rolling window");
            Near(Row(longSnapshot, "Read").TotalMs, longSnapshot.WindowMs, "long-call totals include only exclusive time inside the rolling window");
            Near(Row(longSnapshot, "Read").AverageMs, 6250, "completed-call average retains the full exclusive duration across window boundaries");
            Near(Row(longSnapshot, "Read").MaxMs, 6250, "completed-call maximum retains the full exclusive duration across window boundaries");

            profiler.Reset();
            for (int i = 0; i < 50; i++) { var unknown = profiler.Begin("Unknown-" + i); clock.Value++; unknown.Dispose(); }
            snapshot = profiler.Snapshot();
            Check(snapshot.Categories.Length == 9 && Row(snapshot, "Other").Count == 50, "unknown category names cannot grow the category registry");
            Near(Row(snapshot, "Other").TotalMs, 50, "unknown category work is charged to Other");
            snapshot.History[0].Milliseconds[8] = -1000;
            Near(Row(profiler.Snapshot(), "Other").TotalMs, 50, "snapshot arrays are detached from the collector");

            profiler.Reset(); var scopes = new IDisposable[400];
            for (int i = 0; i < scopes.Length; i++) scopes[i] = profiler.Begin("Lua");
            Check(Row(profiler.Snapshot(), "Lua").ActiveCount == 256, "in-flight scope depth is capped");
            for (int i = scopes.Length - 1; i >= 0; i--) if (scopes[i] != null) scopes[i].Dispose();

            var broken = new RuntimeProfiler(delegate { throw new InvalidOperationException("test clock"); });
            broken.Enabled = true; using (broken.Begin("Read")) { }
            broken.Reset(); broken.Snapshot(); broken.Enabled = false;
            Check(true, "clock failures never escape into the instrumented action");
            NamedDetails();
            ConcurrentSnapshots();
            Console.WriteLine("Runtime profiler tests passed; no gameplay input.");
        }

        static void NamedDetails()
        {
            var clock = new Clock(); var profiler = new RuntimeProfiler(clock.Now);
            Check(profiler.Begin("Wait", "Hunt.wait: target alive") == null && profiler.BeginDetail("Read", "World.state") == null && clock.Reads == 0,
                "disabled named instrumentation does not read the clock");
            Check(profiler.Snapshot().Details.Length == 0, "disabled named instrumentation does not register labels");
            profiler.Enabled = true;
            var wait = profiler.Begin("Wait", "Hunt.wait: target alive"); clock.Value = 10;
            var read = profiler.BeginDetail("Read", "World.state"); clock.Value = 20;
            var snapshot = profiler.Snapshot();
            Check(snapshot.CurrentCategory == "Read" && snapshot.CurrentDetail == "World.state", "current detail identifies the deepest active scope");
            Check(Detail(snapshot, "Read", "World.state").ActiveCount == 1 && Detail(snapshot, "Read", "World.state").Count == 0,
                "active named work is visible before completion");
            clock.Value = 30; read.Dispose(); snapshot = profiler.Snapshot();
            Check(snapshot.CurrentCategory == "Wait" && snapshot.CurrentDetail == "Hunt.wait: target alive", "ending a named child restores the active parent's label");
            clock.Value = 40; wait.Dispose(); snapshot = profiler.Snapshot();
            Near(Detail(snapshot, "Wait", "Hunt.wait: target alive").TotalMs, 20, "wait reason excludes nested Read time");
            Near(Detail(snapshot, "Read", "World.state").TotalMs, 20, "named Read time is measured once");
            Near(Row(snapshot, "Wait").TotalMs + Row(snapshot, "Read").TotalMs, 40, "named detail timing does not inflate category totals");
            Check(snapshot.CurrentCategory == "" && snapshot.CurrentDetail == "", "completed work has no active detail label");
            Check(Detail(snapshot, "Wait", "Hunt.wait: target alive").Count == 1, "named calls have their own completion counts");
            Near(Detail(snapshot, "Wait", "Hunt.wait: target alive").AverageMs, 20, "named averages are exclusive call durations");

            profiler.Reset();
            var parent = profiler.Begin("Wait", "Window action settle"); clock.Value = 50;
            var child = profiler.Begin("Wait", "Corpse gesture guard"); clock.Value = 70;
            child.Dispose(); clock.Value = 80; parent.Dispose(); snapshot = profiler.Snapshot();
            Near(Row(snapshot, "Wait").TotalMs, 40, "nested named waits in the same category do not double count");
            Near(Detail(snapshot, "Wait", "Window action settle").TotalMs, 20, "outer wait reason excludes its inner wait");
            Near(Detail(snapshot, "Wait", "Corpse gesture guard").TotalMs, 20, "inner wait reason keeps its own exclusive time");

            profiler.Reset();
            var stale = profiler.Begin("Wait", "Old session reason"); clock.Value = 90; profiler.Reset(); stale.Dispose();
            Check(profiler.Snapshot().Details.Length == 0, "reset clears registered detail data and invalidates stale named scopes");
            using (profiler.Begin("Wait", "  test\nreason\0 \r ")) clock.Value = 100;
            using (profiler.Begin("Read", new String('x', 500))) clock.Value = 110;
            snapshot = profiler.Snapshot();
            Check(Detail(snapshot, "Wait", "test reason").Count == 1, "detail labels strip control characters and outer whitespace");
            foreach (var row in snapshot.Details) Check(row.Detail.Length <= 160, "detail label length is bounded");
            snapshot.Details[0].TotalMs = -1;
            Check(profiler.Snapshot().Details[0].TotalMs >= 0, "detail snapshots are detached from collector state");
            profiler.Enabled = false; double frozenAt = profiler.Snapshot().CapturedAtMs; clock.Value = 20000;
            Check(profiler.Snapshot().CapturedAtMs == frozenAt && profiler.Snapshot().Details.Length == 2,
                "disabled collection preserves the last named snapshot for export");

            profiler.Enabled = true;
            string[] categories = { "Lua", "Read", "Movement", "Targeting", "Loot", "Healing", "Wait", "Diagnostics", "Other" };
            for (int i = 0; i < 300; i++) using (profiler.Begin(categories[i % categories.Length], "unique detail " + i)) clock.Value++;
            snapshot = profiler.Snapshot();
            long count = 0; double total = 0; bool overflow = false;
            foreach (var row in snapshot.Details) { count += row.Count; total += row.TotalMs; overflow |= row.Detail == "Other details" && row.Count > 0; }
            Check(snapshot.Details.Length <= 64 && snapshot.Categories.Length == 9 && overflow, "unbounded detail names collapse into fixed category overflow rows");
            Check(count == 300, "detail overflow preserves every completed call count");
            Near(total, 300, "detail overflow preserves exclusive elapsed totals");
            clock.Value += 6000;
            Check(profiler.Snapshot().Details.Length == 0, "expired detail counters leave the rolling window");
        }

        static void ConcurrentSnapshots()
        {
            var profiler = new RuntimeProfiler(); profiler.Enabled = true;
            Exception failure = null;
            var workers = new Thread[4];
            for (int i = 0; i < workers.Length; i++)
            {
                workers[i] = new Thread(delegate()
                {
                    try { for (int j = 0; j < 300; j++) using (profiler.Begin("Lua", "Hunt.next")) using (profiler.Begin("Read", "World.state")) Thread.SpinWait(10); }
                    catch (Exception error) { Interlocked.CompareExchange(ref failure, error, null); }
                });
                workers[i].Start();
            }
            for (int sample = 0; sample < 80; sample++)
            {
                if (sample % 13 == 0) profiler.Reset();
                if (sample % 17 == 0) { profiler.Enabled = false; profiler.Enabled = true; }
                var snapshot = profiler.Snapshot();
                if (snapshot.Categories.Length != 9 || snapshot.History.Length > 120 || snapshot.Details.Length > 64) throw new Exception("Profiler snapshot storage changed under concurrency.");
                foreach (var row in snapshot.Categories) if (row.TotalMs < 0 || row.AverageMs < 0 || row.MaxMs < 0) throw new Exception("Profiler recorded negative time under concurrency.");
                Thread.Yield();
            }
            foreach (var worker in workers) if (!worker.Join(5000)) throw new Exception("Profiler concurrency fixture did not finish.");
            Check(failure == null, "workers, snapshots, resets and enable changes are safe concurrently");
        }
    }
}
