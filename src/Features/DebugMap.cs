using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using MoonSharp.Interpreter;

namespace LuaActions
{
    // Detached values only: no Lua tables or client readers cross to the UI.
    public sealed class MapPoint
    {
        public int X,Y,Z,Id;
        public string Name="",Status="",Instance="";
        public string Category="",Icon="";
        public bool Walkable,Stepable;
        public bool Learned;
        public double ObservedLoss;
        public string Key { get { return X+":"+Y+":"+Z; } }
    }
    public sealed class DebugMapFrame
    {
        static readonly MapPoint[] EmptyPoints=new MapPoint[0];
        public MapPoint Player,ActionTarget;
        public MapPoint[] Tiles=EmptyPoints,Monsters=EmptyPoints,Corpses=EmptyPoints,Pending=EmptyPoints,History=EmptyPoints,Route=EmptyPoints;
        public MapPoint[] Markers=EmptyPoints;
        public MapPoint[] Learning=EmptyPoints;
        public bool FullDetail=true;
        public int RouteIndex;
        public string Action;
        public string WaitReason="";
        public string MovementIntent="";
        public string LootOwner="",LootPhase="";
        public int Health,MaxHealth,Mana,TerrainTiles;
        public int RouteCacheHits,RouteCacheSuffixHits,RouteCacheMisses;
        public bool SelectedLootReady=true;
        public string SelectedLootBlockedReason="";
        public DateTime Received=DateTime.Now;
        static int N(Table t,string k) { var v=t.Get(k); return v.Type==DataType.Number ? (int)v.Number : 0; }
        static string S(Table t,string k) { var v=t.Get(k); return v.Type==DataType.String ? v.String : ""; }
        static bool B(Table t,string k) { var v=t.Get(k); return v.Type==DataType.Boolean && v.Boolean; }
        static MapPoint Point(Table t) { return new MapPoint { X=N(t,"x"),Y=N(t,"y"),Z=N(t,"z"),Id=N(t,"id"),Name=S(t,"name"),Instance=S(t,"instance") }; }
        static MapPoint[] ReadList(Table list,int cap,Func<Table,MapPoint> read)
        {
            var result=new List<MapPoint>();
            if (list!=null) foreach(var v in list.Values) { if(result.Count>=cap) break; if(v.Type==DataType.Table) { var p=read(v.Table); if(p!=null) result.Add(p); } }
            return result.ToArray();
        }
        public static DebugMapFrame Read(Table args) {return Read(args,true);}
        public static DebugMapFrame Read(Table args,bool fullDetail)
        {
            var w=args.Get(2).Table; var s=args.Get(3).Table; var p=args.Get(4).Table; var a=args.Get(5).Table;
            if(w==null || s==null || p==null || a==null || w.Get("player").Table==null) throw new ArgumentException("Debug map snapshot incomplete");
            double now=args.Get(6).Number;
            var f=new DebugMapFrame {FullDetail=fullDetail,Player=Point(w.Get("player").Table),RouteIndex=N(s,"index"),Action=S(a,"kind")+" "+S(a,"key") };
            f.WaitReason=S(a,"reason");f.MovementIntent=S(a,"intent");if(f.MovementIntent=="")f.MovementIntent=f.WaitReason;if(f.WaitReason=="")f.WaitReason=f.MovementIntent;f.TerrainTiles=N(s,"terrainCount");
            var graph=s.Get("terrainGraph").Table;if(graph!=null){f.RouteCacheHits=N(graph,"routeHits");f.RouteCacheSuffixHits=N(graph,"routeSuffixHits");f.RouteCacheMisses=N(graph,"routeMisses");}
            f.SelectedLootReady=w.Get("selectedLootReady").Type!=DataType.Boolean||B(w,"selectedLootReady");f.SelectedLootBlockedReason=S(w,"selectedLootBlockedReason");
            f.LootOwner=S(w,"lootOwner");f.LootPhase=S(w,"lootPhase");
            f.Health=N(w.Get("player").Table,"health");f.MaxHealth=N(w.Get("player").Table,"maxHealth");f.Mana=N(w.Get("player").Table,"mana");
            var actionCorpse=a.Get("corpse").Table;
            if(actionCorpse!=null) f.ActionTarget=Point(actionCorpse);
            else if(S(a,"kind")=="step") {
                var key=S(a,"key");
                f.ActionTarget=new MapPoint {X=f.Player.X+(key=="RIGHT"?1:key=="LEFT"?-1:0),Y=f.Player.Y+(key=="DOWN"?1:key=="UP"?-1:0),Z=f.Player.Z};
            }
            f.Markers=ReadList(s.Get("markers").Table,32,delegate(Table t) {
                var q=Point(t);q.Category=S(t,"kind");q.Icon=S(t,"icon");q.Name=S(t,"name");q.Status=S(t,"status");return q;
            });
            // Home, safety alarms and overlay markers need only detached
            // scalars and a bounded marker list. Hidden maps do not copy the
            // tile/item/route/corpse/learning graphs merely to discard them.
            if(!fullDetail)return f;
            f.Tiles=ReadList(w.Get("tiles").Table,512,delegate(Table t) {
                var q=Point(t); q.Walkable=B(t,"walkable"); q.Stepable=B(t,"stepable"); var names=new List<string>();
                var items=t.Get("items").Table;
                if(items!=null) foreach(var v in items.Values) if(v.Type==DataType.Table && names.Count<16) {
                    var i=v.Table; names.Add(N(i,"id")+ (B(i,"corpse") ? " corpse" : B(i,"container") ? " container" : "")+(B(i,"knownCorpse") ? " [known corpse]" : "")+(B(i,"dragTop") ? " [drag top]" : ""));
                }
                q.Status=String.Join(", ",names.ToArray());
                var blocks=s.Get("failedMoves").Table;
                var block=blocks==null ? null : blocks.Get(q.Key).Table;
                if(block!=null && block.Get("untilTime").Type==DataType.Number && block.Get("untilTime").Number>now) q.Status+="; movement retry cooldown";
                return q;
            });
            var loadedTiles=new HashSet<string>(); foreach(var tile in f.Tiles) loadedTiles.Add(tile.Key);
            f.Monsters=ReadList(w.Get("creatures").Table,256,delegate(Table t) {
                if(S(t,"kind")!="monster" || B(t,"removed") || N(t,"healthPercent")<=0) return null;
                var q=Point(t); q.Status="Monster "+N(t,"healthPercent")+"%"+(B(t,"novelMonster") || B(t,"lootPriority") ? " [special]" : "")+(N(t,"id")==N(w,"targetId") ? " [target]" : ""); return q;
            });
            f.Corpses=ReadList(s.Get("queue").Table,256,delegate(Table t) {
                var q=Point(t); q.Name=S(t,"targetName");
                q.Status=B(t,"looted") ? "Loot click sent; skin pending" : "Loot pending";
                if(B(t,"looted") && B(t,"lootVerified")) q.Status="Selected loot verified; skin pending";
                if(B(t,"lootPending")) q.Status="Reading/transferring selected loot; unverified";
                var lifecycle=t.Get("lifecycle");
                if(lifecycle.Type==DataType.Table)q.Status="Loot: "+S(lifecycle.Table,"loot")+"; Skin: "+S(lifecycle.Table,"skin")+" "+S(lifecycle.Table,"reason");
                if(B(t,"skinned") && lifecycle.Type!=DataType.Table) q.Status="Skin input sent";
                if(t.Get("missingSince").Type==DataType.Number) q.Status="Identity missing; rechecking";
                else if(t.Get("retryAt").Type==DataType.Number && t.Get("retryAt").Number>now) q.Status+="; retry cooldown";
                if(B(t,"stackReported")) q.Status+="; stacked / unverified";
                if(S(t,"stackBlockReason")!="") q.Status+="; stack blocker: "+S(t,"stackBlockReason");
                if(!loadedTiles.Contains(q.Key)) q.Status+="; outside snapshot";
                if(t.Get("routeDeferUntil").Type==DataType.Number && t.Get("routeDeferUntil").Number>now) q.Status+="; deferred, route released";
                var moving=s.Get("stackMove").Table;
                if(moving!=null && moving.Get("corpse").Table!=null && S(moving.Get("corpse").Table,"instance")==q.Instance) q.Status+="; drag awaiting confirmation";
                if(S(t,"debugReason")!="") q.Status+="; last deferral: "+S(t,"debugReason");
                if(S(t,"nativeBlockReason")!="")q.Status+="; input guard: "+S(t,"nativeBlockReason");
                if(S(t,"discovery")!="") q.Status+="; detected by "+S(t,"discovery");
                var ac=a.Get("corpse").Table;
                if(ac!=null && S(ac,"instance")==q.Instance) q.Status+="; planned "+S(a,"kind");
                return q;
            });
            f.Pending=ReadList(s.Get("pending").Table,128,delegate(Table t) { var target=t.Get("target").Table; if(target==null) return null; var q=Point(target); q.Status="Unconfirmed last monster position; not a detected corpse. "+S(t,"status"); return q; });
            f.History=ReadList(s.Get("debugHistory").Table,128,delegate(Table t) { var q=Point(t); q.Name=S(t,"targetName"); q.Status=S(t,"status"); return q; });
            f.Learning=ReadList(s.Get("learning").Table,512,delegate(Table t) {
                var q=Point(t);q.Learned=N(t,"n")>=6 && N(t,"visits")>=3;q.ObservedLoss=t.Get("loss").Number;
                q.Status="Learning: "+N(t,"n")+" samples / "+N(t,"visits")+" visits; net HP drop "+q.ObservedLoss.ToString("0.0")+"%/s; firing opportunity "+(t.Get("shots").Number*100).ToString("0")+"%; "+(q.Learned ? "eligible tie-break" : "collecting")+"; encounter "+S(t,"context");return q;
            });
            int index=0;
            f.Route=ReadList(p.Get("route").Table,RouteDocument.MaximumPoints,delegate(Table t) { var q=Point(t); q.Id=++index; var transition=t.Get("transition").Table; q.Status=transition==null ? "Waypoint" : "Transition "+S(transition,"key"); return q; });
            return f;
        }
    }
    public sealed class DebugMapPanel : UserControl
    {
        sealed class Surface : Panel { public Surface() { DoubleBuffered=true; ResizeRedraw=true; } }
        readonly Surface canvas=new Surface { Dock=DockStyle.Fill,BackColor=Color.FromArgb(18,23,30) };
        readonly Label state=new Label { Dock=DockStyle.Top,Height=54,Text="Waiting for a live Hunt snapshot." };
        readonly TextBox details=new TextBox { Dock=DockStyle.Bottom,Height=92,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical };
        readonly NumericUpDown floor=new NumericUpDown { Minimum=0,Maximum=15,Width=48 };
        readonly NumericUpDown zoom=new NumericUpDown { Minimum=8,Maximum=48,Value=24,Width=48 };
        readonly CheckBox follow=new CheckBox { Text="Follow player",Checked=true,AutoSize=true };
        readonly CheckBox freeze=new CheckBox { Text="Freeze view",AutoSize=true };
        readonly CheckBox learning=new CheckBox { Text="Lerndaten",Checked=true,AutoSize=true };
        readonly Queue<DebugMapFrame> trace=new Queue<DebugMapFrame>();
        readonly Dictionary<string,MapPoint> terrain=new Dictionary<string,MapPoint>();
        readonly List<string> terrainOrder=new List<string>();
        DebugMapFrame frame,pendingFull;
        double centerX,centerY;
        bool updating,dragging;
        Point dragStart;
        double dragX,dragY;
        MapPoint selected;
        string sessionState="Idle";
        // Read on the UI thread by the host; workers receive only the host's
        // published demand flag, never this control or its child controls.
        public bool WantsLiveDetails {get{return !IsDisposed&&Visible&&!freeze.Checked;}}
        public DebugMapPanel()
        {
            Dock=DockStyle.Fill;
            var bar=new FlowLayoutPanel { Dock=DockStyle.Top,Height=34 };
            bar.Controls.Add(follow); bar.Controls.Add(freeze);
            bar.Controls.Add(new Label { Text="Floor",AutoSize=true,Padding=new Padding(0,6,0,0) }); bar.Controls.Add(floor);
            bar.Controls.Add(new Label { Text="Zoom",AutoSize=true,Padding=new Padding(0,6,0,0) }); bar.Controls.Add(zoom);
            bar.Controls.Add(learning);learning.CheckedChanged+=delegate { InvalidateMap(); };
            var save=new Button {Text="Diagnose speichern",AutoSize=true};bar.Controls.Add(save);
            save.Click+=delegate {
                using(var dialog=new SaveFileDialog {Filter="Hunt diagnostics (*.json)|*.json",FileName="hunt-diagnostics-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".json"})if(dialog.ShowDialog(this)==DialogResult.OK) {
                    try {System.IO.File.WriteAllText(dialog.FileName,DiagnosticJson());details.Text="Diagnose gespeichert: "+dialog.FileName;}
                    catch(Exception e){details.Text="Diagnose: "+e.Message;}
                }
            };
            var legend=new Label { Dock=DockStyle.Bottom,Height=64,Text="Cyan: player   Red: monsters   Yellow: confirmed corpse / pending work   Green: history (see status)\nAmber terrain: physically passable object / normal path avoided. Dark terrain: solid obstacle.\nPurple ?: unconfirmed last monster position (no confirmed corpse). Blue: route. Click a tile for details.\nDiagnose speichern: last 240 full map snapshots; hidden-map summaries are omitted. Problem melden saves the hunt recorder." };
            Controls.Add(canvas); Controls.Add(details); Controls.Add(legend); Controls.Add(state); Controls.Add(bar);
            canvas.Paint+=Draw;
            zoom.ValueChanged+=delegate { InvalidateMap(); };
            floor.ValueChanged+=delegate { if(!updating) follow.Checked=false; InvalidateMap(); };
            follow.CheckedChanged+=delegate {if(Visible&&follow.Checked&&frame!=null)Center();InvalidateMap();};
            freeze.CheckedChanged+=delegate {if(Visible){if(!freeze.Checked)ApplyPending();Caption();Describe();InvalidateMap();}};
            VisibleChanged+=delegate {if(Visible){if(!freeze.Checked)ApplyPending();Caption();Describe();InvalidateMap();}};
            canvas.MouseDown+=delegate(object sender,MouseEventArgs e) { if(e.Button!=MouseButtons.Left) return; dragging=true; dragStart=e.Location; dragX=centerX; dragY=centerY; canvas.Capture=true; };
            canvas.MouseMove+=delegate(object sender,MouseEventArgs e) {
                if(!dragging) return;
                if(Math.Abs(e.X-dragStart.X)+Math.Abs(e.Y-dragStart.Y)>4) follow.Checked=false;
                centerX=dragX-(e.X-dragStart.X)/(double)zoom.Value; centerY=dragY-(e.Y-dragStart.Y)/(double)zoom.Value; InvalidateMap();
            };
            canvas.MouseUp+=delegate(object sender,MouseEventArgs e) {
                if(!dragging) return; dragging=false; canvas.Capture=false;
                if(Math.Abs(e.X-dragStart.X)+Math.Abs(e.Y-dragStart.Y)<5) {
                    selected=new MapPoint { X=(int)Math.Floor(centerX+(e.X-canvas.Width/2.0)/(double)zoom.Value+0.5),Y=(int)Math.Floor(centerY+(e.Y-canvas.Height/2.0)/(double)zoom.Value+0.5),Z=(int)floor.Value };
                    Describe(); InvalidateMap();
                }
            };
        }
        public void Reset()
        {
            frame=null;pendingFull=null;selected=null;terrain.Clear();terrainOrder.Clear();trace.Clear();details.Clear();freeze.Checked=false;
            state.Text="Waiting for a Hunt snapshot.";InvalidateMap();
        }
        public void SetSessionState(string value) {if(sessionState==value)return;sessionState=value;if(Visible)Caption();}
        void InvalidateMap(){if(Visible)canvas.Invalidate();}
        void Caption() { if(Visible&&frame!=null) state.Text=sessionState+" | snapshot "+frame.Received.ToString("HH:mm:ss.fff")+" | planned: "+frame.Action+" | waypoint "+frame.RouteIndex+" | corpses "+frame.Corpses.Length+"\n"+(String.IsNullOrEmpty(frame.LootOwner) ? "" : "Aktives Loot: "+frame.LootPhase+" | ")+(String.IsNullOrEmpty(frame.WaitReason) ? "" : "Wartegrund: "+frame.WaitReason)+"\n"+(freeze.Checked ? "Frozen inspection view. " : "")+"Terrain outside the latest snapshot is remembered, not live."; }
        void Center() { centerX=frame.Player.X; centerY=frame.Player.Y; updating=true; floor.Value=Math.Max(0,Math.Min(15,frame.Player.Z)); updating=false; }
        public void Apply(DebugMapFrame value)
        {
            // Summary publications must never replace a displayed full map or
            // turn absent detail arrays into an apparent empty world.
            if(value==null||!value.FullDetail)return;
            trace.Enqueue(value);while(trace.Count>240)trace.Dequeue();
            if(value.Player!=null)pendingFull=value;
            if(!Visible||freeze.Checked)return;
            ApplyPending();
        }
        void ApplyPending(){
            if(!Visible||freeze.Checked||pendingFull==null)return;
            var value=pendingFull;pendingFull=null;bool first=frame==null;frame=value;
            foreach(var t in value.Tiles) { if(!terrain.ContainsKey(t.Key)) terrainOrder.Add(t.Key); terrain[t.Key]=t; }
            while(terrainOrder.Count>8192) { terrain.Remove(terrainOrder[0]); terrainOrder.RemoveAt(0); }
            if(first||follow.Checked)Center();Caption();Describe();InvalidateMap();
        }
        RectangleF Rect(MapPoint p) { float size=(float)zoom.Value; return new RectangleF((float)(canvas.Width/2.0+(p.X-centerX)*size-size/2),(float)(canvas.Height/2.0+(p.Y-centerY)*size-size/2),size,size); }
        bool VisiblePoint(MapPoint p) { return p.Z==(int)floor.Value && Rect(p).IntersectsWith(canvas.ClientRectangle); }
        void Draw(object sender,PaintEventArgs e)
        {
            if(frame==null) { e.Graphics.DrawString("Start a Hunt to display its snapshots.\nThis map sends no gameplay input.",Font,Brushes.LightGray,20,20); return; }
            var loaded=new HashSet<string>(); foreach(var t in frame.Tiles) loaded.Add(t.Key);
            using(var open=new SolidBrush(Color.FromArgb(65,76,85))) using(var blocked=new SolidBrush(Color.FromArgb(34,40,48))) using(var old=new SolidBrush(Color.FromArgb(39,44,50))) using(var field=new SolidBrush(Color.FromArgb(94,69,37))) using(var grid=new Pen(Color.FromArgb(29,34,42))) {
                foreach(var t in terrain.Values) if(VisiblePoint(t)) { var r=Rect(t); e.Graphics.FillRectangle(!loaded.Contains(t.Key) ? old : t.Walkable ? open : t.Stepable ? field : blocked,r); e.Graphics.DrawRectangle(grid,r.X,r.Y,r.Width,r.Height); }
            }
            if(learning.Checked) foreach(var p in frame.Learning) if(VisiblePoint(p)) {
                var r=Rect(p);using(var pen=new Pen(!p.Learned ? Color.Gray : p.ObservedLoss>=2 ? Color.DarkOrange : Color.Teal,2)) e.Graphics.DrawRectangle(pen,r.X+3,r.Y+3,r.Width-6,r.Height-6);
            }
            using(var line=new Pen(Color.FromArgb(75,130,210),2)) {
                MapPoint previous=null;
                foreach(var p in frame.Route) {
                    if(previous!=null && previous.Z==p.Z && p.Z==(int)floor.Value) { var a=Rect(previous); var b=Rect(p); e.Graphics.DrawLine(line,a.X+a.Width/2,a.Y+a.Height/2,b.X+b.Width/2,b.Y+b.Height/2); }
                    previous=p;
                    if(!VisiblePoint(p)) continue;
                    var r=Rect(p); e.Graphics.DrawRectangle(p.Id==frame.RouteIndex ? Pens.White : Pens.CornflowerBlue,r.X+2,r.Y+2,r.Width-4,r.Height-4);
                    e.Graphics.DrawString(p.Id.ToString(),Font,Brushes.LightBlue,r.X,r.Y);
                }
            }
            DrawMarks(e.Graphics,frame.History,Color.MediumSeaGreen,false);
            foreach(var pending in frame.Pending)if(VisiblePoint(pending)) {
                bool confirmed=false;foreach(var c in frame.Corpses)if(c.Key==pending.Key){confirmed=true;break;}
                if(!confirmed){var r=Rect(pending);e.Graphics.DrawString("?",Font,Brushes.MediumPurple,r.X+r.Width/4,r.Y+r.Height/4);}
            }
            DrawMarks(e.Graphics,frame.Corpses,Color.Gold,false);
            DrawMarks(e.Graphics,frame.Monsters,Color.Tomato,true);
            DrawMarks(e.Graphics,new[]{frame.Player},Color.Cyan,true);
            foreach(var marker in frame.Markers) if(VisiblePoint(marker)) {
                var a=Rect(frame.Player); var b=Rect(marker);
                using(var pen=new Pen(marker.Category=="portal" ? Color.OrangeRed : Color.Gold,2)) {
                    pen.EndCap=System.Drawing.Drawing2D.LineCap.ArrowAnchor;
                    e.Graphics.DrawLine(pen,a.X+a.Width/2,a.Y+a.Height/2,b.X+b.Width/2,b.Y+b.Height/2);
                }
                var r=Rect(marker); using(var brush=new SolidBrush(marker.Category=="portal" ? Color.OrangeRed : Color.Gold)) e.Graphics.FillEllipse(brush,r.X+3,r.Y+3,r.Width-6,r.Height-6);
                if(!String.IsNullOrEmpty(marker.Icon)) TextRenderer.DrawText(e.Graphics,marker.Icon,Font,Rectangle.Round(r),Color.Black,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
            }
            if(frame.ActionTarget!=null && VisiblePoint(frame.ActionTarget) && frame.Player.Z==frame.ActionTarget.Z) {
                var a=Rect(frame.Player); var b=Rect(frame.ActionTarget);
                using(var pen=new Pen(Color.White,2)) { pen.EndCap=System.Drawing.Drawing2D.LineCap.ArrowAnchor; e.Graphics.DrawLine(pen,a.X+a.Width/2,a.Y+a.Height/2,b.X+b.Width/2,b.Y+b.Height/2); }
            }
            if(selected!=null && VisiblePoint(selected)) { var r=Rect(selected); e.Graphics.DrawRectangle(Pens.White,r.X,r.Y,r.Width,r.Height); }
        }
        void DrawMarks(Graphics g,MapPoint[] points,Color color,bool round)
        {
            using(var brush=new SolidBrush(color)) foreach(var p in points) if(VisiblePoint(p)) { var r=Rect(p); r.Inflate(-Math.Max(2,r.Width/4),-Math.Max(2,r.Height/4)); if(round) g.FillEllipse(brush,r); else g.FillRectangle(brush,r); }
        }
        public string DiagnosticJson() {
            var serializer=new System.Web.Script.Serialization.JavaScriptSerializer {MaxJsonLength=32*1024*1024};
            return serializer.Serialize(new {Version="0.25.36",State=sessionState,Limit=240,FullDetailOnly=true,Note="Only full map snapshots are retained here. Hidden-map summaries are not empty-world evidence.",Frames=trace.ToArray()});
        }
        void Describe()
        {
            if(!Visible||selected==null||frame==null)return;
            var lines=new List<string> { "Tile "+selected.Key };
            bool loaded=false; foreach(var t in frame.Tiles) if(t.Key==selected.Key) { loaded=true; break; }
            MapPoint tile; if(terrain.TryGetValue(selected.Key,out tile)) lines.Add((loaded ? "Snapshot: " : "Remembered (stale): ")+(tile.Walkable ? "Walkable" : tile.Stepable ? "Passable / path avoided" : "Blocked")+"; items: "+tile.Status);
            else lines.Add("Unknown terrain");
            foreach(var group in new[]{frame.Route,frame.Monsters,frame.Pending,frame.Corpses,frame.Markers,frame.History,frame.Learning}) foreach(var p in group) if(p.Key==selected.Key) lines.Add(p.Name+" #"+p.Id+" "+p.Instance+": "+p.Status);
            details.Text=String.Join(Environment.NewLine,lines.ToArray());
        }

#if TESTS
public static void Test(string root)
        {
            TestSummaryRead();
            var snapshot=TestBridge(root);
            using(var host=new Form { ClientSize=new Size(950,650) }) using(var panel=new DebugMapPanel()) {
                host.Controls.Add(panel); host.Show();
                var frame=snapshot;
                panel.Apply(frame); Application.DoEvents();
                panel.selected=frame.Corpses[0]; panel.Describe();
                if(!panel.details.Text.Contains("18202") || panel.terrain.Count!=165) throw new Exception("Debug map selection/snapshot failed");
                panel.selected=new MapPoint {X=104,Y=100,Z=7};panel.Describe();
                if(!panel.details.Text.Contains("Passable / path avoided")) throw new Exception("Debug map does not distinguish physically passable object terrain");
                panel.selected=frame.Learning[0];panel.Describe();
                if(!panel.details.Text.Contains("8 samples / 3 visits") || !panel.details.Text.Contains("eligible tie-break")) throw new Exception("Learning details missing");
                TestHiddenUpdates(panel,frame);
                panel.learning.Checked=false;panel.learning.Checked=true;
                panel.freeze.Checked=true; panel.Apply(new DebugMapFrame()); if(panel.frame!=frame) throw new Exception("Frozen map changed");
                if(!panel.state.Text.Contains("Frozen")) throw new Exception("Frozen map missing caption");
                for(int i=0;i<250;i++)panel.Apply(new DebugMapFrame {Action="decision-"+i,LootOwner="corpse-"+i,LootPhase="AwaitingTransfer"});
                var diagnostic=new System.Web.Script.Serialization.JavaScriptSerializer {MaxJsonLength=32*1024*1024}.DeserializeObject(panel.DiagnosticJson()) as Dictionary<string,object>;
                var frames=(object[])diagnostic["Frames"];
                if(frames.Length!=240 || ((Dictionary<string,object>)frames[0])["Action"].ToString()!="decision-10" || ((Dictionary<string,object>)frames[239])["LootOwner"].ToString()!="corpse-249" || panel.frame!=frame)throw new Exception("Bounded diagnostics lost loot state, retained too much history or changed frozen view");
                using(var bmp=new Bitmap(panel.Width,panel.Height)) { panel.DrawToBitmap(bmp,panel.ClientRectangle); bmp.Save(System.IO.Path.Combine(root,"debug-map-smoke.png")); }
                panel.freeze.Checked=false;
                var remembered=frame.Tiles; frame.Tiles=new MapPoint[0]; panel.Apply(frame); panel.Describe();
                if(!panel.details.Text.Contains("Remembered (stale)")) throw new Exception("Old map data appears live");
                frame.Tiles=remembered;
                panel.Reset(); if(panel.frame!=null || panel.terrain.Count!=0 || panel.trace.Count!=0) throw new Exception("Debug map session reset failed");
                host.Close();
            }
            Console.WriteLine("PASS: debug map rendering, tile selection, frozen view, bounded diagnosis export and session reset; no gameplay inputs");
        }
#endif

        static void TestHiddenUpdates(DebugMapPanel panel,DebugMapFrame original){
            var later=new DebugMapFrame {Player=new MapPoint {X=103,Y=100,Z=7},Action="later-full",Tiles=new[]{new MapPoint {X=110,Y=110,Z=7,Walkable=true}}};
            panel.Visible=false;Application.DoEvents();
            string caption=panel.state.Text,description=panel.details.Text;int terrainCount=panel.terrain.Count,invalidations=0;
            InvalidateEventHandler onInvalidated=delegate {invalidations++;};panel.canvas.Invalidated+=onInvalidated;
            panel.Apply(later);panel.SetSessionState("Paused / hidden last snapshot");
            if(panel.WantsLiveDetails||panel.frame!=original||panel.pendingFull!=later||panel.terrain.Count!=terrainCount||panel.state.Text!=caption||panel.details.Text!=description||invalidations!=0)throw new Exception("Hidden map work must retain the latest full frame without merging terrain, formatting controls or invalidating the canvas.");
            int traced=panel.trace.Count;
            panel.Apply(new DebugMapFrame {FullDetail=false,Player=new MapPoint {X=999,Y=999,Z=7},Action="summary"});
            if(panel.pendingFull!=later||panel.trace.Count!=traced)throw new Exception("A summary frame must not replace the pending full map or its diagnostic trace.");
            panel.canvas.Invalidated-=onInvalidated;panel.Visible=true;Application.DoEvents();
            if(!panel.WantsLiveDetails||panel.frame!=later||panel.pendingFull!=null||panel.terrain.Count!=terrainCount+1||!panel.state.Text.Contains("Paused / hidden"))throw new Exception("Showing the map must replay its latest full frame and current session caption.");
            panel.Apply(original);panel.freeze.Checked=true;panel.Apply(later);panel.Visible=false;panel.Visible=true;Application.DoEvents();
            if(panel.WantsLiveDetails||panel.frame!=original)throw new Exception("Returning to a frozen map must preserve its inspected frame.");
            panel.freeze.Checked=false;
            if(!panel.WantsLiveDetails||panel.frame!=later)throw new Exception("Unfreezing must adopt the most recent retained full snapshot.");
            panel.Apply(original);
            Console.WriteLine("PASS: hidden/frozen map defers terrain/UI work and summary frames cannot clear its full map; no gameplay inputs");
        }
        static string SummarySignature(DebugMapFrame value){
            return new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(new {value.Player,value.ActionTarget,value.Markers,value.RouteIndex,value.Action,value.WaitReason,value.MovementIntent,value.LootOwner,value.LootPhase,value.Health,value.MaxHealth,value.Mana,value.TerrainTiles,value.RouteCacheHits,value.RouteCacheSuffixHits,value.RouteCacheMisses,value.SelectedLootReady,value.SelectedLootBlockedReason});
        }
        static void TestSummaryRead(){
            var script=new Script(CoreModules.Preset_HardSandbox);
            var args=script.DoString(@"
local player={x=100,y=100,z=7,id=1,name='Fixture',health=300,maxHealth=786,mana=1800}
local corpse={x=101,y=100,z=7,id=18202,instance='body-1',targetName='Minotaur'}
local w={player=player,targetId=99,tiles={{x=100,y=100,z=7,walkable=true,stepable=true,items={{id=100,instance='ground'}}}},creatures={{x=102,y=100,z=7,id=99,name='Minotaur',kind='monster',healthPercent=65}},selectedLootReady=false,selectedLootBlockedReason='Destination bag identity changed',lootOwner='body-1',lootPhase='AwaitingTransfer'}
local s={index=3,terrainCount=3721,terrainGraph={routeHits=220,routeSuffixHits=174,routeMisses=15},queue={corpse},pending={{target={x=99,y=102,z=7,name='Skeleton'}}},debugHistory={{x=98,y=100,z=7,id=18190,status='Unverified'}},learning={{x=99,y=100,z=7,n=8,visits=3,loss=1.5,shots=0.5}},markers={}}
for i=1,40 do s.markers[i]={x=100+i,y=100,z=7,kind='special',icon='!',name='marker-'..i,status='unverified'} end
return {[2]=w,[3]=s,[4]={route={{x=97,y=98,z=7}}},[5]={kind='loot',corpse=corpse,intent='loot approach: 101:100:7'},[6]=1000}").Table;
            var full=DebugMapFrame.Read(args);var summary=DebugMapFrame.Read(args,false);
            if(!full.FullDetail||summary.FullDetail||full.Tiles.Length!=1||full.Monsters.Length!=1||full.Corpses.Length!=1||full.Pending.Length!=1||full.History.Length!=1||full.Route.Length!=1||full.Learning.Length!=1)throw new Exception("Legacy frame reads must retain complete details.");
            if(summary.Tiles.Length!=0||summary.Monsters.Length!=0||summary.Corpses.Length!=0||summary.Pending.Length!=0||summary.History.Length!=0||summary.Route.Length!=0||summary.Learning.Length!=0||summary.Markers.Length!=32||SummarySignature(summary)!=SummarySignature(full))throw new Exception("Summary frame must match Home/safety/cache/marker values without copying heavy map lists.");
            args.Get(2).Table.Get("player").Table.Set("x",DynValue.NewNumber(900));args.Get(3).Table.Get("markers").Table.Get(1).Table.Set("name",DynValue.NewString("changed"));
            if(summary.Player.X!=100||summary.Markers[0].Name!="marker-1"||full.Markers[0].Name!="marker-1")throw new Exception("Summary scalars and marker copies must remain detached from Lua.");
            var action=args.Get(5).Table;action.Set("kind",DynValue.NewString("step"));action.Set("key",DynValue.NewString("RIGHT"));action.Set("corpse",DynValue.Nil);action.Set("reason",DynValue.NewString("navigation wait"));action.Set("intent",DynValue.NewString(""));
            if(SummarySignature(DebugMapFrame.Read(args,false))!=SummarySignature(DebugMapFrame.Read(args)))throw new Exception("Summary/full action target and movement/wait fallbacks diverged.");
            Console.WriteLine("PASS: summary/full debug frames match scalars, safety, cache, intent and detached bounded markers; heavy lists omitted in summaries");
        }
        static DebugMapFrame TestBridge(string root)
        {
            const string source=@"
local w={player={x=100,y=100,z=7},targetId=99,tiles={},creatures={
 {x=102,y=100,z=7,id=99,name='Corrupted Minotaur',kind='monster',healthPercent=65,novelMonster=true},
 {x=103,y=101,z=7,id=98,kind='monster',healthPercent=0}}}
for x=93,107 do for y=95,105 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=x~=104 and x~=105,stepable=x~=105,items={(x==104 and y==100) and {id=24021,instance='portal-1'} or {}}} end end
local c={x=101,y=101,z=7,id=18202,instance='body-1',targetName='Corrupted Minotaur',retryAt=2000,expires=10000,lootPriority=true,lootAlertItems='evil potion, reward token x2',debugReason='tile occupied by a creature'}
local s={index=2,queue={c},pending={{target={x=99,y=102,z=7,name='Pirate Skeleton'}}},debugHistory={
 {x=98,y=100,z=7,id=18190,targetName='Pirate Buccaneer',status='Loot click sent (unverified)'}}}
local p={route={{x=97,y=98,z=7},{x=103,y=98,z=7},{x=103,y=103,z=7}}}
s.learning={test={x=99,y=100,z=7,n=8,visits=3,loss=1.5,shots=0.5,context='6/3/1/Pirate'}}
p={route={{x=97,y=98,z=7},{x=103,y=98,z=7},{x=103,y=103,z=7}},escapePortalMonsters=true}
Hunt.debugMarkers(p,s,w,1000)
c.looted=true
Hunt.debugMarkers(p,s,w,1001)
World.debug(w,s,p,{kind='step',key='RIGHT'},1000)
s.learning.test.n=999
w.player.x=900
c.debugReason='changed after publish'
bot.log('after snapshot')
";
            var sink=new PreviewSink(); DebugMapFrame result=null; var logs=new List<string>();
            new Runner(sink,logs.Add,new CaveConfig(),null,Runner.LoadHuntLibrary(root),null,null,null,delegate(DebugMapFrame f) { result=f; }).Run(source,System.Threading.CancellationToken.None);
            if(result==null || result.Learning.Length!=1 || !result.Learning[0].Status.Contains("8 samples")) throw new Exception("Learning debug snapshot shared mutable data");
            // The special corpse alert remains after the gold-only click, so
            // this fixture has portal + corpse alert + living special target.
            if(result==null || result.Player.X!=100 || result.Tiles.Length!=165 || result.Monsters.Length!=1 || !result.Monsters[0].Status.Contains("[special]") || !result.Monsters[0].Status.Contains("[target]") || result.Markers.Length!=3 || result.Markers[0].Category!="portal" || result.Markers[1].Category!="special" || result.Markers[1].Name!="Corrupted Minotaur" || !result.Markers[1].Status.Contains("evil potion") || result.RouteIndex!=2 || result.Route[1].Id!=2 || result.ActionTarget.X!=101 || result.Corpses[0].Status.Contains("changed after publish") || !result.Corpses[0].Status.Contains("tile occupied") || !result.Corpses[0].Status.Contains("cooldown") || !result.History[0].Status.Contains("unverified")) throw new Exception("Debug snapshot bridge lost or shared data");
            DebugMapFrame waitSnapshot=null;
            new Runner(sink,logs.Add,new CaveConfig(),null,Runner.LoadHuntLibrary(root),null,null,null,delegate(DebugMapFrame f) { waitSnapshot=f; }).Run(source.Replace("{kind='step',key='RIGHT'}","{kind='wait',ms=100,reason='loot-before-route: corpse blocked or retry timer'}"),System.Threading.CancellationToken.None);
            if(waitSnapshot==null || waitSnapshot.WaitReason!="loot-before-route: corpse blocked or retry timer") throw new Exception("Debug map wait reason missing");
            logs.Clear();
            new Runner(sink,logs.Add,new CaveConfig(),null,Runner.LoadHuntLibrary(root),null,null,null,delegate(DebugMapFrame f) { throw new Exception("Test visualizer failure"); }).Run(source,System.Threading.CancellationToken.None);
            if(!logs.Contains("after snapshot") || !logs.Exists(delegate(string line) { return line.Contains("Debug map unavailable"); }) || sink.Keys!=0 || sink.Clicks!=0) throw new Exception("Debug failure interrupted script or emitted input");
            Console.WriteLine("PASS: debug snapshots are detached, preserve corpse status, and visualization errors do not stop Lua; no client connection or gameplay inputs");
            return waitSnapshot;
        }
    }
}
