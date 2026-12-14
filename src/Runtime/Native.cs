using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace LuaActions
{
    internal sealed class ControlsHeldException : InvalidOperationException {
        public ControlsHeldException(int key=0) : base((key==1 ? "Left mouse button" : key==2 ? "Right mouse button" : key==16 ? "Shift" : key==17 ? "Strg" : key==18 ? "Alt" : key==91 || key==92 ? "Windows key" : "Control key")+" held; input paused.") { }
    }
    internal sealed class CursorMovedException : InvalidOperationException {
        public CursorMovedException(Point expected,Point actual) : base("Mouse moved during bot input: expected "+expected.X+","+expected.Y+", observed "+actual.X+","+actual.Y+"; input paused.") { }
    }
    public static class Native
    {
        // Emergency containment: process/container identity does not establish
        // which UI widget occupies a calibrated pixel. No live drag is allowed
        // until both endpoints can be checked against current client UI data.
        // Intentionally not a setting users can accidentally re-enable.
        public static bool VerifiedDragAvailable {get {return false;}}
        public const string DragBlockedMessage="Ungeprueftes Ziehen gesperrt. Item-Loot und Leichenverschieben brauchen getrennte, frisch gepruefte Eingabepfade.";
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct MOUSE { public int x, y; public uint data, flags, time; public UIntPtr extra; }
        [StructLayout(LayoutKind.Sequential)] struct KEY { public ushort vk, scan; public uint flags, time; public UIntPtr extra; }
        [StructLayout(LayoutKind.Explicit)] struct UNION { [FieldOffset(0)] public MOUSE mouse; [FieldOffset(0)] public KEY key; }
        [StructLayout(LayoutKind.Sequential)] struct INPUT { public uint type; public UNION data; }
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint modifiers, uint key);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out RECT rect);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h, ref Point point);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT rect);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        internal static bool UnfocusedWindowAvailable(IntPtr window,int pid) {
            try{return Matches(window,pid)&&IsWindowVisible(window)&&!IsIconic(window)&&Bounds(window).Width>=100&&Bounds(window).Height>=100;}
            catch(InvalidOperationException){return false;}
        }
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out Point point);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
        [DllImport("user32.dll")] static extern uint SendInput(uint count, INPUT[] inputs, int size);
        [DllImport("user32.dll",SetLastError=true)] static extern IntPtr SendMessageTimeout(IntPtr h,uint message,UIntPtr wp,IntPtr lp,uint flags,uint timeout,out UIntPtr result);
        [DllImport("user32.dll")] static extern uint MapVirtualKey(uint key,uint mode);
        internal static void SkinKeyGesture(Action down,Action up,Action check,Action controls,Action<int> wait,int hold,CancellationToken token) {
            check();controls();token.ThrowIfCancellationRequested();
            try {down();wait(hold);token.ThrowIfCancellationRequested();check();}
            finally {up();}
        }
        internal static void VirtualSkinKey(IntPtr window,int vk,int hold,Action check,CancellationToken token) {
            uint scan=MapVirtualKey((uint)vk,0);uint bits=1|(scan<<16);if(vk>=37&&vk<=40)bits|=1u<<24;
            Action<bool> send=up=>{UIntPtr result;uint flags=up?bits|0xC0000000u:bits;
                if(SendMessageTimeout(window,up?0x101u:0x100u,new UIntPtr((uint)vk),new IntPtr(unchecked((int)flags)),2,250,out result)==IntPtr.Zero)
                    throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(),"Game window did not acknowledge skin hotkey.");};
            SkinKeyGesture(delegate{send(false);},delegate{send(true);},check,CheckControls,ms=>ActionWaitScope.Wait(ms,token),hold,token);
        }
        internal static IntPtr WindowMousePoint(Point point) {
            if(point.X<short.MinValue||point.Y<short.MinValue||point.X>short.MaxValue||point.Y>short.MaxValue)throw new ArgumentException("Virtual mouse coordinates out of range.");
            return new IntPtr(unchecked((int)(((uint)point.Y&65535)<<16|((uint)point.X&65535))));
        }
        static void WindowMouse(IntPtr window,uint message,Point point,uint buttons) {
            using(TradeInputTiming.Measure(message==0x200?TradeInputPart.MoveMessage:TradeInputPart.ButtonMessage))
            using(ActionWaitScope.Measure("Wait","client mouse message acknowledgement")) {
            UIntPtr result;
            if(SendMessageTimeout(window,message,new UIntPtr(buttons),WindowMousePoint(point),2,250,out result)==IntPtr.Zero)
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(),"Game window did not acknowledge mouse message.");
            }
        }
        internal static VirtualMouse VirtualMouseFor(IntPtr window,Action check,CancellationToken token,bool background=false,int pid=0,bool allowCursorMovement=false,bool reduceMoveRefresh=false,uint modifiers=0,bool cancelEscape=true) {
            Rectangle bounds=Bounds(window);
            return new VirtualMouse(delegate(uint message,Point target,uint buttons){
                Point relative=new Point(target.X-bounds.X,target.Y-bounds.Y);
                bool abort=relative==new Point(32766,32766)&&(message==0x200||message==0x202||message==0x205);
                if(!new Rectangle(Point.Empty,bounds.Size).Contains(relative)&&!abort)throw new InvalidOperationException("Virtual mouse point outside client.");
                if(background&&!Matches(window,pid))throw new InvalidOperationException("The selected game process changed.");
                WindowMouse(window,message,message==0x20A?target:relative,buttons|modifiers);
            },delegate{if(background)return Point.Empty;Point desktop;if(!GetCursorPos(out desktop))throw new InvalidOperationException("Cannot read desktop cursor.");return desktop;},
                delegate(Point target){if(!background&&!Owns(window,target))throw new InvalidOperationException("Virtual mouse point is covered.");},check,delegate{if(!background)CheckControls();},
                delegate{if(!cancelEscape)return;if(background)WindowKeyboard.Send(window,pid,new[]{27},10,delegate{if(!Matches(window,pid))throw new InvalidOperationException("Game process changed.");},CancellationToken.None);else if(GetForegroundWindow()==window)Key(27,10,CancellationToken.None);},delegate(int ms){ActionWaitScope.Wait(ms,token);},new Point(bounds.X+32766,bounds.Y+32766),allowCursorMovement,reduceMoveRefresh);
        }
        public static bool StopHeld { get { return (GetAsyncKeyState(0x77) & 0x8000) != 0; } }
        internal static bool KeyHeld(int key){return (GetAsyncKeyState(key)&0x8000)!=0;}
        public static Rectangle Bounds(IntPtr handle)
        {
            RECT rect; Point origin = Point.Empty;
            if (!GetClientRect(handle, out rect) || !ClientToScreen(handle, ref origin) || IsIconic(handle))
                throw new InvalidOperationException("Spielfenster nicht verfuegbar.");
            return new Rectangle(origin.X, origin.Y, rect.Right, rect.Bottom);
        }
        internal static Rectangle WindowBounds(IntPtr handle){RECT rect;if(!GetWindowRect(handle,out rect))throw new InvalidOperationException("Game window bounds are unavailable.");return Rectangle.FromLTRB(rect.Left,rect.Top,rect.Right,rect.Bottom);}
        public static bool Matches(IntPtr handle, int pid)
        {
            uint actual; GetWindowThreadProcessId(handle, out actual); return actual == pid;
        }
        public static bool Owns(IntPtr handle, Point point) { using(TradeInputTiming.Measure(TradeInputPart.OwnershipCheck))return GetAncestor(WindowFromPoint(point), 2) == handle; }
        public static Bitmap Capture(IntPtr handle, int pid, Rectangle relative)
        {
            Rectangle bounds = Bounds(handle);
            if (GetForegroundWindow() != handle || !Matches(handle, pid) || !new Rectangle(Point.Empty, bounds.Size).Contains(relative)) throw new InvalidOperationException("Aufnahme braucht das gewaehlte Spielfenster im Vordergrund.");
            for (int y = 0; y < 3; y++) for (int x = 0; x < 3; x++)
                if (!Owns(handle, new Point(bounds.X + relative.X + 1 + x * (relative.Width - 3) / 2, bounds.Y + relative.Y + 1 + y * (relative.Height - 3) / 2))) throw new InvalidOperationException("Aufnahmebereich verdeckt.");
            var image = new Bitmap(relative.Width, relative.Height);
            try
            {
                using (var graphics = Graphics.FromImage(image)) graphics.CopyFromScreen(new Point(bounds.X + relative.X, bounds.Y + relative.Y), Point.Empty, relative.Size);
                if (GetForegroundWindow() != handle || Bounds(handle) != bounds) throw new InvalidOperationException("Spielfenster waehrend Aufnahme geaendert.");
                return image;
            }
            catch { image.Dispose(); throw; }
        }
        public static bool ControlsReleased { get { foreach (int key in new[] { 16, 17, 18, 91, 92, 1, 2 }) if ((GetAsyncKeyState(key) & 0x8000) != 0) return false; return true; } }
        [ThreadStatic] static bool ownedTradeControl;
        internal static void WithOwnedTradeControl(Action action){
            if(ownedTradeControl)throw new InvalidOperationException("Nested trade Ctrl gesture is unavailable.");
            ownedTradeControl=true;try{action();}finally{ownedTradeControl=false;}
        }
        internal static void TradeControl(bool up){
            Send(new INPUT {type=1,data=new UNION {key=new KEY {vk=162,flags=up?2u:0u}}});
            var timer=System.Diagnostics.Stopwatch.StartNew();
            while(KeyHeld(162)==up){if(timer.ElapsedMilliseconds>=200)throw new InvalidOperationException("Windows Ctrl "+(up?"release":"press")+" was not confirmed.");Thread.Sleep(1);}
        }
        public static void CheckControls()
        {
            using(TradeInputTiming.Measure(TradeInputPart.ControlsCheck))
            foreach (int key in new[] { 16, 17, 18, 91, 92, 1, 2 })
                if ((GetAsyncKeyState(key) & 0x8000) != 0 && !(key==17&&ownedTradeControl&&!KeyHeld(163))) throw new ControlsHeldException(key);
        }
        public static int ParseKey(string name)
        {
            string key = name.ToUpperInvariant();
            if (key.Length == 1 && ((key[0] >= 'A' && key[0] <= 'Z') || (key[0] >= '0' && key[0] <= '9'))) return key[0];
            int number;
            if (key.StartsWith("F") && Int32.TryParse(key.Substring(1), out number) && number >= 1 && number <= 12 && number != 8 && number != 9 && number != 10) return 111 + number;
            switch (key)
            {
                case "SPACE": return 32; case "COMMA": return 188; case "ESC": return 27; case "ENTER": return 13;
                case "^": return 220; // German keyboard circumflex key (VK_OEM_5).
                case "UP": return 38; case "DOWN": return 40; case "LEFT": return 37; case "RIGHT": return 39;
            }
            throw new ArgumentException("Taste nicht unterstuetzt: " + name + ". F8: STOPP, F9: Pause, F10: Runenaufnahme.");
        }
        static void Send(INPUT input)
        {
            if (SendInput(1, new[] { input }, Marshal.SizeOf(typeof(INPUT))) != 1)
                throw new InvalidOperationException("Windows hat die Eingabe nicht angenommen.");
        }
        static void Release(INPUT input)
        {
            if (SendInput(1, new[] { input }, Marshal.SizeOf(typeof(INPUT))) != 1) Send(input);
        }
        public static void Key(int vk, int hold, CancellationToken token)
        {
            uint extended = vk >= 37 && vk <= 40 ? 1u : 0u;
            var down = new INPUT { type = 1, data = new UNION { key = new KEY { vk = (ushort)vk, flags = extended } } };
            var up = new INPUT { type = 1, data = new UNION { key = new KEY { vk = (ushort)vk, flags = extended | 2 } } };
            token.ThrowIfCancellationRequested();
            try { Send(down); ActionWaitScope.Wait(hold,token); }
            finally { Release(up); }
        }
        public static void Chord(int firstVk, int secondVk, int hold, CancellationToken token)
        {
            var firstDown = new INPUT { type = 1, data = new UNION { key = new KEY { vk = (ushort)firstVk, flags = 0 } } };
            var secondDown = new INPUT { type = 1, data = new UNION { key = new KEY { vk = (ushort)secondVk, flags = 0 } } };
            var firstUp = new INPUT { type = 1, data = new UNION { key = new KEY { vk = (ushort)firstVk, flags = 2 } } };
            var secondUp = new INPUT { type = 1, data = new UNION { key = new KEY { vk = (ushort)secondVk, flags = 2 } } };
            token.ThrowIfCancellationRequested();
            bool firstSent=false,secondSent=false;
            try { Send(firstDown);firstSent=true;Send(secondDown);secondSent=true;ActionWaitScope.Wait(hold,token); }
            finally {
                try { if(secondSent)Release(secondUp); }
                finally { if(firstSent)Release(firstUp); }
            }
        }
        internal static Point AbsoluteMousePoint(Point point,Rectangle desktop) {
            if(desktop.Width<=0 || desktop.Height<=0 || desktop.Width>65536 || desktop.Height>65536 || !desktop.Contains(point))throw new InvalidOperationException("Mouse point is outside the desktop.");
            // Map to the centre of each pixel, including negative monitor origins.
            return new Point((int)(((long)(point.X-desktop.Left)*2+1)*65536/(2*desktop.Width)),(int)(((long)(point.Y-desktop.Top)*2+1)*65536/(2*desktop.Height)));
        }
        static INPUT MouseAt(Point point,uint buttonFlags) {
            var absolute=AbsoluteMousePoint(point,SystemInformation.VirtualScreen);
            return new INPUT {data=new UNION {mouse=new MOUSE {x=absolute.X,y=absolute.Y,flags=0xE001u|buttonFlags}}}; // absolute virtual desktop, MOVE, NOCOALESCE
        }
        static void ReleaseMouseAt(Point point,uint flag) {
            try { Release(MouseAt(point,flag)); }
            catch { Release(new INPUT {data=new UNION {mouse=new MOUSE {flags=flag}}});throw; }
        }
        static void MoveMouse(IntPtr window,Point point) {
            if(!Owns(window,point))throw new InvalidOperationException("Mouse point is covered.");
            Send(MouseAt(point,0));
        }
        internal static void RequireCursor(Point expected,Point actual) {
            // Absolute virtual-desktop input can round by one screen pixel.
            // Keep this far inside the container-slot guard's five-pixel inset.
            if(Math.Abs((long)actual.X-expected.X)>1 || Math.Abs((long)actual.Y-expected.Y)>1)throw new CursorMovedException(expected,actual);
        }
        static void CheckCursor(IntPtr window,Point expected) {
            Point actual;if(!GetCursorPos(out actual))throw new InvalidOperationException("Could not read the mouse position.");
            RequireCursor(expected,actual);
            if(!Owns(window,expected) || !Owns(window,actual))throw new InvalidOperationException("Mouse point is covered.");
        }
        // Test the actual gesture with fake mouse state. Move/press events carry
        // the same absolute point, so a delayed move cannot press at the rune
        // while intending to click the character. Abort drift before releasing.
        internal static void ClickGesture(Point point,Action<Point> move,Action down,Action<bool> up,Action cancel,Action check,Action controls,Action<Point> position,Action<int> wait,CancellationToken token,int holdMs,Action verifyBeforePress=null,int settleMs=20,Action verifyBeforeRelease=null) {
            check();controls();token.ThrowIfCancellationRequested();
            move(point);wait(settleMs);check();token.ThrowIfCancellationRequested();
            if(verifyBeforePress!=null)verifyBeforePress();
            // Verification may take time. Focus, stop, held buttons and cursor
            // ownership must still be checked after it, before mouse-down.
            check();controls();token.ThrowIfCancellationRequested();position(point);
            bool completed=false;
            try {
                down();
                wait(holdMs);token.ThrowIfCancellationRequested();check();position(point);
                if(verifyBeforeRelease!=null){verifyBeforeRelease();check();position(point);token.ThrowIfCancellationRequested();}
                completed=true;
            } finally {try {if(!completed)cancel();}finally {up(completed);}}
            // A button-up is queued input, not proof the game has processed it.
            // Keep the cursor still briefly before the next mouse gesture.
            wait(settleMs);check();controls();token.ThrowIfCancellationRequested();
        }
        public static void Click(IntPtr window, Point point, bool right, Action check, CancellationToken token, int holdMs=25,Action verifyBeforePress=null,Action verifyBeforeRelease=null)
        {
            uint downFlag=right ? 8u : 2u,upFlag=right ? 16u : 4u;
            ClickGesture(point,delegate(Point p){MoveMouse(window,p);},delegate {Send(MouseAt(point,downFlag));},
                delegate(bool complete){if(complete)ReleaseMouseAt(point,upFlag);else Release(new INPUT {data=new UNION {mouse=new MOUSE {flags=upFlag}}});},
                delegate {if(GetForegroundWindow()==window)Key(27,10,CancellationToken.None);},check,CheckControls,
                delegate(Point p){CheckCursor(window,p);},delegate(int ms){ActionWaitScope.Wait(ms,token);},token,holdMs,verifyBeforePress,20,verifyBeforeRelease);
        }
        internal static void DoubleRightGesture(Point point,Action<Point> move,Action down,Action<bool> up,Action cancel,Action check,Action controls,Action<Point> position,Action<int> wait,Func<long> milliseconds,Action verify,CancellationToken token){
            long firstDown=-1;int presses=0;
            Action press=delegate{if(presses++==0)firstDown=milliseconds();down();};
            ClickGesture(point,move,press,up,cancel,check,controls,position,wait,token,40,verify);
            ClickGesture(point,move,press,up,cancel,check,controls,position,wait,token,40,delegate{if(firstDown<0||milliseconds()-firstDown>250)throw new InputTargetChangedException("Alchemy double-click timing exceeded; no second click sent.",null);});
        }
        internal static void DoubleRightClick(IntPtr window,Point point,Action check,Action verify,CancellationToken token){
            var clock=System.Diagnostics.Stopwatch.StartNew();
            DoubleRightGesture(point,delegate(Point p){MoveMouse(window,p);},delegate{Send(MouseAt(point,8u));},delegate(bool complete){if(complete)ReleaseMouseAt(point,16u);else Release(new INPUT {data=new UNION {mouse=new MOUSE {flags=16u}}});},delegate{},check,CheckControls,delegate(Point p){CheckCursor(window,p);},delegate(int ms){ActionWaitScope.Wait(ms,token);},delegate{return clock.ElapsedMilliseconds;},verify,token);
        }
        // The same bounded gesture is exercised by tests without user32 input.
        internal static void ScrollContainer(IntPtr window,Point point,int delta,Action check,Action verify,CancellationToken token){check();CheckControls();token.ThrowIfCancellationRequested();if(delta!=120&&delta!=-120)throw new ArgumentException("Invalid container scroll step.");MoveMouse(window,point);ActionWaitScope.Wait(10,token);verify();check();CheckControls();CheckCursor(window,point);token.ThrowIfCancellationRequested();if(!Owns(window,point))throw new InputTargetChangedException("Container scroll point is covered.",null);Send(new INPUT {data=new UNION {mouse=new MOUSE {data=unchecked((uint)delta),flags=0x0800}}});}
        static readonly Random cursorVariation=new Random();
        static int CursorOffset(){lock(cursorVariation)return cursorVariation.Next(-3,4);}
        internal static bool DragGesture(Point from,Point to,Action<Point> move,Action down,Action up,Action cancel,Action check,Func<bool> validate,CancellationToken token,Action<Point> position=null,Action controls=null,Action<Point> releaseAt=null,bool instant=false,bool varied=false,Action<int> wait=null,Func<int> variation=null,int? dropSettleMs=null,Action<int> waitBeforeDrop=null)
        {
            if(dropSettleMs.HasValue&&(dropSettleMs.Value<0||dropSettleMs.Value>1000))throw new ArgumentOutOfRangeException("dropSettleMs");
            Action<int> delay=wait??delegate(int ms){ActionWaitScope.Wait(ms,token);};
            check(); token.ThrowIfCancellationRequested();
            if(!validate()) return false;
            if(controls!=null)controls();
            move(from); check();
            delay(instant?10:20);
            if(!validate())return false;
            if(controls!=null)controls();
            if(position!=null)position(from);
            check();token.ThrowIfCancellationRequested();
            bool dropped=false;
            var expected=from;
            try {
                down();
                for(int i=instant?1:0;i<=3;i++) {
                    delay(instant?5:25);
                    check();
                    if(position!=null)position(expected);
                    expected=new Point(from.X+(to.X-from.X)*i/3,from.Y+(to.Y-from.Y)*i/3);
                    if(varied&&i>0&&i<3){int offset=Math.Max(-3,Math.Min(3,(variation??CursorOffset)()));double length=Math.Sqrt((double)(to.X-from.X)*(to.X-from.X)+(double)(to.Y-from.Y)*(to.Y-from.Y));if(length>0)expected.Offset((int)Math.Round(-(to.Y-from.Y)*offset/length),(int)Math.Round((to.X-from.X)*offset/length));}
                    move(expected);
                }
                // Allow the client to process the final mouse-move before button
                // release. This wait is confined to a drag, never route walking.
                if(dropSettleMs.HasValue&&waitBeforeDrop!=null)waitBeforeDrop(dropSettleMs.Value);else delay(dropSettleMs??(instant?15:50));
                check(); token.ThrowIfCancellationRequested();
                if(!validate()) return false;
                if(position!=null)position(to);
                dropped=true; return true;
            }
            finally {
                try { if(!dropped) cancel(); }
                finally {
                    if(dropped && releaseAt!=null)releaseAt(to);else up();
                    if(dropped) {
                        delay(instant?10:20);
                        if(controls!=null)controls();
                    }
                }
            }
        }
        public static bool Drag(IntPtr window,Point from,Point to,Action check,Func<bool> validate,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if(!VerifiedDragAvailable)return false;
            return DragGesture(from,to,delegate(Point p) {
                if(!Owns(window,p)) throw new InvalidOperationException("Ziehpunkt verdeckt.");
                MoveMouse(window,p);
            },delegate { Send(MouseAt(from,2)); },
            delegate { Release(new INPUT { data=new UNION { mouse=new MOUSE { flags=4 } } }); },
            delegate { if(GetForegroundWindow()==window) Key(27,10,CancellationToken.None); },check,validate,token,delegate(Point p){CheckCursor(window,p);},CheckControls,delegate(Point p){ReleaseMouseAt(p,4);});
        }
        internal static bool DragContainer(IntPtr window,Point from,Point to,Action check,ContainerDragCheck guard,Func<bool> validate,CancellationToken token,bool instant=false,bool varied=false) {
            if(guard==null)throw new ArgumentNullException("guard");
            return DragVerified(window,from,to,check,guard.Verify,validate,token,instant,varied);
        }
        internal static bool DragVerified(IntPtr window,Point from,Point to,Action check,Func<bool> verifyUi,Func<bool> validate,CancellationToken token,bool instant=false,bool varied=false) {
            if(verifyUi==null)throw new ArgumentNullException("verifyUi");
            return DragGesture(from,to,delegate(Point p) {
                if(!Owns(window,p))throw new InvalidOperationException("Ziehpunkt verdeckt.");
                MoveMouse(window,p);
            },delegate {Send(MouseAt(from,2));},
            delegate {Release(new INPUT {data=new UNION {mouse=new MOUSE {flags=4}}});},
            delegate {if(GetForegroundWindow()==window) {Key(27,10,CancellationToken.None);Thread.Sleep(20);}},
            check,delegate {check();return Owns(window,from) && Owns(window,to) && verifyUi() && validate();},token,delegate(Point p){CheckCursor(window,p);},CheckControls,delegate(Point p){ReleaseMouseAt(p,4);},instant,varied);
        }
    }

    public interface IWindowActionSink : IActionSink
    {
        Size ClientSize { get; }
        bool TryCancelWalk();
    }
    public interface IItemDragSink
    {
        bool CanDrag {get;}
        bool Drag(int x,int y,int toX,int toY,Func<bool> validate,CancellationToken token);
    }
    public interface ILootClickSink
    {
        void LootClick(int x,int y,CancellationToken token);
    }
    public sealed class LiveSink : IWindowActionSink, IDiagonalActionSink, IItemDragSink, ILootClickSink, IRuneClickSink, IVerifiedContainerDragSink, IVerifiedGroundDragSink, IVerifiedClickSink,IVerifiedContainerScrollSink,ISkinActivationSink,IBackpackSwapSink,ITradeMacroDragSink,ITradeQuantityShortcutSink,ITradeBuyBurstSink
    {
        public bool CanDrag {get {return Native.VerifiedDragAvailable;}}
        readonly IntPtr window;
        readonly int pid;
        readonly bool virtualClicks,allowVirtualCursorMovement;readonly bool fastRunes;readonly bool background;readonly Action backgroundGuard;
        readonly VirtualLootSpeed virtualLootSpeed;readonly Func<VirtualLootSpeed> adaptiveSpeed;
        VirtualLootSpeed LootSpeed {get{return adaptiveSpeed==null?virtualLootSpeed:adaptiveSpeed();}}
        readonly Rectangle bounds;
        readonly bool instantContainers,variedContainers,restoreCursor;readonly int actionDelayMs;
        public LiveSink(IntPtr window, int pid,bool instantContainers=false,bool variedContainers=false,bool restoreCursor=false,int actionDelayMs=0,bool virtualClicks=false,VirtualLootSpeed virtualLootSpeed=VirtualLootSpeed.Normal,bool fastRunes=false,bool background=false,Action backgroundGuard=null,Func<VirtualLootSpeed> adaptiveSpeed=null,bool allowVirtualCursorMovement=false) { this.adaptiveSpeed=adaptiveSpeed; this.background=background;this.backgroundGuard=backgroundGuard;this.fastRunes=fastRunes;this.window = window; this.pid = pid;this.instantContainers=instantContainers;this.variedContainers=variedContainers;this.restoreCursor=restoreCursor;this.actionDelayMs=actionDelayMs;this.virtualClicks=virtualClicks||background;this.allowVirtualCursorMovement=allowVirtualCursorMovement;if(allowVirtualCursorMovement&&!this.virtualClicks)throw new ArgumentException("Cursor movement requires virtual mouse input.");this.virtualLootSpeed=virtualClicks?virtualLootSpeed:VirtualLootSpeed.Normal; bounds = Native.Bounds(window); }
        void CheckControls(){if(!background)Native.CheckControls();}
        void CheckInput(){Check();if(background&&backgroundGuard!=null)backgroundGuard();}
        public Size ClientSize { get { return bounds.Size; } }
        void IVerifiedContainerScrollSink.ScrollContainer(Point point,int delta,Action verify,CancellationToken token){CheckInput();CheckControls();token.ThrowIfCancellationRequested();if(!new Rectangle(Point.Empty,bounds.Size).Contains(point))throw new InvalidOperationException("Scroll point outside the client.");Point target=new Point(bounds.X+point.X,bounds.Y+point.Y);Action guarded=delegate{CheckInput();verify();};if(virtualClicks){Virtual(token).Scroll(target,delta,guarded,token);return;}MouseAction(target,delegate{Native.ScrollContainer(window,target,delta,Check,guarded,token);},token);}
        internal bool ReducedTradeMouseMoves {get;set;}
        internal bool HuntRuneTiming {get;set;}
        VirtualMouse Virtual(CancellationToken token,bool reduceMoveRefresh=false) {if(actionDelayMs>0)ActionWaitScope.Wait(actionDelayMs,token);Check();CheckControls();token.ThrowIfCancellationRequested();return Native.VirtualMouseFor(window,Check,token,background,pid,allowVirtualCursorMovement,reduceMoveRefresh);}
        public Bitmap Capture(Rectangle relative) { Check(); return Native.Capture(window, pid, relative); }
        public bool TryCancelWalk()
        {
            try
            {
                if (!Native.Matches(window, pid) || (!background&&Native.GetForegroundWindow() != window) || Native.Bounds(window) != bounds) return false;
                if(background&&backgroundGuard!=null)backgroundGuard();
                CheckControls();if(background)WindowKeyboard.Send(window,pid,new[]{27},20,delegate{if(!Native.Matches(window,pid))throw new InvalidOperationException("Game process changed.");},CancellationToken.None);else Native.Key(27,20,CancellationToken.None);return true;
            }
            catch { return false; }
        }
        public void Check()
        {
            using(TradeInputTiming.Measure(TradeInputPart.WindowCheck)){
            if (Native.StopHeld) throw new OperationCanceledException();
            if(background&&!Native.UnfocusedWindowAvailable(window,pid))throw new BackgroundInputUnavailableException("Unfocused hunt paused: game window unavailable or minimized.");
            if (!Native.Matches(window, pid) || (!background&&Native.GetForegroundWindow() != window)) throw new InvalidOperationException("Spielfokus verloren; Sitzung gestoppt.");
            if (Native.Bounds(window) != bounds) throw new InvalidOperationException("Fenster verschoben oder skaliert; Sitzung gestoppt.");
            }
        }
        public void Key(string key, int holdMs, CancellationToken token)
        {
            CheckInput(); CheckControls(); token.ThrowIfCancellationRequested();if(background)WindowKeyboard.Send(window,pid,new[]{Native.ParseKey(key)},holdMs,Check,token);else Native.Key(Native.ParseKey(key),holdMs,token);
        }
        void ISkinActivationSink.ActivateSkin(string key,int hold,CancellationToken token) {
            if(background){Key(key,hold,token);return;}
            if(virtualClicks&&virtualLootSpeed!=VirtualLootSpeed.Normal)Native.VirtualSkinKey(window,Native.ParseKey(key),VirtualLootTiming.Hold(virtualLootSpeed,hold),Check,token);
            else Key(key,hold,token);
        }
        public void Chord(string horizontal, string vertical, int holdMs, CancellationToken token)
        {
            CheckInput(); CheckControls(); token.ThrowIfCancellationRequested();
            if(background)WindowKeyboard.Send(window,pid,new[]{Native.ParseKey(horizontal),Native.ParseKey(vertical)},holdMs,Check,token);else Native.Chord(Native.ParseKey(horizontal),Native.ParseKey(vertical),holdMs,token);
        }
        public void Click(int x, int y, string button, CancellationToken token)
        { ClickCore(x,y,button,25,token,null,true); }
        public void LootClick(int x,int y,CancellationToken token)
        { ClickCore(x,y,"right",75,token,null,true); }
        void MouseAction(Point end,Action action,CancellationToken token,params Point[] otherOwned){if(actionDelayMs>0){Point beforeDelay=Cursor.Position;ActionWaitScope.Wait(actionDelayMs,token);Point afterDelay=Cursor.Position;if(Math.Abs(beforeDelay.X-afterDelay.X)+Math.Abs(beforeDelay.Y-afterDelay.Y)>3)throw new CursorMovedException(beforeDelay,afterDelay);}if(!restoreCursor){action();return;}CursorRestoration.Run(action,delegate{return Cursor.Position;},delegate(Point p){Cursor.Position=p;},delegate{return Native.GetForegroundWindow()==window&&Native.ControlsReleased&&!Native.StopHeld;},end,otherOwned);}
        public void RuneClick(int x,int y,string button,CancellationToken token)
        { ClickCore(x,y,button,button=="right" ? 75 : 50,token); }
        bool IVerifiedClickSink.CanVerifyClicks {get{return true;}}
        void IVerifiedClickSink.ClickVerified(Point point,VerifiedClickKind kind,Action verifyBeforePress,CancellationToken token) {
            if(verifyBeforePress==null)throw new ArgumentNullException("verifyBeforePress");
            if(kind==VerifiedClickKind.AlchemyStart){CheckInput();CheckControls();token.ThrowIfCancellationRequested();if(point.X<0||point.Y<0||point.X>=bounds.Width||point.Y>=bounds.Height)throw new ArgumentException("Alchemy click is outside the game window.");Point target=new Point(bounds.X+point.X,bounds.Y+point.Y);if(virtualClicks){var clock=Stopwatch.StartNew();Virtual(token).DoubleRight(target,verifyBeforePress,delegate{return clock.ElapsedMilliseconds;},token);return;}MouseAction(target,delegate{Native.DoubleRightClick(window,target,Check,verifyBeforePress,token);},token);return;}
            bool quickRune=fastRunes&&VerifiedInput.IsRune(kind);
            bool fast=VerifiedInput.UsesLootTiming(kind);
            int hold=quickRune?8:VerifiedInput.HoldMs(kind,virtualClicks && HuntRuneTiming);
            ClickCore(point.X,point.Y,VerifiedInput.Button(kind),hold,token,verifyBeforePress,fast,kind==VerifiedClickKind.TargetAttack||kind==VerifiedClickKind.MovingLoot,quickRune||kind==VerifiedClickKind.FastSequenceClick,kind==VerifiedClickKind.MovingLoot,kind==VerifiedClickKind.MaxSequenceClick,kind==VerifiedClickKind.MaxSequenceClick&&ReducedTradeMouseMoves);
        }
        void ClickCore(int x,int y,string button,int holdMs,CancellationToken token,Action verifyBeforePress=null,bool accelerate=false,bool verifyRelease=false,bool quickClick=false,bool movingLoot=false,bool maxInput=false,bool reduceMoveRefresh=false)
        {
            if(button!="left" && button!="right")throw new ArgumentException("Unknown mouse button.");
            CheckInput(); CheckControls(); token.ThrowIfCancellationRequested();
            if(background){var verify=verifyBeforePress;verifyBeforePress=delegate{if(verify!=null)verify();CheckInput();};}
            if (x < 0 || y < 0 || x >= bounds.Width || y >= bounds.Height) throw new ArgumentException("Klick liegt ausserhalb des Spielfensters.");
            Point target=new Point(bounds.X+x,bounds.Y+y);
            if(virtualClicks){Virtual(token,reduceMoveRefresh).Click(target,button=="right",instantContainers?Math.Min(holdMs,25):holdMs,verifyBeforePress,token,(movingLoot||maxInput)?VirtualLootSpeed.Max:quickClick?VirtualLootSpeed.Fast:accelerate?LootSpeed:VirtualLootSpeed.Normal,verifyRelease?verifyBeforePress:null);return;}
            MouseAction(target,delegate{Native.Click(window,target,button=="right",Check,token,instantContainers?Math.Min(holdMs,25):holdMs,verifyBeforePress,verifyRelease?verifyBeforePress:null);},token);
        }
        public bool Drag(int x,int y,int toX,int toY,Func<bool> validate,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();if(!CanDrag)return false;
            Check(); CheckControls(); token.ThrowIfCancellationRequested();
            var area=new Rectangle(Point.Empty,bounds.Size);
            if(!area.Contains(x,y) || !area.Contains(toX,toY)) throw new ArgumentException("Ziehpunkt ausserhalb des Spielfensters.");
            return Native.Drag(window,new Point(bounds.X+x,bounds.Y+y),new Point(bounds.X+toX,bounds.Y+toY),Check,validate,token);
        }
        bool IVerifiedContainerDragSink.DragContainer(Point from,Point to,ContainerDragCheck guard,Func<bool> validate,CancellationToken token) {
            CheckInput();CheckControls();token.ThrowIfCancellationRequested();
            if(!new Rectangle(Point.Empty,bounds.Size).Contains(from) || !new Rectangle(Point.Empty,bounds.Size).Contains(to))throw new InvalidOperationException("Lootpunkt ausserhalb des Clients.");
            Point start=new Point(bounds.X+from.X,bounds.Y+from.Y),end=new Point(bounds.X+to.X,bounds.Y+to.Y);
            if(virtualClicks){if(guard==null)throw new ArgumentNullException("guard");return Virtual(token).Drag(start,end,delegate{CheckInput();return guard.Verify()&&validate();},instantContainers,token,LootSpeed);}
            bool sent=false;MouseAction(end,delegate{sent=Native.DragContainer(window,start,end,Check,guard,validate,token,instantContainers,variedContainers);},token,start);return sent;
        }
        bool ITradeMacroDragSink.DragTrade(Point from,Point to,int settleMs,Func<bool> verify,CancellationToken token,bool fastInput,bool maxSpeed){
            CheckInput();CheckControls();token.ThrowIfCancellationRequested();
            if(!virtualClicks||verify==null)throw new InvalidOperationException("Trade macros require verified virtual mouse input.");
            var area=new Rectangle(Point.Empty,bounds.Size);
            if(!area.Contains(from)||!area.Contains(to))throw new InvalidOperationException("Trade drag is outside the client.");
            var start=new Point(bounds.X+from.X,bounds.Y+from.Y);var end=new Point(bounds.X+to.X,bounds.Y+to.Y);
            return Virtual(token,maxSpeed&&ReducedTradeMouseMoves).Drag(start,end,delegate{CheckInput();return verify();},false,token,maxSpeed?VirtualLootSpeed.Max:fastInput?VirtualLootSpeed.Fast:VirtualLootSpeed.Normal,settleMs);
        }
        void ITradeQuantityShortcutSink.SetMaximum(Point point,Action verify,CancellationToken token){
            CheckInput();CheckControls();token.ThrowIfCancellationRequested();
            if(background)throw new InvalidOperationException("Ctrl maximum requires the selected game in the foreground.");
            if(!virtualClicks||!new Rectangle(Point.Empty,bounds.Size).Contains(point))throw new InvalidOperationException("Quantity shortcut requires a valid virtual click target.");
            WindowKeyboard.ControlScope(Native.TradeControl,delegate{
                Native.WithOwnedTradeControl(delegate{
                    ActionWaitScope.Wait(25,token,"trade Ctrl press");CheckInput();CheckControls();
                    Action guarded=delegate{CheckInput();if(!Native.KeyHeld(162))throw new InvalidOperationException("Ctrl was released before the maximum click completed.");};
                    Native.VirtualMouseFor(window,guarded,token,false,pid,allowVirtualCursorMovement,false,8,false).Click(new Point(bounds.X+point.X,bounds.Y+point.Y),false,0,verify,token,VirtualLootSpeed.Max);
                    ActionWaitScope.Wait(50,token,"trade Ctrl click dispatch");CheckInput();CheckControls();
                });
            },CheckInput,token);
        }
        void ITradeBuyBurstSink.BuyBurst(Point point,int count,int gap,Action verify,CancellationToken token){
            CheckInput();CheckControls();token.ThrowIfCancellationRequested();
            if(!virtualClicks||!new Rectangle(Point.Empty,bounds.Size).Contains(point))throw new InvalidOperationException("Queued Buy requires a valid virtual click target.");
            var queue=new WindowBuyQueue(window,pid);var screen=new Point(bounds.X+point.X,bounds.Y+point.Y);
            TradeBuyBurst.Run(point,count,gap,queue.Enqueue,queue.Drain,verify,delegate{CheckInput();CheckControls();if(!Native.Owns(window,screen))throw new InvalidOperationException("Queued Buy point is covered.");},ms=>ActionWaitScope.Wait(ms,token),token);
        }
        bool IBackpackSwapSink.Swap(Point from,Point to,Func<bool> verify,CancellationToken token){
            CheckInput();CheckControls();token.ThrowIfCancellationRequested();
            var area=new Rectangle(Point.Empty,bounds.Size);
            if(!area.Contains(from)||!area.Contains(to))throw new InvalidOperationException("Backpack swap is outside the client.");
            Point start=new Point(bounds.X+from.X,bounds.Y+from.Y),end=new Point(bounds.X+to.X,bounds.Y+to.Y);
            if(virtualClicks)return Virtual(token).Drag(start,end,delegate{CheckInput();return verify();},instantContainers,token,LootSpeed);
            bool sent=false;MouseAction(end,delegate{sent=Native.DragVerified(window,start,end,Check,verify,delegate{return true;},token);},token,start);return sent;
        }
        bool IVerifiedGroundDragSink.DragGround(Point from,Point to,GroundDragCheck guard,Func<bool> validate,CancellationToken token) {
            CheckInput();CheckControls();token.ThrowIfCancellationRequested();
            if(guard==null || !new Rectangle(Point.Empty,bounds.Size).Contains(from) || !new Rectangle(Point.Empty,bounds.Size).Contains(to))return false;
            Point start=new Point(bounds.X+from.X,bounds.Y+from.Y),end=new Point(bounds.X+to.X,bounds.Y+to.Y);
            if(virtualClicks)return Virtual(token).Drag(start,end,delegate{CheckInput();return guard.Verify()&&validate();},false,token,LootSpeed);
            bool sent=false;MouseAction(end,delegate{sent=Native.DragVerified(window,start,end,Check,guard.Verify,validate,token);},token,start);return sent;
        }
    }
}
