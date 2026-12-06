using System;
using System.Drawing;
using System.Windows.Forms;

namespace LuaActions
{
    public sealed class LootAlertPanel : UserControl
    {
        readonly string root;readonly bool persist;readonly Func<GameChoice> game;readonly Func<bool> canCalibrate;readonly Action<string> log;
        LootAlertOptions options;
        readonly CheckBox enabled=new CheckBox {Text="Sound bei neuen farbigen Loot-Meldungen",AutoSize=true};
        readonly Label area=new Label {AutoSize=true},status=new Label {AutoSize=true,MaximumSize=new Size(880,0)};
        readonly Timer update=new Timer {Interval=500},capture=new Timer {Interval=3000};
        readonly LootAlertMonitor monitor;
        bool syncing,calibrating;
        Point? first;Size firstSize;int firstPid;
        public static void Sound() {System.Media.SystemSounds.Exclamation.Play();}
        public LootAlertPanel(string root,bool persist,Func<GameChoice> game,Func<bool> canCalibrate,Action<string> log)
        {
            this.root=root;this.persist=persist;this.game=game;this.canCalibrate=canCalibrate;this.log=log;
            Dock=DockStyle.Fill;Padding=new Padding(12);AutoScroll=true;
            try {options=persist ? LootAlertOptions.Load(root) : new LootAlertOptions();}catch(Exception e) {options=new LootAlertOptions();log("Loot-Alarm: "+e.Message);}
            var layout=new FlowLayoutPanel {Dock=DockStyle.Top,AutoSize=true,FlowDirection=FlowDirection.TopDown,WrapContents=false};Controls.Add(layout);
            layout.Controls.Add(new Label {AutoSize=true,MaximumSize=new Size(880,0),Text="Visueller Loot-Alarm fuer bunte Itemtexte. Weiss und Grau loesen keinen Ton aus. Gleichzeitige Meldungen werden gemeinsam gemeldet.\nIm Spiel den Loot-Tab offen lassen. Nur die Textzeilen aufnehmen: keine Tabs, Scrollleiste, Spielflaeche oder Bot-Steuerung.\n1. 'Oben links' klicken, dann innerhalb von 3 Sekunden die Maus an die obere linke Ecke des Textbereichs bewegen.\n2. Mit 'Unten rechts' die andere Ecke aufnehmen. Danach den Alarm einschalten.\nVor einer Aufnahme die Jagd pausieren (F9). Nach Aenderungen an Chatgroesse oder Layout neu aufnehmen."});
            var buttons=new FlowLayoutPanel {AutoSize=true};
            var top=new Button {Text="Oben links aufnehmen (3 s)",AutoSize=true};top.Click+=delegate {CaptureCorner(true);};buttons.Controls.Add(top);
            var bottom=new Button {Text="Unten rechts aufnehmen (3 s)",AutoSize=true};bottom.Click+=delegate {CaptureCorner(false);};buttons.Controls.Add(bottom);
            var test=new Button {Text="Testton",AutoSize=true};test.Click+=delegate {Sound();};buttons.Controls.Add(test);layout.Controls.Add(buttons);
            layout.Controls.Add(area);layout.Controls.Add(enabled);layout.Controls.Add(status);
            layout.Controls.Add(new Label {AutoSize=true,MaximumSize=new Size(880,0),Margin=new Padding(3,16,3,3),Text="Prueft den Loot-Bereich alle 500 ms. Alte sichtbare Meldungen werden beim Einschalten ignoriert.\nBei Fokusverlust, verdecktem Bereich oder anderer Fenstergroesse wartet der Alarm. Er funktioniert auch ohne laufende Jagd.\nErkennung ueber Textfarben, nicht ueber Item-Werte. Sehr dunkle Farben, identische Meldungen oder verdeckte/zu schnell verschwundene Zeilen koennen nicht sicher erkannt werden.\nDer Windows-Benachrichtigungston muss hoerbar sein. Einstellungen und Bereich werden gespeichert; keine Chat-Bilder werden gespeichert."});
            monitor=new LootAlertMonitor(log,Sound);
            syncing=true;enabled.Checked=options.Enabled;syncing=false;ShowArea();
            enabled.CheckedChanged+=delegate {
                if(syncing) return;
                if(enabled.Checked && !options.Valid()) {syncing=true;enabled.Checked=false;syncing=false;status.Text="Zuerst beide Ecken des Loot-Textbereichs aufnehmen.";return;}
                options.Enabled=enabled.Checked;Save();Publish();
            };
            update.Tick+=delegate {Publish();if(!calibrating) status.Text=monitor.Status;};update.Start();Publish();
        }
        void ShowArea() {area.Text=options.Valid() ? "Bereich: "+options.X+", "+options.Y+" / "+options.Width+" x "+options.Height+" Pixel. Fenster: "+options.ClientWidth+" x "+options.ClientHeight : "Noch kein gueltiger Loot-Bereich aufgenommen.";}
        void Save() {if(persist) try {options.Save(root);} catch(Exception e) {log("Loot-Alarm konnte nicht gespeichert werden: "+e.Message);}}
        void Publish()
        {
            var choice=game();monitor.Publish(new LootAlertMonitor.Config {Enabled=options.Enabled && options.Valid() && !calibrating,Window=choice==null ? IntPtr.Zero : choice.Handle,Pid=choice==null ? 0 : choice.Pid,ClientWidth=options.ClientWidth,ClientHeight=options.ClientHeight,Area=new Rectangle(options.X,options.Y,options.Width,options.Height)});
        }
        void CaptureCorner(bool top)
        {
            if(calibrating) return;
            if(!canCalibrate()) {status.Text="Jagd zuerst mit F9 pausieren oder stoppen.";return;}
            var choice=game();if(choice==null || choice.Handle==IntPtr.Zero) {status.Text="Zuerst einen Spielclient auswaehlen.";return;}
            if(!top && !first.HasValue) {status.Text="Zuerst die obere linke Ecke aufnehmen.";return;}
            var host=FindForm();calibrating=true;Publish();
            log("Loot-Alarm: Maus innerhalb von 3 Sekunden "+(top ? "oben links" : "unten rechts")+" in den Loot-Textbereich bewegen.");
            EventHandler tick=null;tick=delegate {
                capture.Stop();capture.Tick-=tick;
                try {
                    if(Native.GetForegroundWindow()!=choice.Handle || !Native.Matches(choice.Handle,choice.Pid)) throw new InvalidOperationException("Gewaehlten Client in den Vordergrund bringen.");
                    var bounds=Native.Bounds(choice.Handle);var point=new Point(Cursor.Position.X-bounds.X,Cursor.Position.Y-bounds.Y);
                    if(!new Rectangle(Point.Empty,bounds.Size).Contains(point)) throw new InvalidOperationException("Maus liegt ausserhalb des Spielfensters.");
                    if(top) {first=point;firstSize=bounds.Size;firstPid=choice.Pid;area.Text="Oben links gespeichert: "+point.X+", "+point.Y+". Jetzt unten rechts aufnehmen.";}
                    else {
                        if(firstPid!=choice.Pid || firstSize!=bounds.Size) throw new InvalidOperationException("Client/Fenstergroesse geaendert. Beide Ecken neu aufnehmen.");
                        var next=new LootAlertOptions {Enabled=options.Enabled,X=first.Value.X,Y=first.Value.Y,Width=point.X-first.Value.X,Height=point.Y-first.Value.Y,ClientWidth=bounds.Width,ClientHeight=bounds.Height};
                        if(!next.Valid()) throw new InvalidOperationException("Bereich muss 80-2400 Pixel breit, 16-320 Pixel hoch und maximal 600000 Pixel gross sein.");
                        options=next;first=null;Save();ShowArea();log("Loot-Alarm: Textbereich gespeichert. Alarm einschalten; Loot-Tab sichtbar lassen.");
                    }
                }catch(Exception e) {status.Text=e.Message;log("Loot-Alarm-Aufnahme: "+e.Message);}
                finally {calibrating=false;Publish();if(host!=null && !host.IsDisposed) {host.Show();host.Activate();}}
            };
            capture.Tick+=tick;capture.Start();if(host!=null) host.Hide();
        }
        protected override void Dispose(bool disposing) {if(disposing) {update.Dispose();capture.Dispose();monitor.Dispose();}base.Dispose(disposing);}
    }
}
