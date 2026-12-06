using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;

namespace LuaActions {
    public sealed class LearnedCorpse {
        public int Id,SuccessorId;
        public string Monster,ContainerName,Skin="unknown",Tool="";
    }
    public sealed partial class LootOptions {
        [Browsable(false)] public List<LearnedCorpse> LearnedCorpses {get;set;}
        public void ValidateCorpseLearning() {
            if(LearnedCorpses==null)return;
            if(LearnedCorpses.Count>256)throw new ArgumentException("Maximal 256 gelernte Leichentypen.");
            var ids=new HashSet<int>();
            foreach(var c in LearnedCorpses) {
                if(c==null || c.Id<1 || c.Id>65535 || !ids.Add(c.Id) || String.IsNullOrWhiteSpace(c.Monster) || c.Monster.Length>80 ||
                    String.IsNullOrWhiteSpace(c.ContainerName) || c.ContainerName.Length>100 || c.SuccessorId<0 || c.SuccessorId>65535 || c.SuccessorId==c.Id ||
                    !(c.Skin=="unknown" || c.Skin=="skinnable" || c.Skin=="skinned" || c.Skin=="not-skinnable"))throw new ArgumentException("Ungueltiger gelernter Leichentyp.");
                if(!String.IsNullOrWhiteSpace(c.Tool))Native.ParseKey(c.Tool);
                if(c.SuccessorId>0) {
                    var next=LearnedCorpses.Find(x=>x.Id==c.SuccessorId);
                    if(c.Skin!="skinnable" || next==null || next.Skin!="skinned" || !String.Equals(next.Monster,c.Monster,StringComparison.OrdinalIgnoreCase))
                        throw new ArgumentException("Nachfolger zuerst fuer dasselbe Monster als bereits geskinnt lernen.");
                }
            }
        }
        public void LearnCorpse(ContainerSnapshot expected,ContainerSnapshot current,string monster,string skin,string tool,int successor) {
            if(expected==null || current==null || expected.Id!=current.Id || expected.Instance!=current.Instance || expected.ItemId!=current.ItemId || expected.Name!=current.Name)
                throw new InvalidOperationException("Leichenfenster hat sich geaendert. Erneut auslesen.");
            if(!(new ContainerUiWindow {Container=current}).CorpseCandidate)
                throw new InvalidOperationException("Nur eine geoeffnete Leiche lernen, keine Tasche oder Kiste.");
            monster=(monster??"").Trim();
            if(monster.Length==0 || monster.Length>80 || monster.IndexOfAny(new[]{'\r','\n','\t'})>=0)throw new ArgumentException("Monsternamen eingeben.");
            var draft=Copy();if(draft.LearnedCorpses==null)draft.LearnedCorpses=new List<LearnedCorpse>();
            var existing=draft.LearnedCorpses.Find(c=>c.Id==current.ItemId);
            string mapped=CorpseMonster(current.ItemId);
            if(mapped!=null && !String.Equals(mapped,monster,StringComparison.OrdinalIgnoreCase))throw new ArgumentException("Diese ID ist bereits "+mapped+" zugeordnet.");
            if(existing!=null)draft.LearnedCorpses.Remove(existing);
            draft.LearnedCorpses.Add(new LearnedCorpse {Id=current.ItemId,Monster=monster,ContainerName=current.Name,Skin=skin,Tool=(tool??"").Trim().ToUpperInvariant(),SuccessorId=successor});
            draft.ValidateCorpseLearning();LearnedCorpses=draft.LearnedCorpses;
        }
        public void ForgetCorpse(int id) {
            if(LearnedCorpses==null)return;
            LearnedCorpses.RemoveAll(c=>c.Id==id);
            foreach(var c in LearnedCorpses)if(c.SuccessorId==id)c.SuccessorId=0;
        }
    }
    public sealed class CorpseLearningForm : Form {
        readonly TextBox monster=new TextBox {Width=260};
        readonly ComboBox state=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,Width=260};
        readonly TextBox tool=new TextBox {Width=100};
        readonly NumericUpDown successor=new NumericUpDown {Maximum=65535,Width=100};
        public string Monster {get{return monster.Text;}}
        public string Skin {get{return new[]{"unknown","skinnable","skinned","not-skinnable"}[state.SelectedIndex];}}
        public string Tool {get{return tool.Text;}}
        public int Successor {get{return (int)successor.Value;}}
        public bool Forget {get;private set;}
        public CorpseLearningForm(ContainerSnapshot corpse,LearnedCorpse old,string suggested) {
            Text="Leiche lernen";Size=new Size(470,440);StartPosition=FormStartPosition.CenterParent;
            FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=false;MinimizeBox=false;
            var flow=new FlowLayoutPanel {Dock=DockStyle.Fill,Padding=new Padding(12),FlowDirection=FlowDirection.TopDown,WrapContents=false};Controls.Add(flow);
            flow.Controls.Add(new Label {AutoSize=true,Text=corpse.Name+" | Item-ID "+corpse.ItemId});
            flow.Controls.Add(new Label {AutoSize=true,Text="Normaler Monstername (ohne Sonder-Praefixe)"});flow.Controls.Add(monster);
            monster.Text=old!=null ? old.Monster : suggested;
            state.Items.AddRange(new object[]{"Nur erkennen / Skin unbekannt","Skinnbar (von dir bestaetigt)","Bereits geskinnt (von dir bestaetigt)","Nicht skinnbar"});
            state.SelectedIndex=old==null ? 0 : Array.IndexOf(new[]{"unknown","skinnable","skinned","not-skinnable"},old.Skin);flow.Controls.Add(state);
            flow.Controls.Add(new Label {AutoSize=true,Text="Werkzeug-Taste (leer = Jagdeinstellung)"});flow.Controls.Add(tool);tool.Text=old==null ? "" : old.Tool;
            flow.Controls.Add(new Label {AutoSize=true,Text="Geskinnt-Nachfolger-ID (0 = unbekannt; vorher lernen)"});flow.Controls.Add(successor);successor.Value=old==null ? 0 : old.SuccessorId;
            flow.Controls.Add(new Label {AutoSize=true,MaximumSize=new Size(420,0),Text="Liest nur das offene Fenster. Kein Skin-Test, keine Spieleingaben.\nDie ID beweist nicht, dass Skinnen moeglich ist. Aenderungen gelten ab dem naechsten LIVE-Start."});
            var buttons=new FlowLayoutPanel {AutoSize=true};var save=new Button {Text="Speichern",DialogResult=DialogResult.OK};var cancel=new Button {Text="Abbrechen",DialogResult=DialogResult.Cancel};buttons.Controls.Add(save);buttons.Controls.Add(cancel);flow.Controls.Add(buttons);AcceptButton=save;CancelButton=cancel;
            if(old!=null){var forget=new Button {Text="Vergessen",DialogResult=DialogResult.OK};forget.Click+=delegate{Forget=true;};buttons.Controls.Add(forget);}
        }
    }
}
