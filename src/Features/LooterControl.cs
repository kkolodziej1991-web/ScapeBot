using System;
using System.Drawing;
using System.Threading;
namespace LuaActions {
    internal sealed class LooterYieldException : Exception {public LooterYieldException():base("Looter yielded to manual mouse control."){} }
    internal sealed class LooterControl {
        readonly object sync=new object();Point previous;bool tracking;readonly bool virtualClicks;int mouseDepth,suspended,sequence;
        public readonly bool ManualOnly;public readonly string Hotkey;public readonly int Key;
        public LooterControl(bool manualOnly,string hotkey,bool virtualClicks=false){this.virtualClicks=virtualClicks;ManualOnly=manualOnly;Hotkey=hotkey;Key=ParseHotkey(hotkey);}
        public static int ParseHotkey(string key){int value=Native.ParseKey((key??"").Trim().ToUpperInvariant());if(value==27||value==32||value>=0x74&&value<=0x79||value>=37&&value<=40||value==65||value==68||value==83||value==87)throw new ArgumentException("Use a letter, number, F1-F4, F11 or F12. Movement keys and F5-F10 are reserved.");return value;}
        public bool Suspended {get{return Volatile.Read(ref suspended)!=0;}}public int Sequence {get{return Volatile.Read(ref sequence);}}
        public void Request(){Interlocked.Exchange(ref suspended,0);Interlocked.Increment(ref sequence);}
        public void Yield(){Interlocked.Exchange(ref suspended,1);}
        public void BeginMouse(Point cursor){lock(sync){if(!virtualClicks&&tracking&&mouseDepth==0&&Math.Abs(cursor.X-previous.X)+Math.Abs(cursor.Y-previous.Y)>3)Yield();if(Suspended)throw new LooterYieldException();mouseDepth++;}}
        public void EndMouse(Point cursor){lock(sync){previous=cursor;tracking=true;mouseDepth--;}}
        public void Start(Point cursor){lock(sync){previous=cursor;tracking=true;}}
        public void Observe(Point cursor){lock(sync){if(virtualClicks||!tracking||Volatile.Read(ref mouseDepth)>0)return;if(Math.Abs(cursor.X-previous.X)+Math.Abs(cursor.Y-previous.Y)>3)Yield();previous=cursor;}}

#if TESTS
internal static void Test(){var control=new LooterControl(true,"F11");control.Start(new Point(10,10));control.Observe(new Point(30,30));if(!control.Suspended)throw new Exception("Manual mouse movement must yield looter input.");control.Request();if(control.Suspended||control.Sequence!=1)throw new Exception("The shared hotkey must resume input and request one manual pass.");control.BeginMouse(new Point(30,30));control.Observe(new Point(100,100));control.EndMouse(new Point(10,10));if(control.Suspended)throw new Exception("The bot's own cursor movement must not trigger manual takeover.");bool yielded=false;try{control.BeginMouse(new Point(40,40));}catch(LooterYieldException){yielded=true;}if(!yielded)throw new Exception("A user cursor move between actions must be detected before the next bot mouse action.");var virtualControl=new LooterControl(false,"F11",true);virtualControl.Start(new Point(10,10));virtualControl.Observe(new Point(100,100));virtualControl.BeginMouse(new Point(200,200));virtualControl.EndMouse(new Point(200,200));if(virtualControl.Suspended)throw new Exception("Virtual clicks must allow manual cursor movement.");bool rejected=false;try{ParseHotkey("F8");}catch(ArgumentException){rejected=true;}if(!rejected)throw new Exception("Looter trigger must not override emergency stop.");}
#endif

    }
}
