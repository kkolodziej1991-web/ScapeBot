using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;

namespace LuaActions {
    internal static partial class TradeMacroTests {
        sealed class ReturnFixture {
            public readonly UiWidgetSnapshot Tree=TradeMacroTests.Tree();
            public readonly Client Client=new Client();
            public readonly Sink Sink=new Sink();
            public readonly List<string> Messages=new List<string>();
            public readonly TradeMacroSettings Settings=Config();
            public readonly ClientTradeMacroPort Port;
            public readonly TradeMacroEngine Engine;
            public int Completed,ReturnAttempts,Ignored,MissLoop=1,Misses=1;
            public int TakeAttempts,IgnoredTakes,MissTakeLoop=1,TakeMisses;
            public readonly List<bool> TakeSpeeds=new List<bool>(),ReturnSpeeds=new List<bool>();
            public bool Holding,Delayed,DelayedTake;
            public Action BeforeRead;
            public Action<string> OnMessage;
            int pendingReads,pendingTakeReads;
            public ReturnFixture(bool fast=false){
                Settings.BuyLoops=1;Settings.BuyClicks=4;Settings.ConfirmBackpackSwaps=false;
                Settings.Points[0]=Settings.Points[4]=Settings.Points[5]=Settings.Points[11]=new TradeMacroPoint {X=110,Y=110};
                Settings.Points[1]=Settings.Points[3]=Settings.Points[6]=Settings.Points[10]=new TradeMacroPoint {X=210,Y=110};
                Settings.Points[2]=new TradeMacroPoint {X=310,Y=110};
                Settings.Delays=new TradeMacroDelays {BuyStartMs=0,BuyTakeDragMs=0,BuyAfterTakeMs=0,BuyClickGapMs=0,BuyBeforeReturnMs=0,BuyReturnDragMs=0,BuyEndMs=0,SellStartMs=0,SellTakeDragMs=0,SellAfterTakeMs=0,SellReturnDragMs=0,SellEndMs=0,ReturnSettleMs=0};
                Sink.AfterDrag=delegate{
                    if(!Holding){
                        TakeAttempts++;TakeSpeeds.Add(Sink.FastDrag);
                        if(Completed+1==MissTakeLoop&&IgnoredTakes<TakeMisses){IgnoredTakes++;if(DelayedTake)pendingTakeReads=3;return;}
                        CompleteTake();return;
                    }
                    ReturnAttempts++;ReturnSpeeds.Add(Sink.FastDrag);
                    if(Completed+1==MissLoop&&Ignored<Misses){Ignored++;if(Delayed)pendingReads=3;return;}
                    CompleteReturn();
                };
                Port=new ClientTradeMacroPort(Client,Sink,delegate{
                    if(pendingTakeReads>0&&--pendingTakeReads==0)CompleteTake();
                    if(pendingReads>0&&--pendingReads==0)CompleteReturn();
                    if(BeforeRead!=null)BeforeRead();return Tree;
                },delegate(string message){Messages.Add(message);if(OnMessage!=null)OnMessage(message);},fastInput:fast,fewerReads:fast,sourceWaitMs:40);
                Engine=new TradeMacroEngine(Port,Settings);
            }
            public void Run(int sequence,CancellationToken token,Action<int,int> progress=null){
                new TradeMacroEngine(Port,Settings).Run(sequence,token,progress);
            }
            UiWidgetSnapshot Storage {get{return Tree.Hit(new Point(110,110));}}
            UiWidgetSnapshot TradeSlot {get{return Tree.Hit(new Point(210,110));}}
            void CompleteTake(){Move(Storage,TradeSlot);Holding=true;}
            void CompleteReturn(){Move(TradeSlot,Storage);Holding=false;Completed++;}
            static void Move(UiWidgetSnapshot from,UiWidgetSnapshot to){to.ItemId=from.ItemId;to.ItemAddress=from.ItemAddress;from.ItemId=0;from.ItemAddress=0;}
        }
        static void ReturnRecovery(){
            foreach(int sequence in new[]{1,2})foreach(bool fast in new[]{false,true})foreach(int missedLoop in new[]{10,20}){
                var f=new ReturnFixture(fast);f.Settings.BuyLoops=20;f.MissLoop=missedLoop;int progress=0;
                f.Run(sequence,CancellationToken.None,delegate(int done,int total){progress=done;});
                Check(f.Completed==20&&progress==20&&f.Sink.Drags==41&&f.Sink.Clicks==80&&f.ReturnAttempts==21&&!f.Holding,
                    (sequence==1?"Buy":"Sell")+" recovers a missed return in loop "+missedLoop+" and finishes all 20 loops without repeating purchases in "+(fast?"fast":"normal")+" mode");
                Check(f.Messages.Exists(m=>m.Contains("retrying the recorded return drag 1/2"))&&f.Messages.Exists(m=>m.Contains("return recovered")),"return recovery identifies its retry and successful continuation in the log");
                Check(f.ReturnSpeeds[missedLoop-1]==fast&&!f.ReturnSpeeds[missedLoop],"a missed return falls back to normal drag staging without changing saved fast-input preferences");
            }
            var delayed=new ReturnFixture {Delayed=true};delayed.Engine.Run(1,CancellationToken.None);
            Check(delayed.Completed==1&&delayed.Sink.Drags==2&&delayed.Sink.Clicks==4&&!delayed.Engine.NeedsReturn&&delayed.ReturnAttempts==1,
                "a delayed return acknowledgement is awaited without replaying the drag");

            var persistent=new ReturnFixture {Misses=10};int progressCount=0;
            Reject(delegate{persistent.Engine.Run(1,CancellationToken.None,delegate{progressCount++;});},"a repeatedly ignored return stops after two recovery attempts");
            Check(persistent.ReturnAttempts==3&&persistent.Sink.Drags==4&&persistent.Sink.Clicks==4&&persistent.Engine.NeedsReturn&&progressCount==0&&persistent.Engine.CurrentAction.Contains("return backpack"),
                "exhausted return recovery retains the outstanding backpack and does not advance or repeat Buy clicks");

            foreach(string changed in new[]{"source","destination","window","covered","chat"}){
                var f=new ReturnFixture();bool applied=false;
                f.BeforeRead=delegate{
                    if(f.ReturnAttempts!=1||applied)return;applied=true;
                    if(changed=="source")f.Tree.Children[1].ItemAddress=99;
                    if(changed=="destination"){f.Tree.Children[0].ItemAddress=99;f.Tree.Children[0].ItemId=2854;}
                    if(changed=="window")f.Tree.Children[1].Address=99;
                    if(changed=="covered")f.Tree.Children.Add(new UiWidgetSnapshot {Address=99,Id="popup",Bounds=new Rectangle(200,100,32,32),Visible=true,Enabled=true});
                    if(changed=="chat")f.Tree.Children[3].Visible=true;
                };
                Reject(delegate{f.Engine.Run(1,CancellationToken.None);},"changed "+changed+" during return observation prevents recovery input");
                Check(f.Sink.Drags==2&&f.Sink.Down==6&&f.Sink.Clicks==4&&f.Engine.NeedsReturn,
                    "return recovery never drags a replacement item or changed target after "+changed);
            }
            foreach(string interrupt in new[]{"stop","source","destination","walking","health"}){
                using(var cancel=new CancellationTokenSource()){
                    var f=new ReturnFixture();
                    f.OnMessage=delegate(string message){
                        if(!message.Contains("retrying the recorded return drag"))return;
                        if(interrupt=="stop")cancel.Cancel();
                        if(interrupt=="source")f.Tree.Children[1].ItemAddress=99;
                        if(interrupt=="destination"){f.Tree.Children[0].ItemAddress=99;f.Tree.Children[0].ItemId=2854;}
                        if(interrupt=="walking")f.Client.Walking=true;
                        if(interrupt=="health")f.Client.Health=20;
                    };
                    bool rejected=false;try{f.Engine.Run(1,cancel.Token);}catch(InvalidOperationException){rejected=true;}catch(OperationCanceledException){rejected=true;}
                    Check(rejected&&f.Sink.Drags==2&&f.Sink.Down==6&&f.Sink.Clicks==4&&f.Engine.NeedsReturn,
                        "return retry rechecks "+interrupt+" before another mouse-down");
                }
            }
            using(var cancel=new CancellationTokenSource()){
                var f=new ReturnFixture();f.BeforeRead=delegate{if(f.ReturnAttempts==1)cancel.Cancel();};bool cancelled=false;
                try{f.Engine.Run(1,cancel.Token);}catch(OperationCanceledException){cancelled=true;}
                Check(cancelled&&f.Sink.Drags==2&&f.Sink.Clicks==4&&f.Engine.NeedsReturn,"Stop during return observation prevents another return attempt");
            }
            var insertion=new ReturnFixture {Misses=0};
            var front=new UiWidgetSnapshot {Address=8,Id="item1",IsItem=true,Bounds=new Rectangle(400,100,32,32),Visible=true,Enabled=true};insertion.Tree.Children.Add(front);
            insertion.Sink.AfterDrag=delegate{
                if(insertion.Sink.Drags==1){insertion.Tree.Children[0].ItemId=0;insertion.Tree.Children[0].ItemAddress=0;insertion.Tree.Children[1].ItemId=2854;insertion.Tree.Children[1].ItemAddress=22;}
                else {front.ItemId=2854;front.ItemAddress=22;insertion.Tree.Children[1].ItemId=0;insertion.Tree.Children[1].ItemAddress=0;insertion.Tree.Children[0].ItemId=2854;insertion.Tree.Children[0].ItemAddress=33;}
            };
            insertion.Engine.Run(1,CancellationToken.None);
            Check(insertion.Sink.Drags==2&&!insertion.Engine.NeedsReturn&&front.ItemAddress==22&&insertion.Tree.Children[0].ItemAddress==33,
                "a return inserted at the front can leave a different backpack at the next pickup slot");

            foreach(bool samePanel in new[]{true,false}){
                var f=new ReturnFixture {Misses=0};
                var last=f.Tree.Children[0];last.Id="item19";
                f.Tree.Children.Remove(last);
                var panel=new UiWidgetSnapshot {Id="contentsPanel",Visible=true,Enabled=true,Bounds=last.Bounds,PaddingBounds=last.Bounds};
                panel.Children.Add(last);f.Tree.Children.Add(panel);
                var first=new UiWidgetSnapshot {Id="item0",Address=70,IsItem=true,Visible=true,Enabled=true,ItemAddress=71,ItemId=2854};
                (samePanel?panel:f.Tree).Children.Add(first);
                f.BeforeRead=delegate{
                    if(f.Completed==1){last.ItemId=2860;last.ItemAddress=32;first.ItemAddress=22;}
                };
                if(samePanel)f.Engine.Run(1,CancellationToken.None);
                else Reject(delegate{f.Engine.Run(1,CancellationToken.None);},"unrelated front slot cannot confirm a mixed return");
                Check(f.Engine.NeedsReturn!=samePanel&&f.Sink.Drags==2&&f.Sink.Clicks==4,"mixed backpacks require front insertion in the correct storage window");
            }
            var containers=new ReturnFixture();containers.Settings.ContainerSequenceEnabled=true;containers.Settings.ContainerCount=2;containers.Settings.BuyLoops=1;containers.Settings.ContainerSettleMs=50;
            for(int i=0;i<21;i++)containers.Settings.ContainerPoints[i]=new TradeMacroPoint {X=500+i,Y=200};
            var containerEngine=new TradeMacroEngine(containers.Port,containers.Settings);int containerProgress=0;
            containerEngine.RunContainers(1,CancellationToken.None,delegate{containerProgress++;});
            Check(containers.Completed==2&&containerProgress==2&&containers.ReturnAttempts==3&&containers.Sink.Drags==5&&containers.Sink.Clicks==12&&!containerEngine.NeedsReturn,
                "the final backpack return recovers before reporting progress or navigating to another container");
        }
        static void PickupRecovery(){
            foreach(bool monitored in new[]{false,true}){
                var test=new ReturnFixture {Misses=0};
                var clock=new System.Diagnostics.Stopwatch();
                test.Sink.AfterDrag=delegate{clock.Restart();};
                Action update=delegate{
                    if(!clock.IsRunning||clock.ElapsedMilliseconds<60)return;
                    clock.Stop();
                    bool taken=test.Sink.Drags==1;
                    var a=test.Tree.Children[0];var b=test.Tree.Children[1];
                    a.ItemAddress=taken?0:22;a.ItemId=taken?0:2854;
                    b.ItemAddress=taken?22:0;b.ItemId=taken?2854:0;
                };
                test.BeforeRead=update;
                if(monitored)test.Port.SlotProbe=delegate(UiWidgetSnapshot slot){
                    update();return test.Tree.Children[slot.Address==2?0:1].ItemAddress==slot.ItemAddress;
                };
                test.Engine.Run(1,CancellationToken.None);
                Check(test.Sink.Drags==2&&test.Sink.Clicks==4&&!test.Engine.NeedsReturn,"60 ms simulated transfers, monitor="+monitored+", full reads="+test.Port.UiReads+", slot reads="+test.Port.ProbeReads);
            }
            var fallback=new ReturnFixture {Misses=0};
            fallback.Port.SlotProbe=delegate{throw new InvalidOperationException();};
            fallback.Engine.Run(1,CancellationToken.None);
            Check(fallback.Port.ProbeFallbacks==1&&fallback.Completed==1&&fallback.Sink.Drags==2,"failed monitor falls back without another drag");
            using(var cancelProbe=new CancellationTokenSource()){
                var stopped=new ReturnFixture {Misses=0};
                stopped.Port.SlotProbe=delegate{cancelProbe.Cancel();return true;};
                try{stopped.Engine.Run(1,cancelProbe.Token);}catch(OperationCanceledException){}
                Check(stopped.Sink.Drags==1&&stopped.Sink.Clicks==0&&stopped.Engine.NeedsReturn,"Stop during slot monitoring blocks trading");
            }
            foreach(int sequence in new[]{1,2}){
                var fast=new ReturnFixture(true){TakeMisses=1,Misses=1};
                fast.Settings.Delays=new TradeMacroDelays {ReturnSettleMs=100};
                fast.Settings.MinimalDelays=true;
                fast.Settings.ExperimentalQueuedBuy=true;
                var run=fast.Settings.ForRun();
                new TradeMacroEngine(fast.Port,run).Run(sequence,CancellationToken.None);
                Check(fast.Port.ConfiguredWaitMs==(sequence==1?60:20),"minimal mode adds 10 ms per Buy click and keeps Sell timing unchanged");
                Check(fast.Completed==1&&fast.Sink.Clicks==4&&fast.Sink.Bursts==0&&fast.Sink.Drags==4&&!fast.TakeSpeeds[1]&&!fast.ReturnSpeeds[1],"minimal timing preserves both recovery checks and sequential clicks");
                Check(run.ExperimentalFastInput&&run.ExperimentalFewerReads&&!run.ExperimentalMaxSpeed&&run.Delays.BackpackReadyTimeoutMs==2000&&run.ContainerSettleMs==300&&fast.Settings.Delays.ReturnSettleMs==100&&fast.Settings.ExperimentalQueuedBuy,"minimal timing keeps original settings and timeouts");
            }
            var middle=new ReturnFixture {Misses=0};
            middle.Settings.BuyLoops=3;middle.Client.TradeText="Sell";
            var resumed=new TradeMacroEngine(middle.Port,middle.Settings);
            int pauses=0;
            resumed.WaitForResume=delegate(string reason,CancellationToken ct){
                if(!reason.Contains("Sell loop 2/3")||middle.Sink.Clicks!=4)throw new Exception("Lost checkpoint");
                pauses++;middle.Tree.Children[0].ItemId=2854;middle.Tree.Children[0].ItemAddress=23;
            };
            resumed.Run(2,CancellationToken.None,delegate(int done,int total){
                if(done==1){middle.Tree.Children[0].ItemId=0;middle.Tree.Children[0].ItemAddress=0;}
            });
            Check(pauses==1&&middle.Completed==3&&middle.Sink.Clicks==12&&middle.Sink.Drags==6,"manual resume preserves the current Sell loop without replaying completed backpacks");
            foreach(string mode in new[]{"auto","manual","cancel","changed"}){
                var fixture=new ReturnFixture {Misses=0};
                var cfg=fixture.Settings;
                cfg.ContainerSequenceEnabled=true;cfg.ContainerCount=1;cfg.ContainerSettleMs=50;
                cfg.ContainerPoints[0]=new TradeMacroPoint {X=410,Y=110};
                cfg.ContainerPoints[20]=new TradeMacroPoint {X=510,Y=110};
                var shortcut=new UiWidgetSnapshot {Address=88,ItemAddress=89,ItemId=2854,Id="item4",IsItem=true,Enabled=true,Visible=true,Bounds=new Rectangle(400,100,32,32)};
                fixture.Tree.Children.Add(shortcut);
                var slot=fixture.Tree.Children[0];slot.ItemId=0;slot.ItemAddress=0;
                Action restore=delegate{slot.ItemId=2854;slot.ItemAddress=22;};
                int opens=0,manual=0;
                fixture.Sink.AfterClick=delegate{
                    if(fixture.Sink.Last.X!=410)return;
                    opens++;
                    if(mode=="changed")shortcut.ItemAddress++;
                    if(mode=="auto"&&opens==2)restore();
                };
                var engine=new TradeMacroEngine(fixture.Port,cfg);
                using(var stop=new CancellationTokenSource()){
                    engine.WaitForResume=delegate(string reason,CancellationToken ct){
                        manual++;
                        if(mode=="cancel")stop.Cancel();
                        else restore();
                    };
                    try{engine.RunContainers(1,stop.Token);}catch(OperationCanceledException){if(mode!="cancel")throw;}
                }
                Check(opens==(mode=="changed"?1:2)&&manual==(mode=="auto"?0:1)&&fixture.Sink.Clicks==opens+(mode=="cancel"?0:5)&&fixture.Completed==(mode=="cancel"?0:1),"empty pickup resumes without replaying transactions: "+mode);
            }
            foreach(int mode in new[]{1,2}){
                var f=new ReturnFixture(true){Misses=0};
                f.Settings.SkipDisabledClicks=true;
                f.Settings.ExperimentalQueuedBuy=true;
                f.Sink.AfterClick=delegate{f.Tree.Children[2].Enabled=false;};
                f.OnMessage=delegate(string message){if(message.Contains("skipped one"))f.Tree.Children[2].Enabled=true;};
                f.Run(mode,CancellationToken.None);
                Check(f.Sink.Clicks==2&&f.Sink.Down==4&&f.Completed==1&&f.Sink.Bursts==0,"disabled clicks skip only their own press and later enabled clicks still run");
            }
            var transient=Tree();
            transient.Children[2].Enabled=false;
            var probe=new Sink();
            int observations=0;
            var selective=new ClientTradeMacroPort(new Client(),probe,delegate{
                if(++observations==3)transient.Children[2].Enabled=true;
                return transient;
            });
            selective.ClickWhenEnabled(new Point(310,110),1,CancellationToken.None);
            Check(probe.Clicks==1&&probe.Down==1,"temporarily disabled button recovers before the press");
            ContainerUiTests.TradeReads();
            foreach(int mode in new[]{1,2}){
                var timed=new ReturnFixture {Misses=0,DelayedTake=true,TakeMisses=1};
                var delays=timed.Settings.Delays;
                delays.BuyAfterTakeMs=delays.SellAfterTakeMs=delays.BuyEndMs=delays.SellEndMs=500;
                delays.BuyClickGapMs=5;
                timed.Run(mode,CancellationToken.None);
                Check(timed.Completed==1&&timed.Port.ConfiguredWaitMs==20&&timed.TakeAttempts==1,"confirmed transfers skip fixed pauses and preserve four click gaps");
            }
            foreach(int sequence in new[]{1,2})foreach(bool fast in new[]{false,true})foreach(int missedLoop in new[]{3,20}){
                var f=new ReturnFixture(fast) {TakeMisses=1,Misses=0,MissTakeLoop=missedLoop};f.Settings.BuyLoops=20;
                int beforeRetry=-1,progress=0;
                f.OnMessage=delegate(string message){if(message.Contains("retrying the recorded pickup drag"))beforeRetry=f.Sink.Clicks;};
                f.Run(sequence,CancellationToken.None,delegate(int done,int total){progress=done;});
                Check(f.Completed==20&&progress==20&&f.TakeAttempts==21&&f.Sink.Drags==41&&f.Sink.Clicks==80&&beforeRetry==(missedLoop-1)*4,
                    (sequence==1?"Buy":"Sell")+" verifies and recovers pickup "+missedLoop+" before trade clicks in "+(fast?"fast":"normal")+" mode");
                Check(f.TakeSpeeds[missedLoop-1]==fast&&!f.TakeSpeeds[missedLoop],"a missed pickup retries with normal drag staging");
            }
            var delayed=new ReturnFixture {TakeMisses=1,DelayedTake=true,Misses=0};delayed.Engine.Run(1,CancellationToken.None);
            Check(delayed.Completed==1&&delayed.TakeAttempts==1&&delayed.Sink.Drags==2&&delayed.Sink.Clicks==4,
                "a delayed pickup is awaited before buying without replaying the drag");

            var persistent=new ReturnFixture {TakeMisses=10,Misses=0};int progressCount=0;
            Reject(delegate{persistent.Engine.Run(1,CancellationToken.None,delegate{progressCount++;});},"repeatedly ignored pickups stop after two retries");
            Check(persistent.TakeAttempts==3&&persistent.Sink.Drags==3&&persistent.Sink.Clicks==0&&progressCount==0&&persistent.Engine.CurrentAction.Contains("take backpack"),
                "an unconfirmed pickup sends no purchases and never reaches the empty return-source failure");

            foreach(string changed in new[]{"departed","wrong type","window","covered"}){
                var f=new ReturnFixture {TakeMisses=1,Misses=0};bool applied=false;
                f.BeforeRead=delegate{
                    if(f.TakeAttempts!=1||applied)return;applied=true;
                    if(changed=="departed"){f.Tree.Children[0].ItemId=0;f.Tree.Children[0].ItemAddress=0;}
                    if(changed=="wrong type"){f.Tree.Children[0].ItemId=0;f.Tree.Children[0].ItemAddress=0;f.Tree.Children[1].ItemId=999;f.Tree.Children[1].ItemAddress=99;}
                    if(changed=="window")f.Tree.Children[1].Address=99;
                    if(changed=="covered")f.Tree.Children.Add(new UiWidgetSnapshot {Address=99,Id="popup",Bounds=new Rectangle(200,100,32,32),Visible=true,Enabled=true});
                };
                Reject(delegate{f.Engine.Run(1,CancellationToken.None);},"ambiguous pickup "+changed+" blocks buying and replay");
                Check(f.Sink.Drags==1&&f.Sink.Down==1&&f.Sink.Clicks==0,"an ambiguous pickup is not mistaken for a completed transfer: "+changed);
            }
            foreach(string interrupt in new[]{"stop","source","destination","walking","health"}){
                using(var cancel=new CancellationTokenSource()){
                    var f=new ReturnFixture {TakeMisses=1,Misses=0};
                    f.OnMessage=delegate(string message){
                        if(!message.Contains("retrying the recorded pickup drag"))return;
                        if(interrupt=="stop")cancel.Cancel();
                        if(interrupt=="source")f.Tree.Children[0].ItemAddress=99;
                        if(interrupt=="destination"){f.Tree.Children[1].ItemAddress=99;f.Tree.Children[1].ItemId=2854;}
                        if(interrupt=="walking")f.Client.Walking=true;
                        if(interrupt=="health")f.Client.Health=20;
                    };
                    bool rejected=false;try{f.Engine.Run(1,cancel.Token);}catch(InvalidOperationException){rejected=true;}catch(OperationCanceledException){rejected=true;}
                    Check(rejected&&f.Sink.Drags==1&&f.Sink.Down==1&&f.Sink.Clicks==0,"pickup retry rechecks "+interrupt+" before another mouse-down or purchase");
                }
            }
            var recreated=new ReturnFixture {Misses=0};bool refreshed=false;
            recreated.BeforeRead=delegate{if(recreated.Holding&&recreated.ReturnAttempts==0&&!refreshed){recreated.Tree.Children[1].ItemAddress=99;refreshed=true;}};
            recreated.Engine.Run(1,CancellationToken.None);
            Check(recreated.Completed==1&&recreated.Sink.Drags==2&&recreated.Sink.Clicks==4&&recreated.Tree.Children[0].ItemAddress==99,
                "a pickup accepts a client-recreated item after paired source departure and same-type arrival");
            var appended=new ReturnFixture {TakeMisses=1,Misses=0};appended.Settings.Points[1]=new TradeMacroPoint {X=410,Y=110};
            appended.Tree.Children.Add(new UiWidgetSnapshot {Address=8,Id="item7",IsItem=true,Bounds=new Rectangle(400,100,32,32),Visible=true,Enabled=true});
            appended.Run(1,CancellationToken.None);
            Check(appended.Completed==1&&appended.TakeAttempts==2&&appended.Sink.Drags==3&&appended.Sink.Clicks==4,
                "pickup recovery observes the saved take-back slot when a container inserts away from the drop point");
        }
    }
}
