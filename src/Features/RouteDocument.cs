using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using MoonSharp.Interpreter;

namespace LuaActions
{
    public sealed class RoutePoint
    {
        public int X { get; set; }
        public int Y { get; set; }
        public int Z { get; set; }
        public string Direction { get; set; }
        public int Radius { get; set; }
        public int? ToZ { get; set; }
        public int TimeoutMs { get; set; }
        public int ToolItemId { get; set; }
        internal static bool IsDiagonal(string value) { return value=="UP_LEFT" || value=="UP_RIGHT" || value=="DOWN_LEFT" || value=="DOWN_RIGHT"; }
        public string Type { get { return String.IsNullOrEmpty(Direction) ? (Radius>0?"Walk corridor":"Wegpunkt") : IsDiagonal(Direction) ? "Diagonalschritt" : Direction=="ROPE" ? "Rope up" : Direction=="F2" ? "Hoch per F2" : Direction=="RIGHT_CLICK_UP" ? "Hoch per Rechtsklick" : "Treppe"; } }
    }
    public sealed class RouteDocument
    {
        public const int MaximumPoints=500;
        public static string ConnectionIssue(IList<RoutePoint> points, out int row)
        {
            for (int i = 1; i < points.Count; i++)
            {
                int expected = points[i - 1].ToZ ?? points[i - 1].Z;
                if (points[i].Z != expected)
                {
                    row = i;
                    return "Nach Punkt " + i + " wird Etage " + expected + " erwartet; Punkt " + (i + 1) + " liegt auf Etage " + points[i].Z + ". Aufnahme-Client und Reihenfolge pruefen.";
                }
            }
            row = -1; return null;
        }
        public readonly List<RoutePoint> Points = new List<RoutePoint>();
        readonly string source;
        readonly int start, end;
        RouteDocument(string source, int start, int end) { this.source = source; this.start = start; this.end = end; }
        static int Coordinate(Table t, string key, int max)
        {
            var n = t.Get(key);
            if (n.Type != DataType.Number || n.Number < 0 || n.Number > max || n.Number != Math.Floor(n.Number)) throw new ArgumentException("Ungueltige Routenkoordinate: " + key);
            return (int)n.Number;
        }
        static RoutePoint Point(Table t)
        { return new RoutePoint { X = Coordinate(t, "x", 65534), Y = Coordinate(t, "y", 65534), Z = Coordinate(t, "z", 15), Direction = "", TimeoutMs = 3000 }; }
        // Accept literal data only. Never execute a profile to display its route.
        static int EndOfTable(string text, int start)
        {
            int depth = 0;
            var fields = new HashSet<string>(new[] { "x", "y", "z", "step", "transition", "key", "to", "toZ", "timeoutMs", "radius", "itemId" });
            for (int i = start; i < text.Length; i++)
            {
                char c = text[i];
                if (Char.IsWhiteSpace(c)) continue;
                if (c == '-' && i + 1 < text.Length && text[i + 1] == '-')
                { int newline = text.IndexOf('\n', i); if (newline < 0) break; i = newline; continue; }
                if (c == '\'' || c == '"')
                {
                    char quote = c; bool closed = false;
                    while (++i < text.Length) { if (text[i] == '\\') { i++; continue; } if (text[i] == quote) { closed = true; break; } }
                    if (!closed) throw new ArgumentException("Nicht abgeschlossener Text in der Route."); continue;
                }
                if (c == '{') { if (++depth > 8) throw new ArgumentException("Route ist zu tief verschachtelt."); continue; }
                if (c == '}') { if (--depth == 0) return i + 1; continue; }
                if (c == ',' || c == ';' || c == '=') continue;
                if (Char.IsDigit(c) || c == '-') { while (i + 1 < text.Length && Char.IsDigit(text[i + 1])) i++; continue; }
                if (Char.IsLetter(c))
                {
                    int at = i; while (i + 1 < text.Length && Char.IsLetterOrDigit(text[i + 1])) i++;
                    if (fields.Contains(text.Substring(at, i - at + 1))) continue;
                }
                throw new ArgumentException("Die Routen-UI unterstuetzt hier nur Koordinaten und Treppendaten. Dynamische Routen im Lua-Tab bearbeiten.");
            }
            throw new ArgumentException("route-Tabelle nicht abgeschlossen.");
        }
        public static RouteDocument Read(string source)
        {
            if (source.Length > 65536) throw new ArgumentException("Skript maximal 64 KiB.");
            var match = Regex.Match(source, @"(?m)^\s*route\s*=\s*\{");
            if (!match.Success) throw new ArgumentException("Kein Routenprofil geladen. Minotaur-Profil oeffnen.");
            int start = match.Index + match.Length - 1, end = EndOfTable(source, start);
            var result = new RouteDocument(source, start, end);
            var script = new Script(CoreModules.None);
            var table = script.DoString("return " + source.Substring(start, end - start)).Table;
            foreach (var pair in table.Pairs)
            {
                if (pair.Key.Type != DataType.Number || pair.Key.Number < 1 || pair.Key.Number > table.Length || pair.Key.Number != Math.Floor(pair.Key.Number)) throw new ArgumentException("Route muss eine fortlaufende Liste sein.");
            }
            for (int i = 1; i <= table.Length; i++)
            {
                var t = table.Get(i).Table; if (t == null) throw new ArgumentException("Routenpunkt muss eine Tabelle sein.");
                var p = Point(t);if(!t.Get("radius").IsNil())p.Radius=Coordinate(t,"radius",3); result.Points.Add(p);
                var step=t.Get("step");
                if(!step.IsNil()) {
                    if(step.Type!=DataType.String)throw new ArgumentException("Ungueltiger diagonaler Routenschritt.");
                    p.Direction=step.String;
                }
                var transition = t.Get("transition");
                if (!transition.IsNil())
                {
                    if(!step.IsNil())throw new ArgumentException("Ein Routenpunkt kann nicht gleichzeitig Schritt und Treppe sein.");
                    if (transition.Type != DataType.Table) throw new ArgumentException("Ungueltige Treppe.");
                    var tr = transition.Table; var key = tr.Get("key");
                    if (key.Type != DataType.String) throw new ArgumentException("Treppenrichtung fehlt.");
                    p.Direction = key.String;
                    if(!tr.Get("itemId").IsNil())p.ToolItemId=Coordinate(tr,"itemId",65535);
                    if (!tr.Get("timeoutMs").IsNil()) p.TimeoutMs = Coordinate(tr, "timeoutMs", 10000);
                    var to = tr.Get("to");
                    if (!to.IsNil())
                    {
                        if (to.Type != DataType.Table) throw new ArgumentException("Ungueltiges Treppenziel.");
                        // Old recorded landings become ordinary post-stair walking points.
                        var destination = Point(to.Table); p.ToZ = destination.Z; result.Points.Add(destination);
                    }
                    else p.ToZ = Coordinate(tr, "toZ", 15);
                }
                Validate(p);
            }
            return result;
        }
        static void Validate(RoutePoint p)
        {
            if (p.X < 0 || p.X > 65534 || p.Y < 0 || p.Y > 65534 || p.Z < 0 || p.Z > 15) throw new ArgumentException("Koordinaten ausserhalb der Karte.");
            if(p.Radius<0||p.Radius>3||(!String.IsNullOrEmpty(p.Direction)&&p.Radius!=0))throw new ArgumentException("Flexible radius must be 0-3 and actions must be exact.");
            if(p.Direction=="ROPE" ? p.ToolItemId<1||p.ToolItemId>65535 : p.ToolItemId!=0)throw new ArgumentException("Rope up needs a selected rope/tool item; item IDs apply only to rope actions.");
            if (String.IsNullOrEmpty(p.Direction)) { if (p.ToZ.HasValue) throw new ArgumentException("Zieletage nur bei einer Treppe angeben."); return; }
            if(RoutePoint.IsDiagonal(p.Direction)) {if(p.ToZ.HasValue)throw new ArgumentException("Ein Diagonalschritt hat keine Ziel-Etage.");return;}
            if (p.Direction != "UP" && p.Direction != "RIGHT" && p.Direction != "DOWN" && p.Direction != "LEFT" && p.Direction != "F2" && p.Direction != "RIGHT_CLICK_UP" && p.Direction != "ROPE") throw new ArgumentException("Ungueltige Treppenrichtung.");
            if (!p.ToZ.HasValue || p.ToZ < 0 || p.ToZ > 15 || Math.Abs(p.ToZ.Value - p.Z) != 1) throw new ArgumentException("Treppe muss genau eine Etage hoch oder runter fuehren.");
            if (p.Direction=="F2" && p.ToZ!=p.Z-1) throw new ArgumentException("F2 muss genau eine Etage hoch fuehren.");
            if (p.Direction=="RIGHT_CLICK_UP" && p.ToZ!=p.Z-1) throw new ArgumentException("Rechtsklick hoch muss genau eine Etage hoch fuehren.");
            if (p.Direction=="ROPE" && p.ToZ!=p.Z-1) throw new ArgumentException("Rope up must go up exactly one floor.");
            if (p.TimeoutMs < 500 || p.TimeoutMs > 10000) throw new ArgumentException("Treppen-Timeout muss 500-10000 ms sein.");
        }
        public string Write(IList<RoutePoint> points)
        {
            if (points.Count > MaximumPoints) throw new ArgumentException("Maximal "+MaximumPoints+" Routenpunkte.");
            var b = new StringBuilder("{\r\n");
            foreach (var p in points)
            {
                Validate(p);
                b.AppendFormat(CultureInfo.InvariantCulture, "        {{x={0}, y={1}, z={2}", p.X, p.Y, p.Z);
                if(p.Radius>0)b.AppendFormat(CultureInfo.InvariantCulture, ", radius={0}",p.Radius);
                if (RoutePoint.IsDiagonal(p.Direction)) b.AppendFormat(CultureInfo.InvariantCulture, ", step=\"{0}\"",p.Direction);
                else if (!String.IsNullOrEmpty(p.Direction)) {
                    b.AppendFormat(CultureInfo.InvariantCulture, ", transition={{key=\"{0}\", toZ={1}, timeoutMs={2}", p.Direction, p.ToZ, p.TimeoutMs);
                    if(p.Direction=="ROPE")b.AppendFormat(CultureInfo.InvariantCulture, ", itemId={0}",p.ToolItemId);
                    b.Append('}');
                }
                b.Append("},\r\n");
            }
            b.Append("        -- ROUTE END\r\n    }");
            string updated = source.Substring(0, start) + b + source.Substring(end);
            if (updated.Length > 65536) throw new ArgumentException("Skript maximal 64 KiB.");
            return updated;
        }
    }
}
