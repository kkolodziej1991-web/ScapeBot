using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
namespace LuaActions {
    internal interface IBackpackSwapSink {bool Swap(Point from,Point to,Func<bool> verify,CancellationToken token);}
    internal sealed class HoveredBackpackFill {
        readonly Func<ContainerUiSnapshot> read;readonly IBackpackSwapSink sink;
        public bool NeedsReturn {get;private set;}
        ContainerUiBagItem selected,equipped;
        ContainerSnapshot sourceBefore,sourceAfter;bool emptyEquipment;
        public HoveredBackpackFill(Func<ContainerUiSnapshot> read,IBackpackSwapSink sink){this.read=read;this.sink=sink;}
        static Point Centre(Rectangle r){return new Point(r.X+r.Width/2,r.Y+r.Height/2);}
        internal static bool BackSlot(string path){return (path??"").EndsWith("/slot3",StringComparison.Ordinal)||(path??"").EndsWith("/slotBack",StringComparison.Ordinal);}
        ContainerUiBagItem At(ContainerUiSnapshot ui,string path){var matches=ui.BackpackItems.FindAll(i=>i.WidgetPath==path);matches.AddRange(ui.EmptyBackpackSlots.FindAll(i=>i.WidgetPath==path));if(matches.Count!=1)throw new InvalidOperationException("Backpack location is missing or covered. Restore the original windows.");return matches[0];}
        public void Equip(Point hover,CancellationToken token){
            if(NeedsReturn)throw new InvalidOperationException("Return the previous backpack first.");
            var ui=read();var targets=ui.BackpackItems.FindAll(i=>i.Bounds.Contains(hover)&&i.ParentWindow>=0&&i.Slot>=0);
            var backs=ui.BackpackItems.FindAll(i=>BackSlot(i.WidgetPath));
            backs.AddRange(ui.EmptyBackpackSlots.FindAll(i=>BackSlot(i.WidgetPath)));
            if(targets.Count!=1)throw new InvalidOperationException("No unique backpack under the cursor. Hover a backpack item inside an open storage bag.");
            if(backs.Count!=1)throw new InvalidOperationException("Keep the character's backpack equipment slot visible and uncovered; it may be empty.");
            selected=Copy(targets[0]);equipped=Copy(backs[0]);
            if(selected.Instance==equipped.Instance)throw new InvalidOperationException("Choose a different backpack.");
            if(equipped.OpenWindow>=0&&selected.ParentWindow==equipped.OpenWindow)throw new InvalidOperationException("Choose a backpack from separate storage, outside the equipped backpack.");
            emptyEquipment=equipped.ItemId==0;
            if(emptyEquipment){
                sourceBefore=ContainerDragCheck.Window(ui,ui.Windows.Find(w=>w.Container.Id==selected.ParentWindow).Container).Container;
                VialPackingSession.Complete(sourceBefore);
                Send(selected,equipped,token,sourceBefore);
                Wait(token,delegate(ContainerUiSnapshot current){
                    var parent=current.Windows.Find(w=>w.Container.Id==sourceBefore.Id&&w.IdentityMatched);
                    var back=At(current,equipped.WidgetPath);
                    if(parent==null||back.ItemId!=selected.ItemId||!VialPackingSession.Root(BagBinding.From(sourceBefore),parent.Container)||!VialPackingSession.Layout(sourceBefore,parent.Container,selected.Slot))return false;
                    sourceAfter=parent.Container;equipped=Copy(back);return true;
                });return;
            }
            Swap(selected,equipped,token);
        }
        static ContainerUiBagItem Copy(ContainerUiBagItem item){return new ContainerUiBagItem {ItemId=item.ItemId,Instance=item.Instance,WidgetPath=item.WidgetPath,Bounds=item.Bounds,ParentWindow=item.ParentWindow,Slot=item.Slot,OpenWindow=item.OpenWindow};}
        void Swap(ContainerUiBagItem from,ContainerUiBagItem to,CancellationToken token){
            Send(from,to,token,null);
            Wait(token,delegate(ContainerUiSnapshot ui){var a=At(ui,from.WidgetPath);var b=At(ui,to.WidgetPath);return a.Instance==to.Instance&&b.Instance==from.Instance;});
        }
        void Send(ContainerUiBagItem from,ContainerUiBagItem to,CancellationToken token,ContainerSnapshot expected){
            var start=Centre(from.Bounds);var end=Centre(to.Bounds);
            if(!sink.Swap(start,end,delegate{
                var ui=read();var a=At(ui,from.WidgetPath);var b=At(ui,to.WidgetPath);
                if(expected!=null)ContainerDragCheck.Window(ui,expected);
                if(a.Instance!=from.Instance||b.Instance!=to.Instance||a.Bounds!=from.Bounds||b.Bounds!=to.Bounds)throw new InvalidOperationException("Backpacks changed before the swap.");return true;
            },token))throw new InvalidOperationException("Backpack swap was rejected.");
            NeedsReturn=true;
        }
        void Wait(CancellationToken token,Func<ContainerUiSnapshot,bool> done){
            var clock=Stopwatch.StartNew();
            while(clock.ElapsedMilliseconds<2500){
                token.ThrowIfCancellationRequested();if(done(read()))return;
                if(token.WaitHandle.WaitOne(20))token.ThrowIfCancellationRequested();
            }
            throw new InvalidOperationException("Backpack swap was not confirmed. No purchases sent; check the equipped bag and return it manually if necessary.");
        }
        public void Return(CancellationToken token){
            if(!NeedsReturn)return;
            if(emptyEquipment){
                var current=read();var parent=ContainerDragCheck.Window(current,sourceAfter).Container;
                var back=At(current,equipped.WidgetPath);
                if(back.Instance!=equipped.Instance||back.ItemId!=selected.ItemId)throw new InvalidOperationException("Equipped backpack changed. Restore it manually.");
                var free=current.EmptyBackpackSlots.FindAll(i=>i.ParentWindow==parent.Id&&i.Slot==parent.Items.Length);
                if(free.Count!=1)throw new InvalidOperationException("Keep the first free slot in the original storage bag visible for return.");
                Send(Copy(back),Copy(free[0]),token,parent);
                var moved=new ContainerItem {Id=selected.ItemId,Count=1,Container=true,Instance=back.Instance};
                Wait(token,delegate(ContainerUiSnapshot observed){
                    var restored=observed.Windows.Find(w=>w.Container.Id==parent.Id&&w.IdentityMatched);
                    return At(observed,equipped.WidgetPath).ItemId==0&&restored!=null&&VialPackingSession.Root(BagBinding.From(parent),restored.Container)&&VialPackingSession.Insertion(parent,restored.Container,moved)>=0;
                });NeedsReturn=false;return;
            }
            var ui=read();var a=At(ui,equipped.WidgetPath);var b=At(ui,selected.WidgetPath);
            if(a.Instance!=selected.Instance||b.Instance!=equipped.Instance)throw new InvalidOperationException("Cannot identify both backpacks for return. Restore them manually.");
            Swap(Copy(a),Copy(b),token);NeedsReturn=false;
        }
    }
}
