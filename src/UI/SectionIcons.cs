using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
namespace LuaActions {
    // Original code-drawn assets; no game sprites or image downloads are needed.
    internal static class SectionIcons {
        static readonly Dictionary<string,Image> icons=new Dictionary<string,Image>();
        public static Image Get(string name) {
            name=name.StartsWith("Options")?"Options":name;Image result;if(icons.TryGetValue(name,out result))return result;
            var bitmap=new Bitmap(32,32);
            using(var g=Graphics.FromImage(bitmap))using(var pen=new Pen(Color.FromArgb(42,94,142),2))using(var fill=new SolidBrush(Color.FromArgb(218,234,248))) {
                g.SmoothingMode=SmoothingMode.AntiAlias;
                if(name=="Looting"){g.FillRectangle(fill,7,9,18,18);g.DrawRectangle(pen,7,9,18,18);g.DrawArc(pen,11,3,10,12,180,180);g.DrawRectangle(pen,11,17,10,6);}
                else if(name=="Sorting"){g.DrawLine(pen,5,10,26,10);g.DrawLine(pen,26,10,21,5);g.DrawLine(pen,26,10,21,15);g.DrawLine(pen,26,23,5,23);g.DrawLine(pen,5,23,10,18);g.DrawLine(pen,5,23,10,28);}
                else if(name=="Alchemy"){g.FillEllipse(fill,7,12,18,16);g.DrawEllipse(pen,7,12,18,16);g.DrawLine(pen,12,4,12,14);g.DrawLine(pen,20,4,20,14);g.DrawLine(pen,10,4,22,4);}
                else {g.DrawEllipse(pen,6,6,20,20);g.DrawEllipse(pen,12,12,8,8);for(int i=0;i<8;i++){double a=i*Math.PI/4;g.DrawLine(pen,16+(int)(11*Math.Cos(a)),16+(int)(11*Math.Sin(a)),16+(int)(15*Math.Cos(a)),16+(int)(15*Math.Sin(a)));}}
            }
            icons[name]=bitmap;return bitmap;
        }
    }
}
