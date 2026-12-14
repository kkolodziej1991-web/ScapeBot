using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Web.Script.Serialization;

namespace LuaActions {
    public sealed class TradeMacroPoint {
        public int X=-1,Y=-1;
        [ScriptIgnore] public Point Point {get{return new Point(X,Y);}}
    }
    public sealed class TradeMacroSettings {
        public int Width,Height,BuyLoops=20,BuyClicks=6;
        public bool SetBuyQuantityMaximum;
        public bool SetSellQuantityMaximum;
        public TradeMacroPoint SellQuantityPoint=new TradeMacroPoint();
        public TradeMacroPoint SellQuantityEndPoint=new TradeMacroPoint();
        public TradeMacroPoint MaximumClickPoint=new TradeMacroPoint();
        public bool MaximumClickControl=true;
        public bool ContainerSequenceEnabled;
        public int ContainerCount=7,ContainerSettleMs=300;
        public TradeMacroPoint[] ContainerPoints=CreateContainerPoints();
        static TradeMacroPoint[] CreateContainerPoints(){var values=new TradeMacroPoint[21];for(int i=0;i<values.Length;i++)values[i]=new TradeMacroPoint();return values;}
        public int BuyKey=112,SellKey=113;
        public bool ConvertGold=true,ConvertPlatinum=true;
        public bool ExperimentalFastInput;
        public bool ExperimentalFewerReads;
        public bool ExperimentalMaxSpeed;
        public bool ExperimentalQuantityShortcut=true;
        public bool ExperimentalQueuedBuy;
        public bool SkipDisabledClicks;
        public bool MinimalDelays;
        public bool MonitorTradeSlots;
        internal TradeMacroSettings ForRun(){
            var run=Copy();
            if(!MinimalDelays)return run;
            run.ExperimentalFastInput=true;
            run.ExperimentalFewerReads=true;
            run.ExperimentalQueuedBuy=false;
            run.ExperimentalMaxSpeed=false;
            var d=run.Delays;
            d.BuyStartMs=d.SellStartMs=d.BuyAfterTakeMs=d.SellAfterTakeMs=0;
            d.BuyTakeDragMs=d.SellTakeDragMs=d.BuyReturnDragMs=d.SellReturnDragMs=0;
            d.BuyClickGapMs=d.BuyBeforeReturnMs=d.BuyEndMs=d.SellEndMs=0;
            // A delivered click can still be pending in the game client.
            if(run.ExperimentalConfirmedTrade)d.ReturnSettleMs=0;
            else d.ReturnSettleMs=Math.Min(20,d.ReturnSettleMs);
            return run;
        }
        public bool ExperimentalConfirmedTrade;
        public bool ConfirmBackpackSwaps=true;
        public bool ExperimentalReducedMouseMoves;
        public TradeMacroPoint[] Points=EmptyPoints();
        public TradeMacroDelays Delays=new TradeMacroDelays();
        [ScriptIgnore] public bool RecoveredFromBackup;
        internal static TradeMacroPoint[] EmptyPoints(){var points=new TradeMacroPoint[12];for(int i=0;i<points.Length;i++)points[i]=new TradeMacroPoint();return points;}
        public static TradeMacroSettings Load(string root){
            string path=Path.Combine(root,"trade-macros.json");
            if(!File.Exists(path)&&!File.Exists(path+".bak"))return new TradeMacroSettings();
            try{if(File.Exists(path))return ReadFile(path);}
            catch(InvalidDataException){if(!File.Exists(path+".bak"))throw;}
            var backup=ReadFile(path+".bak");backup.RecoveredFromBackup=true;return backup;
        }
        static TradeMacroSettings ReadFile(string path){
            if(new FileInfo(path).Length>16384)throw new InvalidDataException("Trade macro settings are too large.");
            TradeMacroSettings result;
            try{result=new JavaScriptSerializer().Deserialize<TradeMacroSettings>(File.ReadAllText(path));}
            catch(ArgumentException e){throw new InvalidDataException("Invalid trade macro settings JSON.",e);}
            catch(InvalidOperationException e){throw new InvalidDataException("Invalid trade macro settings JSON.",e);}
            if(result==null)throw new InvalidDataException("Invalid trade macro settings.");result.Validate();return result;
        }
        public void Validate(){
            if(MaximumClickPoint==null||MaximumClickPoint.X < -1||MaximumClickPoint.Y < -1||MaximumClickPoint.X>32767||MaximumClickPoint.Y>32767)throw new InvalidDataException("Invalid maximum-quantity click point.");
            if(Width<0||Height<0||Width>16384||Height>16384||BuyLoops<1||BuyLoops>100||BuyClicks<1||BuyClicks>100||Points==null||Points.Length!=12)throw new InvalidDataException("Invalid trade macro settings.");
            foreach(var p in Points)if(p==null||p.X < -1||p.Y < -1||p.X>32767||p.Y>32767)throw new InvalidDataException("Invalid trade macro point.");
            if(SellQuantityPoint==null||SellQuantityPoint.X < -1||SellQuantityPoint.Y < -1||SellQuantityPoint.X>32767||SellQuantityPoint.Y>32767)throw new InvalidDataException("Invalid Sell quantity point.");
            if(SellQuantityEndPoint==null||SellQuantityEndPoint.X < -1||SellQuantityEndPoint.Y < -1||SellQuantityEndPoint.X>32767||SellQuantityEndPoint.Y>32767)throw new InvalidDataException("Invalid Sell quantity drag endpoint.");
            if(!ValidKey((System.Windows.Forms.Keys)BuyKey)||!ValidKey((System.Windows.Forms.Keys)SellKey)||BuyKey==SellKey)throw new InvalidDataException("Choose different Buy and Sell hotkeys; F8 is reserved for Stop.");
            if(ContainerCount<1||ContainerCount>20||ContainerSettleMs<50||ContainerSettleMs>10000||ContainerPoints==null||ContainerPoints.Length!=21)throw new InvalidDataException("Invalid container sequence settings.");
            foreach(var point in ContainerPoints)if(point==null||point.X < -1||point.Y < -1||point.X>32767||point.Y>32767)throw new InvalidDataException("Invalid container navigation point.");
            if(Delays==null)Delays=new TradeMacroDelays();Delays.Validate();
        }
        internal static bool ValidKey(System.Windows.Forms.Keys value){var code=value&System.Windows.Forms.Keys.KeyCode;return code>=System.Windows.Forms.Keys.F1&&code<=System.Windows.Forms.Keys.F24&&code!=System.Windows.Forms.Keys.F8&&(value&~(System.Windows.Forms.Keys.KeyCode|System.Windows.Forms.Keys.Control|System.Windows.Forms.Keys.Shift|System.Windows.Forms.Keys.Alt))==0;}
        public TradeMacroSettings Copy(){return new JavaScriptSerializer().Deserialize<TradeMacroSettings>(new JavaScriptSerializer().Serialize(this));}
        public void Save(string root){
            Validate();string path=Path.Combine(root,"trade-macros.json"),temp=path+".tmp";
            string backup=path+".bak";
            if(File.Exists(path))try{ReadFile(path);}catch(InvalidDataException){backup=null;}
            File.WriteAllText(temp,new JavaScriptSerializer().Serialize(this));if(File.Exists(path))File.Replace(temp,path,backup);else File.Move(temp,path);
        }
        internal void RequireSequence(int sequence,Size size){
            Validate();if(sequence!=1&&sequence!=2)throw new ArgumentException("Choose Buy or Sell.");
            if(size!=new Size(Width,Height))throw new InvalidOperationException("Record the points again for this game window size.");
            int[] required=sequence==1 ? new[]{0,1,2,3,4} : new[]{5,6,2,10,11};
            foreach(int index in required)if(!new Rectangle(Point.Empty,size).Contains(Points[index].Point))throw new InvalidOperationException("Record all points for the selected sequence, including the shared Buy/Sell button.");
            bool needsQuantity=sequence==1?SetBuyQuantityMaximum:SetSellQuantityMaximum;
            if(needsQuantity&&ExperimentalQuantityShortcut&&(MaximumClickPoint.X>=0||MaximumClickPoint.Y>=0)){
                if(!new Rectangle(Point.Empty,size).Contains(MaximumClickPoint.Point))throw new InvalidOperationException("Record the maximum-quantity click point inside the game window.");
                return;
            }
            if(needsQuantity&&(!new Rectangle(Point.Empty,size).Contains(SellQuantityPoint.Point)||!new Rectangle(Point.Empty,size).Contains(SellQuantityEndPoint.Point)||SellQuantityEndPoint.X<=SellQuantityPoint.X||SellQuantityEndPoint.Y!=SellQuantityPoint.Y))throw new InvalidOperationException("Record the Buy/Sell quantity slider handle at 1 and its right endpoint on the same horizontal line.");
        }
        internal void ImportAhk(Rectangle client,Rectangle window){
            int[,] original={{2529,859},{2499,360},{795,637},{2497,358},{2538,867},{2528,852},{2427,504},{595,386},{749,641},{756,641},{2419,514},{2525,864}};
            Width=client.Width;Height=client.Height;
            for(int i=0;i<12;i++){Points[i].X=original[i,0]+(i<5?0:window.Left)-client.Left;Points[i].Y=original[i,1]+(i<5?0:window.Top)-client.Top;}
            foreach(var p in Points)if(p.X<0||p.Y<0||p.X>=Width||p.Y>=Height){Points=EmptyPoints();throw new InvalidOperationException("The AHK points do not fit this window. Record the points with Capture instead.");}
        }
    }
    internal interface ITradeMacroPort {
        Size Size {get;}
        bool DragMayHaveStarted {get;}
        void Wait(int ms,CancellationToken token,bool applyInMax=false);
        void Drag(Point from,Point to,CancellationToken token,int settleMs=50,bool quantitySlider=false,Point? confirmAt=null);
        void Click(Point point,CancellationToken token);
    }
    internal interface ITradeContainerNavigation {void Navigate(Point point,bool open,int settleMs,CancellationToken token);}
    internal interface ITradeBackpackReturnPort {void ReturnBackpack(Point from,Point to,Point nextTake,int settleMs,CancellationToken token);}
    internal interface ITradeQuantityShortcutSink {void SetMaximum(Point point,Action verify,CancellationToken token);}
    internal interface ITradeBuyBurstPort {void BuyBurst(Point point,int count,int gap,CancellationToken token);}
    internal interface ITradeBuyBurstSink {void BuyBurst(Point point,int count,int gap,Action verify,CancellationToken token);}
    internal interface ITradeControlText {string TradeControlText(UiWidgetSnapshot widget);}
    internal interface ITradeConfirmedPort {void PrepareConfirmed(int sequence,CancellationToken token);void ConfirmedClick(Point point,int sequence,bool maximum,CancellationToken token);}
    internal interface ITradeMacroDragSink {
        bool DragTrade(Point from,Point to,int settleMs,Func<bool> verify,CancellationToken token,bool fastInput=false,bool maxSpeed=false);
    }
    internal sealed class PickupTimeout : InvalidOperationException {
        internal PickupTimeout(string message):base(message){}
    }
    internal sealed class TradeMacroEngine {
        int containerIndex;
        internal Action<string,CancellationToken> WaitForResume;
        readonly ITradeMacroPort port;readonly TradeMacroSettings settings;
        public bool NeedsReturn {get;private set;}
        public string CurrentAction {get;private set;}
        public TradeMacroEngine(ITradeMacroPort port,TradeMacroSettings settings){this.port=port;this.settings=settings.Copy();}
        public void RunContainers(int sequence,CancellationToken token,Action<int,int,int,int> progress=null,Action<CancellationToken> betweenLoops=null){
            if(!settings.ContainerSequenceEnabled){Run(sequence,token,progress==null?null:(Action<int,int>)delegate(int done,int total){progress(1,1,done,total);},betweenLoops);return;}
            settings.Validate();settings.RequireSequence(sequence,port.Size);
            var navigation=port as ITradeContainerNavigation;if(navigation==null)throw new InvalidOperationException("Container navigation unavailable.");
            for(int i=0;i<settings.ContainerCount;i++)RequireNavigationPoint(settings.ContainerPoints[i]);
            RequireNavigationPoint(settings.ContainerPoints[20]);
            for(int index=0;index<settings.ContainerCount;index++){
                token.ThrowIfCancellationRequested();CurrentAction="Container "+(index+1)+"/"+settings.ContainerCount+": open";
                containerIndex=index;
                var clientPort=port as ClientTradeMacroPort;
                if(clientPort!=null)clientPort.TrackOpening=WaitForResume!=null;
                navigation.Navigate(settings.ContainerPoints[index].Point,true,settings.ContainerSettleMs,token);
                int current=index+1;
                try{Run(sequence,token,progress==null?null:(Action<int,int>)delegate(int done,int total){progress(current,settings.ContainerCount,done,total);},betweenLoops);}
                catch{CurrentAction="Container "+current+"/"+settings.ContainerCount+": "+CurrentAction;throw;}
                CurrentAction="Container "+current+"/"+settings.ContainerCount+": return";
                navigation.Navigate(settings.ContainerPoints[20].Point,false,settings.ContainerSettleMs,token);
            }
        }
        void RequireNavigationPoint(TradeMacroPoint point){if(!new Rectangle(Point.Empty,port.Size).Contains(point.Point))throw new InvalidOperationException("Record every selected container and the return click before starting.");}
        public void Run(int sequence,CancellationToken token,Action<int,int> progress=null,Action<CancellationToken> betweenLoops=null){
            settings.RequireSequence(sequence,port.Size);var p=settings.Points;var d=settings.Delays;
            if(settings.ExperimentalConfirmedTrade){
                var confirmed=port as ITradeConfirmedPort;
                if(confirmed==null)throw new InvalidOperationException("Confirmed trade is unavailable for this input backend.");
                confirmed.PrepareConfirmed(sequence,token);
            }
            // Keep the existing saved field name; its value now applies to both sequences.
            int loops=settings.BuyLoops;
            for(int n=0;n<loops;n++){
                string prefix=(sequence==1?"Buy":"Sell")+" loop "+(n+1)+"/"+loops+": ";CurrentAction=prefix+"take backpack";
                token.ThrowIfCancellationRequested();port.Wait(sequence==1?d.BuyStartMs:d.SellStartMs,token);
                // A failed/aborted drag may already have reached the client.
                // Never send an automatic reverse drag after cancellation.
                var live=port as ClientTradeMacroPort;
                bool automatic=true;
                while(true){
                    token.ThrowIfCancellationRequested();
                    try{port.Drag(p[sequence==1?0:5].Point,p[sequence==1?1:6].Point,token,sequence==1?d.BuyTakeDragMs:d.SellTakeDragMs,confirmAt:p[sequence==1?3:10].Point);NeedsReturn=true;break;}
                    catch(PickupTimeout){
                        if(port.DragMayHaveStarted||live==null||WaitForResume==null||settings.ExperimentalConfirmedTrade)throw;
                        var pickup=p[sequence==1?0:5].Point;
                        string position=(settings.ContainerSequenceEnabled?"Container "+(containerIndex+1)+"/"+settings.ContainerCount+" - ":"")+prefix;
                        if(automatic){
                            automatic=false;
                            live.RecoverPickup(pickup,n==0&&settings.ContainerSequenceEnabled,settings.ContainerSettleMs,position,token);
                        }else{
                            WaitForResume(position+"Empty pickup slot. Open the correct container and check the next backpack, then press Resume.",token);
                            live.ValidateResume(sequence,p[2].Point,token);
                        }
                    }
                    catch{NeedsReturn=port.DragMayHaveStarted;throw;}
                }
                AfterMove(sequence==1?d.BuyAfterTakeMs:d.SellAfterTakeMs,token);
                if(sequence==1){
                    if(settings.SetBuyQuantityMaximum){
                        CurrentAction=prefix+"set Buy quantity to maximum";
                        port.Drag(settings.SellQuantityPoint.Point,settings.SellQuantityEndPoint.Point,token,0,true);
                    }
                    if(settings.ExperimentalQueuedBuy&&!settings.SkipDisabledClicks&&!settings.ExperimentalConfirmedTrade){
                        var burst=port as ITradeBuyBurstPort;if(burst==null)throw new InvalidOperationException("Queued Buy is unavailable for this input backend.");
                        CurrentAction=prefix+"queued Buy burst";burst.BuyBurst(p[2].Point,settings.BuyClicks,d.BuyClickGapMs,token);
                    }else{
                        // Give the client time to process each unconfirmed fill, including the last one.
                        // Sell shares the saved gap, so apply this floor only here.
                        int gap=settings.MinimalDelays&&!settings.ExperimentalConfirmedTrade?Math.Max(10,d.BuyClickGapMs):d.BuyClickGapMs;
                        for(int click=0;click<settings.BuyClicks;click++){
                            CurrentAction=prefix+"purchase click "+(click+1)+"/"+settings.BuyClicks;
                            if(TradeClick(p[2].Point,sequence,token))break;
                            port.Wait(gap,token);
                        }
                    }
                    CurrentAction=prefix+"return backpack";
                    port.Wait(d.BuyBeforeReturnMs,token);
                    if(d.ReturnSettleMs>0)port.Wait(d.ReturnSettleMs,token,true);
                    ReturnBackpack(p[3].Point,p[4].Point,p[0].Point,d.BuyReturnDragMs,token);NeedsReturn=false;AfterMove(d.BuyEndMs,token);
                }else{
                    if(settings.SetSellQuantityMaximum){
                        CurrentAction=prefix+"set Sell quantity to maximum";
                        port.Drag(settings.SellQuantityPoint.Point,settings.SellQuantityEndPoint.Point,token,0,true);
                    }
                    for(int click=0;click<settings.BuyClicks;click++){
                        CurrentAction=prefix+"sell click "+(click+1)+"/"+settings.BuyClicks;
                        if(TradeClick(p[2].Point,sequence,token))break;
                        port.Wait(d.BuyClickGapMs,token);
                    }
                    CurrentAction=prefix+"return backpack";
                    if(d.ReturnSettleMs>0)port.Wait(d.ReturnSettleMs,token,true);
                    ReturnBackpack(p[10].Point,p[11].Point,p[5].Point,d.SellReturnDragMs,token);NeedsReturn=false;if(d.SellEndMs>0)AfterMove(d.SellEndMs,token);
                }
                if(progress!=null)progress(n+1,loops);
                if(betweenLoops!=null)betweenLoops(token);
            }
        }
        void ReturnBackpack(Point from,Point to,Point nextTake,int settleMs,CancellationToken token){
            var recovery=port as ITradeBackpackReturnPort;
            if(recovery!=null)recovery.ReturnBackpack(from,to,nextTake,settleMs,token);
            else port.Drag(from,to,token,settleMs);
        }
        void AfterMove(int delay,CancellationToken token){
            var live=port as ClientTradeMacroPort;
            port.Wait(live!=null&&live.MoveConfirmed?0:delay,token);
        }
        bool TradeClick(Point point,int sequence,CancellationToken token){
            if(!settings.ExperimentalConfirmedTrade){
                var live=port as ClientTradeMacroPort;
                if(settings.SkipDisabledClicks&&live!=null)live.ClickWhenEnabled(point,sequence,token);
                else port.Click(point,token);
                return false;
            }
            var confirmed=port as ITradeConfirmedPort;
            if(confirmed==null)throw new InvalidOperationException("Confirmed trade is unavailable for this input backend.");
            confirmed.ConfirmedClick(point,sequence,sequence==1?settings.SetBuyQuantityMaximum:settings.SetSellQuantityMaximum,token);
            var result=confirmed as ClientTradeMacroPort;
            return settings.SkipDisabledClicks&&result!=null&&result.SoldOut;
        }
    }
    internal sealed class ClientTradeMacroPort : ITradeMacroPort,ITradeContainerNavigation,ITradeBackpackReturnPort,ITradeBuyBurstPort,ITradeConfirmedPort {
        readonly IClientData client;readonly IWindowActionSink sink;readonly Func<UiWidgetSnapshot> read;readonly Action<string> log;
        readonly bool fastInput,fewerReads,maxSpeed,confirmBackpackSwaps;readonly Func<long> now;
        sealed class CachedTarget {public UiWidgetSnapshot Target;public long At;}
        readonly System.Collections.Generic.Dictionary<Point,CachedTarget> targets=new System.Collections.Generic.Dictionary<Point,CachedTarget>();
        readonly System.Collections.Generic.HashSet<long> completedBackpacks=new System.Collections.Generic.HashSet<long>();
        long activeBackpack;
        long pickupItemAddress;
        readonly bool quantityShortcut;UiWidgetSnapshot quantityTree;
        readonly Point? maximumClick;readonly bool maximumClickControl;
        readonly int sourceWaitMs;
        UiWidgetSnapshot recentClick;Point recentPoint;long recentAt,uiTicks;
        internal bool MoveConfirmed {get;private set;}
        public int UiReads {get;private set;}
        internal Func<UiWidgetSnapshot,bool> SlotProbe;
        internal int ProbeReads,ProbeRefreshes,ProbeFallbacks;
        internal void WaitForSlotChange(long remaining,CancellationToken token,params UiWidgetSnapshot[] slots){
            if(SlotProbe==null){
                if(token.WaitHandle.WaitOne(20))token.ThrowIfCancellationRequested();
                return;
            }
            // Only observe while a move is pending. Rebuild the tree periodically
            // even if the client replaces a widget or reuses its item address.
            var watch=Stopwatch.StartNew();
            long limit=Math.Min(80,remaining);
            while(watch.ElapsedMilliseconds<limit){
                token.ThrowIfCancellationRequested();sink.Check();
                for(int index=0;index<slots.Length;index++){
                    var slot=slots[index];
                    if(index==2&&slot.Address==slots[1].Address)continue;
                    try{
                        ProbeReads++;
                        if(!SlotProbe(slot)){ProbeRefreshes++;return;}
                    }catch(InvalidOperationException){
                        ProbeFallbacks++;SlotProbe=null;return;
                    }
                }
                int delay=(int)Math.Min(10,limit-watch.ElapsedMilliseconds);
                if(delay>0&&token.WaitHandle.WaitOne(delay))token.ThrowIfCancellationRequested();
            }
        }
        public int ClicksSent {get;private set;}
        public int DragsSent {get;private set;}
        public long ConfiguredWaitMs {get;private set;}
        public long UiReadMilliseconds {get{return uiTicks*1000/Stopwatch.Frequency;}}
        public Size Size {get{return sink.ClientSize;}}
        public bool DragMayHaveStarted {get;private set;}
        public void PrepareConfirmed(int sequence,CancellationToken token){
            token.ThrowIfCancellationRequested();Check();var data=client as ClientData;
            if(data==null)throw new InvalidOperationException("Confirmed trade requires the live NPC state reader.");
            var view=ReadTrade(data,new System.Collections.Generic.HashSet<int>());
            if(view.TradeText!=(sequence==1?"Buy":"Sell")||view.SelectedId<=0||!VialTradeView.EmptyName(view.SelectedName)||view.Money<0||view.UnitPrice<=0)
                throw new InvalidOperationException("Confirmed trade: select an empty vial on the correct NPC tab with readable price and gold before starting. No backpack moved.");
            log("Experimental confirmed trade: strict swap identity and one outstanding transaction; queued Buy overridden. Existing delays retained. Closed backpack contents are not audited.");
        }
        internal bool SoldOut {get;private set;}
        public void ConfirmedClick(Point point,int sequence,bool maximum,CancellationToken token){
            var data=client as ClientData;
            if(data==null)throw new InvalidOperationException("Confirmed trade requires the live NPC state reader.");
            var origin=Check();var ids=new System.Collections.Generic.HashSet<int>();
            Func<VialTradeView> snapshot=delegate{token.ThrowIfCancellationRequested();var player=Check();if(player.X!=origin.X||player.Y!=origin.Y||player.Z!=origin.Z)throw new InputTargetChangedException("Player moved during confirmed trade.",null);return ReadTrade(data,ids);};
            SoldOut=TradeConfirmation.Send(snapshot,delegate(VialTradeView before){
                RequireTradePoint(before,point);
                VerifiedInput.Send(sink,point,fastInput?VerifiedClickKind.FastSequenceClick:VerifiedClickKind.SequenceClick,delegate{
                    var current=snapshot();TradeConfirmation.RequireUnchanged(before,current,sequence,maximum);RequireTradePoint(current,point);
                },token);ClicksSent++;
            },sequence,token,log,maximum:maximum);
        }
        internal static void RequireTradePoint(VialTradeView view,Point point){
            if(view==null||view.Root==null||view.Window==null||view.Trade==null||!view.Window.Visible||!view.Trade.Visible||!view.Trade.Enabled||view.Trade.Id!="tradeButton"||!view.Window.Bounds.Contains(view.Trade.Bounds)||!view.Trade.Bounds.Contains(point))
                throw new InvalidOperationException("Confirmed trade: saved Buy/Sell point must be on the visible enabled NPC trade button. No trade click sent.");
            if(!ContainsTradeWidget(view.Trade,view.Root.Hit(point)))throw new InvalidOperationException("Confirmed trade: NPC trade button is covered or the saved point targets another control. No trade click sent.");
        }
        static bool ContainsTradeWidget(UiWidgetSnapshot parent,UiWidgetSnapshot hit){if(hit==null)return false;if(parent==hit)return true;foreach(var child in parent.Children)if(ContainsTradeWidget(child,hit))return true;return false;}
        public ClientTradeMacroPort(IClientData client,IWindowActionSink sink,Func<UiWidgetSnapshot> read,Action<string> log=null,bool fastInput=false,Func<long> now=null,bool fewerReads=false,bool maxSpeed=false,bool confirmBackpackSwaps=false,bool quantityShortcut=false,int sourceWaitMs=2000,Point? maximumClick=null,bool maximumClickControl=true){if(sourceWaitMs<0||sourceWaitMs>60000)throw new ArgumentOutOfRangeException("sourceWaitMs");this.maximumClick=maximumClick;this.maximumClickControl=maximumClickControl;this.sourceWaitMs=sourceWaitMs;this.quantityShortcut=quantityShortcut;this.confirmBackpackSwaps=confirmBackpackSwaps;this.maxSpeed=maxSpeed;this.fewerReads=fewerReads||maxSpeed;this.client=client;this.sink=sink;this.read=read;this.log=log??delegate{};this.fastInput=fastInput||maxSpeed;this.now=now??delegate{return Environment.TickCount;};}
        CancellationToken? returnToken;
        Stopwatch returnRecovery;
        bool returnReadInterrupted {get{return returnRecovery!=null;}}
        UiWidgetSnapshot ReadUi(params Point[] points){
            var live=client as ClientData;
            Stopwatch retry=null;
            PlayerSnapshot origin=null;
            for(;;){
                long started=Stopwatch.GetTimestamp();
                try {
                    UiReads++;
                    var tree=live==null?read():live.TradeUi(points);
                    if(retry!=null){
                        returnToken.Value.ThrowIfCancellationRequested();
                        var current=Check();
                        if(current.X!=origin.X||current.Y!=origin.Y||current.Z!=origin.Z)
                            throw new InputTargetChangedException("Player moved during backpack return recovery.",null);
                    }
                    return tree;
                } catch(InvalidOperationException e){
                    if(!returnToken.HasValue || !UiWidgetMismatchException.CausedByMismatch(e))throw;
                    if(retry==null){
                        if(returnRecovery==null)returnRecovery=Stopwatch.StartNew();
                        retry=returnRecovery;
                        origin=Check();
                        log("Trade: unstable backpack return UI; retrying only the snapshot, without repeating trade clicks.");
                    }
                    if(retry.ElapsedMilliseconds>=1500)throw;
                } finally {uiTicks+=Stopwatch.GetTimestamp()-started;}
                var token=returnToken.Value;
                if(token.WaitHandle.WaitOne(25))token.ThrowIfCancellationRequested();
                Check();
            }
        }
        VialTradeView ReadTrade(ClientData data,System.Collections.Generic.HashSet<int> ids){long started=Stopwatch.GetTimestamp();try{UiReads++;return data.VialTrade(ids);}finally{uiTicks+=Stopwatch.GetTimestamp()-started;}}
        PlayerSnapshot Check(){sink.Check();var p=client.Player();PlayerSafety.RequireAlive(p);if(p.Walking||p.Health*100/p.MaxHealth<50)throw new InvalidOperationException("Stand still with sufficient HP while trading.");return p;}
        public void Wait(int ms,CancellationToken token,bool applyInMax=false){
            token.ThrowIfCancellationRequested();sink.Check();if(maxSpeed&&!applyInMax)return;
            ConfiguredWaitMs+=ms;
            for(int left=ms;left>0;left-=10){token.ThrowIfCancellationRequested();sink.Check();if(token.WaitHandle.WaitOne(Math.Min(left,10)))token.ThrowIfCancellationRequested();}
        }
        static UiWidgetSnapshot ItemAncestor(UiWidgetSnapshot node,UiWidgetSnapshot hit,out bool found){
            found=node==hit;if(found)return node.IsItem?node:null;
            foreach(var child in node.Children){bool contains;var result=ItemAncestor(child,hit,out contains);if(contains){found=true;return result??(node.IsItem?node:null);}}
            return null;
        }
        static void RequireEnabled(UiWidgetSnapshot hit,Point point,string role){
            if(hit.Enabled)return;
            string control=hit.Id=="sellAllButton"?"NPC 'All' button":hit.Id=="tradeButton"?"NPC Buy/Sell button":"control '"+hit.Id+"'";
            throw new InvalidOperationException(role+" at "+point.X+", "+point.Y+" targets the disabled "+control+". "+(hit.Id=="sellAllButton"||hit.Id=="tradeButton"?"Select the intended NPC tab and an item first. Record an item-row click if the sequence must select it.":"Check the open window and point."));
        }
        sealed class EmptySourceException : InvalidOperationException {public EmptySourceException(string message):base(message){}}
        static UiWidgetSnapshot Target(UiWidgetSnapshot root,Point point,bool item,string role,bool allowDisabled=false){
            if(ChatTypingGuard.Active(root))throw new InvalidOperationException("Close the game chat input before trading.");
            var hit=root.Hit(point);
            string where=role+" at "+point.X+", "+point.Y;
            if(hit==null)throw new InvalidOperationException(where+" has no visible UI target. Check the saved point and open window.");
            // Count labels and decorations inside a real item widget are part
            // of that item. An unrelated overlay is never treated as its child.
            bool found;var parentItem=ItemAncestor(root,hit,out found);if(parentItem!=null)hit=parentItem;
            string control=hit.Id=="sellAllButton"?"NPC 'All' button":hit.Id=="tradeButton"?"NPC Buy/Sell button":"control '"+hit.Id+"'";
            if(!hit.Visible)throw new InvalidOperationException(where+" is hidden ("+control+").");
            if(!allowDisabled)RequireEnabled(hit,point,role);
            if(hit.IsMap)throw new InvalidOperationException(where+" is on the map, not a trade or inventory control. Re-record this point.");
            if(hit.Bounds.Width<8||hit.Bounds.Height<8)throw new InvalidOperationException(where+" targets a small or clipped "+control+". Re-record its centre.");
            if(item&&(!hit.IsItem||hit.Virtual))throw new InvalidOperationException(where+" targets "+control+", not a movable inventory item. Re-record the backpack source.");
            if(item&&hit.ItemId<1)throw new EmptySourceException(where+" is an empty item slot ("+control+"). Put the backpack there or correct this source point.");
            return new UiWidgetSnapshot {Address=hit.Address,ItemAddress=hit.ItemAddress,ItemId=hit.ItemId,Id=hit.Id,Bounds=hit.Bounds,Enabled=hit.Enabled,IsItem=hit.IsItem,Virtual=hit.Virtual};
        }
        static UiWidgetSnapshot SliderAncestor(UiWidgetSnapshot node,UiWidgetSnapshot hit,out bool found){
            found=node==hit;
            if(found)return node.Id=="quantityScroll"?node:null;
            foreach(var child in node.Children){
                bool contains;var result=SliderAncestor(child,hit,out contains);
                if(contains){found=true;return result??(node.Id=="quantityScroll"?node:null);}
            }
            return null;
        }
        static UiWidgetSnapshot SliderTarget(UiWidgetSnapshot root,Point point){
            if(ChatTypingGuard.Active(root))throw new InvalidOperationException("Close the game chat input before trading.");
            bool found;var slider=SliderAncestor(root,root.Hit(point),out found);
            if(slider==null||!slider.Visible||slider.Bounds.Width<12||slider.Bounds.Height<8)throw new InvalidOperationException("Record both quantity drag points inside the visible NPC quantity slider.");
            // The thumb moves during a drag. Verify the stable enclosing slider instead.
            return new UiWidgetSnapshot {Address=slider.Address,Id=slider.Id,Bounds=slider.Bounds,Enabled=slider.Enabled};
        }
        sealed class DisabledTradeClick : Exception {}
        public void Click(Point point,CancellationToken token){ClickCore(point,token,0);}
        internal void ClickWhenEnabled(Point point,int sequence,CancellationToken token){
            try{ClickCore(point,token,sequence);}
            catch(DisabledTradeClick){log("Trade: skipped one disabled "+(sequence==1?"Buy":"Sell")+" click after two checks.");}
        }
        void ClickCore(Point point,CancellationToken token,int sequence){
            if(maxSpeed){
                CheckRawPoint(point,token);
                VerifiedInput.Send(sink,point,VerifiedClickKind.MaxSequenceClick,delegate{CheckRawPoint(point,token);},token);
                ClicksSent++;return;
            }
            token.ThrowIfCancellationRequested();var origin=Check();long time=now();
            bool reuse=recentClick!=null&&point==recentPoint&&time>=recentAt&&time-recentAt<=300;
            CachedTarget cached=null;if(fewerReads)targets.TryGetValue(point,out cached);
            var target=cached!=null&&time>=cached.At&&time-cached.At<=2000?cached.Target:reuse?recentClick:Target(ReadUi(),point,false,"Click",true);
            recentClick=null;UiWidgetSnapshot verified=null;
            bool disabled=!target.Enabled;
            // Match the supplied coordinate macro: a normal click on a visible
            // disabled button is still sent, and the client may ignore it.
            // Empty backpacks must not prevent the return drag.
            VerifiedInput.Send(sink,point,fastInput?VerifiedClickKind.FastSequenceClick:VerifiedClickKind.SequenceClick,delegate{
                var p=Check();var fresh=Target(ReadUi(),point,false,"Click",true);
                if(p.X!=origin.X||p.Y!=origin.Y||p.Z!=origin.Z||fresh.Address!=target.Address||fresh.Id!=target.Id||fresh.Bounds!=target.Bounds)throw new InputTargetChangedException("Trade click target changed.",null);
                if(sequence!=0&&fresh.Id=="tradeButton"&&!fresh.Enabled){
                    if(token.WaitHandle.WaitOne(40))token.ThrowIfCancellationRequested();
                    var again=Check();
                    var second=Target(ReadUi(),point,false,"Trade button",true);
                    token.ThrowIfCancellationRequested();
                    if(!SameControl(fresh,second)||again.X!=origin.X||again.Y!=origin.Y||again.Z!=origin.Z)
                        throw new InvalidOperationException("Trade target changed during button check.");
                    if(!second.Enabled)throw new DisabledTradeClick();
                    fresh=second;
                }
                disabled|=!fresh.Enabled;
                verified=fresh;
            },token);
            ClicksSent++;
            if(fewerReads){if(targets.Count>=12&&!targets.ContainsKey(point))targets.Clear();targets[point]=new CachedTarget {Target=verified,At=now()};}
            if(fastInput||verified.Id=="tradeButton"){recentClick=verified;recentPoint=point;recentAt=now();}
            if(disabled)log("Trade: normal click sent to visible disabled control '"+target.Id+"' at "+point.X+", "+point.Y+"; continuing the configured sequence.");
        }
        public void Drag(Point from,Point to,CancellationToken token,int settleMs=50,bool quantitySlider=false,Point? confirmAt=null){
            DragCore(from,to,token,settleMs,quantitySlider,confirmAt,null);
        }
        public void ReturnBackpack(Point from,Point to,Point nextTake,int settleMs,CancellationToken token){
            returnToken=token;
            try {DragCore(from,to,token,settleMs,false,null,nextTake);}
            finally {returnToken=null;returnRecovery=null;}
        }
        void DragCore(Point from,Point to,CancellationToken token,int settleMs,bool quantitySlider,Point? confirmAt,Point? nextTake){
            if(quantitySlider&&quantityShortcut){QuantityMaximum(from,token);return;}
            MoveConfirmed=false;recentClick=null;DragMayHaveStarted=false;token.ThrowIfCancellationRequested();
            Point arrival=confirmAt??to;
            UiWidgetSnapshot expectedSource=null,expectedDestination=null;
            if(confirmBackpackSwaps&&!quantitySlider&&maxSpeed){
                CheckRawPoint(from,token);CheckRawPoint(to,token);
                CheckRawPoint(arrival,token);
                var before=ReadUi(from,arrival);expectedSource=Target(before,from,true,"Backpack swap source");
                expectedDestination=Target(before,arrival,false,"Backpack arrival / take-back slot");
                if(expectedSource.ItemAddress==0||!expectedDestination.IsItem||expectedDestination.Virtual||expectedSource.ItemAddress==expectedDestination.ItemAddress)
                    throw new InvalidOperationException("Backpack swap needs two distinct visible inventory slots with a readable source item.");
                if(activeBackpack==0&&completedBackpacks.Contains(expectedSource.ItemAddress))
                    throw new InvalidOperationException("This backpack was already processed in the current sequence. Check the pickup and return coordinates; stopped instead of processing the same bag again.");
                if(activeBackpack!=0&&expectedSource.ItemAddress!=activeBackpack)
                    throw new InvalidOperationException("The return coordinate does not contain the backpack used for this loop. Check the backpack positions before continuing.");
            }
            if(maxSpeed){
                CheckRawPoint(from,token);CheckRawPoint(to,token);
                var raw=sink as ITradeMacroDragSink;if(raw==null)throw new InvalidOperationException("Virtual dragging is unavailable.");
                DragMayHaveStarted=true;
                if(!raw.DragTrade(from,to,0,delegate{CheckRawPoint(from,token);CheckRawPoint(to,token);return true;},token,true,true))throw new InvalidOperationException("Trade drag was rejected.");
                DragsSent++;
                if(expectedSource!=null)ConfirmSwap(from,arrival,expectedSource,expectedDestination,token);
                return;
            }
            var origin=Check();UiWidgetSnapshot tree,source;
            var ready=Stopwatch.StartNew();bool waiting=false;
            while(true){
                token.ThrowIfCancellationRequested();var p=Check();
                if(p.X!=origin.X||p.Y!=origin.Y||p.Z!=origin.Z)throw new InputTargetChangedException("Player moved while waiting for the backpack.",null);
                tree=ReadUi(from,to,nextTake??arrival);
                try{source=quantitySlider?SliderTarget(tree,from):Target(tree,from,true,"Drag source");break;}
                catch(EmptySourceException e){
                    if(ready.ElapsedMilliseconds>=sourceWaitMs)throw new PickupTimeout(e.Message+" Source remained empty after "+ready.ElapsedMilliseconds+" ms; current loop was not skipped and no drag was sent.");
                    if(!waiting){log("Trade: waiting up to "+sourceWaitMs+" ms for the backpack source slot to update; no drag sent.");waiting=true;}
                    if(SlotProbe!=null)WaitForSlotChange(sourceWaitMs-ready.ElapsedMilliseconds,token,Target(tree,from,false,"Empty pickup slot"));
                    else if(token.WaitHandle.WaitOne(20))token.ThrowIfCancellationRequested();
                }
            }
            if(waiting)log("Trade: backpack source became available after "+ready.ElapsedMilliseconds+" ms; continuing the same loop with one drag.");
            if(returnReadInterrupted && pickupItemAddress!=0 && source.ItemAddress!=pickupItemAddress)
                throw new InputTargetChangedException("Recovered return slot no longer contains the backpack observed at pickup.",null);
            if(confirmBackpackSwaps&&!quantitySlider){
                expectedSource=source;
                expectedDestination=Target(tree,arrival,false,"Backpack arrival / take-back slot");
                if(expectedSource.ItemAddress==0||!expectedDestination.IsItem||expectedDestination.Virtual||expectedSource.ItemAddress==expectedDestination.ItemAddress)
                    throw new InvalidOperationException("Backpack swap needs two distinct visible inventory slots with a readable source item.");
                if(activeBackpack==0&&completedBackpacks.Contains(expectedSource.ItemAddress))
                    throw new InvalidOperationException("This backpack was already processed in the current container. Check the pickup and return coordinates.");
                if(activeBackpack!=0&&expectedSource.ItemAddress!=activeBackpack)
                    throw new InvalidOperationException("The return coordinate does not contain the backpack used for this loop. Check the backpack positions before continuing.");
            }
            var destination=quantitySlider?SliderTarget(tree,to):Target(tree,to,false,"Drop target");
            if(quantitySlider&&source.Address!=destination.Address)throw new InvalidOperationException("Both quantity points must belong to the same slider.");
            UiWidgetSnapshot receiptSlot=null;
            Point receiptPoint=nextTake??arrival;
            if(!quantitySlider&&!confirmBackpackSwaps&&(nextTake.HasValue||confirmAt.HasValue)){
                receiptSlot=Target(tree,receiptPoint,false,nextTake.HasValue?"Next backpack source":"Backpack pickup arrival slot");
                if(!receiptSlot.IsItem||receiptSlot.Virtual)throw new InvalidOperationException("The backpack arrival/pickup point must be on a visible inventory slot.");
            }
            var front=nextTake.HasValue&&receiptSlot!=null&&SameControl(destination,receiptSlot)?ContainerFront(tree,receiptSlot):null;
            var drag=sink as ITradeMacroDragSink;if(drag==null)throw new InvalidOperationException("Verified virtual dragging is unavailable.");
            SendDrag(drag,from,to,settleMs,source,destination,origin,quantitySlider,token);
            if(expectedSource!=null)ConfirmSwap(from,arrival,expectedSource,expectedDestination,token);
            else if(receiptSlot!=null)ConfirmBackpackMove(drag,from,to,receiptPoint,settleMs,source,destination,receiptSlot,origin,nextTake.HasValue,token,front);
            MoveConfirmed=receiptSlot!=null||expectedSource!=null;
        }
        void SendDrag(ITradeMacroDragSink drag,Point from,Point to,int settleMs,UiWidgetSnapshot source,UiWidgetSnapshot destination,PlayerSnapshot origin,bool quantitySlider,CancellationToken token,bool recovery=false){
            token.ThrowIfCancellationRequested();DragMayHaveStarted=true;
            ConfiguredWaitMs+=settleMs;
            if(!drag.DragTrade(from,to,settleMs,delegate{
                token.ThrowIfCancellationRequested();
                var p=Check();var current=ReadUi(from,to);var a=quantitySlider?SliderTarget(current,from):Target(current,from,true,"Drag source");var b=quantitySlider?SliderTarget(current,to):Target(current,to,false,"Drop target");
                if(p.X!=origin.X||p.Y!=origin.Y||p.Z!=origin.Z||a.Address!=source.Address||a.ItemAddress!=source.ItemAddress||a.ItemId!=source.ItemId||a.Bounds!=source.Bounds||b.Address!=destination.Address||b.Id!=destination.Id||b.Bounds!=destination.Bounds)throw new InputTargetChangedException("Trade drag item or target changed.",null);
                if((recovery||returnReadInterrupted)&&!SameItem(b,destination))throw new InputTargetChangedException("Trade drag destination item changed.",null);
                return true;
            },token,recovery?false:fastInput,maxSpeed))throw new InvalidOperationException("Trade drag was rejected. Check the backpack before continuing.");
            DragsSent++;
        }
        static bool SameControl(UiWidgetSnapshot a,UiWidgetSnapshot b){return a.Address==b.Address&&a.Id==b.Id&&a.Bounds==b.Bounds&&a.IsItem==b.IsItem&&a.Virtual==b.Virtual;}
        static bool SameItem(UiWidgetSnapshot a,UiWidgetSnapshot b){return a.ItemAddress==b.ItemAddress&&a.ItemId==b.ItemId;}
        static UiWidgetSnapshot ContainerFront(UiWidgetSnapshot tree,UiWidgetSnapshot slot){
            var panels=new System.Collections.Generic.List<UiWidgetSnapshot>();
            tree.Find("contentsPanel",panels);
            foreach(var panel in panels){
                var match=panel.Child(slot.Id);
                if(match==null||!SameControl(match,slot))continue;
                var first=panel.Child("item0");
                if(first==null||!first.Visible||!first.Enabled||!first.IsItem||first.Virtual||first.Address==slot.Address)return null;
                return new UiWidgetSnapshot {Address=first.Address,Id=first.Id,Bounds=first.Bounds,IsItem=true,ItemAddress=first.ItemAddress,ItemId=first.ItemId};
            }
            return null;
        }
        void ConfirmBackpackMove(ITradeMacroDragSink drag,Point from,Point to,Point receiptPoint,int settleMs,UiWidgetSnapshot source,UiWidgetSnapshot destination,UiWidgetSnapshot receiptSlot,PlayerSnapshot origin,bool returning,CancellationToken token,UiWidgetSnapshot front){
            const int retries=2;
            string action=returning?"return":"pickup";
            // Give an already dispatched move time to appear before considering another drag.
            int observationMs=Math.Max(200,sourceWaitMs);
            bool unchanged=source.ItemAddress!=0&&destination.IsItem&&!destination.Virtual;
            string detail="";
            for(int attempt=0;;attempt++){
                var elapsed=Stopwatch.StartNew();
                if(SlotProbe!=null)WaitForSlotChange(observationMs,token,source,destination,receiptSlot);
                while(true){
                    token.ThrowIfCancellationRequested();var p=Check();
                    if(p.X!=origin.X||p.Y!=origin.Y||p.Z!=origin.Z)throw new InputTargetChangedException("Player moved during backpack "+action+".",null);
                    var tree=ReadUi(from,to,receiptPoint);
                    token.ThrowIfCancellationRequested();
                    var currentSource=Target(tree,from,false,"Backpack "+action+" source");
                    var currentDestination=Target(tree,to,false,"Backpack "+action+" destination");
                    var receipt=Target(tree,receiptPoint,false,returning?"Next backpack source":"Backpack pickup arrival slot");
                    if(!SameControl(currentSource,source)||!SameControl(currentDestination,destination)||!SameControl(receipt,receiptSlot))throw new InputTargetChangedException("Backpack "+action+" window or slot changed; no retry sent.",null);
                    // A container can insert at the front. The next pickup may therefore
                    // contain another backpack, rather than the one just returned.
                    bool ready=receipt.ItemId>0&&receipt.ItemAddress!=0;
                    // The client can recreate an item object when moving it. Pair source
                    // departure with a changed arrival of the same type instead of
                    // requiring its old native address to survive the transfer.
                    bool arrived=!SameItem(receipt,receiptSlot)&&receipt.ItemId==source.ItemId;
                    if(front!=null&&!arrived){
                        var currentFront=ContainerFront(tree,receipt);
                        if(currentFront==null||!SameControl(front,currentFront))throw new InvalidOperationException("Storage container changed during return.");
                        bool inserted=!SameItem(front,currentFront);
                        unchanged&=!inserted;
                        arrived=inserted&&currentFront.ItemId==source.ItemId&&currentFront.ItemAddress!=0
                            &&receiptSlot.ItemId==0&&currentSource.ItemId==0;
                    }
                    if(!SameItem(currentSource,source)&&ready&&arrived){
                        pickupItemAddress=returning?0:receipt.ItemAddress;
                        if(attempt>0)log("Trade: backpack "+action+" recovered; continuing the same Buy/Sell sequence without repeating trade clicks.");
                        return;
                    }
                    // Once either endpoint changes, a delayed/partial move is ambiguous.
                    // Never replay it, even if a later snapshot resembles the old state.
                    unchanged&=SameItem(currentSource,source)&&SameItem(currentDestination,destination)&&SameItem(receipt,receiptSlot);
                    if(elapsed.ElapsedMilliseconds>=observationMs){
                        detail=" Source "+source.Id+" ("+source.ItemId+" -> "+currentSource.ItemId+"), arrival "+receipt.Id+" ("+receiptSlot.ItemId+" -> "+receipt.ItemId+").";
                        break;
                    }
                    WaitForSlotChange(observationMs-elapsed.ElapsedMilliseconds,token,currentSource,currentDestination,receipt);
                }
                token.ThrowIfCancellationRequested();Check();
                if(returnReadInterrupted||!unchanged||attempt>=retries)throw new InvalidOperationException("Backpack "+action+" not confirmed"+(attempt>0?" after "+attempt+(attempt==1?" retry":" retries"):"")+"."+detail+" Check backpack positions before continuing.");
                log("Trade: backpack is still at the "+action+" source; retrying the recorded "+action+" drag "+(attempt+1)+"/"+retries+" with normal drag timing. No Buy/Sell clicks repeated.");
                SendDrag(drag,from,to,settleMs,source,destination,origin,false,token,true);
            }
        }
        public void BuyBurst(Point point,int count,int gap,CancellationToken token){
            Check();var target=Target(ReadUi(),point,false,"Queued Buy button",true);
            var text=client as ITradeControlText;var capability=sink as ITradeBuyBurstSink;
            if(text==null||capability==null||target.Id!="tradeButton")throw new InvalidOperationException("Queued Buy requires the visible NPC Buy button.");
            var clock=Stopwatch.StartNew();
            capability.BuyBurst(point,count,gap,delegate{
                Check();var fresh=Target(ReadUi(),point,false,"Queued Buy button",true);
                if(fresh.Address!=target.Address||fresh.Id!=target.Id||fresh.Bounds!=target.Bounds||text.TradeControlText(fresh)!="Buy")throw new InputTargetChangedException("Queued Buy target changed or the NPC Buy tab is not selected.",null);
            },token);
            ClicksSent+=count;ConfiguredWaitMs+=(long)gap*count;
            log("Queued Buy: "+count+" clicks; at most "+TradeBuyBurst.Limit+" outstanding; window delivery/drain="+clock.ElapsedMilliseconds+" ms. Not server acknowledgement.");
        }
        void QuantityMaximum(Point savedSlider,CancellationToken token){
            if(maximumClick.HasValue){
                var customPoint=maximumClick.Value;token.ThrowIfCancellationRequested();Check();
                var target=ReadyMaximum(customPoint,token);
                if(target==null)return;
                Action verify=delegate{token.ThrowIfCancellationRequested();Check();var actual=MaximumClickTarget(ReadUi(),customPoint);if(actual.Address!=target.Address||actual.Id!=target.Id||actual.Bounds!=target.Bounds)throw new InputTargetChangedException("Maximum-quantity click target changed.",null);};
                if(maximumClickControl){var modifier=sink as ITradeQuantityShortcutSink;if(modifier==null)throw new InvalidOperationException("Scoped Ctrl quantity shortcut is unavailable for this input backend.");modifier.SetMaximum(customPoint,verify,token);}
                else VerifiedInput.Send(sink,customPoint,fastInput?VerifiedClickKind.FastSequenceClick:VerifiedClickKind.SequenceClick,verify,token);
                ClicksSent++;return;
            }
            var capability=sink as ITradeQuantityShortcutSink;if(capability==null)throw new InvalidOperationException("Scoped Ctrl quantity shortcut is unavailable for this input backend.");
            if(quantityTree==null)quantityTree=ReadUi();bool found;var slider=SliderAncestor(quantityTree,quantityTree.Hit(savedSlider),out found);var arrow=slider==null?null:slider.Child("incrementButton");
            if(arrow==null||!arrow.Visible)throw new InvalidOperationException("Keep the NPC quantity slider visible and record its normal slider points.");
            var point=new Point(arrow.Bounds.Left+arrow.Bounds.Width/2,arrow.Bounds.Top+arrow.Bounds.Height/2);
            capability.SetMaximum(point,delegate{
                Check();var root=ReadUi();var actual=Target(root,point,false,"Maximum quantity shortcut",true);
                if(actual.Id!="incrementButton"||actual.Address!=arrow.Address||actual.Bounds!=arrow.Bounds)throw new InputTargetChangedException("Quantity arrow changed; Ctrl is released before stopping.",null);
            },token);ClicksSent++;
        }
        UiWidgetSnapshot ReadyMaximum(Point point,CancellationToken token){
            var timer=Stopwatch.StartNew();
            var origin=Check();
            UiWidgetSnapshot first=null;
            while(true){
                token.ThrowIfCancellationRequested();
                var player=Check();
                if(player.X!=origin.X||player.Y!=origin.Y||player.Z!=origin.Z)throw new InvalidOperationException("Player moved during quantity update.");
                var root=ReadUi();
                var target=MaximumClickTarget(root,point,true);
                if(first!=null&&!SameControl(first,target))throw new InvalidOperationException("Quantity control changed while waiting.");
                if(target.Id!="incrementButton"){RequireEnabled(target,point,"Maximum quantity");return target;}
                bool found;
                var slider=SliderAncestor(root,root.Hit(point),out found);
                var label=slider==null?null:slider.Child("valueLabel");
                var text=client as ITradeControlText;
                if(label!=null&&label.Visible&&text!=null&&text.TradeControlText(label).Trim()=="100")return null;
                if(target.Enabled)return target;
                if(timer.ElapsedMilliseconds>=sourceWaitMs)throw new InvalidOperationException("Quantity arrow still disabled. Check selected item, available stock and quantity. No trade click sent this loop.");
                first=target;
                if(token.WaitHandle.WaitOne(40))token.ThrowIfCancellationRequested();
            }
        }
        static UiWidgetSnapshot MaximumClickTarget(UiWidgetSnapshot root,Point point,bool allowDisabled=false){
            var windows=new System.Collections.Generic.List<UiWidgetSnapshot>();root.Find("npcWindow",windows);
            if(windows.Count!=1||!windows[0].Bounds.Contains(point))throw new InvalidOperationException("Maximum-quantity click must be inside the visible NPC trade window.");
            var hit=root.Hit(point);
            if(hit==null||!ContainsTradeWidget(windows[0],hit))throw new InvalidOperationException("Maximum-quantity click is covered or outside NPC Trade.");
            var target=Target(root,point,false,"Maximum-quantity click",allowDisabled);
            if(target.IsItem||target.Id=="tradeButton"||target.Id=="sellAllButton")throw new InvalidOperationException("Maximum-quantity click cannot target an item or the NPC Buy/Sell/All button.");
            return target;
        }
        void ConfirmSwap(Point from,Point to,UiWidgetSnapshot source,UiWidgetSnapshot destination,CancellationToken token){
            var elapsed=Stopwatch.StartNew();UiWidgetSnapshot currentSource=null,currentDestination=null;
            while(true){
                CheckRawPoint(from,token);CheckRawPoint(to,token);
                if(!maxSpeed)Check();
                var tree=ReadUi(from,to);
                currentSource=Target(tree,from,false,"Backpack return/source slot");
                currentDestination=Target(tree,to,false,"Backpack swap destination");
                bool arrived=currentDestination.IsItem&&currentDestination.ItemAddress==source.ItemAddress&&currentDestination.ItemId==source.ItemId;
                bool departed=currentSource.ItemAddress!=source.ItemAddress;
                bool exchanged=destination.ItemId==0||currentSource.ItemAddress==destination.ItemAddress&&currentSource.ItemId==destination.ItemId;
                if(arrived&&departed&&exchanged){
                    if(activeBackpack==0)activeBackpack=source.ItemAddress;
                    else {completedBackpacks.Add(activeBackpack);activeBackpack=0;}
                    log("Trade backpack swap confirmed: item "+source.ItemAddress.ToString("X")+" at "+to.X+", "+to.Y+" after "+elapsed.ElapsedMilliseconds+" ms.");
                    return;
                }
                if(elapsed.ElapsedMilliseconds>=2000)
                    throw new InvalidOperationException("Backpack swap not confirmed within 2 seconds. Expected item "+source.ItemAddress.ToString("X")+" at "+to.X+", "+to.Y+", observed "+currentDestination.ItemAddress.ToString("X")+". Sequence stopped before further purchases or backpacks; check the backpack positions.");
                if(token.WaitHandle.WaitOne(20))token.ThrowIfCancellationRequested();
            }
        }
        Point openPoint;
        internal bool TrackOpening;
        UiWidgetSnapshot opening;
        internal void ValidateResume(int sequence,Point button,CancellationToken token){
            token.ThrowIfCancellationRequested();Check();
            var target=Target(ReadUi(),button,false,"Resume trade button",true);
            var text=client as ITradeControlText;
            if(target.Id!="tradeButton"||text==null||text.TradeControlText(target)!=(sequence==1?"Buy":"Sell"))
                throw new InvalidOperationException("Resume requires the original NPC trade tab.");
        }
        internal void RecoverPickup(Point pickup,bool first,int settleMs,string position,CancellationToken token){
            log(position+"Waiting for the missing backpack before resuming.");
            Wait(500,token);
            if(!first||opening==null)return;
            Action verify=delegate{
                token.ThrowIfCancellationRequested();Check();
                var tree=ReadUi(openPoint,pickup);
                var current=Target(tree,openPoint,false,"Container shortcut");
                var slot=Target(tree,pickup,false,"Backpack pickup");
                if(!SameControl(current,opening)||!SameItem(current,opening)||!slot.IsItem||slot.Virtual||slot.ItemAddress!=0||slot.ItemId!=0)
                    throw new NavigationChanged();
            };
            try{
                verify();
                VerifiedInput.Send(sink,openPoint,VerifiedClickKind.ContainerOpen,verify,token);
                ClicksSent++;
                log(position+"Original container shortcut still present. Retried opening once.");
                Wait(settleMs,token);
            }catch(NavigationChanged){log(position+"Container state changed. Rechecking pickup without a navigation click.");}
        }
        sealed class NavigationChanged : Exception {}
        public void Navigate(Point point,bool open,int settleMs,CancellationToken token){
            if(confirmBackpackSwaps&&activeBackpack!=0)throw new InvalidOperationException("Return the active backpack before navigating to another container.");
            quantityTree=null;
            CheckRawPoint(point,token);
            opening=null;
            VerifiedInput.Send(sink,point,open?VerifiedClickKind.ContainerOpen:VerifiedClickKind.SequenceClick,delegate{
                CheckRawPoint(point,token);
                if(TrackOpening&&open&&!maxSpeed&&!confirmBackpackSwaps){
                    var item=Target(ReadUi(point),point,false,"Container shortcut");
                    if(item.IsItem&&!item.Virtual&&item.ItemAddress!=0&&item.ItemId>0){opening=item;openPoint=point;}
                }
            },token);
            ClicksSent++;
            // Container contents must arrive before the coordinate macro starts, including in MAX.
            for(int left=settleMs;left>0;left-=10){token.ThrowIfCancellationRequested();sink.Check();if(token.WaitHandle.WaitOne(Math.Min(left,10)))token.ThrowIfCancellationRequested();}
            if(confirmBackpackSwaps)completedBackpacks.Clear();
        }
        // MAX is an explicit coordinate macro: no client/player/UI reads or acknowledgement polling.
        // Keep cancellation, OS window guards and client-coordinate bounds on the ordered input path.
        void CheckRawPoint(Point point,CancellationToken token){
            token.ThrowIfCancellationRequested();sink.Check();
            if(!new Rectangle(Point.Empty,Size).Contains(point))throw new InvalidOperationException("Trade point is outside the client.");
        }
    }
}
