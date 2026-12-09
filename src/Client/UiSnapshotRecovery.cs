using System;
using System.Diagnostics;
using System.Threading;

namespace LuaActions {
    // A verified tree changed while being read; never return its partial data.
    internal sealed class UiSnapshotChangedException : InvalidOperationException {
        public UiSnapshotChangedException(string message):base(message){}
    }
    internal static class UiSnapshotRecovery {
        public static T Read<T>(Func<T> read,Action check,CancellationToken token) {
            var clock=Stopwatch.StartNew();
            return Read(read,check,token,delegate{return clock.ElapsedMilliseconds;},
                delegate(int ms){if(token.WaitHandle.WaitOne(ms))token.ThrowIfCancellationRequested();});
        }
        internal static T Read<T>(Func<T> read,Action check,CancellationToken token,Func<long> now,Action<int> wait) {
            long started=now();
            for(;;) {
                token.ThrowIfCancellationRequested();if(check!=null)check();
                try{return read();}
                catch(InvalidOperationException e) {
                    bool changed=false;
                    for(Exception cause=e;cause!=null;cause=cause.InnerException)
                        if(cause is UiSnapshotChangedException){changed=true;break;}
                    if(!changed || now()-started>=1500)throw;
                    // Retry only the read, never the action that requested it.
                    wait(25);
                }
            }
        }
    }
}
