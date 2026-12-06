using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Web.Script.Serialization;

namespace LuaActions
{
    public sealed class PlannerPreferences
    {
        public int X=33280,Y=32240,Width=65,Height=65,MinFloor=5,MaxFloor=12,OffsetX=30000,OffsetY;
        public string Monsters="Minotaur, Minotaur Guard, Minotaur Mage, Minotaur Archer";
        public List<PlannerVisit> Visits=new List<PlannerVisit>();
        public List<PlannerCrossing> Crossings=new List<PlannerCrossing>();
    }
    public sealed class PlannerVisit { public int X,Y,Z; }
    public sealed class PlannerCrossing { public int X,Y,Z,ToX,ToY,ToZ; }
    public sealed class PlannerCanvas : Control
    {
        public PlannerFloor Floor;
        public Rectangle Area;
        public List<PlannerSpawn> Spawns=new List<PlannerSpawn>();
        public List<RoutePoint> Template=new List<RoutePoint>();
        public List<PlannerVisit> Visits=new List<PlannerVisit>();
        public PlannerResult Plan;
        public int OffsetX,OffsetY;
        public Point? Selected {get;set;}
        public Action<Point> SelectedChanged;
        public Action<Rectangle> AreaChanged;
        double cx=33308,cy=32280,scale=10;
        Point mouseDown; double downX,downY;
        Point? selectionStart;
        bool dragging,moved;
        public PlannerCanvas() { DoubleBuffered=true; ResizeRedraw=true; Dock=DockStyle.Fill; BackColor=Color.FromArgb(18,23,30); }
        public void Fit(Rectangle area) { Area=area; cx=area.Left+area.Width/2.0;cy=area.Top+area.Height/2.0;scale=Math.Max(2,Math.Min(28,Math.Min(Math.Max(200,Width-40)/(double)area.Width,Math.Max(200,Height-40)/(double)area.Height)));Invalidate(); }
        PointF ScreenPoint(double x,double y) { return new PointF((float)((x-cx)*scale+Width/2.0),(float)((y-cy)*scale+Height/2.0)); }
        Point MapPoint(Point p) { return new Point((int)Math.Floor((p.X-Width/2.0)/scale+cx),(int)Math.Floor((p.Y-Height/2.0)/scale+cy)); }
        protected override void OnMouseDown(MouseEventArgs e) {
            base.OnMouseDown(e); Focus(); if(e.Button!=MouseButtons.Left) return;
            dragging=true;moved=false;mouseDown=e.Location;downX=cx;downY=cy;Capture=true;
            selectionStart=(ModifierKeys & Keys.Shift)!=0 ? (Point?)MapPoint(e.Location) : null;
        }
        protected override void OnMouseMove(MouseEventArgs e) {
            base.OnMouseMove(e); if(!dragging) return;
            if(Math.Abs(e.X-mouseDown.X)+Math.Abs(e.Y-mouseDown.Y)>3) moved=true;
            if(selectionStart==null) { cx=downX-(e.X-mouseDown.X)/scale;cy=downY-(e.Y-mouseDown.Y)/scale; }
            Invalidate();
        }
        protected override void OnMouseUp(MouseEventArgs e) {
            base.OnMouseUp(e);if(!dragging || e.Button!=MouseButtons.Left)return;
            dragging=false;Capture=false;
            if(selectionStart.HasValue && moved) { var a=selectionStart.Value;var b=MapPoint(e.Location);if(AreaChanged!=null)AreaChanged(Rectangle.FromLTRB(Math.Min(a.X,b.X),Math.Min(a.Y,b.Y),Math.Max(a.X,b.X)+1,Math.Max(a.Y,b.Y)+1)); }
            else if(!moved) { Selected=MapPoint(e.Location);if(SelectedChanged!=null)SelectedChanged(Selected.Value); }
            selectionStart=null;Invalidate();
        }
        protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e);var before=MapPoint(e.Location);scale=Math.Max(1,Math.Min(36,scale*(e.Delta>0 ? 1.25 : 0.8)));var after=MapPoint(e.Location);cx+=before.X-after.X;cy+=before.Y-after.Y;Invalidate(); }
        protected override void OnPaint(PaintEventArgs e) {
            base.OnPaint(e);var g=e.Graphics;
            if(Floor==null) {g.DrawString("Load maps, then check the area and route.",Font,Brushes.White,15,15);return;}
            var top=ScreenPoint(PlannerFloor.OriginX,PlannerFloor.OriginY);
            g.InterpolationMode=InterpolationMode.NearestNeighbor;g.PixelOffsetMode=PixelOffsetMode.Half;
            lock(Floor.Image)g.DrawImage(Floor.Image,new RectangleF(top.X,top.Y,(float)(Floor.Image.Width*scale),(float)(Floor.Image.Height*scale)));
            g.PixelOffsetMode=PixelOffsetMode.Default;
            var corner=ScreenPoint(Area.X,Area.Y);using(var pen=new Pen(Color.White,2))g.DrawRectangle(pen,corner.X,corner.Y,(float)(Area.Width*scale),(float)(Area.Height*scale));
            using(var pen=new Pen(Color.DeepSkyBlue,2)) {pen.DashStyle=DashStyle.Dash;for(int i=1;i<Template.Count;i++) {var a=Template[i-1];var b=Template[i];if(a.Z==Floor.Z && b.Z==Floor.Z && !a.ToZ.HasValue)g.DrawLine(pen,ScreenPoint(a.X-OffsetX+.5,a.Y-OffsetY+.5),ScreenPoint(b.X-OffsetX+.5,b.Y-OffsetY+.5));}}
            if(Plan!=null)using(var pen=new Pen(Color.LimeGreen,2))foreach(var leg in Plan.Legs)if(leg.Z==Floor.Z && leg.Path.Count>1)g.DrawLines(pen,leg.Path.Select(p=>ScreenPoint(p.X+.5,p.Y+.5)).ToArray());
            var missed=new HashSet<string>(Plan==null ? new string[0] : Plan.Uncovered.Select(p=>PlannerGrid.Key(p.x,p.y,p.z)).ToArray());
            foreach(var p in Spawns)if(p.z==Floor.Z && Area.Contains(p.x,p.y)) {var q=ScreenPoint(p.x+.5,p.y+.5);g.FillEllipse(missed.Contains(PlannerGrid.Key(p.x,p.y,p.z)) ? Brushes.Red : Brushes.Gold,q.X-3,q.Y-3,6,6);}
            foreach(var p in Visits)if(p.Z==Floor.Z) {var q=ScreenPoint(p.X-OffsetX+.5,p.Y-OffsetY+.5);g.FillRectangle(Brushes.Cyan,q.X-2,q.Y-2,4,4);}
            foreach(var p in Template)if(p.Z==Floor.Z && p.ToZ.HasValue) {var q=ScreenPoint(p.X-OffsetX+.5,p.Y-OffsetY+.5);g.FillPolygon(Brushes.Orange,new[]{new PointF(q.X,q.Y-6),new PointF(q.X-5,q.Y+5),new PointF(q.X+5,q.Y+5)});g.DrawString(p.Direction+" >"+p.ToZ,Font,Brushes.White,q.X+5,q.Y);}
            if(Selected.HasValue) {var q=ScreenPoint(Selected.Value.X+.5,Selected.Value.Y+.5);g.DrawEllipse(Pens.White,q.X-7,q.Y-7,14,14);}
        }
    }
    public sealed class RoutePlannerForm : Form
    {
        readonly string root;
        readonly Func<string> source;
        readonly Action<string> apply,log;
        readonly Func<PlayerSnapshot> player;
        readonly Func<int> clientPid;
        readonly PlannerCanvas canvas=new PlannerCanvas();
        readonly FlowLayoutPanel options=new FlowLayoutPanel { Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true,Padding=new Padding(8) };
        readonly TextBox monsters=new TextBox { Width=280,Height=42,Multiline=true,ScrollBars=ScrollBars.Vertical };
        readonly NumericUpDown x=Number(31572,34143,33280),y=Number(30860,33233,32240),width=Number(2,128,65),height=Number(2,128,65);
        readonly NumericUpDown minZ=Number(0,15,5),maxZ=Number(0,15,12),floor=Number(0,15,7);
        readonly NumericUpDown offsetX=Number(-65534,65534,30000),offsetY=Number(-65534,65534,0);
        readonly CheckBox template=new CheckBox { Text="Treppenfolge aus aktueller Route",AutoSize=true,Checked=true };
        readonly CheckBox cover=new CheckBox { Text="Zusaetzlich Flaeche abdecken",AutoSize=true };
        readonly CheckBox aligned=new CheckBox { Text="Kartenversatz am Client geprueft",AutoSize=true };
        readonly CheckBox review=new CheckBox { Text="Vorschlag auf allen Etagen geprueft",AutoSize=true };
        readonly CheckBox refresh=new CheckBox { Text="Website-Daten neu laden",AutoSize=true };
        readonly CheckBox record=new CheckBox { Text="Manuellen Probelauf beobachten",AutoSize=true };
        readonly Label position=new Label { Width=282,Height=44,Text="Kartenklick markiert Start-/Abgleichpunkt." };
        readonly Label state=new Label { Dock=DockStyle.Fill,Text="Experimentell: Kartenfarben sind keine Kollisionsdaten." };
        readonly TextBox report=new TextBox { Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical };
        readonly Button generate=new Button { Text="2. Route vorschlagen",AutoSize=true };
        readonly Button accept=new Button { Text="3. In Routen-Editor uebernehmen",AutoSize=true };
        readonly Button undo=new Button { Text="Letzte Uebernahme rueckgaengig",AutoSize=true };
        readonly Button cancelWork=new Button { Text="Laden/Planen abbrechen",AutoSize=true,Enabled=false };
        readonly System.Windows.Forms.Timer observer=new System.Windows.Forms.Timer { Interval=300 };
        readonly Dictionary<int,PlannerFloor> maps=new Dictionary<int,PlannerFloor>();
        List<PlannerSpawn> spawns=new List<PlannerSpawn>();
        PlannerPreferences preferences=new PlannerPreferences();
        PlannerResult plan;
        CancellationTokenSource work;
        string plannedFrom,loadedMonsters,undoSource,appliedSource;
        bool loading,changing,observing;
        PlayerSnapshot previousPlayer;
        int previousPid;
        DateTime previousAt;
        readonly HashSet<string> visited=new HashSet<string>();
        public RoutePlannerForm(string root,Func<string> source,Action<string> apply,Func<PlayerSnapshot> player,Func<int> clientPid,Action<string> log)
        {
            this.root=root;this.source=source;this.apply=apply;this.player=player;this.clientPid=clientPid;this.log=log;
            Text="Experimenteller Routenplaner - 0.23.0";Font=new Font("Segoe UI",9);ClientSize=new Size(1160,820);MinimumSize=new Size(1040,760);StartPosition=FormStartPosition.CenterParent;
            var layout=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=2,RowCount=4,Padding=new Padding(8) };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,315));layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute,32));layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,112));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,70));Controls.Add(layout);
            layout.Controls.Add(state,0,0);layout.SetColumnSpan(state,2);
            layout.Controls.Add(options,0,1);layout.Controls.Add(canvas,1,1);
            layout.Controls.Add(report,0,2);layout.SetColumnSpan(report,2);
            var footer=new FlowLayoutPanel { Dock=DockStyle.Fill };footer.Controls.Add(generate);footer.Controls.Add(accept);footer.Controls.Add(undo);footer.Controls.Add(cancelWork);footer.Controls.Add(review);layout.Controls.Add(footer,0,3);layout.SetColumnSpan(footer,2);
            Heading("1. Gebiet und Karten");
            AddButton("Minotaur-Turm voreinstellen",Preset);options.Controls.Add(template);AddButton("Bereich + Etagen aus Route",FitRoute);
            Row("Website X / Y",x,y);Row("Breite / Hoehe",width,height);Row("Etagen von / bis",minZ,maxZ);
            options.Controls.Add(new Label { Text="Monster (mit Komma):",AutoSize=true });options.Controls.Add(monsters);options.Controls.Add(refresh);AddButton("Karten + Spawns laden",async delegate { await LoadMaps(); });
            Row("Kartenetage",floor);AddButton("Bereich einpassen",delegate {canvas.Fit(Area());});
            Heading("Koordinaten und Planung");Row("Versatz X / Y",offsetX,offsetY);options.Controls.Add(aligned);options.Controls.Add(position);
            AddButton("Markierung = aktuelle Client-Position",AlignPlayer);options.Controls.Add(cover);options.Controls.Add(record);
            AddButton("Probelaufdaten loeschen",delegate{record.Checked=false;preferences.Visits.Clear();preferences.Crossings.Clear();visited.Clear();InvalidatePlan();SavePreferences();state.Text="Probelaufdaten entfernt. Vorhandene Route unveraendert.";});
            options.Controls.Add(new Label { Text="Ohne vorhandene Route: Kartenklick setzt den Start auf einer einzelnen Etage.\n\nZiehen: Karte verschieben\nMausrad: Zoom\nShift + Ziehen: Bereich setzen\n\nGruen: vorgeschlagener Weg\nOrange: vorhandene Treppe\nGelb: Spawn / Karten-Treppenfarbe\nRot: Spawn ohne geplanten Zugang\nCyan: manuell besuchte Position\nBlau gestrichelt: bisherige Route",Width=280,Height=196 });
            foreach(var control in new[]{x,y,width,height,minZ,maxZ,offsetX,offsetY})control.ValueChanged+=delegate { if(!changing) {if(control==offsetX || control==offsetY)aligned.Checked=false; InvalidatePlan();} };
            floor.ValueChanged+=delegate {DisplayFloor();};monsters.TextChanged+=delegate {if(!changing)InvalidatePlan();};template.CheckedChanged+=delegate {InvalidatePlan();};cover.CheckedChanged+=delegate {InvalidatePlan();};aligned.CheckedChanged+=delegate {UpdateActions();};review.CheckedChanged+=delegate {UpdateActions();};
            canvas.SelectedChanged=delegate(Point p) {position.Text="Website "+p.X+":"+p.Y+":"+(int)floor.Value+"\nClient "+(p.X+(int)offsetX.Value)+":"+(p.Y+(int)offsetY.Value)+":"+(int)floor.Value;if(!template.Checked)InvalidatePlan();};
            canvas.AreaChanged=delegate(Rectangle a) {Try(delegate {ExperimentalRoutePlanner.ValidateArea(a);changing=true;try{x.Value=a.X;y.Value=a.Y;width.Value=a.Width;height.Value=a.Height;}finally{changing=false;}InvalidatePlan();});};
            generate.Click+=async delegate {await Generate();};accept.Click+=delegate {Try(ApplyPlan);};undo.Click+=delegate {Try(Undo);};cancelWork.Click+=delegate {if(work!=null)work.Cancel();};
            record.CheckedChanged+=delegate { previousPlayer=null;InvalidatePlan();if(record.Checked)observer.Start();else{observer.Stop();SavePreferences();} };observer.Tick+=async delegate {await Observe();};
            FormClosing+=delegate {if(work!=null)work.Cancel();observer.Stop();SavePreferences();};
            LoadPreferences();DisplayFloor();UpdateActions();UiEnglish.Attach(this);
        }
        static NumericUpDown Number(int low,int high,int value) {return new NumericUpDown {Minimum=low,Maximum=high,Value=value,Width=83};}
        void Heading(string title) {options.Controls.Add(new Label {Text=title,AutoSize=true,Font=new Font(Font,FontStyle.Bold),Margin=new Padding(0,10,0,5)});}
        void Row(string title,params Control[] controls) {var row=new FlowLayoutPanel {Width=282,Height=29};row.Controls.Add(new Label {Text=title,Width=90,Padding=new Padding(0,5,0,0)});foreach(var c in controls)row.Controls.Add(c);options.Controls.Add(row);}
        void AddButton(string title,Action action) {var b=new Button {Text=title,AutoSize=true,MaximumSize=new Size(282,40)};b.Click+=delegate {Try(action);};options.Controls.Add(b);}
        void Try(Action action) {try{action();}catch(Exception e){state.Text=e.Message;log("Routenplaner: "+e.Message);}}
        Rectangle Area() {return new Rectangle((int)x.Value,(int)y.Value,(int)width.Value,(int)height.Value);}
        void InvalidatePlan() {if(changing)return;plan=null;canvas.Plan=null;review.Checked=false;canvas.Area=Area();canvas.OffsetX=(int)offsetX.Value;canvas.OffsetY=(int)offsetY.Value;canvas.Invalidate();UpdateActions();}
        void UpdateActions() {generate.Enabled=!loading;accept.Enabled=!loading && aligned.Checked && review.Checked && plan!=null && plan.Applicable;undo.Enabled=!loading && undoSource!=null;options.Enabled=!loading;cancelWork.Enabled=loading;canvas.Enabled=!loading;}
        void DisplayFloor() {PlannerFloor map;canvas.Floor=maps.TryGetValue((int)floor.Value,out map) ? map : null;canvas.Spawns=spawns;canvas.Visits=preferences.Visits;canvas.OffsetX=(int)offsetX.Value;canvas.OffsetY=(int)offsetY.Value;try{canvas.Template=RouteDocument.Read(source()).Points;}catch{canvas.Template=new List<RoutePoint>();}canvas.Invalidate();}
        void Preset() {changing=true;try{x.Value=33280;y.Value=32240;width.Value=65;height.Value=65;minZ.Value=5;maxZ.Value=12;offsetX.Value=30000;offsetY.Value=0;floor.Value=7;monsters.Text="Minotaur, Minotaur Guard, Minotaur Mage, Minotaur Archer";}finally{changing=false;}aligned.Checked=false;InvalidatePlan();canvas.Fit(Area());state.Text="Minotaur-Turm: Versatz +30000 ist ein Vorschlag. Mit einem bekannten Tile abgleichen.";}
        void FitRoute() {
            var points=RouteDocument.Read(source()).Points;if(points.Count==0)throw new InvalidOperationException("Die aktuelle Route ist leer.");
            int left=points.Min(p=>p.X)-(int)offsetX.Value-4,top=points.Min(p=>p.Y)-(int)offsetY.Value-4;
            var area=new Rectangle(left,top,points.Max(p=>p.X)-(int)offsetX.Value-left+5,points.Max(p=>p.Y)-(int)offsetY.Value-top+5);ExperimentalRoutePlanner.ValidateArea(area);
            changing=true;try{x.Value=area.X;y.Value=area.Y;width.Value=area.Width;height.Value=area.Height;minZ.Value=points.Min(p=>Math.Min(p.Z,p.ToZ ?? p.Z));maxZ.Value=points.Max(p=>Math.Max(p.Z,p.ToZ ?? p.Z));floor.Value=points[0].Z;}finally{changing=false;}
            InvalidatePlan();canvas.Fit(area);DisplayFloor();state.Text="Bereich aus aktueller Route. Rand bei Bedarf erweitern; Auswahl maximal 128 x 128.";
        }
        void AlignPlayer() {
            if(!canvas.Selected.HasValue)throw new InvalidOperationException("Zuerst das Tile deines Charakters auf der Website-Karte anklicken.");
            var p=player();if(p.Walking || p.Z!=(int)floor.Value)throw new InvalidOperationException("Stillstehen und dieselbe Etage auf der Karte waehlen.");
            int dx=p.X-canvas.Selected.Value.X,dy=p.Y-canvas.Selected.Value.Y;
            if(Math.Abs(dx)>65534 || Math.Abs(dy)>65534)throw new InvalidOperationException("Versatz ungueltig.");
            offsetX.Value=dx;offsetY.Value=dy;aligned.Checked=true;DisplayFloor();state.Text="Abgleich: "+p.Name+"; Website + ("+dx+","+dy+") = Client. Zuordnung gilt fuer diesen Planer.";SavePreferences();
        }
        async Task LoadMaps() {
            if(loading)return;var downloaded=new Dictionary<int,PlannerFloor>();
            try {
                ExperimentalRoutePlanner.ValidateArea(Area());PlannerSource.Slugs(monsters.Text);
                int lo=(int)minZ.Value,hi=(int)maxZ.Value;if(lo>hi)throw new InvalidOperationException("Erste Etage muss kleiner oder gleich letzter Etage sein.");
                string names=monsters.Text;bool reload=refresh.Checked;loading=true;InvalidatePlan();work=new CancellationTokenSource();UpdateActions();state.Text="Lade Karten und Spawnkoordinaten im Hintergrund ...";
                var token=work.Token;
                var downloadedSpawns=await Task.Run(delegate {
                    var s=PlannerSource.Spawns(root,names,reload,token);
                    for(int z=lo;z<=hi;z++){token.ThrowIfCancellationRequested();downloaded[z]=PlannerSource.Floor(root,z,reload,token);}return s;
                },token);
                if(IsDisposed || token.IsCancellationRequested)return;
                foreach(var m in maps.Values)m.Dispose();maps.Clear();foreach(var pair in downloaded)maps[pair.Key]=pair.Value;downloaded.Clear();spawns=downloadedSpawns;loadedMonsters=names;
                if(floor.Value<lo || floor.Value>hi)floor.Value=lo;DisplayFloor();canvas.Fit(Area());
                string cache=Path.Combine(root,"route-planner-cache-v1","floor-"+lo+".png");state.Text=maps.Count+" Etagen geladen. Cache vom "+File.GetLastWriteTime(cache).ToString("g")+"; Kartenfarben/gelbe Treppen sind unbestaetigte Hinweise.";SavePreferences();
            }catch(Exception e){if(!IsDisposed)state.Text=(work!=null && work.IsCancellationRequested) ? "Laden abgebrochen; Profil unveraendert." : "Karten laden: "+e.Message;}
            finally{foreach(var m in downloaded.Values)m.Dispose();if(work!=null){work.Dispose();work=null;}loading=false;if(!IsDisposed)UpdateActions();else foreach(var m in maps.Values)m.Dispose();}
        }
        async Task Generate() {
            if(loading)return;
            try {
                ExperimentalRoutePlanner.ValidateArea(Area());if(loadedMonsters!=monsters.Text)throw new InvalidOperationException("Karten + Spawns fuer diese Auswahl zuerst laden.");
                var request=new PlannerRequest { Area=Area(),OffsetX=(int)offsetX.Value,OffsetY=(int)offsetY.Value,MinFloor=(int)minZ.Value,MaxFloor=(int)maxZ.Value,CoverArea=cover.Checked,Spawns=spawns,Crossings=new List<PlannerCrossing>(preferences.Crossings) };
                plannedFrom=source();var doc=RouteDocument.Read(plannedFrom);if(template.Checked)request.Template=doc.Points;
                if(!template.Checked){if(!canvas.Selected.HasValue)throw new InvalidOperationException("Startpunkt auf der Karte anklicken.");request.StartX=canvas.Selected.Value.X+request.OffsetX;request.StartY=canvas.Selected.Value.Y+request.OffsetY;request.StartZ=(int)floor.Value;}
                for(int z=request.MinFloor;z<=request.MaxFloor;z++)if(!maps.ContainsKey(z))throw new InvalidOperationException("Etage "+z+" zuerst laden.");
                var observations=new Dictionary<string,bool>();foreach(var p in preferences.Visits)observations[PlannerGrid.Key(p.X-request.OffsetX,p.Y-request.OffsetY,p.Z)]=true;
                loading=true;record.Checked=false;work=new CancellationTokenSource();UpdateActions();state.Text="Berechne Vorschlag ...";var token=work.Token;
                var result=await Task.Run(delegate {for(int z=request.MinFloor;z<=request.MaxFloor;z++){token.ThrowIfCancellationRequested();request.Grids[z]=PlannerGrid.FromFloor(maps[z],request.Area,observations);}return ExperimentalRoutePlanner.Build(request,token);},token);
                if(IsDisposed || token.IsCancellationRequested)return;
                plan=result;canvas.Plan=result;review.Checked=false;canvas.Invalidate();state.Text=result.Summary;
                var lines=new List<string>();lines.AddRange(result.Issues);
                lines.Add("Gruene Wege sind aus Kartenfarben abgeleitet; Cyan markiert einzeln besuchte Tiles, keine vollstaendige Wegfreigabe.");
                lines.Add(result.ReusedStairs+" Treppen unveraendert aus der Route; "+result.ObservedLandings+" passende beobachtete Landungen verwendet. Sonstige Landungen bleiben unvermessen; "+preferences.Crossings.Count+" manuelle Etagenwechsel gespeichert.");
                if(result.Uncovered.Count>0)lines.Add("Nicht abgedeckt: "+String.Join("; ",result.Uncovered.Take(12).Select(p=>p.Name+" "+p.x+":"+p.y+":"+p.z).ToArray())+(result.Uncovered.Count>12 ? " ..." : ""));
                lines.Add("Probelauf manuell beobachten, dann erneut planen. 'Uebernehmen' ersetzt nur die Route im Editor; die bisherige Fassung wird gesichert.");report.Text=String.Join(Environment.NewLine,lines.ToArray());SavePreferences();
            }catch(Exception e){if(!IsDisposed)state.Text=(work!=null && work.IsCancellationRequested) ? "Planung abgebrochen." : "Planung: "+e.Message;}
            finally{if(work!=null){work.Dispose();work=null;}loading=false;if(!IsDisposed)UpdateActions();else foreach(var m in maps.Values)m.Dispose();}
        }
        void ApplyPlan() {
            if(!aligned.Checked || !review.Checked)throw new InvalidOperationException("Kartenversatz und Vorschlag zuerst pruefen.");
            string before=source(),next=ExperimentalRoutePlanner.Apply(before,plannedFrom,plan);
            string backupDir=Path.Combine(root,"route-planner-backups");Directory.CreateDirectory(backupDir);string backup=Path.Combine(backupDir,DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+"-"+Guid.NewGuid().ToString("N").Substring(0,6)+".lua");File.WriteAllText(backup,before);
            apply(next);undoSource=before;appliedSource=next;accept.Enabled=false;review.Checked=false;
            state.Text="Vorschlag im Routen-Editor. Alte Fassung gesichert. Planer schliessen, Route pruefen und unter neuem Namen speichern.";log("Experimenteller Routenvorschlag uebernommen: "+plan.Summary+" Sicherung: "+backup);DisplayFloor();UpdateActions();
        }
        void Undo() {if(source()!=appliedSource)throw new InvalidOperationException("Editor inzwischen geaendert. Alte Fassung liegt unter route-planner-backups.");apply(undoSource);undoSource=null;appliedSource=null;InvalidatePlan();DisplayFloor();state.Text="Vorherige Route wiederhergestellt.";}
        async Task Observe() {
            if(observing || loading || !record.Checked)return;observing=true;
            try {
                int pid=clientPid();if(pid<=0)throw new InvalidOperationException("Client auswaehlen.");
                var p=await Task.Run(delegate {using(var data=new ClientData(pid))return data.Player();});
                if(IsDisposed || !record.Checked)return;
                if(!p.Walking){string key=PlannerGrid.Key(p.X,p.Y,p.Z);if(preferences.Visits.Count<20000 && visited.Add(key))preferences.Visits.Add(new PlannerVisit {X=p.X,Y=p.Y,Z=p.Z});}
                if(previousPlayer!=null && previousPid==pid && (DateTime.UtcNow-previousAt).TotalMilliseconds<1200 && Math.Abs(previousPlayer.Z-p.Z)==1 && Math.Abs(previousPlayer.X-p.X)<=4 && Math.Abs(previousPlayer.Y-p.Y)<=4) {
                    var old=previousPlayer;
                    if(preferences.Crossings.Count<500 && !preferences.Crossings.Any(t=>t.X==old.X && t.Y==old.Y && t.Z==old.Z && t.ToX==p.X && t.ToY==p.Y && t.ToZ==p.Z))preferences.Crossings.Add(new PlannerCrossing {X=old.X,Y=old.Y,Z=old.Z,ToX=p.X,ToY=p.Y,ToZ=p.Z});
                }
                previousPlayer=p;previousPid=pid;previousAt=DateTime.UtcNow;canvas.Visits=preferences.Visits;canvas.Invalidate();state.Text="Lesender Probelauf: "+preferences.Visits.Count+" besuchte Tiles, "+preferences.Crossings.Count+" beobachtete Etagenwechsel. Keine Spieleingaben.";
            }catch(Exception e){if(!IsDisposed){record.Checked=false;state.Text="Probelauf: "+e.Message;}}
            finally{observing=false;}
        }
        void LoadPreferences() {
            try {string file=Path.Combine(root,"route-planner.json");if(File.Exists(file) && new FileInfo(file).Length<3000000)preferences=new JavaScriptSerializer {MaxJsonLength=3000000}.Deserialize<PlannerPreferences>(File.ReadAllText(file)) ?? new PlannerPreferences();
                ExperimentalRoutePlanner.ValidateArea(new Rectangle(preferences.X,preferences.Y,preferences.Width,preferences.Height));PlannerSource.Slugs(preferences.Monsters);
                if(preferences.MinFloor<0 || preferences.MaxFloor>15 || preferences.MinFloor>preferences.MaxFloor || Math.Abs((long)preferences.OffsetX)>65534 || Math.Abs((long)preferences.OffsetY)>65534)throw new InvalidDataException();
                preferences.Visits=(preferences.Visits ?? new List<PlannerVisit>()).Where(p=>p!=null && p.X>=0 && p.X<=65534 && p.Y>=0 && p.Y<=65534 && p.Z>=0 && p.Z<=15).Take(20000).ToList();
                preferences.Crossings=(preferences.Crossings ?? new List<PlannerCrossing>()).Where(p=>p!=null && p.X>=0 && p.X<=65534 && p.Y>=0 && p.Y<=65534 && p.Z>=0 && p.Z<=15 && p.ToX>=0 && p.ToX<=65534 && p.ToY>=0 && p.ToY<=65534 && p.ToZ>=0 && p.ToZ<=15 && Math.Abs(p.Z-p.ToZ)==1).Take(500).ToList();
            }catch{preferences=new PlannerPreferences();}
            changing=true;try{x.Value=preferences.X;y.Value=preferences.Y;width.Value=preferences.Width;height.Value=preferences.Height;minZ.Value=preferences.MinFloor;maxZ.Value=preferences.MaxFloor;offsetX.Value=preferences.OffsetX;offsetY.Value=preferences.OffsetY;monsters.Text=preferences.Monsters;}finally{changing=false;}
            foreach(var p in preferences.Visits)visited.Add(PlannerGrid.Key(p.X,p.Y,p.Z));canvas.Area=Area();canvas.Fit(Area());
        }
        void SavePreferences() {
            try {preferences.X=(int)x.Value;preferences.Y=(int)y.Value;preferences.Width=(int)width.Value;preferences.Height=(int)height.Value;preferences.MinFloor=(int)minZ.Value;preferences.MaxFloor=(int)maxZ.Value;preferences.OffsetX=(int)offsetX.Value;preferences.OffsetY=(int)offsetY.Value;preferences.Monsters=monsters.Text;
                string file=Path.Combine(root,"route-planner.json"),temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";File.WriteAllText(temp,new JavaScriptSerializer {MaxJsonLength=3000000}.Serialize(preferences));if(File.Exists(file))File.Replace(temp,file,file+".bak");else File.Move(temp,file);
            }catch(Exception e){log("Routenplaner-Einstellungen: "+e.Message);}
        }
        protected override void Dispose(bool disposing) {if(disposing){observer.Stop();observer.Dispose();if(work!=null)work.Cancel();if(!loading)foreach(var m in maps.Values)m.Dispose();}base.Dispose(disposing);}
        internal void SmokeFixture(PlannerFloor image,List<PlannerSpawn> sample,PlannerResult result) {maps[image.Z]=image;spawns=sample;plan=result;floor.Value=image.Z;DisplayFloor();canvas.Plan=result;canvas.Fit(Area());state.Text="Experimenteller Routenvorschlag: "+result.Summary;report.Text="Vorschau: Kartenfarben und vorhandene Treppen pruefen. Keine Spieleingaben.";}

#if TESTS
internal static void TestApplyWorkflow() {
            string folder=Path.Combine(Path.GetTempPath(),"route-planner-apply-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
            string original="-- unchanged profile settings\nlocal p={\n route = {{x=63301,y=32281,z=7}}\n}\n",script=original;
            using(var form=new RoutePlannerForm(folder,delegate{return script;},delegate(string text){script=text;},delegate{throw new Exception("Unexpected player read");},delegate{return 0;},delegate{})) {
                form.plannedFrom=original;form.plan=new PlannerResult();form.plan.Points.Add(new RoutePoint {X=63302,Y=32282,Z=7,Direction="",TimeoutMs=3000});
                bool blocked=false;try{form.ApplyPlan();}catch(InvalidOperationException){blocked=true;}
                if(!blocked || script!=original)throw new Exception("Unreviewed planner draft was applied");
                form.aligned.Checked=true;form.review.Checked=true;form.ApplyPlan();
                var backups=Directory.GetFiles(Path.Combine(folder,"route-planner-backups"));
                if(backups.Length!=1 || File.ReadAllText(backups[0])!=original || RouteDocument.Read(script).Points[0].X!=63302)throw new Exception("Planner application did not preserve backup / replace route");
                form.Undo();if(script!=original)throw new Exception("Planner undo failed");
                form.plannedFrom=original;form.plan=new PlannerResult();form.plan.Points.Add(new RoutePoint{X=63302,Y=32282,Z=7,Direction="",TimeoutMs=3000});form.review.Checked=true;form.ApplyPlan();script+="-- new edit";
                blocked=false;try{form.Undo();}catch(InvalidOperationException){blocked=true;}if(!blocked || !script.EndsWith("-- new edit"))throw new Exception("Undo overwrote a newer edit");
            }
            Console.WriteLine("PASS: planner apply requires review, backs up exact previous profile, undoes safely and refuses to overwrite newer edits");
        }
#endif

    }
}
