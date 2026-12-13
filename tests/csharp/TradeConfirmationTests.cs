using System;
using System.Drawing;
using System.Threading;

namespace LuaActions {
    internal static class TradeConfirmationTests {
        sealed class Workflow : ITradeMacroPort,ITradeContainerNavigation,ITradeConfirmedPort {
            public Size Size {get{return new Size(800,600);}}
            public bool DragMayHaveStarted {get;private set;}
            public int Completed,Transactions,Opens,Returns;int inBag;bool active;long gold=1000000;
            public void Wait(int ms,CancellationToken token,bool applyInMax=false){token.ThrowIfCancellationRequested();}
            public void Navigate(Point point,bool open,int settleMs,CancellationToken token){if(active)throw new Exception("Navigated with an unreturned backpack.");if(open)Opens++;else Returns++;}
            public void PrepareConfirmed(int sequence,CancellationToken token){token.ThrowIfCancellationRequested();}
            public void Click(Point point,CancellationToken token){throw new Exception("Confirmed workflow bypassed transaction verification.");}
            public void Drag(Point from,Point to,CancellationToken token,int settleMs=50,bool quantitySlider=false,Point? confirmAt=null){
                token.ThrowIfCancellationRequested();DragMayHaveStarted=true;if(quantitySlider)return;
                if(active){if(inBag!=4)throw new Exception("Returned a backpack before its four transactions were confirmed.");active=false;Completed++;}
                else{active=true;inBag=0;}
            }
            public void ConfirmedClick(Point point,int sequence,bool maximum,CancellationToken token){
                if(!active)throw new Exception("Traded without an equipped backpack.");
                TradeConfirmation.Send(delegate{return View(gold,sequence==1?"Buy":"Sell");},delegate{gold+=sequence==1?-400:400;Transactions++;},sequence,token,null,maximum:maximum);
                inBag++;
            }
        }
        static VialTradeView View(long money,string mode="Buy"){
            var root=new UiWidgetSnapshot {Address=1,Visible=true,Bounds=new Rectangle(0,0,500,500),PaddingBounds=new Rectangle(0,0,500,500)};
            var window=new UiWidgetSnapshot {Address=10,Visible=true,Bounds=root.Bounds,PaddingBounds=root.Bounds};root.Children.Add(window);
            var trade=new UiWidgetSnapshot {Address=20,Id="tradeButton",Visible=true,Enabled=true,Bounds=new Rectangle(100,100,80,30),PaddingBounds=new Rectangle(100,100,80,30)};window.Children.Add(trade);
            return new VialTradeView {Root=root,Window=window,Trade=trade,TradeText=mode,SelectedId=2874,SelectedName="vial",Amount=100,UnitPrice=4,Money=money,Owned=-1};
        }
        static void Reject(Action action){try{action();}catch(InvalidOperationException){return;}throw new Exception("Expected uncertain trade to stop.");}
        public static void Run(){
            int sent=0,reads=0;
            TradeConfirmation.Send(delegate{return View(reads++==0?1000:600);},delegate{sent++;},1,CancellationToken.None,null);
            if(sent!=1)throw new Exception("Confirmed purchase must send exactly once.");
            sent=0;reads=0;
            TradeConfirmation.Send(delegate{return View(reads++==0?1000:1400,"Sell");},delegate{sent++;},2,CancellationToken.None,null);
            if(sent!=1)throw new Exception("Confirmed sale must send exactly once.");
            sent=0;
            try{TradeConfirmation.Send(delegate{return View(1000);},delegate{sent++;},1,CancellationToken.None,null,0);throw new Exception("Expected timeout");}catch(InvalidOperationException){}
            if(sent!=1)throw new Exception("Timeout must never repeat an uncertain transaction.");
            sent=0;reads=0;
            try{TradeConfirmation.Send(delegate{return View(reads++==0?1000:800);},delegate{sent++;},1,CancellationToken.None,null);throw new Exception("Expected partial-result stop");}catch(InvalidOperationException){}
            if(sent!=1)throw new Exception("Partial purchase must not repeat.");
            sent=0;
            try{TradeConfirmation.Send(delegate{return View(1000,"Sell");},delegate{sent++;},1,CancellationToken.None,null);throw new Exception("Expected wrong-tab rejection");}catch(InvalidOperationException){}
            if(sent!=0)throw new Exception("Wrong tab must send no purchase.");
            var stop=new CancellationTokenSource();sent=0;
            try{TradeConfirmation.Send(delegate{return View(1000);},delegate{sent++;stop.Cancel();},1,stop.Token,null);throw new Exception("Expected cancellation");}catch(OperationCanceledException){}
            if(sent!=1)throw new Exception("Stop must not replay a purchase.");stop.Dispose();
            sent=0;reads=0;
            TradeConfirmation.Send(delegate{return View(reads++<3?1000:600);},delegate{sent++;},1,CancellationToken.None,null);
            if(sent!=1||reads!=4)throw new Exception("Delayed gold must be polled without another purchase.");
            sent=0;
            Reject(delegate{TradeConfirmation.Send(delegate{var v=View(1000);v.Amount=1;return v;},delegate{sent++;},1,CancellationToken.None,null,maximum:true);});
            if(sent!=0)throw new Exception("A failed max shortcut must not silently buy one vial.");
            sent=0;
            Reject(delegate{TradeConfirmation.Send(delegate{var v=View(1000);v.Trade.Enabled=false;return v;},delegate{sent++;},1,CancellationToken.None,null);});
            if(sent!=0)throw new Exception("Disabled trade must send no purchase.");
            sent=0;
            Reject(delegate{TradeConfirmation.Send(delegate{return View(1000);},delegate(VialTradeView before){var fresh=View(1000);fresh.Amount=1;TradeConfirmation.RequireUnchanged(before,fresh,1,false);sent++;},1,CancellationToken.None,null);});
            if(sent!=0)throw new Exception("A changed quantity before pressing must reject the input.");
            sent=0;
            Reject(delegate{TradeConfirmation.Send(delegate{return View(1000);},delegate(VialTradeView before){ClientTradeMacroPort.RequireTradePoint(before,new Point(20,20));sent++;},1,CancellationToken.None,null);});
            if(sent!=0)throw new Exception("Wrong saved point must send no input even if it is another valid UI control.");
            var covered=View(1000);covered.Root.Children.Add(new UiWidgetSnapshot {Address=30,Visible=true,Bounds=covered.Trade.Bounds,PaddingBounds=covered.Trade.Bounds});
            Reject(delegate{ClientTradeMacroPort.RequireTradePoint(covered,new Point(110,110));});
            ClientTradeMacroPort.RequireTradePoint(View(1000),new Point(110,110));
            reads=0;sent=0;
            Reject(delegate{TradeConfirmation.Send(delegate{var v=View(reads++==0?1000:600);if(reads>1)v.SelectedId=0;return v;},delegate{sent++;},1,CancellationToken.None,null);});
            if(sent!=1)throw new Exception("Buy deselection must stop without replay.");
            reads=0;sent=0;
            bool soldOut=TradeConfirmation.Send(delegate{var v=View(reads++==0?1000:1400,"Sell");v.Owned=reads==1?100:0;if(reads>1){v.SelectedId=0;v.SelectedName="";v.UnitPrice=-1;}return v;},delegate{sent++;},2,CancellationToken.None,null);
            if(!soldOut)throw new Exception("Confirmed final sale must end the click batch.");
            if(sent!=1)throw new Exception("The final sale may deselect the last vial only with the exact gold increase.");
            reads=0;sent=0;
            TradeConfirmation.Send(delegate{var v=View(reads++==0?1000:1400,"Sell");v.Owned=reads<3?200:100;return v;},delegate{sent++;},2,CancellationToken.None,null);
            if(reads!=3||sent!=1)throw new Exception("Gold arriving before the Sell count must wait for the count.");
            reads=0;sent=0;
            Reject(delegate{TradeConfirmation.Send(delegate{var v=View(reads++==0?1000:1400,"Sell");v.Owned=200;return v;},delegate{sent++;},2,CancellationToken.None,null,0);});
            if(sent!=1)throw new Exception("An unchanged Sell count must not certify a sale or repeat it.");
            using(var cancelDuringRead=new CancellationTokenSource()){
                sent=0;
                try{TradeConfirmation.Send(delegate{cancelDuringRead.Cancel();return View(1000);},delegate{sent++;},1,cancelDuringRead.Token,null);throw new Exception("Expected cancellation before input");}catch(OperationCanceledException){}
                if(sent!=0)throw new Exception("Cancellation while reading must send no input.");
            }
            foreach(int sequence in new[]{1,2}){
                var settings=new TradeMacroSettings {Width=800,Height=600,BuyLoops=20,BuyClicks=4,ContainerSequenceEnabled=true,ContainerCount=6,ExperimentalConfirmedTrade=true,ExperimentalQueuedBuy=true};
                for(int i=0;i<settings.Points.Length;i++)settings.Points[i]=new TradeMacroPoint {X=100+i*10,Y=100};
                for(int i=0;i<settings.ContainerPoints.Length;i++)settings.ContainerPoints[i]=new TradeMacroPoint {X=100+i*10,Y=200};
                var workflow=new Workflow();int completions=0;
                new TradeMacroEngine(workflow,settings).RunContainers(sequence,CancellationToken.None,delegate{completions++;});
                if(workflow.Opens!=6||workflow.Returns!=6||workflow.Completed!=120||workflow.Transactions!=480||completions!=120)
                    throw new Exception("Six-container workflow skipped or duplicated a backpack/transaction.");
            }
            Console.WriteLine("PASS: confirmed Buy/Sell, timeout, partial result, wrong tab and cancellation never replay trades.");
            Console.WriteLine("PASS: delayed gold/count, failed maximum, pre-press changes, wrong/covered points and final-sale deselection.");
            Console.WriteLine("PASS: complete Buy and Sell simulations each process 6 containers x 20 backpacks x 4 confirmed transactions without skipping or duplicating.");
        }
    }
}
