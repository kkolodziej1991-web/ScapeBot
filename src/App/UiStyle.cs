using System;
using System.Drawing;
using System.Windows.Forms;

namespace LuaActions
{
    public sealed class AccentTabControl : TabControl
    {
        int hotIndex=-1;
        static readonly Color Accent=Color.FromArgb(38,92,145);
        static readonly Color Hover=Color.FromArgb(218,231,244);

        public AccentTabControl()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint,true);
            DrawMode=TabDrawMode.OwnerDrawFixed;
            SizeMode=TabSizeMode.Normal;
            ItemSize=new Size(0,28);
            Padding=new Point(13,4);
            // Native HotTrack redraws the complete tab strip. Hover is drawn below
            // so only the two affected tab rectangles need repainting.
            HotTrack=false;
            UpdateStyles();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int next=-1;
            for(int i=0;i<TabCount;i++)if(GetTabRect(i).Contains(e.Location)){next=i;break;}
            if(next!=hotIndex){
                int previous=hotIndex;hotIndex=next;
                if(previous>=0 && previous<TabCount)Invalidate(GetTabRect(previous));
                if(next>=0 && next<TabCount)Invalidate(GetTabRect(next));
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            int previous=hotIndex;hotIndex=-1;
            if(previous>=0 && previous<TabCount)Invalidate(GetTabRect(previous));
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            var rect=GetTabRect(e.Index);bool selected=e.Index==SelectedIndex;
            Color back=selected ? Accent : e.Index==hotIndex ? Hover : SystemColors.Control;
            Color fore=selected ? Color.White : SystemColors.ControlText;
            using(var brush=new SolidBrush(back))e.Graphics.FillRectangle(brush,rect);
            using(var pen=new Pen(selected ? Accent : SystemColors.ControlDark))e.Graphics.DrawRectangle(pen,rect.X,rect.Y,Math.Max(0,rect.Width-1),Math.Max(0,rect.Height-1));
            Font drawFont=Font;
            if(selected)drawFont=new Font(Font,FontStyle.Bold);
            try {TextRenderer.DrawText(e.Graphics,TabPages[e.Index].Text,drawFont,rect,fore,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis);}
            finally {if(selected)drawFont.Dispose();}
        }
    }
}
