using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Threading;

namespace LuaActions {
    internal sealed class BackpackNavigationUnavailableException : InvalidOperationException {
        public BackpackNavigationUnavailableException(string message):base(message){}
    }
    // This client's right-click may open a NEW window, or toggle an existing
    // one closed. Reuse known windows and follow the actual open response.
    internal sealed class BackpackRebuildPort : IVialPackingPort,IBackpackRebuildNavigation {
        readonly IVialPackingPort inner;
        readonly Func<ContainerSnapshot[]> containers;
        readonly Action<ContainerSnapshot,ContainerItem,CancellationToken> open;
        readonly Action<ContainerSnapshot,CancellationToken> close;
        readonly Action<ContainerSnapshot,CancellationToken> back;
        readonly Action check;
        readonly HashSet<int> created=new HashSet<int>(),protectedWindows=new HashSet<int>();
        public BackpackRebuildPort(IVialPackingPort inner,Func<ContainerSnapshot[]> containers,Action<ContainerSnapshot,ContainerItem,CancellationToken> open,Action<ContainerSnapshot,CancellationToken> close,Action check,int outer,int storage,Action<ContainerSnapshot,CancellationToken> back=null){
            this.inner=inner;this.containers=containers;this.open=open;this.close=close;this.check=check;this.back=back;protectedWindows.Add(outer);protectedWindows.Add(storage);
        }
        internal static Point WaitForTarget(Func<Point> resolve,Action check,CancellationToken token,Action<string> log){
            var clock=Stopwatch.StartNew();bool reported=false;
            while(true){
                token.ThrowIfCancellationRequested();check();
                try{return resolve();}catch(BackpackNavigationUnavailableException){
                    if(clock.ElapsedMilliseconds>=1500)throw;
                    if(!reported){log("Backpack sorter: waiting up to 1500 ms for the navigation target to become visible and match client data; no click sent.");reported=true;}
                    if(token.WaitHandle.WaitOne(50))token.ThrowIfCancellationRequested();
                }
            }
        }
        internal static Point NavigationPoint(ContainerUiSnapshot ui,ContainerSnapshot expected,int slot,VerifiedClickKind kind){
            var window=ui.Windows.Find(w=>w.Container.Id==expected.Id);
            if(window==null||!window.IdentityMatched&&!window.HeaderIdentityMatched)throw new BackpackNavigationUnavailableException("Backpack window "+expected.Id+" is not ready or its header is hidden.");
            window=ContainerDragCheck.Window(ui,expected,headerOnly:true);
            if(kind==VerifiedClickKind.ContainerOpen){
                var target=window.Slots.Find(s=>s.Slot==slot);
                if(target==null||!target.IdentityMatched||!target.Visible||!target.Unobstructed||target.Bounds.Width<12||target.Bounds.Height<12)throw new BackpackNavigationUnavailableException("Backpack "+expected.Id+", slot "+(slot+1)+" is hidden or still updating.");
                return ContainerDragCheck.Centre(target.Bounds);
            }
            var bounds=kind==VerifiedClickKind.ContainerBack?window.BackBounds:window.CloseBounds;
            bool clear=kind==VerifiedClickKind.ContainerBack?window.BackUnobstructed:window.CloseUnobstructed;
            if(!clear||bounds.Width<=0||bounds.Height<=0||!window.Bounds.Contains(bounds))throw new BackpackNavigationUnavailableException("Backpack "+expected.Id+" navigation button is hidden or covered.");
            return ContainerDragCheck.Centre(bounds);
        }
        static void ClickNavigation(ContainerSnapshot expected,int slot,VerifiedClickKind kind,ClientData client,IWindowActionSink sink,Func<bool> safe,Action<string> log,CancellationToken token){
            Action check=delegate{sink.Check();if(!safe())throw new InvalidOperationException("Stand still before sorting backpacks.");};
            Func<Point> resolve=delegate{return NavigationPoint(client.ContainerUi(),expected,slot,kind);};
            var point=WaitForTarget(resolve,check,token,log);
            // Revalidate immediately before pressing, but never retry a gesture
            // whose mouse-down may already have reached the client.
            VerifiedInput.Send(sink,point,kind,delegate{check();if(resolve()!=point)throw new InputTargetChangedException("Backpack navigation target moved before clicking.",null);},token);
        }
        public static BackpackRebuildPort Live(ClientData client,IWindowActionSink sink,Func<bool> safe,Action<string> log,int outer,int storage){
            var inner=new VialPackingPort(client.ContainerUi,sink,safe,log,client.Containers);
            Action<ContainerSnapshot,ContainerItem,CancellationToken> open=delegate(ContainerSnapshot parent,ContainerItem item,CancellationToken token){
                ClickNavigation(parent,item.Slot,VerifiedClickKind.ContainerOpen,client,sink,safe,log,token);
            };
            Action<ContainerSnapshot,CancellationToken> close=delegate(ContainerSnapshot child,CancellationToken token){
                ClickNavigation(child,-1,VerifiedClickKind.ContainerClose,client,sink,safe,log,token);
            };
            return new BackpackRebuildPort(inner,client.Containers,open,close,delegate{sink.Check();if(!safe())throw new InvalidOperationException("Stand still before sorting backpacks.");},outer,storage,delegate(ContainerSnapshot child,CancellationToken token){ClickNavigation(child,-1,VerifiedClickKind.ContainerBack,client,sink,safe,log,token);});
        }
        public ContainerSnapshot Read(int window){return inner.Read(window);}
        ContainerSnapshot Existing(ContainerSnapshot expected){
            if(expected==null)return null;
            var actual=Array.Find(containers(),bag=>bag.Id==expected.Id);
            return actual!=null&&VialPackingSession.Root(BagBinding.From(expected),actual)&&VialPackingSession.Layout(expected,actual)?actual:null;
        }
        public ContainerSnapshot Open(ContainerSnapshot parent,ContainerItem item,CancellationToken token){return OpenKnown(parent,item,null,token);}
        public ContainerSnapshot OpenKnown(ContainerSnapshot parent,ContainerItem item,ContainerSnapshot known,CancellationToken token){
            token.ThrowIfCancellationRequested();check();var existing=Existing(known);if(existing!=null)return existing;
            var before=containers();open(parent,item,token);var clock=Stopwatch.StartNew();
            while(clock.ElapsedMilliseconds<2500){
                token.ThrowIfCancellationRequested();check();var after=containers();ContainerSnapshot result=null;
                foreach(var bag in after){
                    var previous=Array.Find(before,b=>b.Id==bag.Id);
                    if(bag.ItemId!=item.Id||previous!=null&&bag.ItemInstance==previous.ItemInstance)continue;
                    if(previous!=null&&bag.Id!=parent.Id)continue;
                    if(result!=null)throw new InvalidOperationException("Several windows changed during backpack opening. No window guessed.");result=bag;
                }
                if(result!=null){VialPackingSession.Complete(result);if(Array.Find(before,b=>b.Id==result.Id)==null)created.Add(result.Id);return result;}
                if(token.WaitHandle.WaitOne(20))token.ThrowIfCancellationRequested();
            }
            throw new InvalidOperationException("Backpack opening was not confirmed. No repeated click sent; close other nested backpack windows and scan again.");
        }
        public ContainerSnapshot Back(ContainerSnapshot child,ContainerSnapshot parent,CancellationToken token){
            token.ThrowIfCancellationRequested();check();var existing=Existing(parent);
            if(child.Id!=parent.Id&&existing!=null){
                // Close only windows opened by this sorter. The user's two
                // selected root windows remain open throughout the scan.
                if(created.Contains(child.Id)&&!protectedWindows.Contains(child.Id)){
                    close(child,token);var clock=Stopwatch.StartNew();
                    while(Array.Exists(containers(),b=>b.Id==child.Id&&b.ItemInstance==child.ItemInstance)){
                        token.ThrowIfCancellationRequested();check();if(clock.ElapsedMilliseconds>=2500)throw new InvalidOperationException("Closing the temporary backpack window was not confirmed.");
                        if(token.WaitHandle.WaitOne(20))token.ThrowIfCancellationRequested();
                    }
                    created.Remove(child.Id);
                }
                return inner.Read(existing.Id);
            }
            if(back==null)return inner.Back(child,parent,token);
            back(child,token);var timer=Stopwatch.StartNew();
            while(timer.ElapsedMilliseconds<2500){
                token.ThrowIfCancellationRequested();check();var actual=Array.Find(containers(),bag=>bag.Id==child.Id);
                if(actual!=null&&actual.ItemInstance!=child.ItemInstance&&VialPackingSession.Layout(parent,actual))return actual;
                if(token.WaitHandle.WaitOne(20))token.ThrowIfCancellationRequested();
            }
            throw new InvalidOperationException("The back-arrow response was not confirmed. No repeated arrow click sent.");
        }
        public void Move(ContainerSnapshot source,ContainerItem item,ContainerSnapshot destination,CancellationToken token){inner.Move(source,item,destination,token);}
    }
}
