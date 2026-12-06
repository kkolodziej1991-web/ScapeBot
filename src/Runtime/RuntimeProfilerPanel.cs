using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace LuaActions {
    // Detached profiler snapshots only. This control never reads the game,
    // plans an action, sends input, or changes a running session's lifecycle.
    public sealed class RuntimeProfilerPanel : UserControl {
        static readonly string[] CategoryOrder={"Lua","Read","Movement","Targeting","Loot","Healing","Wait","Diagnostics","Other"};
        static readonly Color[] SeriesColors={Color.FromArgb(65,137,223),Color.FromArgb(0,169,183),Color.FromArgb(230,159,0),Color.FromArgb(213,94,0),Color.FromArgb(0,158,115),Color.FromArgb(204,121,167),Color.FromArgb(145,150,157),Color.FromArgb(134,111,209),Color.FromArgb(84,103,125)};
        readonly RuntimeProfiler profiler;
        readonly CheckBox measurement=new CheckBox {Text="Live-Messung",AutoSize=true,Margin=new Padding(3,7,10,0)};
        readonly CheckBox showWait=new CheckBox {Text="Warten im Graph",AutoSize=true,Margin=new Padding(3,7,6,0)};
        readonly ComboBox viewMode=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,Width=125,Margin=new Padding(3,4,5,0)};
        readonly Button export=new Button {Text="Messung speichern",AutoSize=true,Height=28,Margin=new Padding(3,2,0,0),Enabled=false};
        readonly Button liveView=new Button {Text="Live-Ansicht",AutoSize=true,Height=28,Margin=new Padding(3,2,0,0),Visible=false};
        readonly Label state=new Label {Dock=DockStyle.Fill,AutoEllipsis=true,Padding=new Padding(3,1,0,0)};
        readonly Label bottleneck=new Label {Dock=DockStyle.Fill,AutoEllipsis=true,Padding=new Padding(3,1,0,0)};
        readonly Label currentAction=new Label {Dock=DockStyle.Fill,AutoEllipsis=true,Padding=new Padding(3,1,0,0)};
        readonly TimingSurface graph=new TimingSurface();
        readonly RankGrid ranks=new RankGrid();
        readonly FlowLayoutPanel legend=new FlowLayoutPanel {Dock=DockStyle.Fill,WrapContents=true,Margin=Padding.Empty,Padding=new Padding(3,0,0,0)};
        readonly System.Windows.Forms.Timer refresh=new System.Windows.Forms.Timer {Interval=250};
        readonly ToolTip tips=new ToolTip();
        bool fixtureMode,changing,frozenMode;
        string capturedDescription;
        ProfilerSnapshot displayed;

        public event Action<bool> MeasurementChanged;
        public event Action<ProfilerSnapshot> ExportRequested;
        public bool MeasurementEnabled {get{return measurement.Checked;}set{measurement.Checked=value;}}
        public ProfilerSnapshot DisplayedSnapshot {get{return displayed;}}

        public RuntimeProfilerPanel(RuntimeProfiler profiler) {
            if(profiler==null)throw new ArgumentNullException("profiler");
            this.profiler=profiler;Dock=DockStyle.Fill;Padding=new Padding(5);Font=new Font("Segoe UI",9);
            var layout=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=1,RowCount=6,Margin=Padding.Empty};
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute,34));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute,65));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent,55));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute,43));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent,45));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute,32));Controls.Add(layout);
            var controls=new FlowLayoutPanel {Dock=DockStyle.Fill,WrapContents=false,Margin=Padding.Empty};
            viewMode.Items.AddRange(new object[]{"Bereiche","Details","Warte-Gründe"});viewMode.SelectedIndex=1;
            controls.Controls.Add(measurement);controls.Controls.Add(showWait);controls.Controls.Add(viewMode);
            var clear=new Button {Text="Zurücksetzen",AutoSize=true,Height=28,Margin=new Padding(3,2,0,0)};controls.Controls.Add(clear);controls.Controls.Add(export);controls.Controls.Add(liveView);layout.Controls.Add(controls,0,0);
            var summary=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,Margin=Padding.Empty};for(int row=0;row<3;row++)summary.RowStyles.Add(new RowStyle(SizeType.Percent,100f/3));summary.Controls.Add(state,0,0);summary.Controls.Add(bottleneck,0,1);summary.Controls.Add(currentAction,0,2);layout.Controls.Add(summary,0,1);
            graph.Dock=DockStyle.Fill;graph.Margin=new Padding(3,1,3,2);layout.Controls.Add(graph,0,2);layout.Controls.Add(legend,0,3);
            ranks.Dock=DockStyle.Fill;ranks.ReadOnly=true;ranks.AllowUserToAddRows=false;ranks.AllowUserToDeleteRows=false;ranks.AllowUserToResizeRows=false;ranks.RowHeadersVisible=false;ranks.BackgroundColor=Color.White;ranks.BorderStyle=BorderStyle.FixedSingle;ranks.SelectionMode=DataGridViewSelectionMode.FullRowSelect;ranks.MultiSelect=false;ranks.AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill;ranks.ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.AutoSize;ranks.RowTemplate.Height=22;ranks.Margin=new Padding(3,0,3,2);
            AddColumn("category","Bereich / Aktion",44);AddColumn("rate","ms/s",14);AddColumn("average","Ø ms",14);AddColumn("maximum","Max. ms",14);AddColumn("calls","Aufrufe",14);layout.Controls.Add(ranks,0,4);
            layout.Controls.Add(new Label {Dock=DockStyle.Fill,AutoEllipsis=true,Text="Exklusive gemessene Laufzeit · Verlauf 30 s, Rangliste bis 5 s · keine CPU-% oder Watt",Padding=new Padding(3,3,0,0),ForeColor=Color.DimGray},0,5);
            tips.SetToolTip(measurement,"Kann während einer laufenden Jagd eingeschaltet werden. Ausgeschaltet werden keine neuen Zeitmessungen gesammelt.");
            tips.SetToolTip(showWait,"Wartezeit im Graph ein-/ausblenden. Benannte Warte-Gründe bleiben in der Detailansicht sichtbar; Warten ist keine Rechenlast.");
            tips.SetToolTip(viewMode,"Details zeigt benannte Funktionen und Aufrufer. Warte-Gründe filtert gezielt die gemessenen Warte-Aufrufe, unabhängig vom Graph.");
            tips.SetToolTip(export,"Speichert die angezeigten Messwerte, auch einen eingefrorenen letzten Stand. Die Anwendung meldet den Dateipfad.");
            tips.SetToolTip(liveView,"Zur aktuellen Messung zurückkehren. Dafür Live-Messung einschalten; eine gespeicherte Aufnahme startet keine Messung.");
            tips.SetToolTip(clear,"Löscht nur die gesammelten Messwerte. Die Jagd wird nicht angehalten oder neu gestartet.");
            measurement.Checked=profiler.Enabled;
            measurement.CheckedChanged+=delegate {
                if(changing)return;
                profiler.Enabled=measurement.Checked;fixtureMode=false;
                if(measurement.Checked)ResumeLiveView();else {
                    var final=profiler.Snapshot();if(HasData(final))displayed=final;
                    if(displayed!=null)ShowCapturedSnapshot(displayed,"Messung ausgeschaltet – letzter erfasster Stand");else ShowDisabled();
                }
                var changed=MeasurementChanged;if(changed!=null)changed(measurement.Checked);
            };
            showWait.CheckedChanged+=delegate {RebuildLegend();Render(displayed);};
            viewMode.SelectedIndexChanged+=delegate {Render(displayed);};
            export.Click+=delegate {if(!frozenMode&&!fixtureMode&&measurement.Checked)RefreshNow();var snapshot=displayed;var handler=ExportRequested;if(snapshot!=null&&handler!=null)handler(snapshot);};
            liveView.Click+=delegate {ResumeLiveView();};
            clear.Click+=delegate {fixtureMode=false;frozenMode=false;capturedDescription=null;liveView.Visible=false;profiler.Clear();displayed=null;graph.SetSnapshot(null,showWait.Checked);if(measurement.Checked&&Visible&&IsHandleCreated)RefreshNow();else ShowDisabled();SyncTimer();};
            refresh.Tick+=delegate {if(measurement.Checked&&Visible&&!fixtureMode&&!frozenMode)RefreshNow();else refresh.Stop();};
            VisibleChanged+=delegate {SyncTimer();if(measurement.Checked&&Visible&&IsHandleCreated&&!fixtureMode&&!frozenMode)RefreshNow();};
            HandleCreated+=delegate {SyncTimer();};
            RebuildLegend();ShowDisabled();SyncTimer();
        }

        void AddColumn(string name,string title,float weight){var column=new DataGridViewTextBoxColumn {Name=name,HeaderText=title,FillWeight=weight,SortMode=DataGridViewColumnSortMode.NotSortable};if(name!="category")column.DefaultCellStyle.Alignment=DataGridViewContentAlignment.MiddleRight;if(name=="average"||name=="maximum")column.ToolTipText="Dauer abgeschlossener Messabschnitte; Lua-Phasen werden bei Coroutine-Unterbrechungen aufgeteilt.";if(name=="calls")column.ToolTipText="Abgeschlossene Messabschnitte. Bei Lua zählt jede Coroutine-Fortsetzung als eigener Abschnitt, nicht zwingend als neuer Funktionsaufruf.";ranks.Columns.Add(column);}
        void SyncTimer(){if(!IsDisposed&&IsHandleCreated&&Visible&&measurement.Checked&&!fixtureMode&&!frozenMode)refresh.Start();else refresh.Stop();}
        void ShowDisabled(){refresh.Stop();state.Text="Messung aus – keine neuen Messwerte";state.ForeColor=SystemColors.ControlText;bottleneck.Text="Live-Messung bei Bedarf einschalten; die Jagd läuft unabhängig weiter.";currentAction.Text="Keine aktuelle Aktion gemessen.";export.Enabled=displayed!=null;ranks.Rows.Clear();graph.SetSnapshot(displayed,showWait.Checked);}
        public void ShowCapturedSnapshot(ProfilerSnapshot snapshot,string description){
            if(snapshot==null)return;fixtureMode=false;frozenMode=true;capturedDescription=String.IsNullOrWhiteSpace(description)?"Letzter erfasster Stand":description;displayed=snapshot;refresh.Stop();liveView.Visible=true;Render(snapshot);
        }
        public void ResumeLiveView(){if(!measurement.Checked&&displayed!=null){ShowCapturedSnapshot(displayed,"Messung aus – letzter erfasster Stand");return;}fixtureMode=false;frozenMode=false;capturedDescription=null;liveView.Visible=false;SyncTimer();if(measurement.Checked&&Visible&&IsHandleCreated)RefreshNow();else ShowDisabled();}
        public void RefreshNow(){
            if(IsDisposed||!measurement.Checked||!Visible||!IsHandleCreated||fixtureMode||frozenMode)return;
            var snapshot=profiler.Snapshot();displayed=snapshot;Render(snapshot);
        }
        static double Finite(double value){return Double.IsNaN(value)||Double.IsInfinity(value)||value<0?0:Math.Min(1e12,value);}
        static string Number(double value){return Finite(value).ToString("0.0",CultureInfo.CurrentCulture);}
        static string CategoryName(string category){switch(category){case "Lua":return "Lua-Planung";case "Read":return "Daten lesen";case "Movement":return "Bewegung";case "Targeting":return "Zielwahl";case "Loot":return "Loot";case "Healing":return "Heilung";case "Wait":return "Wartezeit";case "Diagnostics":return "Diagnose";case "Other":return "Sonstiges";default:return category??"Unbekannt";}}
        static int CategoryIndex(string category){return Array.IndexOf(CategoryOrder,category);}
        static bool HasData(ProfilerSnapshot snapshot){
            if(snapshot==null)return false;foreach(var row in snapshot.Categories??new ProfilerCategorySnapshot[0])if(row!=null&&(row.TotalMs>0||row.Count>0||row.ActiveCount>0))return true;foreach(var point in snapshot.History??new ProfilerHistoryPoint[0])if(point!=null)foreach(double value in point.Milliseconds??new double[0])if(value>0)return true;return false;
        }
        sealed class RankEntry {
            internal string Category,Name;
            internal long Count;internal int ActiveCount;
            internal double TotalMs,AverageMs,MaxMs;
        }
        List<RankEntry> Ranking(ProfilerSnapshot snapshot){
            var result=new List<RankEntry>();
            if(viewMode.SelectedIndex==0){
                foreach(var row in snapshot.Categories??new ProfilerCategorySnapshot[0])if(row!=null&&(row.Count>0||row.ActiveCount>0||row.TotalMs>0)&&(showWait.Checked||row.Category!="Wait"))result.Add(new RankEntry {Category=row.Category,Name=CategoryName(row.Category),Count=row.Count,ActiveCount=row.ActiveCount,TotalMs=row.TotalMs,AverageMs=row.AverageMs,MaxMs=row.MaxMs});
            }else{
                foreach(var row in snapshot.Details??new ProfilerDetailSnapshot[0])if(row!=null&&(row.Count>0||row.ActiveCount>0||row.TotalMs>0)&&(viewMode.SelectedIndex!=2||row.Category=="Wait"))result.Add(new RankEntry {Category=row.Category,Name=String.IsNullOrWhiteSpace(row.Detail)?CategoryName(row.Category):row.Detail,Count=row.Count,ActiveCount=row.ActiveCount,TotalMs=row.TotalMs,AverageMs=row.AverageMs,MaxMs=row.MaxMs});
            }
            result.Sort(delegate(RankEntry left,RankEntry right){int comparison=Finite(right.TotalMs).CompareTo(Finite(left.TotalMs));return comparison!=0?comparison:String.CompareOrdinal(left.Name,right.Name);});return result;
        }
        void Render(ProfilerSnapshot snapshot){
            graph.SetSnapshot(snapshot,showWait.Checked);export.Enabled=snapshot!=null&&HasData(snapshot);liveView.Visible=frozenMode;liveView.Enabled=measurement.Checked;
            if(snapshot==null){if(!measurement.Checked)ShowDisabled();else{state.Text="Warte auf Messwerte";bottleneck.Text="Noch keine abgeschlossenen Abschnitte gemessen.";currentAction.Text="Aktuell: noch keine instrumentierte Aktion";ranks.Rows.Clear();}return;}
            if(!measurement.Checked&&!fixtureMode&&!frozenMode){ShowDisabled();return;}
            double seconds=Math.Max(1,Finite(snapshot.WindowMs))/1000;double waiting=0,working=0;long calls=0,active=0;
            ProfilerCategorySnapshot largestWork=null;
            foreach(var row in snapshot.Categories??new ProfilerCategorySnapshot[0]){
                if(row==null)continue;calls+=Math.Max(0,row.Count);active+=Math.Max(0,row.ActiveCount);
                if(row.Category=="Wait")waiting+=Finite(row.TotalMs);else{working+=Finite(row.TotalMs);if(row.TotalMs>0&&(largestWork==null||Finite(row.TotalMs)>Finite(largestWork.TotalMs)))largestWork=row;}
            }
            var rows=Ranking(snapshot);ranks.Columns[0].HeaderText=viewMode.SelectedIndex==0?"Bereich / Aktion":viewMode.SelectedIndex==2?"Warte-Grund / Aufrufer":"Funktion / Aufrufer";
            ranks.SuspendLayout();try {
                // Keep rows and hover tooltips alive while values refresh.
                while(ranks.Rows.Count<rows.Count)ranks.Rows.Add();
                while(ranks.Rows.Count>rows.Count)ranks.Rows.RemoveAt(ranks.Rows.Count-1);
                for(int index=0;index<rows.Count;index++){
                    var row=rows[index];var gridRow=ranks.Rows[index];string count=Math.Max(0,row.Count).ToString("N0",CultureInfo.CurrentCulture)+(row.ActiveCount>0?" (+"+row.ActiveCount+" aktiv)":"");
                    object[] values={row.Name,Number(row.TotalMs/seconds),row.Count>0?Number(row.AverageMs):"–",row.Count>0?Number(row.MaxMs):"–",count};
                    for(int column=0;column<values.Length;column++)if(!Object.Equals(gridRow.Cells[column].Value,values[column]))gridRow.Cells[column].Value=values[column];
                    gridRow.Cells[0].ToolTipText=CategoryName(row.Category)+" > "+row.Name;int category=CategoryIndex(row.Category);gridRow.Cells[0].Style.ForeColor=category>=0?SeriesColors[category]:SystemColors.ControlText;
                }
            }finally{ranks.ResumeLayout();}
            string livePrefix=fixtureMode?"Beispieldaten":frozenMode?"Nicht live: "+capturedDescription:"Live";
            state.Text=livePrefix+" · Arbeit "+Number(working/seconds)+" ms/s · Warten "+Number(waiting/seconds)+" ms/s · "+seconds.ToString("0.#",CultureInfo.CurrentCulture)+" s";
            state.ForeColor=fixtureMode||frozenMode?Color.FromArgb(125,85,25):Color.FromArgb(38,92,145);tips.SetToolTip(state,state.Text);
            string activeDescription=String.IsNullOrWhiteSpace(snapshot.CurrentCategory)?"kein instrumentierter Abschnitt offen":CategoryName(snapshot.CurrentCategory)+(String.IsNullOrWhiteSpace(snapshot.CurrentDetail)?"":" > "+snapshot.CurrentDetail);
            currentAction.Text=(frozenMode?"Zum Aufnahmezeitpunkt: ":"Aktuell: ")+activeDescription;tips.SetToolTip(currentAction,currentAction.Text);
            if(viewMode.SelectedIndex!=0){
                var largest=rows.Count==0?null:rows[0];
                bottleneck.Text=largest==null?(viewMode.SelectedIndex==2?"Keine benannten Warte-Aufrufe in diesem Ausschnitt.":"Keine benannten Details in dieser Aufnahme; Bereiche zeigt die vorhandenen Summen."):(viewMode.SelectedIndex==2?"Größter Warte-Grund: ":"Größter Abschnitt: ")+largest.Name+" · "+Number(largest.TotalMs/seconds)+" ms/s"+(largest.ActiveCount>0?" · "+largest.ActiveCount+" aktiv":"");
            }else bottleneck.Text=largestWork==null?"Noch keine Arbeitsabschnitte; Warte-Gründe stehen unter Details.":"Größter Arbeitsbereich: "+CategoryName(largestWork.Category)+" · "+Number(largestWork.TotalMs/seconds)+" ms/s"+(largestWork.Count>0?" · Ø "+Number(largestWork.AverageMs)+" ms · Max. "+Number(largestWork.MaxMs)+" ms":" · Abschlusszeit offen")+(largestWork.ActiveCount>0?" · "+largestWork.ActiveCount+" aktiv":"");
            tips.SetToolTip(bottleneck,bottleneck.Text);
            if(calls==0&&active==0&&working==0&&waiting==0&&!frozenMode){state.Text=fixtureMode?"Beispieldaten ohne aktuelle Werte":"Warte auf Messwerte";}
        }
        void RebuildLegend(){
            legend.SuspendLayout();try{while(legend.Controls.Count>0){var child=legend.Controls[0];legend.Controls.RemoveAt(0);child.Dispose();}for(int i=0;i<CategoryOrder.Length;i++){if(i==6&&!showWait.Checked)continue;legend.Controls.Add(new Label {Text="■ "+CategoryName(CategoryOrder[i]),AutoSize=true,ForeColor=SeriesColors[i],Margin=new Padding(0,3,12,0)});}}finally{legend.ResumeLayout();}
        }
        internal void SetSnapshotForSmoke(ProfilerSnapshot snapshot){fixtureMode=true;frozenMode=false;capturedDescription=null;refresh.Stop();changing=true;try{measurement.Checked=true;}finally{changing=false;}displayed=snapshot;Render(snapshot);}

#if TESTS
public static void Test(){
            var collector=new RuntimeProfiler();
            using(var form=new Form())using(var panel=new RuntimeProfilerPanel(collector)){
                form.ClientSize=new Size(760,460);form.Controls.Add(panel);form.Show();Application.DoEvents();
                if(panel.MeasurementEnabled||collector.Enabled||panel.refresh.Enabled)throw new Exception("Timing measurement must default to off without a UI polling timer.");
                int changes=0;panel.MeasurementChanged+=delegate(bool enabled){changes++;};panel.MeasurementEnabled=true;Application.DoEvents();
                if(!collector.Enabled||!panel.refresh.Enabled||changes!=1)throw new Exception("Timing measurement must enable its shared collector while visible.");
                panel.Visible=false;Application.DoEvents();if(panel.refresh.Enabled||!collector.Enabled)throw new Exception("Hidden timing UI must stop polling while its collector can keep measuring.");
                panel.Visible=true;panel.SetSnapshotForSmoke(Fixture());if(panel.ranks.Rows.Count!=10||!panel.bottleneck.Text.Contains("combatWait")||!panel.currentAction.Text.Contains("combatWait"))throw new Exception("Named details and the current wait caller must explain the dominant wait even with waiting hidden in the graph.");
                panel.showWait.Checked=true;if(panel.ranks.Rows.Count!=10)throw new Exception("The graph wait toggle must not hide named wait details.");
                panel.showWait.Checked=false;panel.viewMode.SelectedIndex=2;if(panel.ranks.Rows.Count!=2||!panel.bottleneck.Text.Contains("combatWait"))throw new Exception("Named wait reasons must remain independently selectable.");
                panel.viewMode.SelectedIndex=0;if(panel.ranks.Rows.Count!=8||!panel.bottleneck.Text.Contains("Daten lesen"))throw new Exception("Work category ranking must omit waiting when its graph series is hidden.");
                panel.showWait.Checked=true;if(panel.ranks.Rows.Count!=9)throw new Exception("Optional waiting must have a distinct category row.");
                var active=Fixture();active.Categories[1].Count=0;active.Categories[1].ActiveCount=1;active.Categories[1].TotalMs=2000;panel.SetSnapshotForSmoke(active);
                if(!panel.bottleneck.Text.Contains("Daten lesen")||!panel.bottleneck.Text.Contains("aktiv")||panel.ranks.Rows[0].Cells[2].Value.ToString()!="–")throw new Exception("An ongoing read must appear immediately without inventing a completed duration.");
                ProfilerSnapshot exported=null;panel.ExportRequested+=delegate(ProfilerSnapshot snapshot){exported=snapshot;};panel.export.PerformClick();if(!Object.ReferenceEquals(exported,active))throw new Exception("Export must use the displayed detached snapshot without game input.");
                panel.ShowCapturedSnapshot(active,"Test-Aufnahme");if(panel.refresh.Enabled||!panel.state.Text.Contains("Nicht live")||!panel.state.Text.Contains("Test-Aufnahme")||!panel.currentAction.Text.StartsWith("Zum Aufnahmezeitpunkt",StringComparison.Ordinal))throw new Exception("Captured data must be labeled as frozen rather than current live activity.");
                panel.ResumeLiveView();if(!panel.refresh.Enabled||!collector.Enabled)throw new Exception("Returning to live view must resume visible polling without restarting the hunt.");
                panel.SetSnapshotForSmoke(active);panel.MeasurementEnabled=false;if(collector.Enabled||panel.refresh.Enabled||panel.ranks.Rows.Count==0||!panel.state.Text.Contains("Nicht live"))throw new Exception("Disabling timing must freeze its last values, stop collection and stop polling.");
                panel.ShowCapturedSnapshot(Fixture(),"Gespeicherte Sitzung");if(panel.MeasurementEnabled||collector.Enabled)throw new Exception("Loading a captured session must not enable measurement.");
                panel.ResumeLiveView();if(panel.ranks.Rows.Count==0||collector.Enabled||!panel.state.Text.Contains("Nicht live"))throw new Exception("An off-state live-view request must keep the useful frozen ranking without enabling collection.");
                var older=Fixture();older.Details=null;older.CurrentCategory="";older.CurrentDetail="";panel.viewMode.SelectedIndex=1;panel.ShowCapturedSnapshot(older,"Ältere Aufnahme");if(!panel.bottleneck.Text.Contains("Keine benannten Details"))throw new Exception("Older category-only captures must not invent wait callers.");
                form.Close();
            }
            Console.WriteLine("PASS: timing UI ranks named wait callers, exports detached data, labels frozen captures, defaults off and stops hidden polling; no game input");
        }
#endif

        internal static ProfilerSnapshot Fixture(){
            var history=new List<ProfilerHistoryPoint>();double[] totals=new double[9],maximums=new double[9];
            for(int i=0;i<120;i++){
                var values=new[]{22+4*Math.Sin(i/6.0),38+8*Math.Sin(i/8.0),i%15<6?18d:4d,6d,i%25<4?30d:1d,i%10==0?8d:1d,95d,2d,4d};
                history.Add(new ProfilerHistoryPoint {AtMs=i*250,Milliseconds=values});
                if(i>=100)for(int category=0;category<9;category++){totals[category]+=values[category];maximums[category]=Math.Max(maximums[category],values[category]);}
            }
            var rows=new ProfilerCategorySnapshot[9];for(int i=0;i<rows.Length;i++)rows[i]=new ProfilerCategorySnapshot {Category=CategoryOrder[i],Count=20,TotalMs=totals[i],AverageMs=totals[i]/20,MaxMs=maximums[i]};
            string[] names={"Hunt.next / route and loot decision","World.state / map and creatures","World.step / key dispatch","World.selectTarget / fresh target check","World.loot / corpse window acknowledgement","World.vitals / due healing","combatWait / target still alive","World.debug / detached map frame","World.action / other guarded input"};
            var details=new List<ProfilerDetailSnapshot>();
            for(int i=0;i<rows.Length;i++){var row=rows[i];double total=i==6?row.TotalMs*0.8:row.TotalMs;details.Add(new ProfilerDetailSnapshot {Category=row.Category,Detail=names[i],Count=row.Count,TotalMs=total,AverageMs=total/row.Count,MaxMs=row.MaxMs});}
            details.Add(new ProfilerDetailSnapshot {Category="Wait",Detail="World.step / waiting for position confirmation",Count=8,TotalMs=rows[6].TotalMs*0.2,AverageMs=rows[6].TotalMs*0.2/8,MaxMs=95});
            return new ProfilerSnapshot {Enabled=true,CapturedAtMs=30000,WindowMs=5000,Categories=rows,History=history.ToArray(),Details=details.ToArray(),CurrentCategory="Wait",CurrentDetail="combatWait / target still alive"};
        }
        public static void Smoke(string root){
            Application.EnableVisualStyles();using(var form=new Form())using(var panel=new RuntimeProfilerPanel(new RuntimeProfiler())){
                form.Text="Leistung – Beispiel, keine Spielmessung";form.ClientSize=new Size(800,500);form.Controls.Add(panel);form.Show();Application.DoEvents();panel.SetSnapshotForSmoke(Fixture());SaveSmoke(form,root,"runtime-profiler-ui-smoke.png");
                panel.showWait.Checked=true;SaveSmoke(form,root,"runtime-profiler-wait-ui-smoke.png");
                panel.viewMode.SelectedIndex=2;SaveSmoke(form,root,"runtime-profiler-wait-reasons-ui-smoke.png");
                panel.ShowCapturedSnapshot(Fixture(),"Letzte gespeicherte Sitzung");SaveSmoke(form,root,"runtime-profiler-captured-ui-smoke.png");form.Close();
            }Console.WriteLine("PASS: runtime timing details/wait/captured fixture UI smoke; no game inputs");
        }
        static void SaveSmoke(Form form,string root,string name){Application.DoEvents();using(var bitmap=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size));bitmap.Save(Path.Combine(root,name));}}
        protected override void Dispose(bool disposing){if(disposing){refresh.Stop();refresh.Dispose();tips.Dispose();}base.Dispose(disposing);}

        sealed class RankGrid : DataGridView {public RankGrid(){DoubleBuffered=true;}}
        sealed class TimingSurface : Control {
            ProfilerSnapshot snapshot;bool waiting;
            public TimingSurface(){DoubleBuffered=true;ResizeRedraw=true;BackColor=Color.FromArgb(24,29,38);ForeColor=Color.FromArgb(222,230,240);}
            public void SetSnapshot(ProfilerSnapshot value,bool showWait){snapshot=value;waiting=showWait;Invalidate();}
            static double Clean(double value){return Finite(value);}
            protected override void OnPaint(PaintEventArgs e){
                base.OnPaint(e);var graphics=e.Graphics;var plot=new Rectangle(57,25,Math.Max(1,ClientSize.Width-71),Math.Max(1,ClientSize.Height-52));
                TextRenderer.DrawText(graphics,"Gemessene Laufzeit (ms/s)",Font,new Point(8,5),ForeColor);
                var points=new List<ProfilerHistoryPoint>();double maximum=1,now=snapshot==null?0:Clean(snapshot.CapturedAtMs),begin=now-30000;
                if(snapshot!=null)foreach(var point in snapshot.History??new ProfilerHistoryPoint[0]){
                    if(point==null||point.Milliseconds==null||Double.IsNaN(point.AtMs)||Double.IsInfinity(point.AtMs)||point.AtMs<begin-250||point.AtMs>now)continue;
                    double duration=Math.Max(1,Math.Min(250,now-point.AtMs));
                    double sum=0;for(int i=0;i<Math.Min(9,point.Milliseconds.Length);i++)if(i!=6||waiting)sum+=Clean(point.Milliseconds[i])*1000/duration;
                    maximum=Math.Max(maximum,sum);points.Add(point);
                }
                maximum=NiceMaximum(maximum);
                using(var grid=new Pen(Color.FromArgb(51,62,77)))using(var labels=new SolidBrush(ForeColor)){
                    for(int line=0;line<=4;line++){int y=plot.Bottom-line*plot.Height/4;graphics.DrawLine(grid,plot.Left,y,plot.Right,y);string value=(maximum*line/4).ToString("0",CultureInfo.CurrentCulture);var size=graphics.MeasureString(value,Font);graphics.DrawString(value,Font,labels,plot.Left-size.Width-6,y-size.Height/2);}
                    for(int line=0;line<=3;line++){int x=plot.Left+line*plot.Width/3;graphics.DrawLine(grid,x,plot.Top,x,plot.Bottom);string text=line==3?"jetzt":(-30+line*10)+" s";graphics.DrawString(text,Font,labels,x-(line==3?25:8),plot.Bottom+4);}
                }
                var saved=graphics.Save();graphics.SetClip(plot);var brushes=new SolidBrush[9];
                for(int category=0;category<9;category++)brushes[category]=new SolidBrush(Color.FromArgb(205,SeriesColors[category]));
                try{foreach(var point in points){
                    // History values are exclusive elapsed ms per 250 ms bin.
                    double duration=Math.Max(1,Math.Min(250,now-point.AtMs));
                    float left=(float)(plot.Left+(point.AtMs-begin)/30000*plot.Width),right=(float)(plot.Left+(point.AtMs+duration-begin)/30000*plot.Width),bottom=plot.Bottom;
                    for(int category=0;category<Math.Min(9,point.Milliseconds.Length);category++){
                        if(category==6&&!waiting)continue;float height=(float)(Clean(point.Milliseconds[category])*1000/duration/maximum*plot.Height);
                        if(height>0)graphics.FillRectangle(brushes[category],left,bottom-height,Math.Max(1,right-left+0.2f),height);
                        bottom-=height;
                    }
                }}finally{foreach(var brush in brushes)brush.Dispose();graphics.Restore(saved);}
                if(points.Count==0){string text=snapshot==null?"Messung aus / noch keine Messwerte":"Warte auf abgeschlossene Abschnitte";TextRenderer.DrawText(graphics,text,Font,plot,ForeColor,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);}
            }
            static double NiceMaximum(double value){value=Math.Max(10,value);double magnitude=Math.Pow(10,Math.Floor(Math.Log10(value)));return Math.Ceiling(value/magnitude)*magnitude;}
        }
    }
}
