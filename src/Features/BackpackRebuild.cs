using System;
using System.Collections.Generic;
using System.Threading;

namespace LuaActions {
    internal interface IBackpackRebuildNavigation {
        ContainerSnapshot OpenKnown(ContainerSnapshot parent,ContainerItem item,ContainerSnapshot known,CancellationToken token);
    }
    // Two independently navigable windows: the outer bag and its storage backpack.
    // The model follows actual insertion positions, never assumed slot numbers.
    internal sealed class BackpackRebuild {
        sealed class Node {
            public Node Parent,Target;
            public ContainerItem Item;
            public ContainerSnapshot Bag;
            public readonly List<Node> Children=new List<Node>(),Wanted=new List<Node>();
            public bool Full,Partial;
            public int Depth,Order;
        }
        sealed class View {public Node Node;public ContainerSnapshot Bag;}
        readonly IVialPackingPort port;
        readonly HashSet<int> vialIds;
        readonly List<Node> nodes=new List<Node>(),partials=new List<Node>();
        readonly List<Node> storageCandidates=new List<Node>();
        readonly Action<string> progress;
        Node outer,storage;
        View a,b;
        bool scanned,used;
        public int FullBackpacks {get;private set;}
        public int PartialBackpacks {get{return partials.Count;}}
        public int MainBackpacks {get;private set;}
        public int Moves {get;private set;}
        public string Summary {get;private set;}
        public BackpackRebuild(IVialPackingPort port,ContainerSnapshot outside,ContainerSnapshot inside,HashSet<int> vialIds,Action<string> progress=null){
            if(port==null||vialIds==null||vialIds.Count==0)throw new InvalidOperationException("Recognize the vial item type before scanning.");
            VialPackingSession.Complete(outside);VialPackingSession.Complete(inside);
            if(outside.Id==inside.Id||String.IsNullOrEmpty(inside.ItemInstance))throw new InvalidOperationException("Open outer bag and storage backpack in separate windows.");
            this.port=port;this.vialIds=new HashSet<int>(vialIds);this.progress=progress??delegate{};
            outer=new Node {Bag=outside};
            foreach(var item in outside.Items){
                var child=new Node {Parent=outer,Item=item};outer.Children.Add(child);
                if(item.Container&&item.Id==inside.ItemId)storageCandidates.Add(child);
                if(item.Container&&item.Instance==inside.ItemInstance){if(storage!=null)throw new InvalidOperationException("Storage identity is ambiguous.");storage=child;}
            }
            if(storage==null&&storageCandidates.Count==0)throw new InvalidOperationException("Storage must be a direct child of the selected outer bag. Open that backpack separately.");
            if(storage!=null)storage.Bag=inside;
            a=new View {Node=outer,Bag=outside};b=new View {Node=storage,Bag=inside};
        }
        void BindStorage(CancellationToken token){
            if(storage!=null)return;
            token.ThrowIfCancellationRequested();Read(a);
            // These are the two roots explicitly selected by the user. Reusing
            // that selection avoids toggling an already-open backpack closed.
            // Multiple same-type icons need an explicit, unambiguous setup.
            if(storageCandidates.Count!=1)throw new InvalidOperationException("More than one backpack of the selected storage type is in the outer bag. Temporarily leave only the intended storage backpack of that type there, then detect and scan again.");
            storage=storageCandidates[0];storage.Bag=b.Bag;b.Node=storage;
        }
        ContainerSnapshot Open(View view,Node child,ContainerSnapshot current,CancellationToken token){
            var navigation=port as IBackpackRebuildNavigation;
            var item=current.Items[view.Node.Children.IndexOf(child)];
            return navigation==null?port.Open(current,item,token):navigation.OpenKnown(current,item,child.Bag,token);
        }
        static bool Below(Node node,Node ancestor){for(var p=node;p!=null;p=p.Parent)if(p==ancestor)return true;return false;}
        static bool Layout(Node node,ContainerSnapshot actual){return node.Bag!=null&&VialPackingSession.Layout(node.Bag,actual);}
        ContainerSnapshot Read(View view){
            var actual=port.Read(view.Bag.Id);VialPackingSession.Complete(actual);
            if(!VialPackingSession.Root(BagBinding.From(view.Bag),actual)||!Layout(view.Node,actual))throw new InvalidOperationException("A sorter window or its contents changed. Stop, restore the two root windows and scan again.");
            view.Bag=actual;return actual;
        }
        void Set(View view,Node node,ContainerSnapshot bag){
            VialPackingSession.Complete(bag);
            if(node.Bag!=null&&!Layout(node,bag))throw new InvalidOperationException("Backpack contents changed during navigation. Scan again.");
            view.Node=node;view.Bag=bag;node.Bag=bag;
        }
        void Navigate(View view,Node target,CancellationToken token){
            token.ThrowIfCancellationRequested();
            while(!Below(target,view.Node)){
                var current=Read(view);var parent=view.Node.Parent;
                if(parent==null)throw new InvalidOperationException("Sorter navigation left the outer bag.");
                Set(view,parent,port.Back(current,parent.Bag,token));
            }
            while(view.Node!=target){
                token.ThrowIfCancellationRequested();var child=target;while(child.Parent!=view.Node)child=child.Parent;
                var current=Read(view);int index=view.Node.Children.IndexOf(child);
                if(index<0||index>=current.Items.Length||!current.Items[index].Container)throw new InvalidOperationException("A backpack moved outside the sorter.");
                Set(view,child,Open(view,child,current,token));
            }
        }
        void ScanNode(Node node,int depth,CancellationToken token){
            token.ThrowIfCancellationRequested();if(depth>64||nodes.Count>=20000)throw new InvalidOperationException("Backpack scan exceeds 64 levels or 20,000 containers.");
            node.Depth=depth;var bag=Read(b);node.Bag=bag;
            if(node!=storage&&bag.Capacity!=20)throw new InvalidOperationException("Only 20-slot backpacks can be rebuilt. Found "+bag.Name+" with "+bag.Capacity+" slots.");
            bool containers=Array.Exists(bag.Items,i=>i.Container),items=Array.Exists(bag.Items,i=>!i.Container);
            if(containers&&items)throw new InvalidOperationException("A backpack mixes loose items and nested backpacks. Separate those items before rebuilding; nothing has been moved.");
            if(items){
                foreach(var item in bag.Items)if(!vialIds.Contains(item.Id)||item.Count!=1)throw new InvalidOperationException("Found a non-vial item or a vial stack. Nothing has been moved; separate it before rebuilding.");
                node.Full=bag.Items.Length==20;
                node.Partial=!node.Full;
                if(node.Full)FullBackpacks++;else partials.Add(node);
            }
            if(node!=storage){node.Order=nodes.Count;nodes.Add(node);}
            foreach(var item in bag.Items){
                var child=new Node {Parent=node,Item=item};node.Children.Add(child);
                if(!item.Container)continue;
                progress("Scanning depth "+depth+": "+bag.Name+", window "+bag.Id+", opening backpack slot "+(item.Slot+1)+".");
                var current=Read(b);Set(b,child,Open(b,child,current,token));
                ScanNode(child,depth+1,token);
                progress("Returning from "+b.Bag.Name+" to "+node.Bag.Name+" at depth "+depth+".");
                Set(b,node,port.Back(Read(b),node.Bag,token));
            }
            progress("Scanning: "+nodes.Count+" backpacks; "+FullBackpacks+" full; "+partials.Count+" partial.");
        }
        public void Scan(CancellationToken token){
            if(scanned||used)throw new InvalidOperationException("Create a fresh scan before rebuilding.");
            BindStorage(token);
            for(int attempt=0;;attempt++){
                try{ScanNode(storage,0,token);break;}
                catch(BackpackNavigationUnavailableException e){
                    // This exception is raised only when a verified navigation
                    // target is unavailable, never for an unconfirmed transfer.
                    progress("Navigation is blocked; returning along the known parent path.");
                    Navigate(b,storage,token);
                    if(attempt>=1)throw new BackpackNavigationUnavailableException(e.Message+" Returned to the storage root after two scan attempts. Expand the affected window before scanning again.");
                    nodes.Clear();partials.Clear();storage.Children.Clear();FullBackpacks=0;
                    progress("Storage root restored. Retrying the scan once.");
                    if(token.WaitHandle.WaitOne(150))token.ThrowIfCancellationRequested();
                }
            }
            if(storage.Full||storage.Partial)throw new InvalidOperationException("The selected storage backpack must contain backpacks, not loose vials.");
            if(outer.Bag.Capacity-outer.Children.Count<partials.Count+1)throw new InvalidOperationException("Outer bag needs "+(partials.Count+1)+" free slots: one per partial backpack and one temporary sorting slot. Nothing has been moved.");
            var reusable=nodes.FindAll(n=>!n.Full&&!n.Partial);
            var full=nodes.FindAll(n=>n.Full);
            int total=reusable.Count+full.Count;
            MainBackpacks=(total+420)/421;
            if(MainBackpacks>storage.Bag.Capacity)throw new InvalidOperationException("The storage backpack cannot hold all required main backpacks.");
            int holders=(total-MainBackpacks+20)/21;
            if(reusable.Count<MainBackpacks+holders)throw new InvalidOperationException("Not enough empty/container backpacks to build the hierarchy. Add at least "+(MainBackpacks+holders-reusable.Count)+" empty backpacks and scan again. Nothing has been moved.");
            // Existing outer holders are reused before empty leaves.
            reusable.Sort((x,y)=>x.Depth!=y.Depth?x.Depth.CompareTo(y.Depth):x.Order.CompareTo(y.Order));
            var mains=reusable.GetRange(0,MainBackpacks);reusable.RemoveRange(0,MainBackpacks);
            var groups=reusable.GetRange(0,holders);reusable.RemoveRange(0,holders);
            var leaves=new List<Node>(full);leaves.AddRange(reusable);
            int groupIndex=0,leafIndex=0;
            foreach(var main in mains){
                Assign(main,storage);
                for(int g=0;g<20&&groupIndex<groups.Count;g++){
                    var group=groups[groupIndex++];Assign(group,main);
                    for(int l=0;l<20&&leafIndex<leaves.Count;l++)Assign(leaves[leafIndex++],group);
                }
            }
            foreach(var partial in partials)partial.Target=outer;
            Summary=FullBackpacks+" full vial backpacks ("+(FullBackpacks*20)+" vials), "+partials.Count+" partial to outer bag; "+MainBackpacks+" main backpacks. Full vial backpacks first, then empty ones. Last structure may be incomplete if spare backpacks run out.";
            scanned=true;progress(Summary);
        }
        static void Assign(Node child,Node parent){child.Target=parent;parent.Wanted.Add(child);}
        void Move(Node node,Node destination,CancellationToken token){
            token.ThrowIfCancellationRequested();
            if(node==outer||node==storage||node.Parent==null||Below(destination,node))throw new InvalidOperationException("Refusing a cyclic backpack move.");
            // Both navigation cursors must leave a moved subtree first.
            Navigate(a,outer,token);Navigate(b,outer,token);
            Navigate(a,node.Parent,token);Navigate(b,destination,token);
            var source=Read(a);var target=Read(b);
            int slot=node.Parent.Children.IndexOf(node);
            if(slot<0||target.Items.Length>=target.Capacity)throw new InvalidOperationException("No free sorter destination slot.");
            var item=source.Items[slot];port.Move(source,item,target,token);
            var afterSource=port.Read(source.Id);var afterTarget=port.Read(target.Id);
            int inserted=ConfirmedInsertion(target,afterTarget,item);
            if(!VialPackingSession.Root(BagBinding.From(source),afterSource)||!VialPackingSession.Root(BagBinding.From(target),afterTarget)||!VialPackingSession.Layout(source,afterSource,slot)||inserted<0)throw new InvalidOperationException("Backpack transfer was not confirmed. No automatic retry; restore root windows and scan again.");
            var old=node.Parent;old.Children.Remove(node);destination.Children.Insert(inserted,node);node.Parent=destination;
            old.Bag=afterSource;destination.Bag=afterTarget;a.Bag=afterSource;b.Bag=afterTarget;Moves++;
            progress("Rebuilding: "+Moves+" verified backpack moves.");
        }
        static int ConfirmedInsertion(ContainerSnapshot before,ContainerSnapshot after,ContainerItem moved){
            if(after.Items.Length!=before.Items.Length+1)return -1;
            int candidate=-1,count=0;
            for(int i=0;i<after.Items.Length;i++){
                var item=after.Items[i];
                if(item.Id!=moved.Id||item.Count!=moved.Count||item.Container!=moved.Container||!VialPackingSession.Layout(after,before,i))continue;
                if(!String.IsNullOrEmpty(moved.Instance)&&item.Instance==moved.Instance)return i;
                candidate=i;count++;
            }
            // Identical backpacks cannot safely be distinguished by type alone.
            return count==1?candidate:-1;
        }
        public void Run(CancellationToken token){
            try{RunCore(token);}
            catch(BackpackNavigationUnavailableException e){
                progress("Navigation is blocked; restoring the outer and storage root windows along the known path.");
                Navigate(a,outer,token);Navigate(b,storage,token);
                throw new BackpackNavigationUnavailableException(e.Message+" Root windows restored. Scan again to continue from the current contents; completed moves were not repeated.");
            }
        }
        void RunCore(CancellationToken token){
            if(!scanned||used)throw new InvalidOperationException("Scan before rebuilding. After a stop or error, scan again.");used=true;
            Read(a);Read(b);
            foreach(var partial in partials)Move(partial,outer,token);
            int guard=0;
            while(nodes.Exists(n=>!n.Partial&&n.Parent!=n.Target)){
                token.ThrowIfCancellationRequested();if(++guard>nodes.Count*4+10)throw new InvalidOperationException("Sorting did not converge. Stop and rescan.");
                bool changed=false;
                foreach(var node in nodes){
                    if(node.Partial||node.Parent==node.Target||Below(node.Target,node)||node.Target.Children.Count>=node.Target.Bag.Capacity)continue;
                    Move(node,node.Target,token);changed=true;
                }
                if(changed)continue;
                var staged=nodes.Find(n=>!n.Partial&&n.Parent==outer);
                if(staged!=null)throw new InvalidOperationException("The temporary sorting slot cannot be cleared. Scan again.");
                var candidate=nodes.Find(n=>!n.Partial&&n.Parent!=n.Target&&nodes.Exists(other=>!other.Partial&&other.Parent!=other.Target&&other.Target==n.Parent&&!Below(other.Target,other)));
                if(candidate==null)throw new InvalidOperationException("No safe temporary move could be planned. Scan again.");
                Move(candidate,outer,token);
            }
            // Reparenting alone does not establish order. Reinsert in the observed
            // client's insertion direction so filled main backpacks come first.
            var parents=new List<Node>(nodes);parents.Add(storage);
            foreach(var parent in parents){
                if(parent.Partial||parent.Full||parent.Wanted.Count==0)continue;
                if(SameOrder(parent))continue;
                var first=parent.Wanted[0];Move(first,outer,token);Move(first,parent,token);
                bool prepend=parent.Children.IndexOf(first)==0;
                for(int i=0;i<parent.Wanted.Count;i++){
                    var child=parent.Wanted[prepend?parent.Wanted.Count-1-i:i];
                    Move(child,outer,token);Move(child,parent,token);
                }
                if(!SameOrder(parent))throw new InvalidOperationException("Client insertion order changed. Scan again.");
            }
            Navigate(a,outer,token);Navigate(b,storage,token);
            progress("Done: "+Summary+" Verified moves: "+Moves+".");
        }
        static bool SameOrder(Node parent){if(parent.Children.Count!=parent.Wanted.Count)return false;for(int i=0;i<parent.Children.Count;i++)if(parent.Children[i]!=parent.Wanted[i])return false;return true;}
    }
}
