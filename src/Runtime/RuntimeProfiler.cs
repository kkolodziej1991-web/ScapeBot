using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

namespace LuaActions
{
    public sealed class ProfilerCategorySnapshot
    {
        public string Category;
        // Time is exclusive elapsed wall time within the rolling window.
        public double TotalMs, AverageMs, MaxMs, CallsPerSecond, MillisecondsPerSecond;
        // Duration statistics describe completed calls; active calls contribute
        // time immediately and are reported separately until they complete.
        public long Count;
        public int ActiveCount;
    }

    public sealed class ProfilerHistoryPoint
    {
        public double AtMs;
        // Fixed order: Lua, Read, Movement, Targeting, Loot, Healing, Wait,
        // Diagnostics, Other. Each sample is one 250 ms bucket (last partial).
        public double[] Milliseconds;
    }

    public sealed class ProfilerDetailSnapshot
    {
        // Same rolling-time/completed-call semantics as category rows. Details
        // classify category time; they do not add another layer of elapsed time.
        public string Category, Detail;
        public double TotalMs, AverageMs, MaxMs, CallsPerSecond, MillisecondsPerSecond;
        public long Count;
        public int ActiveCount;
    }

    public sealed class ProfilerSnapshot
    {
        public bool Enabled;
        public double CapturedAtMs, WindowMs;
        public ProfilerCategorySnapshot[] Categories;
        public ProfilerHistoryPoint[] History;
        public ProfilerDetailSnapshot[] Details = new ProfilerDetailSnapshot[0];
        public string CurrentCategory = "", CurrentDetail = "";
        // Complete decisions, not coroutine fragments. Bounded captures from
        // this measurement session, independent of the five-second ranking.
        public long PlanningDecisions;
        public PlanningSample[] RecentPlanning=new PlanningSample[0],SlowPlanning=new PlanningSample[0];
    }

    // Optional, bounded elapsed-time instrumentation. This does not measure
    // processor utilization, process CPU time, power consumption or watts.
    public sealed class RuntimeProfiler
    {
        const int BucketCount = 120, RecentBucketCount = 20, CategoryCount = 9;
        const int MaximumOpenScopes = 256, MaximumThreads = 64;
        const int MaximumDetails = 64, MaximumDetailLength = 160;
        const double BucketMs = 250;
        static readonly string[] Names = { "Lua", "Read", "Movement", "Targeting", "Loot", "Healing", "Wait", "Diagnostics", "Other" };
        readonly object gate = new object();
        readonly Func<double> clock;
        readonly Bucket[] buckets = new Bucket[BucketCount];
        readonly Dictionary<int, List<Scope>> threads = new Dictionary<int, List<Scope>>();
        readonly Dictionary<DetailKey, int> detailKeys = new Dictionary<DetailKey, int>();
        readonly List<DetailDefinition> detailDefinitions = new List<DetailDefinition>(MaximumDetails);
        List<Scope> spareStack;
        volatile bool enabled;
        long epoch, nextScope;
        int openScopes;
        double origin, lastClock, lastElapsed;
        long planningDecisions;
        readonly Queue<PlanningSample> recentPlanning=new Queue<PlanningSample>();
        readonly Queue<PlanningSample> slowPlanning=new Queue<PlanningSample>();
        internal PlanningProfileTrace BeginPlanning(string phase,int tiles,int creatures,int corpses,int pending,int checks,int terrain,Func<double> sampleClock=null){
            if(!enabled)return null;
            lock(gate){return !enabled?null:new PlanningProfileTrace(this,epoch,phase,tiles,creatures,corpses,pending,checks,terrain,sampleClock);}
        }
        internal void RecordPlanning(long measurementEpoch,PlanningSample sample){
            lock(gate){
                if(!enabled||measurementEpoch!=epoch)return;
                sample.Sequence=++planningDecisions;recentPlanning.Enqueue(sample);while(recentPlanning.Count>32)recentPlanning.Dequeue();
                if(sample.ElapsedMs>=50){slowPlanning.Enqueue(sample);while(slowPlanning.Count>32)slowPlanning.Dequeue();}
            }
        }

        struct DetailKey : IEquatable<DetailKey>
        {
            internal readonly int Category;
            internal readonly string Name;
            internal DetailKey(int category, string name) { Category = category; Name = name; }
            public bool Equals(DetailKey other) { return Category == other.Category && String.Equals(Name, other.Name, StringComparison.Ordinal); }
            public override bool Equals(object value) { return value is DetailKey && Equals((DetailKey)value); }
            public override int GetHashCode() { return Category * 397 ^ StringComparer.Ordinal.GetHashCode(Name); }
        }
        sealed class DetailDefinition
        {
            internal readonly int Category;
            internal readonly string Name;
            internal DetailDefinition(int category, string name) { Category = category; Name = name; }
        }

        sealed class Bucket
        {
            internal long Id = -1;
            internal readonly double[] Time = new double[CategoryCount];
            internal readonly double[] Completed = new double[CategoryCount];
            internal readonly double[] Maximum = new double[CategoryCount];
            internal readonly long[] Counts = new long[CategoryCount];
            internal double[] DetailTime, DetailCompleted, DetailMaximum;
            internal long[] DetailCounts;
            internal void EnsureDetails()
            {
                if (DetailTime != null) return;
                DetailTime = new double[MaximumDetails];
                DetailCompleted = new double[MaximumDetails];
                DetailMaximum = new double[MaximumDetails];
                DetailCounts = new long[MaximumDetails];
            }
            internal void Clear(long id)
            {
                Id = id;
                Array.Clear(Time, 0, CategoryCount);
                Array.Clear(Completed, 0, CategoryCount);
                Array.Clear(Maximum, 0, CategoryCount);
                Array.Clear(Counts, 0, CategoryCount);
                if (DetailTime != null)
                {
                    Array.Clear(DetailTime, 0, MaximumDetails);
                    Array.Clear(DetailCompleted, 0, MaximumDetails);
                    Array.Clear(DetailMaximum, 0, MaximumDetails);
                    Array.Clear(DetailCounts, 0, MaximumDetails);
                }
            }
        }

        sealed class Scope : IDisposable
        {
            RuntimeProfiler owner;
            internal readonly long Epoch, Sequence;
            internal readonly int Thread, Category, Detail;
            internal double ExclusiveMs;
            internal Scope(RuntimeProfiler owner, long epoch, int thread, int category, int detail, long sequence)
            { this.owner = owner; Epoch = epoch; Thread = thread; Category = category; Detail = detail; Sequence = sequence; }
            public void Dispose()
            {
                var profiler = Interlocked.Exchange(ref owner, null);
                if (profiler != null) profiler.End(this);
            }
        }

        public RuntimeProfiler() : this(delegate { return Stopwatch.GetTimestamp() * (1000.0 / Stopwatch.Frequency); }) { }
        internal RuntimeProfiler(Func<double> monotonicMilliseconds)
        {
            clock = monotonicMilliseconds ?? delegate { return 0; };
            for (int i = 0; i < buckets.Length; i++) buckets[i] = new Bucket();
        }

        public bool Enabled
        {
            get { return enabled; }
            set
            {
                try
                {
                    lock (gate)
                    {
                        if (enabled == value) return;
                        if (value)
                        {
                            ClearLocked();
                            origin = ReadClockLocked();
                            enabled = true;
                        }
                        else
                        {
                            FlushLocked(ElapsedLocked());
                            enabled = false;
                            InvalidateScopesLocked();
                        }
                    }
                }
                catch { enabled = false; }
            }
        }

        public IDisposable Begin(string category) { return Begin(category, null); }
        public IDisposable BeginDetail(string category, string detail) { return Begin(category, detail); }
        public IDisposable Begin(string category, string detail)
        {
            // The disabled hot path performs no allocation, timestamp read,
            // lock, thread lookup or category normalization.
            if (!enabled) return null;
            try
            {
                lock (gate)
                {
                    if (!enabled || openScopes >= MaximumOpenScopes) return null;
                    int thread = Thread.CurrentThread.ManagedThreadId;
                    List<Scope> stack;
                    if (!threads.TryGetValue(thread, out stack))
                    {
                        if (threads.Count >= MaximumThreads) return null;
                        stack = spareStack ?? new List<Scope>();
                        spareStack = null;
                        threads.Add(thread, stack);
                    }
                    FlushLocked(ElapsedLocked());
                    int categoryIndex = Category(category);
                    var scope = new Scope(this, epoch, thread, categoryIndex, DetailLocked(categoryIndex, detail), ++nextScope);
                    stack.Add(scope);
                    openScopes++;
                    return scope;
                }
            }
            catch { return null; }
        }

        static int Category(string category)
        {
            if (category != null && category.Length <= 32)
                for (int i = 0; i < Names.Length; i++)
                    if (String.Equals(category, Names[i], StringComparison.OrdinalIgnoreCase)) return i;
            return CategoryCount - 1;
        }

        int DetailLocked(int category, string detail)
        {
            if (String.IsNullOrEmpty(detail)) return -1;
            string name = detail.Length > MaximumDetailLength ? detail.Substring(0, MaximumDetailLength) : detail;
            name = name.Trim();
            for (int i = 0; i < name.Length; i++)
            {
                if (!Char.IsControl(name[i])) continue;
                var clean = name.ToCharArray();
                for (int j = i; j < clean.Length; j++) if (Char.IsControl(clean[j])) clean[j] = ' ';
                name = new String(clean).Trim();
                break;
            }
            if (name.Length == 0) return -1;
            if (String.Equals(name, "Other details", StringComparison.Ordinal)) return category;
            var key = new DetailKey(category, name);
            int index;
            if (detailKeys.TryGetValue(key, out index)) return index;
            // The first nine slots are fixed per-category overflow rows. The
            // remaining 55 labels are session-bounded; no arbitrary key growth.
            if (detailDefinitions.Count >= MaximumDetails) return category;
            index = detailDefinitions.Count;
            detailDefinitions.Add(new DetailDefinition(category, name));
            detailKeys.Add(key, index);
            return index;
        }

        double ReadClockLocked()
        {
            double value;
            try { value = clock(); }
            catch { return lastClock; }
            if (Double.IsNaN(value) || Double.IsInfinity(value) || value < lastClock) return lastClock;
            lastClock = value;
            return value;
        }
        double ElapsedLocked() { return Math.Max(lastElapsed, ReadClockLocked() - origin); }

        void InvalidateScopesLocked()
        {
            epoch = epoch == Int64.MaxValue ? 1 : epoch + 1;
            foreach (var stack in threads.Values)
            {
                stack.Clear();
                if (spareStack == null) spareStack = stack;
            }
            threads.Clear();
            openScopes = 0;
        }
        void ClearLocked()
        {
            InvalidateScopesLocked();
            planningDecisions=0;recentPlanning.Clear();slowPlanning.Clear();
            foreach (var bucket in buckets) bucket.Clear(-1);
            detailKeys.Clear(); detailDefinitions.Clear();
            for (int i = 0; i < CategoryCount; i++) detailDefinitions.Add(new DetailDefinition(i, "Other details"));
            nextScope = 0;
            lastElapsed = 0;
        }

        public void Reset()
        {
            try
            {
                lock (gate)
                {
                    ClearLocked();
                    origin = enabled ? ReadClockLocked() : lastClock;
                }
            }
            catch { }
        }
        public void Clear() { Reset(); }

        Bucket GetBucketLocked(long id)
        {
            var bucket = buckets[(int)(id % BucketCount)];
            if (bucket.Id != id) bucket.Clear(id);
            return bucket;
        }

        void AddTimeLocked(int category, int detail, double from, double to)
        {
            // A snapshot or a very long call can arrive after many minutes.
            // Work remains bounded to the history retained in the fixed ring.
            long lastId = (long)Math.Floor(to / BucketMs);
            from = Math.Max(from, Math.Max(0, (lastId - BucketCount + 1) * BucketMs));
            while (from < to)
            {
                long id = (long)Math.Floor(from / BucketMs);
                double end = Math.Min(to, (id + 1) * BucketMs);
                if (end <= from) break;
                var bucket = GetBucketLocked(id);
                bucket.Time[category] += end - from;
                if (detail >= 0) { bucket.EnsureDetails(); bucket.DetailTime[detail] += end - from; }
                from = end;
            }
        }

        void FlushLocked(double now)
        {
            if (now <= lastElapsed) return;
            foreach (var pair in threads)
            {
                var stack = pair.Value;
                if (stack.Count == 0) continue;
                var top = stack[stack.Count - 1];
                top.ExclusiveMs += now - lastElapsed;
                AddTimeLocked(top.Category, top.Detail, lastElapsed, now);
            }
            lastElapsed = now;
        }

        void End(Scope scope)
        {
            try
            {
                lock (gate)
                {
                    if (!enabled || scope.Epoch != epoch) return;
                    List<Scope> stack;
                    if (!threads.TryGetValue(scope.Thread, out stack)) return;
                    int index = stack.IndexOf(scope);
                    if (index < 0) return;
                    double now = ElapsedLocked();
                    FlushLocked(now);
                    // Out-of-order/cross-thread disposal must not resurrect a
                    // disposed parent or charge overlapping time twice.
                    stack.RemoveAt(index);
                    if (stack.Count == 0)
                    {
                        threads.Remove(scope.Thread);
                        // Most sessions use one input worker. Reuse its empty
                        // stack rather than allocate a list for every action.
                        if (spareStack == null) spareStack = stack;
                    }
                    openScopes--;
                    var bucket = GetBucketLocked((long)Math.Floor(now / BucketMs));
                    bucket.Counts[scope.Category]++;
                    bucket.Completed[scope.Category] += scope.ExclusiveMs;
                    bucket.Maximum[scope.Category] = Math.Max(bucket.Maximum[scope.Category], scope.ExclusiveMs);
                    if (scope.Detail >= 0)
                    {
                        bucket.EnsureDetails();
                        bucket.DetailCounts[scope.Detail]++;
                        bucket.DetailCompleted[scope.Detail] += scope.ExclusiveMs;
                        bucket.DetailMaximum[scope.Detail] = Math.Max(bucket.DetailMaximum[scope.Detail], scope.ExclusiveMs);
                    }
                }
            }
            catch { }
        }

        public ProfilerSnapshot Snapshot()
        {
            try
            {
                lock (gate)
                {
                    double now = enabled ? ElapsedLocked() : lastElapsed;
                    if (enabled) FlushLocked(now);
                    long current = (long)Math.Floor(now / BucketMs);
                    long first = Math.Max(0, current - BucketCount + 1);
                    long recent = Math.Max(0, current - RecentBucketCount + 1);
                    var result = new ProfilerSnapshot
                    {
                        Enabled = enabled, CapturedAtMs = now, WindowMs = Math.Max(0, now - recent * BucketMs),
                        Categories = new ProfilerCategorySnapshot[CategoryCount],
                        History = new ProfilerHistoryPoint[(int)(current - first + 1)]
                    };
                    result.PlanningDecisions=planningDecisions;
                    result.RecentPlanning=Array.ConvertAll(recentPlanning.ToArray(),p=>p.Copy());
                    result.SlowPlanning=Array.ConvertAll(slowPlanning.ToArray(),p=>p.Copy());
                    var completed = new double[CategoryCount];
                    var detailRows = new ProfilerDetailSnapshot[detailDefinitions.Count];
                    var detailCompleted = new double[detailDefinitions.Count];
                    for (int i = 0; i < detailRows.Length; i++) detailRows[i] = new ProfilerDetailSnapshot { Category = Names[detailDefinitions[i].Category], Detail = detailDefinitions[i].Name };
                    for (int i = 0; i < CategoryCount; i++) result.Categories[i] = new ProfilerCategorySnapshot { Category = Names[i] };
                    for (long id = first; id <= current; id++)
                    {
                        var point = new ProfilerHistoryPoint { AtMs = id * BucketMs, Milliseconds = new double[CategoryCount] };
                        result.History[(int)(id - first)] = point;
                        var bucket = buckets[(int)(id % BucketCount)];
                        if (bucket.Id != id) continue;
                        Array.Copy(bucket.Time, point.Milliseconds, CategoryCount);
                        if (id < recent) continue;
                        for (int i = 0; i < CategoryCount; i++)
                        {
                            var row = result.Categories[i];
                            row.TotalMs += bucket.Time[i];
                            row.Count += bucket.Counts[i];
                            completed[i] += bucket.Completed[i];
                            row.MaxMs = Math.Max(row.MaxMs, bucket.Maximum[i]);
                        }
                        if (bucket.DetailTime != null)
                            for (int i = 0; i < detailRows.Length; i++)
                            {
                                var row = detailRows[i];
                                row.TotalMs += bucket.DetailTime[i];
                                row.Count += bucket.DetailCounts[i];
                                detailCompleted[i] += bucket.DetailCompleted[i];
                                row.MaxMs = Math.Max(row.MaxMs, bucket.DetailMaximum[i]);
                            }
                    }
                    Scope currentScope = null;
                    foreach (var stack in threads.Values)
                    {
                        foreach (var scope in stack)
                        {
                            result.Categories[scope.Category].ActiveCount++;
                            if (scope.Detail >= 0) detailRows[scope.Detail].ActiveCount++;
                        }
                        if (stack.Count > 0)
                        {
                            var top = stack[stack.Count - 1];
                            if (currentScope == null || top.Sequence > currentScope.Sequence) currentScope = top;
                        }
                    }
                    if (currentScope != null)
                    {
                        result.CurrentCategory = Names[currentScope.Category];
                        result.CurrentDetail = currentScope.Detail < 0 ? "" : detailDefinitions[currentScope.Detail].Name;
                    }
                    for (int i = 0; i < CategoryCount; i++)
                    {
                        var row = result.Categories[i];
                        row.AverageMs = row.Count == 0 ? 0 : completed[i] / row.Count;
                        row.CallsPerSecond = result.WindowMs <= 0 ? 0 : row.Count * 1000.0 / result.WindowMs;
                        row.MillisecondsPerSecond = result.WindowMs <= 0 ? 0 : row.TotalMs * 1000.0 / result.WindowMs;
                    }
                    var details = new List<ProfilerDetailSnapshot>();
                    for (int i = 0; i < detailRows.Length; i++)
                    {
                        var row = detailRows[i];
                        if (row.TotalMs <= 0 && row.Count == 0 && row.ActiveCount == 0) continue;
                        row.AverageMs = row.Count == 0 ? 0 : detailCompleted[i] / row.Count;
                        row.CallsPerSecond = result.WindowMs <= 0 ? 0 : row.Count * 1000.0 / result.WindowMs;
                        row.MillisecondsPerSecond = result.WindowMs <= 0 ? 0 : row.TotalMs * 1000.0 / result.WindowMs;
                        details.Add(row);
                    }
                    result.Details = details.ToArray();
                    return result;
                }
            }
            catch
            {
                // Instrumentation must never throw through a hunt action.
                return new ProfilerSnapshot { Enabled = false, Categories = new ProfilerCategorySnapshot[0], History = new ProfilerHistoryPoint[0] };
            }
        }
    }
}
