using System;
using System.Collections.Generic;
using System.Drawing;
using System.Diagnostics;
using System.Threading;
using System.Windows.Forms;
namespace LuaActions {
    internal static class VialPackingBindings {
        internal static ContainerUiWindow Ground(ContainerUiSnapshot ui,TileSnapshot tile){
            var exact=ui.Windows.FindAll(w=>w.IdentityMatched&&!w.CorpseCandidate&&Array.Exists(tile.Items,i=>i.Container&&i.Instance==w.Container.ItemInstance));
            if(exact.Count==1)return exact[0];
            var candidates=ui.Windows.FindAll(w=>w.IdentityMatched&&!w.CorpseCandidate&&Array.Exists(tile.Items,i=>i.Container&&i.Id==w.Container.ItemId));
            return candidates.Count==1?candidates[0]:null;
        }
        internal static ContainerUiWindow Equipped(ContainerUiSnapshot ui,ContainerUiWindow ground){
            var equipment=ui.BackpackItems.FindAll(i=>(i.WidgetPath??"").EndsWith("/slotBack",StringComparison.Ordinal));
            if(equipment.Count!=1)return null;var item=equipment[0];
            var candidates=ui.Windows.FindAll(w=>w.IdentityMatched&&!w.CorpseCandidate&&(ground==null||w.Container.Id!=ground.Container.Id)&&w.Container.ItemId==item.ItemId);
            var exact=candidates.Find(w=>w.Container.ItemInstance==item.Instance);
            return exact??(candidates.Count==1?candidates[0]:null);
        }
        // Only used between batches, when there are no outstanding return receipts.
        internal static ContainerUiWindow Resolve(ContainerUiSnapshot ui,BagBinding expected) {
            var matches=ui.Windows.FindAll(w=>!w.CorpseCandidate&&w.Container.ItemId==expected.ItemId&&w.Container.Name==expected.Name);
            var exact=matches.FindAll(w=>w.Container.ItemInstance==expected.ItemInstance);
            ContainerUiWindow selected=null;
            if(exact.Count==1)selected=exact[0];
            else if(exact.Count>1)selected=exact.Find(w=>w.Container.Id==expected.WindowId);
            if(selected==null)selected=matches.Find(w=>w.Container.Id==expected.WindowId);
            if(selected==null&&matches.Count==1)selected=matches[0];
            if(selected==null)throw new InvalidOperationException("The selected "+expected.Name+" is missing or ambiguous. Read open bags and select it again.");
            if(!selected.IdentityMatched)throw new InvalidOperationException("Expand the selected "+expected.Name+" and keep it visible before pulling.");
            return selected;
        }
    }
    internal sealed class PackingOverlayButton : Button {
        public PackingOverlayButton(){SetStyle(ControlStyles.Selectable,false);TabStop=false;}
        protected override void WndProc(ref Message m){if(m.Msg==0x21){m.Result=new IntPtr(3);return;}base.WndProc(ref m);}
#if TESTS
        internal void TestClick(){if(Enabled)OnClick(EventArgs.Empty);}
#endif
    }
    internal sealed class VialPackingOverlay : Form {
        readonly PackingOverlayButton pull=new PackingOverlayButton {Text="Pull backpacks",AutoSize=true},back=new PackingOverlayButton {Text="Put back",AutoSize=true};
        readonly Label status=new Label {Dock=DockStyle.Bottom,Height=32};
        readonly PackingOverlayButton sell=new PackingOverlayButton {Text="Sell vials",AutoSize=true};
        readonly PackingOverlayButton together=new PackingOverlayButton {Text="Pull + sell + store",AutoSize=true};
        readonly PackingOverlayButton buyTogether=new PackingOverlayButton {Text="Pull + buy + store",AutoSize=true};
        readonly PackingOverlayButton hovered=new PackingOverlayButton {Text="Fill hovered BP (3s)",AutoSize=true};
        public Action Next,Return,Stop,Sell,Together,BuyTogether,FillHovered;
        protected override bool ShowWithoutActivation {get{return true;}}
        protected override CreateParams CreateParams {get{var p=base.CreateParams;p.ExStyle|=0x08000000;return p;}}
        protected override void WndProc(ref Message m){if(m.Msg==0x21){m.Result=new IntPtr(3);return;}base.WndProc(ref m);}
        public VialPackingOverlay(bool simple=false){
            Text=simple?"Vial helper":"Backpack batches";TopMost=true;ShowInTaskbar=false;FormBorderStyle=FormBorderStyle.FixedToolWindow;
            if(simple)ControlBox=false;
            StartPosition=FormStartPosition.Manual;ClientSize=new Size(simple?460:920,78);
            var row=new FlowLayoutPanel {Dock=DockStyle.Top,AutoSize=true};var stop=new PackingOverlayButton {Text="Stop (F8)",AutoSize=true};
            row.Controls.AddRange(simple?new Control[]{hovered,stop}:new Control[]{hovered,buyTogether,together,pull,sell,back,stop});Controls.Add(row);Controls.Add(status);
            hovered.Click+=delegate{if(FillHovered!=null)FillHovered();};
            buyTogether.Click+=delegate{if(BuyTogether!=null)BuyTogether();};
            together.Click+=delegate{if(Together!=null)Together();};
            sell.Click+=delegate{if(Sell!=null)Sell();};
            pull.Click+=delegate{if(Next!=null)Next();};back.Click+=delegate{if(Return!=null)Return();};stop.Click+=delegate{if(Stop!=null)Stop();};
            FormClosing+=delegate(object sender,FormClosingEventArgs e){if(e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Hide();}};
        }
        public void Present(bool busy,bool pending,bool ready,string message,bool sellingAllowed=true){hovered.Enabled=!busy&&!pending;pull.Enabled=together.Enabled=buyTogether.Enabled=ready&&!busy&&!pending;back.Enabled=ready&&!busy&&pending;sell.Enabled=ready&&!busy&&sellingAllowed;status.Text=message;}
#if TESTS
        internal void TestButtons(){
            int pulls=0,returns=0,sales=0,combined=0,buys=0;Next=delegate{pulls++;};Return=delegate{returns++;};Sell=delegate{sales++;};Together=delegate{combined++;};BuyTogether=delegate{buys++;};
            Present(false,false,true,"Ready");pull.TestClick();back.TestClick();sell.TestClick();together.TestClick();buyTogether.TestClick();
            Present(false,true,true,"Batch out");pull.TestClick();back.TestClick();sell.TestClick();together.TestClick();buyTogether.TestClick();
            Present(true,true,true,"Working");pull.TestClick();back.TestClick();sell.TestClick();together.TestClick();buyTogether.TestClick();
            if(pulls!=1||returns!=1||sales!=2||combined!=1||buys!=1||pull.CanSelect||back.CanSelect||sell.CanSelect||together.CanSelect||buyTogether.CanSelect)throw new Exception("Batch buttons must respect outstanding backpacks and preserve game focus.");
            Next=Return=Sell=Together=BuyTogether=null;
        }
#endif
    }
    internal sealed class VialPackingForm : Form {
        readonly GameChoice game;readonly Action<string> log;
        readonly ComboBox storage=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,Width=480,Tag="bag"},main=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,Width=480,Tag="bag"},processed=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,Width=480,Tag="bag"};
        readonly ComboBox mode=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,Width=220};
        readonly NumericUpDown maximum=new NumericUpDown {Minimum=1,Maximum=1000,Value=5,Width=85};
        readonly NumericUpDown pullLevels=new NumericUpDown {Minimum=-1,Maximum=127,Value=-1,Width=55},processedLevels=new NumericUpDown {Minimum=0,Maximum=127,Value=0,Width=55};
        readonly Button read=new Button {Text="Detect open bags",AutoSize=true},enable=new Button {Text="Show / reopen in-game buttons",AutoSize=true},reset=new Button {Text="Rescan / change bags",AutoSize=true},learn=new Button {Text="Learn vial type from open main window",AutoSize=true};
        readonly Button swap=new Button {Text="Swap storage bags and switch mode",AutoSize=true};
        readonly Button fillHovered=new Button {Text="Fill hovered backpack: equip, buy max x6, return (3s)",AutoSize=true};
        readonly TextBox fillKey=new TextBox {ReadOnly=true,Width=150,Text="F11"};
        readonly Button applyFillKey=new Button {Text="Set hotkey",AutoSize=true};
        readonly string hotkeyPath;
        Keys pendingFillKey=Keys.F11,activeFillKey=Keys.None;int hotkeyId=811;bool hotkeyRegistered;
        readonly Label status=new Label {AutoSize=true,MaximumSize=new Size(480,0)};
        readonly VialPackingOverlay overlay=new VialPackingOverlay(true);
        readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer {Interval=50};
        readonly HashSet<int> vialIds=new HashSet<int>();
        ClientData client;IVialPackingPort port;VialPackingSession batch;BagBinding storageBinding,mainBinding,processedBinding;
        LiveSink packingSink;
        HashSet<string> sourceHolders,processedHolders;
        Thread worker;CancellationTokenSource cancel;bool closeWhenIdle;
        bool Busy {get{return worker!=null&&worker.IsAlive;}}
        bool Outstanding {get{return batch!=null&&(batch.Outstanding>0||batch.HasPending);}}
        public VialPackingForm(GameChoice game,Action<string> log,string settingsRoot=null){
            hotkeyPath=settingsRoot==null?null:System.IO.Path.Combine(settingsRoot,"vial-fill-hotkey.txt");
            if(hotkeyPath!=null)try{int value;if(System.IO.File.Exists(hotkeyPath)&&Int32.TryParse(System.IO.File.ReadAllText(hotkeyPath),out value)&&ValidFillKey((Keys)value)){pendingFillKey=(Keys)value;fillKey.Text=new KeysConverter().ConvertToString(pendingFillKey);}}catch(System.IO.IOException){}
            this.game=game;this.log=log;Text="Backpack batches";ClientSize=new Size(530,500);MinimumSize=new Size(550,535);StartPosition=FormStartPosition.CenterParent;
            var layout=new FlowLayoutPanel {Dock=DockStyle.Fill,Padding=new Padding(12),FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true};Controls.Add(layout);
            layout.Controls.Add(read);layout.Controls.Add(new Label {Text="Pull storage (unprocessed backpacks)",AutoSize=true});layout.Controls.Add(storage);
            layout.Controls.Add(new Label {Text="Main backpack (batch destination)",AutoSize=true});layout.Controls.Add(main);
            layout.Controls.Add(new Label {Text="Processed storage (Put back destination)",AutoSize=true});layout.Controls.Add(processed);
            mode.Items.AddRange(new object[]{"Empty backpacks - buy / fill","Vial backpacks - sell"});mode.SelectedIndex=0;
            var options=new FlowLayoutPanel {AutoSize=true};options.Controls.Add(mode);options.Controls.Add(new Label {Text="Maximum",AutoSize=true,Padding=new Padding(8,5,0,0)});options.Controls.Add(maximum);layout.Controls.Add(options);
            var levels=new FlowLayoutPanel {AutoSize=true};levels.Controls.Add(new Label {Text="Holder levels: Pull (-1 = auto)",AutoSize=true,Padding=new Padding(0,5,0,0)});levels.Controls.Add(pullLevels);levels.Controls.Add(new Label {Text="Processed",AutoSize=true,Padding=new Padding(8,5,0,0)});levels.Controls.Add(processedLevels);layout.Controls.Add(levels);
            layout.Controls.Add(new Label {AutoSize=true,MaximumSize=new Size(480,0),Text="0: storage -> payload. 1: storage -> holders -> payload. 2: storage -> sections -> holders -> payload. Prepare the holders before starting; payload backpacks stay closed in processed storage."});
            layout.Controls.Add(enable);layout.Controls.Add(swap);
            layout.Controls.Add(fillHovered);
            layout.Controls.Add(new Label {AutoSize=true,MaximumSize=new Size(480,0),Text="Pull storage -> Main -> Processed storage. Keep all three roots open in separate windows. Use separate storage trees outside Main. The first pull maps processed holders once. Buy/fill or sell manually, then Put back. Swap bags and mode for the next trip."});
            layout.Controls.Add(learn);layout.Controls.Add(reset);layout.Controls.Add(status);
            read.Click+=delegate{ReadBags();};enable.Click+=delegate{Enable();};reset.Click+=delegate{Reset();};learn.Click+=delegate{Learn();};swap.Click+=delegate{SwapStorage();};
            overlay.Next=delegate{Run(false);};overlay.Return=delegate{Run(true);};overlay.Stop=Stop;
            overlay.Sell=SellVials;
            overlay.Together=delegate{Run(false,true);};
            overlay.BuyTogether=delegate{Run(false,true,true);};
            overlay.FillHovered=FillHovered;fillHovered.Click+=delegate{FillHovered();};
            timer.Tick+=delegate{if(Native.StopHeld)Stop();};timer.Start();
            mode.SelectedIndexChanged+=delegate{Present("Mode: "+mode.SelectedItem+". Pull backpacks when ready.");};Present("Detect and select the three bags to begin.");
            pullLevels.ValueChanged+=delegate{sourceHolders=null;};processedLevels.ValueChanged+=delegate{processedHolders=null;};
            FormClosing+=delegate(object sender,FormClosingEventArgs e){if(Busy){e.Cancel=true;closeWhenIdle=true;Stop();}else if(Outstanding)log("Backpack batch closed with backpacks still out. Put them into processed storage manually; batch receipts are kept only while this tool is open.");};
            FormClosed+=delegate{if(hotkeyRegistered)Native.UnregisterHotKey(Handle,hotkeyId);timer.Dispose();overlay.Dispose();if(client!=null)client.Dispose();if(cancel!=null)cancel.Dispose();};
            // The active helper needs no batch-storage assignments.
            layout.Controls.Clear();Text="Vial helper - hotkeys";ClientSize=new Size(530,210);MinimumSize=new Size(550,250);
            layout.Controls.Add(new Label {AutoSize=true,MaximumSize=new Size(480,0),Text="Set your fill hotkey below. In game, hover a backpack and press it to equip, buy maximum x6, and return it. F8 stops. The overlay stays open until you close this helper; no backpack setup is required."});
            var shortcut=new FlowLayoutPanel {AutoSize=true};shortcut.Controls.Add(new Label {Text="Fill hotkey:",AutoSize=true,Padding=new Padding(0,5,0,0)});shortcut.Controls.Add(fillKey);shortcut.Controls.Add(applyFillKey);layout.Controls.Add(shortcut);
            layout.Controls.Add(status);
            fillKey.KeyDown+=delegate(object sender,KeyEventArgs e){e.SuppressKeyPress=true;e.Handled=true;if(ValidFillKey(e.KeyData)){pendingFillKey=e.KeyData;fillKey.Text=new KeysConverter().ConvertToString(pendingFillKey);}else Present("Choose a key or combination; F8 is reserved for Stop.");};
            applyFillKey.Click+=delegate{SetFillHotkey();};
            Present("Ready. No backpack assignments needed.");
            Shown+=delegate{ShowHelperOverlay();if(game.Pid!=int.MaxValue)SetFillHotkey();};
            timer.Tick+=delegate{if(Visible&&!closeWhenIdle&&!overlay.Visible)ShowHelperOverlay();};
        }
        internal static bool ValidFillKey(Keys key){var code=key&Keys.KeyCode;return (key&~(Keys.KeyCode|Keys.Modifiers))==0&&code!=Keys.F8&&((code>=Keys.F1&&code<=Keys.F24)||(code>=Keys.A&&code<=Keys.Z)||(code>=Keys.D0&&code<=Keys.D9)||(code>=Keys.NumPad0&&code<=Keys.NumPad9));}
        void SetFillHotkey(){
            if(Busy)return;
            if(!ValidFillKey(pendingFillKey)){Present("Choose a valid fill hotkey. F8 is reserved for Stop.");return;}
            if(!hotkeyRegistered||activeFillKey!=pendingFillKey){
                uint modifiers=0x4000;if((pendingFillKey&Keys.Control)!=0)modifiers|=2;if((pendingFillKey&Keys.Alt)!=0)modifiers|=1;if((pendingFillKey&Keys.Shift)!=0)modifiers|=4;
                int next=hotkeyId==811?812:811;
                if(!Native.RegisterHotKey(Handle,next,modifiers,(uint)(pendingFillKey&Keys.KeyCode))){Present("Hotkey is already in use. Choose another key or combination. Previous hotkey retained.");return;}
                if(hotkeyRegistered)Native.UnregisterHotKey(Handle,hotkeyId);
                hotkeyId=next;hotkeyRegistered=true;activeFillKey=pendingFillKey;
            }
            string message="Fill hotkey: "+new KeysConverter().ConvertToString(activeFillKey)+". Hover a backpack and press it; no countdown.";
            if(hotkeyPath!=null)try{System.IO.File.WriteAllText(hotkeyPath,((int)activeFillKey).ToString());}catch(Exception e){message+=" Could not save preference: "+e.Message;}
            Present(message);
        }
        protected override void WndProc(ref Message m){
            if(m.Msg==0x312&&hotkeyRegistered&&m.WParam.ToInt32()==hotkeyId){
                if(!Busy&&!Outstanding&&Native.GetForegroundWindow()==game.Handle&&!Native.StopHeld)FillHovered(Cursor.Position);
                return;
            }
            base.WndProc(ref m);
        }
        void ShowHelperOverlay(){
            if(IsDisposed||Disposing)return;
            if(!overlay.Visible){var bounds=game.Handle==IntPtr.Zero?Screen.FromControl(this).WorkingArea:Native.Bounds(game.Handle);overlay.Location=new Point(bounds.Left+20,Math.Max(bounds.Top,bounds.Bottom-overlay.Height-45));overlay.Show();}
        }
        void Present(string text){
            fillKey.Enabled=applyFillKey.Enabled=!Busy;
            fillHovered.Enabled=!Busy&&!Outstanding;
            status.Text=text;read.Enabled=!Busy&&!Outstanding;storage.Enabled=main.Enabled=processed.Enabled=!Busy&&!Outstanding&&port==null;enable.Enabled=!Busy;
            mode.Enabled=maximum.Enabled=pullLevels.Enabled=processedLevels.Enabled=!Busy&&!Outstanding&&(batch==null||batch.Finished);
            reset.Enabled=!Busy&&!Outstanding;learn.Enabled=!Busy&&client!=null;learn.Visible=mode.SelectedIndex==1&&vialIds.Count==0;
            swap.Enabled=!Busy&&!Outstanding&&port!=null&&(batch==null||batch.Finished);
            overlay.Present(Busy,Outstanding,port!=null,text,batch==null||!batch.HasPending);
        }
        void ReadBags(bool rescan=false){try{
            if(Busy||Outstanding)return;
            if(client==null)client=new ClientData(game.Pid);
            var ui=client.ContainerUi();int oldStorage=-1,oldMain=-1,oldProcessed=-1;
            try{if(storageBinding!=null)oldStorage=VialPackingBindings.Resolve(ui,storageBinding).Container.Id;}catch(InvalidOperationException){}
            try{if(mainBinding!=null)oldMain=VialPackingBindings.Resolve(ui,mainBinding).Container.Id;}catch(InvalidOperationException){}
            try{if(processedBinding!=null)oldProcessed=VialPackingBindings.Resolve(ui,processedBinding).Container.Id;}catch(InvalidOperationException){}
            try{var player=client.Player();var ground=VialPackingBindings.Ground(ui,client.Tile(player.X,player.Y,player.Z));if(oldStorage<0&&ground!=null&&ground.Container.Id!=oldProcessed)oldStorage=ground.Container.Id;var equipped=VialPackingBindings.Equipped(ui,ground);if(oldMain<0&&equipped!=null)oldMain=equipped.Container.Id;}catch(InvalidOperationException){}
            bool kept=PopulateBags(ui,oldStorage,oldMain,rescan,oldProcessed);
            try{foreach(var p in client.ItemNames())if(String.Equals(p.Value,"vial",StringComparison.OrdinalIgnoreCase)||String.Equals(p.Value,"empty vial",StringComparison.OrdinalIgnoreCase))vialIds.Add(p.Key);}catch(InvalidOperationException){}
            Present(kept?"Bags refreshed. Storage cache kept: "+batch.IndexedBags+" known bags. Ready to pull.":"Choose Pull storage, Main and Processed storage, then mode and maximum.");
        }catch(Exception e){Present(e.Message);}}
        bool PopulateBags(ContainerUiSnapshot ui,int oldStorage,int oldMain,bool rescan,int oldProcessed=-1){
            var source=ui.Windows.Find(w=>w.Container.Id==oldStorage&&w.IdentityMatched&&!w.CorpseCandidate);
            var target=ui.Windows.Find(w=>w.Container.Id==oldMain&&w.IdentityMatched&&!w.CorpseCandidate);
            var output=ui.Windows.Find(w=>w.Container.Id==oldProcessed&&w.IdentityMatched&&!w.CorpseCandidate);
            bool kept=!rescan&&batch!=null&&source!=null&&target!=null&&source!=target&&batch.CanReuseStorage(source.Container)&&batch.CanReuseProcessed(output==null?null:output.Container);
            if(!kept){batch=null;port=null;sourceHolders=processedHolders=null;overlay.Hide();}
            storage.Items.Clear();main.Items.Clear();processed.Items.Clear();
            foreach(var w in ui.Windows)if(w.IdentityMatched&&!w.CorpseCandidate){var b=BagBinding.From(w.Container);storage.Items.Add(b);main.Items.Add(b);processed.Items.Add(b);}
            for(int i=0;i<storage.Items.Count;i++)if(((BagBinding)storage.Items[i]).WindowId==oldStorage)storage.SelectedIndex=i;
            for(int i=0;i<main.Items.Count;i++)if(((BagBinding)main.Items[i]).WindowId==oldMain)main.SelectedIndex=i;
            for(int i=0;i<processed.Items.Count;i++)if(((BagBinding)processed.Items[i]).WindowId==oldProcessed)processed.SelectedIndex=i;
            return kept;
        }
        void Enable(){try{
            if(port!=null){if(!overlay.Visible)overlay.Show(this);else overlay.BringToFront();Present(status.Text);return;}
            var a=storage.SelectedItem as BagBinding;var b=main.SelectedItem as BagBinding;var c=processed.SelectedItem as BagBinding;
            if(client==null||a==null||b==null||c==null)throw new InvalidOperationException("Detect and select Pull storage, Main and Processed storage first.");
            var ui=client.ContainerUi();var aw=ui.Windows.Find(w=>a.Matches(w.Container));var bw=ui.Windows.Find(w=>b.Matches(w.Container));
            var cw=ui.Windows.Find(w=>c.Matches(w.Container));
            if(aw==null||bw==null||cw==null||a.WindowId==b.WindowId||a.WindowId==c.WindowId||b.WindowId==c.WindowId||a.ItemInstance==b.ItemInstance||a.ItemInstance==c.ItemInstance||b.ItemInstance==c.ItemInstance)throw new InvalidOperationException("Select three different, currently open bags.");
            VialPackingSession.Complete(aw.Container);VialPackingSession.Complete(bw.Container);VialPackingSession.Complete(cw.Container);
            var sink=new LiveSink(game.Handle,game.Pid,instantContainers:true,virtualClicks:true,virtualLootSpeed:VirtualLootSpeed.Max,allowVirtualCursorMovement:true);
            packingSink=sink;
            port=new VialPackingPort(client.ContainerUi,sink,delegate{var p=client.Player();PlayerSafety.RequireAlive(p);return !p.Walking;},log,client.Containers);
            storageBinding=a;mainBinding=b;processedBinding=c;var bounds=Native.Bounds(game.Handle);overlay.Location=new Point(bounds.Left+20,bounds.Bottom-overlay.Height-45);overlay.Show(this);
            Present("Pull -> Main -> Processed. The first pull maps processed storage; later batches reuse it.");
        }catch(Exception e){Present(e.Message);}}
        void Learn(){try{
            var binding=mainBinding??main.SelectedItem as BagBinding;if(client==null||binding==null)throw new InvalidOperationException("Read and select the main backpack first.");
            var w=client.ContainerUi().Windows.Find(x=>x.Container.Id==binding.WindowId&&x.IdentityMatched&&!x.CorpseCandidate);
            if(w==null||w.Container.Items.Length==0)throw new InvalidOperationException("Open a backpack containing only empty vials in the main window, then click Learn.");
            VialPackingSession.Complete(w.Container);int id=w.Container.Items[0].Id;
            foreach(var item in w.Container.Items)if(item.Container||item.Id!=id)throw new InvalidOperationException("The sample must contain only vials of one type.");
            vialIds.Clear();vialIds.Add(id);Present("Vial type learned. Return to the main backpack before pulling.");
        }catch(Exception e){Present(e.Message);}}
        void Reset(){if(Busy||Outstanding)return;ReadBags(true);}
        void SwapStorage(){
            if(Busy||Outstanding||port==null||batch!=null&&!batch.Finished)return;
            var a=storage.SelectedItem as BagBinding;var c=processed.SelectedItem as BagBinding;if(a==null||c==null)return;
            var nextSource=batch==null?processedHolders:batch.ProcessedHolderPaths();var nextOutput=batch==null?sourceHolders:batch.SourceHolderPaths();
            int oldPull=(int)pullLevels.Value;pullLevels.Value=processedLevels.Value;
            int depth=0;if(nextOutput!=null)foreach(string path in nextOutput)if(path.Length>0)depth=Math.Max(depth,path.Split('/').Length);
            processedLevels.Value=Math.Min(127,oldPull<0?depth:oldPull);sourceHolders=nextSource;processedHolders=nextOutput;
            batch=null;storageBinding=c;processedBinding=a;SetBinding(storage,c);SetBinding(processed,a);mode.SelectedIndex=1-mode.SelectedIndex;
            Present("Storage bags swapped. Mode: "+mode.SelectedItem+". Ready to pull.");
        }
        static void SetBinding(ComboBox choices,BagBinding binding){
            if(binding==null)return;
            for(int i=0;i<choices.Items.Count;i++){
                var existing=choices.Items[i] as BagBinding;
                if(existing!=null&&existing.WindowId==binding.WindowId&&existing.ItemId==binding.ItemId&&existing.Name==binding.Name){choices.Items[i]=binding;choices.SelectedIndex=i;return;}
            }
            choices.SelectedIndex=choices.Items.Add(binding);
        }
        void Run(bool puttingBack,bool together=false,bool buying=false){
            if(Busy||port==null||puttingBack&&!Outstanding)return;
            if(together){if(Outstanding)return;mode.SelectedIndex=buying?0:1;}
            bool empty=mode.SelectedIndex==0;int limit=(int)maximum.Value,inputDepth=(int)pullLevels.Value,outputDepth=(int)processedLevels.Value;
            var selectedStorage=storage.SelectedItem as BagBinding;var selectedMain=main.SelectedItem as BagBinding;var selectedProcessed=processed.SelectedItem as BagBinding;
            if(cancel!=null)cancel.Dispose();cancel=new CancellationTokenSource();var token=cancel.Token;
            client.UiReadCancellation=token;client.UiReadSafetyCheck=delegate{if(Native.StopHeld)throw new OperationCanceledException();PlayerSafety.RequireAlive(client.Player());};
            worker=new Thread(delegate(){string message;
                var elapsed=Stopwatch.StartNew();long nextProgress=0;var live=port as VialPackingPort;int uiStart=live==null?0:live.UiReads,nativeStart=live==null?0:live.ContainerReads;
                try{
                    if(together){packingSink.Check();client.VialTrade(new HashSet<int>(vialIds));}
                    string phase="Pulling";
                    Action report=delegate{
                        if(elapsed.ElapsedMilliseconds<nextProgress)return;nextProgress=elapsed.ElapsedMilliseconds+100;
                        string progress=puttingBack||phase=="Storing"?"To processed storage: "+batch.Outstanding+" left":phase+" "+batch.Outstanding+"/"+limit+" - checked "+batch.Inspected+", holders "+batch.ProcessedHolders;
                        if(!IsDisposed&&IsHandleCreated)try{BeginInvoke((Action)delegate{Present(progress);});}catch(InvalidOperationException){}
                    };
                    if(puttingBack){batch.Progress=report;batch.PutBack(token);message="Batch deposited in processed storage in "+elapsed.Elapsed.TotalSeconds.ToString("0.0")+" s. Ready.";}
                    else {
                        if(batch==null||batch.Finished){
                            var ui=client.ContainerUi();
                            var a=VialPackingBindings.Resolve(ui,selectedStorage??storageBinding).Container;
                            var b=VialPackingBindings.Resolve(ui,selectedMain??mainBinding).Container;
                            var c=VialPackingBindings.Resolve(ui,selectedProcessed??processedBinding).Container;
                            storageBinding=BagBinding.From(a);mainBinding=BagBinding.From(b);processedBinding=BagBinding.From(c);
                            log("Backpack batch: mode="+(empty?"empty":"filled with vials")+"; pull window="+a.Id+"; main window="+b.Id+"; processed window="+c.Id+"; maximum="+limit);
                            if((!empty||together)&&vialIds.Count==0)throw new InvalidOperationException("Recognize the vial type with Learn before using NPC trade automation.");
                            bool reused=batch!=null&&batch.RestartBatch(a,b,vialIds,limit,empty,c,outputDepth,inputDepth);
                            if(!reused)batch=new VialPackingSession(port,a,b,vialIds,limit,false,true,empty,c,sourceHolders,processedHolders,outputDepth,inputDepth);
                            log("Backpack storage index: "+(reused?"reused":"fresh scan")+"; known bags="+batch.IndexedBags);
                        }
                        batch.Progress=report;
                        if(together){
                            bool done=VialBatchSale.Run(delegate{while(batch.Next(token))report();},delegate{return batch.Outstanding>0;},delegate{
                                phase=buying?"Buying":"Selling";nextProgress=0;report();var ids=new HashSet<int>(vialIds);
                                if(buying){var buyer=new VialBuying(delegate{return client.VialTrade(ids);},packingSink,ids);log("Vial purchase: "+buyer.Buy(batch.EmptyBatchSlots,token));return buyer.Remaining;}
                                var seller=new VialSelling(delegate{return client.VialTrade(ids);},packingSink,ids);log("Vial sale: "+seller.Sell(token));return seller.Remaining;
                            },delegate{phase="Storing";nextProgress=0;report();batch.PutBack(token);},token,buying?"Purchase incomplete. Batch kept in Main.":"Vials remain unsold. Batch kept in Main.");
                            message=done?"Batch pulled, vials "+(buying?"bought":"sold")+" and backpacks stored in "+elapsed.Elapsed.TotalSeconds.ToString("0.0")+" s.":"No matching "+(buying?"empty":"vial")+" backpacks available.";
                        }else{
                        while(batch.Next(token))report();
                        message=batch.Outstanding==0?"No "+(empty?"empty backpacks":"backpacks containing the recognized vial type")+" found.":batch.Outstanding+" ready in "+elapsed.Elapsed.TotalSeconds.ToString("0.0")+" s. Do your actions, then Put back.";
                        if(batch.CompletionReason!=null&&batch.CompletionReason!="Maximum reached.")message+=" "+batch.CompletionReason;
                        }
                    }
                }catch(OperationCanceledException){message="Stopped. Put back returns any backpacks already pulled.";}
                catch(Exception e){message=e.Message;}
                if(batch!=null){storageBinding=BagBinding.From(batch.StorageRoot);mainBinding=batch.Destination;if(batch.ProcessedRoot!=null)processedBinding=BagBinding.From(batch.ProcessedRoot);}
                log("Backpack batch: "+message);
                log("Backpack timing: "+elapsed.ElapsedMilliseconds+" ms; checked="+(batch==null?0:batch.Inspected)+"; cached pulls="+(batch==null?0:batch.CachedPulls)+"; skipped branches="+(batch==null?0:batch.SkippedBranches)+"; UI reads="+(live==null?0:live.UiReads-uiStart)+"; container reads="+(live==null?0:live.ContainerReads-nativeStart));
                if(!IsDisposed&&IsHandleCreated)try{BeginInvoke((Action)delegate{worker=null;client.UiReadCancellation=CancellationToken.None;client.UiReadSafetyCheck=null;SetBinding(storage,storageBinding);SetBinding(main,mainBinding);SetBinding(processed,processedBinding);Present(message);if(closeWhenIdle)Close();});}catch(InvalidOperationException){}
            });worker.IsBackground=true;worker.Start();Present(puttingBack?"Putting the batch back...":"Pulling up to "+limit+" backpacks...");
        }
        public void Stop(){if(cancel!=null)cancel.Cancel();}
        void FillHovered(){FillHovered(null);}
        void FillHovered(Point? capturedHover){
            if(Busy||Outstanding)return;
            try{
                if(client==null)client=new ClientData(game.Pid);
                if(vialIds.Count==0)foreach(var pair in client.ItemNames())if(VialTradeView.EmptyName(pair.Value))vialIds.Add(pair.Key);
                if(vialIds.Count==0)throw new InvalidOperationException("Could not recognize empty vials.");
                if(packingSink==null)packingSink=new LiveSink(game.Handle,game.Pid,instantContainers:true,virtualClicks:true,virtualLootSpeed:VirtualLootSpeed.Max,allowVirtualCursorMovement:true);
                packingSink.Check();client.VialTrade(new HashSet<int>(vialIds));
            }catch(Exception e){Present(e.Message);return;}
            if(cancel!=null)cancel.Dispose();cancel=new CancellationTokenSource();var token=cancel.Token;
            client.UiReadCancellation=token;client.UiReadSafetyCheck=delegate{packingSink.Check();var p=client.Player();PlayerSafety.RequireAlive(p);if(p.Walking)throw new InvalidOperationException("Stand still while filling the backpack.");};
            var ids=new HashSet<int>(vialIds);
            worker=new Thread(delegate(){string message;var sequence=new HoveredBackpackFill(client.ContainerUi,(IBackpackSwapSink)packingSink);
                try{
                    if(capturedHover.HasValue){
                        var release=Stopwatch.StartNew();while(!Native.ControlsReleased||Native.KeyHeld((int)(activeFillKey&Keys.KeyCode))){if(release.ElapsedMilliseconds>=2000)throw new InvalidOperationException("Release the fill hotkey before filling.");if(token.WaitHandle.WaitOne(20))token.ThrowIfCancellationRequested();}
                    }else if(token.WaitHandle.WaitOne(3000))token.ThrowIfCancellationRequested();
                    packingSink.Check();var point=capturedHover??Cursor.Position;var bounds=Native.Bounds(game.Handle);point.Offset(-bounds.X,-bounds.Y);
                    sequence.Equip(point,token);
                    message=new VialBuying(delegate{return client.VialTrade(ids);},packingSink,ids).BuyMaximumSix(token);
                    sequence.Return(token);message+=" Backpack returned.";
                }catch(OperationCanceledException){message="Stopped.";}
                catch(Exception e){message=e.Message;}
                if(sequence.NeedsReturn)message+=" Check both backpacks and restore them manually before continuing.";
                log("Hovered backpack fill: "+message);
                if(!IsDisposed&&IsHandleCreated)try{BeginInvoke((Action)delegate{worker=null;client.UiReadCancellation=CancellationToken.None;client.UiReadSafetyCheck=null;Present(message);if(closeWhenIdle)Close();});}catch(InvalidOperationException){}
            });worker.IsBackground=true;worker.Start();Present(capturedHover.HasValue?"Filling the backpack under your hotkey cursor...":"Hover a backpack in an open storage bag within 3 seconds. Keep NPC Trade and your equipped backpack visible.");
        }
        void SellVials(){
            if(Busy||client==null||packingSink==null||batch!=null&&batch.HasPending)return;
            if(cancel!=null)cancel.Dispose();cancel=new CancellationTokenSource();var token=cancel.Token;
            client.UiReadCancellation=token;client.UiReadSafetyCheck=delegate{packingSink.Check();PlayerSafety.RequireAlive(client.Player());};
            var ids=new HashSet<int>(vialIds);
            worker=new Thread(delegate(){string message;
                try{message=new VialSelling(delegate{return client.VialTrade(ids);},packingSink,ids).Sell(token);}
                catch(OperationCanceledException){message="Selling stopped. Check the NPC count before selling again.";}
                catch(Exception e){message=e.Message;}
                log("Vial sale: "+message);
                if(!IsDisposed&&IsHandleCreated)try{BeginInvoke((Action)delegate{worker=null;client.UiReadCancellation=CancellationToken.None;client.UiReadSafetyCheck=null;Present(message);if(closeWhenIdle)Close();});}catch(InvalidOperationException){}
            });worker.IsBackground=true;worker.Start();Present("Selling empty vials...");
        }
#if TESTS
        internal bool TestHelperOverlay {get{return overlay.Visible&&!overlay.ControlBox;}}
        internal void TestHotkeysOnly(){
            var layout=Controls[0];
            foreach(Control control in layout.Controls)if(control is ComboBox||control is NumericUpDown||control==fillHovered||control==read||control==enable)throw new Exception("Vial helper must expose only hotkey settings and status.");
            WindowState=FormWindowState.Minimized;Application.DoEvents();
            if(!overlay.Visible||overlay.Owner!=null)throw new Exception("Vial overlay must remain visible independently of minimized settings.");
            WindowState=FormWindowState.Normal;Application.DoEvents();
        }
        internal void TestSwapStorage(IVialPackingPort testPort,VialPackingSession testBatch){
            var ui=new ContainerUiSnapshot();foreach(int window in new[]{3,5,7})ui.Windows.Add(new ContainerUiWindow {IdentityMatched=true,Container=testPort.Read(window)});
            PopulateBags(ui,3,5,true,7);port=testPort;batch=testBatch;mode.SelectedIndex=0;pullLevels.Value=-1;processedLevels.Value=0;
            SwapStorage();
            if(((BagBinding)storage.SelectedItem).WindowId!=7||((BagBinding)main.SelectedItem).WindowId!=5||((BagBinding)processed.SelectedItem).WindowId!=3||mode.SelectedIndex!=1||pullLevels.Value!=0||processedLevels.Value!=0||batch!=null||sourceHolders==null||processedHolders==null)throw new Exception("Storage swap must preserve folder roles and update the three assignments and mode.");
            port=null;batch=null;Present("Ready");
        }
        internal void TestRefreshCache(IVialPackingPort testPort,VialPackingSession testBatch){
            port=testPort;batch=testBatch;
            var ui=new ContainerUiSnapshot();
            ui.Windows.Add(new ContainerUiWindow {IdentityMatched=true,Container=testPort.Read(3)});
            ui.Windows.Add(new ContainerUiWindow {IdentityMatched=true,Container=testPort.Read(5)});
            if(!PopulateBags(ui,3,5,false)||batch!=testBatch||port!=testPort)throw new Exception("Detect open bags must preserve the same storage cache and port.");
            if(PopulateBags(ui,3,5,true)||batch!=null||port!=null)throw new Exception("Explicit Rescan must clear the storage cache and bindings.");
        }
        internal void TestReopenWithBatch(IVialPackingPort testPort,VialPackingSession testBatch){
            port=testPort;batch=testBatch;Present("Batch out");
            if(!enable.Enabled||read.Enabled||mode.Enabled)throw new Exception("Overlay reopening must remain available while outstanding receipts protect bag and mode selection.");
            Enable();overlay.Close();Enable();
            if(!overlay.Visible||overlay.IsDisposed||batch!=testBatch||!Outstanding)throw new Exception("Reopening the overlay must preserve the existing batch receipts.");
            overlay.Hide();batch=null;port=null;Present("Ready");
        }
#endif
    }
}
