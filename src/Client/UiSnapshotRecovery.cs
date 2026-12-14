using System;
using System.Diagnostics;
using System.Threading;

namespace LuaActions {
    // A widget can be detached while its parent is being enumerated.
    // Only the trade return reader opts into retrying this validation failure.
    internal sealed class UiWidgetMismatchException : InvalidOperationException {
        internal UiWidgetMismatchException():base("UI-Objekt oder Elternverknuepfung unpassend."){}
        internal static bool CausedByMismatch(Exception error) {
            for(var e=error;e!=null;e=e.InnerException)
                if(e is UiWidgetMismatchException)return true;
            return false;
        }
    }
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
