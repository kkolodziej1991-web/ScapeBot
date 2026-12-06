using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace LuaActions {
    public static class BackgroundInputTests {
        sealed class Receiver : Form {
            public readonly List<string> Keys=new List<string>();
            public readonly List<int> MouseMessages=new List<int>();
            protected override bool ShowWithoutActivation {get{return true;}}
            protected override void WndProc(ref Message message) {
                if(message.Msg==0x100||message.Msg==0x101)Keys.Add((message.Msg==0x100?"down:":"up:")+message.WParam.ToInt32());
                if(message.Msg>=0x200&&message.Msg<=0x20A)MouseMessages.Add(message.Msg);
                base.WndProc(ref message);
            }
        }
        static void Check(bool value,string message){if(!value)throw new Exception("Background input: "+message);Console.WriteLine("PASS: background input "+message);}
        public static void Run() {
            var events=new List<string>();
            using(var cancel=new CancellationTokenSource()) {
                bool stopped=false;
                try{WindowKeyboard.Gesture(new[]{37,38},15,delegate(int key,bool up){events.Add((up?"up:":"down:")+key);if(!up&&key==38)cancel.Cancel();},delegate{},delegate{},cancel.Token);}catch(OperationCanceledException){stopped=true;}
                Check(stopped&&String.Join("|",events.ToArray())=="down:37|down:38|up:38|up:37","cancellation releases both diagonal keys in reverse order");
            }
            events.Clear();bool failed=false;
            try{WindowKeyboard.Gesture(new[]{37,38},15,delegate(int key,bool up){events.Add((up?"up:":"down:")+key);if(!up&&key==38)throw new InvalidOperationException("timeout");},delegate{},delegate{},CancellationToken.None);}catch(InvalidOperationException){failed=true;}
            Check(failed&&events.Contains("up:37")&&events.Contains("up:38"),"message failure releases all attempted keys");
            Check((WindowKeyboard.Flags(38,false,72)&(1u<<24))!=0&&(WindowKeyboard.Flags(38,true,72)&0xC0000000u)==0xC0000000u,"arrow messages include extended scan code and release bits");
            using(var target=new Receiver {ClientSize=new Size(400,300),StartPosition=FormStartPosition.Manual,Location=new Point(-2400,-1800),ShowInTaskbar=false})
            using(var other=new Receiver {ClientSize=new Size(400,300),StartPosition=FormStartPosition.Manual,Location=new Point(-2400,-1800),ShowInTaskbar=false}) {
                target.Show();other.Show();Application.DoEvents();
                Check(Native.GetForegroundWindow()!=target.Handle,"test target is unfocused");
                int pid=Process.GetCurrentProcess().Id;bool chatting=false;int chatReads=0;
                var sink=new LiveSink(target.Handle,pid,background:true,backgroundGuard:delegate{chatReads++;if(chatting)throw new BackgroundInputUnavailableException("Chat open");});
                for(int index=0;index<100;index++)sink.Check();
                Check(chatReads==0,"movement polling does not repeatedly scan the entire chat UI");
                target.Keys.Clear();target.MouseMessages.Clear();other.Keys.Clear();other.MouseMessages.Clear();
                var cursor=Cursor.Position;
                sink.Key("SPACE",0,CancellationToken.None);sink.Chord("LEFT","UP",0,CancellationToken.None);((ISkinActivationSink)sink).ActivateSkin("1",0,CancellationToken.None);
                Check(String.Join("|",target.Keys.ToArray())=="down:32|up:32|down:37|down:38|up:38|up:37|down:49|up:49","keys, diagonal movement and skin activation reach only the target HWND");
                sink.Click(60,70,"right",CancellationToken.None);
                Check(target.MouseMessages.Contains(0x204)&&target.MouseMessages.Contains(0x205),"mouse clicks reach the covered unfocused target");
                Check(sink.TryCancelWalk()&&target.Keys.Contains("down:27")&&target.Keys.Contains("up:27"),"Escape cleanup is window-directed");
                Check(Cursor.Position==cursor&&other.Keys.Count==0&&other.MouseMessages.Count==0,"another window receives no bot input and the desktop cursor stays unchanged");
                int count=target.Keys.Count;chatting=true;bool blocked=false;
                try{sink.Key("SPACE",0,CancellationToken.None);}catch(BackgroundInputUnavailableException){blocked=true;}
                Check(blocked&&!sink.TryCancelWalk()&&target.Keys.Count==count,"game chat blocks key presses and Escape cleanup");chatting=false;
                target.MouseMessages.Clear();blocked=false;
                try{((IVerifiedClickSink)sink).ClickVerified(new Point(60,70),VerifiedClickKind.ToolUse,delegate{chatting=true;},CancellationToken.None);}catch(BackgroundInputUnavailableException){blocked=true;}
                Check(blocked&&!target.MouseMessages.Contains(0x204),"chat opening during target validation blocks mouse-down");chatting=false;
                target.WindowState=FormWindowState.Minimized;Application.DoEvents();
                var pause=new PauseSession(delegate{return true;},delegate{return false;},delegate{});
                bool paused=false;try{new PausableSink(sink,pause).Check();}catch(PauseInterrupted){paused=true;}
                Check(paused&&pause.Requested&&target.Keys.Count==count,"minimizing pauses without sending another key");
                target.WindowState=FormWindowState.Normal;Application.DoEvents();
                bool invalid=false;try{new LiveSink(target.Handle,int.MaxValue,background:true).Check();}catch(InvalidOperationException){invalid=true;}
                Check(invalid,"changed process identity is rejected");
                target.Close();other.Close();
            }
        }
    }
}
