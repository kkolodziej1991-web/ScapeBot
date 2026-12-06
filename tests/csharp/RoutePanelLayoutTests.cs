using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace LuaActions {
    public static class RoutePanelLayoutTests {
        public static void Run(string assets) {
            string source="local profile={\nroute={{x=100,y=100,z=7},{x=101,y=100,z=7},{x=102,y=100,z=7},{x=103,y=100,z=7},{x=104,y=100,z=7}}\n}\nHunt.run(profile)\n";
            string original=source;
            using(var form=new Form {ClientSize=new Size(720,410),Font=new Font("Segoe UI",9)})
            using(var panel=new RoutePanel(delegate{return source;},delegate(string value){source=value;},delegate{throw new Exception("Layout checks must not read the game.");},delegate{})) {
                form.Controls.Add(panel);panel.Reload(source);form.Show();Application.DoEvents();
                var layout=(TableLayoutPanel)panel.Controls[0];
                DataGridView grid=null;Button special=null;
                foreach(Control child in layout.Controls) {
                    if(child is DataGridView)grid=(DataGridView)child;
                    foreach(Control control in child.Controls)if(control is Button&&control.Text.Contains("special steps"))special=(Button)control;
                }
                if(grid==null||special==null)throw new Exception("Route editor controls are missing.");
                for(int state=0;state<3;state++) {
                    foreach(var size in new[]{new Size(720,410),new Size(860,560)}) {
                        form.ClientSize=size;form.PerformLayout();Application.DoEvents();
                        using(var image=new Bitmap(form.Width,form.Height)) {
                            form.DrawToBitmap(image,new Rectangle(Point.Empty,image.Size));
                            image.Save(Path.Combine(assets,"route-waypoints-"+state+"-"+size.Width+".png"));
                        }
                        if(panel.PointCount!=5||grid.Rows.Count!=5||!grid.Visible||grid.DisplayedRowCount(false)<5||!layout.ClientRectangle.Contains(grid.Bounds))
                            throw new Exception("All five waypoints must remain visible with special steps "+(state==1?"expanded":"collapsed")+" at "+size+"; grid="+grid.Bounds+", displayed rows="+grid.DisplayedRowCount(false)+".");
                        for(int row=0;row<5;row++)if(Convert.ToInt32(grid.Rows[row].Cells[1].Value)!=100+row)throw new Exception("The waypoint table must display the stored coordinates.");
                    }
                    if(state<2)special.PerformClick();
                }
                if(source!=original)throw new Exception("Resizing and showing special steps must preserve the route.");
                form.Close();
            }
            Console.WriteLine("PASS: five waypoint rows remain visible when resizing and toggling special steps; stored route unchanged.");
        }
    }
}
