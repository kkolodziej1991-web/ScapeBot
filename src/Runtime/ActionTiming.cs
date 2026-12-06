using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Runtime.CompilerServices;
using Microsoft.Win32.SafeHandles;

namespace LuaActions
{
    // One sleeping, cancellable timer per action thread. No global timer,
    // priority changes, polling thread or concurrent input gestures.
    internal sealed class ActionWaitScope : IDisposable
    {
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
        static extern IntPtr CreateWaitableTimerExW(IntPtr attributes,string name,uint flags,uint access);
        [DllImport("kernel32.dll", SetLastError=true)]
        static extern bool SetWaitableTimer(SafeWaitHandle timer,ref long due,int period,IntPtr callback,IntPtr arg,bool resume);
        sealed class TimerHandle : WaitHandle
        {
            internal TimerHandle(IntPtr handle) {SafeWaitHandle=new SafeWaitHandle(handle,true);}
        }
        [ThreadStatic] static ActionWaitScope current;
        [ThreadStatic] internal static RuntimeProfiler Profiler;
        internal static IDisposable Measure(string category,string detail){var profiler=Profiler;return profiler==null?null:profiler.Begin(category,detail);}
        readonly ActionWaitScope previous;
        readonly WaitHandle timer;
        readonly Func<WaitHandle,int,bool> arm;
        bool active=true,disposed;
        internal bool Available {get {return timer!=null && !disposed;}}
        static WaitHandle Create()
        {
            try {
                var handle=CreateWaitableTimerExW(IntPtr.Zero,null,2,0x100002);
                return handle==IntPtr.Zero ? null : new TimerHandle(handle);
            } catch(EntryPointNotFoundException) {return null;}
              catch(DllNotFoundException) {return null;}
        }
        static bool Arm(WaitHandle timer,int ms)
        {
            long due=-(long)ms*10000;
            return SetWaitableTimer(timer.SafeWaitHandle,ref due,0,IntPtr.Zero,IntPtr.Zero,false);
        }
        internal ActionWaitScope() : this(Create,Arm) { }
        internal ActionWaitScope(Func<WaitHandle> create,Func<WaitHandle,int,bool> arm)
        {
            timer=create();this.arm=arm;previous=current;current=this;
        }
        internal void SetActive(bool value) {active=value;}
        internal static void Wait(int ms,CancellationToken token,[CallerMemberName] string reason=null)
        {
            if(ms<0)throw new ArgumentOutOfRangeException("ms");
            token.ThrowIfCancellationRequested();if(ms==0)return;
            var measurement=Profiler;
            using(measurement==null||!measurement.Enabled?null:measurement.Begin("Wait",reason??"native sleep")) {
            var scope=current;
            if(scope!=null && scope.active && scope.Available && scope.arm(scope.timer,ms)) {
                WaitHandle.WaitAny(new[]{token.WaitHandle,scope.timer});
                token.ThrowIfCancellationRequested();return;
            }
            if(token.WaitHandle.WaitOne(ms))token.ThrowIfCancellationRequested();
            }
        }
        public void Dispose()
        {
            if(disposed)return;
            if(current!=this)throw new InvalidOperationException("Action wait scopes must be disposed on their owning thread, in nesting order.");
            disposed=true;current=previous;if(timer!=null)timer.Dispose();
        }
    }
}
