using System;
using System.Diagnostics;
using System.Threading;
namespace LuaActions {
    internal static class AlchemyUiRead {
        public static ContainerUiSnapshot Read(Func<ContainerUiSnapshot> read,Action check,CancellationToken token){return Read<ContainerUiSnapshot>(read,check,token);}
        public static T Read<T>(Func<T> read,Action check,CancellationToken token){
            var clock=Stopwatch.StartNew();
            for(;;){token.ThrowIfCancellationRequested();check();try{return read();}catch(InvalidOperationException e){
                // Retry snapshots only. Never repeat a click, drag, or activation.
                if(e is InputTargetChangedException||clock.ElapsedMilliseconds>=1500||!Transient(e.Message))throw;
                if(token.WaitHandle.WaitOne(40))token.ThrowIfCancellationRequested();
            }}
        }
        static bool Transient(string message){return message!=null&&(message.IndexOf("instabil",StringComparison.OrdinalIgnoreCase)>=0||message.IndexOf("unstable",StringComparison.OrdinalIgnoreCase)>=0||message.IndexOf("changed during the",StringComparison.OrdinalIgnoreCase)>=0||message.IndexOf("UI waehrend der Aufnahme geaendert",StringComparison.OrdinalIgnoreCase)>=0);}

#if TESTS
internal static void TestGround(){int reads=0,checks=0;var expected=GroundLootInputTests.Scene();var actual=Read<UiWidgetSnapshot>(delegate{if(++reads<=2)throw new InvalidOperationException("Game map UI: unstable after 3 read attempts. Client UI changed during the snapshot; read again.");return expected;},delegate{checks++;},CancellationToken.None);if(actual!=expected||reads!=3||checks!=3)throw new Exception("Alchemy ground reads must recover from transient UI changes without input.");bool rejected=false;try{Read<UiWidgetSnapshot>(delegate{throw new InputTargetChangedException("Map projection changed",null);},delegate{},CancellationToken.None);}catch(InputTargetChangedException){rejected=true;}if(!rejected)throw new Exception("Actual ground target changes must not be retried as unstable reads.");}
#endif


#if TESTS
internal static void Test(){int reads=0,checks=0;var expected=new ContainerUiSnapshot();var actual=Read(delegate{if(++reads<=2)throw new InvalidOperationException("Container-Fenster: instabil. Client-UI waehrend der Aufnahme geaendert");return expected;},delegate{checks++;},CancellationToken.None);if(actual!=expected||reads!=3||checks!=3)throw new Exception("Alchemy must retry transient UI snapshots with safety checks.");reads=0;bool rejected=false;try{Read(delegate{reads++;throw new InvalidOperationException("Source identity changed");},delegate{},CancellationToken.None);}catch(InvalidOperationException){rejected=true;}if(!rejected||reads!=1)throw new Exception("Alchemy must not retry identity errors.");using(var cancellation=new CancellationTokenSource()){cancellation.Cancel();reads=0;rejected=false;try{Read(delegate{reads++;return expected;},delegate{},cancellation.Token);}catch(OperationCanceledException){rejected=true;}if(!rejected||reads!=0)throw new Exception("Stopping Alchemy must cancel UI recovery before any read.");}}
#endif

    }
}
