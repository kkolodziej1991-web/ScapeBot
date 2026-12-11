using System;
using System.Drawing;
using System.Threading;

namespace LuaActions {
    // Only container transactions can obtain this separate drag path. Ordinary
    // ground/inventory drags remain disabled in Native.Drag.
    internal interface IVerifiedContainerDragSink {
        bool DragContainer(Point from,Point to,ContainerDragCheck guard,Func<bool> validate,CancellationToken token);
    }
    internal interface IVerifiedContainerScrollSink {void ScrollContainer(Point point,int delta,Action verify,CancellationToken token);}
    internal interface IContainerTransactionSink { void Bind(ContainerSnapshot source,ContainerSnapshot destination); }
    internal interface IContainerSourceRebindSink { void RebindSource(int previousId,ContainerSnapshot source); }
    internal interface IContainerParentNavigation { void ReturnToParent(CancellationToken token); }
    internal interface IContainerCleanupSink {void CloseOwnedSource(CancellationToken token);}
    internal interface IContainerSlotInput {
        void OpenChild(int slot,CancellationToken token);
        void UseItem(int slot,int itemId,string instance,Func<bool> validate,CancellationToken token);
        void CloseSource(CancellationToken token);
        bool Transfer(int sourceSlot,int destinationSlot,Func<bool> validate,CancellationToken token,out Point from,out Point to);
    }
    internal sealed class ContainerDragCheck {
        readonly Func<ContainerUiSnapshot> read;readonly LootOptions config;
        readonly ContainerSnapshot source,destination;readonly Point from,to;
        readonly int sourceSlot,destinationSlot;
        readonly bool alchemyInsertion;
        readonly EmptyBackpackDropCheck emptyBackpackDrop;
        readonly GroundContainerInsertCheck groundInsert;
        public ContainerDragCheck(Func<ContainerUiSnapshot> read,LootOptions config,ContainerSnapshot source,ContainerSnapshot destination,Point from,Point to,int sourceSlot=-1,int destinationSlot=-1,bool alchemyInsertion=false,EmptyBackpackDropCheck emptyBackpackDrop=null,GroundContainerInsertCheck groundInsert=null) {
            this.read=read;this.config=config;this.source=source;this.destination=destination;this.from=from;this.to=to;
            this.sourceSlot=sourceSlot;this.destinationSlot=destinationSlot;
            this.alchemyInsertion=alchemyInsertion;
            this.emptyBackpackDrop=emptyBackpackDrop;
            this.groundInsert=groundInsert;
        }
        internal static ContainerUiWindow Window(ContainerUiSnapshot snapshot,ContainerSnapshot expected,bool contentsMayChange=false,bool headerOnly=false) {
            if(expected==null)throw new InvalidOperationException("Loot-Test: Container fehlt.");
            foreach(var w in snapshot.Windows)if(w.Container.Id==expected.Id) {
                if(!w.IdentityMatched&&!(headerOnly&&w.HeaderIdentityMatched))
                    throw new InvalidOperationException("Loot: Window "+expected.Id+" ("+expected.Name+") is assigned but not visible or clickable: "+w.Status+". Expand it in the client or switch to the active sidebar.");
                var current=w.Container;
                bool sameRoot=!String.IsNullOrEmpty(expected.Instance)&&!String.IsNullOrEmpty(expected.ItemInstance)&&expected.Instance==current.Instance&&expected.ItemInstance==current.ItemInstance&&expected.ItemId==current.ItemId&&expected.Name==current.Name&&expected.FirstIndex==current.FirstIndex&&expected.HasPages==current.HasPages&&expected.Capacity==current.Capacity;
                if(contentsMayChange ? !sameRoot : !ContainerUiMatcher.SameContainers(new[]{expected},new[]{current}))
                    throw new InvalidOperationException("Loot: Window "+expected.Id+" ("+expected.Name+") or its contents changed between reads.");
                return w;
            }
            throw new InvalidOperationException("Loot: Window "+expected.Id+" is not visible.");
        }
        internal static ContainerUiSlot Slot(ContainerUiWindow window,LootGrid grid,Point point) {
            foreach(var slot in window.Slots)if(slot.Slot<grid.Columns*grid.Rows && grid.Slot(slot.Slot)==point) {
                // Require the saved point inside the central part of the exact
                // intended slot, not merely somewhere inside the same window.
                var centre=slot.Bounds;centre.Inflate(-5,-5);
                if(!slot.IdentityMatched || !slot.Visible || !slot.Unobstructed || !centre.Contains(point))
                    throw new InvalidOperationException("Loot: Klickpunkt fuer Window "+window.Container.Id+", slot "+(slot.Slot+1)+" passt nicht oder ist verdeckt. Klickpunkte/Zeilen pruefen.");
                return slot;
            }
            throw new InvalidOperationException("Loot: Punkt gehoert nicht zum definierten Itemraster.");
        }
        internal static ContainerUiSlot ActualSlot(ContainerUiWindow window,int index,Point? expected=null) {
            ContainerUiSlot found=null;
            foreach(var slot in window.Slots)if(slot.Slot==index){if(found!=null)throw new InvalidOperationException("Loot: Doppelter Item-Platz.");found=slot;}
            if(found==null || !found.IdentityMatched || !found.Visible || !found.Unobstructed || found.Bounds.Width<12 || found.Bounds.Height<12)
                throw new InvalidOperationException("Loot: Window "+window.Container.Id+", slot "+(index+1)+" is hidden or covered. Expand the window or scroll up.");
            var centre=new Point(found.Bounds.X+found.Bounds.Width/2,found.Bounds.Y+found.Bounds.Height/2);
            if(expected.HasValue && expected.Value!=centre)throw new InvalidOperationException("Loot: Item-Platz hat sich waehrend des Ziehens verschoben.");
            return found;
        }
        internal static Point Centre(Rectangle r){return new Point(r.X+r.Width/2,r.Y+r.Height/2);}
        public bool Verify() {
            if(groundInsert!=null)return groundInsert.Verify();
            if(emptyBackpackDrop!=null)return emptyBackpackDrop.Verify();
            var snapshot=read();
            if(snapshot.ClientBounds.Size!=new Size(config.Width,config.Height))throw new InvalidOperationException("Loot: game window size changed.");
            if(source==null || destination==null || source.Id!=config.CorpseContainerId || destination.Id!=config.DestinationContainerId || source.Id==destination.Id || destination.ItemId!=config.DestinationBagType)
                throw new InvalidOperationException("Loot: corpse and destination windows do not match their assignments.");
            var a=config.AutomaticSlots ? ActualSlot(Window(snapshot,source),sourceSlot,from) : Slot(Window(snapshot,source),config.CorpseGrid,from);
            var b=config.AutomaticSlots ? ActualSlot(Window(snapshot,destination),destinationSlot,to) : Slot(Window(snapshot,destination),config.BagGrid,to);
            if(alchemyInsertion){if(!config.AutomaticSlots||destination.ItemId!=24364||destination.Name!="alchemy table"||destination.Capacity!=12||destination.Items.Length>=12||a.ItemId==0||source.Items[sourceSlot].Container)throw new InvalidOperationException("Alchemy insertion target or rune source is invalid.");foreach(var item in destination.Items)if(item.Id!=a.ItemId||item.Container)throw new InvalidOperationException("Alchemy table contains a different rune type.");if(b.ItemId!=0&&b.ItemId!=a.ItemId)throw new InvalidOperationException("Alchemy drop slot changed.");}
            else if(a.ItemId==0 || b.ItemId!=0 || b.Slot!=destination.Items.Length)throw new InvalidOperationException("Loot: source is empty or destination slot is occupied.");
            return true;
        }
    }
    // Short-lived guard for the selective looter; movement and healing keep
    // using the original sink and do not perform UI-tree scans.
    internal sealed class ContainerLootSink : IWindowActionSink,IItemDragSink,ILootClickSink,IContainerTransactionSink,IContainerParentNavigation,IContainerSlotInput,IContainerSourceRebindSink,IContainerCleanupSink {
        readonly IWindowActionSink inner;readonly Func<ContainerUiSnapshot> read;readonly LootOptions config;
        ContainerSnapshot source,destination;
        public void RebindSource(int previousId,ContainerSnapshot opened) {
            if(!config.AutomaticSlots || config.CorpseContainerId!=previousId || opened==null || opened.Id==config.DestinationContainerId)
                throw new InvalidOperationException("Loot: changed corpse window does not match the active assignment.");
            config.CorpseContainerId=opened.Id;
        }
        public ContainerLootSink(IWindowActionSink inner,Func<ContainerUiSnapshot> read,LootOptions config){this.inner=inner;this.read=read;this.config=config.Copy();if(config.AutomaticSlots){this.config.Width=inner.ClientSize.Width;this.config.Height=inner.ClientSize.Height;}}
        public bool CanDrag {get{return inner is IVerifiedContainerDragSink;}}
        public Size ClientSize {get{return inner.ClientSize;}}
        public void Check(){inner.Check();}
        public bool TryCancelWalk(){return inner.TryCancelWalk();}
        public void Key(string key,int hold,CancellationToken token){throw new InvalidOperationException("Container looter cannot send hotkeys.");}
        public void Bind(ContainerSnapshot source,ContainerSnapshot destination){
            this.source=source;this.destination=destination;
            if(destination!=null && destination.ItemId==config.DestinationBagType && destination.Id!=config.CorpseContainerId &&
                (String.IsNullOrWhiteSpace(config.DestinationBagName) || String.Equals(config.DestinationBagName.Trim(),(destination.Name??"").Trim(),StringComparison.OrdinalIgnoreCase)))
                config.DestinationContainerId=destination.Id;
        }
        void ClickChecked(Func<Point> resolve,VerifiedClickKind kind,CancellationToken token) {
            Check();token.ThrowIfCancellationRequested();
            Func<Point> checkedResolve=delegate {
                try {return resolve();}
                catch(InvalidOperationException e) {throw new InputTargetChangedException(e.Message,e);}
            };
            var point=checkedResolve();
            VerifiedInput.Send(inner,point,kind,delegate {
                if(checkedResolve()!=point)throw new InputTargetChangedException("Loot: Klickziel hat sich vor dem Klick verschoben; neu einlesen.",null);
            },token);
        }
        ContainerUiWindow ReadSourceWindow(bool requireDestination=true,bool contentsMayChange=false) {
            if(source==null || source.Id!=config.CorpseContainerId || requireDestination && (destination==null || destination.Id!=config.DestinationContainerId || source.Id==destination.Id || destination.ItemId!=config.DestinationBagType))
                throw new InvalidOperationException("Loot: corpse and destination windows do not match their assignments.");
            var snapshot=read();
            if(snapshot.ClientBounds.Size!=new Size(config.Width,config.Height))throw new InvalidOperationException("Loot: game window size changed.");
            if(requireDestination)ContainerDragCheck.Window(snapshot,destination);return ContainerDragCheck.Window(snapshot,source,contentsMayChange);
        }
        public void CloseSource(CancellationToken token) {
            CloseSourceChecked(token,false);
        }
        public void CloseOwnedSource(CancellationToken token) {
            CloseSourceChecked(token,true);
        }
        void CloseSourceChecked(CancellationToken token,bool cleanup) {
            ClickChecked(delegate {
                var w=ReadSourceWindow(false,cleanup);
                if(!w.CloseUnobstructed || w.CloseBounds.Width<=0 || w.CloseBounds.Height<=0 || !w.Bounds.Contains(w.CloseBounds))throw new InvalidOperationException("Loot: corpse close button is covered or unassigned.");
                return ContainerDragCheck.Centre(w.CloseBounds);
            },VerifiedClickKind.ContainerClose,token);
        }
        public void OpenChild(int slot,CancellationToken token) {
            OpenChild(slot,delegate {return true;},token);
        }
        public void OpenChild(int slot,Func<bool> validate,CancellationToken token) {
            OpenChildChecked(slot,validate,token,true);
        }
        internal void OpenSourceChild(int slot,Func<bool> validate,CancellationToken token) {
            OpenChildChecked(slot,validate,token,false);
        }
        void OpenChildChecked(int slot,Func<bool> validate,CancellationToken token,bool requireDestination) {
            ClickChecked(delegate {
                if(!validate())throw new InputTargetChangedException("Container opening deferred: player state changed.",null);
                var w=ReadSourceWindow(requireDestination);var item=ContainerDragCheck.ActualSlot(w,slot);
                if(slot<0 || slot>=source.Items.Length || !source.Items[slot].Container || item.ItemId!=source.Items[slot].Id)throw new InvalidOperationException("Loot: Untertaschenplatz passt nicht zum Inhalt.");
                return ContainerDragCheck.Centre(item.Bounds);
            },VerifiedClickKind.ContainerOpen,token);
        }
        public void UseItem(int slot,int itemId,string instance,Func<bool> validate,CancellationToken token) {
            Check();token.ThrowIfCancellationRequested();
            var first=ReadSourceWindow();var firstSlot=ContainerDragCheck.ActualSlot(first,slot);
            ContainerItem expected=null;foreach(var item in source.Items)if(item.Slot==slot){if(expected!=null)throw new InvalidOperationException("Loot-Food: doppelter Quellplatz.");expected=item;}
            if(expected==null || expected.Id!=itemId || expected.Instance!=instance || expected.Container || firstSlot.ItemId!=itemId || !validate())
                throw new InvalidOperationException("Loot food: item slot or state changed.");
            var point=ContainerDragCheck.Centre(firstSlot.Bounds);
            VerifiedInput.Send(inner,point,VerifiedClickKind.FoodUse,delegate {
                try {
                    var live=ReadSourceWindow();ContainerUiSlot liveSlot=null;
                    foreach(var candidate in live.Slots)if(candidate.Slot==slot){if(liveSlot!=null)throw new InvalidOperationException("Doppelter Item-Platz.");liveSlot=candidate;}
                    // Hovering food may display a tooltip over the slot. The
                    // initial read required an unobstructed slot; immediately
                    // before mouse-down retain identity, visibility and exact
                    // geometry while allowing only that transient hover layer.
                    if(liveSlot==null || !liveSlot.IdentityMatched || !liveSlot.Visible || liveSlot.ItemId!=itemId || liveSlot.Bounds.Width<12 || liveSlot.Bounds.Height<12 || ContainerDragCheck.Centre(liveSlot.Bounds)!=point || !validate())
                        throw new InvalidOperationException("Item slot is no longer visible or has moved.");
                    ContainerItem current=null;foreach(var item in live.Container.Items)if(item.Slot==slot){if(current!=null)throw new InvalidOperationException("Doppelter Containerplatz.");current=item;}
                    if(current==null || current.Id!=itemId || current.Instance!=instance || current.Container)throw new InvalidOperationException("Item changed before the right-click.");
                }
                catch(InputTargetChangedException){throw;}
                catch(InvalidOperationException e){throw new InputTargetChangedException("Loot-Food: "+e.Message,e);}
            },token);
        }
        public bool Transfer(int sourceSlot,int destinationSlot,Func<bool> validate,CancellationToken token,out Point from,out Point to) {
            return TransferSlot(sourceSlot,destinationSlot,validate,token,out from,out to,false);
        }
        internal bool TransferAlchemy(int sourceSlot,int destinationSlot,Func<bool> validate,CancellationToken token,out Point from,out Point to){return TransferSlot(sourceSlot,destinationSlot,validate,token,out from,out to,true);}
        bool TransferSlot(int sourceSlot,int destinationSlot,Func<bool> validate,CancellationToken token,out Point from,out Point to,bool alchemyInsertion) {
            Check();token.ThrowIfCancellationRequested();from=to=Point.Empty;
            var verified=inner as IVerifiedContainerDragSink;if(verified==null)return false;
            if(source==null || destination==null || source.Id!=config.CorpseContainerId || destination.Id!=config.DestinationContainerId || source.Id==destination.Id || destination.ItemId!=config.DestinationBagType || !alchemyInsertion&&destinationSlot!=destination.Items.Length)
                throw new InvalidOperationException("Loot: window assignment or free destination slot changed.");
            var snapshot=read();if(snapshot.ClientBounds.Size!=ClientSize)throw new InvalidOperationException("Loot: client size changed.");
            from=ContainerDragCheck.Centre(ContainerDragCheck.ActualSlot(ContainerDragCheck.Window(snapshot,source),sourceSlot).Bounds);
            to=ContainerDragCheck.Centre(ContainerDragCheck.ActualSlot(ContainerDragCheck.Window(snapshot,destination),destinationSlot).Bounds);
            return verified.DragContainer(from,to,new ContainerDragCheck(read,config,source,destination,from,to,sourceSlot,destinationSlot,alchemyInsertion),validate,token);
        }
        public void ReturnToParent(CancellationToken token) {
            ReturnChecked(token,true);
        }
        internal void ReturnSourceToParent(CancellationToken token){ReturnChecked(token,false);}
        void ReturnChecked(CancellationToken token,bool requireDestination) {
            ClickChecked(delegate {
                var w=ReadSourceWindow(requireDestination);var button=w.BackBounds;
                if(!w.BackUnobstructed || button.Width<=0 || button.Height<=0 || !w.Bounds.Contains(button))
                    throw new InvalidOperationException("Loot: back button in corpse window "+config.CorpseContainerId+" is missing or covered. Open nested bags in the same window.");
                return ContainerDragCheck.Centre(button);
            },VerifiedClickKind.ContainerBack,token);
        }
        public void Click(int x,int y,string button,CancellationToken token) {
            var point=new Point(x,y);VerifiedClickKind kind;
            if(button=="right")kind=VerifiedClickKind.ContainerOpen;
            else if(button=="left" && point==new Point(config.CloseX,config.CloseY))kind=VerifiedClickKind.ContainerClose;
            else if(button=="left" && point==new Point(config.ParentX,config.ParentY))kind=VerifiedClickKind.ContainerBack;
            else throw new InvalidOperationException("Loot: Unbekannter Close-/Zurueck-Punkt.");
            ClickChecked(delegate {
                var w=ReadSourceWindow();
                if(kind==VerifiedClickKind.ContainerOpen) {
                    if(ContainerDragCheck.Slot(w,config.CorpseGrid,point).ItemId==0)throw new InvalidOperationException("Loot: Untertaschenplatz ist leer.");
                } else {
                    var bounds=kind==VerifiedClickKind.ContainerClose ? w.CloseBounds : w.BackBounds;
                    bool clear=kind==VerifiedClickKind.ContainerClose ? w.CloseUnobstructed : w.BackUnobstructed;
                    if(!clear || !w.Bounds.Contains(bounds) || !bounds.Contains(point))throw new InvalidOperationException("Loot: close/back point does not match the assigned corpse window.");
                }
                return point;
            },kind,token);
        }
        public void LootClick(int x,int y,CancellationToken token){Click(x,y,"right",token);}
        public bool Drag(int x,int y,int tx,int ty,Func<bool> validate,CancellationToken token) {
            if(config.AutomaticSlots)throw new InvalidOperationException("Automatic loot requires an explicit source and destination slot.");
            var verified=inner as IVerifiedContainerDragSink;if(verified==null)return false;
            var from=new Point(x,y);var to=new Point(tx,ty);
            return verified.DragContainer(from,to,new ContainerDragCheck(read,config,source,destination,from,to),validate,token);
        }
    }
    internal sealed class GroundContainerInsertCheck {
        readonly Func<ContainerUiSnapshot> ui;readonly Func<UiWidgetSnapshot> map;readonly Func<TileSnapshot> tile;readonly Size size;readonly Point from,to;readonly TileItem expected;readonly ContainerSnapshot destination;readonly int slot;
        public GroundContainerInsertCheck(Func<ContainerUiSnapshot> ui,Func<UiWidgetSnapshot> map,Func<TileSnapshot> tile,Size size,Point from,Point to,TileItem expected,ContainerSnapshot destination,int slot){this.ui=ui;this.map=map;this.tile=tile;this.size=size;this.from=from;this.to=to;this.expected=expected;this.destination=destination;this.slot=slot;}
        public bool Verify(){
            var root=map();var game=ClientUiTargets.GameMap(root,size);if(!game.PaddingBounds.Contains(from)||root.Hit(from)!=game)throw new InvalidOperationException("Ground collection source is outside the map or covered.");
            if(expected!=null){var current=Array.Find(tile().Items,item=>item.DragTop);if(current==null||current.Id!=expected.Id||current.Instance!=expected.Instance)throw new InvalidOperationException("Ground collection item changed or is no longer accessible.");}
            var snapshot=ui();if(snapshot.ClientBounds.Size!=size)throw new InvalidOperationException("Client size changed during collection.");var target=ContainerDragCheck.ActualSlot(ContainerDragCheck.Window(snapshot,destination),slot,to);
            if(slot!=destination.Items.Length||slot>=destination.Capacity||target.ItemId!=0||destination.FirstIndex!=0||destination.TotalSize>destination.Items.Length)throw new InvalidOperationException("Collection destination is not a free append slot.");return true;
        }
    }
}
