using System;
using System.Drawing;
using System.Threading;
namespace LuaActions {
    internal static class AlchemyCollectionTests {
        internal static void Test(){
            AlchemyCollectionSpace.Test();var f=new ContainerInputTests.Fixture();var map=GroundLootInputTests.Scene();var rune=new TileItem {Id=3160,Instance="ground-rune",DragTop=true};var tile=new TileSnapshot {Items=new[]{rune}};var destination=f.Read().Windows[1].Container;Point from=new Point(432,268),to=ContainerDragCheck.Centre(f.Ui.Windows[1].Slots[0].Bounds);
            var insert=new GroundContainerInsertCheck(f.Read,delegate{return map;},delegate{return tile;},f.ClientSize,from,to,rune,destination,0);
            var guard=new ContainerDragCheck(f.Read,new LootOptions(),null,destination,from,to,groundInsert:insert);
            if(!f.DragContainer(from,to,guard,delegate{return true;},CancellationToken.None)||f.Downs!=1||f.Ups!=1)throw new Exception("A visible harvested rune must support a verified ground-to-bag gesture.");
            tile.Items=new[]{new TileItem {Id=24364,Instance="table",DragTop=true},new TileItem {Id=3160,Instance="unclassified-rune",DragTop=false}};var direct=new GroundContainerInsertCheck(f.Read,delegate{return map;},delegate{return tile;},f.ClientSize,from,to,null,destination,0);if(!direct.Verify())throw new Exception("Direct harvest pickup must not require a matching rune ID or DragTop flag before the gesture.");
            f=new ContainerInputTests.Fixture();var changed=new TileItem {Id=3160,Instance="other-rune",DragTop=true};tile.Items=new[]{changed};bool rejected=false;try{guard.Verify();}catch(InvalidOperationException){rejected=true;}if(!rejected)throw new Exception("A different ground rune cannot reuse the previous collection target.");
            tile.Items=new[]{rune};f.Ui.Windows[1].Container.ItemInstance="changed-destination";insert=new GroundContainerInsertCheck(f.Read,delegate{return map;},delegate{return tile;},f.ClientSize,from,to,rune,destination,0);rejected=false;try{insert.Verify();}catch(InvalidOperationException){rejected=true;}if(!rejected)throw new Exception("A replaced collection destination must reject the pickup.");
            f=new ContainerInputTests.Fixture();map.Children.Add(new UiWidgetSnapshot {Id="popup",Bounds=new Rectangle(420,255,25,25),PaddingBounds=new Rectangle(420,255,25,25),Visible=true,Enabled=true});insert=new GroundContainerInsertCheck(f.Read,delegate{return map;},delegate{return tile;},f.ClientSize,from,to,rune,destination,0);rejected=false;try{insert.Verify();}catch(InvalidOperationException){rejected=true;}if(!rejected)throw new Exception("A covered harvest tile must not drag an inventory or overlay element.");
        }
    }
}
