using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
namespace LuaActions {
    internal static class EmptyBackpackDropTests {
        internal static void Test(){
            var f=new ContainerInputTests.Fixture();var parent=f.Ui.Windows[0];var backpack=new ContainerItem {Id=2854,Count=1,Container=true,Instance="empty-child"};ContainerInputTests.Fixture.Items(parent,backpack);
            var empty=new ContainerSnapshot {ItemId=2854,Name="backpack",Items=new ContainerItem[0],TotalSize=0};var ground=GroundLootInputTests.Scene();var from=ContainerDragCheck.Centre(parent.Slots[0].Bounds);var to=new Point(400,300);
            var guard=new EmptyBackpackDropCheck(f.Read,delegate{return ground;},f.ClientSize,f.Read().Windows[0].Container,empty,backpack,from,to);
            if(!guard.Verify())throw new Exception("Verified empty backpack drop should be allowed onto the character tile.");
            empty.Items=new[]{new ContainerItem {Id=3160,Count=1}};bool rejected=false;try{guard.Verify();}catch(InvalidOperationException){rejected=true;}if(!rejected)throw new Exception("A backpack containing a rune must never be dropped.");empty.Items=new ContainerItem[0];
            ground.Children.Add(new UiWidgetSnapshot {Id="popup",Bounds=new Rectangle(390,290,30,30),PaddingBounds=new Rectangle(390,290,30,30),Visible=true,Enabled=true});rejected=false;try{guard.Verify();}catch(InvalidOperationException){rejected=true;}if(!rejected)throw new Exception("Covered player tile must reject the empty backpack drop.");
            TestShiftedSiblings();
        }
        static void TestShiftedSiblings(){
            var f=new ContainerInputTests.Fixture();var window=f.Ui.Windows[0];window.Container.ItemId=2854;window.Container.Name="Source";
            var root=new[]{Bag("a"),new ContainerItem {Id=99,Count=1,Instance="keep"},Bag("b"),Bag("c")};var nodes=new Dictionary<string,ContainerItem[]> {{"a",new ContainerItem[0]},{"b",new ContainerItem[0]},{"c",new[]{new ContainerItem {Id=3160,Count=1,Instance="keep-rune"}}}};string current="root";int revision=0,dropped=0,opens=0;Action show=delegate{window.Container.Instance="window"+(++revision);window.Container.ItemInstance=current;ContainerInputTests.Fixture.Items(window,current=="root"?root:nodes[current]);};show();
            f.OnClick=delegate(Point point,string button){if(button=="left")current="root";else{ContainerItem selected=null;foreach(var slot in window.Slots)if(slot.Bounds.Contains(point)&&slot.Slot<root.Length)selected=root[slot.Slot];if(selected==null||!selected.Container)throw new Exception("Sibling shift selected the wrong item.");current=selected.Instance;opens++;}show();};
            var settings=new LootSortSettings();settings.Sources.Add(BagBinding.From(window.Container));settings.Rules.Add(new LootSortRule {ItemId=3160,Category="Alchemy"});
            SortingSourceTree.Visit(settings,0,new List<SortingBagOpening>(),f.Read,f,delegate{return true;},delegate{},null,delegate{},CancellationToken.None,null,null,null,null,null,delegate(string path,ContainerSnapshot parent,ContainerSnapshot child,ContainerItem item){if(child.Items.Length!=0)return false;var remaining=new List<ContainerItem>(root);remaining.RemoveAt(item.Slot);root=remaining.ToArray();ContainerInputTests.Fixture.Items(window,root);dropped++;return true;});
            if(opens!=3||dropped!=2||root.Length!=2||root[0].Id!=99||root[1].Instance!="c"||current!="root"||nodes["c"].Length!=1)throw new Exception("Empty sibling removal must preserve filled bags and unrelated items while visiting shifted siblings exactly once.");
        }
        static ContainerItem Bag(string identity){return new ContainerItem {Id=2854,Count=1,Container=true,Instance=identity};}
    }
}
