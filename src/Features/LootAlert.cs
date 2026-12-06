using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Web.Script.Serialization;

namespace LuaActions
{
    public sealed class LootAlertOptions
    {
        public bool Enabled;
        public int X,Y,Width,Height,ClientWidth,ClientHeight;
        public bool Valid() { return X>=0 && Y>=0 && Width>=80 && Width<=2400 && Height>=16 && Height<=320 && (long)Width*Height<=600000 && ClientWidth>=Width && ClientWidth<=16384 && ClientHeight>=Height && ClientHeight<=16384 && X<=ClientWidth-Width && Y<=ClientHeight-Height; }
        public static LootAlertOptions Load(string root)
        {
            string path=Path.Combine(root,"loot-alert.json");if(!File.Exists(path)) return new LootAlertOptions();
            if(new FileInfo(path).Length>4096) throw new InvalidDataException("Loot-Alarm-Datei zu gross");
            var o=new JavaScriptSerializer().Deserialize<LootAlertOptions>(File.ReadAllText(path)) ?? new LootAlertOptions();
            if(!o.Valid()) return new LootAlertOptions();return o;
        }
        public void Save(string root)
        {
            string path=Path.Combine(root,"loot-alert.json"),temp=path+".tmp";
            File.WriteAllText(temp,new JavaScriptSerializer().Serialize(this));
            if(File.Exists(path)) File.Replace(temp,path,null);else File.Move(temp,path);
        }
    }
    // Screen-only detector: bright white text plus saturated colored text on a dark chat background.
    // No screenshots or chat contents are retained on disk; only bounded hashes stay in memory.
    public sealed class LootColorDetector
    {
        byte[] pixels,mask;
        bool[] rows;
        bool[] columns;
        bool baseline=true;
        HashSet<string> previous=new HashSet<string>(),seen=new HashSet<string>();
        readonly Queue<string> order=new Queue<string>();
        public void BaselineNext() { baseline=true;previous.Clear(); }
        void Remember(string key) { if(seen.Add(key)) order.Enqueue(key);while(order.Count>512) seen.Remove(order.Dequeue()); }
        bool ColorCore(int x,int y,int width,int height)
        {
            // ClearType can give neutral glyph edges saturated RGB fringes.
            // A genuinely colored glyph has colored pixels away from white ink.
            for(int yy=Math.Max(0,y-1);yy<=Math.Min(height-1,y+1);yy++)
                for(int xx=Math.Max(0,x-1);xx<=Math.Min(width-1,x+1);xx++)
                    if(mask[yy*width+xx]==1) return false;
            return true;
        }
        bool HasColoredText(int left,int right,int top,int bottom,int width,int height)
        {
            // A colored item has a horizontal run of colored glyph strokes.
            // ClearType fringes can be several pixels from white ink, but are
            // interrupted by neutral glyph columns; isolated fringes are insufficient.
            int first=-1,last=-1,ink=0,strokes=0;
            for(int x=left;x<=right;x++) {
                bool neutral=false;int colored=0;
                for(int y=top;y<=bottom;y++) {
                    byte v=mask[y*width+x];
                    if(v==1) neutral=true;
                    else if(v==2 && ColorCore(x,y,width,height)) colored++;
                }
                if(neutral || (last>=0 && x-last>3)) {first=-1;last=-1;ink=0;strokes=0;}
                if(neutral || colored==0) continue;
                if(first<0) first=x;
                last=x;ink+=colored;strokes++;
                if(ink>=8 && strokes>=4 && last-first>=5) return true;
            }
            return false;
        }
        public int Observe(Bitmap image)
        {
            int width=image.Width,height=image.Height;
            if(width<1 || height<1 || (long)width*height>600000) throw new ArgumentException("Loot chat area too large");
            var bits=image.LockBits(new Rectangle(0,0,width,height),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
            try {
                int size=Math.Abs(bits.Stride)*height;
                if(bits.Stride<0) throw new InvalidOperationException("Unsupported screenshot stride");
                if(pixels==null || pixels.Length!=size) pixels=new byte[size];
                if(mask==null || mask.Length!=width*height) mask=new byte[width*height];
                if(rows==null || rows.Length!=height) rows=new bool[height];
                if(columns==null || columns.Length!=width) columns=new bool[width];
                Marshal.Copy(bits.Scan0,pixels,0,size);
                for(int y=0;y<height;y++) {
                    int ink=0;
                    for(int x=0;x<width;x++) {
                        int at=y*bits.Stride+x*4,b=pixels[at],g=pixels[at+1],r=pixels[at+2];
                        int high=Math.Max(r,Math.Max(g,b)),low=Math.Min(r,Math.Min(g,b));
                        byte kind=high>=145 ? (byte)(high-low>=55 ? 2 : 1) : (byte)0;
                        mask[y*width+x]=kind;if(kind!=0) ink++;
                    }
                    rows[y]=ink>=2;
                }
            } finally { image.UnlockBits(bits); }
            var current=new HashSet<string>();var occurrences=new Dictionary<string,int>();int alerts=0;
            for(int y=0;y<height;y++) {
                if(!rows[y]) continue;
                int top=y;while(y+1<height && rows[y+1]) y++;int bottom=y;
                // Ignore partially visible or non-text bands, including solid selection rectangles.
                if(top==0 || bottom==height-1 || bottom-top<2 || bottom-top>28) continue;
                // Only the first substantial text group belongs to this chat line.
                // Do not merge loot text with distant tabs, status labels or scenery.
                Array.Clear(columns,0,width);
                for(int yy=top;yy<=bottom;yy++) for(int x=0;x<width;x++) if(mask[yy*width+x]!=0) columns[x]=true;
                int white=0,color=0,left=width,right=0;
                int maxGap=Math.Max(12,(bottom-top+1)*2);
                for(int x=0;x<width;x++) {
                    if(!columns[x]) continue;
                    int first=x,last=x,gap=0;
                    for(;x<width;x++) {
                        if(columns[x]) {last=x;gap=0;}
                        else if(++gap>maxGap) break;
                    }
                    int neutral=0,colored=0;
                    for(int yy=top;yy<=bottom;yy++) for(int xx=first;xx<=last;xx++) {
                        byte v=mask[yy*width+xx];
                        if(v==1) neutral++;
                        else if(v==2 && ColorCore(xx,yy,width,height)) colored++;
                    }
                    if(neutral>=12 && last-first>=20) {left=first;right=last;white=neutral;color=colored;break;}
                }
                if(white<12 || white+color>width*(bottom-top+1)*0.65 || right-left<20) continue;
                ulong hash=14695981039346656037UL;
                unchecked { for(int yy=top;yy<=bottom;yy++) for(int x=left;x<=right;x++) { hash^=mask[yy*width+x];hash*=1099511628211UL; } }
                string fingerprint=hash.ToString("X16")+":"+(right-left)+":"+(bottom-top);
                int count;occurrences.TryGetValue(fingerprint,out count);occurrences[fingerprint]=++count;
                string key=fingerprint+":"+count;current.Add(key);
                if(baseline) Remember(key);
                else if(previous.Contains(key) && !seen.Contains(key)) { Remember(key);if(color>=8 && HasColoredText(left,right,top,bottom,width,height)) alerts++; }
            }
            previous=current;baseline=false;return alerts;
        }
    }
    public sealed class LootAlertMonitor : IDisposable
    {
        public sealed class Config
        {
            public bool Enabled;public IntPtr Window;public int Pid,ClientWidth,ClientHeight;public Rectangle Area;
            public bool Same(Config c) { return c!=null && Enabled==c.Enabled && Window==c.Window && Pid==c.Pid && ClientWidth==c.ClientWidth && ClientHeight==c.ClientHeight && Area==c.Area; }
        }
        readonly object gate=new object();readonly ManualResetEvent stop=new ManualResetEvent(false);
        readonly Thread worker;readonly Action<string> log;readonly Action sound;
        Config configuration;
        public volatile string Status="Loot-Alarm aus.";
        public LootAlertMonitor(Action<string> log,Action sound)
        {
            this.log=log;this.sound=sound;worker=new Thread(Run) {IsBackground=true,Name="Loot color alert"};worker.Start();
        }
        public void Publish(Config c) {lock(gate) {if(!c.Same(configuration)) configuration=c;}}
        void Run()
        {
            Config active=null;var detector=new LootColorDetector();bool interrupted=true;
            while(!stop.WaitOne(500)) {
                Config c;lock(gate) c=configuration;
                if(c==null || !c.Enabled) {Status="Loot-Alarm aus.";interrupted=true;continue;}
                if(!Object.ReferenceEquals(active,c)) {active=c;detector=new LootColorDetector();interrupted=true;}
                try {
                    if(c.Window==IntPtr.Zero || Native.GetForegroundWindow()!=c.Window) {Status="Alarm wartet auf das gewaehlte Spielfenster im Vordergrund.";interrupted=true;continue;}
                    Rectangle bounds=Native.Bounds(c.Window);
                    if(bounds.Width!=c.ClientWidth || bounds.Height!=c.ClientHeight) throw new InvalidOperationException("Fenstergroesse geaendert: Loot-Bereich neu aufnehmen.");
                    using(var image=Native.Capture(c.Window,c.Pid,c.Area)) {
                        if(interrupted) detector.BaselineNext();
                        int count=detector.Observe(image);interrupted=false;
                        if(count>0 && !stop.WaitOne(0)) { sound();log("Loot-Alarm: "+count+" neue farbige Meldung(en) im markierten Loot-Chat."); }
                    }
                    Status="Alarm aktiv: bunte Loot-Texte; Weiss/Grau ignoriert. Pruefung alle 500 ms.";
                } catch(Exception e) {Status="Loot-Alarm wartet: "+e.Message;interrupted=true;}
            }
        }
        public void Dispose() {stop.Set();if(worker.Join(1000)) stop.Dispose();}
    }
}
