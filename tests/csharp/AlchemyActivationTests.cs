using System;
using System.Drawing;
using System.Threading;
namespace LuaActions {
    internal static class AlchemyActivationTests {
        internal static void Test(){
            long time=0,first=-1,second=-1;int downs=0,ups=0,verified=0;var point=new Point(100,100);
            Native.DoubleRightGesture(point,delegate{},delegate{downs++;if(downs==1)first=time;else second=time;},delegate{ups++;},delegate{},delegate{},delegate{},delegate{},delegate(int ms){time+=ms;},delegate{return time;},delegate{verified++;time+=1000;},CancellationToken.None);
            if(downs!=2||ups!=2||verified!=1||second-first>250)throw new Exception("Alchemy must validate before the first press and issue two closely spaced right clicks without UI reads between them.");
            downs=ups=0;time=0;bool rejected=false;try{Native.DoubleRightGesture(point,delegate{},delegate{downs++;},delegate{ups++;},delegate{},delegate{},delegate{},delegate{},delegate(int ms){time+=downs==1?300:ms;},delegate{return time;},delegate{},CancellationToken.None);}catch(InputTargetChangedException){rejected=true;}if(!rejected||downs!=1||ups!=1)throw new Exception("A delayed second click must be rejected rather than becoming a separate activation.");
            using(var cancellation=new CancellationTokenSource()){downs=ups=0;time=0;rejected=false;try{Native.DoubleRightGesture(point,delegate{},delegate{downs++;},delegate{ups++;cancellation.Cancel();},delegate{},delegate{},delegate{},delegate{},delegate(int ms){time+=ms;},delegate{return time;},delegate{},cancellation.Token);}catch(OperationCanceledException){rejected=true;}if(!rejected||downs!=1||ups!=1)throw new Exception("Stop after the first click must release the mouse and prevent the second click.");}
        }
    }
}
