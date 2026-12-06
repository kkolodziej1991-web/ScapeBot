using System;
using System.Drawing;
using System.Threading;
namespace LuaActions {
    internal static class AlchemyDrop {
        public static int Slot(ContainerUiWindow table,int runeId){
            if(table.Container.ItemId!=24364||table.Container.Name!="alchemy table"||table.Container.Capacity!=12||table.Container.Items.Length>=12)throw new InvalidOperationException("Alchemy table is full or no longer matched.");
            foreach(var slot in table.Slots)if(slot.IdentityMatched&&slot.Visible&&slot.Unobstructed&&slot.Bounds.Width>=12&&slot.Bounds.Height>=12&&(slot.ItemId==0||slot.ItemId==runeId))return slot.Slot;
            throw new InvalidOperationException("No visible alchemy drop slot. Show at least one unobstructed row of the table.");
        }

#if TESTS
internal static void Test(){
            var f=new ContainerInputTests.Fixture();f.Config.AutomaticSlots=true;f.Config.DestinationBagType=24364;var table=f.Ui.Windows[1];table.Container.ItemId=24364;table.Container.Name="alchemy table";table.Container.Capacity=12;
            var items=new ContainerItem[5];for(int i=0;i<items.Length;i++)items[i]=new ContainerItem {Id=42,Count=1,Instance="rune"+i};ContainerInputTests.Fixture.Items(table,items);foreach(var slot in table.Slots)slot.Visible=slot.Slot<4;
            int target=Slot(table,42);if(target!=0)throw new Exception("Alchemy must use the visible first row even when the append slot is hidden.");var sink=f.Sink();Point from,to;
            if(!sink.TransferAlchemy(0,target,delegate{return true;},CancellationToken.None,out from,out to)||f.Downs!=1)throw new Exception("Alchemy must allow verified insertion onto a visible rune slot.");
            bool rejected=false;try{sink.Transfer(0,target,delegate{return true;},CancellationToken.None,out from,out to);}catch(InvalidOperationException){rejected=true;}if(!rejected)throw new Exception("Ordinary loot must retain empty append-slot checks.");
            table.Container.ItemId=2854;rejected=false;try{Slot(table,42);}catch(InvalidOperationException){rejected=true;}if(!rejected)throw new Exception("Alchemy drop must reject unrelated backpacks.");
        }
#endif

    }
}
