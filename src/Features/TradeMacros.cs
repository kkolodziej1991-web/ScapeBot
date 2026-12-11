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
        public bool ContainerSequenceEnabled;
        public int ContainerCount=7,ContainerSettleMs=300;
        public TradeMacroPoint[] ContainerPoints=CreateContainerPoints();
        static TradeMacroPoint[] CreateContainerPoints(){var values=new TradeMacroPoint[21];for(int i=0;i<values.Length;i++)values[i]=new TradeMacroPoint();return values;}
        public int BuyKey=112,SellKey=113;
        public bool ConvertGold=true,ConvertPlatinum=true;
        public bool ExperimentalFastInput;
        public bool ExperimentalFewerReads;
        public bool ExperimentalMaxSpeed;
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
    internal interface ITradeMacroDragSink {
        bool DragTrade(Point from,Point to,int settleMs,Func<bool> verify,CancellationToken token,bool fastInput=false,bool maxSpeed=false);
    }
    internal sealed class TradeMacroEngine {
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
            // Keep the existing saved field name; its value now applies to both sequences.
            int loops=settings.BuyLoops;
            for(int n=0;n<loops;n++){
                string prefix=(sequence==1?"Buy":"Sell")+" loop "+(n+1)+"/"+loops+": ";CurrentAction=prefix+"take backpack";
                token.ThrowIfCancellationRequested();port.Wait(sequence==1?d.BuyStartMs:d.SellStartMs,token);
                // A failed/aborted drag may already have reached the client.
                // Never send an automatic reverse drag after cancellation.
                try{port.Drag(p[sequence==1?0:5].Point,p[sequence==1?1:6].Point,token,sequence==1?d.BuyTakeDragMs:d.SellTakeDragMs,confirmAt:p[sequence==1?3:10].Point);NeedsReturn=true;}
                catch{NeedsReturn=port.DragMayHaveStarted;throw;}
                port.Wait(sequence==1?d.BuyAfterTakeMs:d.SellAfterTakeMs,token);
                if(sequence==1){
                    if(settings.SetBuyQuantityMaximum){
                        CurrentAction=prefix+"set Buy quantity to maximum";
                        port.Drag(settings.SellQuantityPoint.Point,settings.SellQuantityEndPoint.Point,token,0,true);
                    }
                    for(int click=0;click<settings.BuyClicks;click++){
                        CurrentAction=prefix+"purchase click "+(click+1)+"/"+settings.BuyClicks;
                        port.Click(p[2].Point,token);port.Wait(d.BuyClickGapMs,token);
                    }
                    CurrentAction=prefix+"return backpack";
                    port.Wait(d.BuyBeforeReturnMs,token);
                    if(d.ReturnSettleMs>0)port.Wait(d.ReturnSettleMs,token,true);
                    port.Drag(p[3].Point,p[4].Point,token,d.BuyReturnDragMs);NeedsReturn=false;port.Wait(d.BuyEndMs,token);
                }else{
                    if(settings.SetSellQuantityMaximum){
                        CurrentAction=prefix+"set Sell quantity to maximum";
                        port.Drag(settings.SellQuantityPoint.Point,settings.SellQuantityEndPoint.Point,token,0,true);
                    }
                    for(int click=0;click<settings.BuyClicks;click++){
                        CurrentAction=prefix+"sell click "+(click+1)+"/"+settings.BuyClicks;
                        port.Click(p[2].Point,token);port.Wait(d.BuyClickGapMs,token);
                    }
                    CurrentAction=prefix+"return backpack";
                    if(d.ReturnSettleMs>0)port.Wait(d.ReturnSettleMs,token,true);
                    port.Drag(p[10].Point,p[11].Point,token,d.SellReturnDragMs);NeedsReturn=false;if(d.SellEndMs>0)port.Wait(d.SellEndMs,token);
                }
                if(progress!=null)progress(n+1,loops);
                if(betweenLoops!=null)betweenLoops(token);
            }
        }
    }
    internal sealed class ClientTradeMacroPort : ITradeMacroPort,ITradeContainerNavigation {
        readonly IClientData client;readonly IWindowActionSink sink;readonly Func<UiWidgetSnapshot> read;readonly Action<string> log;
        readonly bool fastInput,fewerReads,maxSpeed,confirmBackpackSwaps;readonly Func<long> now;
        sealed class CachedTarget {public UiWidgetSnapshot Target;public long At;}
        readonly System.Collections.Generic.Dictionary<Point,CachedTarget> targets=new System.Collections.Generic.Dictionary<Point,CachedTarget>();
        readonly System.Collections.Generic.HashSet<long> completedBackpacks=new System.Collections.Generic.HashSet<long>();
        long activeBackpack;
        UiWidgetSnapshot recentClick;Point recentPoint;long recentAt,uiTicks;
        public int UiReads {get;private set;}
        public int ClicksSent {get;private set;}
        public int DragsSent {get;private set;}
        public long ConfiguredWaitMs {get;private set;}
        public long UiReadMilliseconds {get{return uiTicks*1000/Stopwatch.Frequency;}}
        public Size Size {get{return sink.ClientSize;}}
        public bool DragMayHaveStarted {get;private set;}
        public ClientTradeMacroPort(IClientData client,IWindowActionSink sink,Func<UiWidgetSnapshot> read,Action<string> log=null,bool fastInput=false,Func<long> now=null,bool fewerReads=false,bool maxSpeed=false,bool confirmBackpackSwaps=false){this.confirmBackpackSwaps=confirmBackpackSwaps;this.maxSpeed=maxSpeed;this.fewerReads=fewerReads||maxSpeed;this.client=client;this.sink=sink;this.read=read;this.log=log??delegate{};this.fastInput=fastInput||maxSpeed;this.now=now??delegate{return Environment.TickCount;};}
        UiWidgetSnapshot ReadUi(){long started=Stopwatch.GetTimestamp();try{UiReads++;return read();}finally{uiTicks+=Stopwatch.GetTimestamp()-started;}}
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
        public void Click(Point point,CancellationToken token){
            if(maxSpeed){
                CheckRawPoint(point,token);
                VerifiedInput.Send(sink,point,VerifiedClickKind.MaxSequenceClick,delegate{CheckRawPoint(point,token);},token);
                ClicksSent++;return;
            }
            token.ThrowIfCancellationRequested();var origin=Check();long time=now();
            bool reuse=fastInput&&recentClick!=null&&point==recentPoint&&time>=recentAt&&time-recentAt<=300;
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
                disabled|=!fresh.Enabled;
                verified=fresh;
            },token);
            ClicksSent++;
            if(fewerReads){if(targets.Count>=12&&!targets.ContainsKey(point))targets.Clear();targets[point]=new CachedTarget {Target=verified,At=now()};}
            if(fastInput){recentClick=verified;recentPoint=point;recentAt=now();}
            if(disabled)log("Trade: normal click sent to visible disabled control '"+target.Id+"' at "+point.X+", "+point.Y+"; continuing the configured sequence.");
        }
        public void Drag(Point from,Point to,CancellationToken token,int settleMs=50,bool quantitySlider=false,Point? confirmAt=null){
            recentClick=null;DragMayHaveStarted=false;token.ThrowIfCancellationRequested();
            Point arrival=confirmAt??to;
            UiWidgetSnapshot expectedSource=null,expectedDestination=null;
            if(confirmBackpackSwaps&&!quantitySlider){
                CheckRawPoint(from,token);CheckRawPoint(to,token);
                CheckRawPoint(arrival,token);
                var before=ReadUi();expectedSource=Target(before,from,true,"Backpack swap source");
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
                tree=ReadUi();
                try{source=quantitySlider?SliderTarget(tree,from):Target(tree,from,true,"Drag source");break;}
                catch(EmptySourceException){
                    if(ready.ElapsedMilliseconds>=500)throw;
                    if(!waiting){log("Trade: waiting up to 500 ms for the backpack source slot to update; no drag sent.");waiting=true;}
                    if(token.WaitHandle.WaitOne(20))token.ThrowIfCancellationRequested();
                }
            }
            var destination=quantitySlider?SliderTarget(tree,to):Target(tree,to,false,"Drop target");
            if(quantitySlider&&source.Address!=destination.Address)throw new InvalidOperationException("Both quantity points must belong to the same slider.");
            var drag=sink as ITradeMacroDragSink;if(drag==null)throw new InvalidOperationException("Verified virtual dragging is unavailable.");
            DragMayHaveStarted=true;
            if(maxSpeed)settleMs=0;
            ConfiguredWaitMs+=settleMs;
            if(!drag.DragTrade(from,to,settleMs,delegate{
                var p=Check();var current=ReadUi();var a=quantitySlider?SliderTarget(current,from):Target(current,from,true,"Drag source");var b=quantitySlider?SliderTarget(current,to):Target(current,to,false,"Drop target");
                if(p.X!=origin.X||p.Y!=origin.Y||p.Z!=origin.Z||a.Address!=source.Address||a.ItemAddress!=source.ItemAddress||a.ItemId!=source.ItemId||a.Bounds!=source.Bounds||b.Address!=destination.Address||b.Id!=destination.Id||b.Bounds!=destination.Bounds)throw new InputTargetChangedException("Trade drag item or target changed.",null);
                return true;
            },token,fastInput,maxSpeed))throw new InvalidOperationException("Trade drag was rejected. Check the backpack before continuing.");
            DragsSent++;
            if(expectedSource!=null)ConfirmSwap(from,arrival,expectedSource,expectedDestination,token);
        }
        void ConfirmSwap(Point from,Point to,UiWidgetSnapshot source,UiWidgetSnapshot destination,CancellationToken token){
            var elapsed=Stopwatch.StartNew();UiWidgetSnapshot currentSource=null,currentDestination=null;
            while(true){
                CheckRawPoint(from,token);CheckRawPoint(to,token);
                var tree=ReadUi();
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
        public void Navigate(Point point,bool open,int settleMs,CancellationToken token){
            CheckRawPoint(point,token);
            VerifiedInput.Send(sink,point,open?VerifiedClickKind.ContainerOpen:VerifiedClickKind.SequenceClick,delegate{CheckRawPoint(point,token);},token);
            ClicksSent++;
            // Container contents must arrive before the coordinate macro starts, including in MAX.
            for(int left=settleMs;left>0;left-=10){token.ThrowIfCancellationRequested();sink.Check();if(token.WaitHandle.WaitOne(Math.Min(left,10)))token.ThrowIfCancellationRequested();}
        }
        // MAX is an explicit coordinate macro: no client/player/UI reads or acknowledgement polling.
        // Keep cancellation, OS window guards and client-coordinate bounds on the ordered input path.
        void CheckRawPoint(Point point,CancellationToken token){
            token.ThrowIfCancellationRequested();sink.Check();
            if(!new Rectangle(Point.Empty,Size).Contains(point))throw new InvalidOperationException("Trade point is outside the client.");
        }
    }
}
