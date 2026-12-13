using System;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace LuaActions {
    internal sealed class TradeMacrosPanel : UserControl {
        static readonly string[] PointNames={"Buy: take backpack","Buy: drop / equip","Buy / Sell: trade button","Buy: take back","Buy: return destination","Sell: take backpack","Sell: drop destination","Sell: click 1","Sell: click 2","Sell: click 3","Sell: take back","Sell: return destination"};
        readonly string root;readonly bool persist;readonly Func<GameChoice> game;readonly Action<string> log;
        readonly object operationGate=new object();
        readonly CheckBox activate=new CheckBox {Text="Activate trade macros and coin helper",AutoSize=true};
        readonly CheckBox gold=new CheckBox {Text="Convert visible stacks of 100 gold coins",AutoSize=true};
        readonly CheckBox platinum=new CheckBox {Text="Also convert 100 platinum coins to crystal (every 5 Sell loops)",AutoSize=true};
        readonly CheckBox fastInput=new CheckBox {Text="Experimental fast input (keeps configured delays)",AutoSize=true};
        readonly CheckBox fewerReads=new CheckBox {Text="Experimental: fewer UI reads",AutoSize=true};
        readonly CheckBox confirmedTrade=new CheckBox {Text="Experimental: confirm each trade and backpack swap (strict)",AutoSize=true};
        readonly CheckBox monitorSlots=new CheckBox {Text="Lightweight inventory monitor (experimental)",AutoSize=true};
        readonly CheckBox minimalDelays=new CheckBox {Text="Minimal delays (experimental)",AutoSize=true};
        readonly CheckBox skipDisabled=new CheckBox {Text="Skip disabled Buy/Sell clicks",AutoSize=true};
        readonly CheckBox queuedBuy=new CheckBox {Text="Experimental: queued Buy clicks (up to 4 per burst)",AutoSize=true};
        readonly CheckBox buyQuantity=new CheckBox {Text="Before Buy batch: set quantity to maximum (100)",AutoSize=true};
        readonly CheckBox sellQuantity=new CheckBox {Text="Before Sell: set quantity to maximum (100)",AutoSize=true};
        readonly CheckBox quantityShortcut=new CheckBox {Text="Use maximum-quantity click instead of dragging the slider",AutoSize=true};
        readonly CheckBox maximumControl=new CheckBox {Text="Hold Ctrl for the saved maximum-quantity click",AutoSize=true};
        readonly CheckBox containerSequence=new CheckBox {Text="Process multiple containers",AutoSize=true};
        readonly NumericUpDown containerCount=new NumericUpDown {Minimum=1,Maximum=20,Value=7,Width=60};
        readonly NumericUpDown containerSettle=new NumericUpDown {Minimum=50,Maximum=10000,Value=300,Width=80};
        static readonly int[] VisiblePointIndices={0,1,2,3,4,5,6,10,11};
        string PointName(int row){
            if(row<VisiblePointIndices.Length)return PointNames[VisiblePointIndices[row]];
            if(row==9)return "Buy / Sell: quantity slider handle at 1";
            if(row==10)return "Buy / Sell: quantity slider right endpoint";
            if(row==32)return "Buy / Sell: maximum quantity click (optional)";
            if(row==31)return "Containers: return / up (left click)";
            return "Container "+(row-10)+" (right click)";
        }
        TradeMacroPoint PointAt(int row){
            if(row<VisiblePointIndices.Length)return settings.Points[VisiblePointIndices[row]];
            if(row==9)return settings.SellQuantityPoint;
            if(row==10)return settings.SellQuantityEndPoint;
            if(row==32)return settings.MaximumClickPoint;
            return settings.ContainerPoints[row-11];
        }
        readonly ToolTip tips=new ToolTip {AutoPopDelay=12000,InitialDelay=350};
        readonly NumericUpDown loops=new NumericUpDown {Minimum=1,Maximum=100,Value=20,Width=65};
        readonly NumericUpDown clicks=new NumericUpDown {Minimum=1,Maximum=100,Value=6,Width=65};
        readonly TextBox buyKey=new TextBox {ReadOnly=true,Width=115},sellKey=new TextBox {ReadOnly=true,Width=115};
        readonly DataGridView points=new DataGridView {AutoGenerateColumns=false,AllowUserToAddRows=false,AllowUserToDeleteRows=false,RowHeadersVisible=false,Height=300,Width=680,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill};
        readonly TabControl configuration=new TabControl {Width=680,Height=335};
        readonly PropertyGrid delays=new PropertyGrid {Dock=DockStyle.Fill,ToolbarVisible=false,HelpVisible=true,PropertySort=PropertySort.Categorized};
        readonly Label status=new Label {AutoSize=true,MaximumSize=new Size(740,0)};
        readonly Button resumeTrade=new Button {Text="Resume (3s)",AutoSize=true,Enabled=false};
        int resumeState;
        readonly Button buy=new Button {Text="Run Buy (3s)",AutoSize=true},sell=new Button {Text="Run Sell (3s)",AutoSize=true},import=new Button {Text="Import original AHK positions",AutoSize=true};
        readonly Button resetPoints=new Button {Text="Reset points",AutoSize=true};
        readonly Button showDelays=new Button {Text="Show delays (ms)",AutoSize=true};
        readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer {Interval=100};
        TradeMacroSettings settings;Thread helper;CancellationTokenSource cancellation;
        TradeHelperHotkeys helperHotkeys;
        volatile bool armed,convertGold,convertPlatinum,huntRunning,busy;
        int request,captureRow=-1;DateTime captureAt;bool syncing,keysRegistered;
        string lastMessage,settingsReadError;
        public bool Active {get{return armed;}}
        public bool GoldEnabled {get{return armed&&convertGold;}}
        public bool PlatinumEnabled {get{return convertPlatinum;}}
        public bool Busy {get{return busy;}}
        public TradeMacrosPanel(string root,bool persist,Func<GameChoice> game,Action<string> log){
            this.root=root;this.persist=persist;this.game=game;this.log=log;Dock=DockStyle.Fill;
            try{settings=persist?TradeMacroSettings.Load(root):new TradeMacroSettings();settings.ExperimentalMaxSpeed=false;settings.ConfirmBackpackSwaps=false;settings.ExperimentalReducedMouseMoves=false;}catch(Exception e){settings=new TradeMacroSettings();settingsReadError="Could not read saved trade settings. Existing files are preserved; editing and activation are disabled: "+e.Message;log(settingsReadError);}
            var flow=new FlowLayoutPanel {Dock=DockStyle.Fill,AutoScroll=true,FlowDirection=FlowDirection.TopDown,WrapContents=false,Padding=new Padding(10)};Controls.Add(flow);
            flow.Controls.Add(new Label {AutoSize=true,MaximumSize=new Size(740,0),Text="F1 buys, F2 sells, F3 stops this helper. F8 is the emergency stop. All clicks and drags use virtual mouse input in the selected, focused game window. Trading hotkeys are released during a hunt; coin conversion can run during quiet moments."});
            flow.Controls.Add(activate);
            var keys=new FlowLayoutPanel {AutoSize=true};keys.Controls.Add(new Label {Text="Buy hotkey",AutoSize=true,Padding=new Padding(0,5,0,0)});keys.Controls.Add(buyKey);keys.Controls.Add(new Label {Text="Sell hotkey",AutoSize=true,Padding=new Padding(0,5,0,0)});keys.Controls.Add(sellKey);flow.Controls.Add(keys);
            var counts=new FlowLayoutPanel {AutoSize=true};counts.Controls.Add(new Label {Text="Buy / Sell loops",AutoSize=true,Padding=new Padding(0,5,0,0)});counts.Controls.Add(loops);counts.Controls.Add(new Label {Text="Buy / Sell clicks per loop",AutoSize=true,Padding=new Padding(0,5,0,0)});counts.Controls.Add(clicks);flow.Controls.Add(counts);flow.Controls.Add(buyQuantity);tips.SetToolTip(buyQuantity,"Once per backpack, before all repeated purchase clicks, drag the saved quantity slider from 1 to its right endpoint. Uses the shared Buy/Sell slider coordinates, including in MAX. The shop determines the maximum, normally 100.");flow.Controls.Add(sellQuantity);tips.SetToolTip(sellQuantity,"Capture the centre of the quantity slider handle while it shows 1, then capture its rightmost position just before the right arrow. The helper drags between these points once per Sell backpack before repeated trade clicks. The shop determines the maximum, normally 100.");
            flow.Controls.Add(monitorSlots);
            tips.SetToolTip(monitorSlots,"Watch backpack slots while waiting for changes. Full UI checks still confirm moves and verify input. No polling while idle.");
            flow.Controls.Add(minimalDelays);
            tips.SetToolTip(minimalDelays,"Fast input and fewer reads, sequential clicks, zero extra click and drag delays. Keeps container waits, pickup and return checks, and up to 20 ms before return. Saved delays are restored when off. Check bag contents on your first run.");
            flow.Controls.Add(quantityShortcut);flow.Controls.Add(maximumControl);tips.SetToolTip(maximumControl,"Uses a brief Windows Ctrl press with a virtual left click. The selected game must stay focused; Ctrl is released on completion, Stop or error. This briefly affects the Windows keyboard modifier state. Clear for an ordinary left click at the saved point. Without a saved maximum click, automatic Ctrl + right-arrow remains.");tips.SetToolTip(quantityShortcut,"Uses the optional saved maximum-quantity click if recorded; otherwise finds the slider right arrow automatically with Ctrl. The Hold Ctrl checkbox applies to the saved click. Runs once per backpack before the Buy/Sell batch. Slider dragging remains available when this option is off.");flow.Controls.Add(confirmedTrade);tips.SetToolTip(confirmedTrade,"First-stage strict verification: one transaction at a time; confirms the exact gold change and backpack identity. Overrides queued Buy. Stops on unreadable or uncertain results without retrying purchases. Does not audit closed backpacks or guarantee a full bag. Existing delays remain. Maximum mode expects 100 per click (or the remaining Sell count below 100). A failed maximum shortcut stops instead of buying a smaller amount.");flow.Controls.Add(skipDisabled);tips.SetToolTip(skipDisabled,"Checks the trade button twice before skipping a disabled click. Rechecks each remaining click. Uses sequential Buy instead of queued bursts. Confirmed trade retains strict checks.");flow.Controls.Add(queuedBuy);tips.SetToolTip(queuedBuy,"Buy only: queues up to four complete left clicks, then drains their window callbacks. Existing click gaps and return delays remain. Ctrl quantity adjustment, backpack drags and Sell remain synchronous. Already queued clicks may finish after F3. Window delivery is not server purchase confirmation.");flow.Controls.Add(fastInput);flow.Controls.Add(fewerReads);tips.SetToolTip(fewerReads,"Reuse button references for up to 2 seconds. Every press still checks the live target. Keeps configured delays and backpack checks.");flow.Controls.Add(gold);flow.Controls.Add(platinum);
            tips.SetToolTip(fastInput,"Faster Buy/Sell clicks and drags. Your configured delays are kept. If the game misses purchases or returns, switch this off or increase your delays.");
            points.Columns.Add(new DataGridViewTextBoxColumn {Name="point",HeaderText="Point",ReadOnly=true,FillWeight=50});
            points.Columns.Add(new DataGridViewTextBoxColumn {Name="x",HeaderText="Client X",FillWeight=14});points.Columns.Add(new DataGridViewTextBoxColumn {Name="y",HeaderText="Client Y",FillWeight=14});
            points.Columns.Add(new DataGridViewButtonColumn {Name="capture",HeaderText="",Text="Capture (3s)",UseColumnTextForButtonValue=true,FillWeight=22});
            var actions=new FlowLayoutPanel {AutoSize=true};actions.Controls.Add(buy);actions.Controls.Add(sell);actions.Controls.Add(resumeTrade);actions.Controls.Add(showDelays);actions.Controls.Add(import);var stop=new Button {Text="Stop helper",AutoSize=true};stop.Click+=delegate{StopHelper();};actions.Controls.Add(stop);flow.Controls.Add(actions);var outer=new FlowLayoutPanel {AutoSize=true};outer.Controls.Add(containerSequence);outer.Controls.Add(new Label {Text="Containers",AutoSize=true});outer.Controls.Add(containerCount);outer.Controls.Add(new Label {Text="Open/return wait (ms)",AutoSize=true});outer.Controls.Add(containerSettle);flow.Controls.Add(outer);flow.Controls.Add(status);flow.Controls.Add(configuration);
            var coordinatesPage=new TabPage("Coordinates");var delaysPage=new TabPage("Delays (ms)");configuration.TabPages.AddRange(new[]{coordinatesPage,delaysPage});
            var calibration=new FlowLayoutPanel {Dock=DockStyle.Bottom,Height=32};calibration.Controls.Add(resetPoints);points.Dock=DockStyle.Fill;coordinatesPage.Controls.Add(points);coordinatesPage.Controls.Add(calibration);delaysPage.Controls.Add(delays);
            showDelays.Click+=delegate{configuration.SelectedTab=delaysPage;Present(armed?"Delays are shown below. Turn off Activate or press Stop helper to edit them; then activate again to apply.":"Edit Buy/F1 and Sell/F2 delays below. Values save automatically; your coordinates stay unchanged.");};
            resetPoints.Click+=delegate{settings.Points=TradeMacroSettings.EmptyPoints();settings.Width=settings.Height=0;captureRow=-1;Save();Reload();Present("Points cleared. Record the points for the new window layout.");};
            buyQuantity.CheckedChanged+=delegate{settings.SetBuyQuantityMaximum=buyQuantity.Checked;Save();};
            maximumControl.CheckedChanged+=delegate{settings.MaximumClickControl=maximumControl.Checked;Save();};
            quantityShortcut.CheckedChanged+=delegate{settings.ExperimentalQuantityShortcut=quantityShortcut.Checked;Save();};
            sellQuantity.CheckedChanged+=delegate{settings.SetSellQuantityMaximum=sellQuantity.Checked;Save();};
            containerSequence.CheckedChanged+=delegate{settings.ContainerSequenceEnabled=containerSequence.Checked;Save();};containerCount.ValueChanged+=delegate{settings.ContainerCount=(int)containerCount.Value;Save();};containerSettle.ValueChanged+=delegate{settings.ContainerSettleMs=(int)containerSettle.Value;Save();};
            Reload();
            delays.PropertyValueChanged+=delegate(object sender,PropertyValueChangedEventArgs e){
                try{settings.Delays.Validate();Save();}
                catch(System.IO.InvalidDataException error){if(e.ChangedItem.PropertyDescriptor!=null)e.ChangedItem.PropertyDescriptor.SetValue(settings.Delays,e.OldValue);delays.Refresh();Present(error.Message);}
            };
            activate.CheckedChanged+=delegate{if(!syncing){if(activate.Checked)Arm();else Disarm();}};
            gold.CheckedChanged+=delegate{convertGold=settings.ConvertGold=gold.Checked;Save();};platinum.CheckedChanged+=delegate{convertPlatinum=settings.ConvertPlatinum=platinum.Checked;Save();};
            confirmedTrade.CheckedChanged+=delegate{settings.ExperimentalConfirmedTrade=confirmedTrade.Checked;Save();};
            monitorSlots.CheckedChanged+=delegate{if(!syncing){settings.MonitorTradeSlots=monitorSlots.Checked;Save();}};
            minimalDelays.CheckedChanged+=delegate{if(!syncing){settings.MinimalDelays=minimalDelays.Checked;Save();RefreshControls();}};
            skipDisabled.CheckedChanged+=delegate{if(!syncing){settings.SkipDisabledClicks=skipDisabled.Checked;Save();}};
            queuedBuy.CheckedChanged+=delegate{settings.ExperimentalQueuedBuy=queuedBuy.Checked;Save();};
            fewerReads.CheckedChanged+=delegate{settings.ExperimentalFewerReads=fewerReads.Checked;Save();};
            fastInput.CheckedChanged+=delegate{settings.ExperimentalFastInput=fastInput.Checked;Save();};
            loops.ValueChanged+=delegate{settings.BuyLoops=(int)loops.Value;Save();};clicks.ValueChanged+=delegate{settings.BuyClicks=(int)clicks.Value;Save();};
            buyKey.KeyDown+=delegate(object sender,KeyEventArgs e){CaptureKey(e,true);};sellKey.KeyDown+=delegate(object sender,KeyEventArgs e){CaptureKey(e,false);};
            points.CellEndEdit+=delegate(object sender,DataGridViewCellEventArgs e){int value;if(e.RowIndex<0||!Int32.TryParse(Convert.ToString(points.Rows[e.RowIndex].Cells[e.ColumnIndex].Value),out value)||value < -1||value>32767){Reload();return;}if(e.ColumnIndex==1)PointAt(e.RowIndex).X=value;if(e.ColumnIndex==2)PointAt(e.RowIndex).Y=value;Save();};
            points.CellContentClick+=delegate(object sender,DataGridViewCellEventArgs e){if(e.RowIndex>=0&&e.ColumnIndex==3&&!armed&&!busy){captureRow=e.RowIndex;captureAt=DateTime.UtcNow.AddSeconds(3);Present("Hover "+PointName(captureRow)+" in the selected game within 3 seconds.");}};
            import.Click+=delegate{try{var selected=RequireGame();var imported=settings.Copy();imported.ImportAhk(Native.Bounds(selected.Handle),Native.WindowBounds(selected.Handle));settings=imported;Save();Reload();Present("Original AHK positions imported for this window. Verify each point before enabling.");}catch(Exception e){Reload();Present(e.Message);}};
            resumeTrade.Click+=delegate{if(Interlocked.CompareExchange(ref resumeState,2,1)==1)resumeTrade.Enabled=false;};
            buy.Click+=delegate{Queue(1,true);};sell.Click+=delegate{Queue(2,true);};
            timer.Tick+=delegate{if(Native.StopHeld&&armed)StopHelper();CaptureTick();RefreshControls();};timer.Start();
            Present(settingsReadError??(settings.RecoveredFromBackup?"Saved trade settings recovered from backup. Coordinates and delays are retained; activate when ready.":"Disabled. Coordinates and delays save automatically. Activation stays off after restarting the bot."));RefreshControls();
        }
        void Reload(){
            syncing=true;try{gold.Checked=convertGold=settings.ConvertGold;platinum.Checked=convertPlatinum=settings.ConvertPlatinum;fastInput.Checked=settings.ExperimentalFastInput;fewerReads.Checked=settings.ExperimentalFewerReads;confirmedTrade.Checked=settings.ExperimentalConfirmedTrade;monitorSlots.Checked=settings.MonitorTradeSlots;minimalDelays.Checked=settings.MinimalDelays;skipDisabled.Checked=settings.SkipDisabledClicks;queuedBuy.Checked=settings.ExperimentalQueuedBuy;buyQuantity.Checked=settings.SetBuyQuantityMaximum;sellQuantity.Checked=settings.SetSellQuantityMaximum;quantityShortcut.Checked=settings.ExperimentalQuantityShortcut;maximumControl.Checked=settings.MaximumClickControl;containerSequence.Checked=settings.ContainerSequenceEnabled;containerCount.Value=settings.ContainerCount;containerSettle.Value=settings.ContainerSettleMs;loops.Value=settings.BuyLoops;clicks.Value=settings.BuyClicks;buyKey.Text=KeyText(settings.BuyKey);sellKey.Text=KeyText(settings.SellKey);points.Rows.Clear();for(int i=0;i<33;i++)points.Rows.Add(PointName(i),PointAt(i).X,PointAt(i).Y,"Capture (3s)");delays.SelectedObject=settings.Delays;}finally{syncing=false;}
        }
        static string KeyText(int value){return new KeysConverter().ConvertToString((Keys)value);}
        internal static bool ValidKey(Keys value){return TradeHelperHotkeys.ValidActionKey(value);}
        void CaptureKey(KeyEventArgs e,bool buying){e.SuppressKeyPress=true;e.Handled=true;if(!ValidKey(e.KeyData)){Present("Choose F1-F24, optionally with Ctrl / Alt / Shift. Plain F3 stops this helper; F8 is the emergency stop.");return;}if(buying)settings.BuyKey=(int)e.KeyData;else settings.SellKey=(int)e.KeyData;Reload();Save();}
        void Save(){if(syncing||!persist)return;if(settingsReadError!=null){Present(settingsReadError);return;}try{settings.Save(root);}catch(Exception e){Present("Could not save trade macro settings: "+e.Message);}}
        GameChoice RequireGame(){var selected=game();if(selected==null||selected.Handle==IntPtr.Zero)throw new InvalidOperationException("Select the intended game client first.");return selected;}
        void Present(string message){if(IsDisposed||Disposing)return;if(InvokeRequired){try{BeginInvoke((Action)delegate{Present(message);});}catch(InvalidOperationException){}return;}status.Text=message;if(lastMessage!=message){lastMessage=message;log("Trade helper: "+message);}}
        bool RegisterKeys(){
            if(keysRegistered)return true;
            if(helperHotkeys==null)helperHotkeys=new TradeHelperHotkeys(Handle);
            if(!helperHotkeys.Acquire((Keys)settings.BuyKey,(Keys)settings.SellKey)){Present(helperHotkeys.Failure);return false;}
            keysRegistered=true;return true;
        }
        void ReleaseKeys(){if(helperHotkeys!=null){helperHotkeys.Dispose();helperHotkeys=null;}keysRegistered=false;}
        void Arm(){
            try{
                if(settingsReadError!=null)throw new InvalidOperationException(settingsReadError);
                points.EndEdit();
                var selected=RequireGame();settings.Validate();if(helper!=null&&helper.IsAlive)throw new InvalidOperationException("Wait for the previous helper action to finish stopping.");
                if(!huntRunning&&!RegisterKeys())throw new InvalidOperationException(lastMessage);
                if(cancellation!=null)cancellation.Dispose();
                captureRow=-1;armed=true;cancellation=new CancellationTokenSource();var token=cancellation.Token;var copy=settings.ForRun();
                if(copy.MinimalDelays)log("Minimal delays active. Fast sequential input, verified backpack moves, return pause "+copy.Delays.ReturnSettleMs+" ms.");
                helper=new Thread(delegate(){Work(selected,copy,token);}) {IsBackground=true,Name="Trade and coin helper"};helper.Start();Save();Present(huntRunning?"Coin helper active. Buy/Sell/F3 hotkeys are released during the hunt.":"Active: "+KeyText(settings.BuyKey)+" buys; "+KeyText(settings.SellKey)+" sells; F3 stops this helper. F8 is the emergency stop.");
            }catch(Exception e){Disarm();Present(e.Message);}RefreshControls();
        }
        void Disarm(){Interlocked.Exchange(ref resumeState,0);resumeTrade.Enabled=false;armed=false;captureRow=-1;Interlocked.Exchange(ref request,0);ReleaseKeys();if(cancellation!=null)cancellation.Cancel();if(!points.IsDisposed)points.EndEdit();syncing=true;activate.Checked=false;syncing=false;RefreshControls();}
        public void StopHelper(){Disarm();Present("Helper stopped. If interrupted after a drag, check and restore the backpack before running again.");}
        public bool TryEnterHunt(){
            if(captureRow>=0)return false;if(!Monitor.TryEnter(operationGate))return false;
            try{if(busy)return false;huntRunning=true;Interlocked.Exchange(ref request,0);ReleaseKeys();return true;}finally{Monitor.Exit(operationGate);}
        }
        public void UpdateHuntState(bool running){
            bool ended=huntRunning&&!running;huntRunning=running;
            if(running)ReleaseKeys();else if(ended&&armed&&!RegisterKeys())StopHelper();
        }
        void Queue(int sequence,bool countdown){
            if(!armed||huntRunning||busy||Interlocked.CompareExchange(ref request,countdown?sequence+10:sequence,0)!=0){Present(huntRunning?"Stop the hunt before buying or selling.":"Activate the helper and wait until the current action finishes.");return;}
            // Button requests leave time to focus the selected game. Hotkeys
            // already originate there and only wait for the key to be released.
        }
        void Work(GameChoice selected,TradeMacroSettings copy,CancellationToken token){
            try{using(var client=new ClientData(selected.Pid)){
                ClientSelection.Require(selected,client.Info.Pid,client.Player().Name);client.UiReadCancellation=token;
                client.UiReadSafetyCheck=delegate{token.ThrowIfCancellationRequested();if(Native.StopHeld)throw new OperationCanceledException();PlayerSafety.RequireAlive(client.Player());};
                if(!copy.ExperimentalConfirmedTrade)log("Trade backpack recovery: pickup and return checks active; up to two retries with normal drag timing. Trade clicks are not replayed.");
                var clock=Stopwatch.StartNew();LiveSink input=null;CoinConverter coins=null;
                while(!token.IsCancellationRequested){
                    if(Native.StopHeld)throw new OperationCanceledException();
                    if(huntRunning||Native.GetForegroundWindow()!=selected.Handle){if(token.WaitHandle.WaitOne(50))break;continue;}
                    lock(operationGate){
                        if(huntRunning)continue;
                        int wanted=Interlocked.Exchange(ref request,0);
                        if(input==null){input=new LiveSink(selected.Handle,selected.Pid,virtualClicks:true,virtualLootSpeed:VirtualLootSpeed.Normal,allowVirtualCursorMovement:true);coins=new CoinConverter(client,input,delegate{return clock.ElapsedMilliseconds;},log,delegate{return GoldEnabled;},delegate{return PlatinumEnabled;});}
                        if(wanted!=0){
                            busy=true;var port=new ClientTradeMacroPort(client,input,((IGroundUiData)client).GroundUi,log,copy.ExperimentalFastInput,delegate{return clock.ElapsedMilliseconds;},copy.ExperimentalFewerReads,false,copy.ExperimentalConfirmedTrade,copy.ExperimentalQuantityShortcut,copy.Delays.BackpackReadyTimeoutMs,copy.MaximumClickPoint.X>=0&&copy.MaximumClickPoint.Y>=0?(Point?)copy.MaximumClickPoint.Point:null,copy.MaximumClickControl);if(copy.MonitorTradeSlots)port.SlotProbe=client.TradeSlotUnchanged;
                            var engine=new TradeMacroEngine(port,copy);
                            engine.WaitForResume=delegate(string reason,CancellationToken ct){
                                ct.ThrowIfCancellationRequested();
                                Interlocked.Exchange(ref resumeState,1);
                                try{
                                    Present(reason);
                                    BeginInvoke((Action)delegate{resumeTrade.Enabled=armed&&Volatile.Read(ref resumeState)==1;});
                                    while(Volatile.Read(ref resumeState)!=2){
                                        ct.ThrowIfCancellationRequested();
                                        if(Native.StopHeld||!Native.Matches(selected.Handle,selected.Pid))throw new OperationCanceledException();
                                        ct.WaitHandle.WaitOne(50);
                                    }
                                    Present("Resume in 3 seconds. Switch to the selected game.");
                                    if(ct.WaitHandle.WaitOne(3000))ct.ThrowIfCancellationRequested();
                                    ClientSelection.Require(selected,client.Info.Pid,client.Player().Name);
                                }finally{
                                    Interlocked.Exchange(ref resumeState,0);
                                    if(!IsDisposed&&IsHandleCreated)BeginInvoke((Action)delegate{resumeTrade.Enabled=false;});
                                }
                            };Stopwatch sequenceClock=null;TradeInputTiming inputTiming=null;
                            try{
                                int completedBackpacks=0;int sequence=wanted>10?wanted-10:wanted;if(wanted>10){Present("Switch to the selected game; starting in 3 seconds.");if(token.WaitHandle.WaitOne(3000))token.ThrowIfCancellationRequested();}
                                var release=Stopwatch.StartNew();int key=(sequence==1?copy.BuyKey:copy.SellKey)&(int)Keys.KeyCode;
                                while(!Native.ControlsReleased||Native.KeyHeld(key)){if(release.ElapsedMilliseconds>3000)throw new InvalidOperationException("Release the hotkey and mouse buttons before trading.");if(token.WaitHandle.WaitOne(10))token.ThrowIfCancellationRequested();}
                                sequenceClock=Stopwatch.StartNew();inputTiming=new TradeInputTiming();engine.RunContainers(sequence,token,delegate(int container,int count,int done,int total){Present("Container "+container+"/"+count+" - "+(sequence==1?"Buy":"Sell")+": "+done+" / "+total+(copy.ExperimentalQueuedBuy&&!copy.SkipDisabledClicks&&!copy.ExperimentalConfirmedTrade&&sequence==1?" input delivered.":" completed."));},delegate(CancellationToken ct){
                                    completedBackpacks++;
                                    if(sequence==2 && completedBackpacks%5==0){
                                        log("Trade Sell: platinum conversion checkpoint after "+completedBackpacks+" backpacks.");
                                        coins.ConvertPlatinumStacks(ct);
                                    }else coins.Tick(ct);
                                });
                                Present((sequence==1?"Buy":"Sell")+" sequence finished.");
                            }catch(OperationCanceledException){if(engine.NeedsReturn)Present((copy.ExperimentalQueuedBuy&&!copy.SkipDisabledClicks&&!copy.ExperimentalConfirmedTrade?"Sequence interrupted; already queued Buy clicks may still finish. ":"Sequence interrupted. ")+"Backpack may still be at the trade position; restore it manually.");throw;}
                            catch(TradeModifierReleaseException){throw;}catch(TradeQueueUncertainException){throw;}
                            catch(Exception e){Present((String.IsNullOrEmpty(engine.CurrentAction)?"":engine.CurrentAction+" - ")+e.Message+(engine.NeedsReturn?" Backpack may still be at the trade position; restore it before retrying.":""));if(copy.ExperimentalConfirmedTrade)throw new InvalidOperationException("Confirmed helper stopped: "+engine.CurrentAction+" - "+e.Message+(engine.NeedsReturn?" Check and restore the backpack manually before restarting.":""),e);input=null;}
                            finally{if(sequenceClock!=null)sequenceClock.Stop();if(inputTiming!=null){inputTiming.Dispose();log(inputTiming.Report(copy.ExperimentalQueuedBuy&&!copy.SkipDisabledClicks&&!copy.ExperimentalConfirmedTrade?"Trade queued Buy breakdown":"Trade input breakdown"));}if(copy.MonitorTradeSlots)log("Trade monitor: slot reads="+port.ProbeReads+", change signals="+port.ProbeRefreshes+", fallbacks="+port.ProbeFallbacks);if(sequenceClock!=null)log("Trade timing "+(copy.ExperimentalConfirmedTrade?"confirmed":copy.ExperimentalQueuedBuy?"queued Buy":copy.MinimalDelays?"minimal":copy.ExperimentalFastInput?"experimental":"normal")+": total="+sequenceClock.ElapsedMilliseconds+" ms; fewer reads="+copy.ExperimentalFewerReads+"; macro UI="+port.UiReads+" reads / "+port.UiReadMilliseconds+" ms; clicks="+port.ClicksSent+"; drags="+port.DragsSent+"; configured waits="+port.ConfiguredWaitMs+" ms.");busy=false;}
                        }else{busy=GoldEnabled;try{coins.Tick(token);}catch(InvalidOperationException e){Present(e.Message);input=null;}finally{busy=false;}}
                    }
                    if(token.WaitHandle.WaitOne(50))break;
                }
            }}catch(OperationCanceledException){}
            catch(Exception e){Present(e.Message);var owner=Thread.CurrentThread;if(!IsDisposed&&IsHandleCreated)try{BeginInvoke((Action)delegate{if(helper==owner)Disarm();});}catch(InvalidOperationException){}}
            finally{busy=false;}
        }
        void CaptureTick(){
            if(captureRow<0||DateTime.UtcNow<captureAt)return;int row=captureRow;captureRow=-1;
            try{
                var selected=RequireGame();var bounds=Native.Bounds(selected.Handle);var cursor=Cursor.Position;
                if(Native.GetForegroundWindow()!=selected.Handle||!bounds.Contains(cursor))throw new InvalidOperationException("Hover the intended point in the selected game window and try Capture again.");
                if(settings.Width!=0&&new Size(settings.Width,settings.Height)!=bounds.Size)throw new InvalidOperationException("Window size changed. Restore its size before recording more points.");
                settings.Width=bounds.Width;settings.Height=bounds.Height;PointAt(row).X=cursor.X-bounds.X;PointAt(row).Y=row==10&&settings.SellQuantityPoint.Y>=0?settings.SellQuantityPoint.Y:cursor.Y-bounds.Y;Save();Reload();Present(PointName(row)+" recorded at "+PointAt(row).X+", "+PointAt(row).Y+".");
            }catch(Exception e){Present(e.Message);}
        }
        void RefreshControls(){activate.Enabled=settingsReadError==null;gold.Enabled=platinum.Enabled=settingsReadError==null;maximumControl.Enabled=confirmedTrade.Enabled=monitorSlots.Enabled=minimalDelays.Enabled=skipDisabled.Enabled=queuedBuy.Enabled=quantityShortcut.Enabled=buyQuantity.Enabled=sellQuantity.Enabled=containerSequence.Enabled=containerCount.Enabled=containerSettle.Enabled=fewerReads.Enabled=fastInput.Enabled=points.Enabled=delays.Enabled=buyKey.Enabled=sellKey.Enabled=loops.Enabled=clicks.Enabled=import.Enabled=resetPoints.Enabled=settingsReadError==null&&!armed&&!busy;if(minimalDelays.Checked)fastInput.Enabled=fewerReads.Enabled=queuedBuy.Enabled=false;buy.Enabled=sell.Enabled=armed&&!huntRunning&&!busy;}
        protected override void WndProc(ref Message m){
            if(m.Msg==0x312&&keysRegistered){
                int id=m.WParam.ToInt32();
                if(id==TradeHelperHotkeys.Stop){StopHelper();return;}
                if(id==TradeHelperHotkeys.Buy||id==TradeHelperHotkeys.Sell){var selected=game();if(selected!=null&&Native.GetForegroundWindow()==selected.Handle&&!Native.StopHeld)Queue(id==TradeHelperHotkeys.Buy?1:2,false);return;}
            }base.WndProc(ref m);
        }
        protected override void Dispose(bool disposing){if(disposing){Disarm();timer.Stop();timer.Dispose();tips.Dispose();if(helper!=null&&helper.IsAlive)helper.Join(1500);if(cancellation!=null)cancellation.Dispose();}base.Dispose(disposing);}
#if TESTS
        internal void SmokeTest(){if(points.Rows.Count!=33||activate.Checked||!gold.Checked||!platinum.Checked||fastInput.Checked||queuedBuy.Checked||confirmedTrade.Checked||loops.Value!=20||clicks.Value!=6||sellQuantity.Checked||buyQuantity.Checked||settings.ExperimentalMaxSpeed||settings.ConfirmBackpackSwaps||settings.ExperimentalReducedMouseMoves)throw new Exception("Trade helper defaults or points are missing.");
            if(PointAt(2)!=settings.Points[2]||PointAt(7)!=settings.Points[10]||PointAt(8)!=settings.Points[11]||PointAt(9)!=settings.SellQuantityPoint||PointAt(10)!=settings.SellQuantityEndPoint||PointAt(11)!=settings.ContainerPoints[0]||PointAt(31)!=settings.ContainerPoints[20]||PointAt(32)!=settings.MaximumClickPoint)throw new Exception("Shared trade coordinate rows must map to existing saved points.");
            foreach(DataGridViewRow row in points.Rows)if(Convert.ToString(row.Cells[0].Value).StartsWith("Sell: click"))throw new Exception("Obsolete Sell click coordinates must be hidden.");
        }
        internal void ShowDelaysForSmokeTest(){showDelays.PerformClick();delays.ExpandAllGridItems();if(configuration.SelectedIndex!=1)throw new Exception("Show delays must open the timing controls.");}
        internal void CheckUnreadableSettingsForTest(){if(settingsReadError==null||activate.Enabled||points.Enabled||delays.Enabled||confirmedTrade.Enabled)throw new Exception("Unreadable saved coordinates must not be overwritten by default settings.");}
        internal void EnableBuyQuantityForTest(){buyQuantity.Checked=true;}
        internal void EnableQuantityShortcutForTest(){quantityShortcut.Checked=true;}
        internal void EnableQueuedBuyForTest(){queuedBuy.Checked=true;}

        internal void EnableMinimalForTest(){minimalDelays.Checked=true;}
        internal void EnableFastInputForTest(){fastInput.Checked=true;}
        internal void CheckF3StopForTest(){
            var owned=new System.Collections.Generic.HashSet<int>();
            Func<TradeHelperHotkeys> shortcuts=delegate{return new TradeHelperHotkeys(delegate(int id,uint modifiers,uint key){return owned.Add(id);},delegate(int id){owned.Remove(id);});};
            helperHotkeys=shortcuts();keysRegistered=helperHotkeys.Acquire(Keys.F1,Keys.F2);armed=true;
            if(!TryEnterHunt()||keysRegistered||owned.Count!=0)throw new Exception("Starting a hunt must release the helper's F3 binding.");
            huntRunning=false;helperHotkeys=shortcuts();keysRegistered=helperHotkeys.Acquire(Keys.F1,Keys.F2);request=1;cancellation=new CancellationTokenSource();var source=cancellation;
            try{
                var message=Message.Create(Handle,0x312,new IntPtr(TradeHelperHotkeys.Stop),IntPtr.Zero);WndProc(ref message);
                if(armed||keysRegistered||request!=0||!source.IsCancellationRequested||owned.Count!=0)throw new Exception("F3 must cancel the helper and clear queued input.");
            }finally{source.Dispose();cancellation=null;}
        }
#endif
    }
}
