using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;

namespace LuaActions {
    public static class MouseSafetyTests {
        sealed class Mouse {
            public Point Cursor;
            public bool Held,Down,Cancelled;
            public Action OnMove,AfterDown,OnWait;
            public readonly List<string> Events=new List<string>();
            public void Controls(){if(Held)throw new ControlsHeldException();}
            public void Position(Point point){Native.RequireCursor(point,Cursor);}
            public void Move(Point point){Cursor=point;Events.Add("move");if(OnMove!=null)OnMove();}
            public void Press(){Down=Held=true;Events.Add("down");if(AfterDown!=null)AfterDown();}
            public void Up(){Held=false;Events.Add("up");}
            public void Cancel(){Cancelled=true;Events.Add("cancel");}
            public void Click(Point point,CancellationToken token){
                Native.ClickGesture(point,Move,Press,delegate(bool completed){Events.Add(completed ? "complete" : "aborted");Up();},Cancel,
                    delegate{},Controls,Position,delegate(int ms){Events.Add("wait");if(OnWait!=null)OnWait();},token,50);
            }
        }
        sealed class InterruptedSink : IWindowActionSink {
            public Exception Error=new CursorMovedException(new Point(100,100),new Point(700,150));
            public Size ClientSize {get{return new Size(800,600);}}
            public void Check(){throw Error;}
            public bool TryCancelWalk(){return true;}
            public void Key(string key,int ms,CancellationToken token){Check();}
            public void Click(int x,int y,string button,CancellationToken token){Check();}
        }
        static void Check(bool ok,string message){if(!ok)throw new Exception(message);Console.WriteLine("PASS: mouse safety "+message);}
        static void Reject<T>(Action action,string message) where T:Exception {
            bool rejected=false;try{action();}catch(T){rejected=true;}Check(rejected,message);
        }
        public static void Run() {
            VerifyAtPress();
            var reported=new Point(-311,571);
            Native.RequireCursor(reported,new Point(-312,571));
            Check(true,"reported one-pixel rounding on a negative-origin monitor does not pause");
            for(int dx=-1;dx<=1;dx++)for(int dy=-1;dy<=1;dy++)Native.RequireCursor(reported,new Point(reported.X+dx,reported.Y+dy));
            Check(true,"one-pixel tolerance is symmetric on both axes");
            foreach(var outside in new[]{new Point(-313,571),new Point(-309,571),new Point(-311,569),new Point(-311,573)}) {
                Reject<CursorMovedException>(delegate{Native.RequireCursor(reported,outside);},"two-pixel displacement still rejects input");
            }
            var roundedMouse=new Mouse();roundedMouse.OnMove=delegate{roundedMouse.Cursor=new Point(-312,571);};
            roundedMouse.Click(reported,CancellationToken.None);
            Check(roundedMouse.Down && !roundedMouse.Cancelled && !roundedMouse.Held,"rounded click completes without cancellation or a stuck button");
            var point=new Point(400,300);var rune=new Point(700,150);
            var mouse=new Mouse();mouse.Click(point,CancellationToken.None);
            Check(!mouse.Held && !mouse.Cancelled && mouse.Cursor==point && mouse.Events.Contains("complete"),"ordinary click releases at its intended point");
            Check(mouse.Events.IndexOf("wait")<mouse.Events.IndexOf("down") && mouse.Events.LastIndexOf("wait")>mouse.Events.IndexOf("up"),"cursor settling precedes press and button release precedes the next gesture");
            mouse=new Mouse {Held=true};
            Reject<ControlsHeldException>(delegate{mouse.Click(rune,CancellationToken.None);},"held left button prevents even moving to the rune");
            Check(mouse.Events.Count==0,"preexisting button state cannot drag across inventory");
            mouse=new Mouse();mouse.OnMove=delegate{mouse.Cursor=rune;};
            Reject<CursorMovedException>(delegate{mouse.Click(point,CancellationToken.None);},"cursor displaced to rune after positioning prevents self-click");
            Check(!mouse.Down,"wrong actual cursor position never receives mouse down");
            mouse=new Mouse();mouse.OnMove=delegate{mouse.Held=true;};
            Reject<ControlsHeldException>(delegate{mouse.Click(point,CancellationToken.None);},"a new held button between movement and press blocks input");
            Check(!mouse.Down,"second button-state check runs before pressing");
            mouse=new Mouse();mouse.AfterDown=delegate{mouse.Cursor=rune;};
            Reject<CursorMovedException>(delegate{mouse.Click(point,CancellationToken.None);},"movement during a click aborts instead of completing a drag");
            Check(!mouse.Held && mouse.Cancelled && mouse.Events.IndexOf("cancel")<mouse.Events.IndexOf("up"),"interrupted click cancels before releasing the held button");
            mouse=new Mouse();mouse.AfterDown=delegate{throw new InvalidOperationException("input interrupted");};
            Reject<InvalidOperationException>(delegate{mouse.Click(point,CancellationToken.None);},"failure after button-down escapes the gesture");
            Check(!mouse.Held && mouse.Cancelled,"failed press still cancels and releases before another action");
            mouse=new Mouse();mouse.AfterDown=delegate{mouse.Cursor=rune;};
            Reject<InvalidOperationException>(delegate {
                Native.ClickGesture(point,mouse.Move,mouse.Press,delegate(bool completed){mouse.Up();},delegate{throw new InvalidOperationException("cleanup failed");},delegate{},mouse.Controls,mouse.Position,delegate{},CancellationToken.None,50);
            },"failed cancellation is reported");
            Check(!mouse.Held,"mouse button is released even if cursor cancellation fails");
            using(var stop=new CancellationTokenSource()) {
                mouse=new Mouse();mouse.AfterDown=stop.Cancel;
                Reject<OperationCanceledException>(delegate{mouse.Click(point,stop.Token);},"F8 during a held click is observed");
                Check(!mouse.Held && mouse.Cancelled,"F8 unwinds cursor state and releases the button");
            }
            using(var stop=new CancellationTokenSource()) {
                mouse=new Mouse();mouse.OnWait=stop.Cancel;
                Reject<OperationCanceledException>(delegate{mouse.Click(point,stop.Token);},"F8 during cursor settlement prevents pressing");
                Check(!mouse.Down,"cancellation before press emits no mouse down");
            }
            int reads=0;mouse=new Mouse();
            Reject<CursorMovedException>(delegate {
                Native.DragGesture(point,new Point(600,300),mouse.Move,mouse.Press,mouse.Up,mouse.Cancel,delegate{},delegate {
                    if(++reads==2)mouse.Cursor=rune;return true;
                },CancellationToken.None,mouse.Position,mouse.Controls);
            },"drift during slow container validation is detected before pickup");
            Check(!mouse.Down,"a validated loot slot cannot authorize picking up the rune under a displaced cursor");
            reads=0;mouse=new Mouse();
            Reject<CursorMovedException>(delegate {
                Native.DragGesture(point,new Point(600,300),mouse.Move,mouse.Press,mouse.Up,mouse.Cancel,delegate{},delegate {
                    if(++reads==3)mouse.Cursor=rune;return true;
                },CancellationToken.None,mouse.Position,mouse.Controls);
            },"drift during final container validation prevents drop");
            Check(mouse.Cancelled && !mouse.Held,"rejected container drop cancels and releases");
            mouse=new Mouse();mouse.AfterDown=delegate{mouse.Cursor=rune;};
            Reject<CursorMovedException>(delegate {
                Native.DragGesture(point,new Point(600,300),mouse.Move,mouse.Press,mouse.Up,mouse.Cancel,delegate{},delegate{return true;},CancellationToken.None,mouse.Position,mouse.Controls);
            },"drag checks cursor ownership before each intermediate move");
            Check(mouse.Cancelled && !mouse.Held,"interrupted drag cannot leave mouse held for healing");
            mouse=new Mouse();Point released=Point.Empty;
            bool sent=Native.DragGesture(point,new Point(600,300),mouse.Move,mouse.Press,mouse.Up,mouse.Cancel,delegate{},delegate{return true;},CancellationToken.None,mouse.Position,mouse.Controls,delegate(Point p){released=p;mouse.Up();});
            Check(sent && released==new Point(600,300) && !mouse.Held,"successful transfer releases at the verified destination");
            mouse=new Mouse();mouse.OnMove=delegate{mouse.Cursor=new Point(mouse.Cursor.X-1,mouse.Cursor.Y+1);};
            sent=Native.DragGesture(point,new Point(600,300),mouse.Move,mouse.Press,mouse.Up,mouse.Cancel,delegate{},delegate{return true;},CancellationToken.None,mouse.Position,mouse.Controls);
            Check(sent && !mouse.Held && !mouse.Cancelled,"one-pixel rounding across drag steps does not interrupt a verified transfer");
            using(var stop=new CancellationTokenSource()) {
                reads=0;mouse=new Mouse();
                Reject<OperationCanceledException>(delegate {
                    Native.DragGesture(point,new Point(600,300),mouse.Move,mouse.Press,mouse.Up,mouse.Cancel,delegate{},delegate{if(++reads==2)stop.Cancel();return true;},stop.Token,mouse.Position,mouse.Controls);
                },"stop arriving during source validation prevents pickup");
                Check(!mouse.Down,"cancelled validation does not briefly press the mouse");
            }
            var messages=new List<string>();var pause=new PauseSession(delegate{return true;},delegate{return false;},messages.Add);
            Reject<PauseInterrupted>(delegate{new PausableSink(new InterruptedSink(),pause).Click(400,300,"left",CancellationToken.None);},"cursor interference requests a recoverable pause");
            Check(pause.Requested && messages.Count==1 && messages[0].Contains("700,150"),"pause log records the actual unexpected mouse position");
            messages.Clear();pause=new PauseSession(delegate{return false;},delegate{return false;},messages.Add);
            Reject<PauseInterrupted>(pause.CheckInput,"lost focus requests a pause");
            Check(messages.Count==1 && messages[0].Contains("Game focus"),"focus pauses report their cause instead of only manual control");
            messages.Clear();pause=new PauseSession(delegate{return true;},delegate{return false;},messages.Add);
            Reject<PauseInterrupted>(delegate{new PausableSink(new InterruptedSink {Error=new ControlsHeldException(1)},pause).Check();},"held input still requests a recoverable pause");
            Check(messages.Count==1 && messages[0].Contains("Left mouse button"),"held-input pauses name the detected control");
            foreach(var desktop in new[]{new Rectangle(0,0,1920,1080),new Rectangle(-1920,-1080,3840,2160),new Rectangle(0,0,5120,1440)}) {
                foreach(var p in new[]{desktop.Location,new Point(desktop.Right-1,desktop.Bottom-1),new Point(desktop.Left+desktop.Width/2,desktop.Top+desktop.Height/2)}) {
                    var a=Native.AbsoluteMousePoint(p,desktop);
                    var decoded=new Point(desktop.Left+(int)((long)a.X*desktop.Width/65536),desktop.Top+(int)((long)a.Y*desktop.Height/65536));
                    if(decoded!=p)throw new Exception("Absolute mouse position drifted across display coordinates.");
                }
            }
            Check(true,"absolute event coordinates preserve pixel centres on multiple monitors with negative origins");
            Reject<InvalidOperationException>(delegate{Native.AbsoluteMousePoint(new Point(-1,0),new Rectangle(0,0,1920,1080));},"off-desktop mouse coordinates are rejected");
        }
        static void VerifyAtPress() {
            var point=new Point(400,300);var mouse=new Mouse();int reads=0;
            Native.ClickGesture(point,mouse.Move,mouse.Press,delegate(bool completed){mouse.Up();},mouse.Cancel,delegate{},mouse.Controls,mouse.Position,delegate(int ms){},CancellationToken.None,25,delegate {
                reads++;Check(mouse.Cursor==point && !mouse.Down,"UI verification runs after positioning and before press");
            });
            Check(reads==1 && mouse.Down && !mouse.Held,"verification is not repeated against state changed by a successful click");
            mouse=new Mouse();
            Reject<InvalidOperationException>(delegate {
                Native.ClickGesture(point,mouse.Move,mouse.Press,delegate(bool completed){mouse.Up();},mouse.Cancel,delegate{},mouse.Controls,mouse.Position,delegate(int ms){},CancellationToken.None,25,delegate {throw new InvalidOperationException("target replaced");});
            },"rejected UI verification propagates without pressing");
            Check(!mouse.Down && !mouse.Held && !mouse.Cancelled,"failed verification sends neither mouse-down nor unnecessary ESC");
            mouse=new Mouse();
            Reject<CursorMovedException>(delegate {
                Native.ClickGesture(point,mouse.Move,mouse.Press,delegate(bool completed){mouse.Up();},mouse.Cancel,delegate{},mouse.Controls,mouse.Position,delegate(int ms){},CancellationToken.None,25,delegate {mouse.Cursor=new Point(700,150);});
            },"cursor drift during UI read is checked after verification");
            Check(!mouse.Down,"slow UI read cannot authorize a click at the wrong cursor");
            mouse=new Mouse();
            Reject<ControlsHeldException>(delegate {
                Native.ClickGesture(point,mouse.Move,mouse.Press,delegate(bool completed){mouse.Up();},mouse.Cancel,delegate{},mouse.Controls,mouse.Position,delegate(int ms){},CancellationToken.None,25,delegate {mouse.Held=true;});
            },"user button press during verification is checked before bot press");
            Check(!mouse.Down,"verification cannot bypass held-input protection");
            using(var stop=new CancellationTokenSource()) {
                mouse=new Mouse();
                Reject<OperationCanceledException>(delegate {
                    Native.ClickGesture(point,mouse.Move,mouse.Press,delegate(bool completed){mouse.Up();},mouse.Cancel,delegate{},mouse.Controls,mouse.Position,delegate(int ms){},stop.Token,25,stop.Cancel);
                },"F8 during verification prevents mouse-down");
                Check(!mouse.Down,"stop is checked after the UI read");
            }
            Check(VerifiedInput.Button(VerifiedClickKind.RuneUse)=="right" && VerifiedInput.Button(VerifiedClickKind.RuneSelf)=="left" && VerifiedInput.HoldMs(VerifiedClickKind.ContainerOpen)==75 && VerifiedInput.HoldMs(VerifiedClickKind.RuneSelf)==50,"typed actions preserve rune button pairing and established click timings");
        }
    }
}
