using System;
using System.IO;
using System.Collections.Generic;
using System.Reflection;
using System.Web.Script.Serialization;
using System.Windows.Forms;
namespace LuaActions {
    // Translate display text only. Script keys, route directions, user-entered
    // monster/item names and serialized profiles retain their original values.
    internal static class UiEnglish {
        static Dictionary<string,string> translations=new Dictionary<string,string>();
        static List<string> fragments=new List<string>();
        static readonly HashSet<Control> attached=new HashSet<Control>();
        static bool installed;static DateTime nextScan;
        public static void Install(string root) {
            string file=Path.Combine(root,"ui-english.json");
            if(File.Exists(file)){translations=new JavaScriptSerializer().Deserialize<Dictionary<string,string>>(File.ReadAllText(file));fragments=new List<string>(translations.Keys);fragments.Sort((a,b)=>b.Length.CompareTo(a.Length));}
            if(installed)return;installed=true;
            Application.Idle+=delegate {
                if(DateTime.UtcNow<nextScan)return;nextScan=DateTime.UtcNow.AddSeconds(1);
                foreach(Form form in Application.OpenForms)Attach(form);
            };
        }
        public static string Text(string value) {
            if(String.IsNullOrEmpty(value))return value;
            string exact;if(translations.TryGetValue(value,out exact))return exact;
            foreach(string key in fragments)if(key.Length>=8 && value.IndexOf(key,StringComparison.Ordinal)>=0)value=value.Replace(key,translations[key]);
            return value;
        }
        public static void Attach(Control control) {
            if(!attached.Add(control))return;
            control.Disposed+=delegate{attached.Remove(control);};
            control.ControlAdded+=delegate(object sender,ControlEventArgs e){Attach(e.Control);};
            var textBox=control as TextBoxBase;
            bool displayText=textBox!=null && textBox.ReadOnly && control.Font.Name!="Consolas";
            if((!(control is TextBoxBase) || displayText) && !(control is ComboBox) && !(control is ListBox) && !(control is NumericUpDown)) {
                control.Text=Text(control.Text);
                control.TextChanged+=delegate {string translated=Text(control.Text);if(control.Text!=translated)control.Text=translated;};
            }
            var combo=control as ComboBox;if(combo!=null){combo.FormattingEnabled=true;combo.Format+=delegate(object sender,ListControlConvertEventArgs e){if(e.Value is string)e.Value=Text((string)e.Value);};}
            var list=control as ListBox;if(list!=null){list.FormattingEnabled=true;list.Format+=delegate(object sender,ListControlConvertEventArgs e){if(e.Value!=null)e.Value=Text(e.Value.ToString());};}
            var grid=control as DataGridView;if(grid!=null) {
                foreach(DataGridViewColumn column in grid.Columns){column.HeaderText=Text(column.HeaderText);column.ToolTipText=Text(column.ToolTipText);}
                grid.ColumnAdded+=delegate(object sender,DataGridViewColumnEventArgs e){e.Column.HeaderText=Text(e.Column.HeaderText);e.Column.ToolTipText=Text(e.Column.ToolTipText);};
                grid.CellFormatting+=delegate(object sender,DataGridViewCellFormattingEventArgs e){if(e.Value is string && grid.Columns[e.ColumnIndex].ReadOnly)e.Value=Text((string)e.Value);};
            }
            foreach(Control child in control.Controls)Attach(child);
            foreach(FieldInfo field in control.GetType().GetFields(BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public))if(field.FieldType==typeof(ToolTip)) {
                var tips=field.GetValue(control) as ToolTip;if(tips!=null)TranslateTips(control,tips);
            }
        }
        static void TranslateTips(Control parent,ToolTip tips){foreach(Control child in parent.Controls){string tip=tips.GetToolTip(child);if(!String.IsNullOrEmpty(tip))tips.SetToolTip(child,Text(tip));TranslateTips(child,tips);}}
    }
}
