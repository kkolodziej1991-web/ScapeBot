using System;
using System.Drawing;
using System.Diagnostics;
using System.Threading;
namespace LuaActions {
    internal sealed class SortingSlotUnavailableException : InvalidOperationException {
        public readonly bool Destination;
        public SortingSlotUnavailableException(bool destination,string message):base(message){Destination=destination;}
    }
    internal static class SortingSlots {
        static ContainerUiSlot Slot(ContainerUiWindow window,int index){return window.Slots.Find(s=>s.Slot==index);}
        public static void Ensure(ContainerSnapshot bag,int index,bool destination,Func<ContainerUiSnapshot> read,IWindowActionSink sink,Func<bool> safe,Action<string> log,CancellationToken token){
            for(int attempt=0;attempt<12;attempt++){
                token.ThrowIfCancellationRequested();sink.Check();var window=ContainerDragCheck.Window(read(),bag);var slot=Slot(window,index);
                if(slot!=null&&slot.IdentityMatched&&slot.Visible&&slot.Unobstructed&&slot.Bounds.Width>=12&&slot.Bounds.Height>=12)return;
                string context=(destination?"Destination":"Source")+" window "+bag.Id+" ("+bag.Name+"), slot "+(index+1);
                var scroll=sink as IVerifiedContainerScrollSink;
                if(slot==null||!slot.IdentityMatched||slot.Visible&&!slot.Unobstructed||scroll==null||window.ContentBounds.Width<20||window.ContentBounds.Height<20)throw new SortingSlotUnavailableException(destination,context+" is hidden or covered. Expand that container or move covering windows; no item was dragged.");
                int delta=slot.Bounds.Top<window.ContentBounds.Top?120:-120;var point=ContainerDragCheck.Centre(window.ContentBounds);Rectangle before=slot.Bounds;bool beforeVisible=slot.Visible;
                scroll.ScrollContainer(point,delta,delegate{if(!safe())throw new InputTargetChangedException("Container scrolling deferred while unsafe.",null);var current=ContainerDragCheck.Window(read(),bag);if(current.ContentBounds!=window.ContentBounds)throw new InputTargetChangedException("Container viewport changed before scrolling.",null);},token);
                var clock=Stopwatch.StartNew();bool changed=false;while(clock.ElapsedMilliseconds<500){token.ThrowIfCancellationRequested();sink.Check();var current=ContainerDragCheck.Window(read(),bag);var next=Slot(current,index);if(next!=null&&(next.Bounds!=before||next.Visible!=beforeVisible)){changed=true;break;}if(token.WaitHandle.WaitOne(25))token.ThrowIfCancellationRequested();}
                if(!changed)throw new SortingSlotUnavailableException(destination,context+" did not become reachable after scrolling. Expand the container; no repeated wheel input sent.");
                if(attempt==0)log("Sorter: scrolling "+context+" into view.");
            }throw new SortingSlotUnavailableException(destination,"Container scroll limit reached for window "+bag.Id+"; expand it before retrying.");
        }
    }
}
