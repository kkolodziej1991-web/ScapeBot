using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;

namespace LuaActions {
    internal interface IGroundUiData { UiWidgetSnapshot GroundUi(); }
    internal static class ClientUiTargets {
        internal static UiWidgetSnapshot GameMap(UiWidgetSnapshot root,Size size) {
            if(root==null || root.Bounds!=new Rectangle(Point.Empty,size))
                throw new InvalidOperationException("Client-UI passt nicht zur aktuellen Fenstergroesse.");
            var maps=new List<UiWidgetSnapshot>();root.Find("gameMapPanel",maps);
            if(maps.Count!=1)throw new InvalidOperationException("Spielfeld ist nicht eindeutig sichtbar.");
            var map=maps[0];
            if(!map.IsMap || !map.Visible || !map.Enabled || map.PaddingBounds.Width<64 || map.PaddingBounds.Height<64)
                throw new InvalidOperationException("Spielfeld ist nicht sichtbar oder nicht benutzbar.");
            return map;
        }
        internal static Point PlayerCentre(UiWidgetSnapshot root,Size size) {
            var map=GameMap(root,size);
            var point=new Point(map.PaddingBounds.Left+map.PaddingBounds.Width/2,map.PaddingBounds.Top+map.PaddingBounds.Height/2);
            var area=map.PaddingBounds;area.Inflate(-4,-4);
            if(!area.Contains(point) || root.Hit(point)!=map)
                throw new InvalidOperationException("Charaktermitte im Spielfeld ist durch ein UI-Element verdeckt.");
            return point;
        }
    }
    // Separate capability: arbitrary inventory/ground drags remain disabled.
    internal interface IVerifiedGroundDragSink {
        bool DragGround(Point from,Point to,GroundDragCheck guard,Func<bool> validate,CancellationToken token);
    }
    internal sealed class GroundDragCheck {
        readonly Func<UiWidgetSnapshot> read;
        readonly Size size;
        readonly Point from,to;
        readonly int step;
        readonly Point? playerOrigin;
        Rectangle? originalMap;
        long originalAddress;
        public string Failure {get;private set;}
        bool Reject(string reason){Failure=reason;return false;}
        public GroundDragCheck(Func<UiWidgetSnapshot> read,Size size,Point from,Point to,int step,Point? playerOrigin=null) {
            this.read=read;this.size=size;this.from=from;this.to=to;this.step=step;this.playerOrigin=playerOrigin;
        }
        public bool Verify() {
            Failure=null;
            var root=read();
            if(root==null || root.Bounds!=new Rectangle(Point.Empty,size) || step<8 || step>200)return Reject("client size or F6 calibration changed");
            UiWidgetSnapshot map;
            try {map=ClientUiTargets.GameMap(root,size);} catch(InvalidOperationException e) {return Reject(e.Message);}
            var area=map.PaddingBounds;area.Inflate(-4,-4);
            if(!map.IsMap || !map.Visible || !map.Enabled || !area.Contains(from) || !area.Contains(to) ||
                root.Hit(from)!=map || root.Hit(to)!=map)return Reject("source or drop point is outside the game map or covered by a widget; check F6/layout");
            // F6 still defines the tile pitch. It must point near the centred
            // player on the actual map, with an exactly adjacent source tile.
            var centre=playerOrigin??to;
            if(Math.Abs(centre.X-(map.PaddingBounds.Left+map.PaddingBounds.Width/2))>step/3+2 ||
                Math.Abs(centre.Y-(map.PaddingBounds.Top+map.PaddingBounds.Height/2))>step/3+2 ||
                playerOrigin.HasValue&&(Math.Max(Math.Abs(from.X-centre.X),Math.Abs(from.Y-centre.Y))!=step||Math.Max(Math.Abs(to.X-centre.X),Math.Abs(to.Y-centre.Y))!=step) ||
                Math.Max(Math.Abs(from.X-to.X),Math.Abs(from.Y-to.Y))!=step ||
                Math.Abs(from.X-to.X)%step!=0 || Math.Abs(from.Y-to.Y)%step!=0)return Reject("F6 player centre or adjacent-tile projection does not match the map");
            if(originalMap.HasValue && (originalMap.Value!=map.PaddingBounds || originalAddress!=map.Address))return Reject("game map moved or changed during the drag");
            originalMap=map.PaddingBounds;originalAddress=map.Address;
            return true;
        }
    }
}
