using System;
using System.Threading;

namespace LuaActions {
    public static class LootRecoveryTests {
        static void Check(bool value,string message){if(!value)throw new Exception("Loot recovery: "+message);Console.WriteLine("PASS: loot recovery "+message);}
        static ContainerInputTests.Fixture Fixture(){var f=new ContainerInputTests.Fixture();f.Config.AutomaticSlots=true;f.Config.ItemIds="99";f.Closed=true;return f;}
        public static void Run(){
            var recovery=Fixture();recovery.OnClick=delegate{};
            var recoveryLog=new System.Collections.Generic.List<string>();
            var recovering=new SelectiveLootSession(recovery.Config,recovery,recovery.Sink(),recoveryLog.Add);
            recovering.Tick("owned",18190,0,delegate{recovery.Closed=false;return true;},delegate{return true;},CancellationToken.None);
            recovering.Tick("owned",18190,100,delegate{return true;},delegate{return true;},CancellationToken.None);
            recovering.Tick("owned",18190,2000,delegate{return true;},delegate{return true;},CancellationToken.None);
            recovering.Tick("owned",18190,2800,delegate{return true;},delegate{return true;},CancellationToken.None);
            Check(recovery.Clicks==3,"unresponsive completion close gets exactly three bounded attempts");
            recovering.Tick("owned",18190,3600,delegate{return true;},delegate{return true;},CancellationToken.None);
            recovering.Tick("next",18190,4000,delegate{throw new Exception("must clean up before opening another corpse");},delegate{return true;},CancellationToken.None);
            Check(recoveryLog.Exists(delegate(string line){return line.StartsWith("Loot recovery:");}),"previously owned root is recovered before the next corpse opens");
            string retainedRoot=recovery.Ui.Windows[0].Container.ItemInstance;
            recovery.Ui.Windows[0].Container.ItemInstance="unrelated-root";
            int previousClicks=recovery.Clicks;
            recovering.Tick("next",18190,5000,delegate{return true;},delegate{return true;},CancellationToken.None);
            Check(recovery.Clicks==previousClicks,"recovery never closes a replacement or unrelated root");
            recovery.Ui.Windows[0].Container.ItemInstance=retainedRoot;
            recovering.Tick("next",18190,65000,delegate{return true;},delegate{return true;},CancellationToken.None);
            Check(recovery.Clicks==previousClicks,"old ownership expires instead of authorizing cleanup indefinitely");
            var f=Fixture();var current=f;int opens=0;var session=new SelectiveLootSession(f.Config,f,f.Sink(),delegate{});
            Func<bool> open=delegate{opens++;if(opens==2)current.Closed=false;return true;};
            Check(session.Tick("body",18190,0,open,delegate{return true;},CancellationToken.None)=="pending"&&opens==1,"initial opening sends one click");
            Check(session.Tick("body",18190,1900,open,delegate{return true;},CancellationToken.None)=="pending"&&opens==1,"late client response does not trigger an early duplicate");
            Check(session.Tick("body",18190,2100,open,delegate{return true;},CancellationToken.None)=="pending"&&opens==2,"one final opening attempt follows fresh validation");
            session.Tick("body",18190,2200,open,delegate{return true;},CancellationToken.None);
            Check(session.Tick("body",18190,2300,open,delegate{return true;},CancellationToken.None)=="complete"&&opens==2,"retried opening finishes the verified corpse transaction");
            f=Fixture();opens=0;session=new SelectiveLootSession(f.Config,f,f.Sink(),delegate{});open=delegate{opens++;return true;};
            session.Tick("body",18190,0,open,delegate{return true;},CancellationToken.None);session.Tick("body",18190,2100,open,delegate{return true;},CancellationToken.None);
            Check(session.Tick("body",18190,3200,open,delegate{return true;},CancellationToken.None)=="deferred"&&opens==2,"persistent missing windows stop after exactly two clicks");
            f=Fixture();opens=0;session=new SelectiveLootSession(f.Config,f,f.Sink(),delegate{});open=delegate{opens++;return true;};
            session.Tick("body",18190,0,open,delegate{return true;},CancellationToken.None);
            Check(session.Tick("body",18190,2100,open,delegate{return false;},CancellationToken.None)=="deferred"&&opens==1,"moved or changed corpse prevents the second opening click");
            f=new ContainerInputTests.Fixture();f.Config.AutomaticSlots=true;current=f;var sink=f.Sink();
            f.BeforeClickPress=delegate{ContainerInputTests.Fixture.Items(current.Ui.Windows[0],new ContainerItem {Id=43,Count=1,Instance="refreshed-contents"});};
            sink.CloseOwnedSource(CancellationToken.None);
            Check(f.ClickPresses==1,"cleanup of the same identified root tolerates refreshed contents");
            f=new ContainerInputTests.Fixture();f.Config.AutomaticSlots=true;current=f;sink=f.Sink();
            f.BeforeClickPress=delegate{current.Ui.Windows[0].Container.ItemInstance="another-root";};
            bool rejected=false;try{sink.CloseOwnedSource(CancellationToken.None);}catch(InvalidOperationException){rejected=true;}
            Check(rejected&&f.ClickPresses==0,"root replacement still prevents closing an unrelated window");
            f=new ContainerInputTests.Fixture();f.Config.AutomaticSlots=true;current=f;sink=f.Sink();
            f.BeforeClickPress=delegate{ContainerInputTests.Fixture.Items(current.Ui.Windows[0],new ContainerItem {Id=99,Count=1,Instance="new-selected-item"});};
            rejected=false;try{sink.CloseSource(CancellationToken.None);}catch(InvalidOperationException){rejected=true;}
            Check(rejected&&f.ClickPresses==0,"normal completion cannot close over newly appeared selected items");
            f=new ContainerInputTests.Fixture();f.Config.AutomaticSlots=true;current=f;sink=f.Sink();
            f.BeforeClickPress=delegate{current.Ui.Windows[0].Container.Items[0].Count++;};
            rejected=false;try{sink.UseItem(0,42,"A2",delegate{return true;},CancellationToken.None);}catch(InvalidOperationException){rejected=true;}
            Check(rejected&&f.ClickPresses==0,"item-use checks still require the complete unchanged contents");
        }
    }
}
