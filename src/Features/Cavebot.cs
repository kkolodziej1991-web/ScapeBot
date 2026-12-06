using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Web.Script.Serialization;

namespace LuaActions
{
    public sealed class Area
    {
        public int X, Y, Width, Height;
        public Area() { }
        public Area(Rectangle r) { X = r.X; Y = r.Y; Width = r.Width; Height = r.Height; }
        public Rectangle Rect() { return new Rectangle(X, Y, Width, Height); }
    }
    public sealed class Raster
    {
        public int Width, Height;
        public int[] Data;
        public Raster() { }
        public Raster(Bitmap bitmap)
        {
            Width = bitmap.Width; Height = bitmap.Height; Data = new int[Width * Height];
            using (var copy = bitmap.Clone(new Rectangle(0, 0, Width, Height), PixelFormat.Format32bppArgb))
            {
                var bits = copy.LockBits(new Rectangle(0, 0, Width, Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                try { for (int y = 0; y < Height; y++) Marshal.Copy(IntPtr.Add(bits.Scan0, y * bits.Stride), Data, y * Width, Width); }
                finally { copy.UnlockBits(bits); }
            }
        }
        public bool Valid(int w, int h) { return Width == w && Height == h && Data != null && Data.Length == w * h; }
        public int At(int x, int y) { return Data[y * Width + x]; }
        public Raster Crop(Rectangle r)
        {
            if (!new Rectangle(0, 0, Width, Height).Contains(r)) throw new ArgumentException("Bildausschnitt ausserhalb des Fensters.");
            var result = new Raster { Width = r.Width, Height = r.Height, Data = new int[r.Width * r.Height] };
            for (int y = 0; y < r.Height; y++) Array.Copy(Data, (r.Y + y) * Width + r.X, result.Data, y * r.Width, r.Width);
            return result;
        }
    }
    public sealed class Waypoint
    {
        public string Name;
        public Raster Image;
        public override string ToString() { return Name; }
    }
    public sealed class CaveConfig
    {
        public int Version = 1, ClientWidth, ClientHeight, CrossX = -1, CrossY = -1;
        public Area Map = new Area(), Battle = new Area();
        public Raster EmptyBattle;
        public List<Waypoint> Route = new List<Waypoint>();
        public string AttackKey = "SPACE";
        public void Validate(bool ready)
        {
            if (Version != 1 || Map == null || Battle == null || Route == null || Route.Count > 200) throw new ArgumentException("Ungueltige Cavebot-Konfiguration.");
            Native.ParseKey(AttackKey);
            if (!ready) return;
            var client = new Rectangle(0, 0, ClientWidth, ClientHeight);
            if (Map.Width < 40 || Map.Height < 40 || Map.Width > 500 || Map.Height > 500 || !client.Contains(Map.Rect())) throw new ArgumentException("Minimap zuerst kalibrieren (40 bis 500 Pixel je Seite).");
            if (!Map.Rect().Contains(new Rectangle(CrossX - 12, CrossY - 12, 25, 25))) throw new ArgumentException("Spieler-Kreuz auf der Minimap markieren.");
            if (Battle.Width < 50 || Battle.Height < 20 || Battle.Width > 500 || Battle.Height > 1000 || !client.Contains(Battle.Rect()) || Map.Rect().IntersectsWith(Battle.Rect())) throw new ArgumentException("Battle-Inhalt zuerst kalibrieren.");
            if (EmptyBattle == null || !EmptyBattle.Valid(Battle.Width, Battle.Height)) throw new ArgumentException("Leere Battleliste als Referenz aufnehmen.");
            if (Route.Count == 0) throw new ArgumentException("Mindestens einen Wegpunkt aufnehmen.");
            foreach (var point in Route) if (point == null || point.Image == null || !point.Image.Valid(25, 25)) throw new ArgumentException("Ungueltiges Wegpunktbild.");
        }
        static JavaScriptSerializer Json() { return new JavaScriptSerializer { MaxJsonLength = 16000000 }; }
        public static CaveConfig Load(string root)
        {
            string path = Path.Combine(root, "cavebot.json");
            var config = File.Exists(path) ? Json().Deserialize<CaveConfig>(File.ReadAllText(path)) : new CaveConfig();
            if (config == null) throw new ArgumentException("Leere Cavebot-Konfiguration.");
            config.Validate(false); return config;
        }
        public CaveConfig Copy() { return Json().Deserialize<CaveConfig>(Json().Serialize(this)); }
        public void Save(string root)
        {
            Validate(false); string path = Path.Combine(root, "cavebot.json"), temp = path + ".tmp";
            File.WriteAllText(temp, Json().Serialize(this));
            if (File.Exists(path)) File.Replace(temp, path, path + ".bak"); else File.Move(temp, path);
        }
    }
    public enum BattleState { Empty, Occupied, Unknown }
    public sealed class MapMatch
    {
        public bool Found;
        public Point Center;
        public double Score, Margin;
    }
    public sealed class HuntFrame
    {
        public BattleState Battle;
        public bool Targeted;
        public MapMatch Match;
        public double Difference;
    }
    public static class CaveVision
    {
        public static bool HasCross(Raster map, Point point)
        {
            if (point.X < 5 || point.Y < 5 || point.X >= map.Width - 5 || point.Y >= map.Height - 5) return false;
            int horizontal = 0, vertical = 0;
            for (int i = -5; i <= 5; i++)
            {
                int h = map.At(point.X + i, point.Y), v = map.At(point.X, point.Y + i);
                if (R(h) >= 210 && G(h) >= 210 && B(h) >= 210) horizontal++;
                if (R(v) >= 210 && G(v) >= 210 && B(v) >= 210) vertical++;
            }
            return horizontal >= 4 && vertical >= 4;
        }
        static int R(int c) { return (c >> 16) & 255; }
        static int G(int c) { return (c >> 8) & 255; }
        static int B(int c) { return c & 255; }
        static int Delta(int a, int b) { return Math.Abs(R(a) - R(b)) + Math.Abs(G(a) - G(b)) + Math.Abs(B(a) - B(b)); }
        static bool Red(int c) { return R(c) >= 90 && G(c) < R(c) * .4 && B(c) < R(c) * .5; }
        static bool Health(int c)
        {
            int r = R(c), g = G(c), b = B(c);
            return (g >= 100 && g > r + 40 && g > b + 35) || (r >= 145 && g >= 95 && b <= 105 && r >= g - 20 && r <= g + 115) || (r >= 90 && g <= 90 && b <= 90 && r >= g + 45 && r >= b + 35);
        }
        public static HuntFrame Battle(Raster current, Raster empty)
        {
            if (!empty.Valid(current.Width, current.Height)) throw new ArgumentException("Battle-Bildgroesse geaendert.");
            int changed = 0, sampled = 0; bool bars = false, target = false;
            for (int y = 0; y < current.Height; y++)
            {
                int run = 0;
                for (int x = 0; x < current.Width; x++)
                {
                    int c = current.At(x, y);
                    if (x % 2 == 0 && y % 2 == 0) { sampled++; if (Delta(c, empty.At(x, y)) > 90) changed++; }
                    run = x >= 30 && Health(c) ? run + 1 : 0;
                    if (run >= 12) bars = true;
                    if (x < 38 && x + 9 < current.Width && y + 9 < current.Height && Red(c))
                    {
                        int h = 0, v = 0;
                        for (int n = 0; n < 10; n++) { if (Red(current.At(x + n, y))) h++; if (Red(current.At(x, y + n))) v++; }
                        if (h >= 8 && v >= 8) target = true;
                    }
                }
            }
            double difference = (double)changed / Math.Max(1, sampled);
            return new HuntFrame { Battle = bars || target ? BattleState.Occupied : difference <= .015 ? BattleState.Empty : BattleState.Unknown, Targeted = target, Difference = difference };
        }
        static bool Mask(int x, int y) { return Math.Abs(x - 12) <= 5 && Math.Abs(y - 12) <= 5; }
        static double Score(Raster scene, Raster template, int left, int top, Point cross, int stride)
        {
            int count = 0, error = 0;
            for (int y = 0; y < 25; y += stride) for (int x = 0; x < 25; x += stride)
            {
                if (Mask(x, y) || (Math.Abs(left + x - cross.X) <= 5 && Math.Abs(top + y - cross.Y) <= 5)) continue;
                count++; error += Delta(scene.At(left + x, top + y), template.At(x, y));
            }
            return count < 15 ? 0 : 1.0 - error / (count * 765.0);
        }
        public static MapMatch Find(Raster map, Raster template, Point cross, CancellationToken token)
        {
            var hits = new List<MapMatch>();
            for (int y = 0; y <= map.Height - 25; y++)
            {
                token.ThrowIfCancellationRequested();
                for (int x = 0; x <= map.Width - 25; x++)
                {
                    if (Score(map, template, x, y, cross, 4) < .93) continue;
                    double score = Score(map, template, x, y, cross, 1);
                    if (score >= .95) hits.Add(new MapMatch { Center = new Point(x + 12, y + 12), Score = score });
                }
            }
            hits.Sort(delegate(MapMatch a, MapMatch b) { return b.Score.CompareTo(a.Score); });
            if (hits.Count == 0) return new MapMatch();
            var best = hits[0]; double second = 0;
            foreach (var hit in hits) if (Math.Abs(hit.Center.X - best.Center.X) > 4 || Math.Abs(hit.Center.Y - best.Center.Y) > 4) { second = hit.Score; break; }
            best.Margin = best.Score - second; best.Found = best.Score >= .965 && best.Margin >= .008; return best;
        }
    }
    public enum HuntAction { None, Attack, HaltWalk, Walk, Reached }
    public sealed class HuntDecision
    {
        public HuntAction Action;
        public Point Point;
        public string Status;
    }
    // One deterministic decision per fresh image; timing does not assert arrival.
    public sealed class HuntState
    {
        bool combat, walking;
        long last = -1, unknown = -1, missing = -1, battleStart, lastAttack = -10000, lastWalk = -10000, clearSince = -1;
        long travel;
        int arrived;
        public HuntDecision Step(HuntFrame frame, Point cross, long now)
        {
            long dt = last < 0 ? 0 : Math.Max(0, now - last); last = now;
            if (frame.Battle == BattleState.Unknown)
            {
                arrived = 0; clearSince = -1;
                if (unknown < 0) unknown = now;
                if (now - unknown > 2000) throw new InvalidOperationException("Battleliste unklar. Kalibrierung/Ansicht pruefen.");
                var action = walking ? HuntAction.HaltWalk : HuntAction.None; walking = false;
                return new HuntDecision { Action = action, Status = "Battleliste unklar; warte" };
            }
            unknown = -1;
            if (frame.Battle == BattleState.Occupied)
            {
                arrived = 0; clearSince = -1; missing = -1;
                if (!combat) { combat = true; battleStart = now; }
                if (now - battleStart > 90000) throw new InvalidOperationException("Kampf nach 90 Sekunden nicht beendet.");
                if (walking) { walking = false; return new HuntDecision { Action = HuntAction.HaltWalk, Status = "Gegner erkannt; Lauf abbrechen" }; }
                if (!frame.Targeted && now - lastAttack >= 1200) { lastAttack = now; return new HuntDecision { Action = HuntAction.Attack, Status = "Gegner anvisieren" }; }
                return new HuntDecision { Status = "Kampf; Route pausiert" };
            }
            if (clearSince < 0) clearSince = now;
            if (now - clearSince < 600) return new HuntDecision { Status = "Battleliste leer; bestaetige" };
            combat = false; travel += dt;
            if (travel > 30000) throw new InvalidOperationException("Wegpunkt nach 30 Sekunden Laufzeit nicht erreicht.");
            if (frame.Match == null || !frame.Match.Found)
            {
                arrived = 0;
                if (missing < 0) missing = now;
                if (now - missing > 5000) throw new InvalidOperationException("Wegpunkt fehlt oder ist mehrdeutig. Naeheren/eindeutigeren Punkt aufnehmen.");
                var action = walking ? HuntAction.HaltWalk : HuntAction.None; walking = false;
                return new HuntDecision { Action = action, Status = "Wegpunkt nicht eindeutig sichtbar" };
            }
            missing = -1;
            if (Math.Abs(frame.Match.Center.X - cross.X) <= 2 && Math.Abs(frame.Match.Center.Y - cross.Y) <= 2)
            {
                arrived++;
                if (arrived >= 3) return new HuntDecision { Action = HuntAction.Reached, Status = "Wegpunkt erreicht" };
                return new HuntDecision { Status = "Ankunft bestaetigen" };
            }
            arrived = 0;
            if (now - lastWalk >= 1500) { lastWalk = now; walking = true; return new HuntDecision { Action = HuntAction.Walk, Point = frame.Match.Center, Status = "Zum Wegpunkt laufen" }; }
            return new HuntDecision { Status = "Unterwegs" };
        }
    }
    public sealed class CaveSession
    {
        readonly CaveConfig config;
        readonly IActionSink sink;
        readonly Action<string> log;
        public CaveSession(CaveConfig config, IActionSink sink, Action<string> log) { this.config = config; this.sink = sink; this.log = log; }
        public int Count { get { return config.Route.Count; } }
        public void WalkTo(int index, CancellationToken token)
        {
            config.Validate(true);
            if (index < 1 || index > Count) throw new ArgumentException("Wegpunktnummer ausserhalb der Route.");
            var point = config.Route[index - 1];
            var live = sink as LiveSink;
            if (sink is DataOnlySink) throw new InvalidOperationException("DATEN-Modus kann keine Wegpunkte anlaufen.");
            if (live == null) { log("TEST: Wegpunkt " + index + " / " + point.Name + " (Ankunft simuliert)"); return; }
            if (live.ClientSize != new Size(config.ClientWidth, config.ClientHeight)) throw new InvalidOperationException("Fenstergroesse passt nicht zur Cavebot-Kalibrierung.");
            var state = new HuntState(); var clock = Stopwatch.StartNew(); string previous = "";
            Point cross = new Point(config.CrossX - config.Map.X, config.CrossY - config.Map.Y);
            bool moved = false;
            try
            {
                while (true)
                {
                    token.ThrowIfCancellationRequested(); sink.Check();
                    long captured = clock.ElapsedMilliseconds;
                    Raster map, battle;
                    using (var bmp = live.Capture(config.Map.Rect())) map = new Raster(bmp);
                    using (var bmp = live.Capture(config.Battle.Rect())) battle = new Raster(bmp);
                    if (!CaveVision.HasCross(map, cross)) throw new InvalidOperationException("Spieler-Kreuz nicht an der kalibrierten Position; Minimap zentrieren.");
                    var frame = CaveVision.Battle(battle, config.EmptyBattle);
                    if (frame.Battle == BattleState.Empty) frame.Match = CaveVision.Find(map, point.Image, cross, token);
                    sink.Check(); token.ThrowIfCancellationRequested();
                    if (clock.ElapsedMilliseconds - captured > 300) throw new InvalidOperationException("Bilderkennung zu langsam (>300 ms); Minimap-Ausschnitt verkleinern.");
                    var decision = state.Step(frame, cross, clock.ElapsedMilliseconds);
                    string message = "WP " + index + "/" + Count + ": " + decision.Status;
                    if (previous != message) { log(message); previous = message; }
                    switch (decision.Action)
                    {
                        case HuntAction.Reached: return;
                        case HuntAction.Attack: sink.Key(config.AttackKey, 35, token); break;
                        case HuntAction.HaltWalk: sink.Key("ESC", 35, token); moved = false; break;
                        case HuntAction.Walk: sink.Click(config.Map.X + decision.Point.X, config.Map.Y + decision.Point.Y, "left", token); moved = true; break;
                    }
                    if (token.WaitHandle.WaitOne(100)) token.ThrowIfCancellationRequested();
                }
            }
            finally { if (moved && !live.TryCancelWalk()) log("Laufabbruch nicht moeglich: Spielfokus/Geometrie pruefen und bei Bedarf selbst Esc druecken."); }
        }
    }
}
