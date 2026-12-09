using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Threading;

namespace LuaActions {
    internal interface IVialPackingPort {
        ContainerSnapshot Read(int window);
        ContainerSnapshot Open(ContainerSnapshot parent,ContainerItem child,CancellationToken token);
        ContainerSnapshot Back(ContainerSnapshot child,ContainerSnapshot parent,CancellationToken token);
        void Move(ContainerSnapshot source,ContainerItem item,ContainerSnapshot destination,CancellationToken token);
    }
    internal sealed class VialPackingSession {
        sealed class Frame {public ContainerSnapshot Bag;public int Next,Remaining,Slot,Kind;public ContainerItem Opening;public bool Returning,HadChildren,Returned,InStorage=true;public Frame Parent;}
        sealed class BatchItem {public Frame Parent,Entry;public int MainSlot,Type,Count;}
        readonly List<Frame> frames=new List<Frame>();
        readonly List<BatchItem> batchItems=new List<BatchItem>();
        readonly List<Frame> returnPath=new List<Frame>();
        readonly bool batchMode;
        readonly VialPackingStorage processed;
        readonly int sourceHolderLevels;
        bool emptyBatch;
        bool revisitReturned;
        bool batchReturning;
        Frame returningParent;
        ContainerSnapshot returnSource,returnDestination;
        ContainerItem returnItem;
        ContainerSnapshot mainExpected;
        public int Outstanding {get{return batchItems.Count;}}
        public int EmptyBatchSlots {get{
            if(!emptyBatch)throw new InvalidOperationException("Buying requires an empty backpack batch.");
            int slots=0;foreach(var item in batchItems)slots+=item.Entry.Bag.Capacity;return slots;
        }}
        public ContainerSnapshot MainSnapshot {get{return mainExpected;}}
        public bool SeparateStorage {get{return processed!=null;}}
        public ContainerSnapshot ProcessedRoot {get{return processed==null?null:processed.Root;}}
        public int ProcessedHolders {get{return processed==null?0:processed.IndexedHolders;}}
        public string CompletionReason {get;private set;}
        sealed class Receipt {
            public ContainerSnapshot Parent,Destination,Empty,Fill,ReturnSource,BackExpected;public Frame Entry;
            public ContainerItem Item;public int StagedSlot;public bool Moved,Returned,OpeningFill,Cached;public string StagedChildInstance;
        }
        readonly IVialPackingPort port;
        readonly List<Frame> stack=new List<Frame>();
        BagBinding destination;
        public BagBinding Destination {get{return destination;}}
        public ContainerSnapshot StorageRoot {get{return stack[0].Bag;}}
        HashSet<int> vialIds;
        int collectionLimit;
        readonly bool fullOnly;
        public int Collected {get;private set;}
        public bool Collecting {get{return vialIds!=null;}}
        Receipt pending;
        int visited;
        public int Inspected {get{return visited;}}
        public int IndexedBags {get{return frames.Count;}}
        public int SkippedBranches {get;private set;}
        public int CachedPulls {get;private set;}
        public Action Progress;
        public bool HasPending {get{return pending!=null||batchReturning;}}
        public bool Finished {get;private set;}
        public VialPackingSession(IVialPackingPort port,ContainerSnapshot source,ContainerSnapshot destination,HashSet<int> vialIds=null,int collectionLimit=0,bool fullOnly=true,bool batchMode=false,bool emptyBatch=false,ContainerSnapshot processedStorage=null,HashSet<string> sourceHolders=null,HashSet<string> processedHolders=null,int processedHolderLevels=-1,int sourceHolderLevels=-1) {
            if(source.Id==destination.Id || source.ItemInstance==destination.ItemInstance)throw new InvalidOperationException("Choose two different bags.");
            if((vialIds!=null||batchMode)&&((vialIds==null||vialIds.Count==0)&&!emptyBatch||collectionLimit<1))throw new InvalidOperationException("Choose a positive limit and recognize the vial type for filled mode.");
            Complete(source);Complete(destination);
            this.port=port;this.destination=BagBinding.From(destination);
            if(sourceHolderLevels < -1||sourceHolderLevels>127)throw new InvalidOperationException("Pull storage holder levels must be between 0 and 127.");this.sourceHolderLevels=sourceHolderLevels;
            this.batchMode=batchMode;this.emptyBatch=emptyBatch;mainExpected=destination;
            this.vialIds=vialIds==null?(batchMode?new HashSet<int>():null):new HashSet<int>(vialIds);this.collectionLimit=collectionLimit;this.fullOnly=fullOnly;
            var root=new Frame {Bag=source,Remaining=source.Items.Length,HadChildren=Array.Exists(source.Items,i=>i.Container)};stack.Add(root);frames.Add(root);
            if(processedStorage!=null){
                if(!batchMode||processedStorage.Id==source.Id||processedStorage.Id==destination.Id||processedStorage.ItemInstance==source.ItemInstance||processedStorage.ItemInstance==destination.ItemInstance)throw new InvalidOperationException("Choose three different bags for pull storage, main and processed storage.");
                processed=new VialPackingStorage(port,processedStorage,processedHolders,processedHolderLevels);
            }
            if(sourceHolders!=null)foreach(string path in sourceHolders){
                var parent=root;if(path.Length==0){root.HadChildren=true;continue;}
                foreach(string part in path.Split('/')){
                    int slot;if(!Int32.TryParse(part,out slot)||slot<0)throw new InvalidOperationException("Invalid storage holder path.");
                    var child=KnownChild(parent,slot);
                    if(child==null){child=new Frame {Parent=parent,Slot=slot,HadChildren=true,Kind=4};frames.Add(child);}
                    parent=child;
                }
            }
        }
        internal static void Complete(ContainerSnapshot bag) {
            if(bag.FirstIndex!=0 || bag.TotalSize!=bag.Items.Length || bag.Capacity<=0)throw new InvalidOperationException("Show the complete first page of each bag.");
        }
        public bool CanReuseStorage(ContainerSnapshot source){
            return batchMode&&Finished&&!HasPending&&Outstanding==0&&Root(BagBinding.From(StorageRoot),source)&&Layout(StorageRoot,source);
        }
        public bool CanReuseProcessed(ContainerSnapshot storage){return processed==null?storage==null:storage!=null&&processed.Matches(storage);}
        public HashSet<string> ProcessedHolderPaths(){return processed==null?null:processed.HolderPaths();}
        public HashSet<string> SourceHolderPaths(){
            var result=new HashSet<string>();foreach(var frame in frames)if(frame.InStorage&&frame.HadChildren){
                var slots=new List<string>();for(var f=frame;f.Parent!=null;f=f.Parent)slots.Insert(0,f.Slot.ToString());result.Add(String.Join("/",slots.ToArray()));
            }return result;
        }
        public bool RestartBatch(ContainerSnapshot source,ContainerSnapshot main,HashSet<int> ids,int limit,bool empty,ContainerSnapshot processedStorage=null,int processedHolderLevels=-1,int pullHolderLevels=-1){
            if(!CanReuseStorage(source)||!CanReuseProcessed(processedStorage)||sourceHolderLevels!=pullHolderLevels||processed!=null&&processed.HolderLevels!=processedHolderLevels)return false;
            Complete(source);Complete(main);
            if(limit<1||!empty&&(ids==null||ids.Count==0))throw new InvalidOperationException("Select a maximum and recognize vials before Filled mode.");
            if(source.Id==main.Id||source.ItemInstance==main.ItemInstance)throw new InvalidOperationException("Select two different bags.");
            // Same-mode pulls prefer untouched stock to the just-returned bags.
            // A mode change should consider those changed bags immediately.
            revisitReturned=emptyBatch!=empty||!empty&&!vialIds.SetEquals(ids??new HashSet<int>());
            emptyBatch=empty;vialIds=ids==null?new HashSet<int>():new HashSet<int>(ids);collectionLimit=limit;
            foreach(var f in frames)if(f.Kind!=0)Classify(f);
            var root=stack[0];root.Bag=source;root.Next=0;root.Remaining=source.Items.Length;
            stack.Clear();stack.Add(root);returnPath.Clear();mainExpected=main;destination=BagBinding.From(main);
            Collected=visited=SkippedBranches=CachedPulls=0;CompletionReason=null;Finished=false;return true;
        }
        void Classify(Frame f){
            if(sourceHolderLevels>=0&&Depth(f)>sourceHolderLevels&&f.HadChildren){f.Kind=3;return;}
            if(f.HadChildren){f.Kind=4;return;}
            if(f.Bag.Items.Length==0){f.Kind=1;return;}
            f.Kind=VialBackpack(f.Bag)?2:3;
        }
        Frame KnownChild(Frame parent,int slot){return frames.Find(f=>f.InStorage&&f.Parent==parent&&f.Slot==slot);}
        static int Depth(Frame f){int n=0;while(f.Parent!=null){n++;f=f.Parent;}return n;}
        bool MayMatch(Frame f,bool includeReturned){
            if(f==null)return true;
            if(f.Kind==0)return includeReturned||!f.Returned;
            if(f.Kind==1)return emptyBatch;if(f.Kind==2)return !emptyBatch;if(f.Kind==3)return false;
            if(f.Bag==null)return true;
            foreach(var item in f.Bag.Items)if(item.Container&&MayMatch(KnownChild(f,item.Slot),includeReturned))return true;
            return false;
        }
        internal static bool Layout(ContainerSnapshot a,ContainerSnapshot b,int omit=-1) {
            if(a.ItemId!=b.ItemId || a.Name!=b.Name || b.Items.Length!=a.Items.Length-(omit>=0?1:0))return false;
            for(int i=0,j=0;i<a.Items.Length;i++){if(i==omit)continue;var x=a.Items[i];var y=b.Items[j++];if(x.Id!=y.Id||x.Count!=y.Count||x.Container!=y.Container)return false;}
            return true;
        }
        internal static int Insertion(ContainerSnapshot before,ContainerSnapshot after,ContainerItem moved) {
            if(after.Items.Length!=before.Items.Length+1)return -1;
            int first=-1;
            for(int i=0;i<after.Items.Length;i++) {
                var item=after.Items[i];
                if(item.Id!=moved.Id||item.Count!=moved.Count||item.Container!=moved.Container||!Layout(after,before,i))continue;
                if(!String.IsNullOrEmpty(moved.Instance)&&item.Instance==moved.Instance)return i;
                if(first<0)first=i;
            }
            // This client inserts at the front. Exact item identity also
            // recognizes other positions when it survives the transfer.
            return first;
        }
        static void Same(ContainerSnapshot expected,ContainerSnapshot actual) {
            Complete(actual);
            if(!Root(BagBinding.From(expected),actual)||!Layout(expected,actual))throw new InvalidOperationException("A packing bag changed. Restore the original windows before continuing.");
        }
        internal static bool Root(BagBinding expected,ContainerSnapshot actual) {
            return actual.Id==expected.WindowId&&actual.ItemId==expected.ItemId&&actual.Name==expected.Name&&
                !String.IsNullOrEmpty(expected.ItemInstance)&&actual.ItemInstance==expected.ItemInstance;
        }
        public bool Next(CancellationToken token) {
            token.ThrowIfCancellationRequested();
            if(pending!=null){if(Collecting)return RecoverCollection();throw new InvalidOperationException("Return the current backpack first.");}
            if(Finished)return false;
            if(processed!=null){
                processed.Index(token,Progress);
                if(processed.Available==0){Finished=true;throw new InvalidOperationException("No free processed-storage slots at the selected holder level. Choose another bag, add holders or adjust Processed holder levels, then Rescan.");}
            }
            if(Collecting&&Collected>=Math.Min(collectionLimit,processed==null?collectionLimit:processed.Available)){
                CompletionReason=processed!=null&&processed.Available<collectionLimit?"Processed storage has room for only "+processed.Available+" backpacks.":"Maximum reached.";
                RestoreRoot(token);Finished=true;return false;
            }
            var dest=port.Read(destination.WindowId);Complete(dest);
            if(!Root(destination,dest))throw new InvalidOperationException("The destination bag changed.");
            if(dest.Items.Length>=dest.Capacity){if(Collecting){CompletionReason="Main backpack is full.";RestoreRoot(token);Finished=true;return false;}throw new InvalidOperationException("The filling bag has no free slot.");}
            while(stack.Count>0) {
                token.ThrowIfCancellationRequested();
                var frame=stack[stack.Count-1];var observed=port.Read(frame.Bag.Id);
                if(ResolveOpening(frame,observed))continue;
                var returned=frame.Returning&&stack.Count>1&&!Root(BagBinding.From(frame.Bag),observed)&&Layout(stack[stack.Count-2].Bag,observed)?observed:null;
                var bag=returned==null?observed:frame.Bag;Same(frame.Bag,bag);frame.Bag=bag;
                if(frame.Remaining==0) {
                    if(batchMode)Classify(frame);
                    if(stack.Count==1){
                        if(batchMode&&processed==null&&!revisitReturned&&MayMatch(frame,true)){
                            revisitReturned=true;frame.Next=0;frame.Remaining=bag.Items.Length;continue;
                        }
                        CompletionReason="Pull storage has no more matching backpacks.";Finished=true;return false;
                    }
                    var parent=stack[stack.Count-2];
                    frame.Returning=true;
                    var restored=returned??port.Back(bag,parent.Bag,token);frame.Returning=false;
                    stack.RemoveAt(stack.Count-1);parent.Bag=restored;
                    if(Collecting?(emptyBatch?!frame.HadChildren&&bag.Items.Length==0:(!batchMode||!frame.HadChildren)&&VialBackpack(bag)):bag.Items.Length==0) {
                        var item=restored.Items[frame.Slot];
                        pending=new Receipt {Parent=restored,Destination=dest,Empty=bag,Item=item,Entry=frame};
                        // Removing the child shifts its following siblings left.
                        parent.Next--;
                        port.Move(restored,item,dest,token);pending.Moved=true;
                        if(Collecting){CompleteOutward(parent);return true;}
                        OpenFilling(token);return true;
                    }
                    continue;
                }
                while(frame.Remaining>0&&!bag.Items[frame.Next].Container){frame.Next++;frame.Remaining--;}
                if(frame.Remaining==0)continue;
                var selected=bag.Items[frame.Next];
                if(sourceHolderLevels>=0&&Depth(frame)>sourceHolderLevels){frame.Next++;frame.Remaining--;continue;}
                var known=batchMode?KnownChild(frame,selected.Slot):null;
                if(batchMode&&!MayMatch(known,revisitReturned)){frame.Next++;frame.Remaining--;SkippedBranches++;if(Progress!=null)Progress();continue;}
                if(batchMode&&known!=null&&known.Kind==(emptyBatch?1:2)){
                    // This leaf stayed in storage since its verified inspection.
                    // The current parent/slot and drag still receive live checks.
                    pending=new Receipt {Parent=bag,Destination=dest,Empty=known.Bag,Item=selected,Entry=known,Cached=true};
                    frame.Remaining--;
                    port.Move(bag,selected,dest,token);pending.Moved=true;
                    CompleteOutward(frame);return true;
                }
                if(stack.Count>=128 || ++visited>8192)throw new InvalidOperationException("Packing scan limit reached: 128 levels / 8192 bags.");
                frame.Opening=selected;
                var child=port.Open(bag,selected,token);frame.Opening=null;AddChild(frame,selected,child);
            }
            return false;
        }
        bool ResolveOpening(Frame frame,ContainerSnapshot current) {
            if(frame.Opening==null)return false;
            var selected=frame.Opening;
            if(!Root(BagBinding.From(frame.Bag),current)&&current.ItemId==selected.Id) {
                frame.Opening=null;AddChild(frame,selected,current);return true;
            }
            Same(frame.Bag,current);frame.Opening=null;return false;
        }
        void AddChild(Frame frame,ContainerItem selected,ContainerSnapshot child) {
            Complete(child);
            if(child.ItemInstance==destination.ItemInstance)throw new InvalidOperationException("The main backpack must be outside the storage tree.");
            frame.Next++;frame.Remaining--;
            var entry=batchMode?KnownChild(frame,selected.Slot):null;
            if(entry==null){entry=new Frame {Slot=selected.Slot,Parent=frame};frames.Add(entry);}
            entry.Bag=child;entry.Next=0;entry.Remaining=child.Items.Length;entry.HadChildren|=Array.Exists(child.Items,i=>i.Container);entry.Opening=null;entry.Returning=entry.Returned=false;
            if(sourceHolderLevels>=0&&Depth(entry)<=sourceHolderLevels)entry.HadChildren=true;
            if(batchMode)Classify(entry);
            stack.Add(entry);if(Progress!=null)Progress();
        }
        bool VialBackpack(ContainerSnapshot bag) {
            if(bag.Items.Length==0||fullOnly&&bag.Items.Length!=bag.Capacity)return false;
            foreach(var item in bag.Items)if(item.Container||!vialIds.Contains(item.Id))return false;
            return true;
        }
        bool RecoverCollection() {
            var source=port.Read(pending.Parent.Id);var dest=port.Read(destination.WindowId);
            if(!Root(BagBinding.From(pending.Parent),source)||!Root(destination,dest))throw new InvalidOperationException("Collection roots changed; no repeated move sent.");
            var frame=stack[stack.Count-1];
            if(Layout(pending.Parent,source)&&Layout(pending.Destination,dest)) {
                frame.Bag=source;frame.Remaining++;pending=null;
                throw new InvalidOperationException(batchMode?"Previous pull did not happen. Press Put back again to finish reconciling the batch.":"Previous collection move did not happen. Press Collect to continue.");
            }
            if(!Layout(pending.Parent,source,pending.Item.Slot)||Insertion(pending.Destination,dest,pending.Item)<0)throw new InvalidOperationException("Collection move is ambiguous; no repeated drag sent.");
            CompleteOutward(frame);return true;
        }
        void CompleteOutward(Frame parent) {
            var actualParent=port.Read(pending.Parent.Id);
            var actualMain=batchMode?port.Read(destination.WindowId):null;
            int inserted=batchMode?Insertion(pending.Destination,actualMain,pending.Item):-1;
            if(batchMode&&inserted<0)throw new InvalidOperationException("Transferred backpack position is not confirmed.");
            parent.Bag=actualParent;
            if(batchMode) {
                foreach(var receipt in batchItems)if(receipt.MainSlot>=inserted)receipt.MainSlot++;
                batchItems.Add(new BatchItem {Parent=parent,Entry=pending.Entry,MainSlot=inserted,Type=pending.Item.Id,Count=pending.Item.Count});
                pending.Entry.InStorage=false;
                foreach(var f in frames)if(f.InStorage&&f.Parent==parent&&f.Slot>pending.Item.Slot)f.Slot--;
                mainExpected=actualMain;
                if(pending.Cached)CachedPulls++;
            }
            pending=null;Collected++;if(Progress!=null)Progress();
        }
        public void PutBack(CancellationToken token) {
            if(!batchMode)throw new InvalidOperationException("This session is not a backpack batch.");
            token.ThrowIfCancellationRequested();
            batchReturning=true;
            if(pending!=null)RecoverCollection();
            if(processed!=null){PutProcessed(token);return;}
            if(returnPath.Count==0){RestoreRoot(token);returnPath.Add(stack[0]);}
            ReconcileReturn();
            while(batchItems.Count>0) {
                token.ThrowIfCancellationRequested();var item=batchItems[batchItems.Count-1];
                NavigateReturn(item.Parent,token);
                var main=port.Read(destination.WindowId);Complete(main);
                RefreshMain(main);
                if(item.MainSlot>=main.Items.Length||main.Items[item.MainSlot].Id!=item.Type||!main.Items[item.MainSlot].Container)throw new InvalidOperationException("A pulled backpack changed position in the main bag; no backpack guessed.");
                var parent=port.Read(item.Parent.Bag.Id);Same(item.Parent.Bag,parent);
                returnSource=main;returnDestination=parent;returnItem=main.Items[item.MainSlot];returningParent=item.Parent;
                port.Move(main,returnItem,parent,token);ReconcileReturn();
            }
            NavigateReturn(stack[0],token);returnPath.Clear();Finished=true;batchReturning=false;
        }
        void PutProcessed(CancellationToken token){
            RestoreRoot(token);ReconcileReturn();
            while(batchItems.Count>0){
                token.ThrowIfCancellationRequested();var item=batchItems[batchItems.Count-1];
                var target=processed.Destination(token);var main=port.Read(destination.WindowId);Complete(main);RefreshMain(main);
                if(item.MainSlot>=main.Items.Length||main.Items[item.MainSlot].Id!=item.Type||!main.Items[item.MainSlot].Container)throw new InvalidOperationException("A pulled backpack moved in the main bag; no backpack guessed.");
                returnSource=main;returnDestination=target;returnItem=main.Items[item.MainSlot];
                port.Move(main,returnItem,target,token);ReconcileReturn();
            }
            processed.Restore(token);Finished=true;batchReturning=false;
        }
        void RefreshMain(ContainerSnapshot main){
            if(main.Id!=destination.WindowId||main.ItemId!=mainExpected.ItemId||main.Name!=mainExpected.Name)throw new InvalidOperationException("Return to the configured main backpack before Put back.");
            var oldBags=new List<ContainerItem>();var newBags=new List<ContainerItem>();
            foreach(var x in mainExpected.Items)if(x.Container)oldBags.Add(x);
            foreach(var x in main.Items)if(x.Container)newBags.Add(x);
            if(oldBags.Count!=newBags.Count)throw new InvalidOperationException("Keep the pulled backpacks in the main bag before Put back.");
            for(int i=0;i<oldBags.Count;i++)if(oldBags[i].Id!=newBags[i].Id||oldBags[i].Count!=newBags[i].Count)throw new InvalidOperationException("Keep the backpacks in their original order before Put back.");
            foreach(var receipt in batchItems){int ordinal=oldBags.FindIndex(x=>x.Slot==receipt.MainSlot);if(ordinal<0)throw new InvalidOperationException("Batch backpack position is unknown.");receipt.MainSlot=newBags[ordinal].Slot;}
            destination=BagBinding.From(main);mainExpected=main;
        }
        void ReconcileReturn() {
            if(returnSource==null)return;
            var main=port.Read(returnSource.Id);var parent=port.Read(returnDestination.Id);
            if(!Root(BagBinding.From(returnSource),main)||!Root(BagBinding.From(returnDestination),parent))throw new InvalidOperationException("A return window changed. Restore the main and processed/original storage windows before retrying Put back.");
            int inserted=Insertion(returnDestination,parent,returnItem);
            if(Layout(returnSource,main,returnItem.Slot)&&inserted>=0) {
                var returned=batchItems[batchItems.Count-1].Entry;
                if(processed!=null)processed.Commit(returnDestination,parent,returnItem);else returningParent.Bag=parent;
                mainExpected=main;destination=BagBinding.From(main);batchItems.RemoveAt(batchItems.Count-1);
                foreach(var receipt in batchItems)if(receipt.MainSlot>returnItem.Slot)receipt.MainSlot--;
                if(processed==null){
                    foreach(var f in frames)if(f.InStorage&&f.Parent==returningParent&&f.Slot>=inserted)f.Slot++;
                    returned.Slot=inserted;returned.InStorage=true;returned.Kind=0;returned.Returned=true;
                }
                returnSource=returnDestination=null;returnItem=null;returningParent=null;if(Progress!=null)Progress();return;
            }
            if(Layout(returnSource,main)&&Layout(returnDestination,parent)) {
                returnSource=returnDestination=null;returnItem=null;returningParent=null;return;
            }
            throw new InvalidOperationException("Put-back result is ambiguous; no repeated drag sent.");
        }
        void NavigateReturn(Frame target,CancellationToken token) {
            var wanted=new List<Frame>();for(var f=target;f!=null;f=f.Parent)wanted.Insert(0,f);
            // Reconcile a completed parent click after a lost response.
            while(returnPath.Count>1) {
                var last=returnPath[returnPath.Count-1];var current=port.Read(last.Bag.Id);
                if(last.Returning&&!Root(BagBinding.From(last.Bag),current)&&Layout(last.Parent.Bag,current)){last.Parent.Bag=current;last.Returning=false;returnPath.RemoveAt(returnPath.Count-1);}
                else break;
            }
            var tip=returnPath[returnPath.Count-1];var observed=port.Read(tip.Bag.Id);
            if(tip.Opening!=null) {
                Frame child=wanted.Find(f=>f.Parent==tip&&f.Slot==tip.Opening.Slot);
                if(child!=null&&!Root(BagBinding.From(tip.Bag),observed)&&Layout(child.Bag,observed)){child.Bag=observed;returnPath.Add(child);}
                else Same(tip.Bag,observed);
                tip.Opening=null;
            }
            int common=0;while(common<wanted.Count&&common<returnPath.Count&&wanted[common]==returnPath[common])common++;
            while(returnPath.Count>common) {
                var last=returnPath[returnPath.Count-1];var current=port.Read(last.Bag.Id);Same(last.Bag,current);last.Returning=true;
                last.Parent.Bag=port.Back(current,last.Parent.Bag,token);last.Returning=false;returnPath.RemoveAt(returnPath.Count-1);
            }
            for(int i=common;i<wanted.Count;i++) {
                var parent=wanted[i-1];var child=wanted[i];var current=port.Read(parent.Bag.Id);Same(parent.Bag,current);
                if(child.Slot>=current.Items.Length||current.Items[child.Slot].Id!=child.Bag.ItemId||!current.Items[child.Slot].Container)throw new InvalidOperationException("Original storage path changed; no parent guessed.");
                parent.Opening=current.Items[child.Slot];var opened=port.Open(current,parent.Opening,token);
                if(!Layout(child.Bag,opened))throw new InvalidOperationException("Original storage parent contents changed.");
                parent.Opening=null;child.Bag=opened;returnPath.Add(child);
            }
        }
        public ContainerSnapshot RestoreRoot(CancellationToken token) {
            if(pending!=null)throw new InvalidOperationException("Resolve the current backpack move first.");
            var top=stack[stack.Count-1];ResolveOpening(top,port.Read(top.Bag.Id));
            while(stack.Count>1) {
                var child=stack[stack.Count-1];var parent=stack[stack.Count-2];
                var current=port.Read(child.Bag.Id);
                if((child.Returning&&!Root(BagBinding.From(child.Bag),current)||Root(BagBinding.From(parent.Bag),current))&&Layout(parent.Bag,current))parent.Bag=current;
                else {
                    Same(child.Bag,current);
                    child.Returning=true;
                    parent.Bag=port.Back(current,parent.Bag,token);
                }
                stack.RemoveAt(stack.Count-1);
            }
            var root=stack[0];var actual=port.Read(root.Bag.Id);Same(root.Bag,actual);root.Bag=actual;root.Next=0;root.Remaining=root.Bag.Items.Length;Finished=false;
            return root.Bag;
        }
        void OpenFilling(CancellationToken token) {
            var staged=port.Read(destination.WindowId);
            if(staged.Items.Length!=pending.Destination.Items.Length+1)throw new InvalidOperationException("Staged backpack not confirmed. Keep the bags open and use Return.");
            int inserted=Insertion(pending.Destination,staged,pending.Item);
            if(inserted<0)throw new InvalidOperationException("Staged backpack identity changed.");
            var item=staged.Items[inserted];pending.StagedSlot=inserted;
            pending.StagedChildInstance=item.Instance;
            pending.OpeningFill=true;pending.Fill=port.Open(staged,item,token);pending.OpeningFill=false;
        }
        public void Return(CancellationToken token) {
            if(Collecting)throw new InvalidOperationException("Use Collect filled to resolve a collection move.");
            if(pending==null)throw new InvalidOperationException("There is no backpack waiting to be returned.");
            var frame=stack[stack.Count-1];
            if(!pending.Moved) {
                var parent=port.Read(pending.Parent.Id);var dest=port.Read(destination.WindowId);
                if(!Root(BagBinding.From(pending.Parent),parent)||!Root(BagBinding.From(pending.Destination),dest))throw new InvalidOperationException("Packing roots changed during recovery.");
                if(Layout(pending.Parent,parent)&&Layout(pending.Destination,dest)) {
                    frame.Bag=parent;frame.Remaining++;pending=null;return;
                }
                if(!Layout(pending.Parent,parent,pending.Item.Slot)||dest.Items.Length!=pending.Destination.Items.Length+1)
                    throw new InvalidOperationException("Move result is ambiguous. Restore the bags manually; no second drag sent.");
                pending.Moved=true;
            }
            var current=port.Read(destination.WindowId);
            if(pending.Fill==null&&current.ItemId==pending.Item.Id&&(current.ItemInstance==pending.StagedChildInstance||pending.OpeningFill&&!Root(destination,current))){pending.Fill=current;pending.OpeningFill=false;}
            if(pending.Fill!=null && Root(BagBinding.From(pending.Fill),current)) {
                if(current.Items.Length==0)throw new InvalidOperationException("The backpack is still empty. Buy the vials first.");
                pending.Fill=current;
                pending.BackExpected=StagedParent(current);
                current=port.Back(current,pending.BackExpected,token);
                RebindDestination(current);
            }
            else if(pending.Fill==null) {
                OpenFilling(token);
                throw new InvalidOperationException("The backpack is open for filling. Buy vials, then press Return again.");
            }
            else if(pending.BackExpected!=null&&Layout(pending.BackExpected,current))RebindDestination(current);
            var source=port.Read(pending.Parent.Id);Complete(source);
            if(pending.Returned || (pending.ReturnSource!=null && Root(BagBinding.From(pending.ReturnSource),source)&&Root(destination,current)&&Insertion(pending.ReturnSource,source,pending.Item)>=0&&Layout(pending.Destination,current))) {
                frame.Bag=source;pending=null;return;
            }
            if(!Layout(pending.Parent,source,pending.Item.Slot)||!Root(BagBinding.From(pending.Parent),source))
                throw new InvalidOperationException("Original parent changed; no backpack returned to a different bag.");
            var stagedExpected=StagedParent(pending.Fill);
            Same(stagedExpected,current);
            var filled=current.Items[pending.StagedSlot];
            pending.ReturnSource=source;
            port.Move(current,filled,source,token);pending.Returned=true;
            frame.Bag=port.Read(source.Id);pending=null;
        }
        void RebindDestination(ContainerSnapshot actual) {
            var old=pending.Destination;
            pending.Destination=new ContainerSnapshot {Id=actual.Id,ItemId=actual.ItemId,Name=actual.Name,Instance=actual.Instance,ItemInstance=actual.ItemInstance,
                Capacity=old.Capacity,FirstIndex=old.FirstIndex,TotalSize=old.TotalSize,Items=old.Items};
            destination=BagBinding.From(actual);
        }
        ContainerSnapshot StagedParent(ContainerSnapshot fill) {
            return Append(pending.Destination,new ContainerItem {Id=pending.Item.Id,Count=pending.Item.Count,Container=true,Instance=fill==null?pending.Item.Instance:fill.ItemInstance},pending.StagedSlot);
        }
        static ContainerSnapshot Append(ContainerSnapshot old,ContainerItem item,int slot=-1) {
            var items=new List<ContainerItem>(old.Items);
            items.Insert(slot<0?items.Count:slot,new ContainerItem {Id=item.Id,Count=item.Count,Container=item.Container,Instance=item.Instance});
            for(int i=0;i<items.Count;i++){var x=items[i];items[i]=new ContainerItem {Id=x.Id,Count=x.Count,Container=x.Container,Slot=i,Instance=x.Instance};}
            return new ContainerSnapshot {Id=old.Id,ItemId=old.ItemId,Name=old.Name,Instance=old.Instance,ItemInstance=old.ItemInstance,
                Capacity=old.Capacity,FirstIndex=old.FirstIndex,TotalSize=items.Count,Items=items.ToArray()};
        }
    }

    internal sealed class VialPackingPort : IVialPackingPort {
        sealed class WindowLoading : InvalidOperationException {public WindowLoading(string message):base(message){}}
        readonly Func<ContainerUiSnapshot> read;readonly IWindowActionSink sink;readonly Func<bool> safe;readonly Action<string> log;
        readonly Func<ContainerSnapshot[]> containers;
        public int UiReads {get;private set;}
        public int ContainerReads {get;private set;}
        public bool Verbose {get;set;}
        public VialPackingPort(Func<ContainerUiSnapshot> read,IWindowActionSink sink,Func<bool> safe,Action<string> log,Func<ContainerSnapshot[]> containers=null){
            this.read=delegate{UiReads++;return read();};this.sink=sink;this.safe=safe;this.log=log;this.containers=containers;
        }
        public ContainerSnapshot Read(int window) {
            sink.Check();if(!safe())throw new InvalidOperationException("Stand still and stop other bot actions before packing.");
            ContainerSnapshot bag=null;
            if(containers!=null){ContainerReads++;bag=Array.Find(containers(),b=>b.Id==window);}
            else {
            var found=read().Windows.Find(w=>w.Container.Id==window);
            if(found==null||!found.IdentityMatched)throw new WindowLoading("Keep packing window "+window+" open, expanded and visible.");
            if(found.CorpseCandidate)throw new InvalidOperationException("Packing requires your own bags, not corpse containers.");
            bag=found.Container;
            }
            if(bag==null)throw new WindowLoading("Keep packing window "+window+" open.");
            string name=(bag.Name??"").ToLowerInvariant();if(name.StartsWith("dead ")||name.StartsWith("slain ")||name.StartsWith("remains of "))throw new InvalidOperationException("Packing requires your own bags, not corpses.");
            VialPackingSession.Complete(bag);return bag;
        }
        ContainerLootSink Input(ContainerSnapshot source,ContainerSnapshot dest=null) {
            var options=new LootOptions {Enabled=true,AutomaticSlots=true,CorpseContainerId=source.Id,DestinationContainerId=dest==null?-1:dest.Id,DestinationBagType=dest==null?0:dest.ItemId};
            var input=new ContainerLootSink(sink,read,options);input.Bind(source,dest);return input;
        }
        T Wait<T>(Func<T> observe,Func<T,bool> done,CancellationToken token,string context="packing action") {
            var clock=Stopwatch.StartNew();
            while(clock.ElapsedMilliseconds<2500) {
                token.ThrowIfCancellationRequested();sink.Check();
                try{var result=observe();if(done(result))return result;}catch(WindowLoading){}
                if(token.WaitHandle.WaitOne(10))token.ThrowIfCancellationRequested();
            }
            throw new InvalidOperationException("Packing response not confirmed: "+context+". No repeated input sent; keep the bags open.");
        }
        public ContainerSnapshot Open(ContainerSnapshot parent,ContainerItem item,CancellationToken token) {
            if(Verbose)log("Vial navigation: open item "+item.Id+" at slot "+item.Slot+" in window "+parent.Id+"; parent root="+parent.ItemInstance);
            SortingSlots.Ensure(parent,item.Slot,false,read,sink,safe,log,token);
            Input(parent).OpenSourceChild(item.Slot,safe,token);
            var result=Wait(delegate{return Read(parent.Id);},bag=>!BagBinding.From(parent).Matches(bag)&&bag.ItemId==item.Id,token,"open item "+item.Id+" in window "+parent.Id);
            if(Verbose)log("Vial navigation verified: child "+result.Name+"; root="+result.ItemInstance+"; items="+result.Items.Length);return result;
        }
        public ContainerSnapshot Back(ContainerSnapshot child,ContainerSnapshot parent,CancellationToken token) {
            if(Verbose)log("Vial navigation: back from "+child.Name+" to "+parent.Name+" in window "+child.Id);
            Input(child).ReturnSourceToParent(token);
            var result=Wait(delegate{return Read(child.Id);},bag=>!BagBinding.From(child).Matches(bag)&&VialPackingSession.Layout(parent,bag),token,"return to parent "+parent.Name+" in window "+child.Id);
            if(Verbose)log("Vial navigation verified: parent "+result.Name+"; root "+parent.ItemInstance+" -> "+result.ItemInstance);return result;
        }
        public void Move(ContainerSnapshot source,ContainerItem item,ContainerSnapshot dest,CancellationToken token) {
            if(Verbose)log("Vial transfer: item "+item.Id+" from window "+source.Id+" slot "+item.Slot+" to window "+dest.Id+" slot "+dest.Items.Length);
            if(dest.Items.Length>=dest.Capacity)throw new InvalidOperationException("Destination bag is full.");
            SortingSlots.Ensure(source,item.Slot,false,read,sink,safe,log,token);
            SortingSlots.Ensure(dest,dest.Items.Length,true,read,sink,safe,log,token);
            Point from,to;
            if(!Input(source,dest).Transfer(item.Slot,dest.Items.Length,safe,token,out from,out to))throw new InvalidOperationException("Packing drag was rejected.");
            var confirmed=Wait(delegate{return new[]{Read(source.Id),Read(dest.Id)};},bags=> {
                if(!VialPackingSession.Root(BagBinding.From(source),bags[0])||!VialPackingSession.Root(BagBinding.From(dest),bags[1])||!VialPackingSession.Layout(source,bags[0],item.Slot)||bags[1].Items.Length!=dest.Items.Length+1)return false;
                return VialPackingSession.Insertion(dest,bags[1],item)>=0;
            },token,"move item "+item.Id+" from window "+source.Id+" to window "+dest.Id);
            if(Verbose)log("Vial transfer verified: item "+item.Id+" reached window "+dest.Id+" slot "+VialPackingSession.Insertion(dest,confirmed[1],item));
        }
    }
}
