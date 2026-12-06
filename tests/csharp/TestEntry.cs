using System;
using System.IO;
namespace LuaActions {
    public static class TestEntry {
        [STAThread] public static int Main(string[] args) {
            try {
                string root=AppDomain.CurrentDomain.BaseDirectory;string mode=args.Length==0?"All":args[0];
                if(mode=="UI"){App.SmokeTest(root);return 0;}
                if(mode=="Performance"){WorldTests.Benchmark(root);return 0;}
                if(mode=="Project"){ProjectTests.Run(root);return 0;}
                VirtualMouseTests.Run();ContainerInputTests.Run();HealingSafetyTests.Run();
                if(mode=="Input")return 0;
                ProjectTests.Run(root);
                RuntimeProfilerTests.Run();RuntimeProfilerIntegrationTests.Run();RuntimeProfilerPanel.Test();RuntimeProfileStore.Test(root);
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
