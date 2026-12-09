using System;
using System.Collections.Generic;
using System.Threading;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace LuaActions {
    internal static class VialPackingTests {
        sealed class Node {
            static int serial;
            public string Key="node-"+(++serial);
            public void Refresh(){Key="node-"+(++serial);}
            public bool Bag=true;public int Type=2854,Count=1,Capacity=20;
            public Node Parent;public List<Node> Items=new List<Node>();
            public Node Add(Node node){node.Parent=this;Items.Add(node);return node;}
        }
        sealed class Port : IVialPackingPort {
            public readonly Node Root=new Node(),Staging=new Node(),Output=new Node();
            public readonly List<Node> Opened=new List<Node>();
            public Node Source,Destination,Processed;public int Moves,Opens,Backs;public bool FailBeforeMove,FailAfterMove,FailAfterStagedOpen,FailAfterSourceOpen,FailAfterOutputOpen,FailAfterBack,RefreshRoots,FailNextMainRead,PrependMoves,RefreshItemsOnMove;public Action AfterMove;
            int sourceView,destinationView,outputView;
            public Port(){Source=Root;Destination=Staging;Processed=Output;}
            Node At(int window){if(window==3)return Source;if(window==5)return Destination;if(window==7)return Processed;throw new Exception("unknown packing test window");}
            void Set(int window,Node node){if(RefreshRoots)node.Refresh();if(window==3){Source=node;sourceView++;}else if(window==5){Destination=node;destinationView++;}else{Processed=node;outputView++;}}
            public ContainerSnapshot Read(int window) {
                if(window==5&&FailNextMainRead){FailNextMainRead=false;throw new InvalidOperationException("main read interrupted");}
                var bag=At(window);var items=new List<ContainerItem>();
                foreach(var node in bag.Items)items.Add(new ContainerItem {Id=node.Type,Count=node.Count,Slot=items.Count,Instance=node.Key,Container=node.Bag});
                return new ContainerSnapshot {Id=window,ItemId=bag.Type,Name="backpack",Instance="window-"+bag.Key+"-"+(window==3?sourceView:window==5?destinationView:outputView),ItemInstance=bag.Key,Capacity=bag.Capacity,TotalSize=items.Count,Items=items.ToArray()};
            }
            public ContainerSnapshot Open(ContainerSnapshot parent,ContainerItem item,CancellationToken token) {
                token.ThrowIfCancellationRequested();if(!BagBinding.From(parent).Matches(Read(parent.Id)))throw new Exception("wrong open parent");
                var next=At(parent.Id).Items[item.Slot];if(next.Key!=item.Instance||!next.Bag)throw new Exception("wrong child");
                Set(parent.Id,next);Opens++;Opened.Add(next);
                if(parent.Id==3&&FailAfterSourceOpen){FailAfterSourceOpen=false;throw new InvalidOperationException("source opening acknowledgement lost");}
                if(parent.Id==7&&FailAfterOutputOpen){FailAfterOutputOpen=false;throw new InvalidOperationException("processed holder opening acknowledgement lost");}
                if(parent.Id==5&&FailAfterStagedOpen){FailAfterStagedOpen=false;throw new InvalidOperationException("opening acknowledgement lost");}
                return Read(parent.Id);
            }
            public ContainerSnapshot Back(ContainerSnapshot child,ContainerSnapshot expected,CancellationToken token) {
                token.ThrowIfCancellationRequested();var node=At(child.Id).Parent;
                if(node==null||node.Key!=expected.ItemInstance)throw new Exception("wrong original parent");
                Set(child.Id,node);Backs++;
                if(FailAfterBack){FailAfterBack=false;throw new InvalidOperationException("back acknowledgement lost");}
                return Read(child.Id);
            }
            public void Move(ContainerSnapshot source,ContainerItem item,ContainerSnapshot destination,CancellationToken token) {
                token.ThrowIfCancellationRequested();if(FailBeforeMove){FailBeforeMove=false;throw new InvalidOperationException("drag rejected");}
                var a=At(source.Id);var b=At(destination.Id);
                if(b.Items.Count>=b.Capacity)throw new Exception("destination full");
                var node=a.Items[item.Slot];if(node.Key!=item.Instance)throw new Exception("wrong move item");
                a.Items.RemoveAt(item.Slot);if(PrependMoves){b.Items.Insert(0,node);node.Parent=b;}else b.Add(node);Moves++;
                if(RefreshItemsOnMove){foreach(var x in a.Items)x.Refresh();foreach(var x in b.Items)x.Refresh();}
                if(AfterMove!=null)AfterMove();
                if(FailAfterMove){FailAfterMove=false;throw new InvalidOperationException("acknowledgement lost");}
            }
            public void Fill(){Destination.Add(new Node {Bag=false,Type=2006,Count=1});}
        }
        static void Check(bool value,string message){if(!value)throw new Exception("Vial packing: "+message);Console.WriteLine("PASS: vial packing "+message);}
        static bool Reject(Action action){try{action();return false;}catch(InvalidOperationException){return true;}}
        static VialPackingSession Session(Port port){return new VialPackingSession(port,port.Read(3),port.Read(5));}
        static Node Filled(Node parent,int slots=20,int type=2006) {
            var bag=parent.Add(new Node());for(int i=0;i<slots;i++)bag.Add(new Node {Bag=false,Type=type});return bag;
        }
        static VialPackingSession Collector(Port p,int limit,bool fullOnly=true){return new VialPackingSession(p,p.Read(3),p.Read(5),new HashSet<int>{2006},limit,fullOnly);}
        static void Collect(VialPackingSession s){while(s.Next(CancellationToken.None)){} }
        static int LargeStorage(bool indexed,out int skipped,bool empty=true){
            var p=new Port {PrependMoves=true,RefreshRoots=true,RefreshItemsOnMove=true};int leaf=0;
            for(int i=0;i<5;i++){var branch=p.Root.Add(new Node());for(int j=0;j<5;j++){var group=branch.Add(new Node());for(int k=0;k<20;k++){var bag=group.Add(new Node());if(empty?leaf<250:leaf>=250)bag.Add(new Node {Bag=false,Type=2006});leaf++;}}}
            VialPackingSession batch=null;skipped=0;
            for(int run=0;run<6;run++){
                if(batch==null||!indexed)batch=Batch(p,10,empty);
                else Check(batch.RestartBatch(p.Read(3),p.Read(5),new HashSet<int>{2006},10,empty),"completed storage index can be reused for another batch");
                Collect(batch);if(batch.Outstanding!=10)throw new Exception("Large storage skipped eligible empty backpacks.");skipped+=batch.SkippedBranches;
                foreach(var bag in p.Staging.Items)if(empty)bag.Add(new Node {Bag=false,Type=2006});else bag.Items.Clear();
                batch.PutBack(CancellationToken.None);
                if(p.Source!=p.Root||p.Staging.Items.Count!=0)throw new Exception("Large storage return did not restore the expected windows.");
            }
            return p.Opens;
        }
        static void SpeedTests(){
            CacheTests();
            int baselineSkipped,indexSkipped;int baseline=LargeStorage(false,out baselineSkipped),indexed=LargeStorage(true,out indexSkipped);
            Check(indexed<baseline/2&&indexSkipped>0,"500-backpack mixed storage avoids repeated filled-branch inspections across six batches");
            Console.WriteLine("BENCHMARK: 500 backpacks / six batches of ten; opens without index="+baseline+"; indexed="+indexed+"; skipped branches="+indexSkipped+". Fixture operation counts, not live timings.");
            baseline=LargeStorage(false,out baselineSkipped,false);indexed=LargeStorage(true,out indexSkipped,false);
            Check(indexed<baseline/2&&indexSkipped>0,"500-backpack filled mode skips previously verified empty branches across sell batches");
            Console.WriteLine("BENCHMARK filled: opens without index="+baseline+"; indexed="+indexed+"; skipped branches="+indexSkipped+".");
            var change=new Port {PrependMoves=true,RefreshRoots=true};change.Root.Add(new Node());Filled(change.Root,2);Filled(change.Root,2);
            var remembered=Batch(change,1,true);Collect(remembered);change.Staging.Items[0].Add(new Node {Bag=false,Type=2006});remembered.PutBack(CancellationToken.None);
            Check(remembered.RestartBatch(change.Read(3),change.Read(5),new HashSet<int>{2006},2,false),"storage memory supports switching from fill to sell mode");
            Collect(remembered);foreach(var bag in change.Staging.Items)bag.Items.Clear();remembered.PutBack(CancellationToken.None);
            Check(remembered.RestartBatch(change.Read(3),change.Read(5),new HashSet<int>{2006},2,true),"storage memory supports switching back to empty mode");
            Collect(remembered);Check(remembered.Outstanding==2,"returned backpacks are rechecked after manual contents changes rather than trusted from old memory");
            Check(!remembered.RestartBatch(change.Read(3),change.Read(5),new HashSet<int>{2006},2,true),"storage memory cannot restart over an outstanding batch");
            remembered.PutBack(CancellationToken.None);change.Root.Refresh();
            Check(!remembered.RestartBatch(change.Read(3),change.Read(5),new HashSet<int>{2006},2,true),"a changed storage root starts a fresh index instead of reusing another bag's memory");
            var f=new ContainerInputTests.Fixture();f.Ui.Windows[0].Container.Name="backpack";
            var port=new VialPackingPort(f.Read,f,delegate{return true;},delegate{},delegate{return new[]{f.Ui.Windows[0].Container,f.Ui.Windows[1].Container};});
            port.Read(3);ContainerInputTests.Fixture.Items(f.Ui.Windows[0]);
            Check(port.Read(3).Items.Length==0&&port.ContainerReads==2&&port.UiReads==0,"status observations read fresh container data without rebuilding the game UI");
            var verified=new ContainerInputTests.Fixture {SimulateTransfer=true,PrependTransfers=true};verified.Ui.Windows[0].Container.Name="backpack";
            var verifiedPort=new VialPackingPort(verified.Read,verified,delegate{return true;},delegate{},verified.Containers);
            var src=verifiedPort.Read(3);verifiedPort.Move(src,src.Items[0],verifiedPort.Read(5),CancellationToken.None);
            Check(verifiedPort.UiReads>0&&verified.Downs==1,"lightweight observations still perform fresh UI endpoint checks before the drag");
            var ui=f.Read();ui.Windows[0].Container.ItemId=2853;ui.Windows[0].Container.Name="bag";
            var tile=new TileSnapshot {Items=new[]{new TileItem {Id=2853,Container=true,Instance="ground-copy"}}};
            Check(VialPackingBindings.Ground(ui,tile)==ui.Windows[0],"setup detects the unique open storage bag under the character");
            ui.BackpackItems.Add(new ContainerUiBagItem {WidgetPath="/root/slotBack",ItemId=2854,Instance=ui.Windows[1].Container.ItemInstance});
            Check(VialPackingBindings.Equipped(ui,ui.Windows[0])==ui.Windows[1],"setup detects the open equipped main backpack");
        }
        static void CacheTests(){
            foreach(bool empty in new[]{true,false}){
                var p=new Port {PrependMoves=true,RefreshRoots=true,RefreshItemsOnMove=true};
                var leaves=new List<Node>();for(int i=0;i<6;i++)leaves.Add(empty?p.Root.Add(new Node()):Filled(p.Root,2));
                var batch=Batch(p,3,!empty);Collect(batch);
                Check(batch.Outstanding==0&&batch.CanReuseStorage(p.Read(3)),"a completed scan retains its storage cache for a bag refresh");
                int opens=p.Opens,backs=p.Backs;
                Check(batch.RestartBatch(p.Read(3),p.Read(5),new HashSet<int>{2006},3,empty),"cached contents can be selected after changing mode");
                Collect(batch);
                Check(batch.Outstanding==3&&batch.CachedPulls==3&&batch.Inspected==0&&p.Opens==opens&&p.Backs==backs,
                    "known "+(empty?"empty":"vial")+" leaf backpacks transfer without opening them again, even when item addresses refresh");
                batch.PutBack(CancellationToken.None);
                p.Opened.Clear();
                Check(batch.RestartBatch(p.Read(3),p.Read(5),new HashSet<int>{2006},3,empty),"same-mode cache survives the batch return");
                Collect(batch);
                Check(batch.Outstanding==3&&batch.CachedPulls==3&&p.Opened.Count==0,
                    "untouched cached stock is pulled before the returned backpacks need another inspection");
                batch.PutBack(CancellationToken.None);
            }
            foreach(bool empty in new[]{true,false}){
                var p=new Port {PrependMoves=true,RefreshRoots=true,RefreshItemsOnMove=true};
                var parent=p.Root.Add(new Node());var leaves=new List<Node>();
                for(int i=0;i<4;i++)leaves.Add(empty?parent.Add(new Node()):Filled(parent,2));
                var batch=Batch(p,2,empty);Collect(batch);var returned=new List<Node>(p.Staging.Items);
                foreach(var leaf in returned)if(empty)leaf.Add(new Node {Bag=false,Type=2006});else leaf.Items.Clear();
                batch.PutBack(CancellationToken.None);p.Opened.Clear();
                batch.RestartBatch(p.Read(3),p.Read(5),new HashSet<int>{2006},2,empty);Collect(batch);
                Check(batch.Outstanding==2&&!p.Opened.Exists(returned.Contains)&&batch.Inspected==3,
                    "nested "+(empty?"fill":"sell")+" batches inspect untouched leaves without reopening the previous batch");
                batch.PutBack(CancellationToken.None);
            }
            var fallback=new Port {PrependMoves=true,RefreshRoots=true};var only=fallback.Root.Add(new Node());
            var recheck=Batch(fallback,1,true);Collect(recheck);recheck.PutBack(CancellationToken.None);
            int priorOpens=fallback.Opens;
            recheck.RestartBatch(fallback.Read(3),fallback.Read(5),new HashSet<int>{2006},1,true);Collect(recheck);
            Check(recheck.Outstanding==1&&fallback.Opens==priorOpens+1,"returned stock is rechecked and remains available when no untouched stock remains");
            only.Add(new Node {Bag=false,Type=2006});recheck.PutBack(CancellationToken.None);
            recheck.RestartBatch(fallback.Read(3),fallback.Read(5),new HashSet<int>{2006},1,true);Collect(recheck);
            Check(recheck.Outstanding==0,"changed returned contents never reuse the old empty classification");
            priorOpens=fallback.Opens;recheck.RestartBatch(fallback.Read(3),fallback.Read(5),new HashSet<int>{2006},1,true);Collect(recheck);
            Check(fallback.Opens==priorOpens,"a rechecked nonmatching backpack is skipped on subsequent pulls");
            fallback.Root.Add(new Node());
            Check(!recheck.CanReuseStorage(fallback.Read(3)),"refreshing bags discards the cache when the visible storage layout changed");
            foreach(bool after in new[]{true,false}){
                var p=new Port {PrependMoves=true,RefreshRoots=true,RefreshItemsOnMove=true};Filled(p.Root,2);Filled(p.Root,2);
                var batch=Batch(p,2,true);Collect(batch);int opens=p.Opens;
                batch.RestartBatch(p.Read(3),p.Read(5),new HashSet<int>{2006},2,false);
                if(after)p.FailAfterMove=true;else p.FailBeforeMove=true;
                Check(Reject(delegate{batch.Next(CancellationToken.None);})&&batch.HasPending,"cached transfer retains recovery state after a "+(after?"lost acknowledgement":"rejected drag"));
                if(!after)Check(Reject(delegate{batch.PutBack(CancellationToken.None);}),"rejected cached transfer is reconciled before returning a batch");
                batch.PutBack(CancellationToken.None);
                Check(p.Opens==opens&&p.Moves==(after?2:0)&&batch.Outstanding==0&&p.Root.Items.Count==2,
                    "cached transfer recovery preserves both backpacks without duplicate drags or inspections");
                batch.RestartBatch(p.Read(3),p.Read(5),new HashSet<int>{2006},2,false);Collect(batch);
                Check(batch.Outstanding==2,"cached transfer recovery does not skip the next sibling on a later pull");
                batch.PutBack(CancellationToken.None);
            }
        }
        static VialPackingSession Batch(Port p,int limit,bool empty){return new VialPackingSession(p,p.Read(3),p.Read(5),empty?new HashSet<int>():new HashSet<int>{2006},limit,false,true,empty);}
        static VialPackingSession SplitBatch(Port p,int limit,bool empty,HashSet<string> sourceHolders=null,HashSet<string> outputHolders=null){return new VialPackingSession(p,p.Read(3),p.Read(5),new HashSet<int>{2006},limit,false,true,empty,p.Read(7),sourceHolders,outputHolders);}
        static void SeparateStorageTests(){
            var p=new Port {PrependMoves=true,RefreshRoots=true,RefreshItemsOnMove=true};p.Root.Capacity=p.Output.Capacity=2;
            var leaves=new List<Node>();for(int i=0;i<2;i++){
                var input=p.Root.Add(new Node {Capacity=5});for(int j=0;j<5;j++)leaves.Add(input.Add(new Node()));
                p.Output.Add(new Node {Capacity=5});
            }
            var holders=new List<Node>(p.Output.Items);var batch=SplitBatch(p,5,true);
            for(int run=0;run<2;run++){
                if(run>0)Check(batch.RestartBatch(p.Read(3),p.Read(5),new HashSet<int>{2006},5,true,p.Read(7)),"separate storage keeps its source and output indexes for another pull");
                Collect(batch);Check(batch.Outstanding==5,"separate storage pulls the configured batch");
                foreach(var leaf in p.Staging.Items)leaf.Add(new Node {Bag=false,Type=2006});
                batch.PutBack(CancellationToken.None);
                Check(p.Staging.Items.Count==0&&p.Source==p.Root&&p.Processed==p.Output&&batch.Outstanding==0,"Put back deposits the batch in processed storage and restores all root windows");
            }
            Check(p.Root.Items.TrueForAll(x=>x.Items.Count==0)&&holders[0].Items.Count==5&&holders[1].Items.Count==5,"processed backpacks are separated from the depleted pull holders");
            int payloadOpens=0;foreach(var opened in p.Opened)if(leaves.Contains(opened))payloadOpens++;
            Check(payloadOpens==10,"newly deposited payload is never traversed as output storage");
            var supplyMap=batch.ProcessedHolderPaths();var outputMap=batch.SourceHolderPaths();
            p.Source=p.Output;p.Processed=p.Root;var sell=SplitBatch(p,5,false,supplyMap,outputMap);Collect(sell);
            foreach(var leaf in p.Staging.Items)leaf.Items.Clear();sell.PutBack(CancellationToken.None);
            Check(sell.Outstanding==0&&p.Staging.Items.Count==0,"swapping storage roles supports selling and depositing emptied backpacks into the old supply");
            supplyMap=sell.ProcessedHolderPaths();outputMap=sell.SourceHolderPaths();p.Source=p.Root;p.Processed=p.Output;
            var buy=SplitBatch(p,10,true,supplyMap,outputMap);Collect(buy);
            Check(buy.Outstanding==5&&p.Staging.Items.TrueForAll(leaves.Contains),"swapping back remembers empty structural holders and only pulls payload backpacks");
            buy.PutBack(CancellationToken.None);

            p=new Port {PrependMoves=true,RefreshRoots=true};p.Output.Capacity=3;for(int i=0;i<8;i++)p.Root.Add(new Node());
            batch=SplitBatch(p,5,true);Collect(batch);
            Check(batch.Outstanding==3&&batch.CompletionReason.Contains("Processed storage"),"processed capacity limits a pull before any backpack is stranded and explains the short batch");
            Check(batch.EmptyBatchSlots==60,"combined buying uses the actual three-backpack capacity instead of the configured five-backpack maximum");
            batch.PutBack(CancellationToken.None);int moves=p.Moves;
            batch.RestartBatch(p.Read(3),p.Read(5),new HashSet<int>{2006},5,true,p.Read(7));
            Check(Reject(delegate{Collect(batch);})&&p.Moves==moves&&batch.Outstanding==0,"full processed storage prevents a new pull before any drag");

            foreach(bool before in new[]{false,true}){
                p=new Port {PrependMoves=true,RefreshRoots=true,RefreshItemsOnMove=true};for(int i=0;i<3;i++)Filled(p.Root,2);
                batch=SplitBatch(p,3,false);Collect(batch);
                if(before)p.FailBeforeMove=true;else p.FailAfterMove=true;
                Check(Reject(delegate{batch.PutBack(CancellationToken.None);}),"separate deposit preserves its receipt after "+(before?"a rejected drag":"a lost acknowledgement"));
                batch.PutBack(CancellationToken.None);
                Check(p.Moves==6&&batch.Outstanding==0&&p.Root.Items.Count==0&&p.Output.Items.Count==3,"separate deposit recovery commits each backpack exactly once");
            }
            p=new Port {PrependMoves=true,RefreshRoots=true};p.Root.Add(new Node());p.Root.Add(new Node());batch=SplitBatch(p,2,true);p.FailAfterMove=true;
            Check(Reject(delegate{Collect(batch);})&&batch.HasPending,"an interrupted pull retains its receipt before the processed return starts");
            batch.PutBack(CancellationToken.None);
            Check(p.Moves==2&&p.Root.Items.Count==1&&p.Output.Items.Count==1&&p.Staging.Items.Count==0,"Put back reconciles a partial pull and deposits it in processed storage once");
            p=new Port();p.Root.Add(new Node());p.Root.Add(new Node());batch=SplitBatch(p,2,true);
            using(var stop=new CancellationTokenSource()){
                p.AfterMove=stop.Cancel;bool stopped=false;try{CollectWithToken(batch,stop.Token);}catch(OperationCanceledException){stopped=true;}
                Check(stopped&&batch.Outstanding==1,"Stop preserves the partial separate-storage batch");
            }
            p.AfterMove=null;batch.PutBack(CancellationToken.None);
            Check(p.Moves==2&&p.Output.Items.Count==1,"a stopped batch can still be deposited in processed storage");
            foreach(bool openFailure in new[]{true,false}){
                p=new Port {RefreshRoots=true};p.Root.Add(new Node());p.Output.Add(new Node());batch=SplitBatch(p,1,true);
                if(openFailure)p.FailAfterOutputOpen=true;else p.FailAfterBack=true;
                Check(Reject(delegate{Collect(batch);})&&p.Moves==0,"interrupted output indexing does not pull a backpack before storage capacity is known");
                int opens=p.Opens,backs=p.Backs;Collect(batch);
                Check(batch.Outstanding==1&&(openFailure?p.Opens==opens+1:p.Backs==backs+1),"output indexing reconciles completed navigation without repeating its click");
                batch.PutBack(CancellationToken.None);
            }
            p=new Port {RefreshRoots=true};p.Root.Add(new Node());p.Output.Add(new Node());batch=SplitBatch(p,1,true);Collect(batch);
            p.AfterMove=delegate{p.FailAfterBack=true;};
            Check(Reject(delegate{batch.PutBack(CancellationToken.None);})&&batch.Outstanding==0&&batch.HasPending,"a lost final output parent response retains navigation recovery after all deposits");
            p.AfterMove=null;int priorBacks=p.Backs;batch.PutBack(CancellationToken.None);
            Check(p.Backs==priorBacks&&p.Moves==2&&!batch.HasPending,"final processed-root recovery does not repeat a parent click or a deposit");
            p=new Port();p.Root.Add(new Node());batch=SplitBatch(p,1,true);Collect(batch);p.Processed=new Node();moves=p.Moves;
            Check(Reject(delegate{batch.PutBack(CancellationToken.None);})&&p.Moves==moves,"replacing processed storage blocks a return before sending a drag");
            Check(Reject(delegate{new VialPackingSession(p,p.Read(3),p.Read(5),new HashSet<int>{2006},1,false,true,true,p.Read(3));}),"supply, main and processed storage must be distinct");

            p=new Port {PrependMoves=true,RefreshRoots=true};var holder=p.Output.Add(new Node());var oldPayload=holder.Add(new Node());p.Root.Add(new Node());
            batch=new VialPackingSession(p,p.Read(3),p.Read(5),new HashSet<int>{2006},1,false,true,true,p.Read(7),null,null,1,0);Collect(batch);batch.PutBack(CancellationToken.None);
            Check(!p.Opened.Contains(oldPayload)&&oldPayload.Items.Count==0&&holder.Items.Count==2,"explicit output holder levels keep old empty payload closed after reopening the tool");
            p.Root.Add(new Node());p.Source=p.Output;p.Processed=p.Root;
            var exact=new VialPackingSession(p,p.Read(3),p.Read(5),new HashSet<int>{2006},5,false,true,true,p.Read(7),null,null,0,1);Collect(exact);
            Check(exact.Outstanding==2&&!p.Staging.Items.Contains(holder),"explicit pull holder levels leave storage folders in place without requiring a previous cache");
            exact.PutBack(CancellationToken.None);

            p=new Port {PrependMoves=true,RefreshRoots=true,RefreshItemsOnMove=true};p.Root.Capacity=5;p.Output.Capacity=6;leaves.Clear();
            for(int i=0;i<5;i++){
                var a=p.Root.Add(new Node {Capacity=5});var b=p.Output.Add(new Node {Capacity=5});
                for(int j=0;j<5;j++){var group=a.Add(new Node());b.Add(new Node());for(int k=0;k<20;k++)leaves.Add(group.Add(new Node()));}
            }
            p.Output.Add(new Node {Capacity=1}).Add(new Node());
            batch=new VialPackingSession(p,p.Read(3),p.Read(5),new HashSet<int>{2006},5,false,true,true,p.Read(7),null,null,2,2);
            for(int run=0;run<100;run++){
                if(run>0&&!batch.RestartBatch(p.Read(3),p.Read(5),new HashSet<int>{2006},5,true,p.Read(7),2,2))throw new Exception("Separate storage index was lost.");
                Collect(batch);if(batch.Outstanding!=5)throw new Exception("Separate storage skipped eligible stock.");
                foreach(var leaf in p.Staging.Items)leaf.Add(new Node {Bag=false,Type=2006});batch.PutBack(CancellationToken.None);
            }
            var counts=new Dictionary<Node,int>();foreach(var opened in p.Opened)if(leaves.Contains(opened)){int n;counts.TryGetValue(opened,out n);counts[opened]=n+1;}
            bool once=counts.Count==500;foreach(int count in counts.Values)once&=count==1;
            Check(once&&p.Moves==1000,"500 backpacks across 100 batches are inspected once each and moved exactly once in each direction");
            int allOpens=p.Opens;batch.RestartBatch(p.Read(3),p.Read(5),new HashSet<int>{2006},5,true,p.Read(7),2,2);Collect(batch);
            Check(batch.Outstanding==0&&p.Opens==allOpens,"exhausted pull stock finishes without revisiting the 500 processed backpacks");
            Console.WriteLine("BENCHMARK separate storage: 500 backpacks / 100 batches of five; opens="+allOpens+"; payload inspections=500; exhausted-stock additional opens="+(p.Opens-allOpens)+". Fixture counts, not live timings.");
        }
        static void CollectWithToken(VialPackingSession batch,CancellationToken token){while(batch.Next(token)){} }
        static void BatchTests(){
            var selling=new Port {PrependMoves=true};Filled(selling.Root,2);Filled(selling.Root,2);selling.Staging.Add(new Node {Bag=false,Type=2006});selling.Staging.Add(new Node {Bag=false,Type=3031,Count=10});
            var sellBatch=Batch(selling,2,false);Collect(sellBatch);
            selling.Staging.Items.RemoveAll(x=>!x.Bag&&x.Type==2006);foreach(var bp in selling.Staging.Items)if(bp.Bag)bp.Items.Clear();
            selling.Staging.Items.Insert(0,new Node {Bag=false,Type=3035,Count=10,Parent=selling.Staging});
            sellBatch.PutBack(CancellationToken.None);
            Check(sellBatch.Outstanding==0&&selling.Root.Items.Count==2&&selling.Staging.Items.Count==2,"selling loose vials and receiving coins may shift backpack slots without breaking Put back");
            var switching=new Port {PrependMoves=true,RefreshRoots=true};switching.Root.Add(new Node());switching.Root.Add(new Node());switching.Root.Add(new Node());
            var emptyMode=Batch(switching,2,true);Collect(emptyMode);
            foreach(var backpack in switching.Staging.Items)backpack.Add(new Node {Bag=false,Type=2006});
            emptyMode.PutBack(CancellationToken.None);
            var filledMode=Batch(switching,2,false);Collect(filledMode);
            Check(filledMode.Outstanding==2,"switching from an empty batch to filled mode finds the returned vial backpacks with the same two bags");
            filledMode.PutBack(CancellationToken.None);
            Check(switching.Root.Items.Count==3&&switching.Staging.Items.Count==0,"mode switching preserves return receipts and completes the second batch normally");
            var front=new Port {PrependMoves=true,RefreshRoots=true,RefreshItemsOnMove=true};
            var first=front.Root.Add(new Node());var left=front.Root.Add(new Node());var right=front.Root.Add(new Node());
            var targets=new List<Node>{first,left.Add(new Node()),left.Add(new Node()),right.Add(new Node()),right.Add(new Node())};
            var originalParents=new Dictionary<Node,Node>();foreach(var t in targets)originalParents[t]=t.Parent;
            var existing=front.Staging.Add(new Node());front.Staging.Add(new Node {Bag=false,Type=3031,Count=30});
            var frontBatch=Batch(front,5,true);Collect(frontBatch);
            Check(frontBatch.Outstanding==5&&front.Staging.Items.Count==7,"front insertion with refreshed item addresses pulls the entire batch beyond the first backpack");
            foreach(var t in targets)t.Add(new Node {Bag=false,Type=2006});frontBatch.PutBack(CancellationToken.None);
            bool original=true;foreach(var t in targets)original&=t.Parent==originalParents[t];
            Check(original&&frontBatch.Outstanding==0&&front.Staging.Items.Count==2&&existing.Parent==front.Staging,"front insertion on Put back restores every original parent without returning existing main backpacks");
            front=new Port {PrependMoves=true,RefreshItemsOnMove=true};left=front.Root.Add(new Node());Filled(left,2);Filled(left,2);Filled(left,2);
            frontBatch=Batch(front,3,false);Collect(frontBatch);front.FailAfterMove=true;
            Check(Reject(delegate{frontBatch.PutBack(CancellationToken.None);}),"interrupted front-inserting put-back retains its receipt");
            int priorMoves=front.Moves;frontBatch.PutBack(CancellationToken.None);
            Check(front.Moves==priorMoves+2&&frontBatch.Outstanding==0&&left.Items.Count==3,"front-inserting return recovery tracks shifted slots and avoids duplicate drags");
            var p=new Port {RefreshRoots=true};var loose=p.Root.Add(new Node());var a=p.Root.Add(new Node());var b=p.Root.Add(new Node());
            var leaves=new List<Node>{loose,a.Add(new Node()),a.Add(new Node()),b.Add(new Node()),b.Add(new Node())};
            var parents=new Dictionary<Node,Node>();foreach(var leaf in leaves)parents[leaf]=leaf.Parent;
            p.Staging.Add(new Node {Bag=false,Type=777});var batch=Batch(p,4,true);Collect(batch);
            Check(batch.Outstanding==4&&p.Staging.Items.Count==5&&p.Destination==p.Staging,"empty mode pulls a maximum-sized batch and leaves the main backpack open");
            foreach(var leaf in leaves)if(leaf.Parent==p.Staging)leaf.Add(new Node {Bag=false,Type=2006});
            // Opening and returning manually recreates the main view as well.
            p.Staging.Refresh();batch.PutBack(CancellationToken.None);
            bool restored=true;foreach(var leaf in leaves)restored&=leaf.Parent==parents[leaf];
            Check(restored&&batch.Outstanding==0&&p.Staging.Items.Count==1&&p.Source==p.Root,"Put back restores every modified backpack to its original parent across shifted nested paths");
            p=new Port();a=p.Root.Add(new Node());Filled(a,2);Filled(a,3);Filled(a,4);var mixed=Filled(a,2,42);
            batch=Batch(p,2,false);Collect(batch);
            Check(batch.Outstanding==2&&p.Staging.Items.Count==2&&p.Destination==p.Staging&&mixed.Parent==a,"filled mode pulls vial backpacks as a closed batch and skips other items");
            foreach(var leaf in p.Staging.Items)leaf.Items.Clear();batch.PutBack(CancellationToken.None);
            Check(a.Items.Count==4&&p.Staging.Items.Count==0,"filled mode puts the batch back even after the vials have been used");
            p=new Port();a=p.Root.Add(new Node());a.Add(new Node());a.Add(new Node());a.Add(new Node());batch=Batch(p,20,true);Collect(batch);
            Check(batch.Outstanding==3&&a.Parent==p.Root&&p.Root.Items.Count==1,"empty storage holders are never pulled after their children have been removed");
            p.FailAfterMove=true;Check(Reject(delegate{batch.PutBack(CancellationToken.None);}),"interrupted batch return retains all original-parent receipts");
            int moves=p.Moves;batch.PutBack(CancellationToken.None);
            Check(batch.Outstanding==0&&p.Moves==moves+2&&a.Items.Count==3,"batch return reconciles a completed drag without returning another backpack twice");
            p=new Port();a=p.Root.Add(new Node());a.Add(new Node());a.Add(new Node());batch=Batch(p,2,true);p.FailAfterMove=true;
            Check(Reject(delegate{batch.Next(CancellationToken.None);})&&batch.HasPending,"interrupted batch pull retains its pending move");
            batch.PutBack(CancellationToken.None);
            Check(p.Moves==2&&a.Items.Count==2&&p.Staging.Items.Count==0,"Put back reconciles and returns a partially pulled batch");
            p=new Port();p.Root.Add(new Node());p.Root.Add(new Node());p.Staging.Capacity=1;batch=Batch(p,20,true);Collect(batch);
            Check(batch.Outstanding==1&&p.Moves==1,"batch pull stops at main backpack capacity before sending another drag");
            batch.PutBack(CancellationToken.None);Check(p.Root.Items.Count==2,"capacity-limited batch can be put back normally");
            p=new Port();p.Root.Add(new Node());batch=Batch(p,1,true);p.AfterMove=delegate{p.FailNextMainRead=true;};
            Check(Reject(delegate{batch.Next(CancellationToken.None);})&&batch.Outstanding==0&&batch.HasPending,"interrupted post-move reads do not partially commit a batch receipt");
            p.AfterMove=null;batch.PutBack(CancellationToken.None);
            Check(p.Moves==2&&batch.Outstanding==0&&p.Root.Items.Count==1,"receipt recovery commits and returns the moved backpack exactly once");
        }
        static void AdapterNavigationTest() {
            var f=new ContainerInputTests.Fixture {SimulateTransfer=true,PrependTransfers=true,RefreshTransferViews=true};var w=f.Ui.Windows[0];
            ContainerInputTests.Fixture.Items(f.Ui.Windows[1],new ContainerItem {Id=777,Count=1,Instance="existing"});
            w.Container.Name="bag";w.Container.ItemId=2853;w.Container.ItemInstance="old-parent";
            var childItem=new ContainerItem {Id=2854,Count=1,Container=true,Instance="child-item"};
            ContainerInputTests.Fixture.Items(w,childItem);
            f.OnClick=delegate(Point point,string button) {
                if(button=="right") {w.Container.ItemId=2854;w.Container.Name="backpack";w.Container.Instance="new-child-view";w.Container.ItemInstance="new-child-root";ContainerInputTests.Fixture.Items(w);}
                else {w.Container.ItemId=2853;w.Container.Name="bag";w.Container.Instance="new-parent-view";w.Container.ItemInstance="new-parent-root";ContainerInputTests.Fixture.Items(w,childItem);}
            };
            var port=new VialPackingPort(f.Read,f,delegate{return true;},delegate{});
            var parent=port.Read(3);var child=port.Open(parent,parent.Items[0],CancellationToken.None);
            var restored=port.Back(child,parent,CancellationToken.None);
            port.Move(restored,restored.Items[0],port.Read(5),CancellationToken.None);
            Check(restored.ItemInstance=="new-parent-root"&&f.Clicks==2&&f.Downs==1&&f.Ui.Windows[1].Container.Items.Length==2&&f.Ui.Windows[1].Container.Items[0].Id==2854,
                "verified input adapter accepts a recreated parent after back navigation and drags the empty backpack into its destination");
        }
        static void CollectionTests() {
            var p=new Port();var parent=p.Root.Add(new Node());for(int i=0;i<5;i++)Filled(parent);
            var c=Collector(p,2);Collect(c);
            Check(c.Collected==2&&p.Moves==2&&parent.Items.Count==3&&p.Staging.Items.Count==2&&p.Source==p.Root,"collection respects its backpack limit and restores the original storage root");
            p=new Port();parent=p.Root.Add(new Node());Filled(parent);Filled(parent,3);Filled(parent,20,42);parent.Add(new Node());Filled(parent).Items[0].Type=42;
            c=Collector(p,20);Collect(c);
            Check(c.Collected==1&&parent.Parent==p.Root&&parent.Items.Count==4,"full-only collection skips partial, empty, mixed and non-vial bags without moving storage holders");
            c=Collector(p,20,false);Collect(c);
            Check(c.Collected==1&&p.Staging.Items.Count==2,"partial vial backpacks can be explicitly included");
            p=new Port();parent=p.Root.Add(new Node());for(int i=0;i<3;i++)Filled(parent);p.Staging.Capacity=1;
            c=Collector(p,20);Collect(c);
            Check(c.Collected==1&&p.Moves==1&&parent.Items.Count==2&&p.Source==p.Root,"collection stops at inventory capacity without losing the source position");
            p=new Port();parent=p.Root.Add(new Node());Filled(parent);Filled(parent);c=Collector(p,1);p.FailAfterMove=true;
            Check(Reject(delegate{c.Next(CancellationToken.None);})&&c.HasPending&&p.Moves==1,"collection preserves its receipt if move confirmation is interrupted");
            Collect(c);Check(c.Collected==1&&p.Moves==1&&p.Source==p.Root,"collection recovery counts a confirmed move once and does not exceed its limit");
            p=new Port();Filled(p.Root);Filled(p.Root);c=Collector(p,2);p.FailBeforeMove=true;
            Check(Reject(delegate{c.Next(CancellationToken.None);})&&Reject(delegate{c.Next(CancellationToken.None);}),"rejected collection move is reconciled before another drag");
            Collect(c);Check(c.Collected==2&&p.Moves==2,"a rejected collection move does not skip a sibling or consume the limit");
            p=new Port();parent=p.Root.Add(new Node());Filled(parent);Filled(parent);c=Collector(p,2);
            using(var cancel=new CancellationTokenSource()) {
                p.AfterMove=cancel.Cancel;bool stopped=false;
                try{while(c.Next(cancel.Token)){} }catch(OperationCanceledException){stopped=true;}
                Check(stopped&&c.Collected==1&&p.Moves==1,"Stop interrupts collection between verified backpacks");
            }
            p.AfterMove=null;Collect(c);Check(c.Collected==2&&p.Moves==2&&p.Source==p.Root,"collection resumes without repeating an already collected backpack");
            p=new Port();parent=p.Root.Add(new Node());Filled(parent);c=Collector(p,1);c.Next(CancellationToken.None);p.FailAfterBack=true;
            Check(Reject(delegate{c.Next(CancellationToken.None);})&&p.Source==p.Root,"unwinding preserves state if a parent response is interrupted");
            int previousBacks=p.Backs;Collect(c);
            Check(c.Finished&&p.Backs==previousBacks&&p.Moves==1,"root recovery recognizes completed navigation without another back click");
            p=new Port();Filled(p.Root);c=Collector(p,2);p.Destination=new Node();
            Check(Reject(delegate{c.Next(CancellationToken.None);})&&p.Moves==0,"replacing the inventory destination blocks collection before a drag");
            Check(Reject(delegate{Collector(new Port(),0);}),"collection requires a positive backpack limit");
        }
        public static void Smoke(string root) {
            using(var form=new VialPackingForm(new GameChoice {Pid=int.MaxValue},delegate{})) {
                form.Show();Application.DoEvents();
                int bags=0;foreach(Control layout in form.Controls)foreach(Control control in layout.Controls)if(control is ComboBox)bags++;
                Check(bags==0&&form.TestHelperOverlay,"helper automatically shows its persistent overlay without backpack assignments");
                form.TestHotkeysOnly();Check(true,"hotkey-only settings keep the overlay visible when minimized");
                using(var bitmap=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size));bitmap.Save(Path.Combine(root,"ui-smoke.vial-packing.png"));}
                var testPort=new Port();testPort.Root.Add(new Node());var outstanding=Batch(testPort,1,true);Collect(outstanding);
                form.TestReopenWithBatch(testPort,outstanding);
                Check(outstanding.Outstanding==1,"the setup reopen button restores the overlay while preserving an outstanding batch");
                outstanding.PutBack(CancellationToken.None);form.TestRefreshCache(testPort,outstanding);
                Check(true,"Detect open bags preserves the completed cache while explicit Rescan clears it");
                testPort=new Port();testPort.Root.Add(new Node());var separate=SplitBatch(testPort,1,true);Collect(separate);separate.PutBack(CancellationToken.None);
                form.TestSwapStorage(testPort,separate);
                Check(true,"swapping storage roles updates both assignments, the mode and holder layout");
                form.Close();
            }
            using(var overlay=new VialPackingOverlay()) {
                overlay.Show();Application.DoEvents();overlay.TestButtons();overlay.Present(false,true,true,"Batch ready. Put back after your actions.");
                using(var bitmap=new Bitmap(overlay.Width,overlay.Height)){overlay.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size));bitmap.Save(Path.Combine(root,"ui-smoke.vial-packing-overlay.png"));}
                overlay.Close();
                Check(!overlay.IsDisposed&&!overlay.Visible,"closing the overlay hides it without losing its button callbacks or state");
                overlay.Show();Application.DoEvents();
                Check(overlay.Visible,"the same overlay can be reopened after closing it");
                overlay.Close();
            }
            Check(true,"setup form and in-game button states render without game input");
        }
        public static void Run() {
            SeparateStorageTests();
            SpeedTests();
            var bindings=new ContainerUiSnapshot();
            var reopened=new ContainerUiWindow {IdentityMatched=true,Container=new ContainerSnapshot {Id=3,ItemId=2853,Name="bag",ItemInstance="new-root"}};bindings.Windows.Add(reopened);
            var saved=new BagBinding {WindowId=2,ItemId=2853,Name="bag",ItemInstance="old-root"};
            Check(VialPackingBindings.Resolve(bindings,saved)==reopened,"an idle storage bag reopened from window 2 to 3 reconnects before either mode runs");
            bindings.Windows.Add(new ContainerUiWindow {IdentityMatched=true,Container=new ContainerSnapshot {Id=5,ItemId=2853,Name="bag",ItemInstance="another-root"}});
            Check(Reject(delegate{VialPackingBindings.Resolve(bindings,saved);}),"ambiguous reopened storage bags require explicit reselection");
            reopened.Container.ItemInstance="old-root";
            Check(VialPackingBindings.Resolve(bindings,saved)==reopened,"surviving bag identity selects the correct reopened window despite another matching bag");
            reopened.IdentityMatched=false;
            Check(Reject(delegate{VialPackingBindings.Resolve(bindings,saved);}),"a hidden assigned storage bag is reported instead of silently choosing another");
            BatchTests();
            AdapterNavigationTest();
            CollectionTests();
            var refreshed=new Port {RefreshRoots=true};var nested=refreshed.Root.Add(new Node());nested.Add(new Node());nested.Add(new Node());
            var refreshedSession=Session(refreshed);int refreshedCount=0;
            while(refreshedSession.Next(CancellationToken.None)){refreshed.Fill();refreshedSession.Return(CancellationToken.None);refreshedCount++;}
            Check(refreshedCount==2&&nested.Items.Count==2&&refreshed.Staging.Items.Count==0&&refreshedSession.Destination.ItemInstance==refreshed.Staging.Key&&refreshedSession.StorageRoot.ItemInstance==refreshed.Root.Key,
                "recreated source and main roots are rebound after verified navigation and both empty backpacks transfer successfully");
            refreshed=new Port {RefreshRoots=true,FailAfterSourceOpen=true};refreshed.Root.Add(new Node());refreshedSession=Session(refreshed);
            Check(Reject(delegate{refreshedSession.Next(CancellationToken.None);}),"interrupted source opening preserves the clicked child context");
            Check(refreshedSession.Next(CancellationToken.None)&&refreshed.Opens==2,"source opening recovery continues the opened child without a repeated source click");
            refreshed.Fill();refreshed.FailAfterBack=true;
            Check(Reject(delegate{refreshedSession.Return(CancellationToken.None);}),"interrupted main-parent navigation preserves the destination context");
            int beforeBacks=refreshed.Backs;refreshedSession.Return(CancellationToken.None);
            Check(refreshed.Backs==beforeBacks&&!refreshedSession.HasPending&&refreshed.Moves==2,"return resumes after a refreshed main-parent response without another back click");
            refreshed=new Port {RefreshRoots=true,FailAfterBack=true};refreshed.Root.Add(new Node());refreshedSession=Session(refreshed);
            Check(Reject(delegate{refreshedSession.Next(CancellationToken.None);}),"interrupted source-parent response preserves the navigation context");
            beforeBacks=refreshed.Backs;
            Check(refreshedSession.Next(CancellationToken.None)&&refreshed.Backs==beforeBacks&&refreshed.Moves==1,"source-parent recovery verifies the refreshed layout and transfers the empty backpack once");
            var shared=new Port();shared.Root.Add(new Node());shared.Root.Add(new Node());var packing=Session(shared);
            packing.Next(CancellationToken.None);for(int i=0;i<20;i++)shared.Fill();packing.Return(CancellationToken.None);packing.RestoreRoot(CancellationToken.None);
            var collection=Collector(shared,1);Collect(collection);
            Check(collection.Collected==1&&shared.Staging.Items.Count==1,"the same main backpack receives collected stock after being used for filling");
            packing=Session(shared);packing.Next(CancellationToken.None);shared.Fill();packing.Return(CancellationToken.None);
            Check(shared.Staging.Items.Count==1&&shared.Root.Items.Count==1,"packing resumes with the same two bags while previously collected stock remains in the main backpack");
            var p=new Port();var parents=new List<Node>();var leaves=new List<Node>();
            for(int i=0;i<20;i++){var parent=p.Root.Add(new Node());parents.Add(parent);for(int j=0;j<20;j++)leaves.Add(parent.Add(new Node()));}
            var s=Session(p);int filled=0;
            while(s.Next(CancellationToken.None)) {
                if(p.Destination.Items.Count!=0||!leaves.Contains(p.Destination))throw new Exception("Only a deepest empty backpack may be opened for manual filling.");
                p.Fill();s.Return(CancellationToken.None);filled++;
                if(filled>400)throw new Exception("revisited completed leaves");
            }
            Check(filled==400&&p.Moves==800&&p.Staging.Items.Count==0&&p.Source==p.Root,"20 by 20 nested backpacks are filled and restored to the original tree");
            bool restored=true;for(int i=0;i<parents.Count;i++)for(int j=0;j<20;j++)restored&=leaves[i*20+j].Parent==parents[i];
            Check(restored&&p.Opens==820&&p.Backs==820,"original parents are preserved with linear traversal and no repeated tree scan");
            p=new Port();p.Root.Add(new Node());s=Session(p);p.FailAfterStagedOpen=true;
            Check(Reject(delegate{s.Next(CancellationToken.None);})&&s.HasPending,"staged opening interruption preserves its exact item identity");
            p.Fill();s.Return(CancellationToken.None);
            Check(!s.HasPending&&p.Moves==2,"staged opening recovery recognizes the open bag without a duplicate click");
            p=new Port();p.Root.Add(new Node());s=Session(p);
            Check(s.Next(CancellationToken.None)&&Reject(delegate{s.Next(CancellationToken.None);}),"only one backpack can be staged at a time");
            Check(Reject(delegate{s.Return(CancellationToken.None);})&&s.HasPending&&p.Moves==1,"empty backpack stays staged until the user fills it");
            p.Fill();s.Return(CancellationToken.None);Check(!s.HasPending&&p.Root.Items.Count==1,"partly filled backpack can be returned with one click");
            p=new Port();p.Root.Add(new Node());p.Staging.Capacity=1;p.Staging.Add(new Node {Bag=false});s=Session(p);
            Check(Reject(delegate{s.Next(CancellationToken.None);})&&p.Opens==0&&p.Moves==0,"full filling bag is rejected before navigation or dragging");
            p=new Port();p.Root.Add(new Node());s=Session(p);p.FailAfterMove=true;
            Check(Reject(delegate{s.Next(CancellationToken.None);})&&s.HasPending&&p.Moves==1,"lost outward acknowledgement preserves the return receipt");
            Check(Reject(delegate{s.Return(CancellationToken.None);})&&p.Moves==1,"outward recovery opens the staged bag without repeating the drag");
            p.Fill();p.FailAfterMove=true;
            Check(Reject(delegate{s.Return(CancellationToken.None);})&&s.HasPending&&p.Moves==2,"lost return acknowledgement preserves recovery state");
            s.Return(CancellationToken.None);Check(!s.HasPending&&p.Moves==2,"return recovery verifies completion without a duplicate drag");
            p=new Port();p.Root.Add(new Node());p.Root.Add(new Node());s=Session(p);p.FailBeforeMove=true;
            Check(Reject(delegate{s.Next(CancellationToken.None);})&&s.HasPending,"rejected outward move preserves the scan position");
            s.Return(CancellationToken.None);int recovered=0;
            while(s.Next(CancellationToken.None)){p.Fill();s.Return(CancellationToken.None);recovered++;}
            Check(recovered==2,"rejected outward move does not skip the next sibling");
            p=new Port();p.Root.Add(new Node());s=Session(p);
            using(var cancel=new CancellationTokenSource()){cancel.Cancel();bool stopped=false;try{s.Next(cancel.Token);}catch(OperationCanceledException){stopped=true;}Check(stopped&&p.Moves==0&&p.Opens==0,"Stop prevents all packing inputs");}
            p=new Port();p.Root.Add(new Node());s=Session(p);s.Next(CancellationToken.None);p.Fill();p.Source.Add(new Node {Bag=false});
            Check(Reject(delegate{s.Return(CancellationToken.None);})&&p.Moves==1,"changed original parent blocks returning to the wrong layout");
        }
    }
}
