using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace LuaActions {
    internal static class TradeBuyBurstTests {
        static void Check(bool value,string text){if(!value)throw new Exception("Queued Buy: "+text);Console.WriteLine("PASS: queued Buy "+text);}
        public static void Run(){
            var messages=new List<uint>();int pending=0,maximum=0,drains=0,verifications=0,gaps=0;
            TradeBuyBurst.Run(new Point(40,50),9,7,delegate(uint message,Point point,uint buttons){messages.Add(message);if(message==0x202){pending++;maximum=Math.Max(maximum,pending);}if((buttons&8)!=0)throw new Exception("Ctrl in queued clicks");},delegate{pending=0;drains++;},delegate{verifications++;},delegate{},delegate(int ms){if(ms!=7)throw new Exception("gap changed");gaps++;},CancellationToken.None);
            Check(maximum==4&&drains==3&&verifications==3&&gaps==9&&messages.Count==45,"nine clicks are bounded to 4/4/1 and preserve configured gaps");
            for(int i=0;i<messages.Count;i+=5)Check(messages[i]==0x200&&messages[i+1]==0x200&&messages[i+2]==0x201&&messages[i+3]==0x200&&messages[i+4]==0x202,"position/down/refresh/up ordering retained");
            using(var cancel=new CancellationTokenSource()){
                messages.Clear();int drained=0;bool stopped=false;
                try{TradeBuyBurst.Run(new Point(40,50),20,0,(m,p,b)=>messages.Add(m),delegate{drained++;},delegate{},delegate{},delegate{cancel.Cancel();},cancel.Token);}catch(OperationCanceledException){stopped=true;}
                Check(stopped&&messages.Count==5&&messages[4]==0x202&&drained==1,"Stop drains the complete issued click and starts no further click");
            }
            messages.Clear();int attempts=0,cleanupDrains=0;bool failed=false;
            try{TradeBuyBurst.Run(new Point(40,50),4,0,delegate(uint m,Point p,uint b){if(++attempts==4)throw new InvalidOperationException("enqueue failed");messages.Add(m);},delegate{cleanupDrains++;},delegate{},delegate{},delegate{},CancellationToken.None);}catch(InvalidOperationException){failed=true;}
            Check(failed&&messages[messages.Count-1]==0x202&&cleanupDrains==1,"failed enqueue adds an ordered release and drains before surfacing the error");
            int sent=0;try{TradeBuyBurst.Run(new Point(40,50),4,0,(m,p,b)=>sent++,delegate{},delegate{throw new InvalidOperationException("target changed");},delegate{},delegate{},CancellationToken.None);}catch(InvalidOperationException){}
            Check(sent==0,"failed target verification queues nothing");
            NativeWindow();
        }
        sealed class Receiver : Form {
            public readonly List<uint> MouseEvents=new List<uint>();
            protected override void WndProc(ref Message message){
                if(message.Msg==0x200||message.Msg==0x201||message.Msg==0x202){lock(MouseEvents)MouseEvents.Add((uint)message.Msg);message.Result=IntPtr.Zero;return;}base.WndProc(ref message);
            }
        }
        static void NativeWindow(){
            Receiver receiver=null;Exception error=null;IntPtr handle=IntPtr.Zero;
            using(var ready=new ManualResetEvent(false)){
                var thread=new Thread(delegate(){try{using(var form=new Receiver()){receiver=form;handle=form.Handle;ready.Set();Application.Run();}}catch(Exception e){error=e;ready.Set();}});thread.SetApartmentState(ApartmentState.STA);thread.IsBackground=true;thread.Start();
                try{
                    if(!ready.WaitOne(3000)||error!=null)throw new Exception("Hidden receiver did not start",error);
                    var queue=new WindowBuyQueue(handle,System.Diagnostics.Process.GetCurrentProcess().Id);
                    TradeBuyBurst.Run(new Point(40,50),4,0,queue.Enqueue,queue.Drain,delegate{},delegate{},delegate{},CancellationToken.None);
                    uint[] events;lock(receiver.MouseEvents)events=receiver.MouseEvents.ToArray();
                    Check(events.Length==20,"real Windows callbacks drain all messages delivered to a hidden test window; no game input");
                    for(int i=0;i<events.Length;i+=5)if(events[i]!=0x200||events[i+1]!=0x200||events[i+2]!=0x201||events[i+3]!=0x200||events[i+4]!=0x202)throw new Exception("Native delivery order changed");
                    Check(true,"real cross-thread asynchronous delivery preserves complete click order");
                }finally{if(receiver!=null&&handle!=IntPtr.Zero)receiver.BeginInvoke((Action)delegate{Application.ExitThread();});thread.Join(3000);}
            }
        }
    }
}
