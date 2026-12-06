using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace LuaActions
{
    public sealed class NamedLootPanel : UserControl
    {
        readonly LootOptions options;
        readonly Action changed;
        readonly Action<string> log;
        readonly Func<string,bool> importBackpack;
        readonly ComboBox monster=new ComboBox {Width=280,DropDownStyle=ComboBoxStyle.DropDown};
        readonly DataGridView loot=new DataGridView {Dock=DockStyle.Fill,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,AllowUserToAddRows=false,AllowUserToDeleteRows=false,RowHeadersVisible=false,SelectionMode=DataGridViewSelectionMode.FullRowSelect,MultiSelect=false};
        readonly Label message=new Label {Dock=DockStyle.Bottom,Height=48,Padding=new Padding(2,3,2,0)};
        readonly Button download=new Button {Text="Load from TibiaScape",AutoSize=true};
        readonly Button backpack=new Button {Text="Add item from backpack",AutoSize=true};
        bool loading,downloading;
        public MonsterLootRule SelectedMonster {get {
            string text=monster.Text.Trim();Uri requested=null;try{requested=LootCatalog.MonsterUri(text);}catch(ArgumentException){}
            foreach(var rule in options.MonsterRules)if(String.Equals(rule.Monster,text,StringComparison.OrdinalIgnoreCase) || (requested!=null && String.Equals(rule.SourceUrl,requested.AbsoluteUri,StringComparison.OrdinalIgnoreCase)))return rule;
            return null;
        }}
        public NamedLootPanel(LootOptions options,Action changed,Action refreshNames,Action<string> log,Func<string,bool> importBackpack=null)
        {
            this.options=options;this.changed=changed;this.log=log;this.importBackpack=importBackpack;
            Dock=DockStyle.Fill;Padding=new Padding(4);
            var top=new FlowLayoutPanel {Dock=DockStyle.Top,AutoSize=true};
            top.Controls.Add(new Label {Text="Monster / library URL:",AutoSize=true,Padding=new Padding(0,6,0,0)});top.Controls.Add(monster);top.Controls.Add(download);
            var help=new Label {Dock=DockStyle.Top,Height=28,Padding=new Padding(0,4,0,0),Text="Select items; assign your destination once under Containers."};
            var actions=new FlowLayoutPanel {Dock=DockStyle.Bottom,AutoSize=true};
            actions.Controls.Add(backpack);backpack.Enabled=importBackpack!=null;backpack.Click+=delegate {ImportBackpack();};
            var refresh=new Button {Text="Reload client item names",AutoSize=true};refresh.Click+=delegate {refreshNames();};actions.Controls.Add(refresh);
            loot.Columns.Add(new DataGridViewCheckBoxColumn {Name="take",HeaderText="Loot",FillWeight=15});
            loot.Columns.Add(new DataGridViewTextBoxColumn {Name="name",HeaderText="Item",ReadOnly=true,FillWeight=45});
            loot.Columns.Add(new DataGridViewTextBoxColumn {Name="status",HeaderText="Item recognition",ReadOnly=true,FillWeight=40});
            loot.CurrentCellDirtyStateChanged+=delegate {if(loot.IsCurrentCellDirty)loot.CommitEdit(DataGridViewDataErrorContexts.Commit);};
            loot.CellValueChanged+=delegate(object sender,DataGridViewCellEventArgs e) {
                if(loading || e.RowIndex<0 || e.ColumnIndex!=0)return;
                var item=loot.Rows[e.RowIndex].Tag as NamedLootItem;if(item==null || (item.Slug=="gold-coin" && !item.CapturedFromContainer))return;
                item.Selected=Convert.ToBoolean(loot.Rows[e.RowIndex].Cells[0].Value);changed();
            };
            Controls.Add(loot);Controls.Add(actions);Controls.Add(message);Controls.Add(help);Controls.Add(top);
            monster.SelectedIndexChanged+=delegate {Render();};monster.TextChanged+=delegate {Render();};download.Click+=delegate {Download();};
            options.MergeCatalog(LootCatalog.Dragon());Reload("Dragon");
        }
        void Reload(string name)
        {
            monster.Items.Clear();foreach(var rule in options.MonsterRules)monster.Items.Add(rule);
            for(int i=0;i<monster.Items.Count;i++)if(String.Equals(((MonsterLootRule)monster.Items[i]).Monster,name,StringComparison.OrdinalIgnoreCase)){monster.SelectedIndex=i;break;}
        }
        void ImportBackpack()
        {
            if(downloading || importBackpack==null)return;
            try {string name=SelectedMonster==null ? BackpackLootImport.MonsterName(monster.Text) : SelectedMonster.Monster;
                if(importBackpack(name)){Reload(name);Render();log("Custom backpack items for "+name+" uebernommen. Auswahl gilt beim naechsten Jagdstart.");}
            }catch(Exception e){message.Text=e.Message;log("Backpack item: "+e.Message);}
        }
        public void Render()
        {
            loading=true;
            try {
                loot.Rows.Clear();
                if(downloading){message.Text="Loot table for "+monster.Text+" is loading ...";return;}
                var rule=SelectedMonster;
                if(rule==null){message.Text="No list yet: use 'Load from TibiaScape' or 'Add item from backpack'.\nExisting monster selections remain saved.";return;}
                foreach(var item in rule.Items) {
                    bool gold=item.Slug=="gold-coin" && !item.CapturedFromContainer;int n=loot.Rows.Add(gold || item.Selected,item.Name,gold ? "Automatic (gold)" : item.CapturedFromContainer ? "Added from backpack" : item.ClientId>0 ? "Recognized" : "Not yet recognized in the client catalog");
                    loot.Rows[n].Tag=item;if(gold)loot.Rows[n].Cells[0].ReadOnly=true;
                }
                message.Text=rule.LootNovelItems
                    ? "Variant extras enabled: this corpse is compared with "+rule.CompareLootWith+". Items outside the complete base list are collected, excluding containers.\nExact monster names prevent this rule from applying to normal corpses."
                    : (String.IsNullOrEmpty(rule.SourceUrl) ? "Custom monster loot list from backpack items." : "Library: "+rule.SourceUrl)+"\nSelections are saved automatically and apply on the next start. Custom items survive reloading.";
            } finally {loading=false;}
        }
        void Download()
        {
            if(downloading)return;
            string requested=monster.Text;
            try {LootCatalog.MonsterUri(requested);}catch(Exception e){message.Text=e.Message;return;}
            downloading=true;download.Enabled=false;backpack.Enabled=false;monster.Enabled=false;Render();
            ThreadPool.QueueUserWorkItem(delegate {
                MonsterLootRule result=null;string error=null;
                try {result=LootCatalog.Download(requested);}catch(Exception e){error=e.Message;}
                if(IsDisposed || !IsHandleCreated)return;
                try {BeginInvoke((Action)delegate {
                    if(IsDisposed)return;downloading=false;download.Enabled=true;backpack.Enabled=importBackpack!=null;monster.Enabled=true;
                    if(error!=null){Render();message.Text="Library: "+error+(SelectedMonster==null ? "\nNo list loaded for this entry." : "\nShowing: saved list for "+SelectedMonster.Monster+".");log(message.Text);return;}
                    try {var merged=options.MergeCatalog(result);Reload(merged.Monster);changed();log("Loot-Library: "+merged.Monster+", "+merged.Items.Count+" Items geladen.");}catch(Exception e){Render();message.Text=e.Message;}
                });}catch(InvalidOperationException){}
            });
        }
        internal static void SelectionSmokeTest() {
            var options=new LootOptions();options.MergeCatalog(new MonsterLootRule {Monster="Troll",SourceUrl="https://tibiascape.com/library/monsters/troll",Items=new System.Collections.Generic.List<NamedLootItem>{new NamedLootItem {Name="spear",Slug="spear",Selected=true,ClientId=3277}}});
            options.AssignItem("spear",3277);options.MonsterRules[0].Items[0].Selected=true;
            using(var panel=new NamedLootPanel(options,delegate{},delegate{},delegate{})) {
                panel.monster.SelectedIndex=0;panel.Render();
                if(panel.SelectedMonster==null || panel.SelectedMonster.Monster!="Troll" || panel.loot.Rows.Count!=1)throw new Exception("Saved Troll list not rendered.");
                panel.monster.Text="wyvern";panel.Render();
                if(panel.SelectedMonster!=null || panel.loot.Rows.Count!=0 || !options.MonsterRules[0].Items[0].Selected)throw new Exception("Typing a new monster retained or modified a different monster's rows.");
                panel.monster.Text="https://tibiascape.com/library/monsters/troll";panel.Render();
                if(panel.SelectedMonster!=options.MonsterRules[0] || panel.loot.Rows.Count!=1)throw new Exception("Full URL did not resolve the correct saved list.");
                panel.downloading=true;panel.Render();if(panel.loot.Rows.Count!=0)throw new Exception("Pending download exposed old rows.");
            }
            Console.WriteLine("PASS: monster editor clears stale rows for typed names and resolves saved URL selections without changing choices.");
        }
    }
}
