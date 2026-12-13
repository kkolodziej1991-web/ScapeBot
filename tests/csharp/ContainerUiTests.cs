using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;

namespace LuaActions {
    public static class ContainerUiTests {
        static void Check(bool ok,string text){if(!ok)throw new Exception(text);Console.WriteLine("PASS: container UI "+text);}
        static UiWidgetSnapshot Node(string id,Rectangle bounds) {return new UiWidgetSnapshot {Id=id,Bounds=bounds,PaddingBounds=bounds,Visible=true,Enabled=true};}
        static UiWidgetSnapshot Scene(out ContainerSnapshot c) {
            var root=Node("root",new Rectangle(0,0,800,600));
            var window=Node("container5",new Rectangle(600,80,166,98));root.Children.Add(window);
            var icon=Node("containerItemWidget",new Rectangle(603,81,16,16));icon.IsItem=true;icon.Phantom=true;icon.ItemAddress=0xD00;icon.ItemId=2854;window.Children.Add(icon);
            window.Children.Add(Node("closeButton",new Rectangle(746,82,14,14)));
            window.Children.Add(Node("upButton",new Rectangle(700,82,14,14)));
            var panel=Node("contentsPanel",new Rectangle(603,100,146,76));panel.Phantom=true;window.Children.Add(panel);
            for(int i=0;i<8;i++){var item=Node("item"+i,new Rectangle(606+i%4*35,104+i/4*35,35,35));item.IsItem=true;if(i==0){item.ItemAddress=0xF00;item.ItemId=42;}panel.Children.Add(item);}
            c=new ContainerSnapshot {Id=5,ItemId=2854,ItemInstance="D00",Instance="C00",Name="backpack",Capacity=8,TotalSize=1,Items=new[]{new ContainerItem {Slot=0,Id=42,Count=2,Instance="F00"}}};return root;
        }
        public static ContainerUiSnapshot Example() {
            ContainerSnapshot c;var root=Scene(out c);var result=ContainerUiMatcher.Match(root,new[]{c});result.Character="Testaufnahme";return result;
        }
        public static void Benchmark() {
            var memory=new Memory();var reader=new ClientUiReader(memory.Read,Memory.Image);reader.Read();
            int before=memory.ReadCalls;reader.Verify();
            Console.WriteLine("UI fixture / 2 widgets: "+(memory.ReadCalls-before)+" verification memory reads; "+memory.ReadCalls+" total reads; no game input.");
        }
        static void Shift(UiWidgetSnapshot n,int x,int y){n.Bounds.Offset(x,y);n.PaddingBounds.Offset(x,y);foreach(var child in n.Children)Shift(child,x,y);}
        static ContainerUiWindow Match(UiWidgetSnapshot root,ContainerSnapshot c){return ContainerUiMatcher.Match(root,new[]{c}).Windows[0];}
        public static void Run() {
            ContainerSnapshot bagFixture;var bagTree=Scene(out bagFixture);bagFixture.Items[0].Id=2854;bagFixture.Items[0].Container=true;bagTree.Children[0].Child("contentsPanel").Child("item0").ItemId=2854;
            var equipped=Node("slotBack",new Rectangle(40,40,35,35));equipped.IsItem=true;equipped.ItemId=2870;equipped.ItemAddress=0xA00;bagTree.Children.Add(equipped);
            var backpackUi=ContainerUiMatcher.Match(bagTree,new[]{bagFixture},id=>id==2854||id==2870);
            Check(backpackUi.BackpackItems.Count==3&&backpackUi.BackpackItems.Exists(i=>i.ParentWindow==5&&i.Slot==0)&&backpackUi.BackpackItems.Exists(i=>i.WidgetPath=="/root/slotBack"),"detects unopened nested and equipment backpacks plus open header icons");
            bagTree.Children.Add(Node("cover",equipped.Bounds));backpackUi=ContainerUiMatcher.Match(bagTree,new[]{bagFixture},id=>id==2854||id==2870);
            Check(!backpackUi.BackpackItems.Exists(i=>i.ItemId==2870),"obscured backpack items cannot be used as drag assignment targets");
            ContainerSnapshot c;var root=Scene(out c);var w=Match(root,c);
            Check(w.IdentityMatched && w.Slots[0].IdentityMatched && w.Slots[0].Visible && w.Slots[0].Unobstructed && w.Slots[1].ItemId==0,"links root container and occupied/empty UI slots by object identity");
            var recoveryRoot=Scene(out c);recoveryRoot.Children[0].Child("contentsPanel").Child("item7").ItemAddress=0xBAD;
            var recoveryUi=ContainerUiMatcher.Match(recoveryRoot,new[]{c});var recoveryWindow=recoveryUi.Windows[0];
            Check(!recoveryWindow.IdentityMatched&&recoveryWindow.HeaderIdentityMatched,"header identity remains available when an unrelated item slot disagrees");
            Check(BackpackRebuildPort.NavigationPoint(recoveryUi,c,-1,VerifiedClickKind.ContainerBack)==new Point(707,89),"sorter can use the verified back arrow despite an unrelated slot conflict");
            Check(BackpackRebuildPort.NavigationPoint(recoveryUi,c,0,VerifiedClickKind.ContainerOpen)==new Point(623,121),"sorter opens only an individually verified visible slot");
            bool blocked=false;try{BackpackRebuildPort.NavigationPoint(recoveryUi,c,7,VerifiedClickKind.ContainerOpen);}catch(BackpackNavigationUnavailableException){blocked=true;}Check(blocked,"the conflicting target slot itself remains blocked");
            recoveryRoot.Children[0].Child("contentsPanel").Visible=false;recoveryUi=ContainerUiMatcher.Match(recoveryRoot,new[]{c});
            Check(BackpackRebuildPort.NavigationPoint(recoveryUi,c,-1,VerifiedClickKind.ContainerBack)==new Point(707,89),"collapsed contents do not prevent returning through an unobstructed back arrow");
            root=Scene(out c);
            root.Children[0].Id="transientContainer5";w=Match(root,c);
            Check(w.IdentityMatched && w.Slots[0].Unobstructed && w.CloseUnobstructed,"temporary corpse window uses transientContainer plus the native index");
            root=Scene(out c);root.Children[0].Id="backpack_18012654850972_97237331045177";w=Match(root,c);
            Check(w.IdentityMatched && w.Bounds.Width>0 && w.Slots[0].Unobstructed,"session-specific container window ID resolves by exact native container item identity");
            root.Children[0].Id="transientContainer6";
            Check(!Match(root,c).IdentityMatched,"temporary window with the wrong index is not accepted");
            root.Children[0].Id="transientContainer5";root.Children[0].Child("containerItemWidget").ItemAddress++;
            Check(!Match(root,c).IdentityMatched,"temporary window still requires the exact container item object");
            root=Scene(out c);var duplicate=Scene(out c).Children[0];duplicate.Id="transientContainer5";root.Children.Add(duplicate);
            Check(!Match(root,c).IdentityMatched,"persistent and temporary aliases together are rejected as ambiguous");
            root=Scene(out c);
            Shift(root.Children[0],-180,90);w=Match(root,c);
            Check(w.Bounds.X==420 && w.Slots[0].Bounds.X==426 && w.Slots[0].Bounds.Y==194 && w.Slots[0].Unobstructed,"moved window uses fresh rectangles without any calibration coordinates");
            root=Scene(out c);var panel=root.Children[0].Child("contentsPanel");panel.Bounds=new Rectangle(603,100,146,40);panel.PaddingBounds=panel.Bounds;w=Match(root,c);
            Check(w.IdentityMatched && w.Slots[0].Visible && !w.Slots[4].Visible && !w.Slots[4].Unobstructed,"items below a shortened window remain known but cannot be treated as visible");
            foreach(var slot in panel.Children)Shift(slot,0,-35);w=Match(root,c);
            Check(!w.Slots[0].Visible && w.Slots[4].Visible,"scrolling changes which actual item rectangles are visible");
            root=Scene(out c);root.Children.Add(Node("modal",new Rectangle(580,60,210,150)));w=Match(root,c);
            Check(w.IdentityMatched && w.Slots[0].Visible && !w.Slots[0].Unobstructed,"a later non-phantom UI window blocks the slot hit test");
            root.Children[1].Phantom=true;w=Match(root,c);Check(w.Slots[0].Unobstructed,"phantom decoration does not hide the underlying slot");
            root=Scene(out c);root.Children[0].Visible=false;Check(!Match(root,c).IdentityMatched,"hidden container window is not matched");
            root=Scene(out c);root.Children[0].Child("containerItemWidget").ItemAddress++;
            Check(!Match(root,c).IdentityMatched,"same bag type with a different root object is rejected");
            root=Scene(out c);root.Children[0].Child("contentsPanel").Children[0].ItemAddress++;
            Check(!Match(root,c).IdentityMatched && !Match(root,c).Slots[0].IdentityMatched,"same item ID at wrong UI object cannot impersonate the source");
            root=Scene(out c);root.Children[0].Child("contentsPanel").Children[0].Virtual=true;Check(!Match(root,c).IdentityMatched,"virtual display item is not accepted as a container slot");
            root=Scene(out c);root.Children.Add(root.Children[0]);Check(!Match(root,c).IdentityMatched,"duplicate visible container IDs are ambiguous");
            root=Scene(out c);var copy=new ContainerSnapshot {Id=c.Id,Instance=c.Instance,ItemInstance=c.ItemInstance,ItemId=c.ItemId,Name=c.Name,Capacity=c.Capacity,TotalSize=c.TotalSize,Items=new[]{new ContainerItem {Slot=0,Id=42,Count=2,Instance="F00"}}};
            Check(ContainerUiMatcher.SameContainers(new[]{c},new[]{copy}),"matching container snapshots survive the UI read");copy.Items[0].Instance="F01";
            Check(!ContainerUiMatcher.SameContainers(new[]{c},new[]{copy}),"replacement during UI capture invalidates the combined snapshot");
            var m=new Memory();var reader=new ClientUiReader(m.Read,Memory.Image);var tree=reader.Read();int readCalls=m.ReadCalls;reader.Verify();
            Check(tree.Children.Count==1 && tree.Children[0].Id=="container5" && tree.Children[0].Bounds==new Rectangle(600,80,166,98),"native memory fixture decodes inclusive rectangles, parent and deque links");
            Check(m.ReadCalls-readCalls==5,"complete verification uses five object reads instead of seventeen separate field reads");
            int changedFields=0;
            foreach(var range in new[]{new[]{0,8},new[]{0x20,32},new[]{0x60,16},new[]{0x88,9},new[]{0xA8,8},new[]{0xE0,32},new[]{0x288,16}}) {
                for(int offset=range[0];offset<range[0]+range[1];offset++) {
                    m=new Memory();reader=new ClientUiReader(m.Read,Memory.Image);reader.Read();m.Flip(m.Child+offset);
                    bool rejected=false;try{reader.Verify();}catch(InvalidOperationException){rejected=true;}
                    if(!rejected)throw new Exception("Grouped UI verification missed field byte "+offset);
                    changedFields++;
                }
            }
            Check(changedFields==121,"every guarded header byte still rejects mutation after grouped reading");
            m=new Memory();reader=new ClientUiReader(m.Read,Memory.Image);reader.Read();m.Flip(m.Child+0x120);reader.Verify();
            Check(true,"unrelated bytes between guard fields do not cause false snapshot failures");
            m=new Memory();reader=new ClientUiReader(m.Read,Memory.Image);reader.Read();m.Long(0x206000,m.Root);
            Reject(delegate{reader.Verify();},"child-vector identity is still rechecked separately");
            m=new Memory();reader=new ClientUiReader(m.Read,Memory.Image);reader.Read();m.Int(m.Child+0x60,601);
            Reject(delegate {reader.Verify();},"a window moving after traversal invalidates the snapshot");
            m=new Memory();m.Long(m.Child+0xA8,0);Reject(delegate {new ClientUiReader(m.Read,Memory.Image).Read();},"detached child rejected");
            m=new Memory();m.Long(m.Root+0xF8,5000);Reject(delegate {new ClientUiReader(m.Read,Memory.Image).Read();},"oversized child list rejected before traversal");
            m=new Memory();m.Long(m.Child+0x30,300);Reject(delegate {new ClientUiReader(m.Read,Memory.Image).Read();},"oversized widget ID rejected");
            Check(!Native.VerifiedDragAvailable,"diagnostic UI detection never enables production dragging");
        }
        static void Reject(Action action,string text){bool failed=false;try{action();}catch(InvalidOperationException){failed=true;}Check(failed,text);}
        internal static void TradeReads(){
            var m=new Memory();
            m.Long(m.Child,Memory.Image+0xB730E8);
            m.Put(m.Child+0x298,new byte[0x270]);
            m.Long(m.Child+0x4E0,0x210000);
            m.Put(0x210000,new byte[0x48]);
            m.Long(0x210000,Memory.Image+0xB66140);
            m.Int(0x210040,2854);
            var point=new Point(620,100);
            var reader=new ClientUiReader(m.Read,Memory.Image);
            var outside=reader.Read(new[]{Point.Empty});
            reader.Verify();
            int filtered=m.ReadCalls;
            reader=new ClientUiReader(m.Read,Memory.Image);
            var inside=reader.Read(new[]{point});
            reader.Verify();
            Check(outside.Hit(point).IsItem&&outside.Hit(point).ItemAddress==0&&inside.Hit(point).ItemId==2854&&m.ReadCalls>2*filtered,"trade keeps hit testing with fewer reads outside active slots");
            int before=m.ReadCalls;
            Check(ClientUiReader.SameSlot(inside.Hit(point),m.Read)&&m.ReadCalls==before+1,"monitor samples a slot in one read");
            m.Long(m.Child+0x4E0,0);
            Check(!ClientUiReader.SameSlot(inside.Hit(point),m.Read),"monitor signals source departure");
            m.Long(m.Child+0x4E0,0x210000);
            m.Flip(0x210040);
            bool detected=false;
            try{reader.Verify();}catch(UiSnapshotChangedException){detected=true;}
            Check(detected,"trade detects changing target item");
        }
        sealed class Memory {
            public const long Image=0x140000000;
            public long Root=0x200000,Child=0x202000;
            public int ReadCalls;
            public void Flip(long p){bytes[p]^=1;}
            readonly Dictionary<long,byte> bytes=new Dictionary<long,byte>();
            public void Put(long p,byte[] b){for(int i=0;i<b.Length;i++)bytes[p+i]=b[i];}
            public void Long(long p,long v){Put(p,BitConverter.GetBytes(v));}
            public void Int(long p,int v){Put(p,BitConverter.GetBytes(v));}
            void Node(long address,string id,long parent,Rectangle r){Put(address,new byte[0x298]);Long(address,Image+0xB7F608);Put(address+32,Encoding.ASCII.GetBytes(id));Long(address+48,id.Length);Long(address+56,15);Long(address+0xA8,parent);Int(address+0x60,r.X);Int(address+0x64,r.Y);Int(address+0x68,r.Right-1);Int(address+0x6C,r.Bottom-1);Put(address+0x89,new byte[]{1,1});}
            public Memory(){Node(Root,"root",0,new Rectangle(0,0,800,600));Node(Child,"container5",Root,new Rectangle(600,80,166,98));Long(Image+0xF00610,Root);Long(Root+0xE0,0x205000);Long(Root+0xE8,8);Long(Root+0xF8,1);Long(0x205000,0x206000);Long(0x206000,Child);}
            public byte[] Read(long p,int n){ReadCalls++;var b=new byte[n];for(int i=0;i<n;i++)if(!bytes.TryGetValue(p+i,out b[i]))throw new InvalidOperationException("Fixture unmapped address");return b;}
        }
    }
}
