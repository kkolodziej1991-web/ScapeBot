using System;
using System.Diagnostics;
using System.Threading;
using MoonSharp.Interpreter;

namespace LuaActions
{
    public sealed partial class Runner
    {
        readonly Stopwatch worldClock = Stopwatch.StartNew();
        readonly PendingTargetSelection pendingTargetSelection=new PendingTargetSelection();
        PlayerSnapshot plannedPosition;
        readonly RouteToolInput routeToolInput=new RouteToolInput();
        long nextRouteToolLog;
        PositionStepper worldStepper;
        internal static bool PursuitUnchanged(WorldSnapshot before,WorldSnapshot current,uint id)
        {
            if(before==null || current==null || current.Player.Walking || before.TargetId!=current.TargetId ||
                before.Player.X!=current.Player.X || before.Player.Y!=current.Player.Y || before.Player.Z!=current.Player.Z)return false;
            // The chase is valid only for the observed target and local pressure.
            var positions=new System.Collections.Generic.Dictionary<uint,CreatureSnapshot>();
            foreach(var c in before.Creatures)
                if(c.Kind=="monster" && !c.Removed && c.HealthPercent>0 && c.Z==before.Player.Z)positions[c.Id]=c;
            if(!positions.ContainsKey(id))return false;
            foreach(var c in current.Creatures) {
                if(c.Kind!="monster" || c.Removed || c.HealthPercent<=0 || c.Z!=current.Player.Z)continue;
                CreatureSnapshot previous;
                if(!positions.TryGetValue(c.Id,out previous) || previous.X!=c.X || previous.Y!=c.Y || previous.Name!=c.Name)return false;
                positions.Remove(c.Id);
            }
            return positions.Count==0;
        }
        static bool QuietRoute(WorldSnapshot world)
        {
            if(world==null || world.TargetId!=0 || world.Creatures==null)return false;
            foreach(var c in world.Creatures)
                if(c.Kind=="monster" && !c.Removed && c.HealthPercent>0)return false;
            return true;
        }
        long corpseInputReadyAt;
        WorldSnapshot lastCombatObservation;
        bool SpellTargetStillSelected(uint id,int range,CancellationToken token) {
            var data=client as IWorldData;if(data==null)return false;
            WorldSnapshot fresh;
            // A despawning creature may change the collection at this last
            // input guard. Skip this optional cast; the normal world read on
            // the next turn still handles persistent adapter failures.
            try {fresh=data.World();}
            catch(PlayerSafetyException) {throw;}
            catch(InvalidOperationException) {sink.Check();return false;}
            catch(System.ComponentModel.Win32Exception) {sink.Check();return false;}
            CheckVitals(fresh.Player,token);
            if(fresh.Player.Health*100/fresh.Player.MaxHealth<recoveryThreshold || healing!=null && healing.BlocksCast)return false;
            if(fresh.TargetId!=id)return false;
            foreach(var c in fresh.Creatures)
                if(c.Id==id && c.Kind=="monster" && !c.Removed && c.HealthPercent>0 && c.Z==fresh.Player.Z &&
                    (range==0 || Math.Max(Math.Abs(c.X-fresh.Player.X),Math.Abs(c.Y-fresh.Player.Y))<=range)) {
                    try{return client is IMapData&&TargetSelection.ClearSight((IMapData)client,fresh.Player,c);}
                    catch(PlayerSafetyException){throw;}
                    catch(InvalidOperationException){sink.Check();return false;}
                    catch(System.ComponentModel.Win32Exception){sink.Check();return false;}
                }
            return false;
        }
        void SettleCorpseInput(CancellationToken token) {
            int remaining=(int)Math.Max(0,corpseInputReadyAt-worldClock.ElapsedMilliseconds);
            if(remaining>0)CooperativeWait(remaining,delegate {sink.Check();CheckVitals(token);},delegate {return worldClock.ElapsedMilliseconds;},delegate(int ms,CancellationToken ct){ActionWaitScope.Wait(ms,ct,"corpse input cooldown");},token);
        }
        PlayerSnapshot failedStepFrom;
        string failedStepKey;
        bool failedStepTimeout;
        long failedStepSequence;
        long movementTimeoutReportAt;
        long movingLootReadyAt;
        bool SettlePassLoot(CancellationToken token)
        {
            sink.Check(); token.ThrowIfCancellationRequested();
            var origin=client.Player();
            if(plannedPosition!=null && (origin.X!=plannedPosition.X || origin.Y!=plannedPosition.Y || origin.Z!=plannedPosition.Z)) return false;
            var timer=Stopwatch.StartNew();
            while(true) {
                sink.Check(); token.ThrowIfCancellationRequested();
                var p=client.Player();
                CheckVitals(p,token);
                if(p.X!=origin.X || p.Y!=origin.Y || p.Z!=origin.Z || p.MaxHealth<=0 || p.Health*100/p.MaxHealth<recoveryThreshold || (healing!=null && healing.BlocksMovement)) return false;
                if(!p.Walking) return true;
                if(timer.ElapsedMilliseconds>=500) return false;
                ActionWaitScope.Wait(10,token,"walking settlement before pass loot");
            }
        }
        static bool PassLootThreat(WorldSnapshot world,PlayerSnapshot player,int gap)
        {
            foreach(var c in world.Creatures) if(c.Kind=="monster" && !c.Removed && c.HealthPercent>0 && c.Z==player.Z && Math.Max(Math.Abs(c.X-player.X),Math.Abs(c.Y-player.Y))<=gap) return true;
            return false;
        }
        static void Set(Table t, string key, double value) { t.Set(key, DynValue.NewNumber(value)); }
        static void Set(Table t, string key, string value) { t.Set(key, DynValue.NewString(value)); }
        static void Set(Table t, string key, bool value) { t.Set(key, DynValue.NewBoolean(value)); }
        static Table Position(Script s, int x, int y, int z)
        { var t = new Table(s); Set(t, "x", x); Set(t, "y", y); Set(t, "z", z); return t; }
        System.Collections.Generic.HashSet<int> knownCorpseIds;
        System.Collections.Generic.Dictionary<int,string> corpseNames;
        Table learnedCorpseTable;
        void EnsureCorpseTypes() {
            if(knownCorpseIds!=null)return;
            var options=lootOptions ?? new LootOptions();knownCorpseIds=options.KnownIds();corpseNames=new System.Collections.Generic.Dictionary<int,string>();
            foreach(int id in knownCorpseIds) {var name=options.CorpseMonster(id);if(name!=null)corpseNames[id]=name;}
            foreach(var c in options.LearnedCorpses ?? new System.Collections.Generic.List<LearnedCorpse>())options.AddRuntimeNormalMonsterNames(c.Monster);
        }
        void RememberOpenedCorpse() {
            if(selectiveLoot==null || selectiveLoot.ObservedCorpseId<1 || String.IsNullOrWhiteSpace(selectiveLoot.ObservedCorpseName))return;
            EnsureCorpseTypes();
            if(knownCorpseIds.Count<512 && knownCorpseIds.Add(selectiveLoot.ObservedCorpseId)) {
                corpseNames[selectiveLoot.ObservedCorpseId]=selectiveLoot.ObservedCorpseName;
                log("Corpse type confirmed from opened container: "+selectiveLoot.ObservedCorpseName+" ("+selectiveLoot.ObservedCorpseId+"); matching visible corpses can be checked directly during this run.");
            }
        }
        Table TileTable(Script script, TileSnapshot tile)
        {
            var t = Position(script, tile.X, tile.Y, tile.Z); Set(t, "walkable", tile.Walkable && !tile.AvoidPath); Set(t, "stepable", tile.Walkable); Set(t, "blocksSight", tile.BlocksSight); Set(t,"emergencyOnly",GroundHazards.EmergencyOnly(tile));
            var items = new Table(script); int i = 0;
            EnsureCorpseTypes();
            foreach (var item in tile.Items) { var value = new Table(script); Set(value, "id", item.Id); Set(value, "instance", item.Instance); Set(value, "corpse", item.Corpse); Set(value, "container", item.Container); Set(value,"dragTop",item.DragTop);Set(value,"lootState",item.EmptyCorpseShader&&knownCorpseIds.Contains(item.Id)?"looted":item.LootState??"unknown"); if(knownCorpseIds.Contains(item.Id) && (item.Corpse || item.Container)) Set(value,"knownCorpse",true); string corpseName;if(corpseNames.TryGetValue(item.Id,out corpseName)) Set(value,"corpseName",corpseName); items.Set(++i, DynValue.NewTable(value)); }
            t.Set("items", DynValue.NewTable(items)); return t;
        }
        static int Field(Table table, string name, int min, int max)
        { var temporary = new Table(table.OwnerScript); temporary.Set(1, table.Get(name)); return Number(temporary, 1, min, max); }
        static bool AccessibleCorpse(TileSnapshot tile, int id, string instance, bool legacyStack)
        {
            int bodies=0, tops=0; bool found=false, topMatches=false;
            foreach(var item in tile.Items) {
                bool match=item.Id==id && item.Instance==instance;
                if(item.Corpse || item.Container) { bodies++; if(match) found=true; }
                if(item.DragTop) { tops++; topMatches=match; }
            }
            return found && (legacyStack || (tops==1 ? topMatches : tops==0 && bodies==1));
        }
        static bool AccessibleCorpseType(TileSnapshot tile,int id)
        {
            int bodies=0,tops=0;bool matchingBody=false,matchingTop=false;
            foreach(var item in tile.Items) {
                if(item.Corpse || item.Container) {bodies++;if(item.Id==id)matchingBody=true;}
                if(item.DragTop) {tops++;if(item.Id==id)matchingTop=true;}
            }
            return matchingBody && (tops==1 ? matchingTop : tops==0 && bodies==1);
        }
        bool CorpseDeferred(Table corpse,string reason){
            if(corpse!=null)Set(corpse,"nativeBlockReason",reason);
            if(Profiler!=null&&Profiler.Enabled&&worldClock.ElapsedMilliseconds>=nextCorpseGuardReportAt){nextCorpseGuardReportAt=worldClock.ElapsedMilliseconds+1000;log("Corpse input guard: "+reason);}
            return false;
        }
        DynValue WorldAction(string action, Table args, Script script, CancellationToken token)
        {
            if (action == "now") return DynValue.NewNumber(worldClock.ElapsedMilliseconds);
            RequireClient();
            if(action=="gameplayLootReady") {
                var live=sink as IWindowActionSink;var view=args.Get(2).Table;
                if(live==null || view==null)throw new InvalidOperationException("After-combat looting requires LIVE and an F6-calibrated profile.");
                sink.Check();
                try {
                    var containers=client as IContainerData;
                    var bags=lootOptions!=null && (lootOptions.Enabled || lootOptions.SpecialLootWhenGoldOnly) && containers!=null ? containers.Containers() : new ContainerSnapshot[0];
                    return DynValue.NewString(GameplayLootReadiness.Check(Field(view,"width",100,16384),Field(view,"height",100,16384),live.ClientSize,lootOptions,bags,selectiveLoot!=null && !String.IsNullOrEmpty(selectiveLoot.ActiveKey)));
                }catch(InvalidOperationException e){sink.Check();return DynValue.NewString("Container setup unavailable: "+e.Message);}
            }
            if(action=="sortLoot") {
                var live=sink as IWindowActionSink;var containers=client as IContainerData;var containerUi=client as IContainerUiData;var world=client as IWorldData;
                if(SortOptions==null || live==null || containers==null || containerUi==null || world==null)throw new InvalidOperationException("Sorting requires an assigned configuration and LIVE client.");
                if(lootSorter==null)lootSorter=new LootSortSession(SortOptions,containers,containerUi.ContainerUi,live,log);
                var origin=client.Player();
                Func<bool> valid=delegate {
                    sink.Check();var p=client.Player();
                    if(p.Walking || p.X!=origin.X || p.Y!=origin.Y || p.Z!=origin.Z || p.Health<origin.Health || p.MaxHealth<=0 || p.Health*100/p.MaxHealth<40)return false;
                    foreach(var c in world.World().Creatures)if(c.Kind=="monster" && !c.Removed && c.HealthPercent>0 && c.Z==p.Z && Math.Max(Math.Abs(c.X-p.X),Math.Abs(c.Y-p.Y))<=2)return false;
                    return true;
                };
                return DynValue.NewString(lootSorter.Tick(worldClock.ElapsedMilliseconds,valid,token));
            }
            if(action=="containers") {
                var containers=client as IContainerData; if(containers==null) throw new InvalidOperationException("Container data unavailable");
                var list=new Table(script); int at=0;
                foreach(var c in containers.Containers()) {
                    var t=new Table(script); Set(t,"id",c.Id); Set(t,"name",c.Name); Set(t,"instance",c.Instance); Set(t,"itemId",c.ItemId); Set(t,"capacity",c.Capacity); Set(t,"firstIndex",c.FirstIndex); Set(t,"totalSize",c.TotalSize);
                    var items=new Table(script); foreach(var item in c.Items) {var i=new Table(script); Set(i,"id",item.Id); Set(i,"count",item.Count); Set(i,"slot",item.Slot); Set(i,"instance",item.Instance); Set(i,"container",item.Container); items.Set(item.Slot+1,DynValue.NewTable(i));}
                    t.Set("items",DynValue.NewTable(items)); list.Set(++at,DynValue.NewTable(t));
                }
                return DynValue.NewTable(list);
            }
            if (action == "step") {
                SettleCorpseInput(token);
                var stepper = worldStepper ?? (worldStepper=new PositionStepper(client,sink,delegate {return worldClock.ElapsedMilliseconds;},delegate(int ms,CancellationToken ct){ActionWaitScope.Wait(ms,ct,"movement acknowledgement / walking settlement");}));
                stepper.HealthCheck=null;stepper.RecoveryPending=null;
                if(ResponsePacing!=null&&ResponsePacing.Enabled){stepper.ResponseObserved=delegate(long elapsed,bool success){ResponsePacing.Record("Movement",elapsed,success);};stepper.PollInterval=delegate{return ResponsePacing.MovementPollMs;};}
                if(healing!=null || healthPotion!=null || manaPotion!=null)stepper.HealthCheck=CheckVitals;
                if (healing != null || healthPotion!=null) {
                    stepper.RecoveryPending=delegate(PlayerSnapshot p) { return RecoveryPending(p,Number(args,3,1,100)); };
                }
                string direction=Text(args,2);
                bool stairs=args.Get(4).Type==DataType.Boolean && args.Get(4).Boolean;
                bool explicitRouteDiagonal=args.Get(5).Type==DataType.Boolean && args.Get(5).Boolean;
                bool requestedDiagonal=direction=="UP_LEFT" || direction=="UP_RIGHT" || direction=="DOWN_LEFT" || direction=="DOWN_RIGHT";
                if(explicitRouteDiagonal && !requestedDiagonal) throw new InvalidOperationException("Explicit route diagonal requires a diagonal direction.");
                var expected=plannedPosition;
                if (direction=="F2") {
                    if (!stairs || expected==null) throw new InvalidOperationException("F2 requires a planned floor transition.");
                    sink.Check(); var p=client.Player();
                    CheckVitals(p,token);
                    if (p.Walking || p.X!=expected.X || p.Y!=expected.Y || p.Z!=expected.Z || p.MaxHealth<=0 || p.Health*100/p.MaxHealth<Number(args,3,1,100) || (healing!=null && healing.BlocksSpells)) return DynValue.False;
                    sink.Key("F2",15,token); return DynValue.True;
                }
                PlayerSnapshot mapBlockedFrom=null;
                uint pursuitId=args.Get(8).Type==DataType.Number?(uint)args.Get(8).Number:0;
                bool extended=false;
                stepper.RouteStillClear=null;
                if(!stairs && !requestedDiagonal && !args.Get(6).Boolean && args.Get(7).Type==DataType.Boolean &&
                    args.Get(7).Boolean && client is IWorldData && client is IMapData) {
                    stepper.RouteStillClear=delegate {
                        extended=true;
                        return QuietRoute(((IWorldData)client).World());
                    };
                }
                stepper.CanStep=delegate(PlayerSnapshot p) {
                    if (healing!=null && healing.BlocksMovement) return false;
                    if (expected!=null && (p.X!=expected.X || p.Y!=expected.Y || p.Z!=expected.Z)) return false;
                    var stepMap=client as IMapData; var stepWorld=client as IWorldData;
                    if (stepMap==null || stepWorld==null) return true;
                    bool diagonal=requestedDiagonal;
                    int dx=direction=="RIGHT" || direction=="UP_RIGHT" || direction=="DOWN_RIGHT" ? 1 : direction=="LEFT" || direction=="UP_LEFT" || direction=="DOWN_LEFT" ? -1 : 0;
                    int dy=direction=="DOWN" || direction=="DOWN_LEFT" || direction=="DOWN_RIGHT" ? 1 : direction=="UP" || direction=="UP_LEFT" || direction=="UP_RIGHT" ? -1 : 0;
                    int x=p.X+dx;
                    int y=p.Y+dy;
                    var destination=stepMap.Tile(x,y,p.Z);
                    bool emergencyLava=args.Get(6).Type==DataType.Boolean && args.Get(6).Boolean;
                    if(GroundHazards.EmergencyOnly(destination) && !emergencyLava){mapBlockedFrom=p;return false;}
                    if(stairs)return true;
                    if (!destination.Walkable) { mapBlockedFrom=p; return false; }
                    // Automatic pathfinding remains conservative around
                    // corners. An explicit recorded diagonal is an opt-in
                    // action for diagonal chokes: only its real destination
                    // has to be walkable and unoccupied.
                    if (diagonal && !explicitRouteDiagonal && (!stepMap.Tile(p.X+dx,p.Y,p.Z).Walkable || !stepMap.Tile(p.X,p.Y+dy,p.Z).Walkable)) { mapBlockedFrom=p; return false; }
                    var freshWorld=stepWorld.World();
                    if(pursuitId!=0 && !PursuitUnchanged(lastCombatObservation,freshWorld,pursuitId))return false;
                    if(extended && !QuietRoute(freshWorld))return false;
                    foreach (var c in freshWorld.Creatures)
                        if (!c.Removed && c.HealthPercent>0 && c.Kind!="self" && c.Z==p.Z &&
                            ((c.X==x && c.Y==y) || (diagonal && !explicitRouteDiagonal && ((c.X==p.X+dx && c.Y==p.Y) || (c.X==p.X && c.Y==p.Y+dy))))) { mapBlockedFrom=p; return false; }
                    return true;
                };
                // Recheck threats every 25 ms even when retaining a straight route step.
                bool advanced=stepper.Step(direction, Number(args, 3, 1, 100), token, true, !stairs ? 25 : 0);
                if(stepper.MovementTimedOut && worldClock.ElapsedMilliseconds>=movementTimeoutReportAt) {
                    movementTimeoutReportAt=worldClock.ElapsedMilliseconds+3000;
                    log("Movement timeout: Clientbewegung wurde nicht bestaetigt; Jagd bleibt aktiv und plant den Schritt neu.");
                }
                if(!stairs && stepper.NoProgressFrom!=null) {
                    failedStepFrom=stepper.NoProgressFrom;failedStepKey=direction;failedStepTimeout=stepper.MovementTimedOut;failedStepSequence++;
                } else if(!stairs && !advanced && mapBlockedFrom!=null) {
                    // Surface a fresh native pre-step rejection to Lua just
                    // like a sent key that produced no movement. This keeps
                    // route planning from retrying the same blocked field or
                    // occupied tile on every snapshot.
                    failedStepFrom=mapBlockedFrom;failedStepKey=direction;failedStepTimeout=false;failedStepSequence++;
                }
                return DynValue.NewBoolean(advanced);
            }
            if (action == "ropeUp") {
                sink.Check();CheckVitals(token);
                if(healing!=null&&(healing.BlocksMovement||healing.BlocksSpells))return DynValue.False;
                bool sent;string failure=null;
                int minimumHealth=Math.Max(recoveryThreshold,Number(args,3,1,100));
                if(healing!=null)minimumHealth=Math.Max(minimumHealth,healing.ThresholdPercent);
                try {sent=routeToolInput.Use(client,sink,Number(args,2,1,65535),plannedPosition,minimumHealth,token);}
                catch(PlayerSafetyException){throw;}
                catch(InvalidOperationException error){sink.Check();sent=false;failure=error.Message;}
                if(sent)log("Route: rope/tool activated and hole clicked; waiting for the observed floor change.");
                else if(worldClock.ElapsedMilliseconds>=nextRouteToolLog){nextRouteToolLog=worldClock.ElapsedMilliseconds+3000;log("Route: "+(failure??routeToolInput.LastFailure));}
                return DynValue.NewBoolean(sent);
            }
            if (action == "rightClickPlayer") {
                var live = sink as IWindowActionSink;
                var ground = client as IGroundUiData;
                if (live == null || ground == null) throw new InvalidOperationException("Rechtsklick auf das Charakterfeld benoetigt die lesbare Spielfeld-UI.");
                try {
                    sink.Check();
                    var p = client.Player();
                    CheckVitals(p, token);
                    if (p.Walking || p.MaxHealth <= 0 || p.Health * 100 / p.MaxHealth < recoveryThreshold || (healing != null && healing.BlocksMovement)) return DynValue.False;
                    var point = ClientUiTargets.PlayerCentre(ground.GroundUi(), live.ClientSize);
                    sink.Click(point.X, point.Y, "right", token);
                    log("Route: Rechtsklick auf aktuelle Charakterposition gesendet.");
                    ActionWaitScope.Wait(30,token,"route player right-click settle");
                    return DynValue.True;
                } catch (PlayerSafetyException) { throw; }
                catch (InvalidOperationException e) {
                    sink.Check();
                    log("Route: Rechtsklick-hoch wartet auf gueltige Spielfeld-UI: " + e.Message);
                    return DynValue.False;
                }
            }
            var data = client as IWorldData; var map = client as IMapData;
            if (data == null || map == null) throw new InvalidOperationException("This client adapter does not support world and map data.");
            if(action=="combatWait") {
                var baseline=lastCombatObservation;
                var reason=WaitReason(args);
                FastTargeting.ObserveWait(Number(args,2,0,2000),baseline,delegate {
                    WorldSnapshot observed;
                    using(Measure("Read","combatWait world observation"))observed=data.World();
                    if(baseline==null || observed.Player.Health!=baseline.Player.Health ||
                        observed.Player.MaxHealth!=baseline.Player.MaxHealth || observed.Player.Walking!=baseline.Player.Walking)
                        CheckVitals(observed.Player,token);
                    return observed;
                },delegate{sink.Check();CheckVitals(token);},delegate{return worldClock.ElapsedMilliseconds;},
                    delegate(int ms,CancellationToken ct){ActionWaitScope.Wait(ms,ct,reason);},token);
                return DynValue.Nil;
            }
            if(action=="acquireTarget") {
                if(!PreciseTargeting)throw new InvalidOperationException("Fast targeting requires virtual combat mode.");
                var wanted=args.Get(2).Table;if(wanted==null)throw new ArgumentException("Target required.");
                var raw=wanted.Get("id");if(raw.Type!=DataType.Number||raw.Number<1||raw.Number>UInt32.MaxValue||Math.Floor(raw.Number)!=raw.Number)throw new ArgumentException("Invalid target ID.");
                uint id=(uint)raw.Number;var allowed=new System.Collections.Generic.HashSet<uint> {id};var list=args.Get(5).Table;
                if(list!=null)foreach(var value in list.Values){if(value.Type!=DataType.Number||value.Number<1||value.Number>UInt32.MaxValue||Math.Floor(value.Number)!=value.Number||allowed.Count>=128)throw new ArgumentException("Invalid eligible target list.");allowed.Add((uint)value.Number);}
                if(args.Get(6).Type==DataType.Boolean && args.Get(6).Boolean) {
                    if(pendingTargetSelection.Active)return DynValue.False;
                    sink.Check();token.ThrowIfCancellationRequested();
                    var snapshot=data.World();CheckVitals(snapshot.Player,token);
                    if(snapshot.Player.Health*100<snapshot.Player.MaxHealth*recoveryThreshold ||
                        (healing!=null && (healing.BlocksMovement || healing.BlocksSpells)))return DynValue.False;
                    if(FastTargeting.CanAttackOnPass(snapshot,map,id,wanted.Get("name").String))
                        sink.Key("SPACE",15,token);
                    // The next observation owns confirmation. No retry or click fallback.
                    return DynValue.False;
                }
                if(pendingTargetSelection.Active) {
                    sink.Check();token.ThrowIfCancellationRequested();var current=data.World();CheckVitals(current.Player,token);
                    if(pendingTargetSelection.Wait(id,wanted.Get("name").String,Field(wanted,"z",0,15),current,worldClock.ElapsedMilliseconds,log))return DynValue.True;
                }
                long acquisitionStarted=worldClock.ElapsedMilliseconds;
                uint selected=FastTargeting.Try(data,map,sink,id,wanted.Get("name").String,Number(args,4,0,8),allowed,delegate{return worldClock.ElapsedMilliseconds;},Wait,token,
                    delegate(PlayerSnapshot player) {
                        CheckVitals(player,token);
                        return player.Health*100/player.MaxHealth>=recoveryThreshold && (healing==null || !healing.BlocksMovement && !healing.BlocksSpells);
                    },ResponsePacing==null||!ResponsePacing.Enabled?null:(Action<long,bool>)delegate(long elapsed,bool success){ResponsePacing.Record("Target",elapsed,success);});
                if(selected!=0){log("Fast target confirmed: "+selected+"; keyboard acquisition in "+(worldClock.ElapsedMilliseconds-acquisitionStarted)+" ms.");return DynValue.NewNumber(selected);}
                return WorldAction("selectTarget",args,script,token);
            }
            if(action=="selectTarget") {
                try {
                var wanted=args.Get(2).Table;var view=args.Get(3).Table;var live=sink as IWindowActionSink;
                var ground=client as IGroundUiData;
                if(!PreciseTargeting||wanted==null||view==null||live==null||ground==null||!VerifiedInput.Available(sink))throw new InvalidOperationException("Exact target selection needs virtual input mode, verified map UI and an F6 view.");
                var raw=wanted.Get("id");if(raw.Type!=DataType.Number||raw.Number<1||raw.Number>UInt32.MaxValue||Math.Floor(raw.Number)!=raw.Number)throw new ArgumentException("Invalid target ID.");
                uint id=(uint)raw.Number;string name=wanted.Get("name").String;int x=Field(wanted,"x",0,65534),y=Field(wanted,"y",0,65534),z=Field(wanted,"z",0,15);
                int width=Field(view,"width",100,16384),height=Field(view,"height",100,16384),cx=Field(view,"cx",0,width-1),cy=Field(view,"cy",0,height-1),step=Field(view,"step",8,200),range=Number(args,4,0,8);
                if(live.ClientSize.Width!=width||live.ClientSize.Height!=height)throw new InvalidOperationException("Recalibrate F6 for exact targeting: saved view "+width+"x"+height+", selected client "+live.ClientSize.Width+"x"+live.ClientSize.Height+". Keep the game window at its calibrated size.");
                sink.Check();token.ThrowIfCancellationRequested();var fresh=data.World();var origin=fresh.Player;var target=TargetSelection.Current(fresh,id,name,z);
                if(target!=null){x=target.X;y=target.Y;}
                CheckVitals(origin,token);
                if(target==null||origin.Walking||origin.MaxHealth<=0||origin.Health*100/origin.MaxHealth<recoveryThreshold||(healing!=null&&(healing.BlocksMovement||healing.BlocksSpells))||!TargetSelection.ClearSight(map,origin,target)||(range>0&&Math.Max(Math.Abs(x-origin.X),Math.Abs(y-origin.Y))>range))return DynValue.False;
                if(pendingTargetSelection.Wait(id,name,z,fresh,worldClock.ElapsedMilliseconds,log))return DynValue.True;
                if(fresh.TargetId==id)return DynValue.True; // Same-creature attack can toggle it off.
                var tree=ground.GroundUi();var mapWidget=ClientUiTargets.GameMap(tree,live.ClientSize);var mapBounds=mapWidget.PaddingBounds;long mapAddress=mapWidget.Address;
                var centre=new System.Drawing.Point(mapBounds.Left+mapBounds.Width/2,mapBounds.Top+mapBounds.Height/2);
                var point=new System.Drawing.Point(centre.X+(x-origin.X)*step,centre.Y+(y-origin.Y)*step);
                if(point.X<0||point.Y<0||point.X>=width||point.Y>=height)return DynValue.False;
                Func<UiWidgetSnapshot,bool> validTree=root=>{
                    var panel=ClientUiTargets.GameMap(root,live.ClientSize);var area=panel.PaddingBounds;area.Inflate(-4,-4);
                    return panel.Address==mapAddress&&panel.PaddingBounds==mapBounds&&new System.Drawing.Point(panel.PaddingBounds.Left+panel.PaddingBounds.Width/2,panel.PaddingBounds.Top+panel.PaddingBounds.Height/2)==centre&&area.Contains(point)&&root.Hit(point)==panel;
                };
                Func<bool> uiValid=delegate {
                    return validTree(ground.GroundUi());
                };
                if(!validTree(tree)){log("Target selection deferred: map target is covered or outside the map.");return DynValue.False;}
                try {
                    bool beforePress=true;
                    VerifiedInput.Send(sink,point,VerifiedClickKind.TargetAttack,delegate {
                        if(!uiValid())throw new InputTargetChangedException("Map target became covered or moved before selection.",null);
                        var current=data.World();var player=current.Player;var entity=TargetSelection.Find(current,id,name,x,y,z);
                        PlayerSafety.RequireAlive(player);
                        if(entity==null||player.Walking||player.X!=origin.X||player.Y!=origin.Y||player.Z!=origin.Z||(beforePress&&current.TargetId==id)||
                            player.MaxHealth<=0||player.Health*100/player.MaxHealth<recoveryThreshold||
                            (healing!=null&&(healing.BlocksMovement||healing.BlocksSpells))||!TargetSelection.ClearSight(map,player,entity))
                            throw new InputTargetChangedException("Target/player changed or line of sight became blocked before selection.",null);
                        beforePress=false;
                    },token);
                }catch(PlayerSafetyException){throw;}
                catch(InvalidOperationException e){sink.Check();log("Target selection deferred: "+e.Message);return DynValue.False;}
                pendingTargetSelection.Sent(id,name,worldClock.ElapsedMilliseconds);
                log("Exact target click sent: "+name+" ("+id+"); awaiting selected-ID confirmation.");return DynValue.True;
                }catch(PlayerSafetyException){throw;}
                catch(InvalidOperationException e){sink.Check();log("Target selection deferred: "+e.Message);return DynValue.False;}
            }
            if(action=="cancelLoot") {
                SettleCorpseInput(token);
                bool complete=selectiveLoot==null;
                try {if(selectiveLoot!=null)complete=selectiveLoot.Cancel(worldClock.ElapsedMilliseconds,token);}
                catch(PlayerSafetyException){throw;}
                catch(InvalidOperationException e){sink.Check();log("Loot cleanup pending: "+e.Message+"; the owned transaction remains active for a safe retry.");complete=false;}
                return DynValue.NewBoolean(complete);
            }
            if (action == "tile") return DynValue.NewTable(TileTable(script, map.Tile(Number(args, 2, 0, 65534), Number(args, 3, 0, 65534), Number(args, 4, 0, 15))));
            if (action == "moveCorpse") return MoveCorpse(args,data,map,token);
            var corpseArg=action=="loot" ? args.Get(2).Table : null;
            // A rune may have run between the Lua decision and dispatch.
            // Do not advance or clear an owned transfer while healing settles.
            if(corpseArg!=null && healing!=null) {
                var vitals=client.Player();
                CheckVitals(vitals,token);
                if(healing.BlocksMovement || vitals.Health*100/vitals.MaxHealth<recoveryThreshold)
                    return DynValue.NewString("healing-pause");
            }
            bool specialCorpse=corpseArg!=null && ((corpseArg.Get("novelMonster").Type==DataType.Boolean && corpseArg.Get("novelMonster").Boolean) ||
                (corpseArg.Get("lootPriority").Type==DataType.Boolean && corpseArg.Get("lootPriority").Boolean));
            bool specialOnlyLoot=lootOptions!=null && !lootOptions.Enabled && lootOptions.SpecialLootWhenGoldOnly && specialCorpse;
            bool onPass=action=="loot" && args.Get(4).Type==DataType.Boolean && args.Get(4).Boolean;
            int passGap=onPass ? Number(args,5,1,6) : 0;
            bool movingRightClick=onPass&&args.Get(9).Type==DataType.Boolean&&args.Get(9).Boolean;
            if(movingRightClick&&(lootOptions==null||!lootOptions.Enabled)&&!specialOnlyLoot)return MovingCorpseRightClick(args,data,map,token,passGap);
            if(onPass && ((lootOptions!=null && lootOptions.Enabled) || !SettlePassLoot(token))) return DynValue.False;
            if(action=="loot" && lootOptions!=null && (lootOptions.Enabled || specialOnlyLoot)) {
                if(selectiveLoot!=null && selectiveLoot.ActiveKey!="" && worldClock.ElapsedMilliseconds<corpseInputReadyAt)return DynValue.NewString("pending");
                if(selectiveLoot==null) {
                    var lootSink=sink as IWindowActionSink;var nativeClient=client as ClientData;
                    if(nativeClient!=null)lootSink=new ContainerLootSink(lootSink,nativeClient.ContainerUi,lootOptions);
                    var corpseFood=new System.Collections.Generic.Dictionary<int,string>();int corpseFoodInterval=60000;
                    bool eatCorpseFood=args.Get(7).Type==DataType.Boolean && args.Get(7).Boolean;
                    if(eatCorpseFood) {
                        try {
                            corpseFood=FoodController.ResolveIds(client as IItemNameData,Text(args,6));
                            corpseFoodInterval=Number(args,8,10000,3600000);
                            if(corpseFood.Count==0)log("Loot-Food deaktiviert: Keiner der konfigurierten Itemnamen wurde im Client erkannt.");
                            else log("Loot food directly from corpses: "+String.Join(", ",new System.Collections.Generic.HashSet<string>(corpseFood.Values))+".");
                        } catch(Exception e) {log("Loot-Food deaktiviert: "+e.Message);corpseFood.Clear();}
                    }
                    selectiveLoot=new SelectiveLootSession(lootOptions,client as IContainerData,lootSink,log,corpseFood,corpseFoodInterval);
                    if(ResponsePacing!=null&&ResponsePacing.Enabled)selectiveLoot.ResponseObserved=ResponsePacing.Record;
                }
                var c=corpseArg; if(c==null) throw new ArgumentException("Corpse required");
                int x=Field(c,"x",0,65534),y=Field(c,"y",0,65534),z=Field(c,"z",0,15),id=Field(c,"id",1,65535);
                var instance=c.Get("instance"); if(instance.Type!=DataType.String) throw new ArgumentException("Corpse identity required");
                Func<bool> valid=delegate {
                    sink.Check();token.ThrowIfCancellationRequested();var p=client.Player();
                    if(p.Walking)return CorpseDeferred(c,"player is still walking");
                    if(p.Z!=z || Math.Max(Math.Abs(p.X-x),Math.Abs(p.Y-y))>1)return CorpseDeferred(c,"corpse is no longer in loot range on the same floor");
                    if(p.MaxHealth<=0 || p.Health*100/p.MaxHealth<recoveryThreshold || (healing!=null && healing.BlocksMovement))return CorpseDeferred(c,"healing or HP recovery has priority");
                    var tile=map.Tile(x,y,z);
                    bool ground=AccessibleCorpse(tile,id,instance.String,false);
                    // Opening a container can recreate only the ground object's
                    // native address. Once the exact source window is owned,
                    // accept the same accessible type at the same tile while
                    // retaining all player, cover and container-root guards.
                    if(!ground && selectiveLoot!=null && selectiveLoot.HasOpenedSource)ground=AccessibleCorpseType(tile,id);
                    var liveWorld=data.World();
                    if(!ground)return CorpseDeferred(c,"corpse identity or exposed top item changed");
                    if(CorpseCovered(liveWorld,x,y,z,true))return CorpseDeferred(c,"a creature covers the corpse tile");
                    if(GameplayCorpseThreat(liveWorld,c))return CorpseDeferred(c,"a nearby threat blocks the corpse interaction");
                    Set(c,"nativeBlockReason","");return true;
                };
                try {
                    string corpseKey=x+":"+y+":"+z+":"+id+":"+instance.String;
                    var nativeKey=c.Get("lootNativeKey");
                    if(nativeKey.Type==DataType.String && nativeKey.String==selectiveLoot.ActiveKey &&
                        nativeKey.String.StartsWith(x+":"+y+":"+z+":"+id+":",StringComparison.Ordinal))corpseKey=nativeKey.String;
                    var result=selectiveLoot.Tick(corpseKey,id,worldClock.ElapsedMilliseconds,delegate {return WorldAction("lootOpen",args,script,token).Boolean;},valid,token,c.Get("targetName").Type==DataType.String ? c.Get("targetName").String : null);
                    if(selectiveLoot.BasicLootKey==corpseKey)Set(c,"basicLootSent",true);
                    if(!String.IsNullOrWhiteSpace(selectiveLoot.RelevantItems))Set(c,"lootAlertItems",selectiveLoot.RelevantItems);
                    RememberOpenedCorpse();return DynValue.NewString(result);
                }
                catch(PlayerSafetyException) {throw;}
                catch(InvalidOperationException e) {
                    sink.Check(); // Preserve focus/pause failures; a bad loot endpoint alone must not end the hunt.
                    log("Loot pending: "+e.Message+" Check window assignments and visible slots; close the corpse manually if needed.");selectiveLoot=null;return DynValue.NewString("deferred");
                }
            }
            if (action == "skin" || action == "loot" || action == "lootStack" || action=="lootOpen")
            {
                if (action=="skin" && skinEnabled!=null && !skinEnabled()) return DynValue.False;
                if (healing!=null && healing.BlocksMovement) return DynValue.False;
                var corpse = args.Get(2).Table; var view = args.Get(3).Table;
                if (corpse == null || view == null) throw new ArgumentException("Corpse and calibrated view required.");
                Set(corpse,"nativeBlockReason","");
                int x = Field(corpse, "x", 0, 65534), y = Field(corpse, "y", 0, 65534), z = Field(corpse, "z", 0, 15), id = Field(corpse, "id", 1, 65535);
                var instance = corpse.Get("instance"); if (instance.Type != DataType.String) throw new ArgumentException("Corpse identity required.");
                bool skin = action == "skin";
                string key = skin ? Text(args, 4) : null; if (skin) Native.ParseKey(key);
                var live = sink as IWindowActionSink;
                if (live == null) throw new InvalidOperationException("Corpse input requires LIVE; DATEN only reads data.");
                int width = Field(view, "width", 100, 16384), height = Field(view, "height", 100, 16384);
                int cx = Field(view, "cx", 0, width - 1), cy = Field(view, "cy", 0, height - 1), step = Field(view, "step", 8, 200);
                if (live.ClientSize.Width != width || live.ClientSize.Height != height) throw new InvalidOperationException("Recalibrate F6: saved view "+width+"x"+height+", selected client "+live.ClientSize.Width+"x"+live.ClientSize.Height+". Keep the game window at its calibrated size.");
                SettleCorpseInput(token);
                var player = client.Player();
                if(healing!=null && healing.BlocksMovement)return DynValue.NewBoolean(CorpseDeferred(corpse,"healing has priority"));
                if(player.Walking)return DynValue.NewBoolean(CorpseDeferred(corpse,"player is still walking"));
                if(player.Z!=z || Math.Max(Math.Abs(player.X-x),Math.Abs(player.Y-y))>1)return DynValue.NewBoolean(CorpseDeferred(corpse,"corpse is no longer in gesture range on the same floor"));
                if(skin&&player.X==x&&player.Y==y)return DynValue.NewBoolean(CorpseDeferred(corpse,"skin tool cannot target the player's own tile"));
                // The movement flag must be settled; recheck position immediately
                // before projecting instead of sleeping after every corpse action.
                var settled = client.Player();
                if (settled.Walking || player.X != settled.X || player.Y != settled.Y || player.Z != settled.Z) return DynValue.NewBoolean(CorpseDeferred(corpse,"player position changed before corpse projection"));
                if(!AccessibleCorpse(map.Tile(x,y,z),id,instance.String,action=="lootStack"))return DynValue.NewBoolean(CorpseDeferred(corpse,"corpse identity or exposed top item changed"));
                if(CorpseCovered(data.World(),x,y,z,!skin))return DynValue.NewBoolean(CorpseDeferred(corpse,"a creature covers the corpse tile"));
                int px = cx + (x - player.X) * step, py = cy + (y - player.Y) * step;
                if (px < 0 || py < 0 || px >= width || py >= height) throw new InvalidOperationException("Projected corpse lies outside the client.");
                bool useCursor = false;
                try
                {
                    if (skin) { useCursor = true;var skinInput=sink as ISkinActivationSink;if(skinInput!=null)skinInput.ActivateSkin(key,15,token);else sink.Key(key,15,token);ActionWaitScope.Wait(VirtualLootTiming.Arm(ExperimentalLootSpeed),token,"skin tool arming"); }
                    sink.Check(); settled = client.Player();
                    if (settled.Walking || player.X != settled.X || player.Y != settled.Y || player.Z != settled.Z) return DynValue.NewBoolean(CorpseDeferred(corpse,"player position changed at the final gesture guard"));
                    if (!AccessibleCorpse(map.Tile(x,y,z),id,instance.String,action=="lootStack")) return DynValue.NewBoolean(CorpseDeferred(corpse,"corpse changed at the final gesture guard"));
                    var finalWorld=data.World();
                    if(CorpseCovered(finalWorld,x,y,z,!skin))return DynValue.NewBoolean(CorpseDeferred(corpse,"a creature covers the corpse at the final gesture guard"));
                    if(GameplayCorpseThreat(finalWorld,args.Get(2).Table))return DynValue.NewBoolean(CorpseDeferred(corpse,"a nearby threat blocks the final corpse interaction"));
                    if(onPass && (PassLootThreat(finalWorld,settled,passGap) || settled.MaxHealth<=0 || settled.Health*100/settled.MaxHealth<recoveryThreshold))return DynValue.NewBoolean(CorpseDeferred(corpse,"pass-loot distance or HP guard rejected the interaction"));
                    var lootClick=sink as ILootClickSink;
                    if(!skin && lootClick!=null) lootClick.LootClick(px,py,token);
                    else sink.Click(px, py, skin ? "left" : "right", token);
                    // A completed use click consumes the cursor. ESC here would also cancel combat.
                    useCursor = false;
                    // Reserve the same 100 ms before another ground gesture or
                    // movement, but let the planner, spells and healing run now.
                    // This deadline is not a loot acknowledgement.
                    if(!skin)corpseInputReadyAt=worldClock.ElapsedMilliseconds+VirtualLootTiming.CorpseGap(CurrentLootSpeed);
                    log((action=="lootStack" ? "Stack top-item right-click (result unverified)" : skin ? "Skin input" : "Loot right-click") + " sent: " + x + "," + y + "," + z + " (item " + id + ")."+(onPass ? " [on pass]" : ""));
                    return DynValue.True;
                }
                finally { if (useCursor) live.TryCancelWalk(); }
            }
            Exception readError = null;
            for (int attempt = 0; attempt < 3; attempt++)
            {
            token.ThrowIfCancellationRequested(); sink.Check();
            try
            {
            long observationStarted=worldClock.ElapsedMilliseconds;
            var world = data.World(); var p = world.Player;
            var state = new Table(script); var playerTable = Position(script, p.X, p.Y, p.Z);
            if (skinEnabled!=null) Set(state,"skinEnabled",skinEnabled());
            Set(state,"passLootEnabled",lootOptions==null || !lootOptions.Enabled);
            Set(state,"lootOwner",selectiveLoot==null ? "" : selectiveLoot.ActiveKey);
            Set(state,"lootPhase",selectiveLoot==null ? "Idle" : selectiveLoot.ActivePhase);
            if(selectedLootReadiness==null)selectedLootReadiness=new SelectedLootReadiness(lootOptions,client as IContainerData);
            SelectedLootDestinationStatus lootReadiness;
            using(Measure("Read","selected loot destination readiness"))lootReadiness=selectedLootReadiness.Check(worldClock.ElapsedMilliseconds,selectiveLoot!=null&&selectiveLoot.ActiveKey!="");
            Set(state,"selectedLootReady",lootReadiness.Ready);Set(state,"selectedLootBlockedReason",lootReadiness.Reason??"");
            Set(state,"lootAgeMs",selectiveLoot==null ? 0 : selectiveLoot.Age(worldClock.ElapsedMilliseconds));
            Set(state,"corpseInputReadyInMs",Math.Max(0,corpseInputReadyAt-worldClock.ElapsedMilliseconds));
            Set(state,"lootPollMs",VirtualLootTiming.Poll(CurrentLootSpeed));
            Set(state,"preciseTargeting",PreciseTargeting);
            Set(state,"healingEnabled",healing!=null||healthPotion!=null);
            if(DefensivePositioning!=null)Set(state,"defensivePositioning",DefensivePositioning());
            if (kiteDistance!=null) Set(state,"kiteDistance",Math.Max(2,Math.Min(6,kiteDistance())));
            CheckVitals(p,token);
            Set(state, "healingBlocksSpells", healing != null && healing.BlocksSpells);
            Set(state, "healingBlocksMovement", healing != null && healing.BlocksMovement);
            Set(state, "healingRecoveryPending", RecoveryPending(p,recoveryThreshold));
            Set(playerTable, "name", p.Name); Set(playerTable, "health", p.Health); Set(playerTable, "maxHealth", p.MaxHealth);
            Set(playerTable, "mana", p.Mana); Set(playerTable, "maxMana", p.MaxMana);
            Set(playerTable, "walking", p.Walking);
            state.Set("player", DynValue.NewTable(playerTable)); Set(state, "targetId", world.TargetId);
            var creatures = new Table(script); int index = 0;
            EnsureCorpseTypes();
            foreach (var c in world.Creatures)
            {
                var value = Position(script, c.X, c.Y, c.Z); Set(value, "id", c.Id); Set(value, "name", c.Name); Set(value, "kind", c.Kind);
                Set(value, "healthPercent", c.HealthPercent); Set(value, "removed", c.Removed);
                if(c.Kind=="monster" && lootOptions!=null && lootOptions.IsNovelMonster(c.Name)) {
                    Set(value,"novelMonster",true);
                    if(lootOptions.Enabled || lootOptions.SpecialLootWhenGoldOnly)Set(value,"lootPriority",true);
                }
                creatures.Set(++index, DynValue.NewTable(value));
            }
            state.Set("creatures", DynValue.NewTable(creatures));
            var tiles = new Table(script); index = 0;
            int nearbyRadius=args.Get(2).Type==DataType.Number?Number(args,2,-1,8):-1;int quietRadius=args.Get(3).Type==DataType.Number?Number(args,3,0,8):0;if(quietRadius>0){if(p.Walking)nearbyRadius=0;foreach(var enemy in world.Creatures)if(enemy.Kind=="monster"&&!enemy.Removed&&enemy.HealthPercent>0&&enemy.Z==p.Z&&Math.Max(Math.Abs(enemy.X-p.X),Math.Abs(enemy.Y-p.Y))<=quietRadius){nearbyRadius=0;break;}}int readX=nearbyRadius<0?WorldReadArea.RadiusX:nearbyRadius,readY=nearbyRadius<0?WorldReadArea.RadiusY:nearbyRadius;
            var batch=map as IMapObservationData;
            if(batch!=null) {
                foreach(var tile in batch.ReadArea(Math.Max(0,p.X-readX),Math.Max(0,p.Y-readY),Math.Min(65534,p.X+readX),Math.Min(65534,p.Y+readY),p.Z,token)) {
                    token.ThrowIfCancellationRequested();tiles.Set(++index,DynValue.NewTable(TileTable(script,tile)));
                }
            } else for (int y = Math.Max(0, p.Y - readY); y <= Math.Min(65534, p.Y + readY); y++)
                for (int x = Math.Max(0, p.X - readX); x <= Math.Min(65534, p.X + readX); x++)
                { token.ThrowIfCancellationRequested(); tiles.Set(++index, DynValue.NewTable(TileTable(script, map.Tile(x, y, p.Z)))); }
            var check = client.Player();
            // Vitals remain actionable even when movement invalidates the map.
            // In particular, do not discard a death/critical-HP read on a tile change.
            CheckVitals(check,token);
            // A moving player invalidates this snapshot, but is not a read
            // failure. Retry immediately instead of adding a 50 ms walk gap.
            if (check.X != p.X || check.Y != p.Y || check.Z != p.Z) { token.ThrowIfCancellationRequested(); sink.Check(); continue; }
            // Map reads take time: use the latest animation state for this
            // unchanged tile instead of planning from the earlier walking flag.
            p.Walking=check.Walking; Set(playerTable,"walking",check.Walking);
            // Use the final vitals read on this unchanged tile, not the older
            // health/mana captured before map scanning.
            p.Health=check.Health;p.MaxHealth=check.MaxHealth;p.Mana=check.Mana;p.MaxMana=check.MaxMana;
            Set(playerTable,"health",check.Health);Set(playerTable,"maxHealth",check.MaxHealth);Set(playerTable,"mana",check.Mana);Set(playerTable,"maxMana",check.MaxMana);
            Set(state,"healingBlocksSpells",healing!=null&&healing.BlocksSpells);Set(state,"healingBlocksMovement",healing!=null&&healing.BlocksMovement);
            Set(state,"healingRecoveryPending",RecoveryPending(check,recoveryThreshold));
            Set(state,"observedAtMs",worldClock.ElapsedMilliseconds);Set(state,"observationSpanMs",worldClock.ElapsedMilliseconds-observationStarted);
            plannedPosition=p;
            Set(state,"reserveRune",healing!=null && healing.ReserveRune);
            if(healing!=null)Set(state,"sharedCooldownUntil",healing.SharedCooldownUntil);
            if(failedStepFrom!=null) {
                var failed=Position(script,failedStepFrom.X,failedStepFrom.Y,failedStepFrom.Z);
                Set(failed,"key",failedStepKey);Set(failed,"sequence",failedStepSequence);Set(failed,"timeout",failedStepTimeout);
                state.Set("failedStep",DynValue.NewTable(failed));failedStepFrom=null;
            }
            if(learnedCorpseTable==null || learnedCorpseTable.OwnerScript!=script) {
                learnedCorpseTable=new Table(script);
                foreach(var c in lootOptions!=null && lootOptions.LearnedCorpses!=null ? lootOptions.LearnedCorpses : new System.Collections.Generic.List<LearnedCorpse>()) {
                    var entry=new Table(script);Set(entry,"name",c.Monster);Set(entry,"skin",c.Skin);Set(entry,"tool",c.Tool??"");Set(entry,"successor",c.SuccessorId);
                    learnedCorpseTable.Set(c.Id,DynValue.NewTable(entry));
                }
            }
            state.Set("learnedCorpses",DynValue.NewTable(learnedCorpseTable));
            lastCombatObservation=world;
            state.Set("tiles", DynValue.NewTable(tiles)); return DynValue.NewTable(state);
            }
            catch (PlayerSafetyException) { throw; }
            catch (InvalidOperationException e) { readError = e; }
            catch (System.ComponentModel.Win32Exception e) { readError = e; }
            // Creature/tile vectors may change when a monster arrives or becomes a corpse.
            // Discard the entire partial snapshot and retry without sending any input.
            if (attempt < 2) {
                // Terrain instability must not suppress a fresh healing check.
                CheckVitals(client.Player(),token);
                ActionWaitScope.Wait(25,token,"world read retry after unstable snapshot");
            }
            }
            throw new InvalidOperationException("World/map read failed after three attempts: " +
                (readError == null ? "player kept moving during map reads" : readError.Message), readError);
        }
        static bool CorpseCovered(WorldSnapshot world, int x, int y, int z,bool allowSelf=false)
        {
            foreach (var c in world.Creatures)
                if (!c.Removed && c.HealthPercent > 0 && c.X == x && c.Y == y && c.Z == z &&
                    !(allowSelf&&c.Kind=="self"&&c.X==world.Player.X&&c.Y==world.Player.Y&&c.Z==world.Player.Z)) return true;
            return false;
        }
        internal static bool GameplayCorpseThreat(WorldSnapshot world,Table corpse){if(corpse==null)return false;var value=corpse.Get("monsterRadius");if(value.Type!=DataType.Number)return false;int radius=(int)value.Number;if(radius<0||radius>8)throw new ArgumentException("Invalid stationary looter monster radius.");if(radius==0)return false;foreach(var creature in world.Creatures)if(creature.Kind=="monster"&&!creature.Removed&&creature.HealthPercent>0&&creature.Z==world.Player.Z&&Math.Max(Math.Abs(creature.X-world.Player.X),Math.Abs(creature.Y-world.Player.Y))<=radius)return true;return false;}
        DynValue MoveCorpse(Table args,IWorldData data,IMapData map,CancellationToken token)
        {
            SettleCorpseInput(token);
            var c=args.Get(2).Table; var view=args.Get(3).Table; var to=args.Get(4).Table;
            if(c==null || view==null || to==null) throw new ArgumentException("Corpse, view and destination required.");
            int x=Field(c,"x",0,65534),y=Field(c,"y",0,65534),z=Field(c,"z",0,15),id=Field(c,"id",1,65535);
            var instance=c.Get("instance"); if(instance.Type!=DataType.String) throw new ArgumentException("Corpse identity required.");
            int tx=Field(to,"x",0,65534),ty=Field(to,"y",0,65534),tz=Field(to,"z",0,15);
            var live=sink as IWindowActionSink; var drag=sink as IItemDragSink;
            var groundData=client as IGroundUiData;var ground=sink as IVerifiedGroundDragSink;
            if(live==null || drag==null) throw new InvalidOperationException("Moving corpses requires LIVE.");
            if(!drag.CanDrag && (groundData==null || ground==null)) {
                if(!dragBlockedLogged){log(Native.DragBlockedMessage);dragBlockedLogged=true;}
                return DynValue.NewBoolean(false);
            }
            int width=Field(view,"width",100,16384),height=Field(view,"height",100,16384),cx=Field(view,"cx",0,width-1),cy=Field(view,"cy",0,height-1),step=Field(view,"step",8,200);
            if(live.ClientSize.Width!=width || live.ClientSize.Height!=height) throw new InvalidOperationException("Recalibrate F6: saved view "+width+"x"+height+", selected client "+live.ClientSize.Width+"x"+live.ClientSize.Height+". Keep the game window at its calibrated size.");
            Func<bool> validate=delegate {
                sink.Check(); token.ThrowIfCancellationRequested();
                if(groundData!=null && lootOptions!=null && lootOptions.Enabled) {
                    var containers=client as IContainerData;if(containers==null)return false;
                    foreach(var container in containers.Containers())if(container.Id==(selectiveLoot!=null ? selectiveLoot.SourceContainerId : lootOptions.CorpseContainerId))return false;
                }
                var p=client.Player();
                if(p.Walking || p.X!=tx || p.Y!=ty || p.Z!=tz || z!=tz || Math.Max(Math.Abs(x-tx),Math.Abs(y-ty))!=1 || p.MaxHealth<=0 || p.Health*100/p.MaxHealth<recoveryThreshold || (healing!=null && healing.BlocksMovement)) return false;
                var source=map.Tile(x,y,z); bool found=false;int tops=0;
                foreach(var item in source.Items) if(item.DragTop) {tops++;if(item.Id==id && item.Instance==instance.String && (item.Corpse || item.Container))found=true;}
                if(!found || tops!=1 || CorpseCovered(data.World(),x,y,z)) return false;
                var destination=map.Tile(tx,ty,tz);
                if(!destination.Walkable) return false;
                foreach(var item in destination.Items) if(item.Corpse || item.Container) return false;
                foreach(var creature in data.World().Creatures) if(creature.Kind!="self" && !creature.Removed && creature.HealthPercent>0 && creature.X==tx && creature.Y==ty && creature.Z==tz) return false;
                p=client.Player(); return !p.Walking && p.X==tx && p.Y==ty && p.Z==tz;
            };
            var from=new System.Drawing.Point(cx+(x-tx)*step,cy+(y-ty)*step);var toPoint=new System.Drawing.Point(cx,cy);
            bool sent=false;
            try {
                if(groundData!=null && ground!=null) {
                    // Only a completed upper corpse may be separated. A pending
                    // container transfer must finish and close before this path.
                    if(c.Get("looted").Type!=DataType.Boolean || !c.Get("looted").Boolean || c.Get("lootPending").Boolean)return DynValue.False;
                    var guard=new GroundDragCheck(groundData.GroundUi,live.ClientSize,from,toPoint,step);
                    sent=ground.DragGround(from,toPoint,guard,validate,token);
                    if(!sent && guard.Failure!=null)log("Corpse drag deferred: "+guard.Failure);
                } else sent=drag.Drag(from.X,from.Y,cx,cy,validate,token);
            } catch(PlayerSafetyException) {throw;}
            catch(InvalidOperationException e) {
                sink.Check();log("Corpse drag deferred: "+e.Message);return DynValue.False;
            }
            if(sent) log("Corpse drag sent: "+x+","+y+","+z+" -> "+tx+","+ty+","+tz+" (item "+id+"); awaiting map confirmation.");
            return DynValue.NewBoolean(sent);
        }
    }
}
