using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
namespace LuaActions {
    internal sealed class HoveredBagItem {public ContainerSnapshot Bag;public ContainerItem Item;public Rectangle Bounds;}
    internal static class ItemHoverLookup {
        public static HoveredBagItem Find(ContainerUiSnapshot ui,Point point){HoveredBagItem found=null;foreach(var window in ui.Windows)if(window.IdentityMatched&&window.Bounds.Contains(point))foreach(var slot in window.Slots)if(slot.IdentityMatched&&slot.Visible&&slot.Unobstructed&&slot.ItemId>0&&slot.Bounds.Contains(point)){var item=Array.Find(window.Container.Items,i=>i.Slot==slot.Slot&&i.Id==slot.ItemId);if(item==null)return null;if(found!=null)return null;found=new HoveredBagItem {Bag=window.Container,Item=item,Bounds=slot.Bounds};}return found;}

#if TESTS
internal static void Test(){var f=new ContainerInputTests.Fixture();var hit=Find(f.Read(),new Point(410,110));if(hit==null||hit.Item.Id!=42||hit.Item.Count!=2||hit.Bag.Id!=3)throw new Exception("Hover inspector must match the actual visible item slot.");f.Ui.Windows[0].Slots[0].Unobstructed=false;if(Find(f.Read(),new Point(410,110))!=null)throw new Exception("Covered slots must not report an item ID.");if(Find(f.Read(),new Point(750,500))!=null)throw new Exception("Empty space must not retain a previous item.");Console.WriteLine("PASS: hover inspector identifies exact item IDs/counts and rejects covered or empty slots; no game inputs.");}
#endif

    }
    internal sealed class ItemHoverInspector : Form {
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window,IntPtr after,int x,int y,int width,int height,uint flags);
        readonly Label title=new Label {Dock=DockStyle.Top,Height=24},details=new Label {Dock=DockStyle.Fill};
        DateTime savedUntil;
        public bool ConfirmationVisible {get{return Visible&&DateTime.UtcNow<savedUntil;}}
        internal void TestConfirmation(){var example=new HoveredBagItem {Bag=new ContainerSnapshot {Id=0},Item=new ContainerItem {Id=8092,Count=1,Slot=0}};Present(example,"wand of starstorm","Materials",true,new Rectangle(0,0,800,600),new Point(100,100),"Blue Djinn");if(!details.Text.Contains("Already defined")||!details.Text.Contains("Blue Djinn")||!details.Text.Contains("F10: update to Materials"))throw new Exception("IDs tooltip must distinguish the saved category from the chosen update category.");Hide();Present(example,"wand of starstorm","Materials",true,new Rectangle(0,0,800,600),new Point(100,100));if(!details.Text.Contains("Not in sorting list")||!details.Text.Contains("F10: add to Materials"))throw new Exception("IDs tooltip must identify new items.");Hide();ConfirmSave(10386,"captured item","Materials",new Rectangle(0,0,800,600),new Point(100,100));if(!ConfirmationVisible||!details.Text.Contains("10386")||!details.Text.Contains("Materials")||!title.Text.Contains("saved"))throw new Exception("F10 confirmation must visibly show the saved ID and category.");Hide();}
        public void ConfirmSave(int id,string name,string category,Rectangle game,Point cursor){BackColor=Color.FromArgb(25,83,53);title.Text="✓ Sorting rule saved";details.Text=name+Environment.NewLine+"ID "+id+" → "+SortingCategories.Display(category);savedUntil=DateTime.UtcNow.AddSeconds(3);Location=new Point(Math.Max(game.Left,Math.Min(cursor.X+22,game.Right-Width)),Math.Max(game.Top,Math.Min(cursor.Y+22,game.Bottom-Height)));if(!Visible)Show();SetWindowPos(Handle,new IntPtr(-1),0,0,0,0,0x13);Invalidate();Update();}
        public ItemHoverInspector(){FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=true;StartPosition=FormStartPosition.Manual;BackColor=Color.FromArgb(27,34,45);ForeColor=Color.White;Font=new Font("Segoe UI",9);ClientSize=new Size(350,102);Padding=new Padding(7);Controls.Add(details);Controls.Add(title);}
        protected override bool ShowWithoutActivation {get{return true;}}
        protected override CreateParams CreateParams {get{var p=base.CreateParams;p.ExStyle|=0x08000000|0x80;return p;}}
        protected override void WndProc(ref Message m){if(m.Msg==0x21){m.Result=new IntPtr(3);return;}base.WndProc(ref m);}
        public void Present(HoveredBagItem item,string name,string category,bool captureAvailable,Rectangle game,Point cursor,string definedCategory=null){if(ConfirmationVisible)return;BackColor=Color.FromArgb(27,34,45);title.Text=name;details.Text="ID "+item.Item.Id+"   x"+item.Item.Count+"   Window #"+item.Bag.Id+", slot "+(item.Bag.FirstIndex+item.Item.Slot+1)+Environment.NewLine+(definedCategory!=null?"Already defined → "+SortingCategories.Display(definedCategory):"Not in sorting list")+Environment.NewLine+(captureAvailable?(definedCategory!=null?"F10: update to ":"F10: add to ")+SortingCategories.Display(category):"F10 unavailable; use Add items from backpack");int x=cursor.X+22,y=cursor.Y+22;if(x+Width>game.Right)x=cursor.X-Width-22;if(y+Height>game.Bottom)y=cursor.Y-Height-22;Location=new Point(Math.Max(game.Left,x),Math.Max(game.Top,y));if(!Visible)Show();SetWindowPos(Handle,new IntPtr(-1),0,0,0,0,0x13);Invalidate();Update();}
    }
}
