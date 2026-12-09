using System;
using System.Drawing;
using System.Collections.Generic;
using System.Threading;
namespace LuaActions {
    internal static class VialSellingTests {
        sealed class Sink:IActionSink,IVerifiedClickSink {
            public Action<Point> Press;public Action Before;public int Sales,Quantity;public bool CanVerifyClicks {get{return true;}}
            public void Check(){}public void Key(string k,int h,CancellationToken t){throw new Exception("Unexpected key");}public void Click(int x,int y,string b,CancellationToken t){throw new Exception("Unverified click");}
            public void ClickVerified(Point p,VerifiedClickKind kind,Action verify,CancellationToken token){token.ThrowIfCancellationRequested();if(kind!=VerifiedClickKind.NpcTrade)throw new Exception("Wrong trade input kind");if(Before!=null)Before();verify();Press(p);}
        }
        static UiWidgetSnapshot Widget(UiWidgetSnapshot parent,string id,int x,int y,int width=60,int height=20){var w=new UiWidgetSnapshot {Address=x*100+y,Id=id,Bounds=new Rectangle(x,y,width,height),PaddingBounds=new Rectangle(x,y,width,height),Visible=true,Enabled=true};parent.Children.Add(w);return w;}
        static void Check(bool ok,string message){if(!ok)throw new Exception(message);Console.WriteLine("PASS: vial selling "+message);}
        static bool Reject(Action action){try{action();return false;}catch(InvalidOperationException){return true;}catch(OperationCanceledException){return true;}}
        public static void Run(){
            BuyingTests();
            HoveredFillTests();
            foreach(string stage in new[]{"success","empty","pull","sell","remaining","stop"}){
                var events=new List<string>();using(var cancel=new CancellationTokenSource()){
                    Action pull=delegate{events.Add("pull");if(stage=="pull")throw new InvalidOperationException("failed pull");};
                    Func<int> sell=delegate{events.Add("sell");if(stage=="sell")throw new InvalidOperationException("unconfirmed sale");if(stage=="stop")cancel.Cancel();return stage=="remaining"?1:0;};
                    Action store=delegate{events.Add("store");};
                    if(stage=="success"||stage=="empty"){
                        bool done=VialBatchSale.Run(pull,delegate{return stage!="empty";},sell,store,cancel.Token);
                        Check(done==(stage=="success")&&String.Join(",",events.ToArray())==(done?"pull,sell,store":"pull"),"combined batch preserves stage order and skips selling when no stock was pulled");
                    }else Check(Reject(delegate{VialBatchSale.Run(pull,delegate{return true;},sell,store,cancel.Token);})&&!events.Contains("store"),"combined batch never deposits after "+stage+" interrupts the workflow");
                }
            }
            var hidden=new VialTradeView();hidden.ReadSelection(new UiWidgetSnapshot {Id="infoBox",Visible=false},delegate{throw new Exception("Hidden selection fields must not be read");});
            Check(hidden.SelectedId==0&&hidden.Owned==-1&&hidden.Quantity==null,"an unselected trade panel can be read without missing item-detail fields");
            var cleared=new VialTradeView {SelectedId=0,Row=null,Money=105};
            Check(VialSelling.FinalSale(cleared,1,1,100,5)&&!VialSelling.FinalSale(cleared,2,1,100,5)&&!VialSelling.FinalSale(cleared,1,1,100,4),"cleared selection confirms only a complete final sale with the exact expected gold increase");
            foreach(string scenario in new[]{"normal","buy","clear"}){
                bool change=scenario=="buy",clear=scenario=="clear";int initial=clear?1:245;
                var root=new UiWidgetSnapshot {Address=1,Id="root",Bounds=new Rectangle(0,0,500,500),PaddingBounds=new Rectangle(0,0,500,500),Visible=true,Enabled=true};
                var window=Widget(root,"npcWindow",10,10,400,400);var row=Widget(window,"vial",20,50);var trade=Widget(window,"tradeButton",200,200);var qty=Widget(window,"quantityScroll",20,200,100,20);Widget(qty,"incrementButton",107,200,13,20);
                var all=Widget(window,"sellAllButton",280,200);var tab=Widget(window,"sellTab",100,20);
                var view=new VialTradeView {Root=root,Window=window,Row=row,Trade=trade,SellTab=tab,SelectedId=0,SelectedName="",TradeText="Sell",Owned=-1};
                bool selected=false;
                var sink=new Sink();sink.Press=delegate(Point p){if(all.Bounds.Contains(p))throw new Exception("All item types must never be sold");if(row.Bounds.Contains(p)){selected=true;view.SelectedId=2874;view.SelectedName="vial";view.Owned=initial;view.Quantity=qty;view.Amount=Math.Min(100,initial);view.UnitPrice=5;view.Money=100;}else if(trade.Bounds.Contains(p)){if(!selected)throw new Exception("Vial must be selected first");sink.Sales++;view.Owned=Math.Max(0,view.Owned-100);if(clear){view.SelectedId=0;view.Row=null;view.Owned=-1;view.Money=105;}}else if(qty.Bounds.Contains(p))sink.Quantity++;};
                if(change)sink.Before=delegate{if(sink.Quantity>0)view.TradeText="Buy";};
                var session=new VialSelling(delegate{return view;},sink,new HashSet<int>{2874});
                if(change)Check(Reject(delegate{session.Sell(CancellationToken.None);})&&sink.Sales==0,"changing to Buy between checks prevents every sale");
                else {var result=session.Sell(CancellationToken.None);Check(sink.Sales==(clear?1:3)&&sink.Quantity==(clear?0:3)&&session.Remaining==0&&result.Contains(initial.ToString()),clear?"last-vial selection reset completes selling so the combined workflow can store the batch":"sells only selected empty vials in bounded batches and never clicks All");}
                view.TradeText="Sell";view.SelectedId=999;view.Owned=1;view.Row=null;sink.Before=null;int before=sink.Sales;
                Check(Reject(delegate{session.Sell(CancellationToken.None);})&&sink.Sales==before,"a missing vial entry cannot sell another item");
                using(var cancel=new CancellationTokenSource()){cancel.Cancel();Check(Reject(delegate{session.Sell(cancel.Token);})&&sink.Sales==before,"Stop prevents trade input");}
            }
        }
        static void BuyingTests(){
            Check(VialTradeView.EmptyName("vial")&&!VialTradeView.EmptyName("vial of water")&&!VialTradeView.EmptyName("vial of blood"),"Buy entry recognition distinguishes empty vials from fluids sharing the same item ID");
            foreach(int count in new[]{20,100,140}){
                var root=new UiWidgetSnapshot {Address=1,Bounds=new Rectangle(0,0,500,500),PaddingBounds=new Rectangle(0,0,500,500),Visible=true,Enabled=true};
                var window=Widget(root,"npcWindow",10,10,400,400);var row=Widget(window,"vial",20,50);var trade=Widget(window,"tradeButton",200,200);var qty=Widget(window,"quantityScroll",20,200,100,20);
                var dec=Widget(qty,"decrementButton",20,200,13,20);var inc=Widget(qty,"incrementButton",107,200,13,20);
                var view=new VialTradeView {Root=root,Window=window,Row=row,Trade=trade,Quantity=qty,TradeText="Buy",Money=10000,SelectedId=0,SelectedName="",Owned=100,Amount=1,UnitPrice=4};
                int purchased=0;var sink=new Sink();
                sink.Press=delegate(Point p){if(row.Bounds.Contains(p)){view.SelectedId=2874;view.SelectedName="vial";}else if(trade.Bounds.Contains(p)){purchased+=view.Amount;view.Money-=view.Amount*4;sink.Sales++;}else if(dec.Bounds.Contains(p))view.Amount--;else if(inc.Bounds.Contains(p))view.Amount++;else if(qty.Bounds.Contains(p))view.Amount=100;else throw new Exception("Unexpected purchase target");};
                var buyer=new VialBuying(delegate{return view;},sink,new HashSet<int>{2874});var result=buyer.Buy(count,CancellationToken.None);
                Check(purchased==count&&buyer.Remaining==0&&view.Money==10000-count*4&&result.Contains(count.ToString()),"buys exactly "+count+" vials with verified gold changes and bounded quantity adjustment");
                int before=sink.Sales;view.Money=0;
                Check(Reject(delegate{buyer.Buy(20,CancellationToken.None);})&&sink.Sales==before,"insufficient gold prevents a Buy click and retains the batch");
                using(var stop=new CancellationTokenSource()){stop.Cancel();Check(Reject(delegate{buyer.Buy(20,stop.Token);})&&sink.Sales==before,"Stop prevents purchase input");}
                view.Money=10000;sink.Sales=0;purchased=0;
                buyer.BuyMaximumSix(CancellationToken.None);
                Check(sink.Sales==6&&purchased==600&&view.Money==7600,"hovered fill buys the NPC maximum six times and verifies payment each time");
                view.Money=0;before=sink.Sales;
                Check(Reject(delegate{buyer.BuyMaximumSix(CancellationToken.None);})&&sink.Sales==before,"six-purchase mode stops before an unaffordable purchase");
            }
        }
        sealed class SwapSink:IBackpackSwapSink {
            public ContainerUiBagItem A,B;public Action Before;public int Moves;
            public bool Swap(Point from,Point to,Func<bool> verify,CancellationToken token){token.ThrowIfCancellationRequested();if(Before!=null)Before();verify();Moves++;string instance=A.Instance;A.Instance=B.Instance;B.Instance=instance;int id=A.ItemId;A.ItemId=B.ItemId;B.ItemId=id;return true;}
        }
        static void HoveredFillTests(){
            Check(VialPackingForm.ValidFillKey(System.Windows.Forms.Keys.F11)&&VialPackingForm.ValidFillKey(System.Windows.Forms.Keys.Control|System.Windows.Forms.Keys.F12)&&!VialPackingForm.ValidFillKey(System.Windows.Forms.Keys.F8)&&!VialPackingForm.ValidFillKey(System.Windows.Forms.Keys.ControlKey),"fill shortcut accepts configurable combinations while reserving emergency Stop and rejecting modifier-only keys");
            var ui=new ContainerUiSnapshot();
            var selected=new ContainerUiBagItem {ItemId=2854,Instance="target",ParentWindow=3,Slot=0,WidgetPath="/root/storage/item0",Bounds=new Rectangle(10,10,32,32)};
            var equipped=new ContainerUiBagItem {ItemId=2854,Instance="original",WidgetPath="/root/inventory/slot3",Bounds=new Rectangle(100,10,32,32)};
            ui.BackpackItems.Add(selected);ui.BackpackItems.Add(equipped);
            var sink=new SwapSink {A=selected,B=equipped};var fill=new HoveredBackpackFill(delegate{return ui;},sink);
            fill.Equip(new Point(20,20),CancellationToken.None);
            Check(fill.NeedsReturn&&equipped.Instance=="target"&&selected.Instance=="original","hovered backpack swaps into equipment while retaining its original location");
            fill.Return(CancellationToken.None);
            Check(!fill.NeedsReturn&&equipped.Instance=="original"&&selected.Instance=="target"&&sink.Moves==2,"reverse swap restores both backpacks even when they share an item type");
            sink.Before=delegate{selected.Instance="changed";};
            Check(Reject(delegate{fill.Equip(new Point(20,20),CancellationToken.None);})&&sink.Moves==2,"changed backpack identity blocks the drag before input");
            selected.Instance="target";equipped.Instance="0";equipped.ItemId=0;sink.Before=null;sink.Moves=0;
            fill=new HoveredBackpackFill(delegate{
                ui.BackpackItems.Clear();ui.EmptyBackpackSlots.Clear();
                selected.Slot=selected.ItemId==0?1:0;selected.WidgetPath="/root/storage/item"+selected.Slot;
                foreach(var location in new[]{selected,equipped})if(location.ItemId==0)ui.EmptyBackpackSlots.Add(location);else ui.BackpackItems.Add(location);
                var sibling=new ContainerItem {Id=3031,Count=1,Slot=selected.ItemId==0?0:1,Instance="sibling"};
                var contents=selected.ItemId==0?new[]{sibling}:new[]{new ContainerItem {Id=2854,Count=1,Slot=0,Instance=selected.Instance,Container=true},sibling};
                ui.Windows.Clear();ui.Windows.Add(new ContainerUiWindow {IdentityMatched=true,Container=new ContainerSnapshot {Id=3,ItemId=2854,Name="storage",Instance="window",ItemInstance="parent",Capacity=20,TotalSize=contents.Length,Items=contents}});
                return ui;
            },sink);
            fill.Equip(new Point(20,20),CancellationToken.None);
            Check(equipped.Instance=="target"&&selected.Instance=="0"&&fill.NeedsReturn,"an empty equipment slot accepts the hovered backpack");
            fill.Return(CancellationToken.None);
            Check(equipped.Instance=="0"&&selected.Instance=="target"&&!fill.NeedsReturn&&sink.Moves==2,"return restores the source backpack and leaves originally empty equipment empty");
        }
    }
}
