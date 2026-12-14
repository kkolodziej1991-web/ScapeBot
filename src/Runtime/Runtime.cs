using System;
using System.Diagnostics;
using System.Threading;
using MoonSharp.Interpreter;

namespace LuaActions
{
    public interface IActionSink
    {
        void Check();
        void Key(string key, int holdMs, CancellationToken token);
        void Click(int x, int y, string button, CancellationToken token);
    }
    // Optional native input used by the world walker for a single diagonal
    // tile. Implementations hold both movement keys together, so this cannot
    // be emulated safely by two sequential cardinal steps.
    public interface IDiagonalActionSink
    {
        void Chord(string horizontal, string vertical, int holdMs, CancellationToken token);
    }

    public sealed partial class Runner
    {
        internal LooterControl LooterControl {get;set;}
        internal Action<CancellationToken> AuxiliaryAction {get;set;}
        internal bool AuxiliaryInventoryAllowed {get{return (pause==null||!pause.Requested)&&(selectiveLoot==null||String.IsNullOrEmpty(selectiveLoot.ActiveKey))&&(healing==null||!healing.BlocksMovement&&!healing.BlocksSpells)&&worldClock.ElapsedMilliseconds>=corpseInputReadyAt;}}

        readonly IActionSink sink;
        readonly Action<string> log;
        readonly CaveSession cave;
        readonly IClientData client;
        readonly string huntLibrary;
        readonly Func<bool> skinEnabled;
        public Func<bool> DefensivePositioning {get;set;}
        readonly Func<int> kiteDistance;
        readonly Action<DebugMapFrame> debugMap;
        readonly LootOptions lootOptions;
        readonly AdaptiveStore adaptiveStore;
        readonly GreetingStore greetingStore;
        public FlightRecorder Recorder;
        public RuntimeProfiler Profiler;
        public Func<bool> DebugDetailsRequested;
        public bool ThrottleVisualDiagnostics;
        IDisposable Measure(string category){var profiler=Profiler;return category==null||profiler==null?null:profiler.Begin(category);}
        IDisposable Measure(string category,string detail){var profiler=Profiler;return category==null||profiler==null?null:profiler.Begin(category,detail);}
        IDisposable MeasureAction(string action,Table args){
            var profiler=Profiler;if(profiler==null||!profiler.Enabled)return null;
            string category=ProfileCategory(action);if(category==null)return null;
            string detail=action;
            if(action=="wait"||action=="combatWait")detail="planned: "+WaitReason(args);
            return profiler.Begin(category,detail);
        }
        static string WaitReason(Table args){var reason=args.Get(3);return reason.Type==DataType.String?reason.String:"script wait";}
        public LootSortSettings SortOptions;
        public VirtualLootSpeed ExperimentalLootSpeed;
        public ClientResponsePacing ResponsePacing;
        public RouteInsights RouteAnalysis;
        VirtualLootSpeed CurrentLootSpeed {get{return ResponsePacing!=null&&ResponsePacing.Enabled?ResponsePacing.LootSpeed:ExperimentalLootSpeed;}}
        public bool PreciseTargeting;
        LootSortSession lootSorter;
        SelectiveLootSession selectiveLoot;
        SelectedLootReadiness selectedLootReadiness;
        long nextDebugAt;
        long nextSlowActionAt;
        long nextCorpseGuardReportAt;
        bool debugFailureLogged;
        bool dragBlockedLogged;
        HealingController healing;
        ManaPotionController manaPotion,healthPotion;
        string[] recoveryOrder={"heal","health","mana"};
        bool configuringRecovery;
        long nextPotionUse;
        bool RecoveryPending(PlayerSnapshot p,int threshold){return (healing!=null||healthPotion!=null)&&p.Health>0&&p.MaxHealth>0&&p.Health*100/p.MaxHealth<threshold;}
        FoodController food;
        RuneHealingSettings protectedRune;
        int recoveryThreshold=40;
        readonly PauseSession pause;
        ActionWaitScope actionTimer;
        void CheckVitals(CancellationToken token) { CheckVitals(null,token); }
        void CheckVitals(PlayerSnapshot snapshot, CancellationToken token) {CheckVitals(snapshot,token,true);}
        void CheckVitals(PlayerSnapshot snapshot,CancellationToken token,bool includeMana) {
            using(Measure("Healing","vitals / automatic healing")) {
            if(configuringRecovery || pause!=null && pause.Requested)return;
            if(snapshot!=null)PlayerSafety.RequireAlive(snapshot);
            bool healed=false;
            foreach(var method in recoveryOrder) {
                if(method=="heal"){if(healing!=null){int before=healing.Uses;healing.Check(snapshot,token,!healed);healed|=healing.Uses!=before;}continue;}
                if(method=="health"&&healed)continue;
                if(method=="mana"&&(!includeMana||healed&&healthPotion!=null))continue;
                var potion=method=="health"?healthPotion:manaPotion;
                if(potion!=null&&worldClock.ElapsedMilliseconds>=nextPotionUse&&potion.Check(snapshot,token)){nextPotionUse=worldClock.ElapsedMilliseconds+potion.Interval;if(method=="health")healed=true;}
            }
            }
        }
        public Runner(IActionSink sink, Action<string> log) {
            var window=sink as IWindowActionSink;
            this.sink=window==null ? sink : new RuneGuardSink(window,delegate {return protectedRune;},log);this.log=log;
        }
        public Runner(IActionSink sink, Action<string> log, CaveConfig config) : this(sink, log) { cave = new CaveSession(config, sink, log); }
        public Runner(IActionSink sink, Action<string> log, CaveConfig config, IClientData client, string huntLibrary = null, PauseSession pause = null, Func<bool> skinEnabled = null, Func<int> kiteDistance = null, Action<DebugMapFrame> debugMap = null, LootOptions lootOptions=null, AdaptiveStore adaptiveStore=null, GreetingStore greetingStore=null) : this(sink, log, config) {
            this.client=client;this.huntLibrary=huntLibrary;this.pause=pause;this.skinEnabled=skinEnabled;this.kiteDistance=kiteDistance;this.debugMap=debugMap;
            this.lootOptions=lootOptions==null ? null : lootOptions.Copy();this.adaptiveStore=adaptiveStore;this.greetingStore=greetingStore;
            var drag=this.sink as IItemDragSink;
            if(this.lootOptions!=null && (this.lootOptions.Enabled || this.lootOptions.SpecialLootWhenGoldOnly) && !(client is ClientData && this.sink is IVerifiedContainerDragSink) && (drag==null || !drag.CanDrag)) {
                this.lootOptions.Enabled=false;this.lootOptions.SpecialLootWhenGoldOnly=false;log(Native.DragBlockedMessage+" Es wird nur der bisherige Gold-Rechtsklick verwendet.");
            }
        }
        const string Bootstrap = @"
local yield = coroutine.yield
bot = {}
function bot.wait(ms, reason) return yield({'wait', ms, reason}) end
function bot.key(key, hold) return yield({'key', key, hold or 35}) end
function bot.click(x, y, button) return yield({'click', x, y, button or 'left'}) end
function bot.log(text) return yield({'log', tostring(text)}) end
function bot.stop() return yield({'stop'}) end
function bot.routeSize() return yield({'routeSize'}) end
function bot.walkTo(index) return yield({'walkTo', index}) end
Self = {}
function Self.State() return yield({'player', 'state'}) end
function Self.Name() return yield({'player', 'name'}) end
function Self.Position() return yield({'player', 'position'}) end
function Self.Health() return yield({'player', 'health'}) end
function Self.MaxHealth() return yield({'player', 'maxHealth'}) end
function Self.Mana() return yield({'player', 'mana'}) end
function Self.MaxMana() return yield({'player', 'maxMana'}) end
Rifbot = {}
function Rifbot.getClientInfo() return yield({'clientInfo'}) end
function Rifbot.MemoryRead(address, kind) return yield({'memoryRead', address, kind or 'dword'}) end
World = {}
function World.state(mapRadius, monsterRadius) return yield({'world',mapRadius or -1,monsterRadius or 0}) end
function World.learning(context) return yield({'learning',context}) end
function World.containers() return yield({'containers'}) end
function World.sortLoot() return yield({'sortLoot'}) end
function World.gameplayLootReady(view) return yield({'gameplayLootReady',view}) end
function World.cancelLoot() return yield({'cancelLoot'}) end
function World.debug(w,s,p,a,now) return yield({'debugMap',w,s,p,a,now}) end
function World.tile(x, y, z) return yield({'tile', x, y, z}) end
function World.now() return yield({'now'}) end
function World.skin(corpse, view, key) return yield({'skin', corpse, view, key or '1'}) end
function World.loot(corpse, view, onPass, gap, foodNames, eatFood, foodInterval, movingRightClick) return yield({'loot', corpse, view, onPass, gap, foodNames or '', eatFood or false, foodInterval or 60000, movingRightClick or false}) end
function World.lootStack(corpse, view) return yield({'lootStack', corpse, view}) end
function World.moveCorpse(corpse, view, destination) return yield({'moveCorpse', corpse, view, destination}) end
function World.step(key, minHealthPercent, stairs, explicitRouteDiagonal, emergencyLava, clearRoute, pursuitId) return yield({'step', key, minHealthPercent or 40, stairs or false, explicitRouteDiagonal or false, emergencyLava or false, clearRoute or false, pursuitId or 0}) end
function World.rightClickPlayer() return yield({'rightClickPlayer'}) end
function World.ropeUp(itemId, minHealthPercent) return yield({'ropeUp', itemId, minHealthPercent or 40}) end
function World.healing(enabled, key, threshold, cooldown, stopThreshold) return yield({'healing', enabled, key or '2', threshold or 50, cooldown or 1000, stopThreshold or 40}) end
function World.runeHealing(enabled, rune, threshold, cooldown, stopThreshold, key, manaAbove) return yield({'runeHealing', enabled, rune, threshold or 50, cooldown or 1000, stopThreshold or 40, key, manaAbove}) end
function World.food(enabled, itemName, interval, allowed) return yield({'food', enabled, itemName or 'brown mushroom', interval or 60000, allowed or false}) end
function World.recoverySetup(enabled) return yield({'recoverySetup',enabled}) end
function World.healthPotion(enabled,key,belowPercent,interval,priority) return yield({'healthPotion',enabled,key or 'F4',belowPercent or 60,interval or 1000,priority or 'heal,health,mana'}) end
function World.manaPotion(enabled, key, belowMana, interval) return yield({'manaPotion', enabled, key or 'F3', belowMana or 200, interval or 1000}) end
function World.cast(key, targetId, range) return yield({'cast', key, targetId, range}) end
function World.selectTarget(creature, view, range) return yield({'selectTarget', creature, view, range or 0}) end
function World.acquireTarget(creature, view, range, allowed, optional) return yield({'acquireTarget', creature, view, range or 0, allowed, optional or false}) end
function World.combatWait(ms, reason) return yield({'combatWait', ms, reason}) end
function World.greet(name) return yield({'greet', name}) end
function World.looterControl() return yield({'looterControl'}) end
function World.checkpoint() return yield({'checkpoint'}) end
function World.huntStop(message) return yield({'huntStop', message}) end
coroutine = nil
print = bot.log
";
        static Script CreateScript()
        {
            var script = new Script(CoreModules.Preset_HardSandbox | CoreModules.Coroutine);
            script.DoString(Bootstrap);
            return script;
        }
        public static void Validate(string source)
        {
            if (source.Length > 65536) throw new ArgumentException("Skript maximal 64 KiB.");
            CreateScript().LoadString(source, null, "editor.lua");
        }
        static int Number(Table table, int index, int min, int max)
        {
            var value = table.Get(index);
            double n = value.Number;
            if (value.Type != DataType.Number || Double.IsNaN(n) || Double.IsInfinity(n) || n != Math.Floor(n) || n < min || n > max)
                throw new ArgumentException("Argument " + index + ": ganze Zahl " + min + " bis " + max + " erwartet.");
            return (int)n;
        }
        static string Text(Table table, int index)
        {
            var value = table.Get(index);
            if (value.Type != DataType.String || value.String.Length > 2000) throw new ArgumentException("Kurzer Text erwartet.");
            return value.String;
        }
        void Wait(int ms, CancellationToken token)
        {
            ActionWaitScope.Wait(ms,token,"runner sleep");
        }
        static string ProfileCategory(string action) {
            switch(action) {
                case "world":case "tile":case "containers":case "player":case "memoryRead":case "clientInfo":return "Read";
                case "step":case "rightClickPlayer":case "ropeUp":case "walkTo":return "Movement";
                case "selectTarget":case "acquireTarget":case "cast":return "Targeting";
                case "loot":case "lootStack":case "skin":case "moveCorpse":case "sortLoot":case "cancelLoot":case "gameplayLootReady":return "Loot";
                case "healing":case "runeHealing":case "healthPotion":case "manaPotion":case "food":return "Healing";
                case "wait":case "combatWait":return "Wait";
                case "debugMap":case "log":return "Diagnostics";
                case "checkpoint":case "now":return null;
                default:return "Other";
            }
        }
        internal static void CooperativeWait(int ms,Action check,Func<long> now,Action<int,CancellationToken> wait,CancellationToken token)
        {
            long deadline=now()+ms;
            while(true) {
                token.ThrowIfCancellationRequested();check();token.ThrowIfCancellationRequested();
                long remaining=deadline-now();
                if(remaining<=0)return;
                wait((int)Math.Min(25,remaining),token);
            }
        }
        public void Run(string source, CancellationToken token)
        {
            var priorProfiler=ActionWaitScope.Profiler;ActionWaitScope.Profiler=Profiler;
            healing = null;
            lootSorter = null;
            manaPotion = null;healthPotion=null;nextPotionUse=0;recoveryOrder=new[]{"heal","health","mana"};configuringRecovery=false;
            food = null;
            protectedRune=null;
            selectiveLoot=null;
            selectedLootReadiness=null;
            plannedPosition = null;
            if(ResponsePacing!=null&&ResponsePacing.Enabled){pendingTargetSelection.ResponseObserved=delegate(long elapsed,bool success){ResponsePacing.Record("Target",elapsed,success);};pendingTargetSelection.InitialWait=delegate{return ResponsePacing.TargetRetryMs;};}
            else {pendingTargetSelection.ResponseObserved=null;pendingTargetSelection.InitialWait=null;}
            worldStepper=null;
            corpseInputReadyAt=0;
            movingLootReadyAt=0;
            lastCombatObservation=null;
            movementTimeoutReportAt=0;
            failedStepFrom=null;
            failedStepKey=null;
            failedStepTimeout=false;
            failedStepSequence=0;
            nextDebugAt=0; debugFailureLogged=false;
            nextSlowActionAt=0;
            nextCorpseGuardReportAt=0;
            dragBlockedLogged=false;
            try {
                if(client is ClientData && sink is IWindowActionSink) actionTimer=new ActionWaitScope();
                RunCore(source, token);
            }
            finally {
                ActionWaitScope.Profiler=priorProfiler;
                if(actionTimer!=null) {actionTimer.Dispose();actionTimer=null;}
                healing = null; manaPotion=null;healthPotion=null; food=null; selectiveLoot=null; if(adaptiveStore!=null) adaptiveStore.Save();
            }
        }
        void RunCore(string source, CancellationToken token)
        {
            Validate(source);
            var script = CreateScript();
            string luaPhase="Lua coroutine / hunt planning";IDisposable luaMeasurement=null;
            PlanningProfileTrace planningTrace=null;
            if(Profiler!=null){
                script.Globals.Set("__profilePlanBegin",DynValue.NewCallback((ctx,args)=>{
                    planningTrace=Profiler.BeginPlanning(luaPhase,(int)args[0].Number,(int)args[1].Number,(int)args[2].Number,(int)args[3].Number,(int)args[4].Number,(int)args[5].Number);return DynValue.Nil;
                }));
                script.Globals.Set("__profilePlanEnd",DynValue.NewCallback((ctx,args)=>{
                    var trace=planningTrace;planningTrace=null;
                    if(trace!=null){trace.HistoryWork((int)args[8].Number,(int)args[9].Number);trace.Complete(args[0].String,args[1].String,(int)args[2].Number,(int)args[3].Number,(int)args[4].Number,(int)args[5].Number,(int)args[6].Number,(int)args[7].Number);}
                    return DynValue.Nil;
                }));
            }
            if(Profiler!=null)script.Globals.Set("__profilePhase",DynValue.NewCallback((ctx,args)=>{
                string previous=luaPhase;
                string next=args[0].Type==DataType.String?args[0].String:"Lua coroutine / hunt planning";
                if(next.Length>160)next=next.Substring(0,160);
                if(planningTrace!=null)planningTrace.ChangePhase(next);
                if(luaMeasurement!=null){luaMeasurement.Dispose();luaMeasurement=null;}
                luaPhase=next;
                luaMeasurement=Measure("Lua",luaPhase);return DynValue.NewString(previous);
            }));
            long nextSlowProfile=0;
            if(Profiler!=null)script.Globals.Set("__profileSlow",DynValue.NewCallback((ctx,args)=>{
                if(!Profiler.Enabled||worldClock.ElapsedMilliseconds<nextSlowProfile)return DynValue.Nil;
                nextSlowProfile=worldClock.ElapsedMilliseconds+1000;
                using(Measure("Diagnostics","slow cycle report")) {
                    string reason=args[1].Type==DataType.String?args[1].String:"";if(reason.Length>160)reason=reason.Substring(0,160);
                    log("Slow cycle: action="+args[0].ToPrintString()+"; reason="+reason+"; cycle="+args[2].Number+" ms; read="+args[3].Number+" ms; plan="+args[4].Number+" ms; action="+args[5].Number+" ms; other before dispatch="+Math.Max(0,args[2].Number-args[3].Number-args[4].Number-args[5].Number)+" ms");
                }return DynValue.Nil;
            }));
            if(Recorder!=null) {
                script.Globals.Set("__flightBefore",DynValue.NewCallback((ctx,args)=>{if(Recorder.ShouldCapture(args[3].Number))using(Measure("Diagnostics","flight recorder before planning")){try {Recorder.Begin(args[0].Table,args[1].Table,args[2].Table,args[3].Number,args[4].Boolean);}catch(Exception){}}return DynValue.Nil;}));
                script.Globals.Set("__flightAfter",DynValue.NewCallback((ctx,args)=>{using(Measure("Diagnostics","flight recorder after planning")){try {Recorder.Complete(args[0].Table,args[1].Table);}catch(Exception){}}return DynValue.Nil;}));
            }
            if (!String.IsNullOrEmpty(huntLibrary)) {
                script.Globals.Set("__historyOverflow", DynValue.NewCallback((ctx,args) =>
                    CorpseHistory.Overflow(script, args[0], args[1].Number)));
                script.DoString(huntLibrary, null, "Hunt.lua");
                script.Globals.Set("__historyOverflow", DynValue.Nil);
            }
            if(Profiler!=null)script.DoString(@"
if Hunt then
 local function measured(name,fn)
  return function(...)
   if not __profiling then return fn(...) end
   local previous=__profilePhase(name)
   local a,b,c=fn(...)
   __profilePhase(previous)
   return a,b,c
  end
 end
 for key,label in pairs({next='Hunt.next / decision bookkeeping',path='Hunt.path / route search',reachableTarget='Hunt.reachableTarget / firing reachability',lootStep='Hunt.lootStep / corpse approach search',debugMarkers='Hunt.debugMarkers / map markers'}) do
  if type(Hunt[key])=='function' then Hunt[key]=measured(label,Hunt[key]) end
 end
end",null,"runtime profiling hooks");
            var routine = script.CreateCoroutine(script.LoadString(source, null, "editor.lua")).Coroutine;
            // Ten thousand Lua instructions still bound cancellation, but avoid
            // hundreds of scheduler/focus checks during a single path search.
            routine.AutoYieldCounter = 10000;
            DynValue reply = null;
            while (routine.State != CoroutineState.Dead)
            {
                token.ThrowIfCancellationRequested();
                try { using(Measure("Other","focus / input checks"))if (pause==null || !pause.Requested) { sink.Check(); CheckVitals(token); } }
                catch (PauseInterrupted) { }
                if(AuxiliaryAction!=null)AuxiliaryAction(token);
                DynValue result;
                script.Globals.Set("__profiling",DynValue.NewBoolean(Profiler!=null&&Profiler.Enabled));
                if(ThrottleVisualDiagnostics)script.Globals.Set("__visualDue",DynValue.NewBoolean(worldClock.ElapsedMilliseconds>=nextDebugAt));
                luaMeasurement=Measure("Lua",luaPhase);
                if(planningTrace!=null)planningTrace.Resume();
                try {result = reply == null ? routine.Resume() : routine.Resume(reply);}
                finally{if(planningTrace!=null)planningTrace.Suspend();if(luaMeasurement!=null){luaMeasurement.Dispose();luaMeasurement=null;}}
                reply = null;
                token.ThrowIfCancellationRequested();
                if (routine.State == CoroutineState.Dead) break;
                // Instruction-budget yields are cancellation checkpoints, not action delays.
                // WaitOne(1) is rounded by the Windows timer and stalled each path search dozens of times.
                if (result.Type == DataType.YieldRequest) {if(planningTrace!=null)planningTrace.BudgetYield();using(Measure("Other","instruction-budget scheduler yield"))Thread.Yield(); continue; }
                if (result.Type != DataType.Table) throw new InvalidOperationException("Ungueltige Lua-Aktion.");
                var args = result.Table;
                string action = Text(args, 1);
                long actionStarted=worldClock.ElapsedMilliseconds;
                using(MeasureAction(action,args)) {
                try { switch (action)
                {
                    case "learning":
                        var context=args.Get(2);
                        if(context.Type!=DataType.String || context.String.Length>32768) throw new ArgumentException("Invalid learning context");
                        reply=DynValue.NewTable(adaptiveStore==null ? new Table(script) : adaptiveStore.Bind(script,context.String));break;
                    case "looterControl":
                        var control=new Table(script);control.Set("manualOnly",DynValue.NewBoolean(LooterControl!=null&&LooterControl.ManualOnly));control.Set("suspended",DynValue.NewBoolean(LooterControl!=null&&LooterControl.Suspended));control.Set("sequence",DynValue.NewNumber(LooterControl==null?0:LooterControl.Sequence));control.Set("hotkey",DynValue.NewString(LooterControl==null?"F11":LooterControl.Hotkey));reply=DynValue.NewTable(control);break;
                    case "checkpoint":
                        bool resumed=pause!=null && pause.Checkpoint(token,
                            delegate {worldClock.Stop();if(actionTimer!=null)actionTimer.SetActive(false);},
                            delegate {worldClock.Start();if(actionTimer!=null)actionTimer.SetActive(true);});
                        if (resumed) plannedPosition=null;
                        reply=DynValue.NewBoolean(resumed); break;
                    case "recoverySetup":
                        if(args.Get(2).Type!=DataType.Boolean)throw new ArgumentException("Invalid recovery setup.");
                        configuringRecovery=args.Get(2).Boolean;if(!configuringRecovery)CheckVitals(token);break;
                    case "healthPotion":
                        if(args.Get(2).Type!=DataType.Boolean)throw new ArgumentException("Health potion enabled must be boolean.");
                        string recoveryPriority=Text(args,6);
                        if(Array.IndexOf(HuntSettings.RecoveryOrders,recoveryPriority)<0)throw new ArgumentException("Invalid healing priority.");
                        recoveryOrder=recoveryPriority.Split(',');healthPotion=null;
                        if(args.Get(2).Boolean){RequireClient();healthPotion=new ManaPotionController(client,sink,delegate{return worldClock.ElapsedMilliseconds;},log,Text(args,3),Number(args,4,1,100),Number(args,5,250,60000),null,true);}
                        break;
                    case "manaPotion":
                        if(args.Get(2).Type!=DataType.Boolean)throw new ArgumentException("Mana potion enabled must be boolean.");
                        manaPotion=null;
                        if(args.Get(2).Boolean) {
                            RequireClient();
                            manaPotion=new ManaPotionController(client,sink,delegate{return worldClock.ElapsedMilliseconds;},log,
                                Text(args,3),Number(args,4,1,1000000),Number(args,5,250,60000),
                                delegate(PlayerSnapshot p,CancellationToken t){CheckVitals(p,t,false);},false,delegate{return worldClock.ElapsedMilliseconds>=nextPotionUse;});
                        }
                        break;
                    case "food":
                        if(args.Get(2).Type!=DataType.Boolean || args.Get(3).Type!=DataType.String || args.Get(5).Type!=DataType.Boolean)throw new ArgumentException("Invalid auto-food settings.");
                        RequireClient();
                        if(food==null) {
                            EnsureCorpseTypes();
                            food=new FoodController(client,sink,delegate{return worldClock.ElapsedMilliseconds;},log,delegate(ContainerSnapshot c){return knownCorpseIds.Contains(c.ItemId) || lootOptions!=null && c.Id==(selectiveLoot!=null ? selectiveLoot.SourceContainerId : lootOptions.CorpseContainerId);},
                                delegate(int ms,CancellationToken ct){CooperativeWait(ms,delegate{sink.Check();CheckVitals(ct);},delegate{return worldClock.ElapsedMilliseconds;},delegate(int delay,CancellationToken waitToken){ActionWaitScope.Wait(delay,waitToken,"food consumption acknowledgement");},ct);});
                        }
                        // Food is deliberately lower priority than healing. Bypass
                        // the normal 100 ms health cache at this input boundary.
                        CheckVitals(client.Player(),token);
                        bool foodAllowed=args.Get(5).Boolean && (selectiveLoot==null || String.IsNullOrEmpty(selectiveLoot.ActiveKey)) && (healing==null || !healing.BlocksMovement && !healing.BlocksSpells);
                        reply=DynValue.NewBoolean(food.Tick(args.Get(2).Boolean,Text(args,3),Number(args,4,10000,3600000),foodAllowed,token));break;
                    case "huntStop":
                        sink.Check(); sink.Key("ESC",15,token);
                        throw new InvalidOperationException(Text(args,2));
                    case "healing": case "runeHealing":
                        if (args.Get(2).Type != DataType.Boolean) throw new ArgumentException("Healing enabled must be boolean.");
                        healing = null;
                        if (args.Get(2).Boolean) {
                            RequireClient();
                            recoveryThreshold=Number(args,6,1,100);
                            RuneHealingSettings rune=null;
                            if (action=="runeHealing") {
                                var r=args.Get(3).Table; if (r==null) throw new ArgumentException("Rune mit F10 kalibrieren.");
                                var itemId=r.Get("itemId");var containerId=r.Get("containerId");var containerType=r.Get("containerType");var slot=r.Get("slot");var containerName=r.Get("containerName");var autoSelf=r.Get("autoSelf");
                                if(!containerName.IsNil() && containerName.Type!=DataType.String)throw new ArgumentException("Rune containerName must be text.");
                                if(!autoSelf.IsNil() && autoSelf.Type!=DataType.Boolean)throw new ArgumentException("Rune autoSelf must be boolean.");
                                rune=new RuneHealingSettings { RuneX=Field(r,"runeX",0,16383), RuneY=Field(r,"runeY",0,16383), SelfX=Field(r,"selfX",0,16383), SelfY=Field(r,"selfY",0,16383), Width=Field(r,"width",100,16384), Height=Field(r,"height",100,16384),
                                    RuneItemId=itemId.IsNil() ? 0 : Field(r,"itemId",1,65535),RuneContainerId=containerId.IsNil() ? -1 : Field(r,"containerId",0,255),RuneContainerType=containerType.IsNil() ? 0 : Field(r,"containerType",1,65535),RuneSlot=slot.IsNil() ? -1 : Field(r,"slot",0,255),
                                    RuneContainerName=containerName.IsNil() ? null : containerName.String,AutoSelf=autoSelf.IsNil() ? false : autoSelf.Boolean };
                                rune.Validate();protectedRune=rune;
                            }
                            healing = new HealingController(client, sink, delegate { return worldClock.ElapsedMilliseconds; }, log, rune==null ? Text(args,3) : args.Get(7).Type==DataType.String ? Text(args,7) : "", Number(args,4,1,100), Number(args,5,250,1500),rune,args.Get(8).Type==DataType.Nil ? -1 : Number(args,8,0,1000000));
                            CheckVitals(token);
                        }
                        break;
                    case "cast":
                        // Bypass the normal 100 ms polling cache at this boundary.
                        // A new HP drop must win over an already planned spell.
                        if(client!=null) {
                            var castPlayer=client.Player();CheckVitals(castPlayer,token);
                            if(castPlayer.Health*100/castPlayer.MaxHealth<recoveryThreshold) {reply=DynValue.False;break;}
                        }
                        if (healing != null && healing.BlocksCast) { reply=DynValue.False; break; }
                        if(!args.Get(3).IsNil()) {
                            var expectedTarget=args.Get(3);
                            if(expectedTarget.Type!=DataType.Number || expectedTarget.Number<1 || expectedTarget.Number>UInt32.MaxValue || Math.Floor(expectedTarget.Number)!=expectedTarget.Number)throw new ArgumentException("Invalid spell target identity.");
                            int spellRange=args.Get(4).IsNil() ? 0 : Number(args,4,1,7);
                            if(!SpellTargetStillSelected((uint)expectedTarget.Number,spellRange,token)) {reply=DynValue.False;break;}
                        }
                        string spellKey=Text(args,2); Native.ParseKey(spellKey);
                        // Target validation and potion input can outlive the earlier HP sample.
                        if(healing!=null && client!=null) {
                            var latest=client.Player();CheckVitals(latest,token,false);
                            if(healing.BlocksCast || latest.Health*100/latest.MaxHealth<recoveryThreshold) {
                                reply=DynValue.False;break;
                            }
                        }
                        sink.Key(spellKey,15,token);
                        if(healing!=null) healing.SpellSent();
                        log("Spell: hotkey " + spellKey); reply=DynValue.True; break;
                    case "greet":
                        RequireClient();
                        if (greetingStore == null || args.Get(2).Type != DataType.String) { reply=DynValue.False; break; }
                        string greetingName = Text(args,2);
                        var greetingPlayer = client.Player();
                        CheckVitals(greetingPlayer,token);
                        if (greetingPlayer.Walking || (healing != null && (healing.BlocksMovement || healing.BlocksSpells)) || !greetingStore.TryClaim(greetingPlayer.Name,greetingName)) { reply=DynValue.False; break; }
                        // Tibia opens the chat line with Enter; the greeting is
                        // deliberately fixed to two ordinary letter keys.
                        sink.Key("ENTER",15,token); sink.Key("O",15,token); sink.Key("I",15,token); sink.Key("ENTER",15,token);
                        log("Begruessung gesendet: oi an " + greetingName);
                        reply=DynValue.True; break;
                    case "debugMap":
                        if(debugMap!=null && worldClock.ElapsedMilliseconds>=nextDebugAt) {
                            nextDebugAt=worldClock.ElapsedMilliseconds+250;
                            try {var frame=DebugMapFrame.Read(args,DebugDetailsRequested==null||DebugDetailsRequested());if(RouteAnalysis!=null)RouteAnalysis.Observe(frame,worldClock.ElapsedMilliseconds);debugMap(frame);}
                            catch(Exception e) { if(!debugFailureLogged) { log("Debug map unavailable: "+e.Message); debugFailureLogged=true; } }
                        }
                        reply=DynValue.Nil; break;
                    case "world": case "tile": case "now": case "containers": case "sortLoot": case "gameplayLootReady": case "cancelLoot": case "skin": case "loot": case "lootStack": case "moveCorpse": case "step": case "rightClickPlayer":case "ropeUp":case "selectTarget":case "acquireTarget":case "combatWait":
                        reply = WorldAction(action, args, script, token); break;
                    case "wait":
                        // Count real elapsed time, including healing and timer
                        // rounding, instead of adding the full wait afterward.
                        CooperativeWait(Number(args,2,0,600000),delegate {sink.Check();CheckVitals(token);},delegate {return worldClock.ElapsedMilliseconds;},delegate(int ms,CancellationToken ct){ActionWaitScope.Wait(ms,ct,WaitReason(args));},token);
                        break;
                    case "key":
                        string key = Text(args, 2); int hold = Number(args, 3, 10, 500);
                        Native.ParseKey(key);
                        sink.Key(key, hold, token); log("Hotkey " + key); ActionWaitScope.Wait(30,token,"hotkey post-input delay"); break;
                    case "click":
                        int x = Number(args, 2, 0, 16383), y = Number(args, 3, 0, 16383);
                        string button = Text(args, 4);
                        if (button != "left" && button != "right") throw new ArgumentException("Maustaste: left oder right.");
                        sink.Click(x, y, button, token); log("Click " + button + " " + x + ", " + y); ActionWaitScope.Wait(30,token,"click post-input delay"); break;
                    case "log": log(Text(args, 2)); break;
                    case "stop": return;
                    case "routeSize":
                        if (cave == null) throw new InvalidOperationException("Cavebot-Route zuerst einrichten.");
                        reply = DynValue.NewNumber(cave.Count); break;
                    case "walkTo":
                        if (cave == null) throw new InvalidOperationException("Cavebot-Route zuerst einrichten.");
                        cave.WalkTo(Number(args, 2, 1, 200), token); reply = DynValue.True; break;
                    case "player":
                        RequireClient();
                        var player = client.Player(); var state = new Table(script); var position = new Table(script);
                        position.Set("x", DynValue.NewNumber(player.X)); position.Set("y", DynValue.NewNumber(player.Y)); position.Set("z", DynValue.NewNumber(player.Z));
                        state.Set("name", DynValue.NewString(player.Name)); state.Set("position", DynValue.NewTable(position));
                        state.Set("health", DynValue.NewNumber(player.Health)); state.Set("maxHealth", DynValue.NewNumber(player.MaxHealth));
                        state.Set("mana", DynValue.NewNumber(player.Mana)); state.Set("maxMana", DynValue.NewNumber(player.MaxMana));
                        string field = Text(args, 2); reply = field == "state" ? DynValue.NewTable(state) : state.Get(field); break;
                    case "clientInfo":
                        RequireClient(); var info = new Table(script);
                        info.Set("pid", DynValue.NewNumber(client.Info.Pid)); info.Set("base", DynValue.NewNumber(client.Info.Base)); info.Set("hwnd", DynValue.NewNumber(client.Info.Window));
                        reply = DynValue.NewTable(info); break;
                    case "memoryRead":
                        RequireClient(); var address = args.Get(2); long pointer;
                        if (address.Type == DataType.Number && !Double.IsNaN(address.Number) && address.Number >= 65536 && address.Number <= 0x7fffffffffffL && Math.Floor(address.Number) == address.Number) pointer = (long)address.Number;
                        else if (address.Type == DataType.String && address.String.StartsWith("0x") && address.String.Length <= 14 && Int64.TryParse(address.String.Substring(2), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out pointer)) { }
                        else throw new ArgumentException("Speicheradresse als Zahl oder Hex-Text erwartet.");
                        reply = DynValue.NewString(client.ReadValue(pointer, Text(args, 3))); break;
                    default: throw new InvalidOperationException("Unbekannte Aktion: " + action);
                } }
                catch (LooterYieldException) { reply=DynValue.NewString("manual-control"); }
                catch (PauseInterrupted) { reply=DynValue.False; }
                }
                long actionEnded=worldClock.ElapsedMilliseconds;
                if(Recorder!=null && Recorder.Enabled && (action=="step" || action=="key" || action=="skin" || action=="loot" || action=="lootStack" || action=="moveCorpse" || action=="cast"))
                    using(Measure("Diagnostics","flight recorder action event"))Recorder.Event("Action "+action+"; elapsed="+(actionEnded-actionStarted)+" ms; result="+(reply==null ? "no result" : reply.Type==DataType.Table ? "structured result" : reply.ToPrintString()));
                if(actionEnded-actionStarted>=500 && actionEnded>=nextSlowActionAt &&
                    (action=="world" || action=="step" || action=="loot" || action=="lootStack" || action=="skin" || action=="moveCorpse")) {
                    nextSlowActionAt=actionEnded+5000;
                    log("Slow hunt action: "+action+" "+(actionEnded-actionStarted)+" ms (includes client/input waits)");
                }
            }
        }
        void RequireClient() { if (client == null) throw new InvalidOperationException("Echte Client-Daten benoetigen DATEN oder LIVE mit aktivierter Client-Daten-Option. Testlauf simuliert keine Spielerwerte."); }
    }

    public sealed class PreviewSink : IActionSink, IDiagonalActionSink
    {
        public int Keys, Clicks;
        public void Check() { }
        public void Key(string key, int holdMs, CancellationToken token) { token.ThrowIfCancellationRequested(); Keys++; }
        public void Chord(string horizontal, string vertical, int holdMs, CancellationToken token) { token.ThrowIfCancellationRequested(); Keys++; }
        public void Click(int x, int y, string button, CancellationToken token) { token.ThrowIfCancellationRequested(); Clicks++; }
    }
}
