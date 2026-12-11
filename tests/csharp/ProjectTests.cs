using System;
using System.IO;
using System.Threading;
namespace LuaActions {
    public static class ProjectTests {
        public static void Run(string assets) {
            var profile=File.ReadAllText(Path.Combine(assets,"scripts","starter.lua"));var settings=HuntSettings.Read(profile);
            if(settings.LootBeforeCombat)throw new Exception("Loot before combat must default to off.");
            settings.LootBeforeCombat=true;var enabled=settings.Write(profile);
            if(!HuntSettings.Read(enabled).LootBeforeCombat||RouteDocument.Read(enabled).Points.Count!=RouteDocument.Read(profile).Points.Count)throw new Exception("Loot before combat must persist without changing the route.");
            settings.LootBeforeCombat=false;if(HuntSettings.Read(settings.Write(enabled)).LootBeforeCombat)throw new Exception("Loot before combat must remain switchable off.");
            string root=Path.Combine(Path.GetTempPath(),"TibiaScape-Bot-project-"+Guid.NewGuid().ToString("N"));
            string data=AppPaths.Prepare(assets,Path.Combine(root,"data"));
            string route=Path.Combine(data,"scripts","starter.lua");File.WriteAllText(route,"-- private route");
            string trade=Path.Combine(data,"trade-macros.json"),tradeBackup=trade+".bak";
            File.WriteAllText(trade,"{\"saved-coordinate\":123,\"saved-delay\":456}");File.WriteAllText(tradeBackup,"{\"saved-coordinate\":122}");
            AppPaths.Prepare(assets,data);
            if(File.ReadAllText(route)!="-- private route"||!File.Exists(Path.Combine(data,"lib","Hunt.lua")))throw new Exception("Application preparation must preserve private routes and seed current runtime assets.");
            if(File.ReadAllText(trade)!="{\"saved-coordinate\":123,\"saved-delay\":456}"||File.ReadAllText(tradeBackup)!="{\"saved-coordinate\":122}")throw new Exception("Updating runtime assets must preserve trade coordinates, delays and their backup.");
            using(var first=BotWorkspace.Acquire(root,"test")) {
                string second=null;Exception failure=null;
                var thread=new Thread(delegate(){try{using(var workspace=BotWorkspace.Acquire(root,"test"))second=workspace.Directory;}catch(Exception error){failure=error;}});
                thread.Start();if(!thread.Join(3000)||failure!=null||second==first.Directory)throw new Exception("Concurrent bot windows must get isolated workspaces.");
            }
            bool invalid=false;try{using(var unused=BotWorkspace.Acquire(root,"../other")){} }catch(ArgumentException){invalid=true;}
            if(!invalid)throw new Exception("Workspace names must not escape the data root.");
            var selected=new GameChoice {Pid=100,CharacterName="Hunt character"};ClientSelection.Require(selected,100,"Hunt character");
            foreach(bool changedPid in new[]{true,false}){bool rejected=false;try{ClientSelection.Require(selected,changedPid?200:100,changedPid?"Hunt character":"Training character");}catch(InvalidOperationException){rejected=true;}if(!rejected)throw new Exception("A different process or relogged character must fail before input starts.");}
            var view=ViewCalibration.Read("view={width=1920,height=1009}");
            if(view.Issue(new System.Drawing.Size(2560,1009))==null||view.Issue(new System.Drawing.Size(1920,1009))!=null||ViewCalibration.Read("view=nil")!=null)throw new Exception("Calibration must reject a different client size without inventing a view.");
            MainForm.ProjectUiTest(assets);
            RoutePanelLayoutTests.Run(assets);
            RouteToolTests.Run(assets);
            Console.WriteLine("PASS: standalone assets, private route preservation, concurrent workspace isolation and explicit client/readiness workflow");
        }
    }
    public sealed partial class MainForm {
        public static void ProjectUiTest(string root) {
            using(var form=new MainForm(root,false)) {
                try {
                    if(form.backgroundInput.Checked)throw new Exception("Unfocused input must be opt-in for existing profiles.");
                    if(form.insightsPanel.AutomaticTiming||form.insightsPanel.AnalyzeRoute)throw new Exception("Timing and route insights must be opt-in for existing profiles.");
                    form.backgroundInput.Checked=true;form.UpdateButtons();
                    if(!form.virtualClicks.Checked||!form.nativeData.Checked||form.virtualClicks.Enabled||form.nativeData.Enabled)throw new Exception("Unfocused hunts require window mouse input and native client data.");
                    form.backgroundInput.Checked=false;
                    form.timer.Stop();form.games.Items.Clear();form.UpdateButtons();
                    if(form.live.Enabled||!form.StartReadiness().Contains("Choose the character"))throw new Exception("No client must keep Start unavailable with a useful next action.");
                    form.instanceHotkeys=new InstanceHotkeys(delegate(int id,uint modifiers,uint key){return true;},delegate{});form.hotkey=form.instanceHotkeys.Acquire();
                    form.games.Items.Add(new GameChoice {Handle=form.Handle,Pid=int.MaxValue,Title="Hunt fixture"});form.games.SelectedIndex=0;
                    form.editor.Text=File.ReadAllText(Path.Combine(root,"scripts","starter.lua"));form.UpdateButtons();
                    if(form.live.Enabled||!form.StartReadiness().Contains("empty"))throw new Exception("Empty routes must show their blocker before starting.");
                    CheckStableStartButton(form,"empty route");
                    form.tabs.SelectedTab=form.skillingTab;form.UpdateButtons();if(!form.live.Enabled)throw new Exception("Skilling must remain independent of a hunt route.");
                    CheckStableStartButton(form,"skilling");
                    form.tabs.SelectedTab=form.toolsTab;form.toolTabs.SelectedIndex=1;form.editor.Text="bot.log('advanced fixture')";form.UpdateButtons();if(!form.advancedLive.Enabled||form.live.Enabled)throw new Exception("Advanced Lua execution must remain explicitly available without pretending to be a Hunt route.");
                    form.tabs.SelectedTab=form.homeTab;form.editor.Text=File.ReadAllText(Path.Combine(root,"scripts","minotaur-world.lua"));form.UpdateButtons();
                    if(form.live.Enabled||!form.StartReadiness().Contains("Calibrate"))throw new Exception("A mismatched view must block Start and explain the required calibration.");
                    CheckStableStartButton(form,"mismatched view");
                    form.ClientSize=new System.Drawing.Size(1920,1009);form.nextCalibrationCheck=DateTime.MinValue;form.UpdateButtons();
                    if(!form.live.Enabled||!form.Text.Contains("Hunt fixture")||!form.Text.Contains("2147483647"))throw new Exception("Ready routes must show the exact character and PID.");
                    CheckStableStartButton(form,"ready route");
                    int count=form.routePanel.PointCount;form.NewRoute();form.editor.Text="-- edited after clearing\r\n"+form.editor.Text;form.UndoRouteClear();if(form.routePanel.PointCount!=count||!form.editor.Text.StartsWith("-- edited after clearing"))throw new Exception("Undo must restore route points without overwriting subsequent profile edits.");
                } finally {form.timer.Stop();if(form.instanceHotkeys!=null)form.instanceHotkeys.Dispose();form.Close();}
            }
        }
        static void CheckStableStartButton(MainForm form,string state) {
            int changes=0;
            EventHandler changed=delegate {changes++;};
            form.live.EnabledChanged+=changed;
            try {for(int tick=0;tick<3;tick++)form.UpdateButtons();}
            finally {form.live.EnabledChanged-=changed;}
            if(changes!=0)throw new Exception("Repeated UI refreshes must not toggle Start for an unchanged "+state+"; observed "+changes+" enabled changes.");
        }
    }
}
