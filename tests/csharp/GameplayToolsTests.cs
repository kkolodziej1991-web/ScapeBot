using System;
using System.IO;
using System.Collections.Generic;
using System.Threading;
using System.Web.Script.Serialization;
namespace LuaActions {
    public static class GameplayToolsTests {
        internal sealed class SortingClient : IClientData,IWorldData,IContainerData,IContainerUiData {
            public ContainerInputTests.Fixture Fixture;
            public ClientInfo Info {get{return new ClientInfo();}}
            public PlayerSnapshot Player(){return new PlayerSnapshot {Name="Sorting fixture",X=100,Y=100,Z=7,Health=200,MaxHealth=200};}
            public WorldSnapshot World(){return new WorldSnapshot {Player=Player(),Creatures=new CreatureSnapshot[0]};}
            public string ReadValue(long address,string type){throw new Exception("Unexpected memory read");}
            public ContainerSnapshot[] Containers(){return Fixture.Containers();}
            public ContainerUiSnapshot ContainerUi(){return Fixture.Read();}
        }
        static void Check(bool ok,string message){if(!ok)throw new Exception("Gameplay tools: "+message);Console.WriteLine("PASS: gameplay tools "+message);}
        static LootSortSettings Settings(ContainerSnapshot[] bags){var s=new LootSortSettings();s.Sources.Add(BagBinding.From(bags[0]));s.Destinations["Materials"]=BagBinding.From(bags[1]);s.Rules.Add(new LootSortRule {ItemId=42,Name="Fixture",Category="Materials"});return s;}
        public static void Run(string root) {
            UiEnglish.Install(root);
            var defaults=new JavaScriptSerializer().Deserialize<List<LootSortRule>>(File.ReadAllText(Path.Combine(root,"loot-sort-defaults.json")));
            var ids=new HashSet<int>();var categories=new HashSet<string>();foreach(var r in defaults){Check(ids.Add(r.ItemId),"unique imported item "+r.ItemId);categories.Add(r.Category);}
            Check(defaults.Count==95 && categories.Count==8,"imports all eight categories and 95 rules");
            Check(defaults.Exists(r=>r.ItemId==238&&r.Category=="Potions"),"great mana potion uses the client item ID 238 and the Potions category");
            var f=new ContainerInputTests.Fixture {SimulateTransfer=true};var bags=f.Containers();var config=Settings(bags);var log=new List<string>();
            var session=new LootSortSession(config,f,f.Read,f,log.Add);
            session.Tick(0,delegate{return false;},CancellationToken.None);Check(f.Downs==0,"no sorting while unsafe or moving");
            session.Tick(100,delegate{return true;},CancellationToken.None);session.Tick(200,delegate{return true;},CancellationToken.None);
            Check(f.Downs==1 && log.Exists(x=>x.Contains("Sorter verified")) && session.Tick(400,delegate{return true;},CancellationToken.None)=="idle","verifies source decrease and destination gain before finishing");
            f=new ContainerInputTests.Fixture();config=Settings(f.Containers());log.Clear();session=new LootSortSession(config,f,f.Read,f,log.Add);
            session.Tick(0,delegate{return true;},CancellationToken.None);session.Tick(6000,delegate{return true;},CancellationToken.None);session.Tick(6200,delegate{return true;},CancellationToken.None);
            Check(f.Downs==1 && log.Exists(x=>x.Contains("not confirmed")),"unconfirmed transfer is skipped rather than retried blindly");
            f=new ContainerInputTests.Fixture {SimulateTransfer=true};config=Settings(f.Containers());f.Ui.Windows[1].Container.Instance="reopened";
            session=new LootSortSession(config,f,f.Read,f,delegate{});session.Tick(0,delegate{return true;},CancellationToken.None);Check(f.Downs==0,"stale destination binding cannot move items");
            f=new ContainerInputTests.Fixture();bags=f.Containers();config=Settings(bags);config.Sources.Add(BagBinding.From(bags[1]));bool rejected=false;try{config.Validate();}catch(ArgumentException){rejected=true;}Check(rejected,"source/destination overlap rejected");
            config=Settings(bags);bags[1].Capacity=1;bags[1].Items=new[]{new ContainerItem {Id=2854,Count=1,Slot=0,Container=true,Instance="child"}};
            var move=LootSortPlanner.Next(config,bags,new HashSet<string>());Check(move!=null && move.OpenChild && move.Item.Instance=="child","full target chooses an identified nested backpack");
            config.OpenNested=false;Check(LootSortPlanner.Next(config,bags,new HashSet<string>())==null,"nested opening can be disabled");
            config.OpenNested=true;bags[1].Items[0].Id=999;Check(LootSortPlanner.Next(config,bags,new HashSet<string>())==null,"unknown containers are not opened");
            bags[0].FirstIndex=8;bags[1].Items=new ContainerItem[0];Check(LootSortPlanner.Next(config,bags,new HashSet<string>())==null,"paged/scrolled source requires first page");
            f=new ContainerInputTests.Fixture {SimulateTransfer=true};f.Ui.Windows[1].Container.Capacity=1;
            ContainerInputTests.Fixture.Items(f.Ui.Windows[1],new ContainerItem {Id=2854,Count=1,Instance="inventory-child",Container=true});
            config=Settings(f.Containers());config.Destinations["Potions"]=config.Destinations["Materials"];var fixture=f;f.OnClick=delegate {
                var destination=fixture.Ui.Windows[1];destination.Container.ItemId=2854;destination.Container.Instance="new-child-container";destination.Container.ItemInstance="server-created-root";destination.Container.Capacity=8;
                ContainerInputTests.Fixture.Items(destination);
            };
            log.Clear();session=new LootSortSession(config,f,f.Read,f,log.Add);
            foreach(long now in new long[]{0,100,300,400})session.Tick(now,delegate{return true;},CancellationToken.None);
            Check(f.ClickPresses==1 && f.Downs==1 && log.Exists(x=>x.Contains("Sorter verified")),"server-created nested root is adopted and subsequent transfer verified");
            Check(config.Destinations["Potions"].Instance==config.Destinations["Materials"].Instance,"shared destination categories adopt the same verified nested container");
            f=new ContainerInputTests.Fixture();ContainerInputTests.Fixture.Items(f.Ui.Windows[0],new ContainerItem {Id=42,Count=1,Instance="material"},new ContainerItem {Id=43,Count=1,Instance="jewel"});
            config=Settings(f.Containers());config.OpenNested=false;config.Rules.Add(new LootSortRule {ItemId=43,Name="Other category",Category="Jewels"});
            bags=f.Containers();bags[1].Capacity=1;bags[1].Items=new[]{new ContainerItem {Id=99,Count=1,Slot=0,Instance="full"}};
            var third=new ContainerSnapshot {Id=7,ItemId=2854,Name="Other backpack",Instance="C0",ItemInstance="C1",Capacity=8,Items=new ContainerItem[0]};config.Destinations["Jewels"]=BagBinding.From(third);
            move=LootSortPlanner.Next(config,new[]{bags[0],bags[1],third},new HashSet<string>());
            Check(move!=null && move.Item.Id==43 && move.Destination.Id==7,"a full category does not block another category");
            f=new ContainerInputTests.Fixture {SimulateTransfer=true};log.Clear();
            var sortingRunner=new Runner(f,log.Add,new CaveConfig(),new SortingClient {Fixture=f}) {SortOptions=Settings(f.Containers())};
            sortingRunner.Run("World.sortLoot();bot.wait(200);World.sortLoot();bot.wait(200);World.sortLoot()",CancellationToken.None);
            Check(f.Downs==1 && f.Containers()[0].Count(42)==0 && f.Containers()[1].Count(42)==2 && log.Exists(x=>x.Contains("Sorter verified")),"Lua sortLoot dispatch reaches verified sorting through the real runner");
            f=new ContainerInputTests.Fixture();var looterOptions=f.Config;
            Check(GameplayLootReadiness.Check(900,600,f.ClientSize,looterOptions,f.Containers(),false).Contains("900x600"),"mismatched F6 size is identified before any corpse input");
            Check(GameplayLootReadiness.Check(800,600,f.ClientSize,looterOptions,f.Containers(),false).Contains("Close assigned corpse window 3"),"pre-existing corpse window is reported without closing it");
            Check(GameplayLootReadiness.Check(800,600,f.ClientSize,looterOptions,f.Containers(),true)=="","owned active corpse window does not block verification");
            f.Closed=true;Check(GameplayLootReadiness.Check(800,600,f.ClientSize,looterOptions,f.Containers(),false)=="","closed corpse and open destination allow looting");
            var fullItems=new ContainerItem[8];for(int i=0;i<fullItems.Length;i++)fullItems[i]=new ContainerItem {Id=42,Count=1,Instance="full-"+i};ContainerInputTests.Fixture.Items(f.Ui.Windows[1],fullItems);
            Check(GameplayLootReadiness.Check(800,600,f.ClientSize,looterOptions,f.Containers(),false).Contains("full"),"full destination is explained before another corpse opens");
            Check(GameplayLootReadiness.Check(800,600,f.ClientSize,looterOptions,f.Containers(),true)=="","a just-filled destination does not block final transaction verification and cleanup");ContainerInputTests.Fixture.Items(f.Ui.Windows[1]);
            Check(GameplayLootReadiness.Check(800,600,f.ClientSize,looterOptions,new ContainerSnapshot[0],false).Contains("destination backpack"),"missing destination is reported before corpse opening");
            f.Closed=false;
            new Runner(new ContainerLootSink(f,f.Read,looterOptions),log.Add,new CaveConfig(),new SortingClient {Fixture=f},null,null,null,null,null,looterOptions).Run("local reason=World.gameplayLootReady({width=800,height=600});assert(reason:find('Close assigned corpse window 3'))",CancellationToken.None);
            Check(f.ClickPresses==0 && f.Downs==0,"Lua readiness dispatch returns setup blocker without inputs");
            // Lua fixtures replace World APIs. No client connection or game inputs.
            new Runner(new PreviewSink(),Console.WriteLine,new CaveConfig(),null,Runner.LoadHuntLibrary(root)).Run(File.ReadAllText(Path.Combine(root,"tests","gameplay-loot.lua")),CancellationToken.None);
            new Runner(new PreviewSink(),Console.WriteLine,new CaveConfig(),null,Runner.LoadHuntLibrary(root)).Run(File.ReadAllText(Path.Combine(root,"tests","gameplay-loot-readiness.lua")),CancellationToken.None);
            Check(UiEnglish.Text("Nord")=="North" && UiEnglish.Text("Jagd")=="Hunt","English display translation");
        }
    }
}
