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
        readonly CheckBox maxSpeed=new CheckBox {Text="Experimental MAX speed",AutoSize=true};
        readonly CheckBox confirmSwaps=new CheckBox {Text="Confirm backpack swaps",AutoSize=true,Checked=true};
        readonly CheckBox reducedMoves=new CheckBox {Text="Experimental MAX: fewer mouse-position messages",AutoSize=true};
        readonly CheckBox buyQuantity=new CheckBox {Text="Before Buy batch: drag quantity to maximum (100)",AutoSize=true};
        readonly CheckBox sellQuantity=new CheckBox {Text="Before Sell: drag quantity slider to maximum (100)",AutoSize=true};
        readonly CheckBox containerSequence=new CheckBox {Text="Process multiple containers",AutoSize=true};
        readonly NumericUpDown containerCount=new NumericUpDown {Minimum=1,Maximum=20,Value=7,Width=60};
        readonly NumericUpDown containerSettle=new NumericUpDown {Minimum=50,Maximum=10000,Value=300,Width=80};
        static readonly int[] VisiblePointIndices={0,1,2,3,4,5,6,10,11};
        string PointName(int row){
            if(row<VisiblePointIndices.Length)return PointNames[VisiblePointIndices[row]];
            if(row==9)return "Buy / Sell: quantity slider handle at 1";
            if(row==10)return "Buy / Sell: quantity slider right endpoint";
            if(row==31)return "Containers: return / up (left click)";
            return "Container "+(row-10)+" (right click)";
        }
        TradeMacroPoint PointAt(int row){
            if(row<VisiblePointIndices.Length)return settings.Points[VisiblePointIndices[row]];
            if(row==9)return settings.SellQuantityPoint;
            if(row==10)return settings.SellQuantityEndPoint;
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
            try{settings=persist?TradeMacroSettings.Load(root):new TradeMacroSettings();}catch(Exception e){settings=new TradeMacroSettings();settingsReadError="Could not read saved trade settings. Existing files are preserved; editing and activation are disabled: "+e.Message;log(settingsReadError);}
            var flow=new FlowLayoutPanel {Dock=DockStyle.Fill,AutoScroll=true,FlowDirection=FlowDirection.TopDown,WrapContents=false,Padding=new Padding(10)};Controls.Add(flow);
            flow.Controls.Add(new Label {AutoSize=true,MaximumSize=new Size(740,0),Text="F1 buys, F2 sells, F3 stops this helper. F8 is the emergency stop. All clicks and drags use virtual mouse input in the selected, focused game window. Trading hotkeys are released during a hunt; coin conversion can run during quiet moments."});
            flow.Controls.Add(activate);
            var keys=new FlowLayoutPanel {AutoSize=true};keys.Controls.Add(new Label {Text="Buy hotkey",AutoSize=true,Padding=new Padding(0,5,0,0)});keys.Controls.Add(buyKey);keys.Controls.Add(new Label {Text="Sell hotkey",AutoSize=true,Padding=new Padding(0,5,0,0)});keys.Controls.Add(sellKey);flow.Controls.Add(keys);
            var counts=new FlowLayoutPanel {AutoSize=true};counts.Controls.Add(new Label {Text="Buy / Sell loops",AutoSize=true,Padding=new Padding(0,5,0,0)});counts.Controls.Add(loops);counts.Controls.Add(new Label {Text="Buy / Sell clicks per loop",AutoSize=true,Padding=new Padding(0,5,0,0)});counts.Controls.Add(clicks);flow.Controls.Add(counts);flow.Controls.Add(buyQuantity);tips.SetToolTip(buyQuantity,"Once per backpack, before all repeated purchase clicks, drag the saved quantity slider from 1 to its right endpoint. Uses the shared Buy/Sell slider coordinates, including in MAX. The shop determines the maximum, normally 100.");flow.Controls.Add(sellQuantity);tips.SetToolTip(sellQuantity,"Capture the centre of the quantity slider handle while it shows 1, then capture its rightmost position just before the right arrow. The helper drags between these points once per Sell backpack before repeated trade clicks. The shop determines the maximum, normally 100.");
            flow.Controls.Add(maxSpeed);flow.Controls.Add(confirmSwaps);tips.SetToolTip(confirmSwaps,"Checks item identity before and after each backpack drag, including MAX. Waits up to 2 seconds for the swap to arrive. Stops instead of silently buying into the wrong backpack. Adds UI reads at backpack transitions.");flow.Controls.Add(reducedMoves);tips.SetToolTip(reducedMoves,"Only affects MAX Buy/Sell. Omits repeated mouse-position refreshes before button-down/up; each click still positions once and drags retain their movement path. Real cursor activity may cause wrong targets. Disable to restore the previous behavior. Coin clicks are unchanged.");tips.SetToolTip(maxSpeed,"Runs saved Buy/Sell coordinates with minimal delays. The shared Before returning backpack pause still applies in MAX. Confirm backpack swaps checks identities before and after each backpack move. Purchase clicks use saved coordinates. Platinum conversion runs after every five Sell backpacks. F3 and window guards remain active.");flow.Controls.Add(fastInput);flow.Controls.Add(fewerReads);tips.SetToolTip(fewerReads,"Reuse button references for up to 2 seconds. Every press still checks the live target. Keeps configured delays and backpack checks.");flow.Controls.Add(gold);flow.Controls.Add(platinum);
            tips.SetToolTip(fastInput,"Faster Buy/Sell clicks and drags. Your configured delays are kept. If the game misses purchases or returns, switch this off or increase your delays.");
            points.Columns.Add(new DataGridViewTextBoxColumn {Name="point",HeaderText="Point",ReadOnly=true,FillWeight=50});
            points.Columns.Add(new DataGridViewTextBoxColumn {Name="x",HeaderText="Client X",FillWeight=14});points.Columns.Add(new DataGridViewTextBoxColumn {Name="y",HeaderText="Client Y",FillWeight=14});
            points.Columns.Add(new DataGridViewButtonColumn {Name="capture",HeaderText="",Text="Capture (3s)",UseColumnTextForButtonValue=true,FillWeight=22});
            var actions=new FlowLayoutPanel {AutoSize=true};actions.Controls.Add(buy);actions.Controls.Add(sell);actions.Controls.Add(showDelays);actions.Controls.Add(import);var stop=new Button {Text="Stop helper",AutoSize=true};stop.Click+=delegate{StopHelper();};actions.Controls.Add(stop);flow.Controls.Add(actions);var outer=new FlowLayoutPanel {AutoSize=true};outer.Controls.Add(containerSequence);outer.Controls.Add(new Label {Text="Containers",AutoSize=true});outer.Controls.Add(containerCount);outer.Controls.Add(new Label {Text="Open/return wait (ms)",AutoSize=true});outer.Controls.Add(containerSettle);flow.Controls.Add(outer);flow.Controls.Add(status);flow.Controls.Add(configuration);
            var coordinatesPage=new TabPage("Coordinates");var delaysPage=new TabPage("Delays (ms)");configuration.TabPages.AddRange(new[]{coordinatesPage,delaysPage});
            var calibration=new FlowLayoutPanel {Dock=DockStyle.Bottom,Height=32};calibration.Controls.Add(resetPoints);points.Dock=DockStyle.Fill;coordinatesPage.Controls.Add(points);coordinatesPage.Controls.Add(calibration);delaysPage.Controls.Add(delays);
            showDelays.Click+=delegate{configuration.SelectedTab=delaysPage;Present(armed?"Delays are shown below. Turn off Activate or press Stop helper to edit them; then activate again to apply.":"Edit Buy/F1 and Sell/F2 delays below. Values save automatically; your coordinates stay unchanged.");};
            resetPoints.Click+=delegate{settings.Points=TradeMacroSettings.EmptyPoints();settings.Width=settings.Height=0;captureRow=-1;Save();Reload();Present("Points cleared. Record the points for the new window layout.");};
            buyQuantity.CheckedChanged+=delegate{settings.SetBuyQuantityMaximum=buyQuantity.Checked;Save();};
            sellQuantity.CheckedChanged+=delegate{settings.SetSellQuantityMaximum=sellQuantity.Checked;Save();};
            containerSequence.CheckedChanged+=delegate{settings.ContainerSequenceEnabled=containerSequence.Checked;Save();};containerCount.ValueChanged+=delegate{settings.ContainerCount=(int)containerCount.Value;Save();};containerSettle.ValueChanged+=delegate{settings.ContainerSettleMs=(int)containerSettle.Value;Save();};
            Reload();
            delays.PropertyValueChanged+=delegate(object sender,PropertyValueChangedEventArgs e){
                try{settings.Delays.Validate();Save();}
                catch(System.IO.InvalidDataException error){if(e.ChangedItem.PropertyDescriptor!=null)e.ChangedItem.PropertyDescriptor.SetValue(settings.Delays,e.OldValue);delays.Refresh();Present(error.Message);}
            };
            activate.CheckedChanged+=delegate{if(!syncing){if(activate.Checked)Arm();else Disarm();}};
            gold.CheckedChanged+=delegate{convertGold=settings.ConvertGold=gold.Checked;Save();};platinum.CheckedChanged+=delegate{convertPlatinum=settings.ConvertPlatinum=platinum.Checked;Save();};
            confirmSwaps.CheckedChanged+=delegate{settings.ConfirmBackpackSwaps=confirmSwaps.Checked;Save();};
            reducedMoves.CheckedChanged+=delegate{settings.ExperimentalReducedMouseMoves=reducedMoves.Checked;Save();};
            maxSpeed.CheckedChanged+=delegate{settings.ExperimentalMaxSpeed=maxSpeed.Checked;Save();};
            fewerReads.CheckedChanged+=delegate{settings.ExperimentalFewerReads=fewerReads.Checked;Save();};
            fastInput.CheckedChanged+=delegate{settings.ExperimentalFastInput=fastInput.Checked;Save();};
            loops.ValueChanged+=delegate{settings.BuyLoops=(int)loops.Value;Save();};clicks.ValueChanged+=delegate{settings.BuyClicks=(int)clicks.Value;Save();};
            buyKey.KeyDown+=delegate(object sender,KeyEventArgs e){CaptureKey(e,true);};sellKey.KeyDown+=delegate(object sender,KeyEventArgs e){CaptureKey(e,false);};
            points.CellEndEdit+=delegate(object sender,DataGridViewCellEventArgs e){int value;if(e.RowIndex<0||!Int32.TryParse(Convert.ToString(points.Rows[e.RowIndex].Cells[e.ColumnIndex].Value),out value)||value < -1||value>32767){Reload();return;}if(e.ColumnIndex==1)PointAt(e.RowIndex).X=value;if(e.ColumnIndex==2)PointAt(e.RowIndex).Y=value;Save();};
            points.CellContentClick+=delegate(object sender,DataGridViewCellEventArgs e){if(e.RowIndex>=0&&e.ColumnIndex==3&&!armed&&!busy){captureRow=e.RowIndex;captureAt=DateTime.UtcNow.AddSeconds(3);Present("Hover "+PointName(captureRow)+" in the selected game within 3 seconds.");}};
            import.Click+=delegate{try{var selected=RequireGame();var imported=settings.Copy();imported.ImportAhk(Native.Bounds(selected.Handle),Native.WindowBounds(selected.Handle));settings=imported;Save();Reload();Present("Original AHK positions imported for this window. Verify each point before enabling.");}catch(Exception e){Reload();Present(e.Message);}};
            buy.Click+=delegate{Queue(1,true);};sell.Click+=delegate{Queue(2,true);};
            timer.Tick+=delegate{if(Native.StopHeld&&armed)StopHelper();CaptureTick();RefreshControls();};timer.Start();
            Present(settingsReadError??(settings.RecoveredFromBackup?"Saved trade settings recovered from backup. Coordinates and delays are retained; activate when ready.":"Disabled. Coordinates and delays save automatically. Activation stays off after restarting the bot."));RefreshControls();
        }
        void Reload(){
            syncing=true;try{gold.Checked=convertGold=settings.ConvertGold;platinum.Checked=convertPlatinum=settings.ConvertPlatinum;fastInput.Checked=settings.ExperimentalFastInput;fewerReads.Checked=settings.ExperimentalFewerReads;maxSpeed.Checked=settings.ExperimentalMaxSpeed;confirmSwaps.Checked=settings.ConfirmBackpackSwaps;reducedMoves.Checked=settings.ExperimentalReducedMouseMoves;buyQuantity.Checked=settings.SetBuyQuantityMaximum;sellQuantity.Checked=settings.SetSellQuantityMaximum;containerSequence.Checked=settings.ContainerSequenceEnabled;containerCount.Value=settings.ContainerCount;containerSettle.Value=settings.ContainerSettleMs;loops.Value=settings.BuyLoops;clicks.Value=settings.BuyClicks;buyKey.Text=KeyText(settings.BuyKey);sellKey.Text=KeyText(settings.SellKey);points.Rows.Clear();for(int i=0;i<32;i++)points.Rows.Add(PointName(i),PointAt(i).X,PointAt(i).Y,"Capture (3s)");delays.SelectedObject=settings.Delays;}finally{syncing=false;}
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
                captureRow=-1;armed=true;cancellation=new CancellationTokenSource();var token=cancellation.Token;var copy=settings.Copy();
                helper=new Thread(delegate(){Work(selected,copy,token);}) {IsBackground=true,Name="Trade and coin helper"};helper.Start();Save();Present(huntRunning?"Coin helper active. Buy/Sell/F3 hotkeys are released during the hunt.":"Active: "+KeyText(settings.BuyKey)+" buys; "+KeyText(settings.SellKey)+" sells; F3 stops this helper. F8 is the emergency stop.");
            }catch(Exception e){Disarm();Present(e.Message);}RefreshControls();
        }
        void Disarm(){armed=false;captureRow=-1;Interlocked.Exchange(ref request,0);ReleaseKeys();if(cancellation!=null)cancellation.Cancel();if(!points.IsDisposed)points.EndEdit();syncing=true;activate.Checked=false;syncing=false;RefreshControls();}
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
                var clock=Stopwatch.StartNew();LiveSink input=null;CoinConverter coins=null;
                while(!token.IsCancellationRequested){
                    if(Native.StopHeld)throw new OperationCanceledException();
                    if(huntRunning||Native.GetForegroundWindow()!=selected.Handle){if(token.WaitHandle.WaitOne(50))break;continue;}
                    lock(operationGate){
                        if(huntRunning)continue;
                        int wanted=Interlocked.Exchange(ref request,0);
                        if(input==null){input=new LiveSink(selected.Handle,selected.Pid,virtualClicks:true,virtualLootSpeed:VirtualLootSpeed.Normal,allowVirtualCursorMovement:true) {ReducedTradeMouseMoves=copy.ExperimentalReducedMouseMoves};coins=new CoinConverter(client,input,delegate{return clock.ElapsedMilliseconds;},log,delegate{return GoldEnabled;},delegate{return PlatinumEnabled;});}
                        if(wanted!=0){
                            busy=true;var port=new ClientTradeMacroPort(client,input,((IGroundUiData)client).GroundUi,log,copy.ExperimentalFastInput,delegate{return clock.ElapsedMilliseconds;},copy.ExperimentalFewerReads,copy.ExperimentalMaxSpeed,copy.ConfirmBackpackSwaps);var engine=new TradeMacroEngine(port,copy);Stopwatch sequenceClock=null;TradeInputTiming inputTiming=null;
                            try{
                                int completedBackpacks=0;int sequence=wanted>10?wanted-10:wanted;if(wanted>10){Present("Switch to the selected game; starting in 3 seconds.");if(token.WaitHandle.WaitOne(3000))token.ThrowIfCancellationRequested();}
                                var release=Stopwatch.StartNew();int key=(sequence==1?copy.BuyKey:copy.SellKey)&(int)Keys.KeyCode;
                                while(!Native.ControlsReleased||Native.KeyHeld(key)){if(release.ElapsedMilliseconds>3000)throw new InvalidOperationException("Release the hotkey and mouse buttons before trading.");if(token.WaitHandle.WaitOne(10))token.ThrowIfCancellationRequested();}
                                if(copy.ExperimentalMaxSpeed)log("Trade MAX: fast coordinate sequence; backpack swap confirmation="+copy.ConfirmBackpackSwaps+". Input completion does not confirm purchases.");sequenceClock=Stopwatch.StartNew();if(copy.ExperimentalMaxSpeed)inputTiming=new TradeInputTiming();engine.RunContainers(sequence,token,delegate(int container,int count,int done,int total){Present("Container "+container+"/"+count+" - "+(sequence==1?"Buy":"Sell")+": "+done+" / "+total+(copy.ExperimentalMaxSpeed?" input sent.":" completed."));},delegate(CancellationToken ct){
                                    completedBackpacks++;
                                    if(sequence==2 && completedBackpacks%5==0){
                                        log("Trade Sell: platinum conversion checkpoint after "+completedBackpacks+" backpacks.");
                                        coins.ConvertPlatinumStacks(ct);
                                    }else if(!copy.ExperimentalMaxSpeed)coins.Tick(ct);
                                });
                                Present((sequence==1?"Buy":"Sell")+" sequence finished.");
                            }catch(OperationCanceledException){if(engine.NeedsReturn)Present("Sequence interrupted. Backpack may still be at the trade position; restore it manually.");throw;}
                            catch(Exception e){Present((String.IsNullOrEmpty(engine.CurrentAction)?"":engine.CurrentAction+" - ")+e.Message+(engine.NeedsReturn?" Backpack may still be at the trade position; restore it before retrying.":""));input=null;}
                            finally{if(sequenceClock!=null)sequenceClock.Stop();if(inputTiming!=null){inputTiming.Dispose();log(inputTiming.Report());}if(sequenceClock!=null)log("Trade timing "+(copy.ExperimentalMaxSpeed?"MAX":copy.ExperimentalFastInput?"experimental":"normal")+": total="+sequenceClock.ElapsedMilliseconds+" ms; confirm backpack swaps="+copy.ConfirmBackpackSwaps+"; reduced mouse moves="+(copy.ExperimentalMaxSpeed&&copy.ExperimentalReducedMouseMoves)+"; fewer reads="+copy.ExperimentalFewerReads+"; macro UI="+port.UiReads+" reads / "+port.UiReadMilliseconds+" ms; clicks="+port.ClicksSent+"; drags="+port.DragsSent+"; configured waits="+port.ConfiguredWaitMs+" ms.");busy=false;}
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
        void RefreshControls(){activate.Enabled=settingsReadError==null;gold.Enabled=platinum.Enabled=settingsReadError==null;buyQuantity.Enabled=sellQuantity.Enabled=confirmSwaps.Enabled=containerSequence.Enabled=containerCount.Enabled=containerSettle.Enabled=reducedMoves.Enabled=maxSpeed.Enabled=fewerReads.Enabled=fastInput.Enabled=points.Enabled=delays.Enabled=buyKey.Enabled=sellKey.Enabled=loops.Enabled=clicks.Enabled=import.Enabled=resetPoints.Enabled=settingsReadError==null&&!armed&&!busy;buy.Enabled=sell.Enabled=armed&&!huntRunning&&!busy;}
        protected override void WndProc(ref Message m){
            if(m.Msg==0x312&&keysRegistered){
                int id=m.WParam.ToInt32();
                if(id==TradeHelperHotkeys.Stop){StopHelper();return;}
                if(id==TradeHelperHotkeys.Buy||id==TradeHelperHotkeys.Sell){var selected=game();if(selected!=null&&Native.GetForegroundWindow()==selected.Handle&&!Native.StopHeld)Queue(id==TradeHelperHotkeys.Buy?1:2,false);return;}
            }base.WndProc(ref m);
        }
        protected override void Dispose(bool disposing){if(disposing){Disarm();timer.Stop();timer.Dispose();tips.Dispose();if(helper!=null&&helper.IsAlive)helper.Join(1500);if(cancellation!=null)cancellation.Dispose();}base.Dispose(disposing);}
#if TESTS
        internal void SmokeTest(){if(points.Rows.Count!=32||activate.Checked||!gold.Checked||!platinum.Checked||fastInput.Checked||maxSpeed.Checked||reducedMoves.Checked||loops.Value!=20||clicks.Value!=6||sellQuantity.Checked||buyQuantity.Checked||!confirmSwaps.Checked)throw new Exception("Trade helper defaults or points are missing.");
            if(PointAt(2)!=settings.Points[2]||PointAt(7)!=settings.Points[10]||PointAt(8)!=settings.Points[11]||PointAt(9)!=settings.SellQuantityPoint||PointAt(10)!=settings.SellQuantityEndPoint||PointAt(11)!=settings.ContainerPoints[0]||PointAt(31)!=settings.ContainerPoints[20])throw new Exception("Shared trade coordinate rows must map to existing saved points.");
            foreach(DataGridViewRow row in points.Rows)if(Convert.ToString(row.Cells[0].Value).StartsWith("Sell: click"))throw new Exception("Obsolete Sell click coordinates must be hidden.");
        }
        internal void ShowDelaysForSmokeTest(){showDelays.PerformClick();delays.ExpandAllGridItems();if(configuration.SelectedIndex!=1)throw new Exception("Show delays must open the timing controls.");}
        internal void CheckUnreadableSettingsForTest(){if(settingsReadError==null||activate.Enabled||points.Enabled||delays.Enabled)throw new Exception("Unreadable saved coordinates must not be overwritten by default settings.");}
        internal void EnableBuyQuantityForTest(){buyQuantity.Checked=true;}
        internal void EnableMaxSpeedForTest(){maxSpeed.Checked=true;}
        internal void EnableReducedMovesForTest(){reducedMoves.Checked=true;}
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
