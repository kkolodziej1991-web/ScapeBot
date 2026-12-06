using System;
namespace LuaActions {
    internal static class AlchemySource {
        public static BagBinding Resolve(BagBinding saved,ContainerSnapshot[] bags){
            if(saved==null)throw new InvalidOperationException("Select your source backpack first.");
            ContainerSnapshot found=null;
            foreach(var bag in bags){
                if(saved.Matches(bag))return BagBinding.From(bag);
                if(String.IsNullOrEmpty(saved.ItemInstance)||bag.ItemInstance!=saved.ItemInstance||bag.ItemId!=saved.ItemId||bag.Name!=saved.Name)continue;
                if(found!=null)throw new InvalidOperationException("Source backpack identity is ambiguous. Read containers and select the source again.");
                found=bag;
            }
            if(found!=null)return BagBinding.From(found);
            throw new InvalidOperationException("The selected source backpack is no longer open (possibly inside a nested bag after interruption). Open the original source, click Read containers, and select it again. No different backpack was guessed.");
        }

#if TESTS
internal static void Test(){
            var original=new ContainerSnapshot {Id=5,ItemId=2854,Name="backpack",Instance="old-container",ItemInstance="root-item"};var saved=BagBinding.From(original);
            var refreshed=new ContainerSnapshot {Id=7,ItemId=2854,Name="backpack",Instance="new-container",ItemInstance="root-item"};
            if(!Resolve(saved,new[]{refreshed}).Matches(refreshed))throw new Exception("Alchemy must recover a refreshed source by root item identity.");
            var child=new ContainerSnapshot {Id=5,ItemId=2854,Name="backpack",Instance="child-container",ItemInstance="child-item"};bool rejected=false;
            try{Resolve(saved,new[]{child});}catch(InvalidOperationException){rejected=true;}if(!rejected)throw new Exception("An identical nested bag must never replace the Alchemy source.");
        }
#endif

    }
}
