using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace LuaActions {
    public sealed class PlanningPhaseSnapshot {
        public string Phase;
        // Elapsed time, including scheduler interruptions; not CPU time.
        public double ElapsedMs;
    }
    public sealed class PlanningSample {
        public long Sequence;
        public double ElapsedMs;
        // Same-thread CPU time is optional (-1 if unavailable). Collection
        // counts are process-wide correlations, not measured GC pause time.
        public double ThreadCpuMs=-1,OutsideLuaMs;
        public int BudgetYields,Gen0Collections,Gen1Collections,Gen2Collections;
        public string Action,Reason;
        public int Tiles,Creatures,QueuedCorpses,PendingCorpses,PendingChecks,RememberedTiles;
        public int PathCalls,ReachabilityCalls,ReachabilityBuilds,SightChecks,SightTraces,LootApproachCalls;
        public int CorpseHistoryEntries=-1,CompletedCorpses;
        public PlanningPhaseSnapshot[] Phases=new PlanningPhaseSnapshot[0];
        internal PlanningSample Copy(){
            var copy=(PlanningSample)MemberwiseClone();
            copy.Phases=Array.ConvertAll(Phases,p=>new PlanningPhaseSnapshot {Phase=p.Phase,ElapsedMs=p.ElapsedMs});return copy;
        }
    }
    // One complete Hunt.next invocation, spanning all MoonSharp budget yields.
    // This is separate from the profiler's exclusive execution-scope counters.
    internal sealed class PlanningProfileTrace {
        readonly RuntimeProfiler profiler;readonly long epoch;readonly Func<double> clock;
        readonly PlanningSample sample;readonly Dictionary<string,double> phases=new Dictionary<string,double>();
        readonly double started;double phaseStarted;string phase;bool completed;
        readonly double cpuStarted;readonly int gc0,gc1,gc2;
        double outsideStarted=-1,outsideMs;int budgetYields;
        [DllImport("kernel32.dll")]static extern IntPtr GetCurrentThread();
        [DllImport("kernel32.dll")]static extern bool GetThreadTimes(IntPtr thread,out long created,out long exited,out long kernel,out long user);
        static double CpuMilliseconds(){long created,exited,kernel,user;return GetThreadTimes(GetCurrentThread(),out created,out exited,out kernel,out user)?(kernel+user)/10000.0:-1;}
        public PlanningProfileTrace(RuntimeProfiler profiler,long epoch,string phase,int tiles,int creatures,int corpses,int pending,int checks,int terrain,Func<double> clock=null){
            this.profiler=profiler;this.epoch=epoch;this.clock=clock??delegate{return Stopwatch.GetTimestamp()*(1000.0/Stopwatch.Frequency);};
            sample=new PlanningSample {Tiles=tiles,Creatures=creatures,QueuedCorpses=corpses,PendingCorpses=pending,PendingChecks=checks,RememberedTiles=terrain};
            started=phaseStarted=this.clock();this.phase=phase;
            cpuStarted=CpuMilliseconds();gc0=GC.CollectionCount(0);gc1=GC.CollectionCount(1);gc2=GC.CollectionCount(2);
        }
        void Flush(double now){
            string key=phase??"Hunt.next / other";
            if(!phases.ContainsKey(key)&&phases.Count>=40)key="Hunt.next / other";
            double elapsed;phases.TryGetValue(key,out elapsed);phases[key]=elapsed+Math.Max(0,now-phaseStarted);phaseStarted=now;
        }
        public void ChangePhase(string next){if(completed)return;Flush(clock());phase=next;}
        public void Suspend(){if(!completed&&outsideStarted<0)outsideStarted=clock();}
        public void Resume(){if(!completed&&outsideStarted>=0){outsideMs+=Math.Max(0,clock()-outsideStarted);outsideStarted=-1;}}
        public void BudgetYield(){if(!completed)budgetYields++;}
        public void HistoryWork(int entries,int completedCorpses){sample.CorpseHistoryEntries=entries;sample.CompletedCorpses=completedCorpses;}
        public void Complete(string action,string reason,int paths,int reachable,int builds,int shots,int traces,int approaches){
            if(completed)return;completed=true;double now=clock();Flush(now);
            sample.ElapsedMs=Math.Max(0,now-started);sample.Action=action;sample.Reason=reason==null?"":reason.Length>160?reason.Substring(0,160):reason;
            double cpu=CpuMilliseconds();sample.ThreadCpuMs=cpuStarted<0||cpu<0?-1:Math.Max(0,cpu-cpuStarted);
            sample.OutsideLuaMs=outsideMs+(outsideStarted>=0?Math.Max(0,now-outsideStarted):0);sample.BudgetYields=budgetYields;
            sample.Gen0Collections=GC.CollectionCount(0)-gc0;sample.Gen1Collections=GC.CollectionCount(1)-gc1;sample.Gen2Collections=GC.CollectionCount(2)-gc2;
            sample.PathCalls=paths;sample.ReachabilityCalls=reachable;sample.ReachabilityBuilds=builds;sample.SightChecks=shots;sample.SightTraces=traces;sample.LootApproachCalls=approaches;
            var rows=new List<PlanningPhaseSnapshot>();foreach(var pair in phases)rows.Add(new PlanningPhaseSnapshot {Phase=pair.Key,ElapsedMs=pair.Value});sample.Phases=rows.ToArray();
            profiler.RecordPlanning(epoch,sample);
        }
    }
}
