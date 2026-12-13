using System;
using System.IO;
namespace LuaActions {
    public static class TestEntry {
        [STAThread] public static int Main(string[] args) {
            try {
                string root=AppDomain.CurrentDomain.BaseDirectory;string mode=args.Length==0?"All":args[0];
                if(mode=="UI"){App.SmokeTest(root);return 0;}
                if(mode=="Trade"){TradeConfirmationTests.Run();TradeBuyBurstTests.Run();TradeMacroTests.Run(root);return 0;}
                if(mode=="Packing"){BackpackRebuildTests.Run();VialSellingTests.Run();VialPackingTests.Run();VialPackingTests.Smoke(root);return 0;}
                if(mode=="Performance"){WorldTests.Benchmark(root);return 0;}
                if(mode=="Profiling"){RuntimeProfilerTests.Run();RuntimeProfilerIntegrationTests.Run();PlanningProfileTests.Run();PlanningProfileTests.Integration(root);RuntimeProfilerIntegrationTests.VisualDemand(root);RuntimeProfileStore.Test(root);return 0;}
                if(mode=="Project"){ProjectTests.Run(root);return 0;}
                if(mode=="Background"){BackgroundInputTests.Run();return 0;}
                if(mode=="Insights"){HuntInsightsTests.Run(root);HuntInsightsTests.Smoke(root);MainForm.PersistenceTest(root);return 0;}
                if(mode=="Focus"){
                    MovingLootTests.Tests(root);
                    var runner=new Runner(new DataOnlySink(),Console.WriteLine,new CaveConfig(),null,Runner.LoadHuntLibrary(root));
                    foreach(string test in new[]{"combat-first.lua","cover-detour.lua","focus-target.lua","focus-pursuit.lua"})runner.Run(File.ReadAllText(Path.Combine(root,"tests",test)),System.Threading.CancellationToken.None);
                    return 0;
                }
                VirtualMouseTests.Run();BackgroundInputTests.Run();ContainerInputTests.Run();LootRecoveryTests.Run();HealingSafetyTests.Run();
                if(mode=="Input")return 0;
                ProjectTests.Run(root);
                BackpackRebuildTests.Run();VialPackingTests.Run();
                VialSellingTests.Run();
                HuntInsightsTests.Run(root);
                RuntimeProfilerTests.Run();RuntimeProfilerIntegrationTests.Run();RuntimeProfilerPanel.Test();RuntimeProfileStore.Test(root);
                PlanningProfileTests.Run();PlanningProfileTests.Integration(root);
                MovingLootTests.Tests(root);
                TradeConfirmationTests.Run();TradeBuyBurstTests.Run();TradeMacroTests.Run(root);
                BufferedRuntimeLogTests.Run();MainForm.DiagnosticsUiTest(root);RuntimeProfilerIntegrationTests.VisualDemand(root);
                ObservationTests.Run();GameplayToolsTests.Run(root);FlightRecorderTests.Run(root);NativeActionTests.Run(root);RoutePlannerTests.Run(root);
                BackpackLootTests.Run();CorpseLearningTests.Run();ContainerUiTests.Run();ClientItemNamesTests.Run();LootCatalogTests.Run(root);
                FoodTests.Run();ManaPotionTests.Run(root);LootAlertTests.Run(root);AdaptiveStore.Test(root);GreetingStore.Test(root);
                SelectiveLootTests.Run();NestedLootTests.Run();CorpseDragTests.Run();DebugMapPanel.Test(root);MainForm.PersistenceTest(root);
                Tests.Run(root);CaveTests.Run(root);ClientDataTests.Run();WorldTests.Run(root);RouteTests.Run(root);
                Console.WriteLine("PASS: standalone project regression suite; simulated input only.");return 0;
            } catch(Exception error){Console.Error.WriteLine(error);return 1;}
        }
    }
}
