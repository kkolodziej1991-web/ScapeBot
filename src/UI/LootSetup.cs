using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace LuaActions
{
    public static class LootSetup
    {
        // Manual pointing selects a specific slot in an explicitly assigned
        // window. Save its measured centre so cursor offsets cannot accumulate
        // into an incorrect pitch several rows below the first slot.
        public static Point CapturePoint(LootOptions options,ContainerUiSnapshot snapshot,int step,Point pointer) {
            if(step<0 || step>4)throw new ArgumentException("Unbekannter Aufnahmeschritt.");
            bool destination=step>=3;
            int id=destination ? options.DestinationContainerId : options.CorpseContainerId;
            if(id<0)throw new InvalidOperationException("Read and assign the matching window first.");
            ContainerUiWindow window=null;
            foreach(var candidate in snapshot.Windows)if(candidate.Container.Id==id) {
                if(window!=null)throw new InvalidOperationException("Window assignment is ambiguous; read windows again.");
                window=candidate;
            }
            if(window==null || !window.IdentityMatched || (destination ? window.Container.ItemId!=options.DestinationBagType :
                !window.CorpseCandidate && !options.KnownIds().Contains(window.Container.ItemId)))
                throw new InvalidOperationException("Window "+id+" no longer matches the assignment. Read windows and reassign.");
            if(window.Container.FirstIndex!=0)throw new InvalidOperationException("Vor der Aufnahme zur ersten Containerseite wechseln.");
            if(step==2) {
                if(!window.CloseUnobstructed || !window.CloseBounds.Contains(pointer))
                    throw new InvalidOperationException("Point at the Close button of the assigned corpse window.");
                return new Point(window.CloseBounds.X+window.CloseBounds.Width/2,window.CloseBounds.Y+window.CloseBounds.Height/2);
            }
            int index=step==1 || step==4 ? 1 : 0;
            foreach(var slot in window.Slots)if(slot.Slot==index && slot.IdentityMatched && slot.Visible && slot.Unobstructed && slot.Bounds.Contains(pointer))
                return new Point(slot.Bounds.X+slot.Bounds.Width/2,slot.Bounds.Y+slot.Bounds.Height/2);
            throw new InvalidOperationException("Point at item slot "+(index+1)+" in assigned window "+id+". Scroll to the top; the slot must be visible.");
        }
        public static List<string> Issues(LootOptions options) {
            var issues=new List<string>();int unmapped=0;
            try {options.ValidateNamedRules();options.PriorityIds();}
            catch(ArgumentException e){issues.Add(e.Message);return issues;}
            foreach(var rule in options.MonsterRules ?? new List<MonsterLootRule>())foreach(var item in rule.Items)if(item.Selected && item.ClientId==0)unmapped++;
            if(unmapped>0)issues.Add("1. For "+unmapped+" selected items, client names are missing. Select a client and load its item list under Items.");
            if(options.CorpseContainerId<0 || options.DestinationContainerId<0 || options.DestinationBagType<1 || options.CorpseContainerId==options.DestinationContainerId)
                issues.Add("2. Assign the corpse window and your destination bag under Setup.");
            try {if(!options.AutomaticSlots){options.CorpseGrid.Validate(options.Width,options.Height);options.BagGrid.Validate(options.Width,options.Height);}}
            catch(ArgumentException){issues.Add("3. Record click positions and visible grids under Setup.");}
            if(!options.AutomaticSlots && (options.Width<100 || options.Height<100 || options.CloseX<0 || options.CloseY<0 || options.CloseX>=options.Width || options.CloseY>=options.Height))
                issues.Add("3. Record the corpse window Close button.");
            if(issues.Count==0)try{var copy=options.Copy();copy.Enabled=true;copy.Validate();}catch(ArgumentException e){issues.Add(e.Message);}
            return issues;
        }
        // Gold-only mode may deliberately contain selected items that are not
        // mapped in the current client catalog. Special-variant loot does not
        // need those normal selections, but it still needs the assigned,
        // verified corpse and destination containers.
        public static List<string> SpecialIssues(LootOptions options) {
            var issues=new List<string>();
            try {
                var copy=options.Copy();copy.Enabled=false;copy.SpecialLootWhenGoldOnly=true;copy.Validate();
            } catch(ArgumentException e) {issues.Add(e.Message);}
            return issues;
        }
        public static bool Enable(LootOptions options) {if(Issues(options).Count>0)return false;options.Enabled=true;return true;}
    }
    public sealed class LootOverview : UserControl
    {
        readonly LootOptions options;readonly Action changed;
        readonly Label state=new Label {AutoSize=true,Font=new Font(SystemFonts.DefaultFont,FontStyle.Bold)};
        readonly Label status=new Label {AutoSize=true,MaximumSize=new Size(850,0)};
        readonly CheckBox nested=new CheckBox {AutoSize=true,Text="Search bags inside corpses"};
        readonly CheckBox specialGold=new CheckBox {AutoSize=true,Text="Loot special-monster extras even in gold-only mode"};
        readonly Button enable=new Button {Text="Enable item looting",AutoSize=true};
        readonly ToolTip enableHint=new ToolTip();
        bool syncing;
        public LootOverview(LootOptions options,Action changed,Action items,Action setup,Action test=null) {
            this.options=options;this.changed=changed;Dock=DockStyle.Fill;AutoScroll=true;
            var flow=new FlowLayoutPanel {Dock=DockStyle.Top,AutoSize=true,FlowDirection=FlowDirection.TopDown,WrapContents=false,Padding=new Padding(12)};
            flow.Controls.Add(state);
            flow.Controls.Add(new Label {AutoSize=true,Text="Gold only: no item setup needed. The hunt profile uses corpse right-clicks.",Margin=new Padding(3,8,3,10)});
            var buttons=new FlowLayoutPanel {AutoSize=true};
            var select=new Button {Text="1. Select items",AutoSize=true};select.Click+=delegate{items();};buttons.Controls.Add(select);
            var calibrate=new Button {Text="2. Assign corpse and destination bag",AutoSize=true};calibrate.Click+=delegate{setup();};buttons.Controls.Add(calibrate);flow.Controls.Add(buttons);
            if(test!=null){var preview=new Button {Text="Test looting the open corpse",AutoSize=true};preview.Click+=delegate{test();};flow.Controls.Add(preview);flow.Controls.Add(new Label {AutoSize=true,Text="This test moves selected items and closes the corpse afterward. F8 stops it."});}
            nested.CheckedChanged+=delegate{if(!syncing){options.SearchNestedContainers=nested.Checked;changed();}};flow.Controls.Add(nested);
            specialGold.CheckedChanged+=delegate{if(!syncing){options.SpecialLootWhenGoldOnly=specialGold.Checked;changed();}};flow.Controls.Add(specialGold);
            status.Margin=new Padding(3,12,3,12);flow.Controls.Add(status);
            var modes=new FlowLayoutPanel {AutoSize=true};
            enable.Click+=delegate {if(LootSetup.Enable(options))changed();else RefreshState();};modes.Controls.Add(enable);
            var gold=new Button {Text="Use gold only",AutoSize=true};gold.Click+=delegate {options.Enabled=false;changed();};modes.Controls.Add(gold);flow.Controls.Add(modes);
            flow.Controls.SetChildIndex(modes,2);
            flow.Controls.Add(new Label {AutoSize=true,MaximumSize=new Size(850,0),Text="Saved automatically. Changes apply at the next hunt start.\nClick positions are read from the client. Keep the destination bag open with free slots visible.\nClose the corpse window before hunting. Gold needs no item setup.",Margin=new Padding(3,10,3,3)});
            Controls.Add(flow);RefreshState();
        }
        public void RefreshState() {
            syncing=true;nested.Checked=options.SearchNestedContainers;specialGold.Checked=options.SpecialLootWhenGoldOnly;syncing=false;
            state.ForeColor=SystemColors.ControlText;nested.Enabled=true;
            var issues=LootSetup.Issues(options);
            var specialIssues=LootSetup.SpecialIssues(options);
            state.Text=options.Enabled ? "Item looting: ON" : "Item looting: OFF â€” gold only";
            if(issues.Count==0)status.Text="Setup complete. Special monster extra loot is enabled with item loot, even with no items selected.\nNormal monsters: selected items only; gold remains automatic.";
            else status.Text="Still required:\n"+String.Join("\n",issues.ToArray());
            if(options.SpecialLootWhenGoldOnly && !options.Enabled)status.Text+="\nSpecial monster extra loot in gold-only mode: ON. Normal corpses remain gold only. Base names come from the hunt profile; library lists refine normal drops.";
            status.ForeColor=issues.Count==0 ? Color.DarkGreen : SystemColors.ControlText;
            enable.Text=issues.Count==0 ? "Enable item looting" : "Item loot unavailable";
            enableHint.SetToolTip(enable,issues.Count==0 ? "Setup complete." : String.Join("\n",issues.ToArray()));
            enable.Enabled=!options.Enabled && issues.Count==0;
            specialGold.Enabled=!options.Enabled && specialIssues.Count==0;
            enableHint.SetToolTip(specialGold,specialIssues.Count==0 ? "Recognizes arbitrary prefixes using normal monsters in the hunt profile. Without a base loot list, all non-container items in the special corpse are transferred." : String.Join("\n",specialIssues.ToArray()));
        }
    }
}
