using System;
using System.Drawing;
using System.Drawing.Text;
using System.IO;

namespace LuaActions
{
    public static class LootAlertTests
    {
        static Bitmap Frame(params string[] lines)
        {
            var b=new Bitmap(520,112);
            using(var g=Graphics.FromImage(b)) using(var f=new Font("Consolas",10,FontStyle.Regular,GraphicsUnit.Pixel)) {
                g.Clear(Color.FromArgb(24,24,24));g.TextRenderingHint=TextRenderingHint.SingleBitPerPixelGridFit;
                for(int i=0;i<lines.Length;i++) {
                    string[] parts=lines[i].Split('|');g.DrawString(parts[0],f,Brushes.White,4,6+i*17);
                    if(parts.Length>1) using(var color=new SolidBrush(Color.FromName(parts[1]))) g.DrawString("chain armor",f,color,4+g.MeasureString(parts[0],f).Width,6+i*17);
                }
            }
            return b;
        }
        static int Read(LootColorDetector d,params string[] lines) {using(var b=Frame(lines)) return d.Observe(b);}
        static void Check(bool ok,string message) {if(!ok) throw new Exception(message);Console.WriteLine("PASS: loot alert "+message);}
        public static void Run(string root)
        {
            var d=new LootColorDetector();
            string white="10:26 Loot of pirate: 13 gold coins",purple="10:27 Loot of pirate: 18 gold coins,|Magenta";
            Check(Read(d,white,purple)==0 && Read(d,white,purple)==0,"old visible colored text does not sound on activation");
            string next="10:28 Loot of pirate: 20 gold coins,|Lime";
            Check(Read(d,white,purple,next)==0 && Read(d,white,purple,next)==1 && Read(d,white,purple,next)==0,"new colored line alerts once after two frames");
            Check(Read(d,purple,next)==0 && Read(d,purple,next)==0,"scrolling remembered lines preserves their identity");
            string white2="10:29 Loot of pirate: 40 gold coins";
            Check(Read(d,next,white2)==0 && Read(d,next,white2)==0,"new white-only loot does not alert");
            foreach(string neutral in new[]{"White","Gainsboro","LightGray","Gray","DarkGray"}) {
                string line="11:15 Loot of a dragon: 26 gold coins,|"+neutral;
                Read(d,line);Check(Read(d,line)==0,"ignores "+neutral+" item text");
            }
            var noiseDetector=new LootColorDetector();Read(noiseDetector,white);
            using(var b=Frame(white2)) using(var g=Graphics.FromImage(b)) using(var font=new Font("Consolas",10,FontStyle.Regular,GraphicsUnit.Pixel)) {
                g.DrawString("Reach",font,Brushes.Orange,450,6);
                Check(noiseDetector.Observe(b)==0 && noiseDetector.Observe(b)==0,"distant orange status text on the same row cannot turn white loot into colored loot");
            }
            var fringeDetector=new LootColorDetector();Read(fringeDetector,white);
            using(var b=Frame(white2)) {
                // Simulate RGB subpixel fringes along the edges of white glyphs.
                using(var original=(Bitmap)b.Clone()) {
                    for(int y=1;y<b.Height-1;y++) for(int x=1;x<b.Width-1;x++) {
                        var c=original.GetPixel(x,y);
                        if(c.R<145 && original.GetPixel(x+1,y).R>=200) b.SetPixel(x,y,Color.Cyan);
                    }
                }
                Check(fringeDetector.Observe(b)==0 && fringeDetector.Observe(b)==0,"colored antialiasing fringes around white glyphs do not alert");
            }
            var scrollDetector=new LootColorDetector();Read(scrollDetector,purple,next);Read(scrollDetector,purple,next);
            Check(Read(scrollDetector,purple,next,white2)==0 && Read(scrollDetector,purple,next,white2)==0 &&
                Read(scrollDetector,next,white2)==0 && Read(scrollDetector,next,white2)==0,"new white loot and scrolling do not re-alert existing colored items");
            foreach(var neutral in new[]{Color.White,Color.LightGray,Color.Gray}) {
                var antialiasDetector=new LootColorDetector();Read(antialiasDetector,white);
                using(var b=new Bitmap(520,112)) using(var g=Graphics.FromImage(b)) using(var font=new Font("Segoe UI",12,FontStyle.Bold,GraphicsUnit.Pixel)) using(var brush=new SolidBrush(neutral)) {
                    g.Clear(Color.FromArgb(24,24,24));g.TextRenderingHint=TextRenderingHint.ClearTypeGridFit;
                    g.DrawString("11:15 Loot of a dragon: nothing",font,brush,4,6);
                    g.DrawString("11:16 Loot of a dragon: 87 gold coins",font,brush,4,23);
                    Check(antialiasDetector.Observe(b)==0 && antialiasDetector.Observe(b)==0,"ignores ClearType-rendered "+neutral.Name+" gold/nothing messages");
                }
            }
            foreach(var itemColor in new[]{Color.Lime,Color.DeepSkyBlue}) {
                var itemDetector=new LootColorDetector();Read(itemDetector,white);
                using(var b=new Bitmap(520,112)) using(var g=Graphics.FromImage(b)) using(var font=new Font("Segoe UI",12,FontStyle.Bold,GraphicsUnit.Pixel)) using(var brush=new SolidBrush(itemColor)) {
                    g.Clear(Color.FromArgb(24,24,24));g.TextRenderingHint=TextRenderingHint.ClearTypeGridFit;
                    string prefix="11:16 Loot of a dragon: ";g.DrawString(prefix,font,Brushes.White,4,6);
                    g.DrawString(itemColor==Color.Lime ? "life crystal" : "serpent sword",font,brush,4+g.MeasureString(prefix,font).Width,6);
                    Check(itemDetector.Observe(b)==0 && itemDetector.Observe(b)==1 && itemDetector.Observe(b)==0,"still alerts once for ClearType "+itemColor.Name+" item text");
                }
            }
            foreach(string color in new[]{"Red","Blue","Cyan","Gold","Magenta","Lime"}) {
                string line="11:"+color.Length+" Loot "+color+" pirate:|"+color;
                Read(d,line);Check(Read(d,line)==1,"recognizes "+color+" text");
            }
            string transient="12:30 Loot of pirate:|Gold";Read(d,transient);
            Check(Read(d,white)==0 && Read(d,white)==0,"single-frame color changes are ignored");
            d.BaselineNext();Check(Read(d,transient)==0 && Read(d,transient)==0,"focus/calibration interruption silently rebases visible history");
            Read(d,transient,transient);Check(Read(d,transient,transient)==1,"an additional identical line visible together with the first can alert once");
            using(var b=new Bitmap(520,112)) using(var g=Graphics.FromImage(b)) {
                g.Clear(Color.FromArgb(24,24,24));g.FillRectangle(Brushes.Blue,0,6,520,14);g.DrawString(white,SystemFonts.DefaultFont,Brushes.White,4,6);
                Check(d.Observe(b)==0 && d.Observe(b)==0,"solid colored selection background is rejected");
            }
            string testRoot=Path.Combine(root,"loot-alert-test-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(testRoot);
            try {
                var o=new LootAlertOptions {Enabled=true,X=10,Y=20,Width=500,Height=120,ClientWidth=1200,ClientHeight=800};o.Save(testRoot);var loaded=LootAlertOptions.Load(testRoot);
                Check(loaded.Enabled && loaded.Valid() && loaded.X==10 && loaded.Height==120,"enabled flag and bounded client-relative region survive restart");
                o.Height=9999;o.Save(testRoot);Check(!LootAlertOptions.Load(testRoot).Enabled,"invalid saved region cannot activate capture");
                File.WriteAllText(Path.Combine(testRoot,"loot-alert.json"),"null");Check(!LootAlertOptions.Load(testRoot).Enabled,"null settings use disabled defaults");
            } finally {string path=Path.Combine(testRoot,"loot-alert.json");if(File.Exists(path)) File.Delete(path);Directory.Delete(testRoot);}
            using(var b=Frame(white,purple,next)) {
                var timer=System.Diagnostics.Stopwatch.StartNew();for(int i=0;i<100;i++) d.Observe(b);timer.Stop();
                Console.WriteLine("Loot color detector synthetic mean: "+(timer.Elapsed.TotalMilliseconds/100).ToString("0.00")+" ms per 520x112 frame; capture not included. No sound or gameplay inputs in tests.");
            }
        }
    }
}
