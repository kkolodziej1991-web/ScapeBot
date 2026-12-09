using System;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;

namespace LuaActions
{
    public sealed class RoutePanel : UserControl
    {
        readonly Func<string> source;
        readonly Action<string> update, log;
        readonly Func<PlayerSnapshot> player;
        readonly DataGridView grid = new DataGridView();
        readonly ComboBox direction = new ComboBox(), floor = new ComboBox();
        readonly ComboBox insertion = new ComboBox();
        readonly Label summary = new Label();
        readonly Label capture = new Label();
        readonly Label ropeStatus=new Label {Text="Rope/tool: choose an item",AutoSize=true,Padding=new Padding(0,7,0,0)};
        int ropeItemId;
        readonly ToolTip tips = new ToolTip();
        BindingList<RoutePoint> points = new BindingList<RoutePoint>();
        PlayerSnapshot lastCapture;
        bool syncing;
        RouteDocument document;
        public Action OpenExperimentalPlanner,OpenRecorder,ChooseRopeTool,OpenReport;
        internal int RopeItemId {get{return ropeItemId;}}
        public bool HasRoute { get { return document != null; } }
        public RoutePanel(Func<string> source, Action<string> update, Func<PlayerSnapshot> player, Action<string> log)
        {
            this.source = source; this.update = update; this.player = player; this.log = log;
            Dock = DockStyle.Fill; Padding = new Padding(4);
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 7 };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 0));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 0));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            Controls.Add(layout);
            capture.Text = "Client waehlen, zur Position laufen und Punkt aufnehmen.";
            capture.Dock = DockStyle.Fill; capture.Padding=new Padding(2,4,0,0); layout.Controls.Add(capture,0,0);
            var add = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize=true, WrapContents=true };
            Add(add, "+ Wegpunkt", AddWaypoint,"Liest die aktuelle Weltposition des ausgewaehlten Charakters.");
            Add(add,"Record route...",delegate{if(OpenRecorder!=null)OpenRecorder();},"Automatically record movement while you play; review floor transitions before applying.");
            add.Controls.Add(new Label { Text="Einfuegen:", AutoSize=true, Padding=new Padding(14,7,0,0) });
            insertion.DropDownStyle=ComboBoxStyle.DropDownList; insertion.Width=145;
            insertion.Items.AddRange(new object[] { "Am Ende", "Nach Auswahl", "Vor Auswahl" }); insertion.SelectedIndex=0; add.Controls.Add(insertion);
            tips.SetToolTip(insertion,"Fuer eine neue Route 'Am Routenende' lassen. Die anderen Modi dienen zum Reparieren einer bestehenden Route.");
            layout.Controls.Add(add,0,1);
            var transitions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize=true, WrapContents=true,Visible=false };
            transitions.Controls.Add(new Label { Text="Uebergang", AutoSize=true, Padding=new Padding(0,7,0,0) });
            direction.DropDownStyle = ComboBoxStyle.DropDownList; direction.Width = 95;
            direction.Items.AddRange(new object[] { "Nord", "Ost", "Sued", "West" }); direction.SelectedIndex = 1; transitions.Controls.Add(direction);
            floor.DropDownStyle = ComboBoxStyle.DropDownList; floor.Width = 105;
            floor.Items.AddRange(new object[] { "Runter +1", "Hoch -1" }); floor.SelectedIndex = 0; transitions.Controls.Add(floor);
            Add(transitions, "+ Treppe", AddStair,"Nimmt die aktuelle Position mit Laufrichtung und Zieletage auf.");
            Add(transitions, "+ F2 hoch", AddTeleport,"Nimmt die aktuelle Position auf und drueckt dort beim Lauf F2.");
            Add(transitions, "+ Rechtsklick", AddRightClickUp,"Nimmt die aktuelle Position auf und rechtsklickt beim Lauf auf das aktuelle Charakterfeld.");
            Add(transitions,"Choose rope/tool...",delegate{if(ChooseRopeTool!=null)ChooseRopeTool();},"Select one rope or multi-tool from an open backpack.");
            Add(transitions,"+ Rope up",AddRopeUp,"Stand on the rope spot. Replay right-clicks your tool, then left-clicks this tile and waits for the floor change.");
            transitions.Controls.Add(ropeStatus);
            layout.Controls.Add(transitions,0,2);
            var diagonals=new FlowLayoutPanel {Dock=DockStyle.Fill,AutoSize=true,WrapContents=true,Visible=false};
            diagonals.Controls.Add(new Label {Text="Diagonal",AutoSize=true,Padding=new Padding(0,7,0,0)});
            Add(diagonals,"↖ NW",delegate{AddDiagonal("UP_LEFT");},"Erreicht diesen Punkt und laeuft dann genau ein Feld nach Nordwesten.");
            Add(diagonals,"↗ NO",delegate{AddDiagonal("UP_RIGHT");},"Erreicht diesen Punkt und laeuft dann genau ein Feld nach Nordosten.");
            Add(diagonals,"↙ SW",delegate{AddDiagonal("DOWN_LEFT");},"Erreicht diesen Punkt und laeuft dann genau ein Feld nach Suedwesten.");
            Add(diagonals,"↘ SO",delegate{AddDiagonal("DOWN_RIGHT");},"Erreicht diesen Punkt und laeuft dann genau ein Feld nach Suedosten.");
            layout.Controls.Add(diagonals,0,3);
            var special=new Button {Text="Floor changes / special steps",AutoSize=true};
            special.Click+=delegate {bool show=!transitions.Visible;transitions.Visible=diagonals.Visible=show;layout.RowStyles[2].SizeType=layout.RowStyles[3].SizeType=show?SizeType.AutoSize:SizeType.Absolute;layout.RowStyles[2].Height=layout.RowStyles[3].Height=0;special.Text=show?"Hide special steps":"Floor changes / special steps";};add.Controls.Add(special);
            grid.Dock = DockStyle.Fill; grid.AutoGenerateColumns = false; grid.AllowUserToAddRows = false; grid.AllowUserToDeleteRows = false;
            grid.MultiSelect = false; grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.BackgroundColor = Color.White; grid.RowHeadersWidth = 45;
            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            Column("Type", "Typ", 90, true); Column("X", "X", 95, false); Column("Y", "Y", 95, false); Column("Z", "Etage", 65, false); Column("Radius","Radius",55,false);
            var dirs = new DataGridViewComboBoxColumn { DataPropertyName = "Direction", HeaderText = "Aktion", Width = 160 };
            dirs.Items.AddRange("", "UP", "RIGHT", "DOWN", "LEFT", "UP_LEFT", "UP_RIGHT", "DOWN_LEFT", "DOWN_RIGHT", "F2", "RIGHT_CLICK_UP", "ROPE"); grid.Columns.Add(dirs);
            Column("ToZ", "Ziel-Etage", 90, false);
            grid.Columns[grid.Columns.Count - 1].DefaultCellStyle.NullValue = "";
            grid.DataSource = points;
            grid.CellEndEdit += delegate {
                if (!syncing)Try(delegate {
                    var point=grid.CurrentRow==null?null:grid.CurrentRow.DataBoundItem as RoutePoint;
                    if(point!=null){if(point.Direction=="ROPE"&&point.ToolItemId==0)point.ToolItemId=ropeItemId;else if(point.Direction!="ROPE")point.ToolItemId=0;}
                    Commit();
                });
            };
            grid.DataError += delegate(object sender, DataGridViewDataErrorEventArgs e) { e.ThrowException = false; summary.Text = "Bitte gueltige ganze Koordinaten und eine Treppenrichtung eingeben."; };
            grid.RowPostPaint += delegate(object sender, DataGridViewRowPostPaintEventArgs e) { e.Graphics.DrawString((e.RowIndex + 1).ToString(), Font, Brushes.DimGray, e.RowBounds.Left + 8, e.RowBounds.Top + 4); };
            // Keep the table in its expanding row when optional controls are hidden.
            layout.Controls.Add(grid,0,4);
            var edit = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize=true,WrapContents=true };
            Add(edit, "Position aktualisieren", UpdatePosition,"Ersetzt die Koordinaten der markierten Zeile.");
            Add(edit, "Entfernen", Remove); Add(edit, "Hoch", delegate { MoveRow(-1); }); Add(edit, "Runter", delegate { MoveRow(1); });
            Add(edit, "Routenplaner", delegate { if(OpenExperimentalPlanner!=null) OpenExperimentalPlanner(); },"Erstellt einen Routenvorschlag aus oeffentlichen Kartendaten.");
            Add(edit,"Route report...",delegate{if(OpenReport!=null)OpenReport();});
            layout.Controls.Add(edit,0,5);
            summary.Dock = DockStyle.Fill; layout.Controls.Add(summary,0,6);
        }
        void Column(string property, string name, int width, bool readOnly)
        { grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = property, HeaderText = name, Width = width, ReadOnly = readOnly }); }
        void Add(FlowLayoutPanel panel, string title, Action action,string tip=null)
        { var button = new Button { Text = title, AutoSize = true, Height = 28, Margin=new Padding(3,2,3,2) }; button.Click += delegate { Try(action); }; if(!String.IsNullOrEmpty(tip))tips.SetToolTip(button,tip);panel.Controls.Add(button); }
        void Try(Action action) { try { action(); } catch (Exception e) { summary.Text = e.Message; log(e.Message); } }
        public void Reload(string text)
        {
            if (syncing) return;
            int selected=grid.CurrentRow==null ? -1 : grid.CurrentRow.Index;
            syncing = true;
            try { document = RouteDocument.Read(text); points = new BindingList<RoutePoint>(document.Points); grid.DataSource = points; SelectRow(Math.Min(selected,points.Count-1)); Describe();
                if(ropeItemId==0)foreach(var point in points)if(point.Direction=="ROPE"){SetRopeTool(point.ToolItemId,null,false);break;}
            }
            catch (Exception e) { document = null; points = new BindingList<RoutePoint>(); grid.DataSource = points; summary.Text = e.Message; }
            finally { syncing = false; }
        }
        void Describe()
        {
            int row; string issue = RouteDocument.ConnectionIssue(points, out row);
            foreach (DataGridViewRow item in grid.Rows) { item.ErrorText = ""; item.DefaultCellStyle.BackColor = Color.White; }
            if (row >= 0 && row < grid.Rows.Count) { grid.Rows[row].ErrorText = issue; grid.Rows[row].DefaultCellStyle.BackColor = Color.MistyRose; }
            summary.ForeColor = issue == null ? SystemColors.ControlText : Color.DarkRed;
            summary.Text = issue ?? (points.Count + " Punkte | automatisch gesichert" + (points.Count == 0 ? " | Erst Punkte aufnehmen." : ""));
        }
        public void ShowCapture(PlayerSnapshot p)
        {
            lastCapture=p;
            capture.Text = p.Name + " | " + p.X + ":" + p.Y + ":" + p.Z + " | zum naechsten Punkt laufen und aufnehmen";
        }
        public void CaptureUnavailable() { lastCapture=null;capture.Text = "Aufnahme-Client nicht lesbar. Oben den richtigen eingeloggten Charakter waehlen."; }
        public void ValidateForStart(bool requireReturnFloor = false)
        {
            Commit();
            if (points.Count == 0) throw new InvalidOperationException("Route ist leer. Im Spiel zu den Punkten gehen und im Routen-Tab aufnehmen.");
            int row; string issue = RouteDocument.ConnectionIssue(points, out row);
            if (issue != null) { SelectRow(row); throw new InvalidOperationException(issue); }
            var last=points[points.Count-1];
            if (requireReturnFloor && (last.ToZ ?? last.Z)!=points[0].Z)
            {
                SelectRow(points.Count-1);
                throw new InvalidOperationException("Rueckweg fehlt: Die Route muss ueber aufgezeichnete Treppen auf die Start-Etage " + points[0].Z + " zurueckfuehren, bevor sie wiederholt werden kann.");
            }
        }
        void CheckInsert(RoutePoint point, PlayerSnapshot current, int index)
        {
            ShowCapture(current);
            if (points.Count>=RouteDocument.MaximumPoints) throw new InvalidOperationException("Maximal "+RouteDocument.MaximumPoints+" Routenpunkte.");
            if (index == 0) return;
            var last = points[index - 1]; int expected = last.ToZ ?? last.Z;
            if (point.Z != expected) throw new InvalidOperationException("Nicht hinzugefuegt: Nach Punkt " + index + " wird Etage " + expected + " erwartet. " + current.Name + " steht noch auf Etage " + point.Z + ". Richtigen Client waehlen und erst zum naechsten Punkt laufen.");
            if (last.X == point.X && last.Y == point.Y && last.Z == point.Z && last.Direction == point.Direction && last.ToZ == point.ToZ)
                throw new InvalidOperationException("Dieser Punkt steht bereits direkt davor. Zum naechsten Punkt laufen oder die bestehende Tabellenzeile bearbeiten.");
        }
        int InsertIndex() { return points.Count==0 || insertion.SelectedIndex==0 ? points.Count : Selected()+(insertion.SelectedIndex==1 ? 1 : 0); }
        void InsertPoint(RoutePoint point, PlayerSnapshot current, int index)
        {
            CheckInsert(point,current,index);
            // Validate the prospective route before modifying the visible list.
            var next=new System.Collections.Generic.List<RoutePoint>(points); next.Insert(index,point);
            RouteDocument.Read(source()).Write(next);
            points.Insert(index,point); Commit(); SelectRow(index);
        }
        void Ready() { if (document == null) throw new InvalidOperationException("Zuerst ein Routenprofil oeffnen."); if (!grid.EndEdit()) throw new InvalidOperationException("Tabellen-Eingabe zuerst korrigieren."); }
        public void Commit()
        {
            if (syncing) return;
            syncing = true;
            try { Ready(); var current = RouteDocument.Read(source()); var updated = current.Write(points); update(updated); document = RouteDocument.Read(updated); grid.Refresh(); Describe(); }
            finally { syncing = false; }
        }
        public void AddWaypoint()
        {
            AddWaypointAt(InsertIndex());
        }
        void AddWaypointAt(int index)
        {
            Ready();var p = player();
            var point = new RoutePoint { X = p.X, Y = p.Y, Z = p.Z, Direction = "", TimeoutMs = 3000 };
            InsertPoint(point,p,index);
            log("Wegpunkt " + (index+1) + ": " + p.X + "," + p.Y + "," + p.Z + " (" + p.Name + ").");
        }
        public void AddStair()
        {
            AddStairAt(InsertIndex());
        }
        void AddStairAt(int index)
        {
            Ready();var p = player(); int to = p.Z + (floor.SelectedIndex == 0 ? 1 : -1);
            if (to < 0 || to > 15) throw new InvalidOperationException("Zieletage liegt ausserhalb der Karte.");
            string key = new[] { "UP", "RIGHT", "DOWN", "LEFT" }[direction.SelectedIndex];
            var point = new RoutePoint { X = p.X, Y = p.Y, Z = p.Z, Direction = key, ToZ = to, TimeoutMs = 3000 };
            InsertPoint(point,p,index);
            log("Treppe " + key + " fuer " + p.Name + " bei " + p.X + "," + p.Y + "," + p.Z + " -> Etage " + to + ". Fuer weitere Punkte erst selbst weiterlaufen.");
        }
        public void AddTeleport()
        {
            AddTeleportAt(InsertIndex());
        }
        void AddTeleportAt(int index)
        {
            Ready();var p=player();
            if (p.Z<=0) throw new InvalidOperationException("Auf Etage 0 ist kein Hoch-Punkt moeglich.");
            InsertPoint(new RoutePoint { X=p.X,Y=p.Y,Z=p.Z,Direction="F2",ToZ=p.Z-1,TimeoutMs=3000 },p,index);
            log("Hoch per F2 bei "+p.X+","+p.Y+","+p.Z+" -> Etage "+(p.Z-1));
        }
        public void AddRightClickUp()
        {
            AddRightClickUpAt(InsertIndex());
        }
        internal void SetRopeTool(int itemId,string name,bool updateSelected=true) {
            if(itemId<1||itemId>65535)throw new ArgumentException("Choose a rope/tool from an open backpack.");
            ropeItemId=itemId;ropeStatus.Text="Rope/tool: "+(String.IsNullOrWhiteSpace(name)?"item "+itemId:name);
            var selected=grid.CurrentRow==null?null:grid.CurrentRow.DataBoundItem as RoutePoint;
            if(updateSelected&&selected!=null&&selected.Direction=="ROPE"){selected.ToolItemId=itemId;Commit();}
        }
        public void AddRopeUp() {
            Ready();if(ropeItemId==0)throw new InvalidOperationException("Choose rope/tool first, then stand on the rope spot and add Rope up.");
            var p=player();if(p.Z<=0)throw new InvalidOperationException("Rope up is unavailable on floor 0.");
            InsertPoint(new RoutePoint {X=p.X,Y=p.Y,Z=p.Z,Direction="ROPE",ToolItemId=ropeItemId,ToZ=p.Z-1,TimeoutMs=3000},p,InsertIndex());
            log("Rope up recorded at "+p.X+","+p.Y+","+p.Z+" using tool "+ropeItemId+". Keep its backpack open during replay.");
        }
        void AddRightClickUpAt(int index)
        {
            Ready();var p=player();
            if (p.Z<=0) throw new InvalidOperationException("Auf Etage 0 ist kein Rechtsklick-hoch-Punkt moeglich.");
            InsertPoint(new RoutePoint { X=p.X,Y=p.Y,Z=p.Z,Direction="RIGHT_CLICK_UP",ToZ=p.Z-1,TimeoutMs=3000 },p,index);
            log("Hoch per Rechtsklick auf Charakterfeld bei "+p.X+","+p.Y+","+p.Z+" -> Etage "+(p.Z-1));
        }
        public void AddDiagonal(string key)
        {
            AddDiagonalAt(InsertIndex(),key);
        }
        void AddDiagonalAt(int index,string key)
        {
            if(key!="UP_LEFT"&&key!="UP_RIGHT"&&key!="DOWN_LEFT"&&key!="DOWN_RIGHT")throw new InvalidOperationException("Ungueltige diagonale Himmelsrichtung.");
            Ready();var p=player();
            InsertPoint(new RoutePoint {X=p.X,Y=p.Y,Z=p.Z,Direction=key,TimeoutMs=3000},p,index);
            log("Diagonalschritt "+key+" fuer "+p.Name+" bei "+p.X+","+p.Y+","+p.Z+" gespeichert.");
        }
        int Selected() { if (grid.CurrentRow == null) throw new InvalidOperationException("Zuerst einen Routenpunkt auswaehlen."); return grid.CurrentRow.Index; }
        internal void SelectRow(int index) { if (index >= 0 && index < grid.Rows.Count) grid.CurrentCell = grid.Rows[index].Cells[0]; }
        internal int InsertionMode { get { return insertion.SelectedIndex; } set { insertion.SelectedIndex=value; } }
        internal int StairDirection { get { return direction.SelectedIndex; } set { direction.SelectedIndex=Math.Max(0,Math.Min(3,value)); } }
        internal int StairFloor { get { return floor.SelectedIndex; } set { floor.SelectedIndex=Math.Max(0,Math.Min(1,value)); } }
        internal int SelectedRow { get { return grid.CurrentRow==null ? -1 : grid.CurrentRow.Index; } }
        internal int PointCount {get{return points.Count;}}
        internal string OverlayDirection {get{return new[]{"Nord","Ost","Sued","West"}[StairDirection];}}
        internal string OverlayFloor {get{return StairFloor==0 ? "Runter +1" : "Hoch -1";}}
        internal string OverlaySummary(int recordedCount) {
            string position=lastCapture==null ? "Position wird gelesen" : lastCapture.X+":"+lastCapture.Y+":"+lastCapture.Z;
            return position+"  |  "+points.Count+" Punkte  |  "+Math.Max(0,recordedCount)+" neu";
        }
        string LastPointToken() {
            if(points.Count==0)return "";var p=points[points.Count-1];
            return points.Count+"|"+p.X+":"+p.Y+":"+p.Z+":"+(p.Direction??"")+":"+(p.ToZ.HasValue?p.ToZ.Value.ToString():"");
        }
        internal string AppendWaypoint(){AddWaypointAt(points.Count);return LastPointToken();}
        internal string AppendStair(){AddStairAt(points.Count);return LastPointToken();}
        internal string AppendTeleport(){AddTeleportAt(points.Count);return LastPointToken();}
        internal string AppendRightClickUp(){AddRightClickUpAt(points.Count);return LastPointToken();}
        internal void ToggleStairFloor(){StairFloor=StairFloor==0 ? 1 : 0;}
        internal void UndoRecorded(int baseline,string expectedToken=null) {
            Ready();
            if(points.Count<=baseline)throw new InvalidOperationException("In dieser Aufnahme wurde noch kein Punkt hinzugefuegt.");
            if(expectedToken!=null&&LastPointToken()!=expectedToken)throw new InvalidOperationException("Die Route wurde ausserhalb der Aufnahme geaendert. Aufnahme beenden und neu starten; es wurde nichts entfernt.");
            var removed=points[points.Count-1];points.RemoveAt(points.Count-1);Commit();SelectRow(points.Count-1);
            log("Letzte Aufnahme entfernt: "+removed.Type+" bei "+removed.X+","+removed.Y+","+removed.Z+".");
        }
        void UpdatePosition()
        { Ready(); int i = Selected(); var live = player(); var p = points[i]; int delta = p.ToZ.HasValue ? p.ToZ.Value - p.Z : 0; p.X = live.X; p.Y = live.Y; p.Z = live.Z; if (p.ToZ.HasValue) p.ToZ = live.Z + delta; Commit(); }
        void Remove() { Ready(); int i = Selected(); points.RemoveAt(i); Commit(); SelectRow(Math.Min(i, points.Count - 1)); }
        void MoveRow(int offset)
        { Ready(); int i = Selected(), target = i + offset; if (target < 0 || target >= points.Count) return; var value = points[i]; points.RemoveAt(i); points.Insert(target, value); Commit(); SelectRow(target); }
    }
}
