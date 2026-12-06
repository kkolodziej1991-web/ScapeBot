using System;
using System.Drawing;
using System.Diagnostics;
using System.Collections.Generic;
using System.Threading;
namespace LuaActions {
    internal sealed partial class AlchemySession {
        const int TableId=24364;
        readonly ClientData client;readonly IWindowActionSink sink;readonly AlchemyOptions options;readonly CompanionView view;readonly Action<string> log;readonly CancellationToken token;readonly PlayerSnapshot origin;
        public AlchemySession(ClientData client,IWindowActionSink sink,AlchemyOptions options,CompanionView view,Action<string> log,CancellationToken token){this.client=client;this.sink=sink;this.options=options;this.view=view;this.log=log;this.token=token;origin=client.Player();}
        bool Safe(){sink.Check();token.ThrowIfCancellationRequested();var world=client.World();var p=world.Player;if(p.Name!=origin.Name||p.X!=origin.X||p.Y!=origin.Y||p.Z!=origin.Z||p.Walking||p.Health<=0||p.Health*100<p.MaxHealth*40)return false;foreach(var creature in world.Creatures)if(creature.Kind=="monster"&&!creature.Removed&&creature.HealthPercent>0&&creature.Z==p.Z&&Math.Max(Math.Abs(creature.X-p.X),Math.Abs(creature.Y-p.Y))<=7)return false;return true;}
        UiWidgetSnapshot ReadGround(){return AlchemyUiRead.Read<UiWidgetSnapshot>(((IGroundUiData)client).GroundUi,sink.Check,token);} ContainerUiSnapshot ReadUi(){return AlchemyUiRead.Read(client.ContainerUi,sink.Check,token);} void Wait(int ms){if(token.WaitHandle.WaitOne(ms))token.ThrowIfCancellationRequested();}
        Point Ground(int dx,int dy){if(view==null||view.step<8||view.width!=sink.ClientSize.Width||view.height!=sink.ClientSize.Height)throw new InvalidOperationException("Alchemy requires a current F6 calibration.");var centre=ClientUiTargets.PlayerCentre(ReadGround(),sink.ClientSize);return new Point(centre.X+dx*view.step,centre.Y+dy*view.step);}
        TileItem Top(int dx=0){foreach(var item in client.Tile(origin.X+dx,origin.Y-1,origin.Z).Items)if(item.DragTop){if(item.Id!=TableId)throw new InvalidOperationException("The north tile's accessible top item is not an alchemy table.");return item;}return null;}
        void TableClick(TileItem expected,bool activate=false,int dx=0){Point point=Ground(dx,-1);VerifiedInput.Send(sink,point,activate?VerifiedClickKind.AlchemyStart:VerifiedClickKind.ContainerOpen,delegate{if(!Safe())throw new InputTargetChangedException("Alchemy interrupted: player moved or nearby threat.",null);var top=Top(dx);if(top==null||top.Instance!=expected.Instance)throw new InputTargetChangedException("Alchemy table stack changed before input.",null);if(Ground(dx,-1)!=point)throw new InputTargetChangedException("Alchemy map projection changed.",null);var ui=ReadGround();var map=ClientUiTargets.GameMap(ui,sink.ClientSize);if(!map.PaddingBounds.Contains(point)||ui.Hit(point)!=map)throw new InputTargetChangedException("Alchemy table is covered by a client window.",null);},token);}
        void CloseTables(){foreach(var bag in client.Containers()){if(bag.Name!="alchemy table")continue;var input=new ContainerLootSink(sink,ReadUi,new LootOptions {Enabled=true,AutomaticSlots=true,CorpseContainerId=bag.Id});input.Bind(bag,null);input.CloseSource(token);Wait(80);}}
        ContainerSnapshot OpenTable(TileItem top){CloseTables();var before=new HashSet<string>();foreach(var bag in client.Containers())before.Add(bag.Id+":"+bag.Instance+":"+bag.ItemInstance);TableClick(top);var clock=Stopwatch.StartNew();while(clock.ElapsedMilliseconds<5000){if(!Safe())throw new InvalidOperationException("Alchemy opening deferred while unsafe.");ContainerSnapshot found=null;int count=0;foreach(var bag in client.Containers())if(bag.Name=="alchemy table"&&bag.ItemId==TableId&&bag.Capacity==12&&!before.Contains(bag.Id+":"+bag.Instance+":"+bag.ItemInstance)){found=bag;count++;}if(count==1)return found;if(count>1)throw new InvalidOperationException("More than one alchemy table opened; not guessed.");Wait(50);}throw new InvalidOperationException("Alchemy table opening was not confirmed; no repeat click sent.");}
        ContainerSnapshot Table(BagBinding binding){var bag=LootSortPlanner.Find(client.Containers(),binding);if(bag==null||bag.Name!="alchemy table"||bag.ItemId!=TableId||bag.Capacity!=12)throw new InvalidOperationException("Alchemy table identity changed.");return bag;}
        int Charges(ContainerSnapshot table){int total=0;foreach(var item in table.Items){if(item.Id!=options.RuneId||item.Container)throw new InvalidOperationException("Table contains a different item/rune type. It was not changed.");var detail=client.RuneDetails(item);if(detail.Unidentified)throw new InvalidOperationException("The table already contains an unidentified rune. Identify it before starting.");total+=detail.Charges;}if(total>100)throw new InvalidOperationException("Existing table charges exceed 100.");return total;}
        void PreviewRun(bool preview){
            bool identify=options.Identify;options.Identify=false;
            try{var settings=new LootSortSettings();settings.Sources.Add(AlchemySource.Resolve(options.Source,client.Containers()));var top=Top();if(top==null){log("Alchemy preview: no north table.");return;}var table=OpenTable(top);var binding=BagBinding.From(table);options.RuneId=table.Items.Length>0?table.Items[0].Id:0;var candidates=new List<AlchemyRune>();
                SortingSourceTree.Visit(settings,0,new List<SortingBagOpening>(),ReadUi,sink,Safe,delegate{},null,AlchemyLog,token,null,null,null,null,delegate(string path,ContainerSnapshot bag){var found=ReadRunes(path,bag,binding);if(candidates.Count>0&&found.Count>0&&candidates[0].ItemId!=found[0].ItemId)return;candidates.AddRange(found);});
                options.Source=settings.Sources[0];if(candidates.Count>0)options.RuneId=candidates[0].ItemId;var plan=AlchemyPlanner.Choose(candidates,options.RuneId,table.Items.Length,Charges(table),true);log("Alchemy preview: detected rune type "+options.RuneId+", "+plan.Slots+" additional slots, "+plan.Charges+" additional charges. Packed runes are not identified in preview.");
            }finally{options.Identify=identify;}
        }
        public void Run(bool preview){if(options.Collect){CollectRunes();return;}
            if(preview){PreviewRun(true);return;}
            if(!Safe())throw new InvalidOperationException("Stand still with no nearby monsters to use alchemy.");
            log("Alchemy: detecting rune types from source bags; maximum tables "+options.Tables+".");var settings=new LootSortSettings();settings.Sources.Add(AlchemySource.Resolve(options.Source,client.Containers()));
            var drained=new HashSet<string>();int completed=0;bool exhaustedTables=false;BagBinding tableBinding=null;
            Action nextTable=delegate{var top=Top();if(top==null){exhaustedTables=true;tableBinding=null;return;}tableBinding=BagBinding.From(OpenTable(top));var opened=Table(tableBinding);options.RuneId=opened.Items.Length>0?opened.Items[0].Id:0;Charges(opened);};
            nextTable();
            while(completed<options.Tables&&!exhaustedTables){
                settings.Sources[0]=AlchemySource.Resolve(settings.Sources[0],client.Containers());
                SortingSourceTree.Visit(settings,0,new List<SortingBagOpening>(),ReadUi,sink,Safe,delegate{},null,AlchemyLog,token,drained,null,null,delegate{return completed>=options.Tables||exhaustedTables;},delegate(string path,ContainerSnapshot opened){
                    while(completed<options.Tables&&!exhaustedTables){
                        var source=SortingSourceTree.Current(opened.Id,ReadUi,sink,token);var candidates=ReadRunes(path,source,tableBinding);var table=Table(tableBinding);
                        var plan=AlchemyPlanner.Choose(candidates,options.RuneId,table.Items.Length,Charges(table),true);
                        if(plan.Slots==0){if(!options.DropEmpty&&candidates.Count==0&&!Array.Exists(source.Items,item=>item.Container||IsRune(item)))drained.Add(path);return;}
                        log("Alchemy: using current backpack for "+plan.Slots+" runes; staying here across tables while runes fit.");
                        TransferPlan(plan,opened.Id,tableBinding);
                        var filled=Table(tableBinding);int total=Charges(filled);
                        if(filled.Items.Length==12||total==100){StartFilledTable(tableBinding);completed++;if(completed<options.Tables)nextTable();}
                        // Re-read this same bag before navigating to any sibling.
                    }
                },options.DropEmpty?(Func<string,ContainerSnapshot,ContainerSnapshot,ContainerItem,bool>)DropEmptyBackpack:null);
                options.Source=settings.Sources[0];
                if(completed>=options.Tables||exhaustedTables)break;
                var remainder=Table(tableBinding);
                if(remainder.Items.Length==0){log("Alchemy: no eligible runes found in source bags. Check identification and charges <=100.");break;}
                StartFilledTable(tableBinding);completed++;
                if(completed<options.Tables)nextTable();
            }
            log("Alchemy finished: "+completed+" table(s). Empty source branches were remembered for this batch.");
        }
        void AlchemyLog(string message){log(message.StartsWith("Sorter:")?"Alchemy:"+message.Substring(7):message);}
        bool DropEmptyBackpack(string path,ContainerSnapshot parent,ContainerSnapshot empty,ContainerItem item){
            if(empty.Items.Length!=0||empty.TotalSize!=0||empty.FirstIndex!=0)return false;
            string name=(empty.Name??"").ToLowerInvariant();if(!name.EndsWith("backpack")&&!name.EndsWith("bag"))return false;
            if(!Safe())throw new InvalidOperationException("Empty backpack drop deferred while unsafe.");
            SortingSlots.Ensure(parent,item.Slot,false,ReadUi,sink,Safe,AlchemyLog,token);parent=SortingSourceTree.Current(parent.Id,ReadUi,sink,token);
            if(item.Slot>=parent.Items.Length||parent.Items[item.Slot].Instance!=item.Instance)throw new InvalidOperationException("Empty backpack changed after returning to its parent.");
            var drag=sink as IVerifiedContainerDragSink;if(drag==null)throw new InvalidOperationException("Verified empty backpack drop unavailable.");
            var ui=ReadUi();var from=ContainerDragCheck.Centre(ContainerDragCheck.ActualSlot(ContainerDragCheck.Window(ui,parent),item.Slot).Bounds);var to=Ground(0,0);int before=GroundBagCount(item.Id);
            var check=new EmptyBackpackDropCheck(ReadUi,ReadGround,sink.ClientSize,parent,empty,item,from,to);
            var guard=new ContainerDragCheck(ReadUi,new LootOptions(),parent,null,from,to,emptyBackpackDrop:check);
            if(!drag.DragContainer(from,to,guard,Safe,token))throw new InvalidOperationException("Empty backpack drop was not sent.");
            var clock=Stopwatch.StartNew();while(clock.ElapsedMilliseconds<5000){Wait(50);var after=SortingSourceTree.Current(parent.Id,ReadUi,sink,token);if(after.Items.Length==parent.Items.Length-1&&after.Count(item.Id)==parent.Count(item.Id)-1&&GroundBagCount(item.Id)==before+1){log("Alchemy: completely empty "+empty.Name+" dropped onto your tile; removal verified.");return true;}}
            throw new InvalidOperationException("Empty backpack drop not confirmed in both source and ground; no repeat drag sent.");
        }
        int GroundBagCount(int itemId){int count=0;foreach(var item in client.Tile(origin.X,origin.Y,origin.Z).Items)if(item.Id==itemId)count++;return count;}
        bool IsRune(ContainerItem item){try{client.RuneDetails(item);return true;}catch(InvalidOperationException){return false;}}
        List<AlchemyRune> ReadRunes(string path,ContainerSnapshot source,BagBinding tableBinding){
            var result=new List<AlchemyRune>();var detected=new List<ContainerItem>();foreach(var item in source.Items)if(IsRune(item))detected.Add(item);var target=Table(tableBinding);var types=new List<AlchemyRune>();foreach(var candidate in detected){var detail=client.RuneDetails(candidate);types.Add(new AlchemyRune {ItemId=candidate.Id,Charges=detail.Charges,Verified=!detail.Unidentified});}int detectedType=AlchemyRuneAuto.Type(target.Items.Length>0?target.Items[0].Id:0,types,options.Identify);if(target.Items.Length==0&&detectedType>0){int found=detectedType;if(options.RuneId!=found)log("Alchemy: detected source rune type "+found+"; one type per table.");options.RuneId=found;}else if(target.Items.Length>0)options.RuneId=target.Items[0].Id;var slots=new List<int>();foreach(var item in detected)if(item.Id==options.RuneId)slots.Add(item.Slot);
            foreach(int slot in slots){var current=SortingSourceTree.Current(source.Id,ReadUi,sink,token);if(slot>=current.Items.Length||current.Items[slot].Id!=options.RuneId)throw new InvalidOperationException("Rune source changed.");var item=current.Items[slot];var detail=client.RuneDetails(item);
                if(detail.Unidentified&&options.Identify){SortingSlots.Ensure(current,slot,false,ReadUi,sink,Safe,AlchemyLog,token);var table=Table(tableBinding);var input=new ContainerLootSink(sink,ReadUi,new LootOptions {Enabled=true,AutomaticSlots=true,CorpseContainerId=current.Id,DestinationContainerId=table.Id,DestinationBagType=TableId});input.Bind(current,table);input.UseItem(slot,item.Id,item.Instance,Safe,token);var clock=Stopwatch.StartNew();do{Wait(50);current=SortingSourceTree.Current(source.Id,ReadUi,sink,token);if(slot>=current.Items.Length||current.Items[slot].Id!=options.RuneId)throw new InvalidOperationException("Identification changed the source unexpectedly.");item=current.Items[slot];detail=client.RuneDetails(item);}while(detail.Unidentified&&clock.ElapsedMilliseconds<5000);if(detail.Unidentified)throw new InvalidOperationException("Rune identification not confirmed; not clicked again.");log("Alchemy: identified rune; "+detail.Charges+" charges.");}
                result.Add(new AlchemyRune {Identity=path+":"+slot,SourcePath=path,ItemId=item.Id,Charges=detail.Charges,Verified=!detail.Unidentified});
            }return result;
        }
        void TransferPlan(AlchemyPlan plan,int sourceWindow,BagBinding tableBinding){
            plan.Runes.Sort(delegate(AlchemyRune a,AlchemyRune b){return RuneSlot(b).CompareTo(RuneSlot(a));});
            foreach(var rune in plan.Runes){int slot=RuneSlot(rune);var source=SortingSourceTree.Current(sourceWindow,ReadUi,sink,token);var destination=Table(tableBinding);if(slot>=source.Items.Length)throw new InvalidOperationException("Planned rune source is unavailable.");var item=source.Items[slot];var detail=client.RuneDetails(item);if(item.Id!=options.RuneId||detail.Unidentified||detail.Charges!=rune.Charges)throw new InvalidOperationException("Planned rune identity/charges changed; no transfer sent.");int before=Charges(destination);if(destination.Items.Length>=12||before+detail.Charges>100)throw new InvalidOperationException("Alchemy limits would be exceeded.");
                SortingSlots.Ensure(source,slot,false,ReadUi,sink,Safe,AlchemyLog,token);int dropSlot=AlchemyDrop.Slot(ContainerDragCheck.Window(ReadUi(),destination),options.RuneId);var input=new ContainerLootSink(sink,ReadUi,new LootOptions {Enabled=true,AutomaticSlots=true,CorpseContainerId=source.Id,DestinationContainerId=destination.Id,DestinationBagType=TableId});input.Bind(source,destination);Point from,to;int sourceCount=source.Count(options.RuneId),destinationCount=destination.Count(options.RuneId);
                if(!input.TransferAlchemy(slot,dropSlot,delegate{return Safe()&&client.RuneDetails(item).Charges==rune.Charges;},token,out from,out to))throw new InvalidOperationException("Rune transfer was not sent.");var clock=Stopwatch.StartNew();bool confirmed=false;while(clock.ElapsedMilliseconds<5000){Wait(50);var updated=Array.Find(client.Containers(),bag=>bag.Id==sourceWindow);var after=Table(tableBinding);if(updated!=null&&sourceCount-updated.Count(options.RuneId)==1&&after.Count(options.RuneId)-destinationCount==1&&Charges(after)-before==rune.Charges){confirmed=true;break;}}if(!confirmed)throw new InvalidOperationException("Rune transfer/charges not verified. Table kept; no processing sent.");log("Alchemy: transferred and verified "+rune.Charges+"-charge rune.");
            }
        }
        static int RuneSlot(AlchemyRune rune){return Int32.Parse(rune.Identity.Substring(rune.Identity.LastIndexOf(':')+1));}
        void StartFilledTable(BagBinding tableBinding){
            var filled=Table(tableBinding);if(filled.Items.Length==0)throw new InvalidOperationException("Empty table was not started.");int total=Charges(filled);var top=Top();if(top==null)throw new InvalidOperationException("Filled north table is not accessible.");
            TableClick(top,true);
            log("Alchemy: activation double-right-click sent for "+filled.Items.Length+" runes and "+total+" charges; waiting briefly before ground movement.");
            Wait(350);
            MoveActivatedTable();
        }
        void MoveActivatedTable(){
            var drag=sink as IVerifiedGroundDragSink;if(drag==null)throw new InvalidOperationException("Verified ground movement unavailable.");
            if(!Safe())throw new InvalidOperationException("Alchemy movement deferred: player moved or nearby threat.");
            Point centre=ClientUiTargets.PlayerCentre(ReadGround(),sink.ClientSize);Point from=new Point(centre.X,centre.Y-view.step),to=new Point(centre.X+view.step,centre.Y-view.step);
            var guard=new GroundDragCheck(ReadGround,sink.ClientSize,from,to,view.step,centre);
            // Follow the user's ground gesture sequence. Activated tables may
            // transform; exact item pointers and exposed stack counts are not
            // proof of which object the client chooses for a ground drag.
            if(!drag.DragGround(from,to,guard,Safe,token))throw new InvalidOperationException("Alchemy ground drag rejected: "+(guard.Failure??"player state changed")+". No activation or drag repeated.");
            Wait(200);
            log("Alchemy: ground drag north -> north-east sent; continuing to the next north table without exact stack-count verification.");
        }
    }
}