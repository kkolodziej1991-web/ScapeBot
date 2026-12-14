using System;
using System.Threading;
using System.Drawing;
using System.Collections.Generic;
using System.Diagnostics;

namespace LuaActions
{
    internal sealed class PlayerSafetyException : InvalidOperationException
    {
        public PlayerSafetyException(string message) : base(message) { }
    }
    internal static class PlayerSafety
    {
        internal static void RequireAlive(PlayerSnapshot player)
        {
            if(player==null || Double.IsNaN(player.Health) || Double.IsInfinity(player.Health) ||
                Double.IsNaN(player.MaxHealth) || Double.IsInfinity(player.MaxHealth) ||
                player.MaxHealth<=0 || player.Health<0 || player.Health>player.MaxHealth)
                throw new PlayerSafetyException("Invalid HP data; session stopped before further input.");
            if(player.Health==0)
                throw new PlayerSafetyException("Player is not alive; session stopped. Restart manually after checking the character.");
        }
    }
    internal sealed class ProtectedRuneInputException : InvalidOperationException
    { public ProtectedRuneInputException(string message) : base(message) { } }
    public interface IRuneClickSink
    {
        void RuneClick(int x,int y,string button,CancellationToken token);
    }
    // Applied to every Runner window input, including loot and corpse drags.
    // Calibration is a screen position, not a verified live inventory identity.
    internal sealed class RuneGuardSink : IWindowActionSink,IDiagonalActionSink,IItemDragSink,ILootClickSink,IRuneClickSink,IVerifiedContainerDragSink,IVerifiedGroundDragSink,IVerifiedClickSink,ISkinActivationSink
    {
        readonly IWindowActionSink inner;
        readonly Func<RuneHealingSettings> calibration;
        readonly Action<string> log;
        bool warned;
        public RuneGuardSink(IWindowActionSink inner,Func<RuneHealingSettings> calibration,Action<string> log)
        { this.inner=inner;this.calibration=calibration;this.log=log; }
        public Size ClientSize {get {return inner.ClientSize;}}
        public bool CanDrag {get {var drag=inner as IItemDragSink;return drag!=null && drag.CanDrag;}}
        public void Check() {inner.Check();}
        public bool TryCancelWalk() {return inner.TryCancelWalk();}
        bool Protected(int x,int y) {
            var r=calibration();
            if(r==null) return false;
            if(ClientSize.Width!=r.Width || ClientSize.Height!=r.Height) throw new InvalidOperationException("Rune protection: recalibrate F10 for this window size.");
            return Math.Abs(x-r.RuneX)<=20 && Math.Abs(y-r.RuneY)<=20;
        }
        public void Key(string key,int hold,CancellationToken token) {inner.Key(key,hold,token);}
        public void Chord(string horizontal,string vertical,int hold,CancellationToken token) {
            var diagonal=inner as IDiagonalActionSink;
            if(diagonal==null) throw new InvalidOperationException("Diagonale Bewegung wird von diesem Eingabepfad nicht unterstuetzt.");
            diagonal.Chord(horizontal,vertical,hold,token);
        }
        public void Click(int x,int y,string button,CancellationToken token) {
            if(Protected(x,y)) throw new ProtectedRuneInputException("Non-healing click on protected rune blocked; check F10 and loot calibration.");
            inner.Click(x,y,button,token);
        }
        void CheckRune(int x,int y,string button) {
            var r=calibration();
            if(r==null || (button!="right" && button!="left") ||
                (button=="right" && (x!=r.RuneX || y!=r.RuneY)) || (button=="left" && (x!=r.SelfX || y!=r.SelfY)))
                throw new InvalidOperationException("Rune input does not match the calibrated right-rune / left-self pair.");
            if(button=="left" && Protected(x,y)) throw new InvalidOperationException("Rune target overlaps the protected rune slot; recalibrate F10.");
        }
        public bool CanVerifyClicks {get{return VerifiedInput.Available(inner);}}
        public void ClickVerified(Point point,VerifiedClickKind kind,Action verifyBeforePress,CancellationToken token) {
            Action protect=delegate {
                if(VerifiedInput.IsRune(kind))CheckRune(point.X,point.Y,VerifiedInput.Button(kind));
                else if(Protected(point.X,point.Y))throw new ProtectedRuneInputException("Non-healing click on protected rune blocked; check F10 and loot calibration.");
            };
            protect();
            VerifiedInput.Send(inner,point,kind,delegate {verifyBeforePress();protect();},token);
        }
        void ISkinActivationSink.ActivateSkin(string key,int hold,CancellationToken token) {var skin=inner as ISkinActivationSink;if(skin!=null)skin.ActivateSkin(key,hold,token);else inner.Key(key,hold,token);}
        public void RuneClick(int x,int y,string button,CancellationToken token) {
            CheckRune(x,y,button);
            var timed=inner as IRuneClickSink;
            if(timed!=null) timed.RuneClick(x,y,button,token); else inner.Click(x,y,button,token);
        }
        public void LootClick(int x,int y,CancellationToken token) {
            if(Protected(x,y)) throw new InvalidOperationException("Loot click on protected healing rune blocked; check F10 and loot calibration.");
            var loot=inner as ILootClickSink;
            if(loot!=null) loot.LootClick(x,y,token);else inner.Click(x,y,"right",token);
        }
        public bool Drag(int x,int y,int toX,int toY,Func<bool> validate,CancellationToken token) {
            token.ThrowIfCancellationRequested();if(!CanDrag)return false;
            Check();token.ThrowIfCancellationRequested();
            if(Protected(x,y) || Protected(toX,toY)) {
                if(!warned) {log("Drag blocked at protected healing rune slot; check corpse/loot calibration.");warned=true;}
                return false;
            }
            var drag=inner as IItemDragSink;
            if(drag==null) throw new InvalidOperationException("This sink cannot drag items.");
            return drag.Drag(x,y,toX,toY,validate,token);
        }
        public bool DragContainer(Point from,Point to,ContainerDragCheck guard,Func<bool> validate,CancellationToken token) {
            Check();token.ThrowIfCancellationRequested();
            if(Protected(from.X,from.Y) || Protected(to.X,to.Y))throw new InvalidOperationException("Loot: Klickpunkt ueberschneidet die Heilrune. Kalibrierung pruefen.");
            var verified=inner as IVerifiedContainerDragSink;
            return verified!=null && verified.DragContainer(from,to,guard,validate,token);
        }
        public bool DragGround(Point from,Point to,GroundDragCheck guard,Func<bool> validate,CancellationToken token) {
            Check();token.ThrowIfCancellationRequested();
            if(Protected(from.X,from.Y) || Protected(to.X,to.Y))return false;
            var verified=inner as IVerifiedGroundDragSink;
            return verified!=null && verified.DragGround(from,to,guard,validate,token);
        }
    }
    public sealed class RuneHealingSettings
    {
        sealed class PlayerMoved : InvalidOperationException {
            public readonly bool BeforeUse;
            public PlayerMoved(bool beforeUse) {BeforeUse=beforeUse;}
        }
        sealed class RuneTargetChanged : InvalidOperationException {
            public readonly bool BeforeUse;
            public RuneTargetChanged(bool beforeUse,Exception cause) : base(cause.Message,cause) {BeforeUse=beforeUse;}
        }
        public int RuneX, RuneY, SelfX, SelfY, Width, Height;
        // The pixel pair remains for old profiles and as a protected fallback.
        // New profiles also identify the actual item slot and derive self from
        // the current game-map widget before every verified click.
        public int RuneItemId, RuneContainerId=-1, RuneContainerType, RuneSlot=-1;
        public string RuneContainerName;
        public bool AutoSelf;
        internal bool AllowWalking;
        internal Action<UiWidgetSnapshot> CalibrationValidator {get;set;}internal int MovingTilePitch;internal int RuneArmDelayMs=75;
        // Walking self-use targets the leading neighbour tile, matching manual aiming.
        // Camera offsets change sign at tile transitions and are not a walk direction.
        internal static Point MovingSelf(Point centre,PlayerSnapshot player,int pitch){
            if(!player.Walking||!player.HasWalkOffset)return centre;
            if(pitch<8||pitch>200)throw new InvalidOperationException("UH while walking requires F6 tile calibration.");
            int dx=0,dy=0;
            switch(player.WalkDirection){
                case 0:dy=-1;break;case 1:dx=1;break;case 2:dy=1;break;case 3:dx=-1;break;
                case 4:dx=1;dy=-1;break;case 5:dx=1;dy=1;break;case 6:dx=-1;dy=1;break;case 7:dx=-1;dy=-1;break;
                default:throw new InvalidOperationException("UH: walking direction is unreadable.");
            }
            return new Point(centre.X+dx*pitch,centre.Y+dy*pitch);
        }
        bool cleanupPending;
        internal string LastFailure {get;private set;}
        internal bool Dynamic {get{return RuneItemId>0;}}
        static Point Centre(Rectangle r){return new Point(r.X+r.Width/2,r.Y+r.Height/2);}
        static bool Name(string a,string b){return String.Equals((a??"").Trim(),(b??"").Trim(),StringComparison.OrdinalIgnoreCase);}
        static bool SafeName(string value) {
            if(String.IsNullOrWhiteSpace(value) || value.Length>128)return false;
            foreach(char c in value)if(c=='\'' || c=='\\' || c=='\r' || c=='\n' || Char.IsControl(c))return false;
            return true;
        }
        static ContainerUiSlot FindRuneSlot(ContainerUiWindow window,RuneHealingSettings rune) {
            if(window==null || window.Container==null || window.CorpseCandidate || !window.IdentityMatched)return null;
            ContainerUiSlot replacement=null;
            foreach(var slot in window.Slots) {
                if(slot.ItemId!=rune.RuneItemId || !slot.IdentityMatched || !slot.Visible || !slot.Unobstructed || slot.Bounds.Width<12 || slot.Bounds.Height<12)continue;
                if(slot.Slot==rune.RuneSlot)return slot;
                if(replacement==null || slot.Slot<replacement.Slot)replacement=slot;
            }
            return replacement;
        }
        static bool Usable(ContainerUiWindow window,RuneHealingSettings rune){return FindRuneSlot(window,rune)!=null;}
        Point AdoptRuneSlot(ContainerUiWindow window){
            var slot=FindRuneSlot(window,this);var point=Centre(slot.Bounds);
            RuneContainerId=window.Container.Id;RuneSlot=slot.Slot;RuneX=point.X;RuneY=point.Y;return point;
        }
        internal static RuneHealingSettings Capture(ContainerUiSnapshot snapshot,UiWidgetSnapshot ground,Point cursor) {
            if(snapshot==null)throw new InvalidOperationException("Containerdaten sind nicht verfuegbar.");
            var found=new List<ContainerUiWindow>();var slots=new List<ContainerUiSlot>();
            foreach(var w in snapshot.Windows) {
                if(w.Container==null || w.CorpseCandidate || !w.IdentityMatched)continue;
                foreach(var s in w.Slots)if(s.Bounds.Contains(cursor) && s.ItemId>0 && s.IdentityMatched && s.Visible && s.Unobstructed) {found.Add(w);slots.Add(s);}
            }
            if(found.Count!=1)throw new InvalidOperationException("F10: Maus auf eine eindeutig erkannte, sichtbare Heilrune in einem offenen Rucksack setzen.");
            var window=found[0];var slot=slots[0];
            if(!SafeName(window.Container.Name))throw new InvalidOperationException("F10: Der Rucksackname kann im Profil nicht sicher gespeichert werden.");
            var size=snapshot.ClientBounds.Size;var self=ClientUiTargets.PlayerCentre(ground,size);var rune=Centre(slot.Bounds);
            return new RuneHealingSettings {RuneX=rune.X,RuneY=rune.Y,SelfX=self.X,SelfY=self.Y,Width=size.Width,Height=size.Height,
                RuneItemId=slot.ItemId,RuneContainerId=window.Container.Id,RuneContainerType=window.Container.ItemId,RuneContainerName=window.Container.Name,RuneSlot=slot.Slot,AutoSelf=true};
        }
        Point ResolveRune(IClientData client) {
            var source=client as IContainerUiData;if(source==null)throw new InvalidOperationException("Dynamische Runenerkennung braucht Client-UI-Daten.");
            var snapshot=source.ContainerUi();
            if(snapshot.ClientBounds.Size!=new Size(Width,Height))throw new InvalidOperationException("Fenstergroesse geaendert: Rune mit F10 neu aufnehmen.");
            ContainerUiWindow hinted=null;foreach(var w in snapshot.Windows)if(w.Container!=null && w.Container.Id==RuneContainerId && Usable(w,this))hinted=w;
            if(hinted!=null)return AdoptRuneSlot(hinted);
            ContainerUiWindow replacement=null;
            foreach(var w in snapshot.Windows)if(Usable(w,this)&&(replacement==null||w.Container.Id<replacement.Container.Id))replacement=w;
            if(replacement==null)throw new InvalidOperationException("Keine sichtbare, unverdeckte Rune des gespeicherten Typs in den offenen Rucksaecken gefunden.");
            return AdoptRuneSlot(replacement);
        }
        Point ResolveSelf(IClientData client) {
            if(!AutoSelf)return new Point(SelfX,SelfY);
            var source=client as IGroundUiData;if(source==null)throw new InvalidOperationException("Automatische Charaktermitte braucht Client-UI-Daten.");
            var root=source.GroundUi();if(CalibrationValidator!=null)CalibrationValidator(root);var point=ClientUiTargets.PlayerCentre(root,new Size(Width,Height));if(AllowWalking){point=MovingSelf(point,client.Player(),MovingTilePitch);if(root.Hit(point)!=ClientUiTargets.GameMap(root,new Size(Width,Height)))throw new InvalidOperationException("Moving self target is covered by a widget.");}SelfX=point.X;SelfY=point.Y;return point;
        }
        Point ResolvePoint(IClientData client,bool use) {
            try {return use ? (Dynamic ? ResolveRune(client) : new Point(RuneX,RuneY)) : ResolveSelf(client);}
            catch(InvalidOperationException e) {throw new RuneTargetChanged(use,e);}
        }
        internal string LastTiming {get;private set;}
        long slotMs,selfMs,verifySlotMs,verifySelfMs,rightMs,leftMs,armWaitMs;
        void ClickRune(IClientData client,IActionSink sink,PlayerSnapshot expected,bool use,Point point,CancellationToken token) {
            var click=Stopwatch.StartNew();
            if(VerifiedInput.Available(sink)) {
                VerifiedInput.Send(sink,point,use ? VerifiedClickKind.RuneUse : AllowWalking ? VerifiedClickKind.RuneSelfMoving : VerifiedClickKind.RuneSelf,delegate {
                    long start=click.ElapsedMilliseconds;
                    var current=client.Player();
                    if(current.Health<=0 || expected.Z!=current.Z || (!AllowWalking && (current.Walking || expected.X!=current.X || expected.Y!=current.Y)))throw new PlayerMoved(use);
                    var fresh=ResolvePoint(client,use);
                    if(use)verifySlotMs=click.ElapsedMilliseconds-start;else verifySelfMs=click.ElapsedMilliseconds-start;
                    if((use||!AllowWalking||MovingTilePitch<8) ? fresh!=point : Math.Abs(fresh.X-point.X)>MovingTilePitch*0.3||Math.Abs(fresh.Y-point.Y)>MovingTilePitch*0.3)throw new RuneTargetChanged(use,new InvalidOperationException("Runen- oder Charakterziel hat sich vor dem Klick verschoben."));
                },token);
            } else {
                // Retain compatibility with data/test/custom sinks. The live
                // chain always supports verification at the mouse press.
                var timed=sink as IRuneClickSink;
                if(timed!=null)timed.RuneClick(point.X,point.Y,use ? "right" : "left",token);
                else sink.Click(point.X,point.Y,use ? "right" : "left",token);
            }
            if(use)rightMs=click.ElapsedMilliseconds-verifySlotMs;else leftMs=click.ElapsedMilliseconds-verifySelfMs;
        }
        public void Validate()
        {
            if (Width<100 || Width>16384 || Height<100 || Height>16384 || RuneX<0 || RuneX>=Width || RuneY<0 || RuneY>=Height || SelfX<0 || SelfX>=Width || SelfY<0 || SelfY>=Height || (RuneX==SelfX && RuneY==SelfY))
                throw new ArgumentException("Heilrune mit F10 neu aufnehmen.");
            if(Dynamic && (RuneItemId>65535 || RuneContainerId<0 || RuneContainerId>255 || RuneContainerType<1 || RuneContainerType>65535 || RuneSlot<0 || RuneSlot>255 || !SafeName(RuneContainerName)))
                throw new ArgumentException("Dynamische Runenzuordnung ist unvollstaendig; Rune mit F10 neu aufnehmen.");
        }
        internal bool Use(IClientData client,IActionSink sink,CancellationToken token)
        {
            LastTiming=null;
            slotMs=selfMs=verifySlotMs=verifySelfMs=rightMs=leftMs=armWaitMs=0;
            var timer=Stopwatch.StartNew();
            Validate();
            LastFailure=null;
            var live=sink as IWindowActionSink;
            if (live==null) throw new InvalidOperationException("Runenheilung benoetigt LIVE; DATEN sendet keine Eingaben.");
            sink.Check(); token.ThrowIfCancellationRequested();
            if (live.ClientSize.Width!=Width || live.ClientSize.Height!=Height) throw new InvalidOperationException("Fenstergroesse geaendert: Rune mit F10 neu kalibrieren.");
            var p=client.Player(); if ((!AllowWalking && p.Walking) || p.Health<=0){LastFailure=p.Health<=0?"player is not alive":"UH while walking is disabled";return false;}
            // ESC also clears attack selection. A completed right-use/left-self
            // pair needs no cleanup. Retry cleanup only after an interrupted
            // rune gesture whose finally block could not cancel the cursor.
            if(cleanupPending) {
                if(!live.TryCancelWalk())return false;
                cleanupPending=false;
                ActionWaitScope.Wait(30,token);
            }
            sink.Check();
            try {
                cleanupPending=true;
                long start=timer.ElapsedMilliseconds;
                var slot=ResolvePoint(client,true);
                slotMs=timer.ElapsedMilliseconds-start;
                ClickRune(client,sink,p,true,slot,token);
                // Use the arm interval for the initial stationary map lookup.
                // Moving targets need the latest walk offset after the wait.
                token.ThrowIfCancellationRequested();
                Point self=Point.Empty;
                bool prepare=AutoSelf && !AllowWalking && VerifiedInput.Available(sink);
                start=timer.ElapsedMilliseconds;
                if(prepare)self=ResolvePoint(client,false);
                selfMs=timer.ElapsedMilliseconds-start;
                var remaining=RuneArmDelayMs-(int)selfMs;
                start=timer.ElapsedMilliseconds;
                if(remaining>0)ActionWaitScope.Wait(remaining,token);
                armWaitMs=timer.ElapsedMilliseconds-start;
                token.ThrowIfCancellationRequested();
                sink.Check(); var after=client.Player();
                if (after.Health<=0 || p.Z!=after.Z || (!AllowWalking && (after.Walking || p.X!=after.X || p.Y!=after.Y))){LastFailure=p.Z!=after.Z?"floor changed during rune use":"movement interrupted stationary-only UH";return false;}
                if(!prepare) {
                    start=timer.ElapsedMilliseconds;
                    self=ResolvePoint(client,false);
                    selfMs=timer.ElapsedMilliseconds-start;
                }
                ClickRune(client,sink,p,false,self,token);
                cleanupPending=false;
                LastTiming="Rune timing (ms): total="+timer.ElapsedMilliseconds+" slot="+slotMs+" verifySlot="+verifySlotMs+
                    " rightInput="+rightMs+" self="+selfMs+" armWait="+armWaitMs+" verifySelf="+verifySelfMs+" leftInput="+leftMs;
                return true;
            }
            catch(PlayerMoved e) {
                // No rune button was pressed if its initial precondition failed.
                // Avoid ESC in that case: it would clear a valid attack target.
                if(e.BeforeUse)cleanupPending=false;
                return false;
            }
            catch(RuneTargetChanged e) {if(e.BeforeUse)cleanupPending=false;LastFailure=e.Message;return false;}
            finally { if (cleanupPending && live.TryCancelWalk())cleanupPending=false; }
        }
    }
    // Runs on the action thread: never interrupts a skin key + corpse click.
    internal sealed class HealingController
    {
        readonly IClientData client;
        readonly IActionSink sink;
        readonly Func<long> now;
        readonly Action<string> log;
        readonly string key;
        readonly int threshold, cooldown;
        readonly RuneHealingSettings rune;
        long runeSettleUntil;
        long nextRead, nextHeal;
        long spellCooldownUntil;
        long nextRuneFailureLog;
        string lastRuneFailure;
        bool low, useRune;
        const int SharedCooldownMs=1000;
        struct Loss { public long At; public double Percent; }
        readonly Queue<Loss> losses=new Queue<Loss>();
        double previousHealth,previousMax,recentLoss;
        long previousSample;
        internal bool ReserveRune {get;private set;}
        internal bool BlocksCast {get{return ReserveRune || BlocksSpells;}}
        internal long SharedCooldownUntil {get{return Math.Max(nextHeal,spellCooldownUntil);}}

        // Reserve the shared cooldown for one more burst plus a small margin.
        // Repeated reads at unchanged HP do not amplify the measured loss.
        void ObserveDamage(PlayerSnapshot p,long time,double percent)
        {
            if(rune==null)return;
            const int window=SharedCooldownMs+250;
            if(previousMax!=p.MaxHealth || time-previousSample>window || p.Health>=p.MaxHealth) {
                losses.Clear();recentLoss=0;
            } else {
                while(losses.Count>0 && time-losses.Peek().At>=window)recentLoss-=losses.Dequeue().Percent;
                if(p.Health<previousHealth) {
                    double loss=(previousHealth-p.Health)*100.0/p.MaxHealth;
                    recentLoss+=loss;
                    losses.Enqueue(new Loss {At=time,Percent=loss});
                }
            }
            previousHealth=p.Health;previousMax=p.MaxHealth;previousSample=time;
            ReserveRune=percent<100 && percent<=threshold+Math.Max(10.0,recentLoss+5.0);
        }
        readonly int manaAbove;
        public HealingController(IClientData client, IActionSink sink, Func<long> now, Action<string> log, string key, int threshold, int cooldown, RuneHealingSettings rune = null, int manaAbove = -1)
        {
            if (rune==null || manaAbove>=0) Native.ParseKey(key); if (rune!=null) rune.Validate();
            if (manaAbove < -1 || manaAbove>1000000 || (manaAbove>=0 && rune==null)) throw new ArgumentException("Invalid hybrid healing configuration.");
            if (threshold < 1 || threshold > 100 || cooldown < 250 || cooldown > 1500) throw new ArgumentException("Invalid healing threshold or cooldown.");
            this.client=client; this.sink=sink; this.now=now; this.log=log;
            this.key=key; this.threshold=threshold; this.cooldown=cooldown;
            this.rune=rune; this.manaAbove=manaAbove; useRune=rune!=null;
        }
        public bool BlocksSpells { get { return low || now() < nextHeal || now()<spellCooldownUntil; } }
        internal int ThresholdPercent {get{return threshold;}}
        public bool BlocksMovement { get { return (useRune && low && now()>=Math.Max(nextHeal,spellCooldownUntil)) || now()<runeSettleUntil; } }
        public void SpellSent() { spellCooldownUntil=now()+SharedCooldownMs; }
        public bool WaitingForRecovery(PlayerSnapshot p, int stopThreshold)
        {
            double percent=p.MaxHealth>0 ? p.Health*100/p.MaxHealth : 0;
            // Keep the worker alive in a protective hold. Ending the worker
            // after a grace period would also end the character's healing.
            return p.Health>0 && p.MaxHealth>0 && percent<stopThreshold;
        }
        public void Check(CancellationToken token) { Check(null, token); }
        internal int Uses {get;private set;}
        public void Check(PlayerSnapshot snapshot,CancellationToken token){Check(snapshot,token,true);}
        public void Check(PlayerSnapshot snapshot, CancellationToken token,bool allowUse)
        {
            token.ThrowIfCancellationRequested(); sink.Check();
            long time=now();
            if (snapshot==null && time<nextRead) return;
            var p=snapshot ?? client.Player(); nextRead=time+100;
            PlayerSafety.RequireAlive(p);
            double percent=p.Health*100.0/p.MaxHealth;
            low=percent<threshold;
            ObserveDamage(p,time,percent);
            if (manaAbove>=0 && (Double.IsNaN(p.Mana) || Double.IsInfinity(p.Mana) || p.Mana<0)) throw new InvalidOperationException("Invalid mana data; healing stopped.");
            useRune=rune!=null && (manaAbove<0 || p.Mana<=manaAbove);
            if (!allowUse || !low || time<nextHeal || time<spellCooldownUntil) return;
            if (useRune) {
                if(p.Walking)return;
                if(!rune.Use(client,sink,token)) {
                    if(!String.IsNullOrWhiteSpace(rune.LastFailure) && (rune.LastFailure!=lastRuneFailure || time>=nextRuneFailureLog)) {
                        lastRuneFailure=rune.LastFailure;nextRuneFailureLog=time+5000;log("Heilrune wartet: "+rune.LastFailure);
                    }
                    return;
                }
                lastRuneFailure=null;
                runeSettleUntil=now()+200;
            }
            else sink.Key(key,15,token);
            spellCooldownUntil=now()+SharedCooldownMs;
            nextHeal=now()+cooldown;Uses++;
            if(useRune && rune.LastTiming!=null)log(rune.LastTiming);
            log("Heilung: " + (!useRune ? "Taste " + key : "Rune rechts, Charakter links geklickt") + " (HP " + Math.Round(p.Health*100/p.MaxHealth,1) + " %).");
        }
    }
}
