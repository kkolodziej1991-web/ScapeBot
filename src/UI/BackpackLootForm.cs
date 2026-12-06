using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LuaActions
{
    public sealed class BackpackLootForm : Form
    {
        readonly Func<bool,BackpackLootSnapshot> read;
        readonly HashSet<int> corpseIds;
        readonly ComboBox bags=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,Dock=DockStyle.Fill};
        readonly DataGridView items=new DataGridView {Dock=DockStyle.Fill,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,AllowUserToAddRows=false,AllowUserToDeleteRows=false,RowHeadersVisible=false,BackgroundColor=Color.White};
        readonly Label status=new Label {Dock=DockStyle.Fill};
        readonly Button reload=new Button {Text="Rucksaecke erneut auslesen",AutoSize=true};
        readonly Button add=new Button {Text="Add selected items",AutoSize=true,Enabled=false};
        BackpackLootSnapshot snapshot;
        ContainerSnapshot selectedBag;
        bool busy;
        readonly bool singleItem;
        public List<BackpackLootSelection> Selection {get;private set;}
        public BackpackLootForm(string monster,Func<bool,BackpackLootSnapshot> read,HashSet<int> corpseIds,bool singleItem=false)
        {
            this.read=read;this.corpseIds=corpseIds;this.singleItem=singleItem;
            Text="Backpack items for "+monster;Font=new Font("Segoe UI",10);ClientSize=new Size(790,570);MinimumSize=new Size(700,470);StartPosition=FormStartPosition.CenterParent;
            var layout=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=1,RowCount=5,Padding=new Padding(12)};
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute,65));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,34));layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,60));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,38));Controls.Add(layout);
            layout.Controls.Add(new Label {Dock=DockStyle.Fill,Text="For "+monster+": open the backpack in game, select it here and check desired items.\nThe internal ID is copied. You can edit names. Nothing is moved.\nOpen nested bags manually in game, then read again."});
            if(singleItem){Text="Choose rope / multi-tool";add.Text="Use selected tool";((Label)layout.Controls[0]).Text="Open the backpack containing your rope or multi-tool, then select exactly one item.\nSelect the item you normally right-click before using a rope spot.\nKeep this item visible in an open backpack when replaying Rope up points.";}
            layout.Controls.Add(bags);
            items.Columns.Add(new DataGridViewCheckBoxColumn {Name="take",HeaderText="Add",FillWeight=18});
            items.Columns.Add(new DataGridViewTextBoxColumn {Name="slot",HeaderText="Slot",FillWeight=12,ReadOnly=true});
            items.Columns.Add(new DataGridViewTextBoxColumn {Name="name",HeaderText="Item name (editable)",FillWeight=56});
            items.Columns.Add(new DataGridViewTextBoxColumn {Name="count",HeaderText="Count",FillWeight=14,ReadOnly=true});
            layout.Controls.Add(items);layout.Controls.Add(status);
            var buttons=new FlowLayoutPanel {Dock=DockStyle.Fill};buttons.Controls.Add(reload);buttons.Controls.Add(add);var cancel=new Button {Text="Close",AutoSize=true,DialogResult=DialogResult.Cancel};buttons.Controls.Add(cancel);layout.Controls.Add(buttons);CancelButton=cancel;
            bags.FormattingEnabled=true;bags.Format+=delegate(object s,ListControlConvertEventArgs e){var c=e.ListItem as ContainerSnapshot;if(c!=null)e.Value=c.Name+" - "+c.Items.Length+" occupied slots (window "+c.Id+")";};
            bags.SelectedIndexChanged+=delegate{Render();};
            items.CurrentCellDirtyStateChanged+=delegate{if(items.IsCurrentCellDirty)items.CommitEdit(DataGridViewDataErrorContexts.Commit);};
            items.CellValueChanged+=delegate{UpdateButtons();};
            reload.Click+=async delegate{await RefreshBags();};add.Click+=async delegate{await Confirm();};Shown+=async delegate{await RefreshBags();};
            UiEnglish.Attach(this);
        }
        void UpdateButtons(){reload.Enabled=!busy;bags.Enabled=!busy;items.Enabled=!busy;int selected=items.Rows.Cast<DataGridViewRow>().Count(r=>Convert.ToBoolean(r.Cells[0].Value));add.Enabled=!busy&&(singleItem?selected==1:selected>0);}
        internal void Present(BackpackLootSnapshot value)
        {
            snapshot=value;bags.Items.Clear();items.Rows.Clear();selectedBag=null;
            foreach(var bag in value.Containers.Where(c=>BackpackLootImport.IsBag(c,corpseIds)).OrderBy(c=>c.Id))bags.Items.Add(bag);
            if(bags.Items.Count>0)bags.SelectedIndex=0;
            status.Text=value.Character+": "+bags.Items.Count+" open bags. Slot 1 is at the top left; subsequent slots go left to right.\n"+(value.Notice ?? "For unknown names, use the slot number and enter the name yourself.");
            if(bags.Items.Count==0)status.Text="No open bag found. Open the backpack in the client and read again.";
            UpdateButtons();
        }
        void Render()
        {
            items.Rows.Clear();selectedBag=bags.SelectedItem as ContainerSnapshot;
            if(selectedBag!=null)foreach(var item in selectedBag.Items.OrderBy(i=>i.Slot)) {
                string name;if(!snapshot.Names.TryGetValue(item.Id,out name) || String.IsNullOrWhiteSpace(name))name="Item "+item.Id;
                int row=items.Rows.Add(false,selectedBag.FirstIndex+item.Slot+1,name,item.Count);items.Rows[row].Tag=item;
            }
            UpdateButtons();
        }
        async Task RefreshBags()
        {
            if(busy)return;busy=true;UpdateButtons();status.Text="Reading open backpacks and item names ...";
            try {var result=await Task.Run(delegate{return read(true);});if(!IsDisposed)Present(result);}
            catch(Exception e){if(!IsDisposed){snapshot=null;selectedBag=null;bags.Items.Clear();items.Rows.Clear();status.Text="Auslesen: "+e.Message;}}
            finally{busy=false;if(!IsDisposed)UpdateButtons();}
        }
        async Task Confirm()
        {
            if(busy || snapshot==null || selectedBag==null)return;
            try {
                if(!items.EndEdit())throw new InvalidOperationException("Finish editing item names first.");
                var chosen=new List<BackpackLootSelection>();
                foreach(DataGridViewRow row in items.Rows)if(Convert.ToBoolean(row.Cells[0].Value)) {
                    var item=(ContainerItem)row.Tag;string name=Convert.ToString(row.Cells[2].Value).Trim();
                    if(String.IsNullOrWhiteSpace(name) || name.Length>100 || name.Any(Char.IsControl))throw new InvalidOperationException("Use item names of 1 to 100 characters.");
                    chosen.Add(new BackpackLootSelection {Id=item.Id,Instance=item.Instance,Slot=item.Slot,Name=name});
                }
                var old=snapshot;var bag=selectedBag;busy=true;UpdateButtons();status.Text="Checking that selected items are still in their original slots ...";
                if(singleItem&&chosen.Count!=1)throw new InvalidOperationException("Select exactly one rope/tool item.");
                var fresh=await Task.Run(delegate{return read(false);});if(IsDisposed)return;
                BackpackLootImport.Verify(old,bag,fresh,chosen);Selection=chosen;DialogResult=DialogResult.OK;Close();
            }catch(Exception e){if(!IsDisposed)status.Text=e.Message;}
            finally{busy=false;if(!IsDisposed)UpdateButtons();}
        }
        internal void SelectFirstForTest(){if(items.Rows.Count>0)items.Rows[0].Cells[0].Value=true;}
        internal Task ConfirmForTest(){return Confirm();}
    }
}
