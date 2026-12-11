using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace LuaActions {
    internal sealed class BackpackRebuildForm : Form {
        readonly GameChoice game;readonly Action<string> log;
        readonly ComboBox outer=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,Width=530},storage=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,Width=530};
        readonly Button detect=new Button {Text="Detect open bags",AutoSize=true},scan=new Button {Text="Scan / preview",AutoSize=true},run=new Button {Text="Rebuild backpacks (3s)",AutoSize=true},stop=new Button {Text="Stop (F8)",AutoSize=true};
        readonly Label status=new Label {AutoSize=true,MaximumSize=new Size(530,0)};
        readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer {Interval=50};
        ClientData client;BackpackRebuild plan;CancellationTokenSource cancel;Thread worker;bool closing;
        bool Busy {get{return worker!=null&&worker.IsAlive;}}
        public BackpackRebuildForm(GameChoice game,Action<string> log){
            this.game=game;this.log=log;Text="Backpack sorter";ClientSize=new Size(580,420);MinimumSize=new Size(600,460);StartPosition=FormStartPosition.CenterParent;
            var layout=new FlowLayoutPanel {Dock=DockStyle.Fill,Padding=new Padding(12),FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true};Controls.Add(layout);
            layout.Controls.Add(new Label {AutoSize=true,MaximumSize=new Size(530,0),Text="Open only the outer bag and its storage backpack, in separate visible windows. Close other container windows before scanning. Only the storage tree is scanned. Keep the character still and other helpers stopped. F8 stops."});
            layout.Controls.Add(detect);layout.Controls.Add(new Label {Text="Outer bag: receives partial vial backpacks",AutoSize=true});layout.Controls.Add(outer);
            layout.Controls.Add(new Label {Text="Storage backpack: contains your main backpacks",AutoSize=true});layout.Controls.Add(storage);
            layout.Controls.Add(new Label {AutoSize=true,MaximumSize=new Size(530,0),Text="Target: main -> 20 backpacks -> 20 backpacks each -> 20 vials each. Full vial backpacks first; empty backpacks build the later structure. Partial vial backpacks stay intact in the outer bag. Requires one additional free outer slot for rearranging. Loose foreign items / mixed contents stop the scan."});
            var buttons=new FlowLayoutPanel {AutoSize=true};buttons.Controls.Add(scan);buttons.Controls.Add(run);buttons.Controls.Add(stop);layout.Controls.Add(buttons);layout.Controls.Add(status);
            detect.Click+=delegate{Detect();};scan.Click+=delegate{Start(false);};run.Click+=delegate{Start(true);};stop.Click+=delegate{Stop();};
            outer.SelectedIndexChanged+=delegate{plan=null;Present("Select bags, then scan.");};storage.SelectedIndexChanged+=delegate{plan=null;Present("Select bags, then scan.");};
            timer.Tick+=delegate{if(Busy&&Native.StopHeld)Stop();};timer.Start();
            FormClosing+=delegate(object sender,FormClosingEventArgs e){if(Busy){closing=true;e.Cancel=true;Stop();}};
            FormClosed+=delegate{timer.Dispose();if(client!=null)client.Dispose();if(cancel!=null)cancel.Dispose();};
            Present("Detect open bags, select the two roots, then scan to preview before moving backpacks.");
        }
        void Present(string text){
            if(IsDisposed)return;status.Text=text;detect.Enabled=outer.Enabled=storage.Enabled=scan.Enabled=!Busy;run.Enabled=!Busy&&plan!=null;stop.Enabled=Busy;
        }
        void Report(string text){if(IsDisposed||!IsHandleCreated)return;BeginInvoke((Action)delegate{Present(text);});}
        void Detect(){try{
            plan=null;if(client==null)client=new ClientData(game.Pid);
            var ui=client.ContainerUi();outer.Items.Clear();storage.Items.Clear();
            foreach(var window in ui.Windows)if(window.IdentityMatched&&!window.CorpseCandidate){var binding=BagBinding.From(window.Container);outer.Items.Add(binding);storage.Items.Add(binding);}
            Present("Select the outer bag and its directly nested storage backpack. They must be open separately.");
        }catch(Exception e){Present(e.Message);}}
        void Start(bool execute){
            if(Busy)return;
            try{
                if(client==null)throw new InvalidOperationException("Detect open bags first.");
                var outside=outer.SelectedItem as BagBinding;var inside=storage.SelectedItem as BagBinding;
                if(outside==null||inside==null)throw new InvalidOperationException("Select both bags first.");
                if(execute&&plan==null)throw new InvalidOperationException("Scan first.");
                if(cancel!=null)cancel.Dispose();cancel=new CancellationTokenSource();var token=cancel.Token;
                var selectedPlan=plan;
                var sink=new LiveSink(game.Handle,game.Pid,instantContainers:true,virtualClicks:true,virtualLootSpeed:VirtualLootSpeed.Normal,allowVirtualCursorMovement:true);
                var port=BackpackRebuildPort.Live(client,sink,delegate{var player=client.Player();PlayerSafety.RequireAlive(player);return !player.Walking;},log,outside.WindowId,inside.WindowId);
                worker=new Thread(delegate(){
                    string result;BackpackRebuild ready=null;
                    try{
                        if(token.WaitHandle.WaitOne(3000))token.ThrowIfCancellationRequested();
                        sink.Check();
                        if(execute){selectedPlan.Run(token);result="Done. "+selectedPlan.Summary+" Verified moves: "+selectedPlan.Moves;}
                        else {
                            foreach(var bag in client.Containers())if(bag.Id!=outside.WindowId&&bag.Id!=inside.WindowId)throw new InvalidOperationException("Close other container windows before scanning. Keep only the selected outer bag and storage backpack open so a click cannot toggle another open backpack closed.");
                            var ids=new HashSet<int>();foreach(var pair in client.ItemNames())if(String.Equals(pair.Value,"vial",StringComparison.OrdinalIgnoreCase)||String.Equals(pair.Value,"empty vial",StringComparison.OrdinalIgnoreCase))ids.Add(pair.Key);
                            var source=port.Read(outside.WindowId);var target=port.Read(inside.WindowId);
                            if(!outside.Matches(source)||!inside.Matches(target))throw new InvalidOperationException("Selected bags changed. Detect again.");
                            ready=new BackpackRebuild(port,source,target,ids,Report);ready.Scan(token);result=ready.Summary+" Ready to rebuild.";
                        }
                    }catch(OperationCanceledException){ready=null;result="Stopped. No automatic undo. Reopen the outer and storage root windows, detect and scan again.";}
                    catch(Exception e){ready=null;result=e.Message+" Reopen the two root windows and scan again.";}
                    log("Backpack sorter: "+result);
                    BeginInvoke((Action)delegate{worker=null;plan=execute?null:ready;Present(result);if(closing)Close();});
                });worker.IsBackground=true;worker.Start();Present("Starting in 3 seconds. Focus the game window. F8 stops.");
            }catch(Exception e){Present(e.Message);}
        }
        void Stop(){if(cancel!=null)cancel.Cancel();}
    }
}
