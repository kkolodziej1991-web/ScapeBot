using System;
using System.Drawing;
using System.Windows.Forms;

namespace LuaActions
{
    internal sealed class OverlayCommands
    {
        public Action ReportProblem,Start,Pause,Resume,Stop,ToggleSkin,ToggleDefensive,AddWaypoint,AddStair,AddTeleport,AddRightClickUp,UndoWaypoint,ToggleFloor;
        public Action<string> DismissMarker;
        public Action<int> ChangeDistance;
        public Action<int> SetDirection;
        public Action<bool> RouteModeChanged;
    }

    // A separate non-activating window. Clicking it leaves the game focused, so
    // route capture can read the selected character without injecting into it.
    internal sealed class ControlOverlay : Form
    {
        readonly OverlayCommands commands;
        bool defensiveOn,defensiveAvailable;
        bool skinOn,skinAvailable,routeAvailable,routeMode;
        bool canStart,canPause,canStop,continuing,pending;
        int distance=3,pressed=-1;
        string caption="Lua Actions",routeSummary="Route wird geladen",direction="Ost",floor="Runter +1",notice;
        MapPoint[] markers=new MapPoint[0];
        MapPoint markerOrigin;
        DateTime noticeUntil;bool noticeError;
        Action pressedAction;
        Point dragStart,originalOffset;
        bool dragging;
        const int MarkerTop=91,MarkerHeight=42,MaximumMarkerRows=6;
        public Point Offset {get;set;}
        internal bool RouteMode {get{return routeMode;}}

        public ControlOverlay(OverlayCommands commands)
        {
            if(commands==null)throw new ArgumentNullException("commands");
            this.commands=commands;Offset=new Point(12,12);
            FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=true;
            StartPosition=FormStartPosition.Manual;ClientSize=new Size(360,94);
            BackColor=Color.FromArgb(28,33,43);ForeColor=Color.White;
            Font=new Font("Segoe UI",9);DoubleBuffered=true;
        }
        protected override bool ShowWithoutActivation {get{return true;}}
        protected override CreateParams CreateParams {get{var p=base.CreateParams;p.ExStyle|=0x08000000|0x80;return p;}}
        protected override void WndProc(ref Message m) {if(m.Msg==0x21){m.Result=new IntPtr(3);return;}base.WndProc(ref m);}

        public void SetDefensive(bool enabled,bool available){defensiveOn=enabled;defensiveAvailable=available;Invalidate();}
        public void SetSkin(bool enabled,bool available){skinOn=enabled;skinAvailable=available;Invalidate();}
        public void SetDistance(int value){distance=value;Invalidate();}
        public void SetRoute(bool available,string summary,string stairDirection,string stairFloor)
        {
            routeAvailable=available;
            if(!available&&routeMode)SetRouteMode(false,true);
            routeSummary=String.IsNullOrEmpty(summary) ? "Route wird geladen" : summary;
            direction=String.IsNullOrEmpty(stairDirection) ? "?" : stairDirection;
            floor=String.IsNullOrEmpty(stairFloor) ? "?" : stairFloor;
            Invalidate();
        }
        public void SetRouteMode(bool enabled){SetRouteMode(enabled,true);}
        void SetRouteMode(bool enabled,bool notify)
        {
            enabled=enabled&&routeAvailable;if(routeMode==enabled)return;
            routeMode=enabled;ResizeForMode();
            if(notify&&commands.RouteModeChanged!=null)commands.RouteModeChanged(routeMode);Invalidate();
        }
        int MarkerRows {get{return Math.Min(MaximumMarkerRows,markers==null ? 0 : markers.Length);}}
        void ResizeForMode(){ClientSize=new Size(360,routeMode ? 238 : 94+MarkerRows*MarkerHeight);}
        public void SetMarkers(MapPoint[] values,MapPoint origin)
        {
            markers=values==null ? new MapPoint[0] : values;
            markerOrigin=origin;
            if(!routeMode)ResizeForMode();
            Invalidate();
        }
        public void Notify(string message,bool error)
        {notice=message;noticeError=error;noticeUntil=DateTime.UtcNow.AddSeconds(error ? 5 : 2.5);Invalidate();}
        public void SetState(string name,bool startEnabled,bool pauseEnabled,bool stopEnabled,bool paused,bool waiting)
        {caption=name;canStart=startEnabled;canPause=pauseEnabled;canStop=stopEnabled;continuing=paused;pending=waiting;Invalidate();}

        Rectangle Rect(int i)
        {
            if(i==17)return new Rectangle(242,3,110,23);
            if(!routeMode){
                if(i>=0&&i<=3)return new Rectangle(8+i*87,29,83,25);
                if(i==4)return new Rectangle(8,59,86,25);
                if(i==24)return new Rectangle(98,59,112,25);
                if(i==5)return new Rectangle(214,59,30,25);
                if(i==6)return new Rectangle(322,59,30,25);
                return Rectangle.Empty;
            }
            if(i>=0&&i<=2)return new Rectangle(8+i*115,29,108,31);
            if(i==3)return new Rectangle(8,65,344,31);
            if(i>=7&&i<=11)return new Rectangle(8+(i-7)*68,128,64,31);
            if(i>=12&&i<=15)return new Rectangle(112+(i-12)*60,164,55,31);
            if(i==16)return new Rectangle(8,200,344,31);
            return Rectangle.Empty;
        }
        Rectangle MarkerRect(int index) {return new Rectangle(8,MarkerTop+index*MarkerHeight,344,MarkerHeight-3);}
        Rectangle MarkerCloseRect(int index) {var row=MarkerRect(index);return new Rectangle(row.Right-31,row.Y,31,row.Height);}
        static string MarkerToken(MapPoint marker){return marker==null ? "" : (marker.Category??"")+":"+(marker.Instance??"")+":"+marker.Key;}
        Action ButtonAction(int i)
        {
            if(i==24)return !routeMode&&defensiveAvailable?commands.ToggleDefensive:null;
            if(i==17)return commands.ReportProblem;
            if(i==0)return canStart ? commands.Start : null;
            if(i==1)return canPause&&!pending ? (continuing ? commands.Resume : commands.Pause) : null;
            if(i==2)return canStop ? commands.Stop : null;
            if(i==3)return routeAvailable ? (Action)delegate{SetRouteMode(!routeMode);} : null;
            if(!routeMode) {
                if(i==4)return skinAvailable ? commands.ToggleSkin : null;
                if(i==5)return skinAvailable&&commands.ChangeDistance!=null&&distance>2 ? (Action)delegate{commands.ChangeDistance(-1);} : null;
                if(i==6)return skinAvailable&&commands.ChangeDistance!=null&&distance<6 ? (Action)delegate{commands.ChangeDistance(1);} : null;
                return null;
            }
            if(!routeAvailable)return null;
            if(i==7)return commands.AddWaypoint;if(i==8)return commands.AddStair;if(i==9)return commands.AddTeleport;
            if(i==10)return commands.AddRightClickUp;
            if(i==11)return commands.UndoWaypoint;
            if(i>=12&&i<=15&&commands.SetDirection!=null)return (Action)delegate{commands.SetDirection(i-12);};
            if(i==16)return commands.ToggleFloor;
            return null;
        }
        void DrawButton(Graphics g,int index,string label,Color active)
        {
            var rect=Rect(index);bool enabled=ButtonAction(index)!=null;
            using(var brush=new SolidBrush(enabled ? active : Color.FromArgb(42,46,54)))g.FillRectangle(brush,rect);
            TextRenderer.DrawText(g,UiEnglish.Text(label),Font,rect,enabled ? Color.White : Color.Gray,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            TextRenderer.DrawText(e.Graphics,UiEnglish.Text(DateTime.UtcNow<noticeUntil ? notice : caption+"  ·  hier ziehen"),Font,new Rectangle(10,4,228,21),Color.Silver,TextFormatFlags.EndEllipsis);
            DrawButton(e.Graphics,17,"Problem melden",Color.FromArgb(135,83,25));
            DrawButton(e.Graphics,0,"Start",Color.FromArgb(48,83,114));
            DrawButton(e.Graphics,1,pending ? "Warten…" : continuing ? "Fortsetzen" : "Pause",Color.FromArgb(48,83,114));
            DrawButton(e.Graphics,2,"Stopp",Color.FromArgb(139,48,50));
            DrawButton(e.Graphics,3,routeMode ? "Aufnahme beenden · zurück zur Jagd" : "Route",routeMode ? Color.FromArgb(39,112,91) : Color.FromArgb(55,72,91));
            if(!routeMode) {
                DrawButton(e.Graphics,4,skinOn ? "Skinnen: AN" : "Skinnen: AUS",Color.FromArgb(48,83,114));
                DrawButton(e.Graphics,24,defensiveOn?"Cover: ON":"Cover: OFF",defensiveOn?Color.FromArgb(39,112,91):Color.FromArgb(48,83,114));
                DrawButton(e.Graphics,5,"-",Color.FromArgb(48,83,114));
                TextRenderer.DrawText(e.Graphics,distance+" tiles",Font,new Rectangle(248,59,70,25),Color.White,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
                DrawButton(e.Graphics,6,"+",Color.FromArgb(48,83,114));
                DrawMarkers(e.Graphics);return;
            }
            bool showingNotice=DateTime.UtcNow<noticeUntil&&!String.IsNullOrEmpty(notice);
            TextRenderer.DrawText(e.Graphics,UiEnglish.Text(showingNotice ? notice : routeSummary),Font,new Rectangle(10,101,340,23),showingNotice ? noticeError ? Color.FromArgb(255,166,146) : Color.FromArgb(124,224,183) : Color.Gainsboro,TextFormatFlags.EndEllipsis|TextFormatFlags.VerticalCenter);
            DrawButton(e.Graphics,7,"+ Punkt",Color.FromArgb(39,112,91));DrawButton(e.Graphics,8,"+ Treppe",Color.FromArgb(39,112,91));
            DrawButton(e.Graphics,9,"+ F2 hoch",Color.FromArgb(39,112,91));DrawButton(e.Graphics,10,"+ Rk hoch",Color.FromArgb(39,112,91));DrawButton(e.Graphics,11,"↶ Letzten",Color.FromArgb(104,73,48));
            TextRenderer.DrawText(e.Graphics,"Direction:",Font,new Rectangle(10,164,96,31),Color.Gainsboro,TextFormatFlags.VerticalCenter);
            string[] directions={"Nord","Ost","Sued","West"};string[] arrows={"↑","→","↓","←"};
            for(int i=0;i<4;i++)DrawButton(e.Graphics,12+i,arrows[i],direction==directions[i] ? Color.FromArgb(39,112,91) : Color.FromArgb(48,83,114));
            DrawButton(e.Graphics,16,"Target floor: "+UiEnglish.Text(floor)+"  ›",Color.FromArgb(48,83,114));
        }
        static string MarkerArrow(MapPoint marker,MapPoint origin)
        {
            if(marker==null||origin==null)return "?";
            if(marker.Z>origin.Z)return "\u2191";
            if(marker.Z<origin.Z)return "\u2193";
            int dx=marker.X-origin.X,dy=marker.Y-origin.Y;
            if(dx==0&&dy==0)return "\u2022";
            if(dx!=0&&dy!=0&&Math.Abs(dx)*2>Math.Abs(dy)&&Math.Abs(dy)*2>Math.Abs(dx)) {
                if(dx>0)return dy>0 ? "\u2198" : "\u2197";
                return dy>0 ? "\u2199" : "\u2196";
            }
            if(Math.Abs(dx)>=Math.Abs(dy))return dx>0 ? "\u2192" : "\u2190";
            return dy>0 ? "\u2193" : "\u2191";
        }
        void DrawMarkers(Graphics g)
        {
            if(markers==null||markers.Length==0)return;
            int shown=MarkerRows;
            for(int i=0;i<shown;i++) {
                var rect=MarkerRect(i);
                var marker=markers[i];
                bool portal=marker.Category=="portal",loot=marker.Category=="loot";
                using(var back=new SolidBrush(portal ? Color.FromArgb(62,37,32) : loot ? Color.FromArgb(54,48,28) : Color.FromArgb(28,38,47)))g.FillRectangle(back,rect);
                using(var border=new Pen(portal ? Color.FromArgb(188,83,54) : loot ? Color.FromArgb(178,145,56) : Color.FromArgb(82,104,120)))g.DrawRectangle(border,rect);
                string label=portal ? "PORTAL" : loot ? "LOOT" : marker.Category=="review" ? "PRUEFEN" : "SPECIAL";
                string text=(String.IsNullOrEmpty(marker.Icon) ? "!" : marker.Icon)+" "+label+" "+MarkerArrow(marker,markerOrigin);
                if(!String.IsNullOrEmpty(marker.Name))text+=" "+marker.Name;
                if(i==shown-1&&markers.Length>shown)text+="  +"+(markers.Length-shown);
                TextRenderer.DrawText(g,UiEnglish.Text(text),Font,new Rectangle(rect.X+6,rect.Y+2,rect.Width-43,18),Color.White,TextFormatFlags.EndEllipsis|TextFormatFlags.VerticalCenter);
                if(!String.IsNullOrEmpty(marker.Status))TextRenderer.DrawText(g,UiEnglish.Text(marker.Status),Font,new Rectangle(rect.X+23,rect.Y+19,rect.Width-60,17),Color.FromArgb(180,215,224),TextFormatFlags.EndEllipsis|TextFormatFlags.VerticalCenter);
                var close=MarkerCloseRect(i);using(var closeBack=new SolidBrush(Color.FromArgb(76,46,49)))g.FillRectangle(closeBack,close);
                TextRenderer.DrawText(g,"X",Font,close,Color.FromArgb(255,205,205),TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
            }
        }
        public void Track(Rectangle gameBounds)
        {int x=Math.Max(0,Math.Min(Math.Max(0,gameBounds.Width-Width),Offset.X));int y=Math.Max(0,Math.Min(Math.Max(0,gameBounds.Height-Height),Offset.Y));Location=new Point(gameBounds.X+x,gameBounds.Y+y);}
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);if(e.Button!=MouseButtons.Left)return;Capture=true;
            if(e.Y<27&&!Rect(17).Contains(e.Location)){dragging=true;dragStart=Cursor.Position;originalOffset=Offset;return;}
            if(!routeMode&&commands.DismissMarker!=null)for(int i=0;i<MarkerRows;i++)if(MarkerCloseRect(i).Contains(e.Location)) {int selected=i;pressed=18+i;pressedAction=delegate{commands.DismissMarker(MarkerToken(markers[selected]));};return;}
            if(Rect(24).Contains(e.Location)){pressed=24;pressedAction=ButtonAction(24);return;}
            for(int i=0;i<=17;i++)if(Rect(i).Contains(e.Location)){pressed=i;pressedAction=ButtonAction(i);break;}
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {base.OnMouseMove(e);if(dragging)Offset=new Point(originalOffset.X+Cursor.Position.X-dragStart.X,originalOffset.Y+Cursor.Position.Y-dragStart.Y);}
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);if(e.Button!=MouseButtons.Left)return;var action=pressed>=18&&pressed<=23 ? MarkerCloseRect(pressed-18).Contains(e.Location) ? pressedAction : null : pressed>=0&&Rect(pressed).Contains(e.Location) ? pressedAction : null;
            dragging=false;pressed=-1;pressedAction=null;Capture=false;if(action!=null)action();
        }
        protected override void OnVisibleChanged(EventArgs e)
        {if(!Visible){dragging=false;pressed=-1;pressedAction=null;Capture=false;}base.OnVisibleChanged(e);}


#if TESTS
internal static void Test(string root)
        {
            string calls="";var commands=new OverlayCommands {
                Start=delegate{calls+="S";},Pause=delegate{calls+="P";},Resume=delegate{calls+="R";},Stop=delegate{calls+="X";},ToggleDefensive=delegate{calls+="V";},ToggleSkin=delegate{calls+="K";},
                ChangeDistance=delegate(int d){calls+=d>0 ? "+" : "-";},AddWaypoint=delegate{calls+="W";},AddStair=delegate{calls+="T";},AddTeleport=delegate{calls+="F";},AddRightClickUp=delegate{calls+="C";},
                UndoWaypoint=delegate{calls+="U";},SetDirection=delegate(int d){calls+=new[]{"N","E","S","W"}[d];},ToggleFloor=delegate{calls+="Z";},DismissMarker=delegate(string token){calls+="D";},RouteModeChanged=delegate(bool on){calls+=on ? "[" : "]";}
            };
            using(var bar=new ControlOverlay(commands)) {
                int reports=0;commands.ReportProblem=delegate{reports++;};
                bar.OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,280,12,0));
                bar.OnMouseUp(new MouseEventArgs(MouseButtons.Left,1,280,12,0));
                if(reports!=1 || bar.dragging)throw new Exception("Report button must click without dragging or game input");
                bar.SetState("Relax · Bereit",true,false,false,false,false);bar.SetSkin(true,true);bar.SetDistance(3);bar.SetRoute(true,"63200:32000:7 | 8 Punkte | 0 neu","Ost","Runter +1");
                bar.ButtonAction(0)();bar.ButtonAction(3)();if(!bar.RouteMode||bar.Height!=238)throw new Exception("Route recording mode did not expand the overlay.");
                foreach(int i in new[]{7,8,9,10,11,12,13,14,15,16})bar.ButtonAction(i)();
                bar.ButtonAction(3)();
                if(bar.Height!=94||bar.Rect(3).Bottom>bar.Rect(4).Top||bar.Rect(5).Y!=59)throw new Exception("Compact hunt overlay layout failed.");
                bar.SetDefensive(true,true);var cover=bar.Rect(24);bar.OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,cover.X+5,cover.Y+5,0));bar.OnMouseUp(new MouseEventArgs(MouseButtons.Left,1,cover.X+5,cover.Y+5,0));
                bar.ButtonAction(4)();bar.ButtonAction(6)();bar.ButtonAction(5)();
                using(var bitmap=new Bitmap(bar.Width,bar.Height)){bar.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size));bitmap.Save(System.IO.Path.Combine(root,"overlay-ui-compact.png"));}
                bar.SetMarkers(new[]{new MapPoint {X=104,Y=100,Z=7,Category="portal",Icon="!",Name="Nightmare Portal",Status="Sicherheitswartezeit"},new MapPoint {X=98,Y=101,Z=7,Category="special",Icon="*",Name="Corrupted Minotaur",Status="Loot: evil potion, reward token"},new MapPoint {X=101,Y=103,Z=7,Category="loot",Icon="$",Name="Wyvern",Status="Eingesammelt: silver seraph"}},new MapPoint {X=100,Y=100,Z=7});
                if(bar.Height!=220)throw new Exception("Overlay marker rows did not expand the compact overlay.");
                using(var bitmap=new Bitmap(bar.Width,bar.Height)){bar.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size));bitmap.Save(System.IO.Path.Combine(root,"overlay-ui-markers.png"));}
                bar.pressed=18;bar.pressedAction=delegate{commands.DismissMarker(MarkerToken(bar.markers[1]));};bar.pressedAction();
                bar.SetMarkers(new MapPoint[0],null);if(bar.Height!=94)throw new Exception("Overlay marker strip did not clear after loot.");
                bar.SetState("Relax · Laeuft",false,true,true,false,false);var latched=bar.ButtonAction(1);bar.SetState("Relax · Pausiert",false,true,true,true,false);latched();bar.ButtonAction(1)();bar.ButtonAction(2)();
                if(calls!="S[WTFCUNESWZ]VK+-DPRX")throw new Exception("Overlay command routing failed: "+calls);
                bar.SetRoute(false,"","","");if(bar.ButtonAction(3)!=null||bar.RouteMode)throw new Exception("Route mode must be unavailable while hunting.");
                bar.SetState("Relax · Wartet",false,true,true,false,true);if(bar.ButtonAction(1)!=null||bar.ButtonAction(2)==null)throw new Exception("Stop must remain enabled while resuming.");
                if(!bar.ShowWithoutActivation||(bar.CreateParams.ExStyle&0x08000000)==0)throw new Exception("Overlay must not activate.");
                bar.SetState("Relax · Bereit",true,false,false,false,false);bar.SetRoute(true,"63200:32000:7 | 8 Punkte | 0 neu","Ost","Runter +1");bar.SetRouteMode(true);bar.Notify("Wegpunkt 9 gespeichert",false);
                bar.Offset=new Point(9999,-40);bar.Track(new Rectangle(100,100,800,600));if(bar.Left!=540||bar.Top!=100)throw new Exception("Overlay must stay within client bounds.");
                using(var bitmap=new Bitmap(bar.Width,bar.Height)){bar.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size));bitmap.Save(System.IO.Path.Combine(root,"overlay-ui-smoke.png"));}
            }
            Console.WriteLine("PASS: overlay hunt controls and bounded route recorder; no gameplay input");
        }
#endif

    }
}
