using System;
using System.Drawing;
using System.Diagnostics;
using System.Threading;

namespace LuaActions
{
    internal sealed class PauseInterrupted : Exception { }
    public sealed class PauseSession
    {
        // 0 running, 1 pause requested, 2 acknowledged, 3 resume requested.
        int state;
        readonly Func<bool> focused, stopped;
        readonly Action<string> status;
        readonly Func<bool> controlsReleased;
        public PauseSession(Func<bool> focused, Func<bool> stopped, Action<string> status, Func<bool> controlsReleased=null)
        { this.focused=focused; this.stopped=stopped; this.status=status; this.controlsReleased=controlsReleased ?? delegate { return true; }; }
        public bool Requested { get { return Volatile.Read(ref state)!=0; } }
        public bool Paused { get { return Volatile.Read(ref state)==2; } }
        public bool Resuming { get { return Volatile.Read(ref state)==3; } }
        public void RequestPause() { Interlocked.CompareExchange(ref state,1,0); }
        internal void RequestPause(string reason) { if(Interlocked.CompareExchange(ref state,1,0)==0)status("PAUSE: "+reason); }
        public void RequestResume() { Interlocked.CompareExchange(ref state,3,2); }
        public void Toggle()
        {
            if (Interlocked.CompareExchange(ref state,1,0)==0) return;
            Interlocked.CompareExchange(ref state,3,2);
        }
        public void CheckInput()
        {
            if (stopped()) throw new OperationCanceledException();
            if (!focused()) RequestPause("Game focus lost.");
            if (Requested) throw new PauseInterrupted();
        }
        public bool Checkpoint(CancellationToken token, Action freeze, Action unfreeze)
        {
            if (!Requested) return false;
            freeze();
            try {
                Interlocked.CompareExchange(ref state,2,1);
                status("PAUSE: Manual control. F9 or Resume; F8 stops the session.");
                var quiet = new Stopwatch();
                while (true) {
                    token.ThrowIfCancellationRequested();
                    if (stopped()) throw new OperationCanceledException();
                    if (Resuming && focused() && controlsReleased()) {
                        if (!quiet.IsRunning) quiet.Start();
                        if (quiet.ElapsedMilliseconds >= 300) { Interlocked.Exchange(ref state,0); break; }
                    } else quiet.Reset();
                    if (token.WaitHandle.WaitOne(25)) token.ThrowIfCancellationRequested();
                }
                status("LIVE resumed. F9 pauses; F8 stops.");
                return true;
            }
            finally { unfreeze(); }
        }
    }
    // All native input goes through this gate, including movement polling and healing.
    // An interrupted skin gesture unwinds its cursor cleanup before PAUSE is acknowledged.
    internal sealed class PausableSink : IVerifiedContainerScrollSink,IWindowActionSink, IDiagonalActionSink, IItemDragSink, ILootClickSink, IRuneClickSink, IVerifiedContainerDragSink, IVerifiedGroundDragSink, IVerifiedClickSink,ISkinActivationSink
    {
        readonly IWindowActionSink inner;
        readonly PauseSession pause;
        readonly LooterControl looter;
        public PausableSink(IWindowActionSink inner, PauseSession pause,LooterControl looter=null) { this.inner=inner; this.pause=pause;this.looter=looter; }
        public Size ClientSize { get { return inner.ClientSize; } }
        public bool CanDrag {get {var drag=inner as IItemDragSink;return drag!=null && drag.CanDrag;}}
        void Guard(Action action) {
            pause.CheckInput();
            try { action(); }
            catch (BackgroundInputUnavailableException e) {pause.RequestPause(e.Message);throw new PauseInterrupted();}
            catch (ControlsHeldException e) {if(looter!=null){looter.Yield();throw new LooterYieldException();} pause.RequestPause(e.Message); throw new PauseInterrupted(); }
            catch (CursorMovedException e) {if(looter!=null){looter.Yield();throw new LooterYieldException();} pause.RequestPause(e.Message); throw new PauseInterrupted(); }
            catch (InvalidOperationException) { pause.CheckInput(); throw; }
        }
        void MouseGuard(Action action){if(looter!=null)looter.BeginMouse(System.Windows.Forms.Cursor.Position);try{Guard(action);}finally{if(looter!=null)looter.EndMouse(System.Windows.Forms.Cursor.Position);}}
        public void Check() { Guard(inner.Check); }
        public void Key(string key,int hold,CancellationToken token) { Guard(delegate { inner.Key(key,hold,token); }); }
        void ISkinActivationSink.ActivateSkin(string key,int hold,CancellationToken token) {Guard(delegate{var skin=inner as ISkinActivationSink;if(skin!=null)skin.ActivateSkin(key,hold,token);else inner.Key(key,hold,token);});}
        public void Chord(string horizontal,string vertical,int hold,CancellationToken token) { Guard(delegate {
            var diagonal=inner as IDiagonalActionSink;
            if(diagonal==null) throw new InvalidOperationException("This input backend does not support diagonal movement.");
            diagonal.Chord(horizontal,vertical,hold,token);
        }); }
        public void Click(int x,int y,string button,CancellationToken token) { MouseGuard(delegate { inner.Click(x,y,button,token); }); }
        public bool CanVerifyClicks {get{return VerifiedInput.Available(inner);}}
        public void ClickVerified(Point point,VerifiedClickKind kind,Action verifyBeforePress,CancellationToken token) {
            MouseGuard(delegate {
                VerifiedInput.Send(inner,point,kind,delegate {pause.CheckInput();verifyBeforePress();pause.CheckInput();},token);
            });
        }
        public void RuneClick(int x,int y,string button,CancellationToken token) {
            MouseGuard(delegate {
                var rune=inner as IRuneClickSink;
                if(rune!=null) rune.RuneClick(x,y,button,token);else inner.Click(x,y,button,token);
            });
        }
        public void LootClick(int x,int y,CancellationToken token) {
            MouseGuard(delegate {
                var loot=inner as ILootClickSink;
                if(loot!=null) loot.LootClick(x,y,token); else inner.Click(x,y,"right",token);
            });
        }
        public void ScrollContainer(System.Drawing.Point point,int delta,Action verify,CancellationToken token){MouseGuard(delegate{var scroll=inner as IVerifiedContainerScrollSink;if(scroll==null)throw new InvalidOperationException("Container scrolling is unavailable.");scroll.ScrollContainer(point,delta,delegate{pause.CheckInput();verify();},token);});} public bool TryCancelWalk() { return inner.TryCancelWalk(); }
        public bool DragContainer(Point from,Point to,ContainerDragCheck guard,Func<bool> validate,CancellationToken token) {
            bool sent=false;MouseGuard(delegate {
                var verified=inner as IVerifiedContainerDragSink;
                if(verified!=null)sent=verified.DragContainer(from,to,guard,delegate {pause.CheckInput();return validate();},token);
            });return sent;
        }
        public bool DragGround(Point from,Point to,GroundDragCheck guard,Func<bool> validate,CancellationToken token) {
            bool sent=false;MouseGuard(delegate {
                var verified=inner as IVerifiedGroundDragSink;
                if(verified!=null)sent=verified.DragGround(from,to,guard,delegate {pause.CheckInput();return validate();},token);
            });return sent;
        }
        public bool Drag(int x,int y,int toX,int toY,Func<bool> validate,CancellationToken token) {
            token.ThrowIfCancellationRequested();if(!CanDrag)return false;
            bool sent=false;
            MouseGuard(delegate {
                var drag=inner as IItemDragSink;
                if(drag==null) throw new InvalidOperationException("This sink cannot drag items.");
                sent=drag.Drag(x,y,toX,toY,delegate { pause.CheckInput(); return validate(); },token);
            });
            return sent;
        }
    }
}
