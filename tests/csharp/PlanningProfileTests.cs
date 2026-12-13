using System;
using System.IO;
using System.Threading;

namespace LuaActions {
    internal static class PlanningProfileTests {
        static void Check(bool ok,string message){if(!ok)throw new Exception(message);Console.WriteLine("PASS: planning profile "+message);}
        public static void Run(){
            double now=0;int reads=0;Func<double> clock=delegate{reads++;return now;};var profiler=new RuntimeProfiler();
            Check(profiler.BeginPlanning("terrain",100,2,3,4,5,200,clock)==null&&reads==0,"disabled capture does not allocate a trace or read its clock");
            profiler.Enabled=true;var trace=profiler.BeginPlanning("terrain",100,2,3,4,5,200,clock);
            now=10;trace.ChangePhase("selection");trace.Suspend();trace.BudgetYield();now=25;trace.Resume();trace.HistoryWork(300,12);now=60;trace.Complete("step","fixture",7,8,2,20,4,1);
            var snapshot=profiler.Snapshot();var sample=snapshot.RecentPlanning[0];double total=0;foreach(var phase in sample.Phases)total+=phase.ElapsedMs;
            Check(snapshot.PlanningDecisions==1&&sample.ElapsedMs==60&&total==60&&snapshot.SlowPlanning.Length==1,"one whole decision contains a complete non-overlapping elapsed phase breakdown");
            Check(sample.Tiles==100&&sample.Creatures==2&&sample.QueuedCorpses==3&&sample.PendingCorpses==4&&sample.PendingChecks==5&&sample.RememberedTiles==200&&sample.PathCalls==7&&sample.ReachabilityCalls==8&&sample.ReachabilityBuilds==2&&sample.SightChecks==20&&sample.SightTraces==4&&sample.LootApproachCalls==1,"workload counters distinguish requests from actual reachability builds and sight traces");
            Check(sample.OutsideLuaMs==15&&sample.BudgetYields==1&&sample.CorpseHistoryEntries==300&&sample.CompletedCorpses==12&&sample.ThreadCpuMs>=0,"thread CPU, time outside the coroutine, budget yields and history workload are reported separately");
            sample.Phases[0].ElapsedMs=999;sample.Action="changed";
            Check(profiler.Snapshot().RecentPlanning[0].Action=="step"&&profiler.Snapshot().SlowPlanning[0].Phases[0].ElapsedMs!=999,"exported planning samples and phases are detached");
            for(int i=0;i<70;i++){trace=profiler.BeginPlanning("selection",1,0,0,0,0,1,clock);now+=60;trace.Complete("wait","bounded",0,0,0,0,0,0);}
            snapshot=profiler.Snapshot();
            Check(snapshot.PlanningDecisions==71&&snapshot.RecentPlanning.Length==32&&snapshot.SlowPlanning.Length==32&&snapshot.RecentPlanning[0].Sequence==40,"recent and slow captures stay bounded while counting all completed decisions");
            trace=profiler.BeginPlanning("terrain",1,0,0,0,0,1,clock);profiler.Reset();now+=60;trace.Complete("step","stale",0,0,0,0,0,0);
            Check(profiler.Snapshot().PlanningDecisions==0,"reset discards partial decisions from the previous measurement epoch");
            trace=profiler.BeginPlanning("terrain",1,0,0,0,0,1,clock);profiler.Enabled=false;profiler.Enabled=true;now+=60;trace.Complete("step","stale toggle",0,0,0,0,0,0);
            Check(profiler.Snapshot().PlanningDecisions==0,"off/on does not mix a partial old decision into the new session");
        }
        public static void Integration(string root){
            HistoryPruningEquivalence(root);
            const string source=@"
local function encode(value,seen)
 local kind=type(value)
 if kind~='table' then return kind..':'..tostring(value) end
 if seen[value] then return 'ref:'..seen[value] end
 seen.n=seen.n+1;seen[value]=seen.n
 local keys={};for key in pairs(value) do keys[#keys+1]=key end
 table.sort(keys,function(a,b)return type(a)..tostring(a)<type(b)..tostring(b) end)
 local out={'{'};for _,key in ipairs(keys) do out[#out+1]=encode(key,seen)..'='..encode(value[key],seen)..';' end
 out[#out+1]='}';return table.concat(out)
end
local p={targetMode='listed',targets={'Minotaur'},attackRange=1,route={{x=104,y=100,z=7}},loot={enabled=true},skin={enabled=false}}
local s=Hunt.session()
local w={player={x=100,y=100,z=7,health=245,maxHealth=245,mana=0},targetId=0,creatures={},tiles={}}
for y=98,102 do for x=98,105 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,blocksSight=false,items={}} end end
for turn=1,12 do
 if turn>=3 and turn<=7 then w.creatures={{id=17,name='Minotaur',kind='monster',healthPercent=100-turn,x=103,y=100,z=7,removed=false}};w.targetId=turn>=5 and 17 or 0
 else w.creatures={};w.targetId=0 end
 if turn==8 then for _,tile in ipairs(w.tiles) do if tile.x==103 and tile.y==100 then tile.items={{id=123,instance='fixture-corpse',corpse=true,container=true}} end end end
 local action=Hunt.next(p,s,w,turn*100)
 local encoded=encode({action=action,state=s,world=w},{n=0})
 for at=1,#encoded,1000 do bot.log('decision:'..turn..':'..at..':'..string.sub(encoded,at,at+999)) end
end
";
            string[] results=new string[2];ProfilerSnapshot recorded=null;string library=Runner.LoadHuntLibrary(root);
            for(int mode=0;mode<2;mode++){
                var profiler=new RuntimeProfiler {Enabled=mode==1};var input=new PreviewSink();var output=new System.Text.StringBuilder();
                new Runner(input,delegate(string message){if(message.StartsWith("decision:"))output.AppendLine(message);},new CaveConfig(),null,library) {Profiler=profiler}.Run(source,CancellationToken.None);
                Check(input.Keys==0&&input.Clicks==0,"comparison run sends no game input");
                results[mode]=output.ToString();var snapshot=profiler.Snapshot();
                if(mode==0)Check(snapshot.PlanningDecisions==0&&snapshot.RecentPlanning.Length==0,"disabled instrumentation records no planning samples");else recorded=snapshot;
            }
            Check(results[0]==results[1],"real Hunt.next keeps identical actions, complete session state and world state with measurement on/off");
            Check(recorded.PlanningDecisions==12&&recorded.RecentPlanning.Length==12,"coroutine budget yields do not inflate complete decision counts");
            bool terrain=false,selection=false,tracking=false,reachable=false;int paths=0,shots=0,builds=0;
            foreach(var sample in recorded.RecentPlanning){
                Check(sample.OutsideLuaMs>=0&&sample.OutsideLuaMs<=sample.ElapsedMs&&sample.ThreadCpuMs>=0&&sample.Gen0Collections>=0&&sample.Gen1Collections>=0&&sample.Gen2Collections>=0,"real CPU/GC and coroutine measurements have valid independent bounds");
                Check(sample.Tiles==40&&sample.SightTraces<=sample.SightChecks,"real samples retain bounded input sizes and cache-work counters");
                paths+=sample.PathCalls;shots+=sample.SightChecks;builds+=sample.ReachabilityBuilds;
                double total=0;foreach(var phase in sample.Phases){total+=phase.ElapsedMs;terrain|=phase.Phase=="Hunt.next / terrain preparation";selection|=phase.Phase=="Hunt.next / action selection";tracking|=phase.Phase=="Hunt.next / creature and corpse tracking";reachable|=phase.Phase=="Hunt.reachableTarget / firing reachability";}
                Check(Math.Abs(total-sample.ElapsedMs)<0.001,"real phase elapsed times sum to the complete decision");
            }
            Check(terrain&&selection&&tracking&&reachable&&paths>0&&shots>0&&builds>0,"terrain, tracking, action selection and nested reachability are separately observable");
            string testRoot=Path.Combine(root,"planning-profile-store-test");
            RuntimeProfileStore.Save(testRoot,new RuntimeProfileReport {Session="planning fixture",Snapshot=recorded});var restored=RuntimeProfileStore.Load(testRoot);
            Check(restored.Snapshot.PlanningDecisions==12&&restored.Snapshot.RecentPlanning[0].Phases.Length>0,"saving and loading retains full planning samples and phases");
        }
        public static void HistoryBenchmark(string root){
            var report=new System.Text.StringBuilder();
            foreach(bool reference in new[]{true,false})HistoryBenchmarkVariant(root,reference,report);
            File.WriteAllText(Path.Combine(root,"planning-history-comparison.log"),report.ToString());
        }
        static void HistoryBenchmarkVariant(string root,bool reference,System.Text.StringBuilder report){
            string source=@"
local p={route={{x=108,y=100,z=7}},loot={enabled=true},skin={enabled=false}}
local w={player={x=100,y=100,z=7,health=245,maxHealth=245,mana=0},targetId=0,creatures={},tiles={}}
for y=94,106 do for x=92,108 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,blocksSight=false,items={}} end end
for _,size in ipairs({512,2048,4096,4300}) do for run=1,5 do
 local s=Hunt.session();s.corpseMemory={};s.corpsePruneAt=0
 for i=1,size do s.corpseMemory[(10000+i)..':10000:7']={items={{id=231,instance='g'..i}},tick=0,seen=20000-(i%10)} end
 local a=Hunt.next(p,s,w,20000);assert(a.kind=='step')
end end
";
            var profiler=new RuntimeProfiler {Enabled=true};
            string library=Runner.LoadHuntLibrary(root);
            if(reference){
                int begin=library.IndexOf("        local count=0;local expired={}",StringComparison.Ordinal);int end=begin<0?-1:library.IndexOf("        s.handled={}",begin,StringComparison.Ordinal);
                if(begin<0||end<0)throw new Exception("History benchmark reference replacement no longer matches the implementation.");
                const string original=@"        local ordered={}
        for k,v in pairs(s.corpseMemory) do ordered[#ordered+1]={key=k,seen=v.seen} end
        if planningWork then planningWork.historyEntries=#ordered end
        table.sort(ordered,function(a,b) return a.seen<b.seen end)
        for index,v in ipairs(ordered) do if now-v.seen>=3600000 or index<=#ordered-4096 then
            for _,i in ipairs(s.corpseMemory[v.key].items) do s.handled[identity(i)]=nil end
            s.corpseMemory[v.key]=nil
        end end
";
                library=library.Substring(0,begin)+original+library.Substring(end);
            }
            new Runner(new PreviewSink(),delegate{},new CaveConfig(),null,library) {Profiler=profiler}.Run(source,CancellationToken.None);
            foreach(var sample in profiler.Snapshot().RecentPlanning){double prune=0;foreach(var phase in sample.Phases)if(phase.Phase=="Hunt.next / corpse history pruning")prune+=phase.ElapsedMs;
                string line="History benchmark: reference="+reference+"; entries="+sample.CorpseHistoryEntries+"; elapsed="+sample.ElapsedMs.ToString("0.00",System.Globalization.CultureInfo.InvariantCulture)+" ms; prune="+prune.ToString("0.00",System.Globalization.CultureInfo.InvariantCulture)+" ms; CPU="+sample.ThreadCpuMs.ToString("0.00",System.Globalization.CultureInfo.InvariantCulture)+" ms; outsideLua="+sample.OutsideLuaMs.ToString("0.00",System.Globalization.CultureInfo.InvariantCulture)+" ms; yields="+sample.BudgetYields;
                Console.WriteLine(line);report.AppendLine(line);
            }
        }
        static void HistoryPruningEquivalence(string root){
            const string source=@"
local p={route={{x=108,y=100,z=7}},loot={enabled=true},skin={enabled=false}}
local w={player={x=100,y=100,z=7,health=245,maxHealth=245,mana=0},targetId=0,creatures={},tiles={}}
for y=99,101 do for x=99,108 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,blocksSight=false,items={}} end end
local now=4000000
for _,size in ipairs({0,512,4096,4097,4300}) do for _,expired in ipairs({false,true}) do
 local s=Hunt.session();s.corpseMemory={};s.corpsePruneAt=0
 local original={};local ordered={}
 for i=1,size do
  local key=(10000+i)..':10000:7';local seen=expired and i%7==0 and now-3600000 or now-(i%10)
  local entry={items={{id=231,instance='g'..i}},tick=0,seen=seen}
  s.corpseMemory[key]=entry;original[key]=entry
 end
 -- Exact reference behavior, including tied timestamps and over-limit eviction.
 for key,entry in pairs(original) do ordered[#ordered+1]={key=key,seen=entry.seen} end
 table.sort(ordered,function(a,b)return a.seen<b.seen end)
 for index,entry in ipairs(ordered) do if now-entry.seen>=3600000 or index<=#ordered-4096 then original[entry.key]=nil end end
 s.handled={obsolete=true}
 local a=Hunt.next(p,s,w,now);assert(a.kind=='step')
 for key,entry in pairs(original) do assert(s.corpseMemory[key]==entry,'retained history changed: '..size..' '..key) end
 for key,entry in pairs(s.corpseMemory) do assert(original[key]==entry,'unexpected surviving history: '..size..' '..key) end
 assert(next(s.handled)==nil,'stale handled identities must still be rebuilt')
 assert(s.corpsePruneAt==now+10000,'maintenance cadence changed')
end end
";
            var input=new PreviewSink();
            string library=Runner.LoadHuntLibrary(root);
            const string probe=@"
local overflow=__historyOverflow
overflowCalls=0
__historyOverflow=function(memory,now)
 local keys,count=overflow(memory,now)
 assert(keys and count>4096)
 overflowCalls=overflowCalls+1
 return keys,count
end
";
            new Runner(input,delegate{},new CaveConfig(),null,probe+library).Run(
                source+"assert(overflowCalls==4 and __historyOverflow==nil)",CancellationToken.None);
            new Runner(input,delegate{},new CaveConfig(),null,"__historyOverflow=nil\n"+library).Run(source,CancellationToken.None);
            Check(input.Keys==0&&input.Clicks==0,"history pruning retains exactly the reference records for empty, under-limit, boundary and overflow histories, with tied timestamps and expiration");
        }
    }
}
