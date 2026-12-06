using System;
using System.Drawing;

namespace LuaActions {
    // Developer-only diagram export; the normal loot setup uses fixed windows.
    public static class ContainerUiPreview {
        public static Bitmap RenderImage(ContainerUiSnapshot snapshot,ContainerUiWindow selected,LootOptions options) {
            var image=new Bitmap(1000,600);using(var g=Graphics.FromImage(image))Draw(g,image.Size,snapshot,selected,options,false);return image;
        }
        static void Draw(Graphics g,Size size,ContainerUiSnapshot snapshot,ContainerUiWindow window,LootOptions options,bool stale) {
            g.Clear(Color.FromArgb(22,26,32));
            using(var font=new Font("Segoe UI",9))using(var small=new Font("Segoe UI",8)) {
                if(window==null){g.DrawString("Offene Container erkennen und einen Eintrag auswaehlen.",font,Brushes.White,12,12);return;}
                g.DrawString((stale ? "VERALTETE AUFNAHME - " : "Lesende Aufnahme - ")+window.Container.Name+" (window "+window.Container.Id+")",font,stale ? Brushes.OrangeRed : Brushes.White,8,5);
                if(window.Bounds.Width<=0 || window.Bounds.Height<=0){g.DrawString(window.Status,font,Brushes.Orange,12,35);return;}
                Rectangle area=window.Bounds;foreach(var slot in window.Slots)if(slot.Bounds.Width>0)area=Rectangle.Union(area,slot.Bounds);
                float scale=Math.Min(2.5f,Math.Min(Math.Max(1,size.Height-55)/(float)Math.Max(1,area.Height),Math.Max(1,size.Width*0.48f-24)/Math.Max(1,area.Width)));
                Func<Rectangle,RectangleF> project=delegate(Rectangle r){return new RectangleF(12+(r.X-area.X)*scale,32+(r.Y-area.Y)*scale,r.Width*scale,r.Height*scale);};
                using(var pen=new Pen(Color.White,2)){var r=project(window.Bounds);g.DrawRectangle(pen,r.X,r.Y,r.Width,r.Height);}
                foreach(var slot in window.Slots) {
                    if(slot.Bounds.Width<=0 || slot.Bounds.Height<=0)continue;
                    Color color=!slot.IdentityMatched ? Color.IndianRed : !slot.Visible || !slot.Unobstructed ? Color.DarkOrange : slot.ItemId==0 ? Color.SlateGray : Color.SeaGreen;
                    var r=project(slot.Bounds);using(var brush=new SolidBrush(color))g.FillRectangle(brush,r);
                    g.DrawRectangle(Pens.Black,r.X,r.Y,r.Width,r.Height);
                    if(r.Width>=23 && r.Height>=18)g.DrawString((slot.Slot+1).ToString(),small,Brushes.White,r.X+2,r.Y+1);
                    if(r.Width>=43 && r.Height>=33 && slot.ItemId!=0)g.DrawString(slot.ItemId.ToString(),small,Brushes.White,r.X+2,r.Y+16);
                }
                foreach(var marker in new[]{window.CloseBounds,window.BackBounds})if(marker.Width>0){var r=project(marker);g.DrawRectangle(Pens.DeepSkyBlue,r.X,r.Y,r.Width,r.Height);}
                float left=Math.Max(size.Width*0.52f,30);float width=Math.Max(30,size.Width-left-8);
                var text="White border: actual container window\nGreen: item and UI object match\nGrey: empty matched slot\nOrange: clipped or covered\nRed: identity mismatch\nBlue: detected window controls\n\n"+window.Status+"\nWindow: "+window.Bounds.X+", "+window.Bounds.Y+" / "+window.Bounds.Width+" x "+window.Bounds.Height+" px\n\nPreview only; no game input.\nNumbers indicate slots starting at 1.";
                g.DrawString(text,font,Brushes.White,new RectangleF(left,32,width,Math.Max(10,size.Height-36)));
            }
        }
    }
}
