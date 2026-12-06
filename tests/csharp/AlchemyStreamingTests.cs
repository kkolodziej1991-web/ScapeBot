using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
namespace LuaActions {
    internal static class AlchemyStreamingTests {
        internal static void Test(){
            var f=new ContainerInputTests.Fixture();var window=f.Ui.Windows[0];window.Container.ItemId=2854;window.Container.Name="Source";
            var root=new[]{Bag("empty"),Bag("runes"),Bag("later")};var nodes=new Dictionary<string,ContainerItem[]>();nodes["empty"]=new ContainerItem[0];var runes=new ContainerItem[30];for(int i=0;i<30;i++)runes[i]=new ContainerItem {Id=3160,Count=1,Slot=i,Instance="rune"+i};nodes["runes"]=runes;nodes["later"]=new[]{new ContainerItem {Id=3160,Count=1,Instance="later-rune"}};
            string current="root";int revision=0,opens=0,returns=0;var seen=new List<string>();Action show=delegate{window.Container.Instance="window"+(++revision);window.Container.ItemInstance=current;ContainerInputTests.Fixture.Items(window,current=="root"?root:nodes[current]);};show();
            f.OnClick=delegate(Point point,string button){if(button=="left"){nodes[current]=window.Container.Items;current="root";returns++;}else{if(current!="root")throw new Exception("Unexpected deep navigation.");ContainerItem chosen=null;foreach(var slot in window.Slots)if(slot.Bounds.Contains(point)&&slot.Slot<root.Length)chosen=root[slot.Slot];if(chosen==null)throw new Exception("Missing child.");current=chosen.Instance;opens++;}show();};
            var settings=new LootSortSettings();settings.Sources.Add(BagBinding.From(window.Container));settings.Rules.Add(new LootSortRule {ItemId=3160,Category="Alchemy"});var empty=new HashSet<string>();int tables=0,transferred=0;
            SortingSourceTree.Visit(settings,0,new List<SortingBagOpening>(),f.Read,f,delegate{return true;},delegate{},null,delegate{},CancellationToken.None,empty,null,null,delegate{return tables==2;},delegate(string path,ContainerSnapshot bag){
                seen.Add(current);if(bag.Items.Length==0){empty.Add(path);return;}
                while(tables<2){var candidates=new List<AlchemyRune>();foreach(var item in window.Container.Items)if(item.Id==3160)candidates.Add(new AlchemyRune {Identity=item.Instance,ItemId=3160,Charges=1,Verified=true});var plan=AlchemyPlanner.Choose(candidates,3160,0,0,true);if(plan.Slots==0)return;var kept=new List<ContainerItem>(window.Container.Items);foreach(var rune in plan.Runes)kept.RemoveAll(item=>item.Instance==rune.Identity);ContainerInputTests.Fixture.Items(window,kept.ToArray());transferred+=plan.Slots;tables++;}
            });
            if(tables!=2||transferred!=24||opens!=2||returns!=2||current!="root"||nodes["runes"].Length!=6||seen.Contains("later"))throw new Exception("Alchemy must fill two tables from one opened rune bag, stop before later siblings, and restore the source root.");
            int before=opens;seen.Clear();SortingSourceTree.Visit(settings,0,new List<SortingBagOpening>(),f.Read,f,delegate{return true;},delegate{},null,delegate{},CancellationToken.None,empty,null,null,null,delegate(string path,ContainerSnapshot bag){seen.Add(current);});
            if(opens-before!=2||seen.Contains("empty"))throw new Exception("Confirmed empty leaf bags must be skipped on a charge-constrained revisit.");
        }
        static ContainerItem Bag(string identity){return new ContainerItem {Id=2854,Count=1,Container=true,Instance=identity};}
    }
}
