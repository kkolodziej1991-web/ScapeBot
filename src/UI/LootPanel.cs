using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace LuaActions
{
    public sealed class LootPanel : UserControl
    {
        readonly string root;readonly bool persist;readonly Func<GameChoice> game;readonly Action<string> log;
        LootOptions options;
        readonly NamedLootPanel named;
        readonly LootOverview overview;
        readonly Action<LootOptions> testLoot;
        readonly Action<bool> importing;
        readonly Label containerSummary=new Label {Dock=DockStyle.Fill};
        readonly TabControl pages=new AccentTabControl {Dock=DockStyle.Fill};
        int containerPid;
        Dictionary<int,string> clientNames;
        int namesPid;
        bool loadingNames;
        readonly ListBox containers=new ListBox {Dock=DockStyle.Fill};
        readonly Label note=new Label {Dock=DockStyle.Bottom,Height=36,Padding=new Padding(4,3,4,0)};
        readonly Dictionary<int,ContainerUiWindow> containerWindows=new Dictionary<int,ContainerUiWindow>();
        bool sortingListLinked;LootSets lootSets;LootSetsPanel lootSetsPanel;Func<List<LootSortRule>> sortingRules;TabControl legacyPages;TabPage inactiveAdvanced,liveBehaviorTab,containerPage;
        public void SetSortingListLinked(bool linked){sortingListLinked=linked;Changed(false);}
        public void ShowBehavior(){if(liveBehaviorTab!=null){pages.SelectedTab=liveBehaviorTab;}else pages.SelectedIndex=pages.TabPages.Count-1;}public void AddBehaviorPage(Control behavior){var page=new TabPage("Behavior") {AutoScroll=true};page.Controls.Add(behavior);pages.TabPages.Add(page);}
        public LootPanel(string root,bool persist,Func<GameChoice> game,Action<string> log,Action<LootOptions> testLoot=null,Action<bool> importing=null)
        {
            this.root=root;this.persist=persist;this.game=game;this.log=log;this.testLoot=testLoot;this.importing=importing;Dock=DockStyle.Fill;
            try {options=persist ? LootOptions.Load(root) : new LootOptions();} catch(Exception e) {options=new LootOptions();log("Loot settings: "+e.Message);}
            options.AutomaticSlots=true;
            var setup=new TableLayoutPanel {Dock=DockStyle.Fill,Padding=new Padding(4),ColumnCount=1,RowCount=4};
            setup.RowStyles.Add(new RowStyle(SizeType.Absolute,30));setup.RowStyles.Add(new RowStyle(SizeType.Absolute,36));setup.RowStyles.Add(new RowStyle(SizeType.Percent,100));setup.RowStyles.Add(new RowStyle(SizeType.Absolute,56));
            var instruction=new Label {Dock=DockStyle.Fill,Padding=new Padding(2,5,0,0),Text="Open a corpse and destination bag, read containers and assign both once."};
            var buttons=new FlowLayoutPanel {Dock=DockStyle.Fill,WrapContents=false};
            Add(buttons,"Read containers",ReadContainers);
            Add(buttons,"Assign as corpse",delegate {AssignContainer(false);});
            Add(buttons,"Assign as destination bag",delegate {AssignContainer(true);});
            Add(buttons,"Test looting",TestOpenedCorpse);
            Add(buttons,"Learn corpse type",LearnOpenedCorpse);
            FormatContainers(containers);
            setup.Controls.Add(instruction,0,0);setup.Controls.Add(buttons,0,1);setup.Controls.Add(containers,0,2);setup.Controls.Add(containerSummary,0,3);
            var home=new TabPage("Overview");var selection=new TabPage("Items");var calibration=new TabPage("Containers");
            containerPage=calibration;overview=new LootOverview(options,delegate {Changed();},delegate {pages.SelectedIndex=1;},delegate {pages.SelectedIndex=2;},TestOpenedCorpse);
            named=new NamedLootPanel(options,delegate {Changed();},delegate {RefreshClientNames(true);},log,ImportFromBackpack);
            home.Controls.Add(overview);selection.Controls.Add(named);calibration.Controls.Add(setup);
            pages.TabPages.AddRange(new[]{home,selection,calibration});Controls.Add(pages);Controls.Add(note);
            pages.SelectedIndexChanged+=delegate {overview.RefreshState();};
            Changed(false);
            VisibleChanged+=delegate {if(Visible)RefreshClientNames(false);};
        }
        public void ConfigureSortingBaseline(Func<List<LootSortRule>> rules){sortingRules=rules;sortingListLinked=true;lootSets=new LootSets(root,persist);lootSetsPanel=new LootSetsPanel(lootSets,rules,delegate{pages.SelectedTab=containerPage;});pages.TabPages[0].Controls.Remove(overview);pages.TabPages[0].Controls.Add(lootSetsPanel);var advanced=pages.TabPages[1];advanced.Text="Advanced";advanced.Controls.Remove(named);legacyPages=new AccentTabControl {Dock=DockStyle.Fill};var monster=new TabPage("Monster items");monster.Controls.Add(named);var behavior=new TabPage("Settings");var original=pages.TabPages[pages.TabPages.Count-1];if(original.Text=="Behavior"){while(original.Controls.Count>0)behavior.Controls.Add(original.Controls[0]);pages.TabPages.Remove(original);original.Dispose();}var legacy=new TabPage("Legacy setup");legacy.Controls.Add(overview);legacyPages.TabPages.AddRange(new[]{monster,behavior,legacy});advanced.Controls.Add(legacyPages);inactiveAdvanced=advanced;inactiveAdvanced.Enabled=false;pages.TabPages.Remove(advanced);liveBehaviorTab=new TabPage("Settings");while(behavior.Controls.Count>0)liveBehaviorTab.Controls.Add(behavior.Controls[0]);pages.TabPages.Add(liveBehaviorTab);Changed(false);}
        public Control LootSetSelector(){return LootSetsPanel.Selector(lootSets);}
        protected override void Dispose(bool disposing){if(disposing&&inactiveAdvanced!=null)inactiveAdvanced.Dispose();base.Dispose(disposing);}
        public void RefreshClientNames(bool force) {
            if(!persist || !IsHandleCreated || loadingNames)return;
            var choice=game();if(choice==null)return;
            if(!force && namesPid==choice.Pid && clientNames!=null)return;
            clientNames=null;loadingNames=true;int pid=choice.Pid;
            note.Text="Reading item names from the client...";
            System.Threading.ThreadPool.QueueUserWorkItem(delegate {
                Dictionary<int,string> result=null;string error=null;
                try {using(var connection=new ClientData(pid))result=connection.ItemNames();}catch(Exception e){error=e.Message;}
                if(IsDisposed || !IsHandleCreated)return;
                try {BeginInvoke((Action)delegate {
                    if(IsDisposed)return;loadingNames=false;
                    var current=game();if(current==null || current.Pid!=pid){RefreshClientNames(false);return;}
                    if(error!=null){note.Text="Client-Itemliste: "+error+" Reload under Items.";log(note.Text);return;}
                    clientNames=result;namesPid=pid;Changed();named.Render();
                    log(result.Count+" client item names loaded. All selected items use one destination bag.");
                });}catch(InvalidOperationException){}
            });
        }
        static void Add(FlowLayoutPanel panel,string text,Action action) {var button=new Button {Text=text,AutoSize=true};button.Click+=delegate {action();};panel.Controls.Add(button);}
        void FormatContainers(ListBox list) {
            list.FormattingEnabled=true;list.Format+=delegate(object sender,ListControlConvertEventArgs e) {
                var c=e.ListItem as ContainerSnapshot;if(c!=null) {
                    ContainerUiWindow window;string state="UI not read";
                    if(containerWindows.TryGetValue(c.Id,out window)) {
                        if(!window.IdentityMatched || window.Bounds.Width<=0 || window.Bounds.Height<=0)state="NOT VISIBLE";
                        else {
                            int visible=0,free=0;
                            foreach(var slot in window.Slots)if(slot.IdentityMatched&&slot.Visible&&slot.Unobstructed){visible++;if(slot.ItemId==0)free++;}
                            state=visible+" visible slots, "+free+" free";
                        }
                    }
                    e.Value=c.Name+" - "+c.Items.Length+" occupied slots (window "+c.Id+"; "+state+")";
                }
            };
        }
        void Changed(bool save=true) {
            if(clientNames!=null && AutomaticLootNames.Apply(options,clientNames)>0 && named!=null)named.Render();
            if(overview!=null)overview.RefreshState();
            containerSummary.Text="Corpse: "+(options.CorpseContainerId<0 ? "not assigned" : "Window "+options.CorpseContainerId)+"   |   Destination: "+(options.DestinationContainerId<0 ? "not assigned" : (options.DestinationBagName ?? "Backpack")+" (window "+options.DestinationContainerId+")")+"\nSlots and click positions are read automatically from the visible client window.";
            try {
                if(save && persist)options.Save(root);
                options.Validate();note.Text=options.Enabled ? "Item loot ON: automatic slots in assigned windows; arrival is verified.\nOpen a corpse and press the test button to check setup." : options.SpecialLootWhenGoldOnly ? "Item loot OFF: normal corpses yield gold only; recognized special monsters transfer extra loot.\nOne destination bag for all items. Settings save automatically." : "Item loot OFF: gold only. You can still test an opened corpse.\nOne destination bag for all items. Settings save automatically.";
            }
            catch(Exception e) {note.Text=e.Message;}
            if(sortingListLinked)note.Text="Loot items from the active loot set. Corpse and destination: Containers.";
        }
        public LootOptions Snapshot() {var copy=options.Copy();copy.Validate();return copy;}
        public string SetupSummary {get{return (options.Enabled?"Selected item loot enabled":"Gold / corpse clicks")+"\nCorpse window: "+options.CorpseContainerId+"  |  Destination: "+options.DestinationContainerId+"\nPer-monster item selections are retained.";}}
        public LootOptions SortingListSnapshot(List<LootSortRule> rules){var copy=options.Copy();copy.RuntimeSortingItemIds=lootSets==null?new List<int>():lootSets.Selected(rules);if(lootSets==null)foreach(var rule in rules)if(!copy.RuntimeSortingItemIds.Contains(rule.ItemId))copy.RuntimeSortingItemIds.Add(rule.ItemId);if(copy.RuntimeSortingItemIds.Count==0)throw new InvalidOperationException("No items are enabled in the active loot set. Check items under Looting / Overview.");copy.Enabled=true;copy.SpecialLootWhenGoldOnly=false;copy.Validate();return copy;}
        bool ImportFromBackpack(string monster)
        {
            var choice=game();if(choice==null)throw new InvalidOperationException("Select the logged-in client above first.");
            int pid=choice.Pid;
            if(importing!=null)importing(true);
            try {
                using(var picker=new BackpackLootForm(monster,delegate(bool names) {
                    using(var connection=new ClientData(pid)) {
                        var result=new BackpackLootSnapshot {Pid=pid,Character=connection.Player().Name,Containers=connection.Containers()};
                        if(names)try{result.Names=connection.ItemNames();}catch(Exception e){result.Notice="Item names unavailable; use the slot number and edit the name. "+e.Message;}
                        return result;
                    }
                },options.KnownIds())) {
                    if(picker.ShowDialog(FindForm())!=DialogResult.OK)return false;
                    if(game()==null || game().Pid!=pid)throw new InvalidOperationException("Client gewechselt; Items erneut auslesen.");
                    var draft=options.Copy();BackpackLootImport.Add(draft,monster,picker.Selection);
                    if(persist)draft.Save(root);
                    options.MonsterRules=draft.MonsterRules;Changed(false);return true;
                }
            }finally{if(importing!=null)importing(false);}
        }
        internal void ShowCalibrationForSmokeTest() {pages.SelectedTab=containerPage;}
        internal void ShowNamesForSmokeTest() {pages.SelectedIndex=0;}
        internal void ShowItemsForSmokeTest() {pages.SelectedIndex=1;}
        void TestOpenedCorpse() {
            try {if(testLoot==null)throw new InvalidOperationException("Loot testing is only available in the normal application.");var copy=sortingRules==null?options.Copy():SortingListSnapshot(sortingRules());copy.Enabled=true;copy.Validate();testLoot(copy);}
            catch(Exception e){note.Text=e.Message;log("Loot-Test: "+e.Message);}
        }
        void LearnOpenedCorpse() {
            try {
                var expected=containers.SelectedItem as ContainerSnapshot;var choice=game();
                if(expected==null || choice==null || choice.Pid!=containerPid)throw new InvalidOperationException("Read windows and select the opened corpse.");
                if(!(new ContainerUiWindow {Container=expected}).CorpseCandidate)throw new InvalidOperationException("Select a corpse rather than a bag.");
                var old=options.LearnedCorpses==null ? null : options.LearnedCorpses.Find(c=>c.Id==expected.ItemId);
                using(var form=new CorpseLearningForm(expected,old,LootCatalog.NormalizeMonster(expected.Name))) {
                    if(form.ShowDialog(FindForm())!=DialogResult.OK)return;
                    if(game()==null || game().Pid!=containerPid)throw new InvalidOperationException("Client gewechselt; erneut auslesen.");
                    ContainerSnapshot current=null;
                    using(var data=new ClientData(containerPid))foreach(var c in data.Containers())if(c.Id==expected.Id)current=c;
                    var draft=options.Copy();
                    if(form.Forget)draft.ForgetCorpse(expected.ItemId);
                    else draft.LearnCorpse(expected,current,form.Monster,form.Skin,form.Tool,form.Successor);
                    if(persist)draft.Save(root);options.LearnedCorpses=draft.LearnedCorpses;Changed(false);
                    note.Text=(form.Forget ? "Vergessen: " : "Gelernt: ")+form.Monster+" | ID "+expected.ItemId+" | "+(form.Forget ? "Definition entfernt" : form.Skin)+". Gilt ab naechstem LIVE-Start.";log(note.Text);
                }
            }catch(Exception e){note.Text=e.Message;log("Learn corpse: "+e.Message);}
        }
        void ReadContainers() {
            try {var choice=game();if(choice==null) throw new InvalidOperationException("Select a client first.");using(var connection=new ClientData(choice.Pid)) {
                    var ui=connection.ContainerUi();containerWindows.Clear();foreach(var window in ui.Windows)containerWindows[window.Container.Id]=window;
                    containers.Items.Clear();foreach(var window in ui.Windows)containers.Items.Add(window.Container);containerPid=choice.Pid;
                }note.Text="Assign only windows with visible slots. NOT VISIBLE means you must expand the container or switch to its active sidebar.";}
            catch(Exception e) {note.Text=e.Message;log("Loot data: "+e.Message);}
        }
        void AssignContainer(bool destination) {
            try {
                var old=containers.SelectedItem as ContainerSnapshot;var choice=game();
                if(old==null || choice==null || choice.Pid!=containerPid)throw new InvalidOperationException("Read containers and select the required window.");
                using(var connection=new ClientData(choice.Pid))foreach(var window in connection.ContainerUi().Windows) {
                    var c=window.Container;if(c.Id==old.Id && c.Instance==old.Instance && c.ItemId==old.ItemId) {
                    if(!window.IdentityMatched || window.Bounds.Width<=0 || window.Bounds.Height<=0)
                        throw new InvalidOperationException("Window "+c.Id+" ("+c.Name+") is not visible in the client. Expand the container or switch to its side panel, then read again.");
                    if(destination) {
                        bool free=false;foreach(var slot in window.Slots)if(slot.ItemId==0&&slot.IdentityMatched&&slot.Visible&&slot.Unobstructed){free=true;break;}
                        if(!free)throw new InvalidOperationException("The destination bag has no visible, unobstructed free slot. Expand the window to expose a free slot.");
                    }
                    if(destination){options.AssignDestination(c);}
                    else {options.AssignCorpse(c);}
                    Changed();
                    note.Text=destination ? "Destination: "+c.Name+" (window "+c.Id+"). Item slots are read automatically." : "Corpse: "+c.Name+" (window "+c.Id+"). Close, Back and item slots are read automatically.";
                    if(options.CorpseContainerId<0 || options.DestinationContainerId<0)note.Text+="\nThe other window assignment is missing; read and assign it too.";
                    log("Loot assignment: corpse window "+options.CorpseContainerId+", destination bag "+options.DestinationContainerId+". Automatic item slots; no grid recording needed.");
                    return;
                }}
                throw new InvalidOperationException("Window changed; read again.");
            }catch(Exception e){note.Text=e.Message;}
        }
    }
}
