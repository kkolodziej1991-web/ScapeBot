using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace LuaActions
{
    // Offline planner only. No game inputs, no hooks in the hunting decision loop.
    public sealed class PlannerSpawn { public int x, y, z; public string Name; }
    public sealed class PlannerSpawnFile { public PlannerCreature creature; public PlannerSpawn[] spawns; }
    public sealed class PlannerCreature { public string name; }
    public sealed class PlannerFloor : IDisposable
    {
        public const int OriginX=31572, OriginY=30860, MapWidth=2573, MapHeight=2375;
        public int Z;
        public Bitmap Image;
        public void Dispose() { if(Image!=null) Image.Dispose(); }
        public static bool SuggestedGround(Color c)
        {
            // Deliberately conservative, versioned website palette. Colour is not collision data.
            int rgb=c.ToArgb() & 0xffffff;
            return c.A==255 && (rgb==0x999999 || rgb==0xcccccc || rgb==0xffcc99 || rgb==0x996633);
        }
        public Color ColorAt(int x,int y) { return Image.GetPixel(x-OriginX,y-OriginY); }
    }
    public static class PlannerSource
    {
        public static string[] Slugs(string text)
        {
            var result=new List<string>();
            foreach(string value in (text ?? "").Split(new[]{',',';'},StringSplitOptions.RemoveEmptyEntries)) {
                string slug=Regex.Replace(value.Trim().ToLowerInvariant(),@"\s+","-");
                if(!Regex.IsMatch(slug,@"\A[a-z0-9][a-z0-9-]{0,63}\z")) throw new ArgumentException("Monsternamen mit Komma trennen, keine URLs eingeben.");
                if(!result.Contains(slug)) result.Add(slug);
            }
            if(result.Count==0 || result.Count>8) throw new ArgumentException("Bitte 1 bis 8 Monstertypen angeben.");
            return result.ToArray();
        }
        public static List<PlannerSpawn> ParseSpawns(string json)
        {
            if(json==null || json.Length>4000000) throw new InvalidDataException("Spawn-Daten zu gross.");
            var data=new JavaScriptSerializer { MaxJsonLength=4000000 }.Deserialize<PlannerSpawnFile>(json);
            if(data==null || data.creature==null || String.IsNullOrEmpty(data.creature.name) || data.spawns==null || data.spawns.Length>20000) throw new InvalidDataException("Unbekanntes Spawn-Datenformat.");
            foreach(var p in data.spawns) {
                if(p==null || p.x<0 || p.x>65534 || p.y<0 || p.y>65534 || p.z<0 || p.z>15) throw new InvalidDataException("Ungueltige Spawn-Koordinaten.");
                p.Name=data.creature.name;
            }
            return data.spawns.ToList();
        }
        public static byte[] Fetch(string url,CancellationToken token)
        {
            var uri=new Uri(url);
            if(uri.Scheme!="https" || (uri.Host!="tibiascape.com" && uri.Host!="cdn.tibiascape.com")) throw new ArgumentException("Unbekannte Kartenquelle.");
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var request=(HttpWebRequest)WebRequest.Create(uri);
            request.Timeout=15000; request.ReadWriteTimeout=15000; request.AllowAutoRedirect=false;
            request.UserAgent="LuaActions-ExperimentalRoutePlanner/0.23";
            using(token.Register(delegate { request.Abort(); }))
            using(var response=(HttpWebResponse)request.GetResponse()) {
                if(response.StatusCode!=HttpStatusCode.OK) throw new IOException("Kartenquelle: HTTP "+(int)response.StatusCode);
                using(var input=response.GetResponseStream()) using(var buffer=new MemoryStream()) {
                    byte[] chunk=new byte[16384]; int read;
                    while((read=input.Read(chunk,0,chunk.Length))>0) {
                        token.ThrowIfCancellationRequested(); if(buffer.Length+read>8000000) throw new InvalidDataException("Kartendownload zu gross.");
                        buffer.Write(chunk,0,read);
                    }
                    return buffer.ToArray();
                }
            }
        }
        static byte[] Cached(string root,string name,string url,bool refresh,CancellationToken token)
        {
            string folder=Path.Combine(root,"route-planner-cache-v1"); Directory.CreateDirectory(folder);
            string file=Path.Combine(folder,name);
            if(!refresh && File.Exists(file) && new FileInfo(file).Length<=8000000) return File.ReadAllBytes(file);
            byte[] bytes=Fetch(url,token); token.ThrowIfCancellationRequested();
            // Validate before replacing a usable cache. No scripts from the website are executed.
            if(name.EndsWith(".png",StringComparison.Ordinal)) { using(var image=DecodeFloor(bytes,0)) { } }
            else ParseSpawns(Encoding.UTF8.GetString(bytes));
            string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
            File.WriteAllBytes(temp,bytes);
            if(File.Exists(file)) File.Replace(temp,file,null); else File.Move(temp,file);
            return bytes;
        }
        public static PlannerFloor DecodeFloor(byte[] bytes,int z)
        {
            using(var stream=new MemoryStream(bytes)) using(var image=new Bitmap(stream)) {
                if(image.Width!=PlannerFloor.MapWidth || image.Height!=PlannerFloor.MapHeight) throw new InvalidDataException("Kartenformat geaendert; Koordinatenzuordnung muss geprueft werden.");
                return new PlannerFloor { Z=z, Image=new Bitmap(image) };
            }
        }
        public static PlannerFloor Floor(string root,int z,bool refresh,CancellationToken token)
        {
            if(z<0 || z>15) throw new ArgumentOutOfRangeException("z");
            return DecodeFloor(Cached(root,"floor-"+z+".png","https://cdn.tibiascape.com/images/minimap/minimap-"+z+".png",refresh,token),z);
        }
        public static List<PlannerSpawn> Spawns(string root,string text,bool refresh,CancellationToken token)
        {
            var all=new List<PlannerSpawn>();
            foreach(var slug in Slugs(text)) { token.ThrowIfCancellationRequested(); all.AddRange(ParseSpawns(Encoding.UTF8.GetString(Cached(root,slug+".json","https://tibiascape.com/api/minimap/creatures/"+slug+"/spawns",refresh,token)))); }
            return all;
        }
    }
    public sealed class PlannerGrid
    {
        public Rectangle Area;
        public int Z;
        public bool[] Ground;
        public int Index(int x,int y) { return Area.Contains(x,y) ? (y-Area.Y)*Area.Width+x-Area.X : -1; }
        public Point Point(int index) { return new Point(Area.X+index%Area.Width,Area.Y+index/Area.Width); }
        public bool Open(int index) { return index>=0 && index<Ground.Length && Ground[index]; }
        public static PlannerGrid FromFloor(PlannerFloor floor,Rectangle area,IDictionary<string,bool> observations)
        {
            var g=new PlannerGrid { Z=floor.Z,Area=area,Ground=new bool[area.Width*area.Height] };
            lock(floor.Image) for(int i=0;i<g.Ground.Length;i++) {
                    var p=g.Point(i); bool observed;
                    var color=floor.ColorAt(p.X,p.Y);
                    g.Ground[i]=(color.ToArgb() & 0xffffff)!=0xffff00 && (observations!=null && observations.TryGetValue(Key(p.X,p.Y,g.Z),out observed) ? observed : PlannerFloor.SuggestedGround(color));
                }
            return g;
        }
        public static string Key(int x,int y,int z) { return x+":"+y+":"+z; }
        internal int[] Search(int from,CancellationToken token)
        {
            var previous=Enumerable.Repeat(-1,Ground.Length).ToArray();
            if(!Open(from)) return previous;
            var queue=new Queue<int>(); queue.Enqueue(from); previous[from]=from;
            int n=0;
            while(queue.Count>0) {
                int at=queue.Dequeue(); if((++n & 255)==0) token.ThrowIfCancellationRequested();
                foreach(int next in Neighbours(at)) if(Open(next) && previous[next]<0) { previous[next]=at; queue.Enqueue(next); }
            }
            return previous;
        }
        internal IEnumerable<int> Neighbours(int at)
        {
            if(at%Area.Width>0) yield return at-1;
            if(at%Area.Width<Area.Width-1) yield return at+1;
            if(at>=Area.Width) yield return at-Area.Width;
            if(at<Ground.Length-Area.Width) yield return at+Area.Width;
        }
        internal static List<int> Path(int[] previous,int to)
        {
            var path=new List<int>(); if(to<0 || to>=previous.Length || previous[to]<0) return path;
            for(int at=to;;at=previous[at]) { path.Add(at); if(previous[at]==at) break; }
            path.Reverse(); return path;
        }
    }
    public sealed class PlannerRequest
    {
        public Rectangle Area;
        public int OffsetX,OffsetY,MinFloor,MaxFloor,StartX,StartY,StartZ;
        public int Spacing=5,Coverage=3;
        public bool CoverArea;
        public List<RoutePoint> Template=new List<RoutePoint>();
        public Dictionary<int,PlannerGrid> Grids=new Dictionary<int,PlannerGrid>();
        public List<PlannerSpawn> Spawns=new List<PlannerSpawn>();
        public List<PlannerCrossing> Crossings=new List<PlannerCrossing>();
    }
    public sealed class PlannerLeg
    {
        public int Z;
        public List<Point> Path=new List<Point>();
        public HashSet<int> Stops=new HashSet<int>();
    }
    public sealed class PlannerResult
    {
        public List<RoutePoint> Points=new List<RoutePoint>();
        public List<PlannerLeg> Legs=new List<PlannerLeg>();
        public List<string> Issues=new List<string>();
        public List<PlannerSpawn> Uncovered=new List<PlannerSpawn>();
        public int SpawnCount,Covered,Steps,ReusedStairs,ObservedLandings;
        public bool Applicable { get { return Issues.Count==0 && Points.Count>0 && Points.Count<=RouteDocument.MaximumPoints; } }
        public string Summary { get { return Points.Count+" Punkte; "+Covered+"/"+SpawnCount+" Spawnpositionen eingeplant; "+ReusedStairs+" vorhandene Treppen; "+Steps+" geplante Schritte."; } }
    }
    public static class ExperimentalRoutePlanner
    {
        static RoutePoint Copy(RoutePoint p) { return new RoutePoint { X=p.X,Y=p.Y,Z=p.Z,Direction=p.Direction,ToZ=p.ToZ,TimeoutMs=p.TimeoutMs,Radius=p.Radius,ToolItemId=p.ToolItemId }; }
        public static void ValidateArea(Rectangle area)
        {
            if(area.Width<2 || area.Height<2 || area.Width>128 || area.Height>128 || area.Left<PlannerFloor.OriginX || area.Top<PlannerFloor.OriginY || area.Right>PlannerFloor.OriginX+PlannerFloor.MapWidth || area.Bottom>PlannerFloor.OriginY+PlannerFloor.MapHeight)
                throw new ArgumentException("Bereich muss 2 bis 128 Felder je Seite umfassen und innerhalb der Website-Karte liegen.");
        }
        public static PlannerResult Build(PlannerRequest r,CancellationToken token)
        {
            ValidateArea(r.Area);
            if(r.MinFloor<0 || r.MaxFloor>15 || r.MinFloor>r.MaxFloor || r.Spacing<1 || r.Spacing>5 || r.Coverage<0 || r.Coverage>6) throw new ArgumentException("Ungueltige Planungsoptionen.");
            var output=new PlannerResult(); var anchors=r.Template.Select(Copy).ToList();
            if(anchors.Count==0) {
                if(r.MinFloor!=r.MaxFloor || r.StartZ!=r.MinFloor) { output.Issues.Add("Mehrere Etagen brauchen eine aufgezeichnete Treppenfolge. Zuerst eine Route aufnehmen oder nur die Start-Etage waehlen."); return output; }
                anchors.Add(new RoutePoint { X=r.StartX,Y=r.StartY,Z=r.StartZ,Direction="",TimeoutMs=3000 });
            }
            int badRow; string issue=RouteDocument.ConnectionIssue(anchors,out badRow);
            if(issue!=null) { output.Issues.Add(issue); return output; }
            if((anchors[anchors.Count-1].ToZ ?? anchors[anchors.Count-1].Z)!=anchors[0].Z) { output.Issues.Add("Vorhandene Route braucht Ruecktreppen bis zur Start-Etage."); return output; }
            var floors=new HashSet<int>(anchors.Select(p=>p.Z));
            for(int z=r.MinFloor;z<=r.MaxFloor;z++) if(!floors.Contains(z)) output.Issues.Add("Etage "+z+": keine vorhandene Treppenverbindung / kein Routenpunkt.");
            foreach(var p in anchors) {
                if(!r.Area.Contains(p.X-r.OffsetX,p.Y-r.OffsetY) || p.Z<r.MinFloor || p.Z>r.MaxFloor || !r.Grids.ContainsKey(p.Z)) output.Issues.Add("Routenpunkt "+p.X+":"+p.Y+":"+p.Z+" ausserhalb der geladenen Auswahl. 'Bereich aus Route' verwenden.");
                if(p.ToZ.HasValue && (p.ToZ<r.MinFloor || p.ToZ>r.MaxFloor)) output.Issues.Add("Treppenziel ausserhalb der Etagen-Auswahl.");
            }
            foreach(int z in floors) if(r.Grids.ContainsKey(z) && (r.Grids[z].Area!=r.Area || r.Grids[z].Z!=z || r.Grids[z].Ground.Length!=r.Area.Width*r.Area.Height)) output.Issues.Add("Kartenausschnitt passt nicht zu Etage "+z+".");
            if(output.Issues.Count>0) return output;
            var spawns=r.Spawns.Where(p=>r.Area.Contains(p.x,p.y) && p.z>=r.MinFloor && p.z<=r.MaxFloor).GroupBy(p=>PlannerGrid.Key(p.x,p.y,p.z)).Select(g=>g.First()).ToList();
            output.SpawnCount=spawns.Count;
            var targets=new Dictionary<int,HashSet<int>>(); var covered=new HashSet<string>();
            foreach(int z in floors) {
                var g=r.Grids[z]; var set=new HashSet<int>();
                foreach(var p in spawns.Where(p=>p.z==z)) if(g.Open(g.Index(p.x,p.y))) set.Add(g.Index(p.x,p.y));
                if(r.CoverArea) for(int i=0;i<g.Ground.Length;i++) if(g.Open(i) && ((i%g.Area.Width)%4==0 && (i/g.Area.Width)%4==0 || g.Neighbours(i).Count(g.Open)==1)) set.Add(i);
                targets[z]=set;
            }
            // A floor run starts at an existing anchor. The incoming stair leg is left intact:
            // its landing is NOT guessed from map colours or the next distant waypoint.
            for(int first=0;first<anchors.Count;) {
                token.ThrowIfCancellationRequested(); int last=first;
                while(last+1<anchors.Count && !anchors[last].ToZ.HasValue && anchors[last+1].Z==anchors[first].Z) last++;
                var g=r.Grids[anchors[first].Z]; int current=g.Index(anchors[first].X-r.OffsetX,anchors[first].Y-r.OffsetY);
                bool observedStart=false;
                if(first>0 && anchors[first-1].ToZ.HasValue) {
                    var stair=anchors[first-1];
                    var matches=r.Crossings.Where(c=>c!=null && c.X==stair.X && c.Y==stair.Y && c.Z==stair.Z && c.ToZ==stair.ToZ && Math.Abs(c.ToX-c.X)<=4 && Math.Abs(c.ToY-c.Y)<=4).GroupBy(c=>PlannerGrid.Key(c.ToX,c.ToY,c.ToZ)).ToList();
                    if(matches.Count==1) {var landing=matches[0].First();int at=g.Index(landing.ToX-r.OffsetX,landing.ToY-r.OffsetY);if(g.Open(at)){current=at;observedStart=true;output.ObservedLandings++;}}
                }
                if(!g.Open(current)) { output.Issues.Add("Etage "+g.Z+": Anker "+anchors[first].X+":"+anchors[first].Y+" ist laut Karte nicht begehbar. Position/Kartenfarbe im Client pruefen."); return output; }
                var leg=new PlannerLeg { Z=g.Z }; leg.Path.Add(g.Point(current));
                Action<int> cover=delegate(int index) {
                    // Coverage follows walkable connections, never distance through a wall.
                    var seen=new HashSet<int>(); var queue=new Queue<KeyValuePair<int,int>>(); queue.Enqueue(new KeyValuePair<int,int>(index,0)); seen.Add(index);
                    while(queue.Count>0) {
                        var item=queue.Dequeue(); targets[g.Z].Remove(item.Key); var point=g.Point(item.Key); covered.Add(PlannerGrid.Key(point.X,point.Y,g.Z));
                        if(item.Value>=r.Coverage) continue;
                        foreach(int next in g.Neighbours(item.Key)) if(g.Open(next) && seen.Add(next)) queue.Enqueue(new KeyValuePair<int,int>(next,item.Value+1));
                    }
                };
                cover(current);
                // Nearest reachable pickup of spawn areas. Later runs on a floor share coverage.
                while(true) {
                    token.ThrowIfCancellationRequested(); var tree=g.Search(current,token); List<int> best=null; int chosen=-1;
                    foreach(int target in targets[g.Z].OrderBy(i=>i)) {
                        var path=PlannerGrid.Path(tree,target);
                        if(path.Count>0 && (best==null || path.Count<best.Count)) { best=path; chosen=target; }
                    }
                    if(chosen<0) break;
                    foreach(int step in best.Skip(1)) { leg.Path.Add(g.Point(step)); cover(step); }
                    leg.Stops.Add(leg.Path.Count-1);
                    current=chosen;
                    if(leg.Path.Count>20000) { output.Issues.Add("Planung zu gross; Bereich verkleinern."); return output; }
                }
                // Preserve all user anchors, including deliberate corridors and the stair approach.
                for(int i=first+(observedStart ? 0 : 1);i<=last;i++) {
                    int destination=g.Index(anchors[i].X-r.OffsetX,anchors[i].Y-r.OffsetY);
                    var path=PlannerGrid.Path(g.Search(current,token),destination);
                    if(path.Count==0) { output.Issues.Add("Etage "+g.Z+": Kartenweg zum vorhandenen Punkt "+(i+1)+" fehlt. Keine gerade Linie durch Waende erzeugt."); return output; }
                    foreach(int step in path.Skip(1)) { leg.Path.Add(g.Point(step)); cover(step); }
                    leg.Stops.Add(leg.Path.Count-1);
                    current=destination;
                }
                // A one-anchor floor still needs to return to its stair after its patrol loop.
                int end=g.Index(anchors[last].X-r.OffsetX,anchors[last].Y-r.OffsetY);
                foreach(int step in PlannerGrid.Path(g.Search(current,token),end).Skip(1)) { leg.Path.Add(g.Point(step)); cover(step); }
                AddLeg(output,leg,r);
                if(anchors[last].ToZ.HasValue) { output.Points[output.Points.Count-1]=Copy(anchors[last]); output.ReusedStairs++; }
                first=last+1;
            }
            // Close the circuit. After a stair retain the original-style arrival approach.
            var final=output.Points[output.Points.Count-1]; var start=anchors[0];
            if(final.ToZ.HasValue) output.Points.Add(new RoutePoint { X=start.X,Y=start.Y,Z=start.Z,Direction="",TimeoutMs=3000 });
            else {
                var g=r.Grids[start.Z]; var path=PlannerGrid.Path(g.Search(g.Index(final.X-r.OffsetX,final.Y-r.OffsetY),token),g.Index(start.X-r.OffsetX,start.Y-r.OffsetY));
                if(path.Count==0) output.Issues.Add("Kein Kartenweg zum Startpunkt. Rueckweg pruefen.");
                else AddLeg(output,new PlannerLeg { Z=start.Z,Path=path.Select(g.Point).ToList() },r);
            }
            foreach(var p in spawns) if(covered.Contains(PlannerGrid.Key(p.x,p.y,p.z))) output.Covered++; else output.Uncovered.Add(p);
            if(output.Points.Count>RouteDocument.MaximumPoints) output.Issues.Add("Mehr als "+RouteDocument.MaximumPoints+" Wegpunkte. Bereich verkleinern oder Flaechenabdeckung ausschalten; es wird nichts abgeschnitten.");
            return output;
        }
        static void AddLeg(PlannerResult result,PlannerLeg leg,PlannerRequest r)
        {
            result.Legs.Add(leg); result.Steps+=Math.Max(0,leg.Path.Count-1);
            int i=0;
            while(i<leg.Path.Count) {
                    var point=leg.Path[i]; var p=new RoutePoint { X=point.X+r.OffsetX,Y=point.Y+r.OffsetY,Z=leg.Z,Direction="",TimeoutMs=3000 };
                    if(p.X<0 || p.X>65534 || p.Y<0 || p.Y>65534) throw new ArgumentException("Koordinatenversatz ausserhalb des Clients.");
                    var previous=result.Points.LastOrDefault();
                    if(previous==null || previous.X!=p.X || previous.Y!=p.Y || previous.Z!=p.Z || previous.ToZ.HasValue) result.Points.Add(p);
                    if(i==leg.Path.Count-1)break;
                    int next=i;
                    // Hunt's local BFS resolves bends inside its loaded 15x11 map.
                    // Retain every spawn/anchor stop and keep the full segment
                    // inside a conservative 11x11 window around its origin.
                    for(int j=i+1;j<leg.Path.Count && j<=i+12;j++) {
                        if(Math.Abs(leg.Path[j].X-point.X)>r.Spacing || Math.Abs(leg.Path[j].Y-point.Y)>r.Spacing)break;
                        next=j;if(leg.Stops.Contains(j))break;
                    }
                    i=next>i ? next : i+1;
            }
        }
        public static string Apply(string current,string plannedFrom,PlannerResult plan)
        {
            if(current!=plannedFrom) throw new InvalidOperationException("Profil seit der Planung geaendert. Vorschlag neu erzeugen.");
            if(plan==null || !plan.Applicable) throw new InvalidOperationException("Plan enthaelt offene Fehler.");
            int row; var issue=RouteDocument.ConnectionIssue(plan.Points,out row); if(issue!=null) throw new InvalidOperationException(issue);
            return RouteDocument.Read(current).Write(plan.Points);
        }
    }
}
