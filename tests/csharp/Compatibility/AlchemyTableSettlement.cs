using System;
using System.Drawing;
namespace LuaActions {
    internal sealed class AlchemyTableFrame {public TileItem Top;public int NorthCount,EastCount;public long MapAddress;public Rectangle MapBounds;}
    internal sealed class AlchemyTableSettlement {
        readonly int north,east;readonly string selected;AlchemyTableFrame previous;long since;public string Reason {get;private set;}
        public AlchemyTableSettlement(int north,int east,string selected=null){this.north=north;this.east=east;this.selected=selected;}
        public bool Observe(AlchemyTableFrame frame,long milliseconds){
            if(frame==null||frame.Top==null||frame.Top.Id!=24364||String.IsNullOrEmpty(frame.Top.Instance)){Reason="no accessible top table north";previous=null;return false;}
            bool sameSelected=!String.IsNullOrEmpty(selected)&&frame.Top.Instance==selected;
            if((frame.NorthCount!=north||frame.EastCount!=east)&&!sameSelected){Reason="stack counts changed and the original selected table cannot be identified: north "+north+" -> "+frame.NorthCount+", north-east "+east+" -> "+frame.EastCount;previous=null;return false;}
            if(previous==null||previous.Top.Instance!=frame.Top.Instance||previous.MapBounds!=frame.MapBounds||previous.NorthCount!=frame.NorthCount||previous.EastCount!=frame.EastCount){Reason=previous==null?"waiting for a stable table/layout sample":previous.Top.Instance!=frame.Top.Instance?"top table reference keeps changing":"map bounds or exposed stack counts keep changing";previous=frame;since=milliseconds;return false;}
            Reason=milliseconds-since>=150?"settled":"waiting for 150 ms of table/layout stability";return milliseconds-since>=150;
        }

#if TESTS
internal static void Test(){
            var state=new AlchemyTableSettlement(3,1);Func<string,AlchemyTableFrame> frame=identity=>new AlchemyTableFrame {Top=new TileItem {Id=24364,Instance=identity},NorthCount=3,EastCount=1,MapAddress=10,MapBounds=new Rectangle(0,0,800,600)};
            if(state.Observe(frame("old"),0)||state.Observe(frame("refreshed"),100)||state.Observe(frame("refreshed"),200)||!state.Observe(frame("refreshed"),250))throw new Exception("Activated table must be reacquired and stable for 150 ms before moving.");
            var changed=frame("refreshed");changed.NorthCount=2;if(state.Observe(changed,500)||state.Observe(frame("refreshed"),550))throw new Exception("A changed stack must not silently move the next table.");
            changed=frame("refreshed");changed.MapBounds.Offset(1,0);if(state.Observe(changed,750)||!state.Observe(changed,900))throw new Exception("Map layout changes must settle before table movement.");
            state=new AlchemyTableSettlement(30,10,"original");changed=frame("original");if(state.Observe(changed,0)||!state.Observe(changed,150))throw new Exception("Changed exposed counts must not block the same exact selected table.");
            state=new AlchemyTableSettlement(3,1);changed=frame("refreshed");state.Observe(changed,0);changed=frame("refreshed");changed.MapAddress=999;if(!state.Observe(changed,150))throw new Exception("A refreshed map widget at the same verified bounds must not restart settling.");
        }
#endif

    }
}
