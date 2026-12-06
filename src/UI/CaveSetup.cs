using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace LuaActions
{
    public sealed class ImageSelection : Form
    {
        readonly Bitmap image;
        readonly bool point;
        Point start, end;
        bool dragging;
        public Rectangle Selection;
        public ImageSelection(Bitmap image, Rectangle bounds, bool point, string instruction)
        {
            this.image = image; this.point = point;
            FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual;
            Bounds = bounds; TopMost = true; DoubleBuffered = true; KeyPreview = true; Cursor = Cursors.Cross;
            Text = instruction;
            KeyDown += delegate(object sender, KeyEventArgs e) { if (e.KeyCode == Keys.Escape || e.KeyCode == Keys.F8) { DialogResult = DialogResult.Cancel; Close(); } };
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.DrawImageUnscaled(image, 0, 0);
            using (var brush = new SolidBrush(Color.FromArgb(220, 20, 25, 35))) e.Graphics.FillRectangle(brush, 0, 0, Width, 34);
            e.Graphics.DrawString(UiEnglish.Text(Text) + "   |   Esc: Cancel", SystemFonts.MessageBoxFont, Brushes.White, 10, 10);
            if (dragging) { var rect = Rectangle.FromLTRB(Math.Min(start.X, end.X), Math.Min(start.Y, end.Y), Math.Max(start.X, end.X), Math.Max(start.Y, end.Y)); e.Graphics.DrawRectangle(Pens.Cyan, rect); }
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            start = end = e.Location; dragging = true; Capture = true;
        }
        protected override void OnMouseMove(MouseEventArgs e) { if (dragging) { end = new Point(Math.Max(0, Math.Min(Width - 1, e.X)), Math.Max(0, Math.Min(Height - 1, e.Y))); Invalidate(); } }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (!dragging || e.Button != MouseButtons.Left) return;
            Capture = false; dragging = false;
            Selection = point ? new Rectangle(start.X, start.Y, 1, 1) : Rectangle.FromLTRB(Math.Min(start.X, end.X), Math.Min(start.Y, end.Y), Math.Max(start.X, end.X), Math.Max(start.Y, end.Y));
            if (point || (Selection.Width >= 8 && Selection.Height >= 8)) { DialogResult = DialogResult.OK; Close(); }
        }
    }
    public sealed class CaveSetup : Form
    {
        readonly string root;
        readonly GameChoice game;
        CaveConfig config;
        readonly ListBox points = new ListBox();
        readonly Label info = new Label(), hint = new Label();
        readonly TextBox attack = new TextBox();
        readonly PictureBox preview = new PictureBox();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        readonly Stopwatch clock = new Stopwatch();
        Action<Bitmap, Rectangle> pending;
        long focusAt = -1;
        ImageSelection selection;
        public bool LoadHunt;
        public CaveSetup(string root, GameChoice game)
        {
            this.root = root; this.game = game; config = CaveConfig.Load(root);
            Text = "Cavebot - Route und Erkennung"; ClientSize = new Size(920, 680); MinimumSize = new Size(900, 700);
            Font = new Font("Segoe UI", 10);
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 7, Padding = new Padding(12) };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 56)); layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 45));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 45)); layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40)); layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48)); layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38)); Controls.Add(layout);
            hint.Text = "Aufnahmen: Button druecken, dann innerhalb von 15 Sekunden zum Spiel wechseln.\nMinimap zentriert lassen; Zoom, Etage und Fensteraufteilung beibehalten."; hint.Dock = DockStyle.Fill; layout.Controls.Add(hint);
            var calibration = new FlowLayoutPanel { Dock = DockStyle.Fill };
            Add(calibration, "1 Minimap", delegate { BeginCapture(MapCapture); });
            Add(calibration, "2 Spieler-Kreuz", delegate { BeginCapture(CrossCapture); });
            Add(calibration, "3 Leere Battleliste", delegate { BeginCapture(BattleCapture); });
            Add(calibration, "+ Wegpunkt hier", delegate { BeginCapture(WaypointCapture); });
            layout.Controls.Add(calibration);
            var routeButtons = new FlowLayoutPanel { Dock = DockStyle.Fill };
            Add(routeButtons, "Punkt entfernen", delegate { int i = points.SelectedIndex; if (i >= 0) { config.Route.RemoveAt(i); Save(); } });
            Add(routeButtons, "Nach oben", delegate { MovePoint(-1); }); Add(routeButtons, "Nach unten", delegate { MovePoint(1); });
            Add(routeButtons, "Erkennung pruefen", delegate { BeginCapture(InspectCapture); }); layout.Controls.Add(routeButtons);
            var split = new SplitContainer { Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel1 };
            points.Dock = DockStyle.Fill; split.Panel1.Controls.Add(points); preview.Dock = DockStyle.Fill; preview.SizeMode = PictureBoxSizeMode.Zoom; preview.BackColor = Color.FromArgb(25, 30, 38); split.Panel2.Controls.Add(preview); layout.Controls.Add(split);
            var options = new FlowLayoutPanel { Dock = DockStyle.Fill };
            options.Controls.Add(new Label { Text = "Angriff-Hotkey:", AutoSize = true, Padding = new Padding(0, 6, 0, 0) }); attack.Width = 90; attack.Text = config.AttackKey; options.Controls.Add(attack);
            Add(options, "Hotkey speichern", delegate { try { Native.ParseKey(attack.Text); config.AttackKey = attack.Text.ToUpperInvariant(); Save(); } catch (Exception e) { info.Text = e.Message; } }); layout.Controls.Add(options);
            info.Dock = DockStyle.Fill; info.Text = "Leere Battleliste ohne Monster aufnehmen. Wegpunkte im Stand an deiner Position aufnehmen."; layout.Controls.Add(info);
            var done = new FlowLayoutPanel { Dock = DockStyle.Fill };
            Add(done, "Hunting-Skript laden", delegate { try { config.Validate(true); LoadHunt = true; Close(); } catch (Exception e) { info.Text = e.Message; } });
            Add(done, "Schliessen", Close); layout.Controls.Add(done);
            timer.Interval = 100; timer.Tick += Tick;
            FormClosing += delegate { pending = null; timer.Stop(); if (preview.Image != null) preview.Image.Dispose(); };
            RefreshList();
            Shown += delegate { split.SplitterDistance = 250; };
            UiEnglish.Attach(this);
        }
        static void Add(FlowLayoutPanel panel, string title, Action action)
        {
            var button = new Button { Text = title, AutoSize = true, Height = 32 }; button.Click += delegate { try { action(); } catch (Exception e) { MessageBox.Show(UiEnglish.Text(e.Message), "Cavebot"); } }; panel.Controls.Add(button);
        }
        void RefreshList()
        {
            int selected = points.SelectedIndex; points.Items.Clear();
            for (int i = 0; i < config.Route.Count; i++) points.Items.Add((i + 1) + ". " + config.Route[i].Name);
            if (points.Items.Count > 0) points.SelectedIndex = Math.Min(Math.Max(0, selected), points.Items.Count - 1);
        }
        void Save() { config.Save(root); RefreshList(); info.Text = config.Route.Count + " Wegpunkte gespeichert."; }
        void MovePoint(int direction)
        {
            int i = points.SelectedIndex, other = i + direction; if (i < 0 || other < 0 || other >= config.Route.Count) return;
            var value = config.Route[i]; config.Route[i] = config.Route[other]; config.Route[other] = value; Save(); points.SelectedIndex = other;
        }
        void BeginCapture(Action<Bitmap, Rectangle> action)
        {
            if (game == null) { info.Text = "Im Hauptfenster zuerst einen TibiaScape-Client auswaehlen."; return; }
            pending = action; focusAt = -1; clock.Restart(); Hide(); timer.Start();
        }
        public void CancelCapture()
        {
            if (selection != null) selection.Close();
            if (pending == null) return;
            pending = null; timer.Stop(); Show(); Activate(); info.Text = "Aufnahme abgebrochen.";
        }
        void Tick(object sender, EventArgs e)
        {
            if (pending == null) return;
            if (Native.StopHeld || clock.ElapsedMilliseconds > 15000) { CancelCapture(); return; }
            if (Native.GetForegroundWindow() != game.Handle) { focusAt = -1; return; }
            if (focusAt < 0) focusAt = clock.ElapsedMilliseconds;
            if (clock.ElapsedMilliseconds - focusAt < 500) return;
            var action = pending; pending = null; timer.Stop();
            try
            {
                Native.CheckControls(); var bounds = Native.Bounds(game.Handle);
                using (var image = Native.Capture(game.Handle, game.Pid, new Rectangle(Point.Empty, bounds.Size))) action(image, bounds);
            }
            catch (Exception error) { info.Text = error.Message; }
            finally { Show(); Activate(); }
        }
        Rectangle? Select(Bitmap image, Rectangle bounds, bool point, string text)
        {
            using (selection = new ImageSelection(image, bounds, point, text))
            { try { return selection.ShowDialog() == DialogResult.OK ? (Rectangle?)selection.Selection : null; } finally { selection = null; } }
        }
        void Geometry(Bitmap image)
        {
            if (image.Width != config.ClientWidth || image.Height != config.ClientHeight) throw new InvalidOperationException("Fenstergroesse geaendert. Minimap neu kalibrieren.");
        }
        void MapCapture(Bitmap image, Rectangle bounds)
        {
            var selected = Select(image, bounds, false, "Nur den Minimap-Inhalt aufziehen (neue Kalibrierung setzt Route zurueck)"); if (!selected.HasValue) return;
            var rect = selected.Value; if (rect.Width < 40 || rect.Height < 40 || rect.Width > 500 || rect.Height > 500) throw new ArgumentException("Minimap: 40 bis 500 Pixel je Seite.");
            config = new CaveConfig { ClientWidth = image.Width, ClientHeight = image.Height, Map = new Area(rect), AttackKey = config.AttackKey }; Save();
        }
        void CrossCapture(Bitmap image, Rectangle bounds)
        {
            Geometry(image); var selected = Select(image, bounds, true, "Genau auf die Mitte des weissen Spieler-Kreuzes in der Minimap klicken"); if (!selected.HasValue) return;
            Point cross = selected.Value.Location;
            if (!config.Map.Rect().Contains(new Rectangle(cross.X - 12, cross.Y - 12, 25, 25))) throw new ArgumentException("Spieler-Kreuz muss innerhalb der Minimap liegen.");
            if (!CaveVision.HasCross(new Raster(image).Crop(config.Map.Rect()), new Point(cross.X - config.Map.X, cross.Y - config.Map.Y))) throw new ArgumentException("Kein weisses Spieler-Kreuz erkannt. Mitte genauer markieren.");
            config.CrossX = cross.X; config.CrossY = cross.Y; Save();
        }
        void BattleCapture(Bitmap image, Rectangle bounds)
        {
            Geometry(image); var selected = Select(image, bounds, false, "Inhalt der LEEREN Battleliste inkl. Iconspalte, ohne Titel/Filter, aufziehen"); if (!selected.HasValue) return;
            var rect = selected.Value;
            if (rect.Width < 50 || rect.Height < 20 || rect.Width > 500 || rect.Height > 1000 || rect.IntersectsWith(config.Map.Rect())) throw new ArgumentException("Battlebereich ungueltig.");
            var reference = new Raster(image).Crop(rect);
            if (CaveVision.Battle(reference, reference).Battle != BattleState.Empty) throw new ArgumentException("Gegner-/Zielbalken sichtbar. Leere Liste aufnehmen.");
            config.Battle = new Area(rect); config.EmptyBattle = reference; Save();
        }
        void WaypointCapture(Bitmap image, Rectangle bounds)
        {
            Geometry(image);
            if (config.Route.Count >= 200) throw new ArgumentException("Maximal 200 Wegpunkte.");
            if (!config.Map.Rect().Contains(new Rectangle(config.CrossX - 12, config.CrossY - 12, 25, 25))) throw new ArgumentException("Zuerst das Spieler-Kreuz markieren.");
            var raster = new Raster(image); var map = raster.Crop(config.Map.Rect()); var cross = new Point(config.CrossX - config.Map.X, config.CrossY - config.Map.Y);
            if (!CaveVision.HasCross(map, cross)) throw new ArgumentException("Spieler-Kreuz nicht an der kalibrierten Position.");
            var template = raster.Crop(new Rectangle(config.CrossX - 12, config.CrossY - 12, 25, 25));
            var match = CaveVision.Find(map, template, cross, CancellationToken.None);
            if (!match.Found || Math.Abs(match.Center.X - cross.X) > 2 || Math.Abs(match.Center.Y - cross.Y) > 2) throw new ArgumentException("Minimap-Stelle zu gleichfoermig/mehrdeutig. Nahe einer markanten Ecke erneut aufnehmen.");
            config.Route.Add(new Waypoint { Name = "Punkt " + (config.Route.Count + 1), Image = template }); Save(); points.SelectedIndex = config.Route.Count - 1; ShowMap(image, match);
        }
        void InspectCapture(Bitmap image, Rectangle bounds)
        {
            Geometry(image); config.Validate(true); int index = Math.Max(0, points.SelectedIndex);
            var raster = new Raster(image); var map = raster.Crop(config.Map.Rect()); var cross = new Point(config.CrossX - config.Map.X, config.CrossY - config.Map.Y);
            var match = CaveVision.Find(map, config.Route[index].Image, cross, CancellationToken.None);
            var battle = CaveVision.Battle(raster.Crop(config.Battle.Rect()), config.EmptyBattle);
            ShowMap(image, match);
            info.Text = "WP " + (index + 1) + ": " + (match.Found ? "gefunden" : "fehlt/mehrdeutig") + " | Score " + match.Score.ToString("F3") + " | Battle: " + battle.Battle + " | Differenz " + battle.Difference.ToString("P1") + " | Ziel: " + battle.Targeted + " | Kreuz: " + CaveVision.HasCross(map, cross);
        }
        void ShowMap(Bitmap image, MapMatch match)
        {
            var crop = image.Clone(config.Map.Rect(), PixelFormat.Format32bppArgb);
            using (var graphics = Graphics.FromImage(crop))
            { if (match.Found) graphics.DrawRectangle(Pens.Lime, match.Center.X - 12, match.Center.Y - 12, 24, 24); graphics.DrawEllipse(Pens.Cyan, config.CrossX - config.Map.X - 4, config.CrossY - config.Map.Y - 4, 8, 8); }
            var old = preview.Image; preview.Image = crop; if (old != null) old.Dispose();
        }
    }
}
