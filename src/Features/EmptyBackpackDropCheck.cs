using System;
using System.Drawing;
namespace LuaActions {
    internal sealed class EmptyBackpackDropCheck {
        readonly Func<ContainerUiSnapshot> read;readonly Func<UiWidgetSnapshot> ground;readonly Size size;readonly ContainerSnapshot parent,empty;readonly ContainerItem item;readonly Point from,to;
        public EmptyBackpackDropCheck(Func<ContainerUiSnapshot> read,Func<UiWidgetSnapshot> ground,Size size,ContainerSnapshot parent,ContainerSnapshot empty,ContainerItem item,Point from,Point to){this.read=read;this.ground=ground;this.size=size;this.parent=parent;this.empty=empty;this.item=item;this.from=from;this.to=to;}
        public bool Verify(){
            if(empty==null||empty.Items.Length!=0||empty.TotalSize!=0||empty.FirstIndex!=0||item==null||!item.Container||item.Count!=1||empty.ItemId!=item.Id)throw new InvalidOperationException("Only a confirmed completely empty child backpack can be dropped.");
            var ui=read();if(ui.ClientBounds.Size!=size)throw new InvalidOperationException("Client size changed before empty backpack drop.");var slot=ContainerDragCheck.ActualSlot(ContainerDragCheck.Window(ui,parent),item.Slot,from);
            if(item.Slot>=parent.Items.Length||parent.Items[item.Slot].Instance!=item.Instance||slot.ItemId!=item.Id)throw new InvalidOperationException("Empty backpack slot changed before dropping.");
            var root=ground();var map=ClientUiTargets.GameMap(root,size);if(ClientUiTargets.PlayerCentre(root,size)!=to||root.Hit(to)!=map)throw new InvalidOperationException("The character's ground tile is covered or moved.");return true;
        }
    }
}
