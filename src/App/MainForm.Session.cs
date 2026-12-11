using System;
using System.IO;
using System.Text;
using System.Drawing;
using System.Diagnostics;
using System.Threading;
using System.Windows.Forms;
namespace LuaActions { public sealed partial class MainForm {
        public sealed class SavedSession
        {
            public string Script, File, Character;
            public bool NativeData;
            public bool VirtualMouse;
            public bool BackgroundInput;
            public bool AutomaticTiming,AnalyzeRoute;
            public bool PerformanceGraph;
            public int RecorderMode;
            public int CompactLayoutVersion;
            public int VirtualLootSpeed;
            public int Tab, Direction, Floor, Insertion, Row, X, Y, Width, Height;
            public string TabKey;
            public int ToolTab;
            public string ToolTabKey;
            public bool Maximized;
            public bool? OverlayEnabled;
            public int? OverlayX, OverlayY;
        }
        void RestoreSession()
        {
            if (!persistSettings) return;
            string path=Path.Combine(root,"last-session.json");
            if (!System.IO.File.Exists(path)) return;
            try {
                var saved=new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<SavedSession>(System.IO.File.ReadAllText(path));
                if (saved==null || saved.Script==null || saved.Script.Length>262144) throw new InvalidDataException("Gespeicherte Sitzung ungueltig.");
                currentFile=saved.File; editor.Text=EditorText(saved.Script); nativeData.Checked=saved.NativeData;virtualClicks.Checked=saved.VirtualMouse;
                backgroundInput.Checked=saved.BackgroundInput;
                insightsPanel.AutomaticTiming=saved.AutomaticTiming;insightsPanel.AnalyzeRoute=saved.AnalyzeRoute;
                virtualLootSpeed.SelectedIndex=saved.VirtualLootSpeed>=0&&saved.VirtualLootSpeed<=2?saved.VirtualLootSpeed:0;
                profilerPanel.MeasurementEnabled=saved.PerformanceGraph;
                SetRecorderMode(saved.RecorderMode);
                overlayEnabled.Checked=saved.OverlayEnabled ?? true;
                if (overlay!=null) overlay.Offset=new Point(saved.OverlayX ?? 12,saved.OverlayY ?? 12);
                RestoreSavedTab(saved);
                routePanel.StairDirection=saved.Direction; routePanel.StairFloor=saved.Floor;
                routePanel.InsertionMode=Math.Max(0,Math.Min(2,saved.Insertion)); routePanel.SelectRow(saved.Row);
                for (int i=0;i<games.Items.Count;i++) if (((GameChoice)games.Items[i]).Title==saved.Character) { games.SelectedIndex=i; break; }
                var bounds=new Rectangle(saved.X,saved.Y,Math.Max(MinimumSize.Width,Math.Min(7680,saved.Width)),Math.Max(MinimumSize.Height,Math.Min(4320,saved.Height)));
                if(saved.CompactLayoutVersion<2)bounds.Size=Size;
                foreach (var screen in Screen.AllScreens) if (screen.WorkingArea.Contains(new Rectangle(bounds.X,bounds.Y,100,40))) { StartPosition=FormStartPosition.Manual; Bounds=bounds; break; }
                if (saved.Maximized && saved.CompactLayoutVersion>=2) WindowState=FormWindowState.Maximized;
                Log("Letzte Einstellungen und Editor-Entwurf wiederhergestellt. LIVE bei Bedarf starten.");
            } catch (Exception e) { Log("Sitzung konnte nicht wiederhergestellt werden: "+e.Message); }
        }
        void SaveSession(bool closing)
        {
            if (!persistSettings || (!closing && DateTime.UtcNow<nextSessionSave)) return;
            nextSessionSave=DateTime.UtcNow.AddSeconds(1);
            try {
                if (closing && (worker==null || !worker.IsAlive)) {
                    try { huntSettings.Commit(); if (routePanel.HasRoute) routePanel.Commit(); }
                    catch (Exception e) { Log("Editor-Entwurf wird trotz unvollstaendiger Eingabe gesichert: "+e.Message); }
                }
                Rectangle bounds=WindowState==FormWindowState.Normal ? Bounds : RestoreBounds;
                var game=games.SelectedItem as GameChoice;
                var saved=new SavedSession { Script=editor.Text, File=currentFile, Character=game==null ? null : game.Title,
                    NativeData=nativeData.Checked, Tab=tabs.SelectedIndex, TabKey=CurrentTabKey(), ToolTab=toolTabs==null ? 0 : toolTabs.SelectedIndex, ToolTabKey=toolTabs==null ? "gameplay" : toolTabs.SelectedIndex==0 ? "gameplay" : toolTabs.SelectedIndex==1 ? "lua" : toolTabs.SelectedIndex==3 ? "packing" : "alerts", Direction=routePanel.StairDirection, Floor=routePanel.StairFloor,
                    Insertion=routePanel.InsertionMode, Row=routePanel.SelectedRow, X=bounds.X,Y=bounds.Y,Width=bounds.Width,Height=bounds.Height,Maximized=WindowState==FormWindowState.Maximized };
                saved.CompactLayoutVersion=2;saved.VirtualMouse=virtualClicks.Checked;saved.BackgroundInput=backgroundInput.Checked;saved.AutomaticTiming=insightsPanel.AutomaticTiming;saved.AnalyzeRoute=insightsPanel.AnalyzeRoute;saved.VirtualLootSpeed=virtualLootSpeed.SelectedIndex;saved.PerformanceGraph=profilerPanel.MeasurementEnabled;saved.RecorderMode=recorderMode;saved.OverlayEnabled=overlayEnabled.Checked; saved.OverlayX=overlay==null ? 12 : overlay.Offset.X; saved.OverlayY=overlay==null ? 12 : overlay.Offset.Y;
                string json=new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(saved);
                if (json==lastSessionJson) return;
                string path=Path.Combine(root,"last-session.json"), temp=path+"."+Process.GetCurrentProcess().Id+".tmp";
                System.IO.File.WriteAllText(temp,json,new UTF8Encoding(false));
                if (System.IO.File.Exists(path)) System.IO.File.Replace(temp,path,path+".bak"); else System.IO.File.Move(temp,path);
                lastSessionJson=json;
            } catch (Exception e) { nextSessionSave=DateTime.UtcNow.AddSeconds(30); Log("Automatisches Speichern fehlgeschlagen: "+e.Message); }
        }
#if TESTS
        public static void PersistenceTest(string sourceRoot)
        {
            BotHome.Test();
            ControlOverlay.Test(sourceRoot);
            string testRoot=Path.Combine(Path.GetTempPath(),"LuaActions-session-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(testRoot,"scripts"));
            string original=System.IO.File.ReadAllText(Path.Combine(sourceRoot,"scripts","minotaur-world.lua"));
            System.IO.File.WriteAllText(Path.Combine(testRoot,"scripts","minotaur-world.lua"),original);
            string draft="-- unsaved draft with unicode: ä\r\nlocal unfinished =";
            using (var first=new MainForm(testRoot)) {
                string beforeCalibration=first.editor.Text;first.RecordWorld(true);if(first.editor.Text!=beforeCalibration||first.calibrateView.Checked)throw new Exception("Locked F6 must leave the profile unchanged.");
                first.RestoreSavedTab(new SavedSession {TabKey="loot"});if(first.tabs.SelectedTab!=first.lootTab)throw new Exception("Existing loot tab key must survive insertion of Home.");
                first.RestoreSavedTab(new SavedSession {Tab=1});if(first.tabs.SelectedTab!=first.settingsTab)throw new Exception("Legacy hunt tab migration must remain stable.");
                first.RestoreSavedTab(new SavedSession {TabKey="home"});if(first.tabs.SelectedTab!=first.homeTab)throw new Exception("Home tab key must restore.");
                first.RestoreSavedTab(new SavedSession {TabKey="performance"});if(first.tabs.SelectedTab!=first.performanceTab)throw new Exception("Performance tab key must restore.");
                first.RestoreSavedTab(new SavedSession {TabKey="trade"});if(first.tabs.SelectedTab!=first.tradeMacros.Parent||first.CurrentTabKey()!="trade"||first.tradeMacros.Active)throw new Exception("Trade tab must restore without activating input.");
                if(first.profilerPanel.MeasurementEnabled)throw new Exception("New sessions must default profiling off.");first.profilerPanel.MeasurementEnabled=true;
                first.editor.Text=draft; first.nativeData.Checked=false;first.virtualClicks.Checked=true;first.virtualLootSpeed.SelectedIndex=2;first.SetRecorderMode(1); first.tabs.SelectedIndex=2;
                first.routePanel.StairDirection=3; first.routePanel.InsertionMode=2;
                first.insightsPanel.AutomaticTiming=first.insightsPanel.AnalyzeRoute=true;
                first.SaveSession(false);
                first.editor.Text=draft+" 42"; first.nextSessionSave=DateTime.MinValue; first.SaveSession(false);
                using(first.runtimeProfiler.Begin("Wait","fixture saved wait"))Thread.SpinWait(100);
                first.profileSession="FIXTURE";first.profileRunTracked=true;first.PollRuntimeProfile();
                if(!first.WaitForProfileWrites(5000)||RuntimeProfileStore.Load(testRoot).Session!="FIXTURE")throw new Exception("Stopped runtime profile was not saved in the background.");
                string captured=File.ReadAllText(RuntimeProfileStore.ReportPath(testRoot));first.PollRuntimeProfile();
                if(first.profileRunTracked||File.ReadAllText(RuntimeProfileStore.ReportPath(testRoot))!=captured)throw new Exception("Idle polling overwrote the final runtime capture.");
                using(var release=new ManualResetEvent(false)){
                    var fixtureWorker=new Thread(delegate(){release.WaitOne(5000);}) {IsBackground=true};first.worker=fixtureWorker;fixtureWorker.Start();
                    try {
                        first.profileRunTracked=true;first.pauseSession=new PauseSession(delegate{return true;},delegate{return false;},delegate{});first.pauseSession.RequestPause();
                        first.PollRuntimeProfile();var pausedCapture=first.lastRuntimeProfile;var capturedUtc=first.lastProfileCapturedUtc;
                        first.nextProfileCapture=DateTime.MinValue;first.PollRuntimeProfile();
                        if(!first.profilePauseCaptured||!Object.ReferenceEquals(pausedCapture,first.lastRuntimeProfile)||capturedUtc!=first.lastProfileCapturedUtc)throw new Exception("Repeated pause polling aged the active runtime capture.");
                        first.profilerPanel.MeasurementEnabled=false;
                        if(!Object.ReferenceEquals(pausedCapture,first.lastRuntimeProfile)||capturedUtc!=first.lastProfileCapturedUtc)throw new Exception("Disabling profiling during pause replaced the active capture.");
                        first.profilerPanel.MeasurementEnabled=true;using(first.runtimeProfiler.Begin("Wait","fixture saved wait"))Thread.SpinWait(100);
                        first.pauseSession=null;first.PollRuntimeProfile();
                        if(first.profilePauseCaptured||Object.ReferenceEquals(pausedCapture,first.lastRuntimeProfile))throw new Exception("Resuming did not return to fresh runtime capture.");
                        first.pauseSession=new PauseSession(delegate{return true;},delegate{return false;},delegate{});first.pauseSession.RequestPause();first.PollRuntimeProfile();
                        pausedCapture=first.lastRuntimeProfile;capturedUtc=first.lastProfileCapturedUtc;release.Set();fixtureWorker.Join(1000);first.worker=null;first.PollRuntimeProfile();
                        if(!Object.ReferenceEquals(pausedCapture,first.lastRuntimeProfile)||capturedUtc!=first.lastProfileCapturedUtc||!first.WaitForProfileWrites(5000)||RuntimeProfileStore.Load(testRoot).CapturedUtc!=capturedUtc.ToString("o"))throw new Exception("Stopping after a pause overwrote the active capture or its actual capture time.");
                    }finally{release.Set();fixtureWorker.Join(1000);first.worker=null;first.pauseSession=null;}
                }
            }
            using (var restored=new MainForm(testRoot)) {
                if(!restored.insightsPanel.AutomaticTiming||!restored.insightsPanel.AnalyzeRoute)throw new Exception("Session restart did not restore the optional timing and route-analysis settings.");
                if (restored.editor.Text!=draft+" 42" || restored.nativeData.Checked || !restored.virtualClicks.Checked || restored.virtualLootSpeed.SelectedIndex!=2 || restored.recorderMode!=1 || !restored.profilerPanel.MeasurementEnabled || restored.tabs.SelectedIndex!=2 || restored.routePanel.StairDirection!=3 || restored.routePanel.InsertionMode!=2 || restored.worker!=null)
                    throw new Exception("Session restart did not restore draft/settings in idle state.");
                var capture=restored.profilerPanel.DisplayedSnapshot;bool named=false;
                if(capture!=null)foreach(var detail in capture.Details)if(detail.Detail=="fixture saved wait")named=true;
                if(!named||restored.profileSession!="FIXTURE")throw new Exception("Session restart did not load its last named runtime capture.");
            }
            if (!System.IO.File.Exists(Path.Combine(testRoot,"last-session.json.bak")) || System.IO.File.ReadAllText(Path.Combine(testRoot,"scripts","minotaur-world.lua"))!=original)
                throw new Exception("Autosave must retain a backup and preserve the original profile.");
            Console.WriteLine("PASS: session restart restores unsaved editor/settings, keeps backup and original profile, starts idle");
            Console.WriteLine("PASS: stopped profiling saves its last capture, idle polling retains it and restart restores named waits without starting a run");
            Console.WriteLine("PASS: pause freezes the last active capture, resume samples again, and stop retains its actual capture timestamp");
        }
#endif
} }
