using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;
namespace LuaActions {
    internal sealed class RouteRecordingForm : Form {
        readonly Func<PlayerSnapshot> read;
        readonly Func<string> source;
        readonly Action<string> update,log;
        readonly Timer timer=new Timer {Interval=75};
        readonly Button start=new Button {Text="Record route",AutoSize=true},stop=new Button {Text="Stop recording",AutoSize=true},apply=new Button {Text="Apply route",AutoSize=true};
        readonly Label status=new Label {Dock=DockStyle.Fill,AutoEllipsis=true};
        readonly DataGridView changes=new DataGridView {Dock=DockStyle.Fill,AutoGenerateColumns=false,AllowUserToAddRows=false,AllowUserToDeleteRows=false,RowHeadersVisible=false};
        readonly Label details=new Label {Dock=DockStyle.Fill};
        readonly string initialRoute;
        RouteRecorder recorder=new RouteRecorder();bool recording;
        DateTime sampled;
        static string RouteToken(string text){return RouteDocument.Read("local p={\nroute={}\n}").Write(RouteDocument.Read(text).Points);}
        public RouteRecordingForm(Func<PlayerSnapshot> read,Func<string> source,Action<string> update,Action<string> log,string stopShortcut="F8",int ropeItemId=0){
            this.read=read;this.source=source;this.update=update;this.log=log;initialRoute=RouteToken(source());
            Text="Record route while playing";Font=new Font("Segoe UI",9);ClientSize=new Size(650,390);MinimumSize=new Size(620,380);StartPosition=FormStartPosition.CenterParent;
            var layout=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=1,RowCount=6,Padding=new Padding(8)};
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute,42));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,38));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,30));layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,60));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,36));Controls.Add(layout);
            layout.Controls.Add(new Label {Dock=DockStyle.Fill,Text="Record, then play normally. Walking points are simplified; floor changes stay exact.\nStop to confirm stairs, ladders or tool actions. Your current route stays intact until Apply."});
            var actions=new FlowLayoutPanel {Dock=DockStyle.Fill};actions.Controls.Add(start);actions.Controls.Add(stop);layout.Controls.Add(actions);layout.Controls.Add(status);
            changes.Columns.Add(new DataGridViewTextBoxColumn {HeaderText="Observed floor change",DataPropertyName="Location",AutoSizeMode=DataGridViewAutoSizeColumnMode.Fill,ReadOnly=true});
            var action=new DataGridViewComboBoxColumn {HeaderText="Confirm replay action",DataPropertyName="Action",Width=170};action.Items.AddRange("Confirm action","UP","RIGHT","DOWN","LEFT","F2","RIGHT_CLICK_UP","ROPE");changes.Columns.Add(action);layout.Controls.Add(changes);
            details.Text="UP / RIGHT / DOWN / LEFT: step onto stairs. RIGHT_CLICK_UP: use the character tile.\nF2: configured up hotkey. ROPE: right-click your chosen tool, then click the tile under you.\n"+(ropeItemId>0?"Rope/tool selected. Keep its backpack open during replay.":"For ROPE, choose the rope/tool on Cavebot before opening the recorder.");layout.Controls.Add(details);
            var bottom=new FlowLayoutPanel {Dock=DockStyle.Fill};bottom.Controls.Add(apply);var close=new Button {Text="Discard / close",AutoSize=true};bottom.Controls.Add(close);layout.Controls.Add(bottom);
            start.Click+=delegate{try{recorder=new RouteRecorder {RopeItemId=ropeItemId};recorder.Observe(read());sampled=DateTime.UtcNow;recording=true;changes.DataSource=null;timer.Start();RefreshState("Recording. Play normally; return here to stop, or press "+stopShortcut+".");}catch(Exception e){RefreshState(e.Message);}};
            stop.Click+=delegate{StopRecording("Recording stopped. Confirm each floor-change action, then Apply.");};
            timer.Tick+=delegate{try{if((DateTime.UtcNow-sampled).TotalMilliseconds>1500)throw new InvalidOperationException("Sampling interrupted: recording stopped to avoid missing turns or floor changes.");recorder.Observe(read());sampled=DateTime.UtcNow;RefreshState("Recording: "+recorder.SampleCount+" observed tiles; "+recorder.Transitions.Count+" floor changes.");}catch(Exception e){StopRecording(e.Message);}};
            apply.Click+=delegate{try{changes.EndEdit();var points=recorder.Build();if(RouteToken(source())!=initialRoute)throw new InvalidOperationException("The route changed since recording opened. Close this draft and record again; nothing was overwritten.");var next=RouteDocument.Read(source()).Write(points);update(next);log("Recorded route applied: "+recorder.SampleCount+" observed tiles -> "+points.Count+" waypoints; "+recorder.Transitions.Count+" confirmed floor changes. Save the profile to keep a separate file.");DialogResult=DialogResult.OK;Close();}catch(Exception e){RefreshState(e.Message);}};
            close.Click+=delegate{Close();};FormClosing+=delegate{timer.Stop();recording=false;};RefreshState("Ready. Record route starts a new recording draft.");
        }
        internal void StopCapture(){if(recording)StopRecording("Recording stopped. Confirm each floor-change action, then Apply.");}
        void StopRecording(string message){timer.Stop();recording=false;changes.DataSource=new BindingList<RecordedTransition>(recorder.Transitions);RefreshState(message);}
        void RefreshState(string text){status.Text=text;start.Enabled=!recording;stop.Enabled=recording;apply.Enabled=!recording&&recorder.SampleCount>1;changes.Enabled=!recording;}

#if TESTS
internal static void Test(string root){
            string original="local p={\nroute={{x=90,y=90,z=7}}\n}\n",text=original;int writes=0;
            var p=new PlayerSnapshot {Name="Fixture",X=100,Y=100,Z=7,Health=100,MaxHealth=100};
            using(var form=new RouteRecordingForm(delegate{return p;},delegate{return text;},delegate(string next){text=next;writes++;},delegate{})){
                form.Show();form.start.PerformClick();p.X=101;form.recorder.Observe(p);p.Z=8;form.recorder.Observe(p);form.recorder.Transitions[0].Action="DOWN";form.StopRecording("Review: 3 observed tiles, 1 floor change.");Application.DoEvents();using(var image=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(image,new Rectangle(Point.Empty,image.Size));image.Save(System.IO.Path.Combine(root,"development","route-recording-preview.png"));}
                if(text!=original||writes!=0)throw new Exception("Recording must not change the active route before Apply.");
                form.apply.PerformClick();if(writes!=1||RouteDocument.Read(text).Points.Count!=3)throw new Exception("Apply must commit the reviewed route once.");
            }
            text=original;writes=0;
            using(var form=new RouteRecordingForm(delegate{return p;},delegate{return text;},delegate(string next){text=next;writes++;},delegate{})){
                form.Show();form.start.PerformClick();p.X++;form.recorder.Observe(p);form.StopRecording("Review");text=original.Replace("x=90","x=91");form.apply.PerformClick();
                if(writes!=0||!form.Visible)throw new Exception("An externally edited route must not be overwritten by Apply.");form.Close();
            }
            Console.WriteLine("PASS: route draft remains isolated until Apply and rejects conflicting route edits");
        }
#endif

        protected override void Dispose(bool disposing){if(disposing)timer.Dispose();base.Dispose(disposing);}
    }
}
