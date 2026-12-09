using System;
using System.Collections.Generic;
using System.Threading;

namespace LuaActions {
    // The pre-existing empty containers are storage holders. Newly deposited
    // backpacks are payload and are never opened as additional storage.
    internal sealed class VialPackingStorage {
        sealed class Folder {
            public Folder Parent;public ContainerSnapshot Bag;public int Slot,Type,Depth;
            public bool Scanned,Holder,CanStore;
        }
        readonly IVialPackingPort port;
        readonly List<Folder> folders=new List<Folder>(),path=new List<Folder>();
        readonly HashSet<string> knownHolders;
        Folder opening,returning,selected;
        bool indexed;
        public readonly int HolderLevels;
        public ContainerSnapshot Root {get{return folders[0].Bag;}}
        public int Available {get{int n=0;foreach(var f in folders)if(f.Scanned&&f.CanStore)n+=f.Bag.Capacity-f.Bag.Items.Length;return n;}}
        public int IndexedHolders {get{int n=0;foreach(var f in folders)if(f.Scanned&&f.CanStore)n++;return n;}}
        public VialPackingStorage(IVialPackingPort port,ContainerSnapshot root,HashSet<string> holders=null,int holderLevels=-1){
            VialPackingSession.Complete(root);this.port=port;knownHolders=holders==null?null:new HashSet<string>(holders);
            if(holderLevels < -1||holderLevels>127)throw new InvalidOperationException("Processed storage holder levels must be between 0 and 127.");HolderLevels=holderLevels;
            var folder=new Folder {Bag=root,Type=root.ItemId};folders.Add(folder);path.Add(folder);
        }
        static string Key(Folder f){var slots=new List<string>();for(;f.Parent!=null;f=f.Parent)slots.Insert(0,f.Slot.ToString());return String.Join("/",slots.ToArray());}
        public HashSet<string> HolderPaths(){var result=new HashSet<string>();foreach(var f in folders)if(f.Scanned&&f.Holder)result.Add(Key(f));return result;}
        static void Same(ContainerSnapshot expected,ContainerSnapshot actual){
            VialPackingSession.Complete(actual);
            if(!VialPackingSession.Root(BagBinding.From(expected),actual)||!VialPackingSession.Layout(expected,actual))throw new InvalidOperationException("Processed storage changed. Keep its assigned windows and contents in place.");
        }
        public bool Matches(ContainerSnapshot actual){return VialPackingSession.Root(BagBinding.From(Root),actual)&&VialPackingSession.Layout(Root,actual);}
        void Reconcile(){
            if(opening!=null){
                var child=opening;var current=port.Read(child.Parent.Bag.Id);
                if(VialPackingSession.Root(BagBinding.From(child.Parent.Bag),current))Same(child.Parent.Bag,current);
                else {
                    if(current.ItemId!=child.Type||child.Bag!=null&&!VialPackingSession.Layout(child.Bag,current))throw new InvalidOperationException("Processed storage navigation could not be confirmed.");
                    VialPackingSession.Complete(current);child.Bag=current;path.Add(child);
                }
                opening=null;
            }
            if(returning!=null){
                var child=returning;var current=port.Read(child.Bag.Id);
                if(VialPackingSession.Root(BagBinding.From(child.Bag),current))Same(child.Bag,current);
                else {
                    if(!VialPackingSession.Layout(child.Parent.Bag,current))throw new InvalidOperationException("Processed storage parent could not be confirmed.");
                    VialPackingSession.Complete(current);child.Parent.Bag=current;path.RemoveAt(path.Count-1);
                }
                returning=null;
            }
        }
        void Navigate(Folder target,CancellationToken token){
            token.ThrowIfCancellationRequested();Reconcile();
            var wanted=new List<Folder>();for(var f=target;f!=null;f=f.Parent)wanted.Insert(0,f);
            if(wanted.Count>128)throw new InvalidOperationException("Processed storage exceeds 128 levels.");
            int common=0;while(common<wanted.Count&&common<path.Count&&wanted[common]==path[common])common++;
            while(path.Count>common){
                var child=path[path.Count-1];var current=port.Read(child.Bag.Id);Same(child.Bag,current);returning=child;
                var parent=port.Back(current,child.Parent.Bag,token);
                if(!VialPackingSession.Layout(child.Parent.Bag,parent))throw new InvalidOperationException("Processed storage parent contents changed.");
                child.Parent.Bag=parent;path.RemoveAt(path.Count-1);returning=null;
            }
            for(int i=common;i<wanted.Count;i++){
                var child=wanted[i];var parent=child.Parent;var current=port.Read(parent.Bag.Id);Same(parent.Bag,current);
                if(child.Slot>=current.Items.Length||!current.Items[child.Slot].Container||current.Items[child.Slot].Id!=child.Type)throw new InvalidOperationException("Processed storage holder moved. No destination guessed.");
                opening=child;var opened=port.Open(current,current.Items[child.Slot],token);
                if(child.Bag!=null&&!VialPackingSession.Layout(child.Bag,opened))throw new InvalidOperationException("Processed storage holder contents changed.");
                VialPackingSession.Complete(opened);child.Bag=opened;path.Add(child);opening=null;
            }
        }
        public void Index(CancellationToken token,Action progress){
            if(indexed)return;
            for(int n=0;n<folders.Count;n++){
                token.ThrowIfCancellationRequested();var folder=folders[n];if(folder.Scanned)continue;
                Navigate(folder,token);var bag=port.Read(folder.Bag.Id);Same(folder.Bag,bag);folder.Bag=bag;
                folder.Holder=!Array.Exists(bag.Items,item=>!item.Container);
                folder.CanStore=folder.Holder&&(HolderLevels<0||folder.Depth==HolderLevels);
                var children=new List<Folder>();
                if(folder.Holder&&(HolderLevels<0||folder.Depth<HolderLevels))foreach(var item in bag.Items){
                    var child=new Folder {Parent=folder,Slot=item.Slot,Type=item.Id,Depth=folder.Depth+1};
                    if(knownHolders==null||knownHolders.Contains(Key(child)))children.Add(child);
                }
                if(folders.Count+children.Count>8192)throw new InvalidOperationException("Processed storage exceeds 8192 holders.");
                folders.InsertRange(n+1,children);folder.Scanned=true;if(progress!=null)progress();
            }
            Navigate(folders[0],token);indexed=true;
        }
        public ContainerSnapshot Destination(CancellationToken token){
            Index(token,null);
            for(int i=folders.Count-1;i>=0;i--){
                var folder=folders[i];if(!folder.CanStore||folder.Bag.Items.Length>=folder.Bag.Capacity)continue;
                Navigate(folder,token);var current=port.Read(folder.Bag.Id);Same(folder.Bag,current);folder.Bag=current;selected=folder;return current;
            }
            throw new InvalidOperationException("Processed storage is full. Select another processed bag between batches.");
        }
        public void Commit(ContainerSnapshot before,ContainerSnapshot actual,ContainerItem item){
            if(selected==null)throw new InvalidOperationException("Processed destination receipt is missing.");
            Same(selected.Bag,before);int inserted=VialPackingSession.Insertion(before,actual,item);
            if(!VialPackingSession.Root(BagBinding.From(before),actual)||inserted<0)throw new InvalidOperationException("Processed deposit could not be confirmed.");
            foreach(var child in folders)if(child.Parent==selected&&child.Slot>=inserted)child.Slot++;
            selected.Bag=actual;selected=null;
        }
        public void Restore(CancellationToken token){Navigate(folders[0],token);}
    }
}
