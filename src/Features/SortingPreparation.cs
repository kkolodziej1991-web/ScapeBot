using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
namespace LuaActions {
    internal sealed class SortingBagOpening {public ContainerUiBagItem Item;public int ItemId,ParentType,Slot=-1;public string ParentName,WidgetPath;public List<string> Roles=new List<string>();}
    internal static class SortingPreparation {
        public const string Script="while true do World.checkpoint();local result=World.sortLoot();if result=='idle' then bot.log('Sorting finished; ready. Items without a rule or available destination remain in the source.');bot.stop() elseif result=='waiting' then bot.log('Sorting deferred while moving or threatened; ready to retry.');bot.stop() end;bot.wait(150) end";
        public static bool WouldNavigateSource(SortingBagOpening target,LootSortSettings settings){return target.Item!=null&&target.Roles.Exists(r=>!r.StartsWith("Source:"))&&settings.Sources.Exists(s=>s.WindowId==target.Item.ParentWindow);}
        static string Key(ContainerSnapshot bag){return bag.Id+":"+bag.Instance+":"+bag.ItemInstance;}
        public static ContainerSnapshot Open(SortingBagOpening target,Func<ContainerUiSnapshot> read,IWindowActionSink sink,Func<bool> safe,CancellationToken token){
            sink.Check();if(!safe())throw new InvalidOperationException("Stand still with no nearby monsters before opening marked bags.");var before=read();var item=before.BackpackItems.Find(i=>i.Instance==target.Item.Instance&&i.ItemId==target.Item.ItemId);if(item==null)throw new InvalidOperationException("Marked backpack moved or is no longer visible; no click sent.");var point=new Point(item.Bounds.X+item.Bounds.Width/2,item.Bounds.Y+item.Bounds.Height/2);var roots=new HashSet<string>();foreach(var window in before.Windows)roots.Add(Key(window.Container));
            VerifiedInput.Send(sink,point,VerifiedClickKind.ContainerOpen,delegate{if(!safe())throw new InputTargetChangedException("Unsafe to open marked backpack.",null);var current=read().BackpackItems.Find(i=>i.Instance==item.Instance&&i.ItemId==item.ItemId&&i.Bounds.Contains(point));if(current==null)throw new InputTargetChangedException("Marked backpack changed before click.",null);},token);
            var clock=Stopwatch.StartNew();while(clock.ElapsedMilliseconds<5000){token.ThrowIfCancellationRequested();sink.Check();ContainerSnapshot found=null;int count=0;foreach(var window in read().Windows)if(window.IdentityMatched&&!window.CorpseCandidate&&window.Container.ItemId==item.ItemId&&!roots.Contains(Key(window.Container))){found=window.Container;count++;}if(count==1)return found;if(count>1)throw new InvalidOperationException("More than one matching bag opened; assignment not guessed.");if(token.WaitHandle.WaitOne(100))token.ThrowIfCancellationRequested();}
            throw new InvalidOperationException("Marked backpack did not open with a verified container response; no retry sent.");
        }

#if TESTS
internal static void Test(){
            var f=new ContainerInputTests.Fixture();var item=new ContainerUiBagItem {ItemId=2854,Instance="closed-backpack",Bounds=new Rectangle(395,95,30,30)};f.Ui.BackpackItems.Add(item);var target=new SortingBagOpening {Item=item};var fixture=f;f.OnClick=delegate{var bag=fixture.Ui.Windows[0].Container;bag.ItemId=2854;bag.Name="backpack";bag.Instance="opened-container";bag.ItemInstance="server-created-root";fixture.Ui.BackpackItems.Clear();};var result=Open(target,f.Read,f,delegate{return true;},CancellationToken.None);if(result.Id!=3||result.ItemInstance!="server-created-root"||f.ClickPresses!=1||f.Downs!=0)throw new Exception("Preparation must adopt the newly opened container, never an unrelated pre-existing bag.");
            f=new ContainerInputTests.Fixture();f.Ui.BackpackItems.Add(item);bool rejected=false;try{Open(target,f.Read,f,delegate{return false;},CancellationToken.None);}catch(InvalidOperationException){rejected=true;}if(!rejected||f.ClickPresses!=0)throw new Exception("Unsafe preparation must send no input.");
            f=new ContainerInputTests.Fixture();f.Ui.BackpackItems.Add(item);fixture=f;f.BeforeClickPress=delegate{fixture.Ui.BackpackItems.Clear();};rejected=false;try{Open(target,f.Read,f,delegate{return true;},CancellationToken.None);}catch(InvalidOperationException){rejected=true;}if(!rejected||f.ClickPresses!=0)throw new Exception("Backpack identity must be rechecked immediately before pressing.");
            f=new ContainerInputTests.Fixture {SimulateTransfer=true};var bags=f.Containers();var settings=new LootSortSettings();settings.Sources.Add(BagBinding.From(bags[0]));settings.Destinations["Materials"]=BagBinding.From(bags[1]);settings.Rules.Add(new LootSortRule {ItemId=42,Name="Fixture",Category="Materials"});var logs=new List<string>();using(var budget=new CancellationTokenSource()){budget.CancelAfter(5000);new Runner(f,logs.Add,new CaveConfig(),new GameplayToolsTests.SortingClient {Fixture=f}){SortOptions=settings}.Run(Script,budget.Token);}if(f.Downs!=1||!logs.Exists(s=>s.StartsWith("Sorting finished; ready"))||settings.Sources[0].Instance!=bags[0].Instance)throw new Exception("A sorting pass must return automatically after verified transfers and leave source binding unchanged.");
            target.Roles.Add("Materials");target.Item.ParentWindow=settings.Sources[0].WindowId;if(!WouldNavigateSource(target,settings))throw new Exception("Opening a destination must never navigate inside the source window.");
            Console.WriteLine("PASS: marked bag preparation and single-pass completion preserve the source, reject unsafe/stale targets and send no blind retry; fixture inputs only.");
        }
#endif

    }
}
