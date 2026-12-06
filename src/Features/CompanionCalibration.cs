using System;
using System.Drawing;
namespace LuaActions {
    internal static class CompanionCalibration {
        public static CompanionView Capture(UiWidgetSnapshot root,Size size,Point cursor){var map=ClientUiTargets.GameMap(root,size);var centre=ClientUiTargets.PlayerCentre(root,size);int pitch=cursor.X-centre.X;if(pitch<8||pitch>200||Math.Abs(cursor.Y-centre.Y)>8||root.Hit(cursor)!=map)throw new InvalidOperationException("F6: hover the centre of the tile directly right of your character, on the same row. Previous calibration kept.");var r=map.PaddingBounds;return new CompanionView {cx=centre.X,cy=centre.Y,step=pitch,width=size.Width,height=size.Height,mapX=r.X,mapY=r.Y,mapWidth=r.Width,mapHeight=r.Height};}
        public static void Validate(CompanionView view,UiWidgetSnapshot root,Size size){if(view==null||view.step<8||view.step>200)throw new InvalidOperationException("F6 calibration is missing. Hover the right neighbour tile and press F6.");if(view.width!=size.Width||view.height!=size.Height)throw new InvalidOperationException("F6 calibration: client size changed from "+view.width+"×"+view.height+" to "+size.Width+"×"+size.Height+". Recalibrate once.");var map=ClientUiTargets.GameMap(root,size);var centre=ClientUiTargets.PlayerCentre(root,size);if(view.cx!=centre.X||view.cy!=centre.Y||view.mapWidth>0&&map.PaddingBounds!=new Rectangle(view.mapX,view.mapY,view.mapWidth,view.mapHeight))throw new InvalidOperationException("F6 calibration: map layout changed. Recalibrate once; updates do not reset calibration.");}

#if TESTS
internal static void Test(){var size=new Size(800,600);var root=new UiWidgetSnapshot {Bounds=new Rectangle(Point.Empty,size),PaddingBounds=new Rectangle(Point.Empty,size),Visible=true,Enabled=true};var map=new UiWidgetSnapshot {Id="gameMapPanel",Bounds=new Rectangle(100,50,600,500),PaddingBounds=new Rectangle(100,50,600,500),Visible=true,Enabled=true,IsMap=true};root.Children.Add(map);var view=Capture(root,size,new Point(465,300));Validate(view,root,size);if(view.step!=65)throw new Exception("F6 must preserve the captured key-press location.");bool rejected=false;try{Capture(root,size,new Point(465,340));}catch(InvalidOperationException){rejected=true;}if(!rejected)throw new Exception("F6 must reject a wrong tile row.");map.PaddingBounds=new Rectangle(90,50,620,500);rejected=false;try{Validate(view,root,size);}catch(InvalidOperationException){rejected=true;}if(!rejected)throw new Exception("Map resizing with unchanged client size must invalidate calibration.");}
#endif

    }
}
