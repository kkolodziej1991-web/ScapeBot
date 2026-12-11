using System;
using System.Drawing;
using System.Threading;

namespace LuaActions {
    public enum VirtualLootSpeed {Normal,Fast,Max}
    internal interface ISkinActivationSink {void ActivateSkin(string key,int hold,CancellationToken token);}
    internal static class VirtualLootTiming {
        public static int Hold(VirtualLootSpeed speed,int normal){return speed==VirtualLootSpeed.Max?0:speed==VirtualLootSpeed.Fast?Math.Min(normal,8):normal;}
        public static int Settle(VirtualLootSpeed speed){return speed==VirtualLootSpeed.Max?0:speed==VirtualLootSpeed.Fast?2:20;}
        public static int DragDelay(VirtualLootSpeed speed,int normal){return speed==VirtualLootSpeed.Max?0:speed==VirtualLootSpeed.Fast?Math.Min(normal,2):normal;}
        public static int Arm(VirtualLootSpeed speed){return speed==VirtualLootSpeed.Max?0:speed==VirtualLootSpeed.Fast?10:40;}
        public static int CorpseGap(VirtualLootSpeed speed){return speed==VirtualLootSpeed.Max?0:speed==VirtualLootSpeed.Fast?25:100;}
        public static int Poll(VirtualLootSpeed speed){return speed==VirtualLootSpeed.Max?2:speed==VirtualLootSpeed.Fast?10:25;}
    }
    // Uses the same gesture/validation state machines as physical input.
    // Sender accepts SCREEN coordinates; the live adapter converts mouse
    // messages to client coordinates (wheel messages retain screen coordinates).
    internal sealed class VirtualMouse {
        readonly Action<uint,Point,uint> send;
        readonly Func<Point> cursor;
        readonly Action<Point> owns;
        readonly Action check,controls,cancel;
        readonly Action<int> wait;
        readonly Point original;
        readonly bool allowCursorMovement,reduceMoveRefresh;
        Point position;
        bool held;
        readonly Point? abortPoint;bool redirectAbort;
        public VirtualMouse(Action<uint,Point,uint> send,Func<Point> cursor,Action<Point> owns,Action check,Action controls,Action cancel,Action<int> wait,Point? abortPoint=null,bool allowCursorMovement=false,bool reduceMoveRefresh=false) {
            this.reduceMoveRefresh=reduceMoveRefresh;this.send=send;this.cursor=cursor;this.owns=owns;this.check=check;this.controls=controls;this.cancel=cancel;this.wait=wait;this.abortPoint=abortPoint;this.allowCursorMovement=allowCursorMovement;original=allowCursorMovement?Point.Empty:cursor();
        }
        void Stable(Point target) {if(!allowCursorMovement)Native.RequireCursor(original,cursor());owns(target);}
        void Move(Point target) {check();Stable(target);send(0x200,target,held?1u:0u);position=target;}
        void Down(bool right) {check();controls();Stable(position);if(!reduceMoveRefresh)send(0x200,position,0);held=true;send(right?0x204u:0x201u,position,right?2u:1u);}
        void Up(bool right,bool completed) {
            // Refresh after a hold: queued OS hover events may have changed the
            // client's virtual position without moving the desktop cursor.
            try {if(completed){Stable(position);if(!reduceMoveRefresh)send(0x200,position,right?2u:1u);}else if(redirectAbort&&abortPoint.HasValue){position=abortPoint.Value;send(0x200,position,right?2u:1u);}}
            catch {if(redirectAbort&&abortPoint.HasValue){position=abortPoint.Value;send(0x200,position,right?2u:1u);}throw;}
            finally {try{send(right?0x205u:0x202u,position,0);}finally{held=false;}}
        }
        public void Click(Point target,bool right,int hold,Action verify,CancellationToken token,VirtualLootSpeed speed=VirtualLootSpeed.Normal,Action verifyRelease=null) {
            bool old=redirectAbort;redirectAbort=verifyRelease!=null;
            try {Native.ClickGesture(target,Move,delegate{Down(right);},complete=>Up(right,complete),cancel,check,controls,Stable,wait,token,VirtualLootTiming.Hold(speed,hold),verify,VirtualLootTiming.Settle(speed),verifyRelease);}
            finally {redirectAbort=old;}
        }
        public void DoubleRight(Point target,Action verify,Func<long> clock,CancellationToken token) {
            Native.DoubleRightGesture(target,Move,delegate{Down(true);},complete=>Up(true,complete),cancel,check,controls,Stable,wait,clock,verify,token);
        }
        public bool Drag(Point from,Point to,Func<bool> validate,bool instant,CancellationToken token,VirtualLootSpeed speed=VirtualLootSpeed.Normal,int? dropSettleMs=null) {
            return Native.DragGesture(from,to,Move,delegate{Down(false);},delegate{Up(false,false);},cancel,check,
                delegate{check();Stable(position==Point.Empty?from:position);owns(from);owns(to);return validate();},token,
                Stable,controls,delegate(Point p){position=p;Up(false,true);},instant||speed!=VirtualLootSpeed.Normal,false,ms=>wait(VirtualLootTiming.DragDelay(speed,ms)),dropSettleMs:dropSettleMs,waitBeforeDrop:wait);
        }
        public void Scroll(Point target,int delta,Action verify,CancellationToken token) {
            if(delta!=120&&delta!=-120)throw new ArgumentException("Invalid container scroll step.");
            check();controls();token.ThrowIfCancellationRequested();Move(target);wait(10);verify();check();controls();token.ThrowIfCancellationRequested();Stable(target);
            send(0x200,target,0);send(0x20A,target,unchecked((uint)(delta<<16)));
        }
    }
}
