using System;
using System.IO;
using System.Drawing;
using System.Globalization;
using System.Web.Script.Serialization;
using System.Windows.Forms;
namespace LuaActions {
    public sealed class SkillingSettings {
        public string SpellKey="F",HealKey="2";
        public decimal IntervalSeconds=2;
        public int HealBelowPercent=70;
        public string Script() {
            foreach(string key in new[]{SpellKey,HealKey}) {
                Native.ParseKey(key);
                if(key.Equals("F8",StringComparison.OrdinalIgnoreCase)||key.Equals("F9",StringComparison.OrdinalIgnoreCase))throw new ArgumentException("F8 und F9 sind fuer Stopp/Pause reserviert.");
            }
            if(IntervalSeconds<1 || IntervalSeconds>3600 || HealBelowPercent<1 || HealBelowPercent>100)throw new ArgumentException("Ungueltiges Skilling-Intervall oder HP-Limit.");
            Func<string,string> quote=k=>"\""+k.Replace("\\","\\\\").Replace("\"","\\\"")+"\"";
            return "World.healing(true,"+quote(HealKey)+","+HealBelowPercent+",1000,1)\n"+
                "bot.log('Skilling gestartet: Heilung hat Vorrang.')\nlocal nextCast=0\nwhile true do\n"+
                " World.checkpoint()\n if World.now()>=nextCast then\n  if World.cast("+quote(SpellKey)+") then nextCast=World.now()+"+(IntervalSeconds*1000).ToString(CultureInfo.InvariantCulture)+" end\n end\n bot.wait(50)\nend";
        }
    }
    internal sealed class SkillingPanel : UserControl {
        readonly TextBox spell=new TextBox {Text="F",Width=100},heal=new TextBox {Text="2",Width=100};
        readonly NumericUpDown interval=new NumericUpDown {Minimum=1,Maximum=3600,DecimalPlaces=1,Increment=0.1M,Value=2,Width=100};
        readonly NumericUpDown threshold=new NumericUpDown {Minimum=1,Maximum=100,Value=70,Width=100};
        readonly Button start=new Button {Text="Skilling starten",AutoSize=true};
        readonly string file;readonly bool persist;readonly Action<string> log;
        public SkillingPanel(string root,bool persist,Action startAction,Action<string> log) {
            this.persist=persist;this.log=log;file=Path.Combine(root,"skilling-settings.json");Dock=DockStyle.Fill;
            var layout=new TableLayoutPanel {Dock=DockStyle.Top,AutoSize=true,ColumnCount=2,Padding=new Padding(12)};
            Add(layout,"Zauber-Hotkey",spell);Add(layout,"Wiederholen alle (Sekunden)",interval);Add(layout,"Heilungs-Hotkey",heal);Add(layout,"Heilen unter HP (%)",threshold);
            start.Click+=delegate{startAction();};layout.Controls.Add(start);
            var hint=new Label {Text="Hotkeys wie im Spiel einstellen. Heilung hat Vorrang.\nF9: Pause / Fortsetzen   |   F8: Stopp\nAenderungen gelten ab dem naechsten Start.",AutoSize=true,Padding=new Padding(0,10,0,0)};
            layout.Controls.Add(hint);Controls.Add(layout);
            if(persist && File.Exists(file))try {var s=new JavaScriptSerializer().Deserialize<SkillingSettings>(File.ReadAllText(file));s.Script();spell.Text=s.SpellKey;heal.Text=s.HealKey;interval.Value=s.IntervalSeconds;threshold.Value=s.HealBelowPercent;}catch(Exception e){log("Skilling-Einstellungen: "+e.Message);}
        }
        static void Add(TableLayoutPanel p,string text,Control input){p.Controls.Add(new Label {Text=text,AutoSize=true,Margin=new Padding(3,7,20,7)});p.Controls.Add(input);}
        public void SetAvailable(bool available){start.Enabled=available;}
        public string Source() {
            var settings=new SkillingSettings {SpellKey=spell.Text.Trim(),HealKey=heal.Text.Trim(),IntervalSeconds=interval.Value,HealBelowPercent=(int)threshold.Value};
            string source=settings.Script();
            if(persist)try {File.WriteAllText(file,new JavaScriptSerializer().Serialize(settings));}catch(Exception e){log("Skilling-Einstellungen konnten nicht gespeichert werden: "+e.Message);}
            return source;
        }
    }
}
