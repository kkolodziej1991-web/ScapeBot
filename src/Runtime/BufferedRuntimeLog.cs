using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;

namespace LuaActions {
    // Disk work belongs to one background writer. UI/session callers only add
    // bounded text and can explicitly request a bounded flush during shutdown.
    public sealed class BufferedRuntimeLog : IDisposable {
        public const string LogFileName="lua-bot.log";
        public const string BackupFileName="lua-bot.previous.log";
        readonly object gate=new object();
        readonly Queue<string> pending=new Queue<string>();
        readonly AutoResetEvent workReady=new AutoResetEvent(false),urgent=new AutoResetEvent(false);
        readonly ManualResetEvent exited=new ManualResetEvent(false);
        readonly string root,path,backup;
        readonly Action<string> onError;
        readonly Action beforeWrite;
        readonly int maxQueuedChars,coalesceMs;
        readonly long maxFileBytes;
        int queuedChars;
        long sequence,persisted,droppedBatches,droppedChars;
        bool flushRequested,stopping,disposed,failed,workerExited,workerStarted;
        StreamWriter writer;
        long fileBytes;
        static readonly Encoding Utf8=new UTF8Encoding(false);

        public BufferedRuntimeLog(string root,Action<string> onError=null)
            : this(root,onError,262144,8L*1024*1024,250,null) { }

        internal BufferedRuntimeLog(string root,Action<string> onError,int maxQueuedChars,long maxFileBytes,int coalesceMs,Action beforeWrite) {
            if(String.IsNullOrWhiteSpace(root))throw new ArgumentException("Log directory is required.");
            if(maxQueuedChars<64 || maxFileBytes<32 || coalesceMs<0 || coalesceMs>10000)throw new ArgumentOutOfRangeException("Invalid log buffering limits.");
            this.root=Path.GetFullPath(root);path=Path.Combine(this.root,LogFileName);backup=Path.Combine(this.root,BackupFileName);
            this.onError=onError;this.maxQueuedChars=maxQueuedChars;this.maxFileBytes=maxFileBytes;this.coalesceMs=coalesceMs;this.beforeWrite=beforeWrite;
        }

        internal int PendingCharacters {get {lock(gate)return queuedChars;}}
        internal bool WriterExited {get {lock(gate)return workerExited;}}

        public void Append(string batch,bool important=false) {
            if(String.IsNullOrEmpty(batch))return;
            lock(gate) {
                if(disposed || failed || workerExited)return;
                sequence++;
                if(batch.Length>maxQueuedChars) {
                    // A single oversized caller buffer cannot consume unbounded
                    // memory. Account for it without allocating another copy.
                    droppedBatches++;droppedChars+=batch.Length;
                } else {
                    while(queuedChars+batch.Length>maxQueuedChars || pending.Count>=1024) {
                        var old=pending.Dequeue();queuedChars-=old.Length;
                        droppedBatches++;droppedChars+=old.Length;
                    }
                    pending.Enqueue(batch);queuedChars+=batch.Length;
                }
                if(important)flushRequested=true;
                if(!workerStarted){workerStarted=true;ThreadPool.QueueUserWorkItem(delegate {WriteLoop();});}
                workReady.Set();if(important)urgent.Set();
            }
        }

        public bool Flush(int timeoutMs) {
            if(timeoutMs<0)throw new ArgumentOutOfRangeException("timeoutMs");
            var elapsed=Stopwatch.StartNew();
            lock(gate) {
                long target=sequence;
                if(failed)return false;
                if(persisted>=target)return true;
                if(workerExited)return false;
                flushRequested=true;workReady.Set();urgent.Set();
                while(persisted<target && !failed && !workerExited) {
                    int remaining=(int)Math.Max(0,timeoutMs-elapsed.ElapsedMilliseconds);
                    if(remaining==0)return false;
                    Monitor.Wait(gate,remaining);
                }
                return !failed && persisted>=target;
            }
        }

        void WriteLoop() {
            try {
                while(true) {
                    workReady.WaitOne();
                    bool immediate;
                    lock(gate)immediate=flushRequested || stopping;
                    if(!immediate && coalesceMs>0)urgent.WaitOne(coalesceMs);
                    string[] batches;long target,lostBatches,lostChars;
                    lock(gate) {
                        batches=pending.ToArray();pending.Clear();queuedChars=0;
                        target=sequence;lostBatches=droppedBatches;lostChars=droppedChars;
                        droppedBatches=droppedChars=0;flushRequested=false;urgent.Reset();
                    }
                    if(batches.Length>0 || lostBatches>0) {
                        if(beforeWrite!=null)beforeWrite();
                        EnsureWriter();
                        if(lostBatches>0)WriteText("[Runtime log queue overflow: dropped "+lostBatches+" queued batches ("+lostChars+" characters).]"+Environment.NewLine);
                        foreach(var batch in batches)WriteText(batch);
                        writer.Flush();
                    }
                    lock(gate) {
                        persisted=Math.Max(persisted,target);Monitor.PulseAll(gate);
                        if(stopping && pending.Count==0 && droppedBatches==0)break;
                    }
                }
            } catch(Exception error) {
                lock(gate) {failed=true;pending.Clear();queuedChars=0;droppedBatches=droppedChars=0;Monitor.PulseAll(gate);}
                // One failed writer never retries or sends an exception through
                // a hunt/UI caller. The callback may enqueue a visible message.
                if(onError!=null)try {onError("Runtime log could not be saved: "+error.Message);}catch(Exception) { }
            } finally {
                if(writer!=null)try {writer.Dispose();}catch(Exception) { }
                writer=null;
                lock(gate) {workerExited=true;Monitor.PulseAll(gate);}
                exited.Set();
            }
        }

        void EnsureWriter() {
            if(writer!=null)return;
            Directory.CreateDirectory(root);
            var stream=new FileStream(path,FileMode.Append,FileAccess.Write,FileShare.ReadWrite,8192,FileOptions.SequentialScan);
            fileBytes=stream.Length;writer=new StreamWriter(stream,Utf8,8192);
        }

        void WriteText(string text) {
            long bytes=Utf8.GetByteCount(text);
            if(fileBytes>0 && fileBytes+bytes>maxFileBytes) {
                writer.Flush();writer.Dispose();writer=null;
                // Both targets are fixed files in the supplied directory. Keep
                // the existing log intact as the sole previous-generation file.
                if(File.Exists(backup))File.Delete(backup);
                if(File.Exists(path))File.Move(path,backup);
                EnsureWriter();
            }
            writer.Write(text);fileBytes+=bytes;
        }

        public void Dispose() {
            var elapsed=Stopwatch.StartNew();
            lock(gate) {
                if(disposed)return;
                disposed=true;stopping=true;flushRequested=true;workReady.Set();urgent.Set();
                if(!workerStarted){workerExited=true;exited.Set();return;}
            }
            Flush(750);
            exited.WaitOne((int)Math.Max(0,750-elapsed.ElapsedMilliseconds));
        }
    }
}
