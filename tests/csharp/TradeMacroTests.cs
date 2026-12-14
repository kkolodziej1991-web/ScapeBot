using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;

namespace LuaActions {
    internal static partial class TradeMacroTests {
        sealed class Port : ITradeMacroPort,ITradeContainerNavigation,ITradeBuyBurstPort,ITradeConfirmedPort {
            public bool RejectConfirmation;public int Confirmations;public Action<int> BeforeConfirmation;
            public void PrepareConfirmed(int sequence,CancellationToken token){token.ThrowIfCancellationRequested();if(RejectConfirmation)throw new InvalidOperationException("unreadable trade");}
            public void ConfirmedClick(Point point,int sequence,bool maximum,CancellationToken token){Confirmations++;if(BeforeConfirmation!=null)BeforeConfirmation(Confirmations);Click(point,token);}
            public void BuyBurst(Point point,int count,int gap,CancellationToken token){Events.Add("burst "+count);for(int i=0;i<count;i++){Click(point,token);Wait(gap,token);}}
            public void Navigate(Point point,bool open,int settleMs,CancellationToken token){token.ThrowIfCancellationRequested();Events.Add((open?"open ":"return ")+point.X);}
            public readonly List<string> Events=new List<string>();public Action AfterClick,AfterQuantityDrag;
            public Size Size {get{return new Size(800,600);}}
            public bool DragMayHaveStarted {get;private set;}
            public void Wait(int ms,CancellationToken token,bool applyInMax=false){token.ThrowIfCancellationRequested();Events.Add("wait "+ms);}
            public void Drag(Point from,Point to,CancellationToken token,int settleMs=50,bool quantitySlider=false,Point? confirmAt=null){DragMayHaveStarted=false;token.ThrowIfCancellationRequested();DragMayHaveStarted=true;Events.Add((quantitySlider?"slider ":"drag ")+from.X+" "+to.X+" settle "+settleMs);if(quantitySlider&&AfterQuantityDrag!=null)AfterQuantityDrag();}
            public void Click(Point p,CancellationToken token){token.ThrowIfCancellationRequested();Events.Add("click "+p.X);if(AfterClick!=null)AfterClick();}
        }
        sealed class Client : IClientData,IWorldData,IContainerData,IContainerUiData,ITradeControlText {
            public string TradeText="Buy";public string TradeControlText(UiWidgetSnapshot widget){return TradeText;}
            public int CoinId=3031,Count=100,UiReads,WorldReads;public string Instance="coin",BagName="backpack";
            public bool Walking,Threat,Hidden,Covered,Transient,FullBackpack;public uint Target;public double Health=100;
            public Action BeforeUi;public Rectangle SlotBounds=new Rectangle(200,100,32,32);
            public ClientInfo Info {get{return new ClientInfo();}}
            public PlayerSnapshot Player(){return new PlayerSnapshot {X=100,Y=100,Z=7,Health=Health,MaxHealth=100,Walking=Walking};}
            public WorldSnapshot World(){WorldReads++;return new WorldSnapshot {Player=Player(),TargetId=Target,Creatures=Threat?new[]{new CreatureSnapshot {Id=17,Name="Monster",Kind="monster",HealthPercent=100,X=101,Y=100,Z=7}}:new CreatureSnapshot[0]};}
            public string ReadValue(long address,string type){throw new NotSupportedException();}
            public ContainerSnapshot[] Containers(){return new[]{new ContainerSnapshot {Id=1,Capacity=FullBackpack?1:20,FirstIndex=0,TotalSize=1,ItemId=2854,Instance="window",ItemInstance="bag",Name=BagName,Items=new[]{new ContainerItem {Id=CoinId,Count=Count,Slot=0,Instance=Instance,Stackable=true}}}};}
            public ContainerUiSnapshot ContainerUi(){
                UiReads++;if(BeforeUi!=null)BeforeUi();var result=new ContainerUiSnapshot {ClientBounds=new Rectangle(0,0,800,600)};
                var w=new ContainerUiWindow {Container=Containers()[0],IdentityMatched=true,Transient=Transient};
                w.Slots.Add(new ContainerUiSlot {Slot=0,ItemId=CoinId,Count=Count,Bounds=SlotBounds,IdentityMatched=true,Visible=!Hidden,Unobstructed=!Covered});result.Windows.Add(w);return result;
            }
        }
        sealed class Sink : IWindowActionSink,IVerifiedClickSink,ITradeMacroDragSink,ITradeQuantityShortcutSink,ITradeBuyBurstSink {
            public int Bursts;
            public void BuyBurst(Point point,int count,int gap,Action verify,CancellationToken token){if(Control)throw new Exception("Ctrl leaked into queued clicks");if(Before!=null)Before();verify();Bursts++;Clicks+=count;}
            public bool Control;public int Maxima;
            public void SetMaximum(Point point,Action verify,CancellationToken token){WindowKeyboard.ControlScope(up=>Control=!up,delegate{verify();Maxima++;Last=point;},Check,token);}
            public int Clicks,Drags,Down;public Action Before,AfterDown,AfterDrag,AfterClick;public Point Last;public VerifiedClickKind LastKind;public bool FastDrag;
            public Size ClientSize {get{return new Size(800,600);}}public bool CanVerifyClicks {get{return true;}}
            public void Check(){}public bool TryCancelWalk(){return true;}
            public void Key(string key,int hold,CancellationToken token){throw new Exception("Unexpected helper key input.");}
            public void Click(int x,int y,string button,CancellationToken token){throw new Exception("Unverified helper click.");}
            public void ClickVerified(Point point,VerifiedClickKind kind,Action verify,CancellationToken token){if(Control)throw new Exception("Ctrl leaked into a normal click");if(Before!=null)Before();token.ThrowIfCancellationRequested();verify();token.ThrowIfCancellationRequested();LastKind=kind;Last=point;Down++;Clicks++;if(AfterClick!=null)AfterClick();}
            public bool MaxDrag;public int DragSettle;
            public bool DragTrade(Point from,Point to,int settleMs,Func<bool> verify,CancellationToken token,bool fastInput=false,bool maxSpeed=false){MaxDrag=maxSpeed;DragSettle=settleMs;token.ThrowIfCancellationRequested();if(!verify())return false;Down++;if(AfterDown!=null)AfterDown();if(!verify())return false;FastDrag=fastInput;Drags++;if(AfterDrag!=null)AfterDrag();return true;}
        }
        static TradeMacroSettings Config(){var s=new TradeMacroSettings {Width=800,Height=600};s.Delays.ReturnSettleMs=0;for(int i=0;i<12;i++)s.Points[i]=new TradeMacroPoint {X=100+i*10,Y=100};return s;}
        static void Check(bool ok,string message){if(!ok)throw new Exception(message);Console.WriteLine("PASS: trade/coins "+message);}
        static void Reject(Action action,string message){bool caught=false;try{action();}catch(InvalidOperationException){caught=true;}Check(caught,message);}
        public static void Run(string root){
            bool scoped=false;
            try{Native.WithOwnedTradeControl(delegate{scoped=true;throw new OperationCanceledException();});}catch(OperationCanceledException){}
            Native.WithOwnedTradeControl(delegate{if(!scoped)throw new Exception("Owned Ctrl scope did not execute.");});
            Reject(delegate{Native.WithOwnedTradeControl(delegate{Native.WithOwnedTradeControl(delegate{});});},"nested owned Ctrl is rejected without sending keyboard input");
            Native.WithOwnedTradeControl(delegate{});
            Check(scoped,"owned Ctrl permission is cleared after cancellation and nested-scope failure");
            foreach(int sequence in new[]{1,2}){
                var strict=Config();strict.ExperimentalConfirmedTrade=true;strict.ExperimentalQueuedBuy=true;strict.BuyLoops=1;strict.BuyClicks=4;
                var strictPort=new Port();new TradeMacroEngine(strictPort,strict).Run(sequence,CancellationToken.None);
                Check(strictPort.Confirmations==4&&!strictPort.Events.Exists(e=>e.StartsWith("burst ")),"confirmed Buy/Sell overrides queued bursts and confirms every click");
                var rejected=new Port {RejectConfirmation=true};Reject(delegate{new TradeMacroEngine(rejected,strict).Run(sequence,CancellationToken.None);},"confirmed trade preflight fails before backpack input");
                Check(rejected.Events.Count==0,"failed confirmed preflight sends no clicks or drags");
                var copied=strict.Copy();Check(copied.ExperimentalConfirmedTrade&&copied.Points[0].Point==strict.Points[0].Point,"confirmed mode survives serialization and preserves coordinates");
                var uncertain=new Port {BeforeConfirmation=delegate(int n){if(n==2)throw new InvalidOperationException("uncertain transaction");}};
                var uncertainEngine=new TradeMacroEngine(uncertain,strict);int completed=0;
                Reject(delegate{uncertainEngine.Run(sequence,CancellationToken.None,delegate{completed++;});},"uncertain second transaction stops the sequence");
                Check(uncertainEngine.NeedsReturn&&uncertain.Events.FindAll(e=>e.StartsWith("drag ")).Count==1&&completed==0,"uncertain trades do not return the backpack, advance loops or report completion");
            }
            var queuedSettings=Config();queuedSettings.ExperimentalQueuedBuy=true;queuedSettings.BuyLoops=2;queuedSettings.BuyClicks=4;
            var queuedPort=new Port();new TradeMacroEngine(queuedPort,queuedSettings).Run(1,CancellationToken.None);
            Check(queuedPort.Events.FindAll(e=>e=="burst 4").Count==2&&queuedPort.Events.FindAll(e=>e=="click 120").Count==8,"Buy bursts use the saved click count once per backpack");
            queuedPort=new Port();new TradeMacroEngine(queuedPort,queuedSettings).Run(2,CancellationToken.None);
            Check(!queuedPort.Events.Exists(e=>e.StartsWith("burst "))&&queuedPort.Events.FindAll(e=>e=="click 120").Count==8,"Sell stays sequential when queued Buy is enabled");
            var controlEvents=new System.Collections.Generic.List<string>();
            WindowKeyboard.ControlScope(up=>controlEvents.Add(up?"up":"down"),()=>controlEvents.Add("click"),delegate{},CancellationToken.None);
            Check(String.Join(",",controlEvents.ToArray())=="down,click,up","Ctrl wraps only the maximum-quantity click");
            using(var controlCancel=new CancellationTokenSource()){
                controlEvents.Clear();bool cancelled=false;try{WindowKeyboard.ControlScope(up=>controlEvents.Add(up?"up":"down"),delegate{controlCancel.Cancel();controlCancel.Token.ThrowIfCancellationRequested();},delegate{},controlCancel.Token);}catch(OperationCanceledException){cancelled=true;}
                Check(cancelled&&controlEvents.Count==2&&controlEvents[1]=="up","Stop releases Ctrl before returning to the sequence");
            }
            int failedReleases=0;bool fatalRelease=false;try{WindowKeyboard.ControlScope(delegate(bool up){if(up){failedReleases++;throw new InvalidOperationException("release timeout");}},delegate{},delegate{},CancellationToken.None);}catch(TradeModifierReleaseException){fatalRelease=true;}
            Check(fatalRelease&&failedReleases==2,"an unconfirmed Ctrl release stops further helper input");
            var outerSettings=Config();outerSettings.ContainerSequenceEnabled=true;outerSettings.ContainerCount=7;outerSettings.BuyLoops=2;
            for(int i=0;i<21;i++)outerSettings.ContainerPoints[i]=new TradeMacroPoint {X=300+i,Y=200};
            var outerPort=new Port();new TradeMacroEngine(outerPort,outerSettings).RunContainers(1,CancellationToken.None);
            Check(outerPort.Events.FindAll(e=>e.StartsWith("open ")).Count==7&&outerPort.Events.FindAll(e=>e.StartsWith("return ")).Count==7&&outerPort.Events.FindAll(e=>e.StartsWith("drag ")).Count==28,"seven outer containers each run both backpack loops and return once");
            Check(outerPort.Events[0]=="open 300"&&outerPort.Events[outerPort.Events.Count-1]=="return 320","outer navigation uses ordered child coordinates and the shared return point");
            outerSettings.ContainerPoints[6].X=-1;outerPort=new Port();var invalidOuter=new TradeMacroEngine(outerPort,outerSettings);
            Reject(delegate{invalidOuter.RunContainers(2,CancellationToken.None);},"all navigation coordinates are checked before the first container opens");Check(outerPort.Events.Count==0,"missing later container coordinate produces no partial sequence");
            outerSettings.ContainerPoints[6].X=306;outerSettings.ContainerCount=20;outerSettings.BuyLoops=1;outerPort=new Port();new TradeMacroEngine(outerPort,outerSettings).RunContainers(2,CancellationToken.None);
            Check(outerPort.Events.FindAll(e=>e.StartsWith("open ")).Count==20&&outerPort.Events.FindAll(e=>e.StartsWith("click ")).Count==120,"twenty outer containers run the Sell sequence");
            var copy=outerSettings.Copy();Check(copy.ContainerCount==20&&copy.ContainerPoints[20].X==320&&copy.ContainerSequenceEnabled,"outer settings and coordinates survive serialization");
            var port=new Port();var engine=new TradeMacroEngine(port,Config());int progress=0,between=0;
            engine.Run(1,CancellationToken.None,delegate(int n,int total){progress=n;Check(total==20&&n>0,"buy progress "+n+" retains the requested loop count");},delegate{between++;});
            Check(port.Events.FindAll(e=>e.StartsWith("drag ")).Count==40&&port.Events.FindAll(e=>e.StartsWith("click ")).Count==120&&progress==20&&between==20&&!engine.NeedsReturn,"Buy performs 20 outward/return pairs and exactly six purchase clicks per backpack");
            Check(port.Events[0]=="wait 80"&&port.Events[1]=="drag 100 110 settle 80"&&port.Events[2]=="wait 100"&&port.Events[3]=="click 120"&&port.Events[4]=="wait 40"&&port.Events[15]=="wait 80"&&port.Events[16]=="drag 130 140 settle 80"&&port.Events[17]=="wait 150","Buy uses 80 ms for the initial and both drag pauses, then 150 ms at the end");
            port=new Port();var singleSell=Config();singleSell.BuyLoops=1;engine=new TradeMacroEngine(port,singleSell);engine.Run(2,CancellationToken.None);
            Check(String.Join(";",port.Events.ToArray())=="wait 50;drag 150 160 settle 50;wait 100;click 120;wait 40;click 120;wait 40;click 120;wait 40;click 120;wait 40;click 120;wait 40;click 120;wait 40;drag 200 210 settle 50"&&!engine.NeedsReturn,"each Sell loop uses six clicks at the shared Buy/Sell button and returns the backpack");
            foreach(int count in new[]{1,4,18,100}){
                var shared=Config();shared.BuyLoops=1;shared.BuyClicks=count;
                shared.Points[7]=new TradeMacroPoint();shared.Points[8]=new TradeMacroPoint();shared.Points[9]=new TradeMacroPoint();
                foreach(int sequence in new[]{1,2}){
                    var sharedPort=new Port();new TradeMacroEngine(sharedPort,shared).Run(sequence,CancellationToken.None);
                    Check(sharedPort.Events.FindAll(e=>e=="click 120").Count==count&&sharedPort.Events.FindAll(e=>e.StartsWith("click ")).Count==count,"Buy/Sell share the same button and "+count+" clicks with obsolete Sell points unset");
                }
            }
            var missingShared=Config();missingShared.Points[2]=new TradeMacroPoint();var missingPort=new Port();
            Reject(delegate{new TradeMacroEngine(missingPort,missingShared).Run(2,CancellationToken.None);},"Sell requires the shared trade coordinate before moving a backpack");Check(missingPort.Events.Count==0,"missing shared button sends no partial Sell inputs");
            var quantitySettings=Config();quantitySettings.BuyLoops=2;quantitySettings.BuyClicks=4;quantitySettings.SetSellQuantityMaximum=true;quantitySettings.SellQuantityPoint=new TradeMacroPoint {X=310,Y=110};quantitySettings.SellQuantityEndPoint=new TradeMacroPoint {X=350,Y=110};
            var quantityPort=new Port();new TradeMacroEngine(quantityPort,quantitySettings).Run(2,CancellationToken.None);
            Check(quantityPort.Events.FindAll(e=>e=="slider 310 350 settle 0").Count==2&&quantityPort.Events.FindAll(e=>e=="click 120").Count==8,"Sell sets maximum quantity once per backpack before four shared trade clicks");
            Check(quantityPort.Events[3]=="slider 310 350 settle 0"&&quantityPort.Events[4]=="click 120","quantity slider drag follows the outward drag and precedes selling");
            quantityPort=new Port();new TradeMacroEngine(quantityPort,quantitySettings).Run(1,CancellationToken.None);
            Check(quantityPort.Events.FindAll(e=>e.StartsWith("slider ")).Count==0,"Buy does not use the Sell quantity point");
            var quantityCopy=quantitySettings.Copy();Check(quantityCopy.SetSellQuantityMaximum&&quantityCopy.SellQuantityPoint.X==310,"Sell quantity settings survive serialization");
            quantitySettings.SellQuantityPoint=new TradeMacroPoint();quantityPort=new Port();
            Reject(delegate{new TradeMacroEngine(quantityPort,quantitySettings).Run(2,CancellationToken.None);},"Sell quantity must be recorded before any backpack moves");Check(quantityPort.Events.Count==0,"missing quantity point produces no partial Sell sequence");
            quantitySettings.SellQuantityPoint=new TradeMacroPoint {X=310,Y=110};quantitySettings.SellQuantityEndPoint=new TradeMacroPoint {X=350,Y=110};
            using(var cancelQuantity=new CancellationTokenSource()){
                quantityPort=new Port();quantityPort.AfterQuantityDrag=cancelQuantity.Cancel;var quantityEngine=new TradeMacroEngine(quantityPort,quantitySettings);bool stopped=false;
                try{quantityEngine.Run(2,cancelQuantity.Token);}catch(OperationCanceledException){stopped=true;}
                Check(stopped&&quantityEngine.NeedsReturn&&quantityPort.Events.FindAll(e=>e.StartsWith("click ")).Count==0,"Stop after setting quantity prevents selling and retains the backpack recovery warning");
            }
            quantitySettings.SellQuantityEndPoint=new TradeMacroPoint();quantityPort=new Port();
            Reject(delegate{new TradeMacroEngine(quantityPort,quantitySettings).Run(2,CancellationToken.None);},"both slider drag endpoints must be recorded before selling");
            Check(quantityPort.Events.Count==0,"missing slider endpoint cannot move a backpack");
            var sliderTree=Tree();var sliderBounds=new Rectangle(300,100,100,24);
            var slider=new UiWidgetSnapshot {Address=55,Id="quantityScroll",Bounds=sliderBounds,PaddingBounds=sliderBounds,Visible=true,Enabled=true};
            var thumb=new UiWidgetSnapshot {Address=56,Id="sliderButton",Bounds=new Rectangle(300,100,20,24),Visible=true,Enabled=true};slider.Children.Add(thumb);sliderTree.Children.Add(slider);
            var increment=new UiWidgetSnapshot {Address=58,Id="incrementButton",Bounds=new Rectangle(384,100,16,24),PaddingBounds=new Rectangle(384,100,16,24),Visible=true,Enabled=true};slider.Children.Add(increment);
            sliderTree.Id="npcWindow";
            var value=new UiWidgetSnapshot {Id="valueLabel",Visible=true};
            slider.Children.Add(value);
            foreach(string scenario in new[]{"100","late","blocked","replaced"}){
                increment.Enabled=false;
                var testSink=new Sink();
                int reads=0;
                var testPort=new ClientTradeMacroPort(new Client {TradeText=scenario=="100"?"100":"1"},testSink,delegate{
                    if(++reads==2){
                        increment.Enabled=scenario!="blocked";
                        if(scenario=="replaced")increment.Address++;
                    }
                    return sliderTree;
                },quantityShortcut:true,maximumClick:new Point(392,112),sourceWaitMs:200);
                Action adjust=delegate{testPort.Drag(Point.Empty,Point.Empty,CancellationToken.None,0,true);};
                if(scenario=="blocked"||scenario=="replaced")Reject(adjust,"unavailable quantity arrow stops before input");
                else adjust();
                Check(testSink.Maxima==(scenario=="late"?1:0)&&testSink.Clicks==0,"quantity arrow "+scenario+" avoids duplicate actions");
            }
            increment.Enabled=true;
            foreach(bool shortcutMax in new[]{false,true}){
                var shortcutSink=new Sink();var shortcutPort=new ClientTradeMacroPort(new Client(),shortcutSink,delegate{return sliderTree;},maxSpeed:shortcutMax,quantityShortcut:true);
                shortcutPort.Drag(new Point(310,110),new Point(380,110),CancellationToken.None,0,true);
                shortcutPort.Click(new Point(392,112),CancellationToken.None);
                Check(shortcutSink.Maxima==1&&shortcutSink.Drags==0&&!shortcutSink.Control&&shortcutSink.Clicks==1,"quantity shortcut replaces only the slider drag and releases Ctrl before the next click in "+(shortcutMax?"MAX":"normal"));
            }
            foreach(bool ctrl in new[]{false,true}){
                var customTree=Tree();customTree.Id="npcWindow";
                customTree.Children.Add(new UiWidgetSnapshot {Address=91,Id="maximumToggle",Bounds=new Rectangle(500,100,24,24),Visible=true,Enabled=true});
                var customSink=new Sink();var customPort=new ClientTradeMacroPort(new Client(),customSink,delegate{return customTree;},quantityShortcut:true,maximumClick:new Point(510,110),maximumClickControl:ctrl);
                customPort.Drag(new Point(-1,-1),new Point(-1,-1),CancellationToken.None,0,true);
                Check(customSink.Last==new Point(510,110)&&customSink.Drags==0&&customSink.Maxima==(ctrl?1:0)&&customSink.Clicks==(ctrl?0:1)&&!customSink.Control,"saved maximum click uses its own position with "+(ctrl?"Ctrl":"plain left click"));
                var wrongPort=new ClientTradeMacroPort(new Client(),customSink,delegate{return customTree;},quantityShortcut:true,maximumClick:new Point(310,110),maximumClickControl:ctrl);
                Reject(delegate{wrongPort.Drag(Point.Empty,Point.Empty,CancellationToken.None,0,true);},"maximum click refuses the Buy/Sell button");
            }
            var customSettings=Config();customSettings.SetBuyQuantityMaximum=true;customSettings.MaximumClickPoint=new TradeMacroPoint {X=510,Y=110};customSettings.MaximumClickControl=false;
            customSettings.RequireSequence(1,new Size(800,600));var customCopy=customSettings.Copy();
            Check(customCopy.MaximumClickPoint.X==510&&!customCopy.MaximumClickControl&&customCopy.Points[2].X==120,"saved maximum click needs no slider points and preserves existing coordinates");
            var sliderSink=new Sink();sliderSink.AfterDown=delegate{thumb.Bounds.Offset(70,0);};
            var sliderPort=new ClientTradeMacroPort(new Client(),sliderSink,delegate{return sliderTree;});
            sliderPort.Drag(new Point(310,110),new Point(380,110),CancellationToken.None,0,true);
            Check(sliderSink.Drags==1,"quantity drag verifies the stable slider while its thumb moves to the right");
            sliderSink=new Sink();sliderPort=new ClientTradeMacroPort(new Client(),sliderSink,delegate{return sliderTree;});
            Reject(delegate{sliderPort.Drag(new Point(310,110),new Point(380,110),CancellationToken.None);},"normal backpack dragging still rejects a slider as an item source");
            Check(sliderSink.Down==0,"invalid backpack source sends no mouse-down");
            sliderTree.Children.Add(new UiWidgetSnapshot {Address=57,Id="popup",Bounds=new Rectangle(370,100,30,24),Visible=true,Enabled=true});
            Reject(delegate{sliderPort.Drag(new Point(310,110),new Point(380,110),CancellationToken.None,0,true);},"covered slider destination prevents quantity dragging");
            Check(sliderSink.Down==0,"covered slider destination sends no mouse-down");
            foreach(int sequence in new[]{1,2}){
                var pauseSettings=Config();pauseSettings.BuyLoops=1;pauseSettings.Delays.ReturnSettleMs=50;
                var pausePort=new Port();new TradeMacroEngine(pausePort,pauseSettings).Run(sequence,CancellationToken.None);
                int returnIndex=pausePort.Events.FindLastIndex(e=>e.StartsWith("drag "));
                Check(pausePort.Events[returnIndex-1]=="wait 50","shared 50 ms pause occurs immediately before the return drag for "+(sequence==1?"Buy":"Sell"));
                using(var cancelReturn=new CancellationTokenSource()){
                    pausePort=new Port();pausePort.AfterClick=cancelReturn.Cancel;var pauseEngine=new TradeMacroEngine(pausePort,pauseSettings);bool stopped=false;
                    try{pauseEngine.Run(sequence,cancelReturn.Token);}catch(OperationCanceledException){stopped=true;}
                    Check(stopped&&pauseEngine.NeedsReturn&&pausePort.Events.FindAll(e=>e.StartsWith("drag ")).Count==1,"Stop before the return pause prevents another drag");
                }
            }
            var timedReturnPort=new ClientTradeMacroPort(null,new Sink(),delegate{throw new Exception("Return delay must not read UI");},maxSpeed:true);
            var returnClock=System.Diagnostics.Stopwatch.StartNew();timedReturnPort.Wait(50,CancellationToken.None,true);
            Check(returnClock.ElapsedMilliseconds>=50&&timedReturnPort.ConfiguredWaitMs==50,"MAX honors the explicit return pause without UI reads");
            Check(new TradeMacroSettings().Delays.ReturnSettleMs==50,"existing and new profiles gain a 50 ms return pause by default");
            foreach(bool maximum in new[]{false,true}){
                var buyQuantitySettings=Config();buyQuantitySettings.BuyLoops=2;buyQuantitySettings.BuyClicks=4;buyQuantitySettings.ExperimentalMaxSpeed=maximum;
                buyQuantitySettings.SetBuyQuantityMaximum=true;buyQuantitySettings.SellQuantityPoint=new TradeMacroPoint {X=310,Y=110};buyQuantitySettings.SellQuantityEndPoint=new TradeMacroPoint {X=350,Y=110};
                var buyQuantityPort=new Port();new TradeMacroEngine(buyQuantityPort,buyQuantitySettings).Run(1,CancellationToken.None);
                Check(buyQuantityPort.Events.FindAll(e=>e=="slider 310 350 settle 0").Count==2&&buyQuantityPort.Events.FindAll(e=>e=="click 120").Count==8,"Buy quantity is reset once per backpack in "+(maximum?"MAX":"normal")+" settings");
                int batchClicks=0,batches=0;
                foreach(string action in buyQuantityPort.Events){
                    if(action=="slider 310 350 settle 0"){Check(batches==0||batchClicks==4,"previous batch completes four purchases before the next quantity drag");batchClicks=0;batches++;}
                    if(action=="click 120"){Check(batches>0,"quantity drag precedes the first purchase");batchClicks++;}
                }
                Check(batches==2&&batchClicks==4,"each backpack gets one quantity drag followed by four purchases");
                buyQuantityPort=new Port();new TradeMacroEngine(buyQuantityPort,buyQuantitySettings).Run(2,CancellationToken.None);
                Check(buyQuantityPort.Events.FindAll(e=>e.StartsWith("slider ")).Count==0,"Buy quantity toggle alone does not change Sell");
                buyQuantitySettings.SetSellQuantityMaximum=true;buyQuantityPort=new Port();new TradeMacroEngine(buyQuantityPort,buyQuantitySettings).Run(2,CancellationToken.None);
                Check(buyQuantityPort.Events.FindAll(e=>e.StartsWith("slider ")).Count==2,"Sell quantity toggle still drags once per backpack when Buy reset is enabled");
                buyQuantitySettings.SellQuantityEndPoint=new TradeMacroPoint();buyQuantityPort=new Port();
                Reject(delegate{new TradeMacroEngine(buyQuantityPort,buyQuantitySettings).Run(1,CancellationToken.None);},"Buy reset requires both slider points before starting");Check(buyQuantityPort.Events.Count==0,"missing Buy quantity endpoint prevents partial input");
                buyQuantitySettings.SellQuantityEndPoint=new TradeMacroPoint {X=350,Y=110};
                using(var cancelBuyQuantity=new CancellationTokenSource()){
                    buyQuantityPort=new Port();buyQuantityPort.AfterQuantityDrag=cancelBuyQuantity.Cancel;var buyQuantityEngine=new TradeMacroEngine(buyQuantityPort,buyQuantitySettings);bool stopped=false;
                    try{buyQuantityEngine.Run(1,cancelBuyQuantity.Token);}catch(OperationCanceledException){stopped=true;}
                    Check(stopped&&buyQuantityEngine.NeedsReturn&&buyQuantityPort.Events.FindAll(e=>e.StartsWith("click ")).Count==0,"Stop during Buy quantity reset prevents the following purchase");
                }
            }
            var buyQuantityDirectory=Path.Combine(root,"trade-buy-quantity-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(buyQuantityDirectory);var buyQuantityProfile=Config();buyQuantityProfile.SellQuantityPoint=new TradeMacroPoint {X=310,Y=110};buyQuantityProfile.SellQuantityEndPoint=new TradeMacroPoint {X=350,Y=110};buyQuantityProfile.Save(buyQuantityDirectory);
            using(var panel=new TradeMacrosPanel(buyQuantityDirectory,true,delegate{return null;},delegate{}))panel.EnableBuyQuantityForTest();
            var buyQuantitySaved=TradeMacroSettings.Load(buyQuantityDirectory);
            Check(buyQuantitySaved.SetBuyQuantityMaximum&&!buyQuantitySaved.SetSellQuantityMaximum&&buyQuantitySaved.SellQuantityPoint.X==310&&buyQuantitySaved.SellQuantityEndPoint.X==350&&buyQuantitySaved.Points[2].X==120,"Buy quantity checkbox persists with the existing slider and trade coordinates");
            buyQuantitySaved.ExperimentalQuantityShortcut=false;buyQuantitySaved.Save(buyQuantityDirectory);
            using(var panel=new TradeMacrosPanel(buyQuantityDirectory,true,delegate{return null;},delegate{}))panel.EnableQuantityShortcutForTest();
            var shortcutSaved=TradeMacroSettings.Load(buyQuantityDirectory);
            Check(shortcutSaved.ExperimentalQuantityShortcut&&shortcutSaved.Points[2].X==120&&shortcutSaved.SellQuantityPoint.X==310&&shortcutSaved.BuyClicks==buyQuantitySaved.BuyClicks,"Ctrl shortcut persists without replacing coordinates or click counts");
            var sellBatch=Config();sellBatch.BuyLoops=4;port=new Port();engine=new TradeMacroEngine(port,sellBatch);progress=between=0;
            engine.Run(2,CancellationToken.None,delegate(int n,int total){if(total!=4||n!=progress+1)throw new Exception("Sell progress lost its shared loop count.");progress=n;},delegate{if(engine.NeedsReturn)throw new Exception("Sell advanced before returning the backpack.");between++;});
            Check(progress==4&&between==4&&port.Events.FindAll(e=>e.StartsWith("drag ")).Count==8&&port.Events.FindAll(e=>e.StartsWith("click ")).Count==24&&!engine.NeedsReturn,"the saved Buy/Sell loop count repeats the complete Sell sequence and reports each returned backpack");
            using(var cancel=new CancellationTokenSource()){
                port=new Port();engine=new TradeMacroEngine(port,sellBatch);bool stopped=false;
                try{engine.Run(2,cancel.Token,betweenLoops:delegate{cancel.Cancel();});}catch(OperationCanceledException){stopped=true;}
                Check(stopped&&port.Events.FindAll(e=>e.StartsWith("drag ")).Count==2&&port.Events.FindAll(e=>e.StartsWith("click ")).Count==6&&!engine.NeedsReturn,"helper Stop between Sell loops prevents the next backpack from being moved");
            }
            using(var cancel=new CancellationTokenSource()){
                port=new Port();port.AfterClick=cancel.Cancel;engine=new TradeMacroEngine(port,Config());bool stopped=false;try{engine.Run(1,cancel.Token);}catch(OperationCanceledException){stopped=true;}
                Check(stopped&&engine.NeedsReturn&&port.Events.FindAll(e=>e.StartsWith("drag ")).Count==1,"Stop after buying interrupts remaining clicks and never sends an unverified reverse drag");
            }
            var invalid=Config();invalid.Width=1024;port=new Port();var invalidEngine=new TradeMacroEngine(port,invalid);Reject(delegate{invalidEngine.Run(1,CancellationToken.None);},"changed window size prevents the complete sequence before any input");Check(port.Events.Count==0,"invalid sequence emits no partial macro");
            var imported=new TradeMacroSettings();imported.ImportAhk(new Rectangle(100,100,2560,1440),new Rectangle(92,69,2576,1479));
            Check(imported.Points[0].Point==new Point(2429,759)&&imported.Points[5].Point==new Point(2520,821),"AHK Screen and Window coordinates are converted separately to client coordinates");
            string directory=Path.Combine(root,"trade-macro-settings-test");Directory.CreateDirectory(directory);var settings=Config();settings.BuyLoops=3;settings.BuyKey=(int)(System.Windows.Forms.Keys.Control|System.Windows.Forms.Keys.F3);settings.Save(directory);var loaded=TradeMacroSettings.Load(directory);
            Check(loaded.BuyLoops==3&&loaded.BuyClicks==6&&loaded.BuyKey==settings.BuyKey&&loaded.Points[11].X==210&&loaded.ConvertPlatinum,"positions, counts, hotkeys and coin preferences survive saving");
            Check(!TradeMacrosPanel.ValidKey(System.Windows.Forms.Keys.F8)&&TradeMacrosPanel.ValidKey(System.Windows.Forms.Keys.Control|System.Windows.Forms.Keys.F1),"Stop cannot be rebound as a trade hotkey");
            CustomDelaysAndUpgrade(root);FastInput(root);
            ConfirmedSwaps();ReturnRecovery();PickupRecovery();
            MacroInput();Coins();Hotkeys();
            using(var panel=new TradeMacrosPanel(root,false,delegate{return null;},delegate{})){panel.SmokeTest();Check(!panel.Active&&!panel.GoldEnabled,"new tab starts disarmed and exposes both coin options without native input");panel.CheckF3StopForTest();Check(!panel.Active,"F3 cancels only the helper and clears its queued actions; trading hotkeys are released for hunting");}
        }
        static void CustomDelaysAndUpgrade(string root){
            var settings=Config();settings.BuyLoops=1;var d=settings.Delays;
            d.BuyStartMs=11;d.BuyTakeDragMs=13;d.BuyAfterTakeMs=17;d.BuyClickGapMs=19;d.BuyBeforeReturnMs=23;d.BuyReturnDragMs=29;d.BuyEndMs=31;
            d.SellStartMs=37;d.SellTakeDragMs=41;d.SellAfterTakeMs=43;d.SellAfterClick1Ms=47;d.SellAfterClick2Ms=53;d.SellAfterClick3Ms=59;d.SellReturnDragMs=61;d.SellEndMs=67;
            var port=new Port();new TradeMacroEngine(port,settings).Run(1,CancellationToken.None);
            Check(port.Events[0]=="wait 11"&&port.Events[1]=="drag 100 110 settle 13"&&port.Events[2]=="wait 17"&&port.Events[4]=="wait 19"&&port.Events[15]=="wait 23"&&port.Events[16]=="drag 130 140 settle 29"&&port.Events[17]=="wait 31","every configurable Buy delay reaches its intended action");
            port=new Port();new TradeMacroEngine(port,settings).Run(2,CancellationToken.None);
            Check(String.Join(";",port.Events.ToArray())=="wait 37;drag 150 160 settle 41;wait 43;click 120;wait 19;click 120;wait 19;click 120;wait 19;click 120;wait 19;click 120;wait 19;click 120;wait 19;drag 200 210 settle 61;wait 67","Sell uses its drag delays, shared click gap and optional final pause");
            string directory=Path.Combine(root,"trade-delay-upgrade-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(directory);
            var serializer=new System.Web.Script.Serialization.JavaScriptSerializer();
            var legacy=(Dictionary<string,object>)serializer.DeserializeObject(serializer.Serialize(settings));legacy.Remove("Delays");legacy.Remove("ExperimentalFastInput");
            string legacyJson=serializer.Serialize(legacy),path=Path.Combine(directory,"trade-macros.json");File.WriteAllText(path,legacyJson);
            var loaded=TradeMacroSettings.Load(directory);
            Check(loaded.Points[0].X==100&&loaded.Points[11].X==210&&loaded.BuyLoops==1&&!loaded.ExperimentalFastInput&&loaded.Delays.BuyStartMs==80&&loaded.Delays.BuyEndMs==150&&loaded.Delays.SellTakeDragMs==50&&File.ReadAllText(path)==legacyJson,"loading an older settings file keeps normal speed and adds delay defaults without resetting saved coordinates");
            loaded.Delays=settings.Delays;loaded.ExperimentalFastInput=true;loaded.Save(directory);var roundtrip=TradeMacroSettings.Load(directory);
            Check(roundtrip.ExperimentalFastInput&&roundtrip.Delays.BuyClickGapMs==19&&roundtrip.Delays.SellEndMs==67&&roundtrip.Points[11].X==210&&File.ReadAllText(path+".bak")==legacyJson,"experimental speed and custom delays save with existing points and an exact backup of the previous profile");
            string valid=File.ReadAllText(path);File.WriteAllText(path,"{broken");var recovered=TradeMacroSettings.Load(directory);
            Check(recovered.RecoveredFromBackup&&recovered.Points[0].X==100&&recovered.Points[11].X==210,"a damaged settings file can recover its saved coordinates from the backup");
            recovered.Save(directory);
            Check(File.ReadAllText(path+".bak")==legacyJson&&!TradeMacroSettings.Load(directory).RecoveredFromBackup,"saving recovered settings preserves the valid backup instead of replacing it with damaged data");
            foreach(int invalid in new[]{-1,60001,1001}){
                var invalidSettings=Config();if(invalid==1001)invalidSettings.Delays.BuyTakeDragMs=invalid;else invalidSettings.Delays.SellAfterClick1Ms=invalid;
                string before=File.ReadAllText(path);bool rejected=false;try{invalidSettings.Save(directory);}catch(InvalidDataException){rejected=true;}
                Check(rejected&&File.ReadAllText(path)==before,"invalid delay "+invalid+" is rejected without changing saved coordinates");
            }
            string damaged=Path.Combine(root,"trade-delay-damaged-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(damaged);string damagedPath=Path.Combine(damaged,"trade-macros.json");File.WriteAllText(damagedPath,"{broken");
            using(var panel=new TradeMacrosPanel(damaged,true,delegate{return null;},delegate{}))panel.CheckUnreadableSettingsForTest();
            Check(File.ReadAllText(damagedPath)=="{broken","an unreadable profile is left untouched when the UI opens and closes");
        }
        static void FastInput(string root){
            long timingClock=0;var timing=new TradeInputTiming(delegate{return timingClock;},1000);
            using(TradeInputTiming.Measure(TradeInputPart.MoveMessage)){timingClock=5;}
            try{using(TradeInputTiming.Measure(TradeInputPart.WindowCheck)){timingClock=8;throw new OperationCanceledException();}}catch(OperationCanceledException){}
            timingClock=10;timing.Dispose();timing.Dispose();
            using(TradeInputTiming.Measure(TradeInputPart.MoveMessage)){timingClock=50;}
            Check(timing.Counts[0]==1&&timing.Ticks[0]==5&&timing.Counts[2]==1&&timing.Ticks[2]==3,"MAX timing includes failed checks and stops recording after disposal");
            string timingReport=timing.Report();
            Check(timingReport.Contains("elapsed=10.000 ms")&&timingReport.Contains("move messages=1 / 5.000 ms (avg 5.000, max 5.000)")&&timingReport.Contains("other=2.000 ms"),"MAX timing reports measured totals, average, maximum and unclassified time independently");
            using(var outer=new TradeInputTiming(delegate{return timingClock;},1000)){
                using(var inner=new TradeInputTiming(delegate{return timingClock;},1000)){using(TradeInputTiming.Measure(TradeInputPart.ButtonMessage)){timingClock++;}Check(inner.Counts[1]==1&&outer.Counts[1]==0,"MAX timing isolates nested sequence measurements");}
                using(TradeInputTiming.Measure(TradeInputPart.ButtonMessage)){timingClock++;}Check(outer.Counts[1]==1,"MAX timing restores the previous thread scope");
            }
            long now=0;var client=new Client();
            foreach(bool fast in new[]{false,true}){
                var sink=new Sink();var tree=Tree();tree.Children[2].Enabled=false;
                var port=new ClientTradeMacroPort(client,sink,delegate{return tree;},fastInput:fast,now:delegate{return now;});
                for(int click=0;click<6;click++)port.Click(new Point(310,110),CancellationToken.None);
                Check(sink.Clicks==6&&port.UiReads==7&&sink.LastKind==(fast?VerifiedClickKind.FastSequenceClick:VerifiedClickKind.SequenceClick),(fast?"experimental":"normal")+" repeated clicks retain every press-time check with "+port.UiReads+" UI reads");
                int before=port.UiReads;port.Drag(new Point(110,110),new Point(210,110),CancellationToken.None,80);
                Check(sink.FastDrag==fast&&port.ConfiguredWaitMs==80,"drag mode follows the checkbox while its configured 80 ms remains unchanged");
                before=port.UiReads;port.Click(new Point(310,110),CancellationToken.None);Check(port.UiReads-before==2,"a drag clears the previous click target in "+(fast?"experimental":"normal")+" mode");
                now+=301;before=port.UiReads;port.Click(new Point(310,110),CancellationToken.None);Check(port.UiReads-before==2,"an expired target always receives a new initial read");
            }
            foreach(bool maximum in new[]{false}) foreach(string reason in new[]{"hidden","covered","moved","identity","walking","health","chat","stop"}){
                var tree=Tree();var sink=new Sink();client=new Client();
                var port=new ClientTradeMacroPort(client,sink,delegate{return tree;},fastInput:true,now:delegate{return now;},maxSpeed:maximum);port.Click(new Point(310,110),CancellationToken.None);
                using(var cancel=new CancellationTokenSource()){
                    sink.Before=delegate{
                        if(reason=="hidden")tree.Children[2].Visible=false;if(reason=="covered")tree.Children.Add(new UiWidgetSnapshot {Address=99,Id="popup",Bounds=new Rectangle(300,100,50,24),Visible=true,Enabled=true});if(reason=="moved")tree.Children[2].Bounds.Offset(1,0);if(reason=="identity")tree.Children[2].Address=77;
                        if(reason=="walking")client.Walking=true;if(reason=="health")client.Health=20;if(reason=="chat")tree.Children[3].Visible=true;if(reason=="stop")cancel.Cancel();
                    };
                    bool rejected=false;try{port.Click(new Point(310,110),cancel.Token);}catch(InvalidOperationException){rejected=true;}catch(OperationCanceledException){rejected=true;}
                    Check(rejected&&sink.Clicks==1,(maximum?"MAX":"experimental")+" target reuse rejects "+reason+" before the next mouse-down");
                }
            }
            var maxTree=Tree();var maxSink=new Sink();client=new Client();
            var maxPort=new ClientTradeMacroPort(null,maxSink,delegate{throw new Exception("MAX must not read the UI");},maxSpeed:true);
            maxPort.Wait(60000,CancellationToken.None);
            for(int i=0;i<6;i++)maxPort.Click(new Point(310,110),CancellationToken.None);
            Check(maxPort.ConfiguredWaitMs==0&&maxSink.LastKind==VerifiedClickKind.MaxSequenceClick&&maxPort.UiReads==0,"MAX runs without configured waits or UI/player reads");
            Reject(delegate{maxPort.Click(new Point(-1,110),CancellationToken.None);},"MAX rejects out-of-window coordinates");
            maxPort.Drag(new Point(310,110),new Point(350,110),CancellationToken.None,0,true);Check(maxSink.Drags==1&&maxPort.UiReads==0,"MAX quantity setup drags the slider without UI reads");
            maxPort.Drag(new Point(110,110),new Point(210,110),CancellationToken.None,60000);
            Check(maxSink.MaxDrag&&maxSink.DragSettle==0&&maxPort.ConfiguredWaitMs==0,"MAX removes drag settling without changing stored delays");
            using(var stopClick=new CancellationTokenSource()){maxSink.Before=stopClick.Cancel;bool stopped=false;int count=maxSink.Clicks;try{maxPort.Click(new Point(310,110),stopClick.Token);}catch(OperationCanceledException){stopped=true;}Check(stopped&&maxSink.Clicks==count,"MAX Stop before mouse-down sends no queued click");maxSink.Before=null;}
            using(var cancel=new CancellationTokenSource()){cancel.Cancel();bool cancelled=false;try{maxPort.Wait(60000,cancel.Token);}catch(OperationCanceledException){cancelled=true;}Check(cancelled,"zero-wait MAX still honors Stop");}
            var rawConfig=Config();var rawSink=new Sink();
            var rawPort=new ClientTradeMacroPort(null,rawSink,delegate{throw new Exception("Unexpected MAX UI read");},maxSpeed:true);
            new TradeMacroEngine(rawPort,rawConfig).Run(1,CancellationToken.None);
            new TradeMacroEngine(rawPort,rawConfig).Run(2,CancellationToken.None);
            Check(rawSink.Drags==80&&rawSink.Clicks==240&&rawPort.UiReads==0&&rawPort.ConfiguredWaitMs==0,"MAX completes all 20 Buy and 20 Sell loops with no client reads or configured waits");
            Check(rawConfig.Delays.BuyStartMs==80&&rawConfig.Delays.BuyEndMs==150,"MAX execution preserves original configured pauses");
            string directory=Path.Combine(root,"trade-fast-checkbox-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(directory);var config=Config();config.ExperimentalMaxSpeed=true;config.ExperimentalReducedMouseMoves=true;config.ConfirmBackpackSwaps=true;config.Delays.BuyStartMs=123;config.Delays.BuyTakeDragMs=87;config.Save(directory);
            using(var panel=new TradeMacrosPanel(directory,true,delegate{return null;},delegate{}))panel.EnableFastInputForTest();
            using(var panel=new TradeMacrosPanel(directory,true,delegate{return null;},delegate{}))panel.EnableQueuedBuyForTest();
            using(var panel=new TradeMacrosPanel(directory,true,delegate{return null;},delegate{}))panel.EnableMinimalForTest();
            var minimal=TradeMacroSettings.Load(directory);
            Check(minimal.MinimalDelays&&!new TradeMacroSettings().MinimalDelays&&minimal.ForRun().Delays.BuyStartMs==0,"minimal mode is opt-in and persists");
            minimal.MinimalDelays=false;
            Check(minimal.ForRun().Delays.BuyStartMs==123&&minimal.ForRun().ExperimentalQueuedBuy,"turning minimal mode off restores custom delays and queued preference");
            var saved=TradeMacroSettings.Load(directory);Check(saved.ExperimentalQueuedBuy&&!new TradeMacroSettings().ExperimentalQueuedBuy,"queued Buy is opt-in and persists");Check(!saved.ExperimentalMaxSpeed&&!saved.ExperimentalReducedMouseMoves&&!saved.ConfirmBackpackSwaps,"removed modes stay disabled when the profile is saved");Check(saved.ExperimentalFastInput&&saved.Points[0].X==100&&saved.Points[11].X==210&&saved.Delays.BuyStartMs==123&&saved.Delays.BuyTakeDragMs==87,"the checkbox saves experimental speed without altering coordinates or custom delays");
        }
        static UiWidgetSnapshot Tree(){
            var root=new UiWidgetSnapshot {Address=1,Id="root",Bounds=new Rectangle(0,0,800,600),PaddingBounds=new Rectangle(0,0,800,600),Visible=true,Enabled=true};
            root.Children.Add(new UiWidgetSnapshot {Address=2,ItemAddress=22,Id="item0",IsItem=true,ItemId=2854,Bounds=new Rectangle(100,100,32,32),Visible=true,Enabled=true});
            root.Children.Add(new UiWidgetSnapshot {Address=3,Id="inventory",IsItem=true,Bounds=new Rectangle(200,100,32,32),Visible=true,Enabled=true});
            root.Children.Add(new UiWidgetSnapshot {Address=4,Id="tradeButton",Bounds=new Rectangle(300,100,50,24),Visible=true,Enabled=true});
            root.Children.Add(new UiWidgetSnapshot {Address=5,Id="consoleTextEdit",Visible=false,Enabled=true});return root;
        }
        static void MacroInput(){
            var burstClient=new Client();var burstSink=new Sink();var burstTree=Tree();var burstPort=new ClientTradeMacroPort(burstClient,burstSink,delegate{return burstTree;});
            burstPort.BuyBurst(new Point(310,110),4,1,CancellationToken.None);
            Check(burstSink.Bursts==1&&burstSink.Clicks==4&&burstPort.ConfiguredWaitMs==4,"queued Buy verifies the button and preserves the configured click gap");
            burstClient.TradeText="Sell";Reject(delegate{burstPort.BuyBurst(new Point(310,110),4,1,CancellationToken.None);},"queued Buy rejects the Sell tab");Check(burstSink.Clicks==4,"wrong tab queues no extra clicks");
            var client=new Client();var sink=new Sink();var tree=Tree();var port=new ClientTradeMacroPort(client,sink,delegate{return tree;});port.Click(new Point(310,110),CancellationToken.None);port.Drag(new Point(110,110),new Point(210,110),CancellationToken.None);
            Check(sink.Clicks==1&&sink.Drags==1,"trade input uses verified clicks and guarded item drags");
            tree=Tree();sink=new Sink();tree.Children[2].Id="sellAllButton";tree.Children[2].Enabled=false;port=new ClientTradeMacroPort(client,sink,delegate{return tree;});
            port.Click(new Point(310,110),CancellationToken.None);
            Check(sink.Clicks==1,"the first disabled All button still receives the configured normal click for an empty backpack");
            tree=Tree();sink=new Sink();tree.Children[2].Id="sellAllButton";port=new ClientTradeMacroPort(client,sink,delegate{return tree;});port.Click(new Point(310,110),CancellationToken.None);tree.Children[2].Enabled=false;port.Click(new Point(310,110),CancellationToken.None);
            Check(sink.Clicks==2,"a repeated All click is still sent after the button becomes disabled");
            tree=Tree();sink=new Sink();tree.Children[2].Id="sellAllButton";port=new ClientTradeMacroPort(client,sink,delegate{return tree;});port.Click(new Point(310,110),CancellationToken.None);sink.Before=delegate{tree.Children[2].Enabled=false;};port.Click(new Point(310,110),CancellationToken.None);
            Check(sink.Clicks==2,"All becoming disabled during positioning does not stop its normal click");
            tree=Tree();sink=new Sink();tree.Children[2].Id="sellAllButton";tree.Children[2].Enabled=false;port=new ClientTradeMacroPort(client,sink,delegate{return tree;});sink.Before=delegate{tree.Children[2].Address=77;};
            Reject(delegate{port.Click(new Point(310,110),CancellationToken.None);},"a disabled control still cannot be replaced during click positioning");
            Check(sink.Down==0,"replacing a disabled button sends no mouse-down");
            tree=Tree();sink=new Sink();tree.Children[2].Enabled=false;port=new ClientTradeMacroPort(client,sink,delegate{return tree;});port.Click(new Point(310,110),CancellationToken.None);
            Check(sink.Clicks==1,"disabled purchase buttons retain the raw macro click behavior too");
            foreach(string reason in new[]{"hidden","covered","moved","stopped"}){
                tree=Tree();sink=new Sink();tree.Children[2].Enabled=false;port=new ClientTradeMacroPort(client,sink,delegate{return tree;});
                using(var stop=new CancellationTokenSource()){
                    sink.Before=delegate{if(reason=="hidden")tree.Children[2].Visible=false;if(reason=="moved")tree.Children[2].Bounds.Offset(1,0);if(reason=="covered")tree.Children.Add(new UiWidgetSnapshot {Address=11,Id="popup",Bounds=new Rectangle(300,100,50,24),Visible=true,Enabled=true});if(reason=="stopped")stop.Cancel();};
                    bool rejected=false;try{port.Click(new Point(310,110),stop.Token);}catch(InvalidOperationException){rejected=true;}catch(OperationCanceledException){rejected=true;}
                    Check(rejected&&sink.Down==0,"disabled-button allowance still rejects "+reason+" input before pressing");
                }
            }
            tree=Tree();sink=new Sink();tree.Children[2].Id="sellAllButton";tree.Children[2].Enabled=false;port=new ClientTradeMacroPort(client,sink,delegate{return tree;});
            var emptyBag=Config();emptyBag.Points[2]=new TradeMacroPoint {X=310,Y=110};emptyBag.Delays.BuyClickGapMs=0;emptyBag.BuyLoops=3;emptyBag.Points[5]=new TradeMacroPoint {X=110,Y=110};emptyBag.Points[6]=new TradeMacroPoint {X=210,Y=110};for(int i=7;i<=9;i++)emptyBag.Points[i]=new TradeMacroPoint {X=310,Y=110};emptyBag.Points[10]=new TradeMacroPoint {X=210,Y=110};emptyBag.Points[11]=new TradeMacroPoint {X=110,Y=110};
            emptyBag.Delays.SellStartMs=emptyBag.Delays.SellTakeDragMs=emptyBag.Delays.SellAfterTakeMs=emptyBag.Delays.SellAfterClick1Ms=emptyBag.Delays.SellAfterClick2Ms=emptyBag.Delays.SellAfterClick3Ms=emptyBag.Delays.SellReturnDragMs=0;
            sink.AfterDrag=delegate{bool taken=sink.Drags%2==1;tree.Children[0].ItemId=taken?0:2854;tree.Children[0].ItemAddress=taken?0:22;tree.Children[1].ItemId=taken?2854:0;tree.Children[1].ItemAddress=taken?22:0;};
            var emptyEngine=new TradeMacroEngine(port,emptyBag);emptyEngine.Run(2,CancellationToken.None);
            Check(sink.Drags==6&&sink.Clicks==18&&!emptyEngine.NeedsReturn&&tree.Children[0].ItemId==2854,"multiple empty Sell backpacks complete all disabled clicks and return before the next loop");
            client=new Client {FullBackpack=true};tree=Tree();sink=new Sink();tree.Children[1].ItemId=2854;tree.Children[1].ItemAddress=33;tree.Children[2].Enabled=false;port=new ClientTradeMacroPort(client,sink,delegate{return tree;});
            var fullBag=Config();fullBag.BuyLoops=2;fullBag.Points[0]=new TradeMacroPoint {X=110,Y=110};fullBag.Points[1]=new TradeMacroPoint {X=210,Y=110};fullBag.Points[2]=new TradeMacroPoint {X=310,Y=110};fullBag.Points[3]=new TradeMacroPoint {X=210,Y=110};fullBag.Points[4]=new TradeMacroPoint {X=110,Y=110};
            fullBag.Delays.BuyStartMs=fullBag.Delays.BuyTakeDragMs=fullBag.Delays.BuyAfterTakeMs=fullBag.Delays.BuyClickGapMs=fullBag.Delays.BuyBeforeReturnMs=fullBag.Delays.BuyReturnDragMs=fullBag.Delays.BuyEndMs=0;
            sink.AfterDrag=delegate{long previous=tree.Children[0].ItemAddress;tree.Children[0].ItemAddress=tree.Children[1].ItemAddress;tree.Children[1].ItemAddress=previous;};
            var fullEngine=new TradeMacroEngine(port,fullBag);fullEngine.Run(1,CancellationToken.None);
            Check(client.Containers()[0].Items.Length==client.Containers()[0].Capacity&&sink.Drags==4&&sink.Clicks==12&&!fullEngine.NeedsReturn&&tree.Children[0].ItemAddress==22&&tree.Children[1].ItemAddress==33,"already-full backpacks complete every Buy click and return correctly across multiple loops");
            tree=Tree();sink=new Sink();tree.Children[0].PaddingBounds=tree.Children[0].Bounds;tree.Children[0].Children.Add(new UiWidgetSnapshot {Address=8,Id="count",Bounds=new Rectangle(102,102,24,24),Visible=true,Enabled=false});
            port=new ClientTradeMacroPort(client,sink,delegate{return tree;});port.Drag(new Point(110,110),new Point(210,110),CancellationToken.None);
            Check(sink.Drags==1,"an item count label resolves to its real parent item without weakening overlay checks");
            tree=Tree();sink=new Sink();tree.Children.Add(new UiWidgetSnapshot {Address=9,Id="popup",Bounds=new Rectangle(100,100,32,32),Visible=true,Enabled=true});port=new ClientTradeMacroPort(client,sink,delegate{return tree;});
            Reject(delegate{port.Drag(new Point(110,110),new Point(210,110),CancellationToken.None);},"an unrelated covering popup still blocks the item");
            Check(sink.Down==0&&!port.DragMayHaveStarted,"a rejected source has not begun a drag");
            var blocked=Config();blocked.Points[5]=new TradeMacroPoint {X=110,Y=110};blocked.Points[6]=new TradeMacroPoint {X=210,Y=110};var blockedEngine=new TradeMacroEngine(port,blocked);
            Reject(delegate{blockedEngine.Run(2,CancellationToken.None);},"an invalid initial Sell source stops the sequence");
            Check(!blockedEngine.NeedsReturn&&blockedEngine.CurrentAction.Contains("take backpack"),"a failed initial source check does not falsely report a moved backpack");
            tree=Tree();sink=new Sink();port=new ClientTradeMacroPort(client,sink,delegate{return tree;});sink.Before=delegate{tree.Children[2].Address=8;};Reject(delegate{port.Click(new Point(310,110),CancellationToken.None);},"changed trade control is rejected before mouse-down");Check(sink.Down==0,"stale trade control receives no click");
            tree=Tree();sink=new Sink();port=new ClientTradeMacroPort(client,sink,delegate{return tree;});sink.AfterDown=delegate{tree.Children[0].ItemAddress=99;};Reject(delegate{port.Drag(new Point(110,110),new Point(210,110),CancellationToken.None);},"a replacement item during the drag prevents the drop");Check(sink.Drags==0,"changed item does not complete a trade drag");
            client=new Client();sink=new Sink();tree=Tree();tree.Children[0].ItemId=0;int sourceReads=0;
            port=new ClientTradeMacroPort(client,sink,delegate{if(++sourceReads==3)tree.Children[0].ItemId=2854;return tree;});
            port.Drag(new Point(110,110),new Point(210,110),CancellationToken.None);
            Check(sink.Drags==1&&sourceReads>=3,"a delayed backpack source update is retried before sending exactly one drag");
            client=new Client();sink=new Sink();tree=Tree();tree.Children[0].ItemId=0;var slowSource=System.Diagnostics.Stopwatch.StartNew();
            port=new ClientTradeMacroPort(client,sink,delegate{if(slowSource.ElapsedMilliseconds>=650)tree.Children[0].ItemId=2854;return tree;});
            port.Drag(new Point(110,110),new Point(210,110),CancellationToken.None,0);
            Check(sink.Drags==1&&sink.Down==1&&slowSource.ElapsedMilliseconds>=650,"a source update slower than the old 500 ms limit resumes with exactly one drag");
            client=new Client();sink=new Sink();tree=Tree();tree.Children[0].ItemId=0;string timeoutMessage=null;
            port=new ClientTradeMacroPort(client,sink,delegate{return tree;},sourceWaitMs:40);
            try{port.Drag(new Point(110,110),new Point(210,110),CancellationToken.None,0);}catch(InvalidOperationException e){timeoutMessage=e.Message;}
            Check(timeoutMessage!=null&&timeoutMessage.Contains("current loop was not skipped")&&sink.Down==0&&sink.Clicks==0&&!port.DragMayHaveStarted,"persistent empty source times out without skipping, clicking or dragging");
            client=new Client();sink=new Sink();tree=Tree();sink.AfterDown=delegate{tree.Children[0].ItemId=0;};
            port=new ClientTradeMacroPort(client,sink,delegate{return tree;});
            Reject(delegate{port.Drag(new Point(110,110),new Point(210,110),CancellationToken.None,0);},"an empty source after mouse-down is not replayed");Check(sink.Down==1&&sink.Drags==0,"an uncertain started drag is never retried");
            Check(new TradeMacroSettings().Copy().Delays.BackpackReadyTimeoutMs==2000,"source retry timeout defaults to 2 seconds and survives serialization");
            using(var cancel=new CancellationTokenSource()){
                sink=new Sink();tree=Tree();tree.Children[0].ItemId=0;
                port=new ClientTradeMacroPort(client,sink,delegate{cancel.Cancel();return tree;});bool cancelled=false;
                try{port.Drag(new Point(110,110),new Point(210,110),cancel.Token);}catch(OperationCanceledException){cancelled=true;}
                Check(cancelled&&sink.Down==0&&!port.DragMayHaveStarted,"Stop cancels the source wait without starting a drag");
            }
            client=new Client();sink=new Sink();tree=Tree();long cacheTime=0;
            port=new ClientTradeMacroPort(client,sink,delegate{return tree;},null,false,delegate{return cacheTime;},true);
            port.Click(new Point(310,110),CancellationToken.None);
            port.Click(new Point(210,110),CancellationToken.None);
            port.Click(new Point(310,110),CancellationToken.None);
            Check(port.UiReads==5&&sink.Clicks==3,"experimental mode reuses a button reference across intervening clicks with a fresh check for every press");
            cacheTime=2001;port.Click(new Point(310,110),CancellationToken.None);
            Check(port.UiReads==7,"experimental references expire after two seconds");
            tree.Children[2].Address=999;
            Reject(delegate{port.Click(new Point(310,110),CancellationToken.None);},"experimental cached target changes are rejected before input");
            Check(sink.Clicks==4,"a changed cached control receives no click");
            var cachedSettings=Config();cachedSettings.ExperimentalFewerReads=true;
            Check(cachedSettings.Copy().ExperimentalFewerReads&&!new TradeMacroSettings().ExperimentalFewerReads,"experimental fewer reads is copied and defaults off");
            foreach(string reason in new[]{"walking","health","empty","map"}){
                client=new Client();sink=new Sink();tree=Tree();if(reason=="walking")client.Walking=true;if(reason=="health")client.Health=20;if(reason=="empty")tree.Children[0].ItemId=0;if(reason=="map")tree.Children[1].IsMap=true;
                port=new ClientTradeMacroPort(client,sink,delegate{return tree;});Reject(delegate{port.Drag(new Point(110,110),new Point(210,110),CancellationToken.None);},"trade drag rejects "+reason);Check(sink.Down==0,"rejected "+reason+" drag sends no mouse-down");
            }
        }
        static void Hotkeys(){
            var owned=new Dictionary<int,string>();
            using(var keys=new TradeHelperHotkeys(delegate(int id,uint modifiers,uint key){owned.Add(id,modifiers+":"+key);return true;},delegate(int id){owned.Remove(id);})){
                Check(keys.Acquire(System.Windows.Forms.Keys.F1,System.Windows.Forms.Keys.F2)&&owned.Count==3&&owned[TradeHelperHotkeys.Stop]=="16384:114","trade helper reserves plain F3 as Stop alongside Buy and Sell");
                Check(keys.Acquire(System.Windows.Forms.Keys.F1,System.Windows.Forms.Keys.F2)&&owned.Count==3,"repeated shortcut acquisition does not leak registrations");keys.Dispose();Check(owned.Count==0,"stopping trading releases F3 for the game and hunt mana hotkey");
            }
            foreach(int conflict in new[]{TradeHelperHotkeys.Stop,TradeHelperHotkeys.Buy,TradeHelperHotkeys.Sell}){
                owned.Clear();using(var keys=new TradeHelperHotkeys(delegate(int id,uint modifiers,uint key){if(id==conflict)return false;owned.Add(id,"owned");return true;},delegate(int id){owned.Remove(id);}))
                    Check(!keys.Acquire(System.Windows.Forms.Keys.F1,System.Windows.Forms.Keys.F2)&&owned.Count==0&&!keys.Available,"a shortcut conflict at "+conflict+" rolls back every helper shortcut");
            }
            Check(!TradeMacrosPanel.ValidKey(System.Windows.Forms.Keys.F3)&&TradeMacrosPanel.ValidKey(System.Windows.Forms.Keys.Control|System.Windows.Forms.Keys.F3),"plain F3 cannot start trading while existing modified F3 bindings remain valid");
        }
        static void ConfirmedSwaps(){
            {
                var scene=Tree();var input=new Sink();bool mismatch=false;
                input.AfterDrag=delegate{
                    scene.Children[0].ItemId=0;scene.Children[0].ItemAddress=0;
                    scene.Children[1].ItemId=2854;scene.Children[1].ItemAddress=55;
                };
                var port=new ClientTradeMacroPort(new Client(),input,delegate{
                    if(mismatch){mismatch=false;scene.Children[1].ItemAddress=66;throw new UiWidgetMismatchException();}
                    return scene;
                });
                var bag=new Point(110,110);var top=new Point(210,110);
                port.Drag(bag,top,CancellationToken.None,0,confirmAt:top);
                mismatch=true;
                Reject(()=>port.ReturnBackpack(top,bag,bag,0,CancellationToken.None),"first recovered return read must match the confirmed pickup");
                Check(input.Down==1,"substituted backpack never receives a return drag");
            }
            foreach(int failureAt in new[]{1,2,3,4}){
                var scene=Tree();var input=new Sink();int reads=0;
                input.AfterDrag=delegate{
                    scene.Children[0].ItemId=0;scene.Children[0].ItemAddress=0;
                    scene.Children[1].ItemId=2854;scene.Children[1].ItemAddress=22;
                };
                var port=new ClientTradeMacroPort(new Client(),input,delegate{
                    if(++reads==failureAt)throw new InvalidOperationException("Game map UI: unstable after 3 read attempts.",new UiWidgetMismatchException());
                    return scene;
                });
                port.ReturnBackpack(new Point(110,110),new Point(210,110),new Point(210,110),0,CancellationToken.None);
                Check(port.MoveConfirmed&&input.Drags==1&&input.Down==1&&input.Clicks==0&&reads==5,
                    "transient UI mismatch at return read "+failureAt+" resumes one verified drag without repeating trade input");
            }
            {
                var scene=Tree();var input=new Sink();int reads=0;
                var port=new ClientTradeMacroPort(new Client(),input,delegate{
                    if(++reads==2){scene.Children[0].ItemAddress=99;throw new UiWidgetMismatchException();}
                    return scene;
                });
                Reject(()=>port.ReturnBackpack(new Point(110,110),new Point(210,110),new Point(210,110),0,CancellationToken.None),
                    "replacement backpack during UI recovery is rejected");
                Check(input.Down==0,"changed return source prevents mouse-down");
            }
            {
                var scene=Tree();var input=new Sink();int reads=0;
                var port=new ClientTradeMacroPort(new Client(),input,delegate{
                    if(++reads==4)throw new UiWidgetMismatchException();
                    return scene;
                },sourceWaitMs:10);
                Reject(()=>port.ReturnBackpack(new Point(110,110),new Point(210,110),new Point(210,110),0,CancellationToken.None),
                    "uncertain return after snapshot interruption stops");
                Check(input.Drags==1&&input.Down==1,"uncertain return never replays a drag");
            }
            using(var cancel=new CancellationTokenSource()){
                var input=new Sink();
                var port=new ClientTradeMacroPort(new Client(),input,delegate{cancel.Cancel();throw new UiWidgetMismatchException();});
                bool stopped=false;
                try{port.ReturnBackpack(new Point(110,110),new Point(210,110),new Point(210,110),0,cancel.Token);}
                catch(OperationCanceledException){stopped=true;}
                Check(stopped&&input.Down==0,"stop interrupts return snapshot recovery before input");
            }
            var retryTree=Tree();retryTree.Children[0].ItemId=0;retryTree.Children[0].ItemAddress=0;
            int retryReads=0;var retrySink=new Sink();
            retrySink.AfterDrag=delegate{retryTree.Children[0].ItemId=0;retryTree.Children[0].ItemAddress=0;retryTree.Children[1].ItemId=2854;retryTree.Children[1].ItemAddress=22;};
            var retryPort=new ClientTradeMacroPort(new Client(),retrySink,delegate{if(++retryReads==3){retryTree.Children[0].ItemId=2854;retryTree.Children[0].ItemAddress=22;}return retryTree;},confirmBackpackSwaps:true);
            retryPort.Drag(new Point(110,110),new Point(210,110),CancellationToken.None,0);
            Check(retryReads>=4&&retrySink.Drags==1,"strict confirmation retains the empty-source wait and sends a single drag after the slot updates");
            foreach(bool maximum in new[]{false,true}){
                var tree=Tree();tree.Children[1].ItemId=2854;tree.Children[1].ItemAddress=33;
                var sink=new Sink();
                sink.AfterDrag=delegate{
                    int id=tree.Children[0].ItemId;long address=tree.Children[0].ItemAddress;
                    tree.Children[0].ItemId=tree.Children[1].ItemId;tree.Children[0].ItemAddress=tree.Children[1].ItemAddress;
                    tree.Children[1].ItemId=id;tree.Children[1].ItemAddress=address;
                };
                var messages=new List<string>();
                var port=new ClientTradeMacroPort(new Client(),sink,delegate{return tree;},messages.Add,maxSpeed:maximum,confirmBackpackSwaps:true);
                port.Drag(new Point(110,110),new Point(210,110),CancellationToken.None,0);
                port.Drag(new Point(210,110),new Point(110,110),CancellationToken.None,0);
                Check(sink.Drags==2&&tree.Children[0].ItemAddress==22&&messages.Count==2,"confirmed swaps verify both backpack identities and the return in "+(maximum?"MAX":"normal")+" mode");
            }
            var appendTree=Tree();appendTree.Children.Add(new UiWidgetSnapshot {Address=88,Id="item7",IsItem=true,Bounds=new Rectangle(400,100,32,32),Visible=true,Enabled=true});
            var appendSink=new Sink();appendSink.AfterDrag=delegate{appendTree.Children[0].ItemId=0;appendTree.Children[0].ItemAddress=0;appendTree.Children[1].ItemId=2854;appendTree.Children[1].ItemAddress=22;};
            var appendPort=new ClientTradeMacroPort(null,appendSink,delegate{return appendTree;},maxSpeed:true,confirmBackpackSwaps:true);
            appendPort.Drag(new Point(110,110),new Point(410,110),CancellationToken.None,0,confirmAt:new Point(210,110));
            Check(appendSink.Drags==1,"container append is confirmed at the saved take-back slot instead of the empty drop slot");
            var repeatedTree=Tree();var repeatedSink=new Sink();
            repeatedSink.AfterDrag=delegate{
                int id=repeatedTree.Children[0].ItemId;long address=repeatedTree.Children[0].ItemAddress;
                repeatedTree.Children[0].ItemId=repeatedTree.Children[1].ItemId;repeatedTree.Children[0].ItemAddress=repeatedTree.Children[1].ItemAddress;
                repeatedTree.Children[1].ItemId=id;repeatedTree.Children[1].ItemAddress=address;
            };
            var repeatedPort=new ClientTradeMacroPort(null,repeatedSink,delegate{return repeatedTree;},maxSpeed:true,confirmBackpackSwaps:true);
            repeatedPort.Drag(new Point(110,110),new Point(210,110),CancellationToken.None,0);
            repeatedPort.Drag(new Point(210,110),new Point(110,110),CancellationToken.None,0);
            Reject(delegate{repeatedPort.Drag(new Point(110,110),new Point(210,110),CancellationToken.None,0);},"the same backpack cannot silently consume multiple completed loops");
            Check(repeatedSink.Drags==2&&!repeatedPort.DragMayHaveStarted,"repeated backpack is detected before another drag");
            var delayedTree=Tree();var delayedSink=new Sink();bool sent=false;int afterReads=0;
            delayedSink.AfterDrag=delegate{sent=true;};
            var delayedPort=new ClientTradeMacroPort(null,delayedSink,delegate{
                if(sent&&++afterReads==3){delayedTree.Children[0].ItemId=0;delayedTree.Children[0].ItemAddress=0;delayedTree.Children[1].ItemId=2854;delayedTree.Children[1].ItemAddress=22;}
                return delayedTree;
            },maxSpeed:true,confirmBackpackSwaps:true);
            delayedPort.Drag(new Point(110,110),new Point(210,110),CancellationToken.None,0);
            Check(delayedSink.Drags==1&&afterReads==3,"delayed inventory update is awaited without repeating the drag");

            var settings=Config();settings.BuyLoops=2;settings.BuyClicks=4;
            settings.Points[0]=new TradeMacroPoint {X=110,Y=110};settings.Points[1]=new TradeMacroPoint {X=210,Y=110};settings.Points[2]=new TradeMacroPoint {X=310,Y=110};settings.Points[3]=new TradeMacroPoint {X=210,Y=110};settings.Points[4]=new TradeMacroPoint {X=110,Y=110};
            foreach(bool failReturn in new[]{false,true}){
                var tree=Tree();var sink=new Sink();
                sink.AfterDrag=delegate{
                    if(failReturn&&sink.Drags==1){tree.Children[0].ItemId=0;tree.Children[0].ItemAddress=0;tree.Children[1].ItemId=2854;tree.Children[1].ItemAddress=22;}
                    else if(!failReturn){tree.Children[1].ItemId=2854;tree.Children[1].ItemAddress=99;}
                };
                var port=new ClientTradeMacroPort(null,sink,delegate{return tree;},maxSpeed:true,confirmBackpackSwaps:true);
                var engine=new TradeMacroEngine(port,settings);bool rejected=false;
                try{engine.Run(1,CancellationToken.None);}catch(InvalidOperationException e){rejected=e.Message.Contains("swap not confirmed");}
                Check(rejected&&engine.NeedsReturn&&sink.Drags==(failReturn?2:1)&&sink.Clicks==(failReturn?4:0),failReturn?"unconfirmed return stops before the next backpack":"wrong equipped item stops before any purchase clicks");
            }
            var emptyTree=Tree();emptyTree.Children[0].ItemId=0;emptyTree.Children[0].ItemAddress=0;var emptySink=new Sink();
            var emptyPort=new ClientTradeMacroPort(null,emptySink,delegate{return emptyTree;},maxSpeed:true,confirmBackpackSwaps:true);
            Reject(delegate{emptyPort.Drag(new Point(110,110),new Point(210,110),CancellationToken.None);},"MAX confirmation refuses an empty pickup slot");
            Check(emptySink.Down==0&&!emptyPort.DragMayHaveStarted,"empty pickup cannot silently consume a loop");
            using(var stop=new CancellationTokenSource()){
                var tree=Tree();var sink=new Sink();sink.AfterDrag=stop.Cancel;
                var port=new ClientTradeMacroPort(null,sink,delegate{return tree;},maxSpeed:true,confirmBackpackSwaps:true);bool stopped=false;
                try{port.Drag(new Point(110,110),new Point(210,110),stop.Token);}catch(OperationCanceledException){stopped=true;}
                Check(stopped&&sink.Clicks==0&&sink.Drags==1,"F3 cancels a pending confirmation without purchase clicks or repeated drags");
            }
            Check(new TradeMacroSettings().ConfirmBackpackSwaps&&settings.Copy().ConfirmBackpackSwaps,"backpack confirmation defaults on and survives settings serialization");
        }
        static void Coins(){
            var scheduledClient=new Client {CoinId=3035};var scheduledSink=new Sink();
            var scheduledCoins=new CoinConverter(scheduledClient,scheduledSink,delegate{return 0L;},delegate{},delegate{return true;},delegate{return true;});
            // Normal scans can have a pending deadline when the fifth Sell loop completes.
            scheduledClient.Count=99;scheduledCoins.Tick(CancellationToken.None);scheduledClient.Count=100;
            scheduledSink.AfterClick=delegate{if(scheduledSink.Clicks==1)scheduledClient.Instance="second-full-platinum";else scheduledClient.CoinId=3043;};
            Check(scheduledCoins.ConvertPlatinumStacks(CancellationToken.None)==2&&scheduledSink.Clicks==2&&scheduledSink.LastKind==VerifiedClickKind.CoinConvert,"Sell checkpoint handles all fresh full platinum stacks despite the idle scan deadline");
            Check(scheduledCoins.ConvertPlatinumStacks(CancellationToken.None)==0&&scheduledSink.Clicks==2,"checkpoint never converts crystal back to platinum");
            scheduledClient=new Client {CoinId=3035};scheduledSink=new Sink();
            scheduledCoins=new CoinConverter(scheduledClient,scheduledSink,delegate{return 0L;},delegate{},delegate{return true;},delegate{return true;});
            Check(scheduledCoins.ConvertPlatinumStacks(CancellationToken.None)==1&&scheduledSink.Clicks==1,"checkpoint does not repeatedly click an unchanged platinum stack");
            scheduledClient=new Client();scheduledSink=new Sink();
            scheduledCoins=new CoinConverter(scheduledClient,scheduledSink,delegate{return 0L;},delegate{},delegate{return true;},delegate{return true;});
            Check(scheduledCoins.ConvertPlatinumStacks(CancellationToken.None)==0&&scheduledSink.Clicks==0,"platinum checkpoint leaves gold stacks for normal conversion");
            scheduledClient.CoinId=3035;scheduledClient.Hidden=true;
            Check(scheduledCoins.ConvertPlatinumStacks(CancellationToken.None)==0&&scheduledSink.Clicks==0,"checkpoint cannot click a hidden platinum stack");
            scheduledClient.Hidden=false;
            scheduledCoins=new CoinConverter(scheduledClient,scheduledSink,delegate{return 0L;},delegate{},delegate{return true;},delegate{return false;});
            Check(scheduledCoins.ConvertPlatinumStacks(CancellationToken.None)==0&&scheduledSink.Clicks==0,"checkpoint respects the platinum conversion checkbox");
            long now=0;bool enabled=true,platinum=true,allowed=true;var client=new Client();var sink=new Sink();
            var converter=new CoinConverter(client,sink,delegate{return now;},delegate{},delegate{return enabled;},delegate{return platinum;},delegate{return allowed;});
            Check(converter.Tick(CancellationToken.None)&&sink.Clicks==1&&sink.Last==new Point(216,116),"a visible stack of exactly 100 gold receives a verified right-click");
            Check(!converter.Tick(CancellationToken.None)&&client.UiReads==2,"coin scanning is rate-limited between Lua decisions");now=1100;
            Check(!converter.Tick(CancellationToken.None)&&sink.Clicks==1,"an unchanged full stack is not clicked repeatedly or reported as converted");
            enabled=false;converter.Tick(CancellationToken.None);enabled=true;
            Check(converter.Tick(CancellationToken.None)&&sink.Clicks==2,"explicitly toggling the coin helper off and on permits a manual retry");
            now=2200;client.CoinId=3035;client.Instance="platinum";Check(converter.Tick(CancellationToken.None)&&sink.Clicks==3,"a new full platinum stack can be converted to crystal");
            now=3300;client.CoinId=3043;client.Instance="crystal";Check(!converter.Tick(CancellationToken.None)&&sink.Clicks==3,"crystal coins are never right-clicked back into platinum");
            client=new Client();sink=new Sink();now=0;
            converter=new CoinConverter(client,sink,delegate{return now;},delegate{},delegate{return true;},delegate{return true;});
            Check(converter.Tick(CancellationToken.None),"coin backlog starts immediately");client.Instance="next-stack";now=299;
            Check(!converter.Tick(CancellationToken.None)&&sink.Clicks==1,"coin backlog retains a 300 ms minimum pause");now=300;
            Check(converter.Tick(CancellationToken.None)&&sink.Clicks==2,"a fresh full stack is handled after 300 ms");now=600;
            Check(!converter.Tick(CancellationToken.None)&&sink.Clicks==2,"faster conversion still skips unchanged stacks");int reads=client.UiReads;now=900;
            Check(!converter.Tick(CancellationToken.None)&&client.UiReads==reads,"idle coin scanning returns to the one-second interval");
            foreach(string reason in new[]{"99","crystal","platinum-off","hidden","covered","transient","corpse","walking","health","threat","target","disabled","busy"}){
                client=new Client();sink=new Sink();enabled=true;platinum=true;allowed=true;
                if(reason=="99")client.Count=99;if(reason=="crystal")client.CoinId=3043;if(reason=="platinum-off"){client.CoinId=3035;platinum=false;}
                if(reason=="hidden")client.Hidden=true;if(reason=="covered")client.Covered=true;if(reason=="transient")client.Transient=true;if(reason=="corpse")client.BagName="dead rat";if(reason=="walking")client.Walking=true;if(reason=="health")client.Health=20;if(reason=="threat")client.Threat=true;if(reason=="target")client.Target=17;if(reason=="disabled")enabled=false;if(reason=="busy")allowed=false;
                converter=new CoinConverter(client,sink,delegate{return now;},delegate{},delegate{return enabled;},delegate{return platinum;},delegate{return allowed;});
                Check(!converter.Tick(CancellationToken.None)&&sink.Clicks==0,"coin helper skips "+reason);
                if(reason=="disabled")Check(client.UiReads==0&&client.WorldReads==0,"disabled coin helper performs no client reads");
                if(reason=="99"||reason=="crystal"||reason=="platinum-off"||reason=="busy"||reason=="walking")Check(client.UiReads==0,"coin helper avoids UI scans for "+reason);
            }
            foreach(string reason in new[]{"count","identity","position","threat"}){
                client=new Client();sink=new Sink();enabled=true;platinum=true;allowed=true;
                sink.Before=delegate{if(reason=="count")client.Count=99;if(reason=="identity")client.Instance="replacement";if(reason=="position")client.SlotBounds.Offset(1,0);if(reason=="threat")client.Threat=true;};
                converter=new CoinConverter(client,sink,delegate{return now;},delegate{},delegate{return enabled;},delegate{return platinum;},delegate{return allowed;});
                Check(!converter.Tick(CancellationToken.None)&&sink.Down==0,"coin helper rechecks "+reason+" before pressing");
            }
            using(var stop=new CancellationTokenSource()){
                client=new Client();sink=new Sink();sink.Before=stop.Cancel;converter=new CoinConverter(client,sink,delegate{return now;},delegate{},delegate{return true;},delegate{return true;});bool stopped=false;
                try{converter.Tick(stop.Token);}catch(OperationCanceledException){stopped=true;}Check(stopped&&sink.Clicks==0,"Stop cancels coin input before mouse-down");
            }
        }
    }
}
