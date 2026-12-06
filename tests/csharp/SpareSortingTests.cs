using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
namespace LuaActions {
    internal static class SpareSortingTests {
        sealed class Sink : IWindowActionSink,IVerifiedContainerDragSink,IVerifiedClickSink {
            public ContainerInputTests.Fixture Fixture;
            public Size ClientSize {get{return Fixture.ClientSize;}}
            public void Check(){Fixture.Check();}
            public bool TryCancelWalk(){return true;}
            public void Key(string key,int hold,CancellationToken token){throw new Exception("Unexpected hotkey.");}
            public void Click(int x,int y,string button,CancellationToken token){Fixture.Click(x,y,button,token);}
            public bool CanVerifyClicks {get{return true;}}
            public void ClickVerified(Point point,VerifiedClickKind kind,Action verify,CancellationToken token){Fixture.ClickVerified(point,kind,verify,token);}
            public bool DragContainer(Point from,Point to,ContainerDragCheck guard,Func<bool> valid,CancellationToken token){
                if(!Fixture.DragContainer(from,to,guard,valid,token))return false;
                ContainerUiWindow source=null,destination=null;int slot=-1;
                foreach(var window in Fixture.Ui.Windows)foreach(var item in window.Slots){if(item.Bounds.Contains(from)){source=window;slot=item.Slot;}if(item.Bounds.Contains(to))destination=window;}
                if(source==null||destination==null||source==destination)throw new Exception("Invalid fixture transfer.");
                var remaining=new List<ContainerItem>(source.Container.Items);var received=new List<ContainerItem>(destination.Container.Items);received.Add(remaining[slot]);remaining.RemoveAt(slot);
                ContainerInputTests.Fixture.Items(source,remaining.ToArray());ContainerInputTests.Fixture.Items(destination,received.ToArray());return true;
            }
        }
        internal static void Test(){
            var f=new ContainerInputTests.Fixture();var source=f.Ui.Windows[0];var destination=f.Ui.Windows[1];
            ContainerInputTests.Fixture.Items(source,new ContainerItem {Id=42,Count=1,Instance="loot-a"},new ContainerItem {Id=42,Count=1,Instance="loot-b"},new ContainerItem {Id=42,Count=1,Instance="loot-c"});
            destination.Container.Capacity=2;ContainerInputTests.Fixture.Items(destination,new ContainerItem {Id=99,Count=1,Instance="already-sorted"});
            var supply=f.Read().Windows[0];supply.Container.Id=7;supply.Container.ItemId=2854;supply.Container.Name="Spare supply";supply.Container.Instance="supply";supply.Container.ItemInstance="supply-root";supply.Bounds.Offset(-300,0);foreach(var slot in supply.Slots)slot.Bounds.Offset(-300,0);
            ContainerInputTests.Fixture.Items(supply,new ContainerItem {Id=26500,Count=1,Container=true,Instance="empty-a"},new ContainerItem {Id=2854,Count=1,Container=true,Instance="empty-b"});f.Ui.Windows.Add(supply);
            var settings=new LootSortSettings {OpenNested=false};settings.Sources.Add(BagBinding.From(source.Container));settings.Destinations["Potions"]=BagBinding.From(destination.Container);settings.Destinations["Spare Backpacks"]=BagBinding.From(supply.Container);settings.Rules.Add(new LootSortRule {ItemId=42,Category="Potions"});
            int opens=0;f.OnClick=delegate(Point point,string button){if(button!="right")throw new Exception("Unexpected back click.");ContainerItem child=null;foreach(var slot in destination.Slots)if(slot.Bounds.Contains(point)&&slot.Slot<destination.Container.Items.Length)child=destination.Container.Items[slot.Slot];if(child==null||!child.Container)throw new Exception("Must open the inserted backpack.");opens++;destination.Container.ItemId=child.Id;destination.Container.Instance="child-"+opens;destination.Container.ItemInstance="child-root-"+opens;destination.Container.Capacity=3;ContainerInputTests.Fixture.Items(destination);};
            var logs=new List<string>();var original=BagBinding.From(source.Container);var session=new LootSortSession(settings,f,f.Read,new Sink {Fixture=f},logs.Add);string result="";for(int i=0;i<100&&result!="idle";i++)result=session.Tick(i*200,delegate{return true;},CancellationToken.None);
            if(result!="idle"||opens!=2||f.Downs!=5||source.Container.Items.Length!=0||supply.Container.Items.Length!=0||!original.Matches(source.Container)||logs.FindAll(x=>x.Contains("spare backpack placed and verified")).Count!=2)throw new Exception("Spare rollover must verify two insertions, open custom backpack types, sort all loot, and preserve the source.");
            ContainerInputTests.Fixture.Items(source,new ContainerItem {Id=42,Count=1,Instance="remaining"});ContainerInputTests.Fixture.Items(destination,new ContainerItem {Id=99,Count=1},new ContainerItem {Id=99,Count=1});destination.Container.Capacity=3;settings.Destinations["Potions"]=BagBinding.From(destination.Container);
            if(LootSortPlanner.Next(settings,f.Containers(),new HashSet<string>())!=null)throw new Exception("An exhausted supply must preserve the final expansion slot.");destination.Container.Capacity=2;if(LootSortPlanner.Next(settings,f.Containers(),new HashSet<string>())!=null)throw new Exception("A full bag without a nested backpack must send no transfer.");
            settings.Destinations["Spare Backpacks"]=settings.Destinations["Potions"];bool rejected=false;try{settings.Validate();}catch(ArgumentException){rejected=true;}if(!rejected)throw new Exception("Supply must not share a destination window.");
            Console.WriteLine("PASS: verified spare insertion and chained rollover, custom bag types, exhausted/full destinations, source preservation and supply isolation; fixture inputs only.");
        }
    }
}
