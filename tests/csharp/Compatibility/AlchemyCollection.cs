using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
namespace LuaActions {
    internal sealed class AlchemyCollectionSpace {
        public static bool Rollover(ContainerSnapshot bag){if(bag.FirstIndex!=0||bag.TotalSize>bag.Items.Length)throw new InvalidOperationException("Show the complete collection destination page.");if(bag.Capacity<2||bag.Items.Length>=bag.Capacity)throw new InvalidOperationException("Collection destination is completely full. Free one slot for an empty backpack before collecting.");return bag.Capacity-bag.Items.Length==1;}

#if TESTS
internal static void Test(){var bag=new ContainerSnapshot {Capacity=20,Items=new ContainerItem[18],TotalSize=18};if(Rollover(bag))throw new Exception("A bag with two free slots should accept a rune.");bag.Items=new ContainerItem[19];bag.TotalSize=19;if(!Rollover(bag))throw new Exception("The final slot must be reserved for a spare backpack.");bag.Items=new ContainerItem[20];bag.TotalSize=20;bool rejected=false;try{Rollover(bag);}catch(InvalidOperationException){rejected=true;}if(!rejected)throw new Exception("A full collection bag cannot pick up a spare backpack.");}
#endif

    }
    internal sealed partial class AlchemySession {
        ContainerSnapshot CollectionBag(int window){return SortingSourceTree.Current(window,ReadUi,sink,token);}
        ContainerSnapshot RefreshCollectionBag(ContainerSnapshot expected){var current=CollectionBag(expected.Id);if(current.ItemId!=expected.ItemId||current.Name!=expected.Name)throw new InvalidOperationException("Collection destination window changed to another container.");return current;}
        RuneDetail GroundRune(TileItem rune){return client.RuneDetails(new ContainerItem {Id=rune.Id,Count=1,Instance=rune.Instance});}
        string[] CollectionContents(ContainerSnapshot bag){var keys=new string[bag.Items.Length];for(int i=0;i<bag.Items.Length;i++){var item=bag.Items[i];string charges="item";try{charges="rune:"+client.RuneDetails(item).Charges;}catch(InvalidOperationException){}keys[i]=item.Id+":"+item.Count+":"+charges;}return keys;}
        ContainerLootSink CollectionInput(ContainerSnapshot bag){var input=new ContainerLootSink(sink,ReadUi,new LootOptions {Enabled=true,AutomaticSlots=true,CorpseContainerId=bag.Id});input.Bind(bag,null);return input;}
        void ClickCollectionTile(int dx,int dy,TileItem expected){
            Point point=Ground(dx,dy);VerifiedInput.Send(sink,point,VerifiedClickKind.ContainerOpen,delegate{if(!Safe()||Ground(dx,dy)!=point)throw new InputTargetChangedException("Collection player/map state changed.",null);var tile=client.Tile(origin.X+dx,origin.Y+dy,origin.Z);if(!Array.Exists(tile.Items,item=>item.Id==expected.Id&&item.Instance==expected.Instance))throw new InputTargetChangedException("Collection ground item changed.",null);var root=ReadGround();if(root.Hit(point)!=ClientUiTargets.GameMap(root,sink.ClientSize))throw new InputTargetChangedException("Collection ground tile is covered.",null);},token);
        }
        bool DragGroundIntoBag(TileItem item,int dx,int dy,ContainerSnapshot bag,Func<bool> additional){
            SortingSlots.Ensure(bag,bag.Items.Length,true,ReadUi,sink,Safe,AlchemyLog,token);
            Point from=Ground(dx,dy),to=ContainerDragCheck.Centre(ContainerDragCheck.ActualSlot(ContainerDragCheck.Window(ReadUi(),bag),bag.Items.Length).Bounds);
            var drag=sink as IVerifiedContainerDragSink;if(drag==null)throw new InvalidOperationException("Verified ground-to-bag collection unavailable.");
            Func<TileSnapshot> tile=delegate{return client.Tile(origin.X+dx,origin.Y+dy,origin.Z);};
            var insert=new GroundContainerInsertCheck(ReadUi,ReadGround,tile,sink.ClientSize,from,to,item,bag,bag.Items.Length);
            var guard=new ContainerDragCheck(ReadUi,new LootOptions(),null,bag,from,to,groundInsert:insert);
            return drag.DragContainer(from,to,guard,delegate{return Safe()&&Ground(dx,dy)==from&&additional();},token);
        }
        ContainerSnapshot EmptyGroundBackpack(TileItem spare,ContainerSnapshot destination){
            var before=new HashSet<string>();foreach(var bag in client.Containers())before.Add(bag.Id+":"+bag.Instance+":"+bag.ItemInstance);
            ClickCollectionTile(0,0,spare);var clock=Stopwatch.StartNew();
            while(clock.ElapsedMilliseconds<5000){Wait(50);if(!Safe())throw new InvalidOperationException("Collection spare inspection interrupted.");ContainerSnapshot found=null;foreach(var bag in client.Containers())if(bag.ItemId==spare.Id&&!before.Contains(bag.Id+":"+bag.Instance+":"+bag.ItemInstance)){if(found!=null)throw new InvalidOperationException("Spare backpack window is ambiguous.");found=bag;}
                if(found==null)continue;if(found.Id==destination.Id)throw new InvalidOperationException("Spare backpack replaced the collection destination window. Open it in a separate window before collecting.");
                string name=(found.Name??"").ToLowerInvariant();if(!name.EndsWith("backpack")&&!name.EndsWith("bag"))throw new InvalidOperationException("The accessible container under your character is not a backpack.");
                if(found.Items.Length!=0||found.TotalSize!=0||found.FirstIndex!=0)throw new InvalidOperationException("The accessible backpack under your character is not empty. Expose an empty backpack before collecting.");return found;
            }throw new InvalidOperationException("Empty backpack inspection did not open a matched container; no pickup repeated.");
        }
        ContainerSnapshot CollectionRollover(ContainerSnapshot parent,Stack<ContainerSnapshot> parents){
            var spare=Array.Find(client.Tile(origin.X,origin.Y,origin.Z).Items,item=>item.DragTop&&item.Container);
            if(spare==null)throw new InvalidOperationException("Collection needs an accessible empty backpack under your character. The final destination slot is reserved.");
            var inspected=EmptyGroundBackpack(spare,parent);var inspectedBinding=BagBinding.From(inspected);parent=RefreshCollectionBag(parent);
            int slot=parent.Items.Length;if(parent.Capacity-slot!=1)throw new InvalidOperationException("Reserved spare backpack slot changed.");var beforeContents=CollectionContents(parent);
            if(!DragGroundIntoBag(spare,0,0,parent,delegate{var empty=LootSortPlanner.Find(client.Containers(),inspectedBinding);return empty!=null&&empty.Items.Length==0&&empty.TotalSize==0;}))throw new InvalidOperationException("Spare backpack pickup was not sent.");
            var clock=Stopwatch.StartNew();ContainerSnapshot updated=null;
            while(clock.ElapsedMilliseconds<5000){Wait(50);updated=RefreshCollectionBag(parent);int added=AlchemyInventoryDelta.Added(beforeContents,CollectionContents(updated));if(added>=0&&updated.Items[added].Id==spare.Id&&!Array.Exists(client.Tile(origin.X,origin.Y,origin.Z).Items,item=>item.Instance==spare.Instance)){slot=AlchemyInventoryDelta.ContainerSlot(parent,updated,spare.Id,added);if(slot<0)throw new InvalidOperationException("Spare was picked up, but its new slot is ambiguous after an inventory refresh. Open that empty bag manually; no different bag was guessed.");break;}updated=null;}
            if(updated==null)throw new InvalidOperationException("Spare backpack pickup not confirmed; no pickup repeated.");
            var stillOpen=LootSortPlanner.Find(client.Containers(),inspectedBinding);if(stillOpen!=null)CollectionInput(stillOpen).CloseSource(token);
            SortingSlots.Ensure(updated,slot,false,ReadUi,sink,Safe,AlchemyLog,token);CollectionInput(updated).OpenSourceChild(slot,Safe,token);
            clock.Restart();while(clock.ElapsedMilliseconds<5000){Wait(50);var child=CollectionBag(updated.Id);if(!BagBinding.From(updated).Matches(child)){if(child.ItemId!=spare.Id||child.Items.Length!=0||child.TotalSize!=0)throw new InvalidOperationException("Picked-up spare backpack did not open as an empty collection destination.");parents.Push(updated);log("Alchemy collection: empty backpack picked up into the reserved source slot; collecting into it.");return child;}}
            throw new InvalidOperationException("Picked-up spare backpack navigation was not confirmed.");
        }
        void CollectRunes(){
            if(!Safe())throw new InvalidOperationException("Stand still without nearby monsters to collect runes.");
            options.Source=AlchemySource.Resolve(options.Source,client.Containers());var destination=CollectionBag(options.Source.WindowId);var parents=new Stack<ContainerSnapshot>();int collected=0;
            log("Alchemy collection: north-east tables -> source backpack; collected tables -> north. No processing timer is assumed.");
            for(int batch=0;batch<options.Tables;batch++){
                var tile=client.Tile(origin.X+1,origin.Y-1,origin.Z);var rune=Array.Find(tile.Items,item=>IsRune(new ContainerItem {Id=item.Id,Instance=item.Instance,Count=1}));
                var tableTarget=Array.Find(tile.Items,item=>!client.AlchemyTerrain(item.Id));
                if(rune==null&&tableTarget==null){log("Alchemy collection: no table/rune north-east; finished.");break;}
                destination=RefreshCollectionBag(destination);if(AlchemyCollectionSpace.Rollover(destination))destination=CollectionRollover(destination,parents);
                if(rune==null){ClickCollectionTile(1,-1,tableTarget);Wait(350);}
                destination=RefreshCollectionBag(destination);var beforeContents=CollectionContents(destination);
                log("Alchemy collection: assuming ready rune north-east; dragging directly into the source bag.");
                if(!DragGroundIntoBag(null,1,-1,destination,delegate{return true;}))throw new InvalidOperationException("Harvested rune pickup was not sent.");
                var verify=Stopwatch.StartNew();bool confirmed=false;RuneDetail detail=null;while(verify.ElapsedMilliseconds<5000){Wait(50);var after=RefreshCollectionBag(destination);int added=AlchemyInventoryDelta.Added(beforeContents,CollectionContents(after));if(added>=0){var received=after.Items[added];try{detail=client.RuneDetails(received);}catch(InvalidOperationException){throw new InvalidOperationException("The pickup added item "+received.Id+", but it has no readable rune charges. No table movement or repeat pickup sent.");}if(detail.Unidentified)throw new InvalidOperationException("Collected rune is unidentified; no table movement sent.");destination=after;confirmed=true;break;}}
                if(!confirmed)throw new InvalidOperationException("Rune pickup was not confirmed in the source bag; no table movement or repeat pickup sent.");
                collected++;log("Alchemy collection: rune collected and verified: item "+detail.ItemId+", "+detail.Charges+" charges.");MoveCollectedTable();
            }
            while(parents.Count>0){var current=CollectionBag(destination.Id);var expected=parents.Pop();CollectionInput(current).ReturnSourceToParent(token);var clock=Stopwatch.StartNew();bool restored=false;while(clock.ElapsedMilliseconds<5000){Wait(50);destination=CollectionBag(current.Id);if(!BagBinding.From(current).Matches(destination)){if(destination.ItemId!=expected.ItemId||destination.Name!=expected.Name)throw new InvalidOperationException("Collection returned to an unexpected parent backpack.");restored=true;break;}}if(!restored)throw new InvalidOperationException("Collection source parent restoration was not confirmed.");}
            options.Source=BagBinding.From(destination);log("Alchemy collection finished: "+collected+" rune(s). Source window restored.");
        }
        void MoveCollectedTable(){
            if(Array.Exists(client.Tile(origin.X+1,origin.Y-1,origin.Z).Items,item=>IsRune(new ContainerItem {Id=item.Id,Instance=item.Instance,Count=1})))throw new InvalidOperationException("Another rune remains north-east; the table was not moved.");
            var drag=sink as IVerifiedGroundDragSink;if(drag==null)throw new InvalidOperationException("Verified collected-table movement unavailable.");
            Point centre=ClientUiTargets.PlayerCentre(ReadGround(),sink.ClientSize),from=new Point(centre.X+view.step,centre.Y-view.step),to=new Point(centre.X,centre.Y-view.step);var guard=new GroundDragCheck(ReadGround,sink.ClientSize,from,to,view.step,centre);
            if(!drag.DragGround(from,to,guard,Safe,token))throw new InvalidOperationException("Collected table ground drag rejected: "+(guard.Failure??"player state changed")+". No drag repeated.");Wait(200);log("Alchemy collection: emptied table drag north-east -> north sent; continuing.");
        }
    }
}
