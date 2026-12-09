using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace LuaActions {
    internal sealed class HuntInsightsPanel : UserControl {
        readonly RouteInsights report;
        readonly CheckBox automatic=new CheckBox {Text="Automatic input timing (experimental)",AutoSize=true};
        readonly CheckBox analyze=new CheckBox {Text="Analyze route problem spots",AutoSize=true};
        readonly Label summary=new Label {Dock=DockStyle.Fill,AutoEllipsis=true};
        readonly ComboBox floor=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,Width=70};
        readonly DataGridView problems=Grid(),timings=Grid(),waypointTimes=Grid();
        readonly Button reset=new Button {Text="Reset report",AutoSize=true};
        readonly TextBox reason=new TextBox {Dock=DockStyle.Bottom,Height=48,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical};
        readonly RouteSurface map=new RouteSurface();
        string routeKey,problemKey;
        public bool AutomaticTiming {get{return automatic.Checked;}set{automatic.Checked=value;}}
        public bool AnalyzeRoute {get{return analyze.Checked;}set{analyze.Checked=value;}}
        public Action<int> ShowWaypoint;
        static DataGridView Grid(){return new DataGridView {Dock=DockStyle.Fill,ReadOnly=true,AutoGenerateColumns=true,AllowUserToAddRows=false,AllowUserToDeleteRows=false,RowHeadersVisible=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,SelectionMode=DataGridViewSelectionMode.FullRowSelect,MultiSelect=false,BackgroundColor=Color.White};}
        public HuntInsightsPanel(RouteInsights report){
            this.report=report;Dock=DockStyle.Fill;Font=new Font("Segoe UI",9);
            var layout=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=1,RowCount=7,Padding=new Padding(8)};
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,42));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,100));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,32));layout.RowStyles.Add(new RowStyle(SizeType.Percent,48));layout.RowStyles.Add(new RowStyle(SizeType.Percent,52));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,36));Controls.Add(layout);
            var options=new FlowLayoutPanel {Dock=DockStyle.Fill,AutoSize=true,WrapContents=true};options.Controls.Add(automatic);options.Controls.Add(analyze);layout.Controls.Add(options,0,0);
            layout.Controls.Add(summary,0,1);layout.Controls.Add(timings,0,2);
            var mapOptions=new FlowLayoutPanel {Dock=DockStyle.Fill};mapOptions.Controls.Add(new Label {Text="Floor",AutoSize=true,Padding=new Padding(0,5,0,0)});mapOptions.Controls.Add(floor);mapOptions.Controls.Add(new Label {Text="Blue: route. Orange/red: reported problems. Double-click a row to show its waypoint.",AutoSize=true,Padding=new Padding(5,5,0,0)});layout.Controls.Add(mapOptions,0,3);
            layout.Controls.Add(map,0,4);var details=new TabControl {Dock=DockStyle.Fill};var problemPage=new TabPage("Problem spots");problemPage.Controls.Add(problems);var timePage=new TabPage("Time by waypoint");timePage.Controls.Add(waypointTimes);details.TabPages.AddRange(new[]{problemPage,timePage});layout.Controls.Add(details,0,5);
            problems.DefaultCellStyle.WrapMode=DataGridViewTriState.True;problems.AutoSizeRowsMode=DataGridViewAutoSizeRowsMode.AllCells;
            problemPage.Controls.Add(reason);problems.SelectionChanged+=delegate{var row=problems.CurrentRow==null?null:problems.CurrentRow.DataBoundItem as RouteInsightRow;string text=row==null?"":row.LastMessage;if(reason.Text!=text)reason.Text=text;};
            var buttons=new FlowLayoutPanel {Dock=DockStyle.Fill};var go=new Button {Text="Show waypoint",AutoSize=true};var export=new Button {Text="Export report...",AutoSize=true};buttons.Controls.Add(go);buttons.Controls.Add(export);buttons.Controls.Add(reset);layout.Controls.Add(buttons,0,6);
            floor.SelectedIndexChanged+=delegate{if(floor.SelectedItem!=null)map.Floor=(int)floor.SelectedItem;map.Invalidate();};
            go.Click+=delegate{Navigate();};problems.CellDoubleClick+=delegate{Navigate();};
            reset.Click+=delegate{try{report.Reset();RefreshReport(null);}catch(Exception error){MessageBox.Show(this,error.Message,"Route report");}};
            export.Click+=delegate{using(var dialog=new SaveFileDialog {Filter="JSON report|*.json",FileName="route-insights.json"})if(dialog.ShowDialog(FindForm())==DialogResult.OK)try{File.WriteAllText(dialog.FileName,new JavaScriptSerializer().Serialize(report.Snapshot()));}catch(Exception error){MessageBox.Show(this,error.Message,"Report export");}};
            RefreshReport(null);
        }
        void Navigate(){var row=problems.CurrentRow==null?null:problems.CurrentRow.DataBoundItem as RouteInsightRow;if(row!=null&&row.Waypoint>0&&ShowWaypoint!=null)ShowWaypoint(row.Waypoint-1);}
        public void SetBusy(bool busy){automatic.Enabled=analyze.Enabled=reset.Enabled=!busy;}
        public void RefreshReport(ClientResponsePacing pacing){
            var snapshot=report.Snapshot();var response=pacing==null?new ResponseTimingRow[0]:pacing.Snapshot();
            summary.Text=(pacing==null||!pacing.Enabled?(automatic.Checked?"Automatic timing enabled for the next hunt; waiting for response samples.":"Automatic timing off. Enable before starting a hunt."):(pacing.Background?"Background":"Foreground")+" timing: "+pacing.LootSpeed+"; movement poll "+pacing.MovementPollMs+" ms. Learning from confirmed responses (8 samples minimum).")+Environment.NewLine+
                (String.IsNullOrEmpty(snapshot.RouteKey)?"Route analysis starts with the next hunt when enabled.":snapshot.Character+" | "+(snapshot.Background?"Background":"Foreground")+" | "+snapshot.Problems.Length+" problem spots. Saved locally on Stop; route stays unchanged.");
            timings.DataSource=response;
            waypointTimes.DataSource=snapshot.Waypoints;
            if(waypointTimes.Columns.Contains("ActiveMs"))waypointTimes.Columns["ActiveMs"].Visible=false;
            if(routeKey!=snapshot.RouteKey){routeKey=snapshot.RouteKey;floor.Items.Clear();foreach(int z in snapshot.Route.Select(p=>p.Z).Distinct().OrderBy(z=>z))floor.Items.Add(z);if(floor.Items.Count>0)floor.SelectedIndex=0;}
            string key=String.Join("|",snapshot.Problems.Select(p=>p.Position+":"+p.Problem+":"+p.Count));
            if(problemKey!=key){problemKey=key;problems.DataSource=snapshot.Problems;foreach(DataGridViewRow row in problems.Rows){var item=row.DataBoundItem as RouteInsightRow;if(item!=null&&item.Count>=3)row.DefaultCellStyle.BackColor=Color.MistyRose;}foreach(string column in new[]{"LastMessage","X","Y","Z"})if(problems.Columns.Contains(column))problems.Columns[column].Visible=false;if(problems.Columns.Contains("Suggestion"))problems.Columns["Suggestion"].FillWeight=260;}
            map.Snapshot=snapshot;map.Invalidate();
        }
        sealed class RouteSurface : Control {
            public RouteInsightSnapshot Snapshot=new RouteInsightSnapshot();public int Floor;
            public RouteSurface(){Dock=DockStyle.Fill;DoubleBuffered=true;BackColor=Color.FromArgb(245,248,251);}
            protected override void OnPaint(PaintEventArgs e){base.OnPaint(e);var route=Snapshot.Route.Where(p=>p.Z==Floor).ToArray();if(route.Length==0){e.Graphics.DrawString("No route observations yet.",Font,Brushes.DimGray,8,8);return;}
                var rows=Snapshot.Problems.Where(p=>p.Z==Floor).ToArray();int left=Math.Min(route.Min(p=>p.X),rows.Length==0?route.Min(p=>p.X):rows.Min(p=>p.X)),top=Math.Min(route.Min(p=>p.Y),rows.Length==0?route.Min(p=>p.Y):rows.Min(p=>p.Y));
                int right=Math.Max(route.Max(p=>p.X),rows.Length==0?route.Max(p=>p.X):rows.Max(p=>p.X)),bottom=Math.Max(route.Max(p=>p.Y),rows.Length==0?route.Max(p=>p.Y):rows.Max(p=>p.Y));
                float scale=Math.Min(Math.Max(1,Width-50)/(float)Math.Max(1,right-left),Math.Max(1,Height-40)/(float)Math.Max(1,bottom-top));float offsetX=(Width-(right-left)*scale)/2,offsetY=(Height-(bottom-top)*scale)/2;Func<int,int,PointF> point=(x,y)=>new PointF(offsetX+(x-left)*scale,offsetY+(y-top)*scale);
                for(int index=1;index<Snapshot.Route.Length;index++){var a=Snapshot.Route[index-1];var b=Snapshot.Route[index];if(a.Z==Floor&&b.Z==Floor)e.Graphics.DrawLine(Pens.LightSlateGray,point(a.X,a.Y),point(b.X,b.Y));}
                for(int index=0;index<Snapshot.Route.Length;index++){var p=Snapshot.Route[index];if(p.Z!=Floor)continue;var at=point(p.X,p.Y);e.Graphics.FillEllipse(Brushes.SteelBlue,at.X-3,at.Y-3,6,6);e.Graphics.DrawString((index+1).ToString(),Font,Brushes.SteelBlue,at.X+4,at.Y);}
                foreach(var row in rows){var at=point(row.X,row.Y);int radius=Math.Min(10,4+row.Count);e.Graphics.DrawEllipse(row.Count>=3?Pens.Firebrick:Pens.DarkOrange,at.X-radius,at.Y-radius,radius*2,radius*2);e.Graphics.DrawString(row.Count.ToString(),Font,Brushes.Firebrick,at.X+radius,at.Y-radius);}
            }
        }
    }
}
