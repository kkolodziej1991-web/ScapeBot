using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;

namespace LuaActions {
    internal sealed class TradeQueueUncertainException : InvalidOperationException {public TradeQueueUncertainException(string message):base(message){}}
    internal static class TradeBuyBurst {
        internal const int Limit=4;
        // Enqueue a complete click before observing Stop again. Always drain
        // accepted input before any later gesture may move the backpack.
        internal static void Run(Point point,int count,int gap,Action<uint,Point,uint> enqueue,Action drain,Action verify,Action check,Action<int> wait,CancellationToken token){
            if(count<1||count>100||gap<0||gap>60000)throw new ArgumentException("Invalid queued Buy burst.");
            for(int offset=0;offset<count;offset+=Limit){
                token.ThrowIfCancellationRequested();check();verify();
                try{
                    for(int i=0;i<Math.Min(Limit,count-offset);i++){
                        token.ThrowIfCancellationRequested();check();
                        try{enqueue(0x200,point,0);enqueue(0x200,point,0);enqueue(0x201,point,1);enqueue(0x200,point,1);enqueue(0x202,point,0);}
                        catch{
                            // Release goes after accepted down messages on the
                            // same queue, never through an overtaking sync call.
                            try{enqueue(0x200,point,1);enqueue(0x202,point,0);}catch{throw new TradeQueueUncertainException("Queued Buy cleanup could not be sent. Helper stopped; check the game before restarting.");}
                            throw;
                        }
                        wait(gap);
                    }
                }finally{drain();}
                token.ThrowIfCancellationRequested();check();
            }
        }
    }
    internal sealed class WindowBuyQueue {
        [StructLayout(LayoutKind.Sequential)] struct Message {public IntPtr Window;public uint Id;public UIntPtr WParam;public IntPtr LParam;public uint Time;public int X,Y;public uint Private;}
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] delegate void Reply(IntPtr window,uint message,UIntPtr data,IntPtr result);
        [DllImport("user32.dll",SetLastError=true,EntryPoint="SendMessageCallbackW")] static extern bool SendMessageCallback(IntPtr window,uint message,UIntPtr wParam,IntPtr lParam,Reply reply,UIntPtr data);
        [DllImport("user32.dll")] static extern bool PeekMessage(out Message message,IntPtr window,uint minimum,uint maximum,uint remove);
        sealed class Ticket {public WindowBuyQueue Owner;}
        static readonly object gate=new object();static readonly Dictionary<ulong,Ticket> tickets=new Dictionary<ulong,Ticket>();
        static readonly Reply receipt=Received;static long serial;
        readonly IntPtr window;readonly int pid;int remaining;
        internal WindowBuyQueue(IntPtr window,int pid){
            this.window=window;this.pid=pid;
            lock(gate){var obsolete=new List<ulong>();foreach(var entry in tickets)if(!Native.Matches(entry.Value.Owner.window,entry.Value.Owner.pid))obsolete.Add(entry.Key);foreach(ulong key in obsolete)tickets.Remove(key);
                foreach(var entry in tickets)if(entry.Value.Owner.window==window)throw new TradeQueueUncertainException("Previous queued input is still unconfirmed. Helper stopped; check the game before restarting.");}
        }
        static void Received(IntPtr window,uint message,UIntPtr data,IntPtr result){
            lock(gate){Ticket ticket;if(!tickets.TryGetValue(data.ToUInt64(),out ticket))return;tickets.Remove(data.ToUInt64());Interlocked.Decrement(ref ticket.Owner.remaining);}
        }
        internal void Enqueue(uint message,Point point,uint buttons){
            if(!Native.Matches(window,pid))throw new InvalidOperationException("The selected game process changed.");
            ulong key=unchecked((ulong)Interlocked.Increment(ref serial));
            lock(gate){tickets.Add(key,new Ticket {Owner=this});Interlocked.Increment(ref remaining);}
            if(!SendMessageCallback(window,message,new UIntPtr(buttons),Native.WindowMousePoint(point),receipt,new UIntPtr(key))){
                lock(gate){if(tickets.Remove(key))Interlocked.Decrement(ref remaining);}
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(),"The game window rejected a queued Buy message.");
            }
        }
        internal void Drain(){
            var clock=Stopwatch.StartNew();
            while(Interlocked.CompareExchange(ref remaining,0,0)>0){
                // Callback delivery needs the sender to pump messages. Drain
                // continues after F3 so pending mouse-up is not abandoned.
                Message message;PeekMessage(out message,IntPtr.Zero,0,0,0);
                if(Interlocked.CompareExchange(ref remaining,0,0)==0)return;
                if(clock.ElapsedMilliseconds>=2500||!Native.Matches(window,pid))throw new TradeQueueUncertainException("Queued Buy delivery was not confirmed. Helper stopped before moving the backpack. Already queued clicks may still finish.");
                Thread.Sleep(1);
            }
        }
    }
    public sealed partial class ClientData : ITradeControlText {
        string ITradeControlText.TradeControlText(UiWidgetSnapshot widget){var reader=new ClientUiReader(delegate(long address,int count){return ReadClient(address,count);},Info.Base,profile);return reader.Text(widget);}
    }
}
