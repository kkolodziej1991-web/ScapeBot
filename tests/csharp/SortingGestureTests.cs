using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
namespace LuaActions {
    internal static class SortingGestureTests {
        internal static void Test(){
            foreach(bool instant in new[]{false,true})foreach(bool varied in new[]{false,true}){
                var from=new Point(100,100);var to=new Point(400,100);Point cursor=Point.Empty,released=Point.Empty;var path=new List<Point>();int presses=0,ups=0,cancels=0,checks=0,wait=0;
                bool sent=Native.DragGesture(from,to,delegate(Point p){cursor=p;path.Add(p);},delegate{presses++;},delegate{ups++;},delegate{cancels++;},delegate{},delegate{checks++;return true;},CancellationToken.None,delegate(Point p){if(cursor!=p)throw new Exception("Cursor ownership changed.");},delegate{},delegate(Point p){released=p;ups++;},instant,varied,delegate(int ms){wait+=ms;},delegate{return 3;});
                if(!sent||presses!=1||ups!=1||cancels!=0||released!=to||path[0]!=from||path[path.Count-1]!=to||checks!=3)throw new Exception("Fast/varied drag must preserve verified exact endpoints, validation and one release.");
                if(wait!=(instant?50:190))throw new Exception("Instant drag must reduce only its fixed waits from 190 ms to 50 ms.");bool bent=false;foreach(var point in path){if(Math.Abs(point.Y-100)>3)throw new Exception("Cursor variation exceeded its three-pixel bound.");if(point.Y!=100)bent=true;}if(bent!=varied)throw new Exception("Optional cursor variation must affect only intermediate path points.");
            }
            int downs=0,up=0,cancel=0,reads=0;bool result=Native.DragGesture(new Point(100,100),new Point(400,100),delegate{},delegate{downs++;},delegate{up++;},delegate{cancel++;},delegate{},delegate{return ++reads<3;},CancellationToken.None,null,null,null,true,true,delegate{},delegate{return -3;});if(result||downs!=1||up!=1||cancel!=1)throw new Exception("Changed UI must cancel an Instant varied drag before release.");
            using(var token=new CancellationTokenSource()){bool cancelled=false;downs=up=cancel=0;try{Native.DragGesture(new Point(100,100),new Point(400,100),delegate{},delegate{downs++;token.Cancel();},delegate{up++;},delegate{cancel++;},delegate{token.Token.ThrowIfCancellationRequested();},delegate{return true;},token.Token,null,null,null,true,true,delegate(int ms){token.Token.ThrowIfCancellationRequested();});}catch(OperationCanceledException){cancelled=true;}if(!cancelled||downs!=1||up!=1||cancel!=1)throw new Exception("Cancelling an Instant drag must release its held mouse button.");}
        }
    }
}
