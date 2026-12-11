using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;

namespace LuaActions {
    public static class VirtualMouseTests {
        sealed class Fixture {
            public Point Cursor=new Point(-900,400);
            public readonly List<uint> Messages=new List<uint>();
            public readonly List<Point> Points=new List<Point>();
            public readonly List<uint> Buttons=new List<uint>();
            public Action<uint> AfterSend;
            public Action<int> AfterWait;
            public bool Valid=true,Covered,Held,Focus=true;
            public int Cancels,Verifies,CursorReads;public long Time;
            public VirtualMouse Mouse(Point? abortPoint=null,bool allowCursorMovement=false,bool reduceMoveRefresh=false) {return new VirtualMouse(delegate(uint m,Point p,uint b){Messages.Add(m);Points.Add(p);Buttons.Add(b);if(AfterSend!=null)AfterSend(m);},
                delegate{CursorReads++;return Cursor;},delegate(Point p){if(Covered)throw new InvalidOperationException("Covered");},
                delegate{if(!Focus)throw new InvalidOperationException("Focus lost");},delegate{if(Held)throw new ControlsHeldException();},
                delegate{Cancels++;},delegate(int ms){Time+=ms;if(AfterWait!=null)AfterWait(ms);},abortPoint,allowCursorMovement,reduceMoveRefresh);}
            public void Verify(){Verifies++;if(!Valid)throw new InputTargetChangedException("Stale slot",null);}
        }
        static void Check(bool ok,string message){if(!ok)throw new Exception(message);Console.WriteLine("PASS: virtual mouse "+message);}
        static void Reject(Action action,string message){bool caught=false;try{action();}catch(Exception e){if(!(e is InvalidOperationException)&&!(e is OperationCanceledException))throw;caught=true;}Check(caught,message);}
        static void MovingCursorTests(){
            var target=new Point(-500,300);var destination=new Point(-350,400);
            foreach(bool right in new[]{false,true}){
                var f=new Fixture();Point original=f.Cursor;
                f.AfterSend=delegate(uint message){f.Cursor.Offset(17,-9);};f.AfterWait=delegate(int ms){f.Cursor.Offset(-3,4);};
                f.Mouse(allowCursorMovement:true).Click(target,right,50,f.Verify,CancellationToken.None);
                Check(f.Cursor!=original&&f.CursorReads==0&&f.Verifies==1&&f.Messages[f.Messages.Count-1]==(right?0x205u:0x202u)&&f.Points.TrueForAll(p=>p==target),
                    "packing "+(right?"right":"left")+" click keeps its virtual target while the desktop cursor moves freely");
            }
            foreach(var speed in new[]{VirtualLootSpeed.Normal,VirtualLootSpeed.Fast,VirtualLootSpeed.Max}){
                var f=new Fixture();int validates=0;
                f.AfterSend=delegate(uint message){f.Cursor.Offset(17,-9);};f.AfterWait=delegate(int ms){f.Cursor.Offset(-3,4);};
                bool moved=f.Mouse(allowCursorMovement:true).Drag(target,destination,delegate{validates++;return f.Valid;},true,CancellationToken.None,speed);
                Check(moved&&validates==3&&f.CursorReads==0&&f.Cancels==0&&f.Messages[f.Messages.Count-1]==0x202&&f.Points[f.Points.Count-1]==destination,
                    "packing "+speed+" drag verifies all stages and releases at the destination despite physical movement");
            }
            foreach(int delta in new[]{120,-120}){
                var f=new Fixture();f.AfterWait=delegate(int ms){f.Cursor.Offset(60,40);};
                f.Mouse(allowCursorMovement:true).Scroll(target,delta,f.Verify,CancellationToken.None);
                Check(f.CursorReads==0&&f.Verifies==1&&f.Messages[f.Messages.Count-1]==0x20A&&f.Points.TrueForAll(p=>p==target),
                    "packing scroll "+delta+" remains virtual while the desktop cursor moves");
            }
            foreach(string reason in new[]{"stale","covered","held","focus","stop"}){
                var f=new Fixture();using(var stop=new CancellationTokenSource()){
                    Action verify=delegate{f.Verify();f.Cursor.Offset(20,0);if(reason=="covered")f.Covered=true;if(reason=="held")f.Held=true;if(reason=="focus")f.Focus=false;if(reason=="stop")stop.Cancel();};
                    if(reason=="stale")f.Valid=false;
                    Reject(delegate{f.Mouse(allowCursorMovement:true).Click(target,true,75,verify,stop.Token);},"packing still rejects "+reason+" input when cursor movement is allowed");
                    Check(!f.Messages.Contains(0x204),"packing "+reason+" rejection sends no button-down");
                }
            }
            foreach(bool stale in new[]{false,true}){
                var f=new Fixture();using(var stop=new CancellationTokenSource()){
                    f.AfterSend=delegate(uint message){f.Cursor.Offset(20,0);if(message==0x201){if(stale)f.Valid=false;else stop.Cancel();}};
                    var mouse=f.Mouse(allowCursorMovement:true);
                    if(stale)Check(!mouse.Drag(target,destination,delegate{return f.Valid;},true,stop.Token,VirtualLootSpeed.Max),"packing rejects a changed drop target while the physical cursor moves");
                    else Reject(delegate{mouse.Drag(target,destination,delegate{return f.Valid;},true,stop.Token,VirtualLootSpeed.Max);},"packing observes Stop during a virtual drag with physical cursor movement");
                    Check(f.Cancels==1&&f.Messages[f.Messages.Count-1]==0x202,"packing aborted drag releases its virtual button while the physical cursor moves");
                }
            }
        }
        static void ReducedMoveTests(){
            var target=new Point(-500,300);var destination=new Point(-350,400);
            foreach(bool reduced in new[]{false,true}){
                var f=new Fixture();var mouse=f.Mouse(reduceMoveRefresh:reduced);
                mouse.Click(target,false,0,f.Verify,CancellationToken.None,VirtualLootSpeed.Max);
                Check(f.Messages.FindAll(m=>m==0x200).Count==(reduced?1:3)&&f.Messages.FindAll(m=>m==0x201||m==0x202).Count==2&&f.Points.TrueForAll(p=>p==target)&&f.Verifies==1,"trade click "+(reduced?"reduced":"normal")+" preserves down/up and coordinates with the expected movement count");
                f=new Fixture();mouse=f.Mouse(reduceMoveRefresh:reduced);int checks=0;
                mouse.Drag(target,destination,delegate{checks++;return true;},false,CancellationToken.None,VirtualLootSpeed.Max,0);
                Check(checks==3&&f.Messages.FindAll(m=>m==0x200).Count==(reduced?4:6)&&f.Messages[f.Messages.Count-1]==0x202&&f.Points[f.Points.Count-1]==destination,"trade drag "+(reduced?"reduced":"normal")+" keeps its full movement path and releases at the destination");
            }
            var cancelled=new Fixture();using(var stop=new CancellationTokenSource()){
                cancelled.AfterSend=delegate(uint message){if(message==0x201)stop.Cancel();};
                Reject(delegate{cancelled.Mouse(reduceMoveRefresh:true).Click(target,false,0,cancelled.Verify,stop.Token,VirtualLootSpeed.Max);},"reduced movement honors cancellation after button-down");
                Check(cancelled.Messages.Contains(0x201)&&cancelled.Messages[cancelled.Messages.Count-1]==0x202,"reduced movement releases a held button on cancellation");
            }
            var blocked=new Fixture {Covered=true};Reject(delegate{blocked.Mouse(reduceMoveRefresh:true).Click(target,false,0,blocked.Verify,CancellationToken.None,VirtualLootSpeed.Max);},"reduced movement retains window ownership checks");Check(blocked.Messages.Count==0,"covered reduced click sends no input");
        }
        public static void Run() {
            ReducedMoveTests();
            MovingCursorTests();
            foreach(int settle in new[]{50,80}){
                var f=new Fixture();int validates=0;
                Check(f.Mouse().Drag(new Point(-500,300),new Point(-350,400),delegate{validates++;return true;},false,CancellationToken.None,VirtualLootSpeed.Normal,settle),"trade drag completes with "+settle+" ms before release");
                Check(f.Time==140+settle&&validates==3&&f.Cancels==0&&f.Messages[f.Messages.Count-1]==0x202,"trade drag retains its verification and applies the "+settle+" ms pause while the button is held");
            }
            foreach(var speed in new[]{VirtualLootSpeed.Normal,VirtualLootSpeed.Fast,VirtualLootSpeed.Max}){
                var f=new Fixture();int validates=0;f.Mouse().Drag(new Point(-500,300),new Point(-350,400),delegate{validates++;return true;},false,CancellationToken.None,speed,80);
                Check(f.Time==(speed==VirtualLootSpeed.Normal?220:speed==VirtualLootSpeed.Fast?90:80)&&validates==3,speed+" trade drag preserves the full user-configured 80 ms and all three validity checks");
            }
            {
                var f=new Fixture();var mouse=f.Mouse();int checks=0;
                for(int n=0;n<6;n++)mouse.Click(new Point(-500,300),false,VerifiedInput.HoldMs(VerifiedClickKind.MaxSequenceClick),f.Verify,CancellationToken.None,VirtualLootSpeed.Max);
                for(int n=0;n<2;n++)mouse.Drag(new Point(-500,300),new Point(-350,400),delegate{checks++;return true;},false,CancellationToken.None,VirtualLootSpeed.Max,0);
                Check(f.Time==0&&f.Verifies==6&&checks==6,"MAX six-click/two-drag gesture has zero artificial delay and retains every target check");
            }
            long normalBudget=0;
            foreach(bool experimental in new[]{false,true}){
                var f=new Fixture();var mouse=f.Mouse();var speed=experimental?VirtualLootSpeed.Fast:VirtualLootSpeed.Normal;var kind=experimental?VerifiedClickKind.FastSequenceClick:VerifiedClickKind.SequenceClick;int dragChecks=0;
                for(int n=0;n<6;n++)mouse.Click(new Point(-500,300),false,VerifiedInput.HoldMs(kind),f.Verify,CancellationToken.None,speed);
                for(int n=0;n<2;n++)mouse.Drag(new Point(-500,300),new Point(-350,400),delegate{dragChecks++;return true;},false,CancellationToken.None,speed,0);
                if(!experimental)normalBudget=f.Time;
                Check(f.Time==(experimental?92:670)&&f.Verifies==6&&dragChecks==6,(experimental?"experimental":"normal")+" six-click/two-drag input budget is "+f.Time+" ms with checks retained");
                if(experimental)Check(normalBudget-f.Time==578,"experimental input removes 578 ms of built-in waits per zero-delay Buy loop in the fake mouse clock");
            }
            foreach(var lootSpeed in new[]{VirtualLootSpeed.Normal,VirtualLootSpeed.Fast,VirtualLootSpeed.Max}) {
                var f=new Fixture();long downAt=0;bool attackRegistered=false;
                f.AfterSend=delegate(uint message){if(message==0x204)downAt=f.Time;if(message==0x205)attackRegistered=f.Time-downAt>=15;};
                var speed=VerifiedInput.UsesLootTiming(VerifiedClickKind.TargetAttack)?lootSpeed:VirtualLootSpeed.Normal;
                f.Mouse().Click(new Point(-500,300),true,VerifiedInput.HoldMs(VerifiedClickKind.TargetAttack),f.Verify,CancellationToken.None,speed,f.Verify);
                Check(attackRegistered&&f.Verifies==2,lootSpeed+" loot setting retains a complete attack click and both target identity checks");
            }
            {
                var f=new Fixture();var outside=new Point(32766,32766);var mouse=f.Mouse(outside);
                f.AfterSend=delegate(uint message){if(message==0x204)f.Valid=false;};
                Reject(delegate{mouse.Click(new Point(-500,300),true,75,f.Verify,CancellationToken.None,VirtualLootSpeed.Max,f.Verify);},"changed target after pressing cancels even at Max speed");
                Check(f.Points[f.Points.Count-1]==outside&&f.Messages[f.Messages.Count-1]==0x205&&f.Cancels==1,"aborted targeting releases outside the map rather than attacking a replacement creature");
            }
            foreach(var speed in new[]{VirtualLootSpeed.Normal,VirtualLootSpeed.Fast,VirtualLootSpeed.Max}) {
                var f=new Fixture();f.Mouse().Click(new Point(-500,300),true,75,f.Verify,CancellationToken.None,speed);
                Check(f.Time==(speed==VirtualLootSpeed.Normal?115:speed==VirtualLootSpeed.Fast?12:0),speed+" click timing preserves verification with the selected delay budget");
                Check(f.Verifies==1&&f.Messages.Contains(0x204)&&f.Messages[f.Messages.Count-1]==0x205,speed+" still verifies and sends paired click messages");
                f=new Fixture();int validates=0;
                Check(f.Mouse().Drag(new Point(-500,300),new Point(-350,400),delegate{validates++;return true;},false,CancellationToken.None,speed),speed+" drag reaches the verified endpoint");
                Check(validates==3&&f.Time==(speed==VirtualLootSpeed.Normal?190:speed==VirtualLootSpeed.Fast?12:0),speed+" drag retains all three validation stages with the selected delay budget");
                f=new Fixture();var failedMouse=f.Mouse();f.AfterSend=delegate(uint message){if(message==0x201)f.Valid=false;};
                Check(!failedMouse.Drag(new Point(-500,300),new Point(-350,400),delegate{return f.Valid;},false,CancellationToken.None,speed)&&f.Cancels==1&&f.Messages[f.Messages.Count-1]==0x202,speed+" still cancels a stale drop and releases the button");
            }
            {
                var events=new List<string>();int waited=-1;
                Native.SkinKeyGesture(delegate{events.Add("down");},delegate{events.Add("up");},delegate{},delegate{},ms=>waited=ms,0,CancellationToken.None);
                Check(String.Join(",",events.ToArray())=="down,up"&&waited==0,"maximum skin activation completes its key pair before the targeting click");
                events.Clear();using(var stop=new CancellationTokenSource()) {
                    Reject(delegate{Native.SkinKeyGesture(delegate{events.Add("down");stop.Cancel();},delegate{events.Add("up");},delegate{},delegate{},delegate{},0,stop.Token);},"maximum skin activation observes cancellation after key-down");
                    Check(String.Join(",",events.ToArray())=="down,up","cancelled skin activation releases its key");
                }
                events.Clear();Reject(delegate{Native.SkinKeyGesture(delegate{events.Add("down");throw new InvalidOperationException("Timed out after delivery");},delegate{events.Add("up");},delegate{},delegate{},delegate{},0,CancellationToken.None);},"failed skin hotkey acknowledgement is surfaced");
                Check(String.Join(",",events.ToArray())=="down,up","failed skin activation still attempts key release");
                Check(VirtualLootTiming.Arm(VirtualLootSpeed.Max)==0&&VirtualLootTiming.CorpseGap(VirtualLootSpeed.Max)==0&&VirtualLootTiming.Poll(VirtualLootSpeed.Max)==2,"maximum removes artificial corpse/arming delays while bounding acknowledgement polling");
            }
            long packed=Native.WindowMousePoint(new Point(-500,-300)).ToInt64();
            Check(unchecked((short)(packed&65535))==-500&&unchecked((short)((packed>>16)&65535))==-300,"window-message packing preserves both signed screen coordinates");
            var target=new Point(-500,300);var destination=new Point(-350,400);
            foreach(bool right in new[]{false,true}) {
                var f=new Fixture();Point original=f.Cursor;
                f.Mouse().Click(target,right,50,f.Verify,CancellationToken.None);
                Check(f.Messages.Contains(right?0x204u:0x201u)&&f.Messages[f.Messages.Count-1]==(right?0x205u:0x202u)&&f.Cursor==original&&f.Verifies==1,"verified "+(right?"right":"left")+" click sends paired messages without moving the desktop cursor");
                Check(f.Points.TrueForAll(p=>p==target),"click messages retain the exact screen target, including negative monitor origins");
            }
            foreach(string reason in new[]{"stale","covered","held","focus","cursor","stop"}) {
                var f=new Fixture();using(var stop=new CancellationTokenSource()) {
                    var mouse=f.Mouse();
                    Action verify=delegate{f.Verify();if(reason=="covered")f.Covered=true;if(reason=="held")f.Held=true;if(reason=="focus")f.Focus=false;if(reason=="cursor")f.Cursor.Offset(20,0);if(reason=="stop")stop.Cancel();};
                    if(reason=="stale")f.Valid=false;
                    Reject(delegate{mouse.Click(target,true,75,verify,stop.Token);},reason+" before pressing aborts the click");
                    Check(!f.Messages.Contains(0x204),reason+" emits no mouse-down");
                }
            }
            foreach(string reason in new[]{"cursor","focus","stop","timeout"}) {
                var f=new Fixture();using(var stop=new CancellationTokenSource()) {
                    f.AfterSend=delegate(uint m){if(m==0x204){if(reason=="timeout")throw new InvalidOperationException("Timed out after delivery");}};
                    f.AfterWait=delegate(int ms){if(ms==75){if(reason=="cursor")f.Cursor.Offset(20,0);if(reason=="focus")f.Focus=false;if(reason=="stop")stop.Cancel();}};
                    Reject(delegate{f.Mouse().Click(target,true,75,f.Verify,stop.Token);},reason+" after pressing aborts the gesture");
                    Check(f.Messages[f.Messages.Count-1]==0x205&&f.Cancels==1,reason+" still releases the virtual button and runs cancellation");
                }
            }
            {
                var f=new Fixture();Point original=f.Cursor;
                Check(f.Mouse().Drag(target,destination,delegate{return f.Valid;},false,CancellationToken.None),"verified drag reaches the destination");
                Check(f.Messages.Contains(0x201)&&f.Messages[f.Messages.Count-1]==0x202&&f.Points[f.Points.Count-1]==destination&&f.Cursor==original,"drag releases at the destination without desktop movement");
                bool sawHeldMove=false;for(int i=0;i<f.Messages.Count;i++)if(f.Messages[i]==0x200&&f.Buttons[i]==1)sawHeldMove=true;
                Check(sawHeldMove,"drag moves carry the virtual left-button state");
            }
            foreach(string reason in new[]{"stale","cursor","stop"}) {
                var f=new Fixture();using(var stop=new CancellationTokenSource()) {
                    f.AfterWait=delegate(int ms){if(ms==50){if(reason=="stale")f.Valid=false;if(reason=="cursor")f.Cursor.Offset(20,0);if(reason=="stop")stop.Cancel();}};
                    if(reason=="stale")Check(!f.Mouse().Drag(target,destination,delegate{return f.Valid;},false,stop.Token),"changed destination prevents a completed drag");
                    else Reject(delegate{f.Mouse().Drag(target,destination,delegate{return f.Valid;},false,stop.Token);},reason+" cancels the drag before release");
                    Check(f.Messages[f.Messages.Count-1]==0x202&&f.Cancels==1,reason+" drag failure releases the virtual button");
                }
            }
            foreach(int delta in new[]{120,-120}) {
                var f=new Fixture();f.Mouse().Scroll(target,delta,f.Verify,CancellationToken.None);
                Check(f.Messages[f.Messages.Count-1]==0x20A&&f.Buttons[f.Buttons.Count-1]==unchecked((uint)(delta<<16))&&f.Verifies==1,"scroll encodes signed delta "+delta+" after verifying its target");
            }
            {
                var f=new Fixture();f.Valid=false;Reject(delegate{f.Mouse().Scroll(target,120,f.Verify,CancellationToken.None);},"stale scroll target is rejected");Check(!f.Messages.Contains(0x20A),"rejected scroll sends no wheel event");
                f=new Fixture();f.Mouse().DoubleRight(target,f.Verify,delegate{return f.Time;},CancellationToken.None);
                Check(f.Messages.FindAll(m=>m==0x204).Count==2&&f.Messages.FindAll(m=>m==0x205).Count==2,"double-right click preserves paired gestures and timing");
            }
        }
    }
}
