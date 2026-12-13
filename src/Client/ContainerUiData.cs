using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Text;
using System.Threading;

namespace LuaActions
{
    internal interface IContainerUiData { ContainerUiSnapshot ContainerUi(); }
    // Read-only diagnostics. None of these types enable or send game input.
    public sealed class UiWidgetSnapshot {
        public long Address,ItemAddress;
        public string Id;
        public int ItemId;
        public Rectangle Bounds,PaddingBounds;
        public bool Visible,Enabled,Phantom,IsItem,IsMap,Virtual;
        public readonly List<UiWidgetSnapshot> Children=new List<UiWidgetSnapshot>();
        public UiWidgetSnapshot Child(string id) {
            UiWidgetSnapshot found=null;
            foreach(var c in Children)if(c.Id==id){if(found!=null)throw new InvalidOperationException("Doppeltes UI-Feld: "+id);found=c;}
            return found;
        }
        public UiWidgetSnapshot Hit(Point point) {
            if(!Visible || !PaddingBounds.Contains(point))return null;
            for(int i=Children.Count-1;i>=0;i--) {
                var child=Children[i];if(!child.Visible || !child.Bounds.Contains(point))continue;
                var hit=child.Hit(point);if(hit!=null)return hit;
                if(!child.Phantom)return child;
            }
            return null;
        }
        public void Find(string id,List<UiWidgetSnapshot> found) {
            if(!Visible)return;if(Id==id)found.Add(this);foreach(var child in Children)child.Find(id,found);
        }
    }
    public sealed class ContainerUiSlot {
        public int Slot,ItemId,Count;
        public Rectangle Bounds;
        public bool IdentityMatched,Visible,Unobstructed;
        public string Status;
    }
    public sealed class ContainerUiWindow {
        public string WidgetId;
        public ContainerSnapshot Container;
        public Rectangle Bounds,ContentBounds,CloseBounds,BackBounds;
        public bool IdentityMatched,HeaderIdentityMatched;
        public bool Transient;
        public bool CloseUnobstructed,BackUnobstructed;
        public string Status;
        public readonly List<ContainerUiSlot> Slots=new List<ContainerUiSlot>();
        public bool CorpseCandidate {get {
            var n=(Container.Name ?? "").Trim().ToLowerInvariant();
            return n.StartsWith("dead ") || n.StartsWith("slain ") || n.StartsWith("remains of ");
        }}
    }
    public sealed class ContainerUiSnapshot {
        public DateTime CapturedUtc;
        public string Character;
        public int Pid,ElapsedMs,WidgetCount;
        public Rectangle ClientBounds;
        public readonly List<ContainerUiWindow> Windows=new List<ContainerUiWindow>();
        public readonly List<ContainerUiBagItem> BackpackItems=new List<ContainerUiBagItem>();
        public readonly List<ContainerUiBagItem> EmptyBackpackSlots=new List<ContainerUiBagItem>();
    }
    public sealed class ContainerUiBagItem {
        public int ItemId,ParentWindow=-1,ParentType,Slot=-1,OpenWindow=-1;
        public string Instance,ParentName,WidgetPath;
        public Rectangle Bounds;
    }
    public sealed partial class ClientData : IGroundUiData,IContainerUiData {
        internal CancellationToken UiReadCancellation;
        internal Action UiReadSafetyCheck;
        UiWidgetSnapshot IGroundUiData.GroundUi() {
            return TradeUi(null);
        }
        internal bool TradeSlotUnchanged(UiWidgetSnapshot slot){
            return ClientUiReader.SameSlot(slot,delegate(long address,int count){return ReadClient(address,count);});
        }
        internal UiWidgetSnapshot TradeUi(Point[] itemPoints) {
            return UiSnapshotRecovery.Read(delegate{return ReadSnapshot(delegate {
                var reader=new ClientUiReader(delegate(long a,int n){return ReadClient(a,n);},Info.Base,profile);
                var tree=reader.Read(itemPoints);reader.Verify();return tree;
            },"Game map UI");},UiReadSafetyCheck,UiReadCancellation);
        }
        public ContainerUiSnapshot ContainerUi() {
            var timer=Stopwatch.StartNew();
            var result=UiSnapshotRecovery.Read(delegate{return ReadSnapshot(delegate {
                var player=Player();var before=Containers();
                var reader=new ClientUiReader(delegate(long a,int n){return ReadClient(a,n);},Info.Base,profile);
                var tree=reader.Read();var after=Containers();
                if(!ContainerUiMatcher.SameContainers(before,after))throw new UiSnapshotChangedException("Container changed during the UI snapshot.");
                reader.Verify();
                var snapshot=ContainerUiMatcher.Match(tree,after,delegate(int id){return Flags(id)[4];});
                snapshot.Character=player.Name;snapshot.Pid=Info.Pid;snapshot.WidgetCount=reader.WidgetCount;
                return snapshot;
            },"Container UI");},UiReadSafetyCheck,UiReadCancellation);
            result.ElapsedMs=(int)timer.ElapsedMilliseconds;return result;
        }
    }
    public sealed class ClientUiReader {
        // Offsets derived from this executable's registered getter functions;
        // ClientData validates the executable SHA-256 before entering here.
        readonly Func<long,int,byte[]> read;
        readonly long image; readonly ClientProfile profile;
        readonly Stopwatch timer=Stopwatch.StartNew();
        readonly HashSet<long> seen=new HashSet<long>();
        sealed class Guard {public int Offset;public byte[] Bytes;}
        sealed class GuardBlock {
            public long Address;public int First=Int32.MaxValue,End;
            public readonly List<Guard> Fields=new List<Guard>();
        }
        readonly Dictionary<long,GuardBlock> guardBlocks=new Dictionary<long,GuardBlock>();
        readonly List<GuardBlock> guards=new List<GuardBlock>();
        int bytes;
        public int WidgetCount {get{return seen.Count;}}
        public ClientUiReader(Func<long,int,byte[]> read,long image,ClientProfile profile=null){this.read=read;this.image=image;this.profile=profile;}
        byte[] Bytes(long address,int count) {
            if(address<65536 || count<1 || count>1048576 || address>0x7fffffffffffL-count || bytes>16*1024*1024-count || timer.ElapsedMilliseconds>2000)
                throw new InvalidOperationException("UI read limit reached or invalid memory range.");
            bytes+=count;var b=read(address,count);if(b==null || b.Length!=count)throw new InvalidOperationException("UI-Daten unvollstaendig.");return b;
        }
        static long Ptr(byte[] b,int at){return BitConverter.ToInt64(b,at);}
        void GuardRange(long address,byte[] b,int at,int count) {
            var part=new byte[count];Array.Copy(b,at,part,0,count);
            GuardBlock block;
            if(!guardBlocks.TryGetValue(address,out block)) {
                block=new GuardBlock {Address=address};guardBlocks.Add(address,block);guards.Add(block);
            }
            block.First=Math.Min(block.First,at);block.End=Math.Max(block.End,at+count);
            block.Fields.Add(new Guard {Offset=at,Bytes=part});
        }
        byte[] StableBytes(long address,int count){var b=Bytes(address,count);GuardRange(address,b,0,count);return b;}
        public void Verify() {
            // Re-read each originally captured object once, then compare all
            // guarded fields. No cross-snapshot caching or omitted checks.
            // Gaps between guarded fields were already part of the initial read.
            foreach(var block in guards) {
                var b=Bytes(block.Address+block.First,block.End-block.First);
                foreach(var g in block.Fields)for(int i=0;i<g.Bytes.Length;i++)
                    if(b[g.Offset-block.First+i]!=g.Bytes[i])throw new UiSnapshotChangedException("Client UI changed during the snapshot; read again.");
            }
        }
        static Rectangle Rect(byte[] b,int at) {
            int x=BitConverter.ToInt32(b,at),y=BitConverter.ToInt32(b,at+4),right=BitConverter.ToInt32(b,at+8),bottom=BitConverter.ToInt32(b,at+12);
            if(Math.Abs((long)x)>1000000 || Math.Abs((long)y)>1000000 || Math.Abs((long)right)>1000000 || Math.Abs((long)bottom)>1000000)
                throw new InvalidOperationException("UI-Rechteck unplausibel.");
            return new Rectangle(x,y,Math.Max(0,right-x+1),Math.Max(0,bottom-y+1));
        }
        string Name(long address,byte[] h) {
            long length=Ptr(h,0x30),capacity=Ptr(h,0x38);
            if(length<0 || length>256 || capacity<length || capacity>65535)throw new InvalidOperationException("Invalid UI ID.");
            GuardRange(address,h,0x20,32);
            if(length==0)return "";
            var b=capacity<16 ? h : StableBytes(Ptr(h,0x20),(int)length);
            try{return new UTF8Encoding(false,true).GetString(b,capacity<16 ? 0x20 : 0,(int)length);}catch(DecoderFallbackException){throw new InvalidOperationException("UI-ID ist kein UTF-8.");}
        }
        internal string Text(UiWidgetSnapshot widget){
            if(widget==null)throw new InvalidOperationException("Required NPC trade field is unavailable.");
            var h=StableBytes(widget.Address+0x3D0,32);long length=Ptr(h,16),capacity=Ptr(h,24);
            if(length<0||length>1024||capacity<length||capacity>65535)throw new InvalidOperationException("Invalid trade widget text.");
            if(length==0)return "";
            var data=capacity<16?h:StableBytes(Ptr(h,0),(int)length);
            return new UTF8Encoding(false,true).GetString(data,0,(int)length);
        }
        public UiWidgetSnapshot Read() {return Read(null);}
        internal UiWidgetSnapshot Read(Point[] itemPoints) {
            long root=Ptr(StableBytes(image+ClientProfile.Rva(profile,0xF00610),8),0);
            var node=Walk(root,0,0,true,true,itemPoints);
            if(node.Id!="root" || node.Bounds.X!=0 || node.Bounds.Y!=0 || node.Bounds.Width<100 || node.Bounds.Height<100 || node.Bounds.Width>16384 || node.Bounds.Height>16384)
                throw new InvalidOperationException("UI-Wurzel passt nicht zum Clientprofil.");
            return node;
        }
        const int ItemOffset=0x4E0;
        // A hint for scheduling the next snapshot only. Never authorize input from this read.
        internal static bool SameSlot(UiWidgetSnapshot slot,Func<long,int,byte[]> read){
            if(!slot.IsItem||slot.Virtual||slot.Address<65536||slot.Address>0x7fffffffffffL-ItemOffset-8)return false;
            var data=read(slot.Address+ItemOffset,8);
            return data!=null&&data.Length==8&&Ptr(data,0)==slot.ItemAddress;
        }
        static bool NeedsItem(Rectangle bounds,Point[] points){
            if(points==null)return true;
            foreach(var point in points)if(bounds.Contains(point))return true;
            return false;
        }
        UiWidgetSnapshot Walk(long address,long parent,int depth,bool visible,bool enabled,Point[] itemPoints) {
            if(depth>40 || seen.Count>=8192 || !seen.Add(address))throw new InvalidOperationException("Invalid or oversized UI tree.");
            var h=Bytes(address,0x298);long vt=Ptr(h,0);
            if(vt<image || vt>=image+ClientProfile.Size(profile) || (parent==0 && vt!=image+ClientProfile.Rva(profile,0xB7F608)) || Ptr(h,0xA8)!=parent)
                throw new InvalidOperationException("UI-Objekt oder Elternverknuepfung unpassend.");
            for(int i=0x88;i<=0x90;i++)if(h[i]>1)throw new InvalidOperationException("Invalid UI state.");
            GuardRange(address,h,0,8);GuardRange(address,h,0x60,16);GuardRange(address,h,0x88,9);GuardRange(address,h,0xA8,8);
            var w=new UiWidgetSnapshot {Address=address,Id=Name(address,h),Bounds=Rect(h,0x60),Visible=visible && h[0x8A]!=0 && h[0x8F]==0,Enabled=enabled && h[0x89]!=0,Phantom=h[0x8D]!=0,IsItem=vt==image+ClientProfile.Rva(profile,0xB730E8)};
            w.IsMap=vt==image+ClientProfile.Rva(profile,0xB731D8);
            GuardRange(address,h,0x288,16);
            int top=BitConverter.ToInt32(h,0x288),right=BitConverter.ToInt32(h,0x28C),bottom=BitConverter.ToInt32(h,0x290),left=BitConverter.ToInt32(h,0x294);
            foreach(int p in new[]{top,right,bottom,left})if(Math.Abs((long)p)>16384)throw new InvalidOperationException("Invalid UI padding.");
            w.PaddingBounds=Rectangle.FromLTRB(w.Bounds.Left+left,w.Bounds.Top+top,Math.Max(w.Bounds.Left+left,w.Bounds.Right-right),Math.Max(w.Bounds.Top+top,w.Bounds.Bottom-bottom));
            if(!w.Visible)return w;
            // Keep the entire hit-test hierarchy and chat state. Only dereference
            // inventory objects at the coordinates used by this trade operation.
            if(w.IsItem && (NeedsItem(w.Bounds,itemPoints)||itemPoints.Length>0&&w.Id=="item0")) {
                var item=StableBytes(address+ItemOffset,8);w.ItemAddress=Ptr(item,0);
                byte virtualFlag=StableBytes(address+0x500,1)[0];if(virtualFlag>1)throw new InvalidOperationException("Invalid UI item profile.");w.Virtual=virtualFlag!=0;
                if(w.ItemAddress!=0){var ih=Bytes(w.ItemAddress,0x48);if(Ptr(ih,0)!=image+ClientProfile.Rva(profile,0xB66140))throw new InvalidOperationException("UI-Item verweist auf unbekannten Typ.");w.ItemId=BitConverter.ToUInt16(ih,0x40);GuardRange(w.ItemAddress,ih,0,8);GuardRange(w.ItemAddress,ih,0x40,8);}
            }
            long map=Ptr(h,0xE0),size=Ptr(h,0xE8),offset=Ptr(h,0xF0),count=Ptr(h,0xF8);
            if(count<0 || count>2048 || offset<0 || (count>0 && (size<1 || size>4096 || (size&(size-1))!=0 || offset>size-1 || count>size)))
                throw new InvalidOperationException("Invalid UI child list.");
            GuardRange(address,h,0xE0,32);
            for(int i=0;i<count;i++) {
                long block=Ptr(StableBytes(map+((offset+i)&(size-1))*8,8),0);
                long child=Ptr(StableBytes(block,8),0);
                w.Children.Add(Walk(child,address,depth+1,w.Visible,w.Enabled,itemPoints));
            }
            return w;
        }
    }
    public static class ContainerUiMatcher {
        public static bool SameContainers(ContainerSnapshot[] before,ContainerSnapshot[] after) {
            if(before.Length!=after.Length)return false;
            foreach(var a in before) {
                ContainerSnapshot b=null;foreach(var c in after)if(c.Id==a.Id){if(b!=null)return false;b=c;}
                if(b==null || a.Instance!=b.Instance || a.ItemInstance!=b.ItemInstance || a.ItemId!=b.ItemId || a.Name!=b.Name || a.FirstIndex!=b.FirstIndex || a.HasPages!=b.HasPages || a.Capacity!=b.Capacity || a.TotalSize!=b.TotalSize || a.Items.Length!=b.Items.Length)return false;
                for(int i=0;i<a.Items.Length;i++)if(a.Items[i].Instance!=b.Items[i].Instance || a.Items[i].Id!=b.Items[i].Id || a.Items[i].Count!=b.Items[i].Count || a.Items[i].Slot!=b.Items[i].Slot)return false;
            }
            return true;
        }
        static bool Identity(UiWidgetSnapshot item,string identity,int id) {
            long address;return item!=null && item.IsItem && Int64.TryParse(identity,System.Globalization.NumberStyles.HexNumber,System.Globalization.CultureInfo.InvariantCulture,out address) && item.ItemAddress==address && item.ItemId==id;
        }
        static bool IndexedContainerId(string id) {
            if(String.IsNullOrEmpty(id))return false;
            string suffix=id.StartsWith("transientContainer",StringComparison.Ordinal) ? id.Substring(18) :
                id.StartsWith("container",StringComparison.Ordinal) ? id.Substring(9) : null;
            int index;return suffix!=null && Int32.TryParse(suffix,out index);
        }
        static void FindContainerWindows(UiWidgetSnapshot node,ContainerSnapshot container,List<UiWidgetSnapshot> found,HashSet<long> addresses) {
            if(node==null || !node.Visible)return;
            // Current clients may use session-specific miniwindow IDs such as
            // backpack_18012654850972_97237331045177. The container icon is a
            // stronger key: it points to the exact native container object.
            // Require the direct contents panel as well, then retain all slot
            // identity/visibility/obstruction checks below before any input.
            var icon=node.Child("containerItemWidget");
            // A legacy indexed ID remains authoritative: container6 must not
            // impersonate native index 5 merely because a fixture or stale UI
            // object happens to reference the same item. Dynamic IDs have no
            // encoded native index and therefore use the exact object link.
            if(!IndexedContainerId(node.Id) && icon!=null && node.Child("contentsPanel")!=null && Identity(icon,container.ItemInstance,container.ItemId) && addresses.Add(node.Address))found.Add(node);
            foreach(var child in node.Children)FindContainerWindows(child,container,found,addresses);
        }
        public static ContainerUiSnapshot Match(UiWidgetSnapshot root,ContainerSnapshot[] containers,Func<int,bool> isContainer=null) {
            var snapshot=new ContainerUiSnapshot {ClientBounds=root.Bounds,CapturedUtc=DateTime.UtcNow};
            foreach(var c in containers) {
                var window=new ContainerUiWindow {Container=c,Status="No visible container window"};snapshot.Windows.Add(window);
                var matches=new List<UiWidgetSnapshot>();
                var addresses=new HashSet<long>();
                root.Find("container"+c.Id,matches);
                // This client separates persistent bags from temporary ground
                // containers. Both IDs still use the native container index.
                // Keep exact ID + item object checks; never guess by location.
                root.Find("transientContainer"+c.Id,matches);
                foreach(var match in matches)addresses.Add(match.Address);
                FindContainerWindows(root,c,matches,addresses);
                if(matches.Count!=1){if(matches.Count>1)window.Status="Ambiguous window ID";continue;}
                var w=matches[0];window.Bounds=w.Bounds;window.WidgetId=w.Id;
                window.Transient=w.Id!=null && w.Id.StartsWith("transientContainer",StringComparison.Ordinal);
                var icon=w.Child("containerItemWidget");var panel=w.Child("contentsPanel");
                if(!Identity(icon,c.ItemInstance,c.ItemId)){window.Status="Containerobjekt und UI passen nicht zusammen / eingeklappt";continue;}
                window.HeaderIdentityMatched=true;
                var close=w.Child("closeButton");var back=w.Child("upButton");
                if(close!=null && close.Visible){window.CloseBounds=close.Bounds;window.CloseUnobstructed=close.Enabled && root.Hit(new Point(close.Bounds.X+close.Bounds.Width/2,close.Bounds.Y+close.Bounds.Height/2))==close;}
                if(back!=null && back.Visible){window.BackBounds=back.Bounds;window.BackUnobstructed=back.Enabled && root.Hit(new Point(back.Bounds.X+back.Bounds.Width/2,back.Bounds.Y+back.Bounds.Height/2))==back;}
                if(panel==null || !panel.Visible){window.Status="Container contents panel is collapsed or hidden";continue;}
                window.ContentBounds=Rectangle.Intersect(panel.PaddingBounds,Rectangle.Intersect(w.Bounds,root.Bounds));
                var used=new HashSet<int>();bool all=true;int visible=0;
                for(int i=0;i<c.Capacity;i++) {
                    var widget=panel.Child("item"+i);var slot=new ContainerUiSlot {Slot=i};window.Slots.Add(slot);
                    ContainerItem item=null;foreach(var x in c.Items)if(x.Slot==i){if(item!=null)throw new InvalidOperationException("Doppelter Containerplatz.");item=x;}
                    if(item!=null){used.Add(i);slot.ItemId=item.Id;slot.Count=item.Count;}
                    slot.IdentityMatched=widget!=null && widget.IsItem && !widget.Virtual && (item==null ? widget.ItemAddress==0 : Identity(widget,item.Instance,item.Id));
                    if(widget!=null) {
                        slot.Bounds=widget.Bounds;
                        slot.Visible=widget.Visible && widget.Enabled && widget.Bounds.Width>0 && widget.Bounds.Height>0 && window.ContentBounds.Contains(widget.Bounds);
                        var point=new Point(widget.Bounds.X+widget.Bounds.Width/2,widget.Bounds.Y+widget.Bounds.Height/2);
                        slot.Unobstructed=slot.Visible && root.Hit(point)==widget;
                    }
                    if(!slot.IdentityMatched){all=false;slot.Status="Item-Identitaet passt nicht";}
                    else if(!slot.Visible)slot.Status="Clipped / not visible";
                    else if(!slot.Unobstructed)slot.Status="Durch UI verdeckt";
                    else {visible++;slot.Status=item==null ? "Empty, UI matched" : "Item and UI matched";}
                }
                if(used.Count!=c.Items.Length)all=false;
                window.IdentityMatched=all;
                window.Status=all ? "Matched; "+visible+"/"+c.Capacity+" slots visible and unobstructed" : "At least one item slot conflicts with client data";
            }
            snapshot.Windows.Sort(delegate(ContainerUiWindow a,ContainerUiWindow b){return a.Container.Id.CompareTo(b.Container.Id);});
            if(isContainer!=null)CollectBackpacks(root,root,"",snapshot,isContainer);
            return snapshot;
        }
        static void CollectBackpacks(UiWidgetSnapshot node,UiWidgetSnapshot root,string path,ContainerUiSnapshot snapshot,Func<int,bool> isContainer){
            if(!node.Visible)return;path+="/"+(node.Id??"");
            if(node.IsItem&&!node.Virtual&&node.Enabled&&node.ItemAddress==0&&node.Bounds.Width>0&&node.Bounds.Height>0&&root.Bounds.Contains(node.Bounds)&&BackpackHit(root,node)&&
                (path.EndsWith("/inventoryPanel/slot3",StringComparison.Ordinal)||path.EndsWith("/inventoryPanel/slotBack",StringComparison.Ordinal)||System.Text.RegularExpressions.Regex.IsMatch(path,@"/contentsPanel/item\d+$"))){
                var empty=new ContainerUiBagItem {ItemId=0,Instance="0",Bounds=node.Bounds,WidgetPath=path};
                foreach(var window in snapshot.Windows)foreach(var slot in window.Slots)if(slot.IdentityMatched&&slot.Visible&&slot.Unobstructed&&slot.ItemId==0&&slot.Bounds==node.Bounds){empty.ParentWindow=window.Container.Id;empty.Slot=slot.Slot;}
                snapshot.EmptyBackpackSlots.Add(empty);
            }
            if(node.IsItem&&!node.Virtual&&node.Enabled&&node.ItemAddress!=0&&node.ItemId>0&&node.Bounds.Width>0&&node.Bounds.Height>0&&root.Bounds.Contains(node.Bounds)&&isContainer(node.ItemId)&&BackpackHit(root,node)){
                var item=new ContainerUiBagItem {ItemId=node.ItemId,Instance=node.ItemAddress.ToString("X"),Bounds=node.Bounds,WidgetPath=path};bool corpse=false;
                foreach(var window in snapshot.Windows){if(window.Container.ItemInstance==item.Instance){item.OpenWindow=window.Container.Id;corpse=window.CorpseCandidate;}foreach(var slot in window.Slots)if(slot.IdentityMatched&&slot.ItemId==item.ItemId&&slot.Bounds==item.Bounds){item.ParentWindow=window.Container.Id;item.ParentType=window.Container.ItemId;item.ParentName=window.Container.Name;item.Slot=slot.Slot;}}
                if(!corpse)snapshot.BackpackItems.Add(item);
            }
            foreach(var child in node.Children)CollectBackpacks(child,root,path,snapshot,isContainer);
        }
        static bool ContainsWidget(UiWidgetSnapshot parent,UiWidgetSnapshot target){if(parent==null)return false;if(parent==target)return true;foreach(var child in parent.Children)if(ContainsWidget(child,target))return true;return false;}
        static bool BackpackHit(UiWidgetSnapshot root,UiWidgetSnapshot item){var hit=root.Hit(new Point(item.Bounds.X+item.Bounds.Width/2,item.Bounds.Y+item.Bounds.Height/2));return ContainsWidget(hit,item)||ContainsWidget(item,hit);}
    }
}
