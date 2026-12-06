using System;
using System.Drawing;
namespace LuaActions {
    internal static class LooterPacing {
        public static readonly string[] Choices={"Instant","Max","Fast","Normal","Slow"};
        public static int PollMs(string speed){return speed=="Instant"?15:speed=="Max"?50:speed=="Fast"?100:speed=="Normal"?150:250;}
        public static int DelayMs(string speed){return speed=="Instant"||speed=="Max"?0:speed=="Fast"?75:speed=="Normal"?200:500;}

#if TESTS
internal static void Test(){if(PollMs("Instant")!=15||DelayMs("Instant")!=0||DelayMs("Slow")<=DelayMs("Normal"))throw new Exception("Looter pacing must offer zero-added-delay Instant and ordered slower options.");}
#endif

    }
    internal static class CursorRestoration {
        public static void Run(Action action,Func<Point> read,Action<Point> move,Func<bool> allowed,Point end,params Point[] otherOwned){
            Point original=read();bool interrupted=false;
            try{action();}catch(CursorMovedException){interrupted=true;throw;}catch(ControlsHeldException){interrupted=true;throw;}
            finally{if(!interrupted&&allowed()){Point current=read();bool owned=current==end;foreach(var point in otherOwned)owned|=current==point;if(owned&&current!=original)move(original);}}
        }

#if TESTS
internal static void Test(){Point original=new Point(20,30),cursor=original,end=new Point(300,400);int moves=0;Action<Point> move=p=>{cursor=p;moves++;};Run(delegate{cursor=end;},delegate{return cursor;},move,delegate{return true;},end);if(cursor!=original||moves!=1)throw new Exception("Completed mouse gestures must restore their original cursor position.");cursor=original;moves=0;Run(delegate{cursor=new Point(700,700);},delegate{return cursor;},move,delegate{return true;},end);if(moves!=0)throw new Exception("Restoration must not override a user-moved cursor.");cursor=original;Run(delegate{cursor=end;},delegate{return cursor;},move,delegate{return false;},end);if(moves!=0)throw new Exception("Focus loss or held controls must suppress cursor restoration.");}
#endif

    }
}
