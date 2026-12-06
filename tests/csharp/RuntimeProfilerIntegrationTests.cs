using System;
using System.Threading;

namespace LuaActions {
    public static class RuntimeProfilerIntegrationTests {
        public static void Run() {
            var profiler=new RuntimeProfiler();var input=new PreviewSink();ProfilerSnapshot active=null;
            var runner=new Runner(input,delegate(string message){
                if(message=="measurement on")profiler.Enabled=true;
                if(message=="measurement off"){active=profiler.Snapshot();profiler.Enabled=false;}
            }) {Profiler=profiler};
            runner.Run("bot.log('measurement on');bot.wait(35,'fixture: corpse cooldown');bot.key('A',10);bot.log('measurement off');bot.wait(5)",CancellationToken.None);
            if(input.Keys!=1||input.Clicks!=0||active==null||!active.Enabled||profiler.Enabled)throw new Exception("Live profiler toggle changed the runner or fake input sequence.");
            bool lua=false,wait=false,other=false;
            foreach(var category in active.Categories){
                if(category.Category=="Lua"&&category.Count>0)lua=true;
                if(category.Category=="Wait"&&category.Count>0&&category.TotalMs>0)wait=true;
                if(category.Category=="Other"&&category.Count>0)other=true;
            }
            if(!lua||!wait||!other)throw new Exception("Runtime profiler lost Lua, wait or action measurements.");
            bool namedWait=false;foreach(var detail in active.Details)if(detail.Category=="Wait"&&detail.Detail=="fixture: corpse cooldown"&&detail.TotalMs>0)namedWait=true;
            if(!namedWait||ActionWaitScope.Profiler!=null)throw new Exception("Runner did not attribute actual sleep to its named reason or leaked its profiler onto the calling thread.");
            profiler.Enabled=true;string slow=null;
            new Runner(input,delegate(string message){if(message.StartsWith("Slow cycle:"))slow=message;}) {Profiler=profiler}.Run("__profileSlow('wait','fixture delayed dispatch',404,2,8,40)",CancellationToken.None);
            if(slow==null||!slow.Contains("other before dispatch=354 ms")||!slow.Contains("fixture delayed dispatch"))throw new Exception("Slow cycle report lost its action reason or phase breakdown.");
            using(var cancelled=new CancellationTokenSource()){
                bool stopped=false;cancelled.CancelAfter(25);
                try {new Runner(input,delegate{}) {Profiler=profiler}.Run("bot.wait(1000,'fixture cancelled wait')",cancelled.Token);}catch(OperationCanceledException){stopped=true;}
                if(!stopped||ActionWaitScope.Profiler!=null)throw new Exception("Cancelled runtime wait leaked instrumentation or ignored cancellation.");
            }
            foreach(var row in profiler.Snapshot().Categories)if(row.ActiveCount!=0)throw new Exception("A cancelled wait left active profiler scopes behind.");
            profiler.Reset();var phaseInput=new PreviewSink();
            const string phaseLibrary="Hunt={}; function Hunt.path() local n=0; for i=1,30000 do n=n+i end; return 'RIGHT',false,7 end; function Hunt.next() local a,b,c=Hunt.path();return {kind='step',key=a,arrived=b,steps=c} end";
            new Runner(phaseInput,delegate{},new CaveConfig(),null,phaseLibrary) {Profiler=profiler}.Run("local a=Hunt.next();assert(a.key=='RIGHT' and not a.arrived and a.steps==7);bot.wait(10,'fixture phase wait')",CancellationToken.None);
            bool pathPhase=false,decisionPhase=false;double namedLua=0,allLua=0;
            var phases=profiler.Snapshot();foreach(var detail in phases.Details)if(detail.Category=="Lua"){
                namedLua+=detail.TotalMs;if(detail.Detail=="Hunt.path / route search"&&detail.Count>1&&detail.TotalMs>0)pathPhase=true;
                if(detail.Detail=="Hunt.next / decision bookkeeping"&&detail.Count>0)decisionPhase=true;
            }
            foreach(var row in phases.Categories){if(row.Category=="Lua")allLua=row.TotalMs;if(row.ActiveCount!=0)throw new Exception("Finer Lua phase instrumentation leaked an active scope.");}
            if(!pathPhase||!decisionPhase||Math.Abs(namedLua-allLua)>0.01||phaseInput.Keys!=0||phaseInput.Clicks!=0)throw new Exception("Lua phase profiling changed return values, lost budget-yield time, duplicated time, or sent input.");
            Console.WriteLine("PASS: live profiling toggles inside an active runner and preserves the fake input sequence");
            Console.WriteLine("PASS: named native waits, slow-cycle phase reports and cancellation cleanup; no game input");
            Console.WriteLine("PASS: finer Lua phases preserve return values and exclusive attribution across instruction-budget yields");
        }
        public static void VisualDemand(string root){
            string library=Runner.LoadHuntLibrary(root);
            string source=@"
local turns,markers=0,0
local p={route={{x=100,y=100,z=7}},loot={enabled=false},skin={enabled=false},healing={enabled=false}}
local w={player={x=100,y=100,z=7,health=100,maxHealth=100,mana=0},targetId=0,tiles={{x=100,y=100,z=7,walkable=true,items={}}},creatures={}}
World.healing=function() end;World.manaPotion=function() end
World.state=function() turns=turns+1;return w end
Hunt.next=function() return turns>=40 and {kind='done',message='fixture complete'} or {kind='wait',ms=0} end
Hunt.debugMarkers=function() markers=markers+1 end
Hunt.run(p)
bot.log('fixture visual '..turns..' '..markers)
";
            int[] markerCounts=new int[2];
            for(int mode=0;mode<2;mode++){
                string final=null;int frames=0;var input=new PreviewSink();bool full=mode==0,valid=true;
                new Runner(input,delegate(string message){if(message.StartsWith("fixture visual "))final=message;},new CaveConfig(),null,library,null,null,null,delegate(DebugMapFrame frame){frames++;valid&=frame.FullDetail==full&&frame.Health==100&&(full||frame.Tiles.Length==0);}) {ThrottleVisualDiagnostics=mode==1,DebugDetailsRequested=delegate{return full;}}.Run(source,CancellationToken.None);
                if(final==null||frames<1||!valid||input.Keys!=0||input.Clicks!=0)throw new Exception("Visual demand fixture did not preserve its summary contract or finish without game input.");
                var parts=final.Split(' ');if(parts[2]!="40")throw new Exception("Visual throttling changed the number of hunt decisions.");markerCounts[mode]=Int32.Parse(parts[3]);
            }
            if(markerCounts[0]!=40||markerCounts[1]<1||markerCounts[1]>=40)throw new Exception("Live visual throttling did not reduce marker rebuilding while preserving decisions.");
            Console.WriteLine("PASS: actual hunt loop keeps 40 decisions while visual builds fall from "+markerCounts[0]+" to "+markerCounts[1]+"; summary demand reaches the runner; no game input");
        }
    }
}
