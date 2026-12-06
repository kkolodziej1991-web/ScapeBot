using System;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
namespace LuaActions {
    // Tracks only a backpack that supplied a UH, never arbitrary inventory bags.
    internal sealed class UhBackpackSupply {
        BagBinding current;
        public void Remember(ContainerSnapshot bag){current=BagBinding.From(bag);}
        static bool Own(ContainerUiWindow window){return window!=null&&window.IdentityMatched&&!window.CorpseCandidate&&window.Container.Name!="alchemy table";}
        public bool OpenNext(Func<ContainerUiSnapshot> read,IWindowActionSink sink,Action<string> log,CancellationToken token){
            if(current==null)return false;
            var ui=read();var window=ui.Windows.Find(w=>Own(w)&&current.Matches(w.Container));
            if(window==null)return false;
            var bag=window.Container;
            if(bag.FirstIndex!=0||bag.TotalSize>bag.Items.Length)return false;
            // A bag is exhausted only when no loose items/runes remain.
            foreach(var item in bag.Items)if(!item.Container||item.Id==3160)return false;
            ContainerItem child=null;ContainerUiSlot slot=null;
            foreach(var item in bag.Items){var visible=window.Slots.Find(s=>s.Slot==item.Slot&&s.ItemId==item.Id&&s.IdentityMatched&&s.Visible&&s.Unobstructed);if(visible!=null){child=item;slot=visible;break;}}
            if(child==null)return false;
            var expected=BagBinding.From(bag);var point=ContainerDragCheck.Centre(slot.Bounds);
            VerifiedInput.Send(sink,point,VerifiedClickKind.ContainerOpen,delegate{
                var fresh=read().Windows.Find(w=>Own(w)&&expected.Matches(w.Container));
                var item=fresh==null?null:Array.Find(fresh.Container.Items,i=>i.Slot==child.Slot&&i.Instance==child.Instance&&i.Id==child.Id&&i.Container);
                var target=fresh==null?null:fresh.Slots.Find(s=>s.Slot==child.Slot&&s.ItemId==child.Id&&s.IdentityMatched&&s.Visible&&s.Unobstructed&&ContainerDragCheck.Centre(s.Bounds)==point);
                if(item==null||target==null)throw new InputTargetChangedException("UH: nested backpack changed before opening.",null);
            },token);
            var clock=Stopwatch.StartNew();
            while(clock.ElapsedMilliseconds<1500){
                token.ThrowIfCancellationRequested();sink.Check();
                var next=read().Windows.Find(w=>Own(w)&&w.Container.Id==bag.Id&&!expected.Matches(w.Container));
                if(next!=null){if(next.Container.ItemId!=child.Id)throw new InvalidOperationException("UH: opened backpack type did not match; no further input sent.");Remember(next.Container);log("UH: opened next nested backpack.");return true;}
                if(token.WaitHandle.WaitOne(25))token.ThrowIfCancellationRequested();
            }
            current=null;
            throw new InvalidOperationException("UH: next backpack opening was not confirmed; press the key again after checking it.");
        }

#if TESTS
internal static void Test(){
            var f=new ContainerInputTests.Fixture();var parent=f.Ui.Windows[0];parent.Container.ItemInstance="parent-item";parent.Container.Name="Backpack";parent.Container.ItemId=2854;
            ContainerInputTests.Fixture.Items(parent,new ContainerItem {Id=2854,Count=1,Slot=0,Instance="child-item",Container=true});
            var supply=new UhBackpackSupply();supply.Remember(parent.Container);
            f.OnClick=delegate(Point point,string button){parent.Container.Instance="next";parent.Container.ItemInstance="next-item";ContainerInputTests.Fixture.Items(parent,new ContainerItem {Id=3160,Count=1,Instance="rune"});};
            if(!supply.OpenNext(f.Read,f,delegate{},CancellationToken.None)||f.ClickPresses!=1||parent.Container.Items[0].Id!=3160)throw new Exception("UH must open and confirm the next nested backpack.");
            if(supply.OpenNext(f.Read,f,delegate{},CancellationToken.None)||f.ClickPresses!=1)throw new Exception("UH must stay in a backpack containing runes.");
            ContainerInputTests.Fixture.Items(parent,new ContainerItem {Id=2854,Count=1,Instance="another-child",Container=true});supply.Remember(parent.Container);
            f.BeforeClickPress=delegate{parent.Container.Items[0].Instance="replacement";};bool rejected=false;try{supply.OpenNext(f.Read,f,delegate{},CancellationToken.None);}catch(InputTargetChangedException){rejected=true;}
            if(!rejected||f.ClickPresses!=1)throw new Exception("UH must reject a replaced nested backpack before clicking.");
            f.BeforeClickPress=null;ContainerInputTests.Fixture.Items(parent,new ContainerItem {Id=3031,Count=1,Instance="coin"},new ContainerItem {Id=2854,Count=1,Instance="child",Container=true});supply.Remember(parent.Container);
            if(supply.OpenNext(f.Read,f,delegate{},CancellationToken.None))throw new Exception("UH must not browse unrelated inventory items.");
            var unknown=new UhBackpackSupply();if(unknown.OpenNext(f.Read,f,delegate{},CancellationToken.None))throw new Exception("UH must not guess an unbound source.");
        }
#endif

    }
}
