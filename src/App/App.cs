using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using MoonSharp.Interpreter;

namespace LuaActions
{
    public sealed class GameChoice
    {
        public IntPtr Handle;
        public int Pid;
        public string Title;
        public string CharacterName;
        public override string ToString() { return Title + " (PID " + Pid + ")"; }
    }
    public sealed partial class MainForm : Form
    {
        readonly string root;
        readonly TextBox editor = new TextBox();
        readonly TextBox output = new TextBox();
        readonly StringBuilder pendingLogDisplay=new StringBuilder();
        DateTime nextLogDisplayAt;
        BufferedRuntimeLog runtimeLog;
        volatile bool fullMapRequested;
        volatile int recorderMode;
        readonly ToolStripMenuItem[] recorderModeItems=new ToolStripMenuItem[3];
        readonly RoutePanel routePanel;
        readonly HuntSettingsPanel huntSettings;
        readonly DebugMapPanel debugMap=new DebugMapPanel();
        readonly LootPanel lootPanel;
        DebugMapFrame pendingDebugMap;
        MapPoint[] displayedMarkers=new MapPoint[0];
        MapPoint markerOrigin;
        readonly HashSet<string> dismissedMarkers=new HashSet<string>();
        readonly Label status = new Label();
        readonly ComboBox games = new ComboBox();
        readonly Button preview, live, refresh;
        readonly Button caveButton;
        readonly Button dataButton;
        readonly Button advancedLive;
        readonly Button pauseButton;
        readonly Button restartButton;
        PauseSession pauseSession;
        InstanceHotkeys instanceHotkeys;
        readonly CheckBox nativeData = new CheckBox { Text = "Client-Daten", AutoSize = true, Padding = new Padding(0, 5, 0, 0) };
        readonly CheckBox virtualClicks = new CheckBox { Text = "Virtual mouse input (experimental)", AutoSize = true };
        readonly CheckBox backgroundInput=new CheckBox {Text="Unfocused hunt (experimental, not minimized)",AutoSize=true};
        readonly ComboBox virtualLootSpeed = new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,Width=100};
        readonly CheckBox calibrateView=new CheckBox {Text="Calibrate view (F6)",AutoSize=true};
        BotHome home;TabPage homeTab;Label profileLabel;
        readonly RuntimeProfiler runtimeProfiler=new RuntimeProfiler();
        readonly RouteInsights routeInsights;
        HuntInsightsPanel insightsPanel;
        ClientResponsePacing latestPacing;
        TabControl performanceViews;TabPage insightsPage;DateTime nextInsightsRefresh;
        RuntimeProfilerPanel profilerPanel;TabPage performanceTab;
        readonly object profileSaveGate=new object();
        RuntimeProfileReport pendingProfileSave;
        bool profileWriteRunning,pendingProfileNotify,profileSaveErrorLogged,profileRunTracked,profilePauseCaptured;
        ProfilerSnapshot lastRuntimeProfile;
        DateTime lastProfileCapturedUtc;
        string profileSession="idle";
        string lastMovementIntent;
        DateTime nextProfileCapture;
        readonly CheckBox overlayEnabled = new CheckBox { Text = "Overlay im Client", AutoSize = true, Checked=true, Padding=new Padding(0,5,0,0) };
        ControlOverlay overlay;
        int overlayRouteBaseline;
        readonly Stack<string> overlayRouteCaptures=new Stack<string>();
        volatile bool sessionSkinEnabled;volatile bool sessionDefensivePositioning;
        volatile int sessionKiteDistance=3;
        CaveSetup caveSetup;
        readonly ConcurrentQueue<string> messages = new ConcurrentQueue<string>();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        CancellationTokenSource cancel;
        Thread worker;
        RouteRecordingForm routeRecorderWindow;bool routeRecordingOpen;bool routePlannerOpen;
        bool lootImportOpen;
        bool hotkey;

        volatile string runStatus; volatile string clientIdentity="No client selected";
        string currentFile;
        string homeSettingsSource,homeProtection;
        bool homeHuntProfile,homeProtectionWarning;
        HuntSettings carriedHuntSettings;
        ClientData captureData;
        DateTime capturePollAt;
        readonly bool persistSettings;
        TabControl tabs, toolTabs;
        TabPage routeTab, settingsTab, lootTab, mapTab, toolsTab, skillingTab;
        SkillingPanel skillingPanel; bool sessionSkilling;
        GameplayToolsPanel gameplayTools; string sessionToolName;
        TradeMacrosPanel tradeMacros;
        TableLayoutPanel mainLayout;
        RowStyle logRowStyle;
        Button logToggle;
        DateTime nextSessionSave;
        string lastSessionJson;
        public MainForm(string root, bool persistSettings=true)
        {
            UiEnglish.Install(root);
            this.root = root; this.persistSettings=persistSettings;
            routeInsights=new RouteInsights(root);
            if(persistSettings)runtimeLog=new BufferedRuntimeLog(root,delegate(string message){messages.Enqueue(DateTime.Now.ToString("HH:mm:ss")+"  Log file unavailable: "+message);});
            Text = "TibiaScape Bot";
            virtualLootSpeed.Items.AddRange(new object[]{"Normal","Fast","Max"});virtualLootSpeed.SelectedIndex=0;virtualLootSpeed.Width=75;
            ClientSize = new Size(860, 760); MinimumSize = new Size(760, 600);
            Font = new Font("Segoe UI", 9);
            mainLayout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 5, ColumnCount = 1, Padding = new Padding(4) };
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            logRowStyle=new RowStyle(SizeType.Absolute,0);mainLayout.RowStyles.Add(logRowStyle);
            Controls.Add(mainLayout);
            var clientRow = new TableLayoutPanel { Dock = DockStyle.Fill,ColumnCount=4,RowCount=1,Margin=Padding.Empty };
            clientRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));clientRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));clientRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));clientRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            clientRow.Controls.Add(new Label { Text = "Client", AutoSize = true, Padding = new Padding(0, 7, 0, 0), Font = new Font("Segoe UI", 10, FontStyle.Bold) });
            games.DropDownStyle = ComboBoxStyle.DropDownList; games.Dock=DockStyle.Fill; clientRow.Controls.Add(games);
            refresh = Button("Aktualisieren", RefreshGames); clientRow.Controls.Add(refresh); clientRow.Controls.Add(overlayEnabled);
            live = Button("LIVE starten", delegate { Start(true); });
            live.MinimumSize=new Size(110,30);live.BackColor=Color.FromArgb(35,104,161);live.ForeColor=Color.White;live.Font=new Font(Font,FontStyle.Bold);
            live.EnabledChanged+=delegate{live.BackColor=live.Enabled?Color.FromArgb(35,104,161):SystemColors.Control;live.ForeColor=live.Enabled?Color.White:SystemColors.GrayText;};
            pauseButton = Button("Pause / F9", PauseFromButton);
            mainLayout.Controls.Add(clientRow);
            var files = new TableLayoutPanel { Dock = DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=Padding.Empty };
            files.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));files.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var profileActions=new FlowLayoutPanel {AutoSize=true,WrapContents=true,MaximumSize=new Size(400,0),Margin=Padding.Empty};
            profileActions.Controls.Add(Button("Open...", Open)); profileActions.Controls.Add(Button("Save", Save));
            caveButton = Button("New profile", delegate { if (worker != null && worker.IsAlive) return; try {CaptureCarriedHuntSettings();LoadProfile(DefaultHuntProfile(),true);nativeData.Checked = true;Log("New profile loaded; previous hunt settings retained.");} catch(Exception e){Log(Error(e));} }); profileActions.Controls.Add(caveButton);
            profileActions.Controls.Add(Button("Route leeren", NewRoute));
            profileLabel=new Label {AutoEllipsis=true,Dock=DockStyle.Fill,Padding=new Padding(3,6,0,0)};files.Controls.Add(profileLabel);
            var sessionActions=new FlowLayoutPanel {AutoSize=true,WrapContents=false,Dock=DockStyle.Fill,Margin=Padding.Empty};files.Controls.Add(sessionActions);
            sessionActions.Controls.Add(live);sessionActions.Controls.Add(pauseButton);sessionActions.Controls.Add(Button("Stop",Stop));
            restartButton=Button("More...",delegate{});var more=new ContextMenuStrip();more.Items.Add("Open profile...",null,delegate{Open();});more.Items.Add("Save profile",null,delegate{Save();});more.Items.Add("Clear route",null,delegate{NewRoute();});more.Items.Add("Base profile",null,delegate{if(worker!=null&&worker.IsAlive)return;try{CaptureCarriedHuntSettings();LoadProfile(DefaultHuntProfile(),true);nativeData.Checked=true;}catch(Exception e){Log(Error(e));}});more.Opening+=delegate{for(int item=0;item<4;item++)more.Items[item].Enabled=worker==null||!worker.IsAlive;};more.Items.Add(new ToolStripSeparator());more.Items.Add("Record route...",null,delegate{OpenRouteRecorder();});more.Items.Add("Report problem",null,delegate{SaveProblemReport();});
            more.Items.Add("Restart app",null,delegate {RestartApp();});more.Items.Add("Hotkeys",null,delegate {MessageBox.Show(this,instanceHotkeys==null||!instanceHotkeys.Available?"No shortcut set is available. Close an unused bot window and restart.":instanceHotkeys.Help,"Hotkeys",MessageBoxButtons.OK,MessageBoxIcon.Information);});
            var undoClear=more.Items.Add("Undo last route clear",null,delegate{UndoRouteClear();});more.Opening+=delegate{undoClear.Enabled=routeBeforeClear!=null&&routeClearFile==currentFile&&(worker==null||!worker.IsAlive);};
            more.Items.Add("Live-Leistungsgraph",null,delegate{tabs.SelectedTab=performanceTab;});
            var recordingMenu=new ToolStripMenuItem("Problemaufzeichnung");
            string[] recordingNames={"Sparsam (bis 2/s)","Detailliert (bis 5/s)","Aus"};
            for(int index=0;index<recordingNames.Length;index++){int selectedMode=index;var item=new ToolStripMenuItem(recordingNames[index]);item.Click+=delegate{SetRecorderMode(selectedMode);Log("Problemaufzeichnung: "+recordingNames[selectedMode]);};recorderModeItems[index]=item;recordingMenu.DropDownItems.Add(item);}
            more.Items.Add(recordingMenu);SetRecorderMode(0);
            restartButton.Click+=delegate {more.Show(restartButton,new Point(0,restartButton.Height));};restartButton.Disposed+=delegate {more.Dispose();};sessionActions.Controls.Add(restartButton);
            mainLayout.Controls.Add(files);
            editor.Multiline = true; editor.AcceptsTab = true; editor.AcceptsReturn = true; editor.ScrollBars = ScrollBars.Both;
            editor.WordWrap = false; editor.Dock = DockStyle.Fill; editor.Font = new Font("Consolas", 11); editor.MaxLength = 65536;
            editor.BackColor = Color.FromArgb(24, 29, 39); editor.ForeColor = Color.FromArgb(220, 231, 240);
            tabs = new AccentTabControl { Dock = DockStyle.Fill };
            routeTab = new TabPage("Cavebot"); var scriptTab = new TabPage("Lua");
            routePanel = new RoutePanel(delegate { return editor.Text; }, delegate(string text) { editor.Text = EditorText(text); }, ReadSelectedPlayer, Log);
            routePanel.OpenExperimentalPlanner=OpenRoutePlanner;routePanel.OpenRecorder=OpenRouteRecorder;routePanel.ChooseRopeTool=ChooseRopeTool;
            huntSettings = new HuntSettingsPanel(delegate { return editor.Text; }, UpdateHuntSettingsText, Log,delegate { AdaptiveStore.Reset(root); Log("Alle Lerndaten zurueckgesetzt. Route unveraendert."); });
            settingsTab = new TabPage("Jagd"); settingsTab.Controls.Add(huntSettings);
            routeTab.Controls.Add(routePanel); scriptTab.Controls.Add(editor);
            mapTab=new TabPage("Karte"); mapTab.Controls.Add(debugMap);
            lootPanel=new LootPanel(root,persistSettings,delegate {return games.SelectedItem as GameChoice;},Log,StartLootTest,delegate(bool open){lootImportOpen=open;UpdateButtons();});
            lootTab=new TabPage("Loot");lootTab.Controls.Add(lootPanel);
            var alertTab=new TabPage("Loot-Alarm");alertTab.Controls.Add(new LootAlertPanel(root,persistSettings,delegate {return games.SelectedItem as GameChoice;},delegate {return worker==null || !worker.IsAlive || (pauseSession!=null && pauseSession.Requested);},Log));
            toolsTab=new TabPage("Werkzeuge");toolTabs=new AccentTabControl {Dock=DockStyle.Fill};var gameplayTab=new TabPage("Gameplay tools");
            gameplayTools=new GameplayToolsPanel(root,persistSettings,ReadToolContainers,delegate {Start(true,false,1);},delegate {Start(true,false,2);},Stop,PauseFromButton,Log);gameplayTab.Controls.Add(gameplayTools);
            toolTabs.TabPages.AddRange(new[]{gameplayTab,scriptTab,alertTab});
            var vialTab=new TabPage("Vial helper");
            var vialHelp=new FlowLayoutPanel {Dock=DockStyle.Fill,Padding=new Padding(12),FlowDirection=FlowDirection.TopDown};
            vialHelp.Controls.Add(new Label {AutoSize=true,Text="Fill a hovered backpack with six maximum vial purchases, then return it. No backpack assignments needed."});
            vialHelp.Controls.Add(Button("Open vial helper",OpenVialPacking));
            vialHelp.Controls.Add(Button("Open backpack sorter",OpenBackpackSorter));vialTab.Controls.Add(vialHelp);toolTabs.TabPages.Add(vialTab);
            var toolsLayout=new TableLayoutPanel {Dock=DockStyle.Fill,RowCount=2,ColumnCount=1,Padding=new Padding(4)};
            toolsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute,36));toolsLayout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            var toolActions=new FlowLayoutPanel {Dock=DockStyle.Fill,WrapContents=false};
            preview = Button("Testlauf", delegate { Start(false); }); toolActions.Controls.Add(preview);
            dataButton = Button("Daten lesen", delegate { Start(false, true); }); toolActions.Controls.Add(dataButton);
            advancedLive=Button("Run Lua live",delegate{Start(true);});toolActions.Controls.Add(advancedLive);
            toolActions.Controls.Add(Button("Syntax pruefen", delegate { try { Runner.Validate(editor.Text); Log("Syntax OK."); } catch (Exception e) { Log(Error(e)); } }));
            toolActions.Controls.Add(Button("Welt-Daten", delegate { if (worker != null && worker.IsAlive) return; currentFile = Path.Combine(root, "scripts", "world-state.lua"); editor.Text = EditorText(File.ReadAllText(currentFile)); nativeData.Checked = true; Log("Client waehlen, dann Daten lesen."); }));
            toolActions.Controls.Add(nativeData);
            var inputOptions=new FlowLayoutPanel {Dock=DockStyle.Fill,WrapContents=false};inputOptions.Controls.Add(virtualClicks);inputOptions.Controls.Add(new Label {Text="Loot speed",AutoSize=true,Padding=new Padding(8,5,0,0)});inputOptions.Controls.Add(virtualLootSpeed);inputOptions.Controls.Add(calibrateView);
            virtualClicks.Text="Virtual mouse input";
            inputOptions.Controls.Add(backgroundInput);
            backgroundInput.CheckedChanged+=delegate{if(backgroundInput.Checked){virtualClicks.Checked=true;nativeData.Checked=true;}UpdateButtons();};
            calibrateView.CheckedChanged+=delegate {UpdateCalibrationShortcut();};
            var toolsHeader=new TableLayoutPanel {Dock=DockStyle.Fill,RowCount=1,ColumnCount=1};toolsHeader.RowStyles.Add(new RowStyle(SizeType.Absolute,36));toolsHeader.Controls.Add(toolActions,0,0);
            toolsLayout.Controls.Add(toolsHeader,0,0);toolsLayout.Controls.Add(toolTabs,0,1);toolsTab.Controls.Add(toolsLayout);
            toolTabs.SelectedIndexChanged+=delegate {toolsHeader.Visible=toolTabs.SelectedIndex==1;toolsLayout.RowStyles[0].Height=toolsHeader.Visible ? 36 : 0;};toolsHeader.Visible=false;toolsLayout.RowStyles[0].Height=0;
            skillingTab=new TabPage("Skilling");skillingPanel=new SkillingPanel(root,persistSettings,delegate {Start(true);},Log);skillingTab.Controls.Add(skillingPanel);
            homeTab=new TabPage("Home");home=new BotHome(profileActions,inputOptions,
                delegate{tabs.SelectedTab=homeTab;Start(true);},delegate{tabs.SelectedTab=skillingTab;Start(true);},TogglePause,Stop,
                delegate{tabs.SelectedTab=settingsTab;},delegate{tabs.SelectedTab=routeTab;},delegate{tabs.SelectedTab=lootTab;},delegate{tabs.SelectedTab=skillingTab;},delegate{tabs.SelectedTab=toolsTab;},huntSettings.CreateQuickSettings(),delegate{tabs.SelectedTab=settingsTab;huntSettings.ShowManaPotionForSmokeTest();});homeTab.Controls.Add(home);
            profilerPanel=new RuntimeProfilerPanel(runtimeProfiler);performanceTab=new TabPage("Leistung");
            performanceViews=new TabControl {Dock=DockStyle.Fill};var timingPage=new TabPage("Timing profiler");timingPage.Controls.Add(profilerPanel);
            insightsPanel=new HuntInsightsPanel(routeInsights);insightsPage=new TabPage("Hunt insights");insightsPage.Controls.Add(insightsPanel);performanceViews.TabPages.AddRange(new[]{timingPage,insightsPage});performanceTab.Controls.Add(performanceViews);
            routePanel.OpenReport=delegate{tabs.SelectedTab=performanceTab;performanceViews.SelectedTab=insightsPage;insightsPanel.RefreshReport(latestPacing);};
            insightsPanel.ShowWaypoint=delegate(int index){if(!routeInsights.Matches(editor.Text)){MessageBox.Show(this,"Load the route belonging to this report before selecting its waypoint.","Route report");return;}tabs.SelectedTab=routeTab;routePanel.SelectRow(index);};
            profilerPanel.MeasurementChanged+=delegate(bool enabled){
                Log(enabled?"Live-Laufzeitmessung eingeschaltet.":"Live-Laufzeitmessung ausgeschaltet.");
                if(!enabled&&profileRunTracked)CaptureRuntimeProfile("measurement disabled",true,!profilePauseCaptured);
                else if(enabled&&profilePauseCaptured&&lastRuntimeProfile!=null)profilerPanel.ShowCapturedSnapshot(lastRuntimeProfile,"Pause / letzter aktiver Messstand");
                nextProfileCapture=DateTime.MinValue;
            };
            profilerPanel.ExportRequested+=delegate(ProfilerSnapshot snapshot){QueueRuntimeProfile(snapshot,"manual capture",true);};
            tradeMacros=new TradeMacrosPanel(root,persistSettings,delegate{return games.SelectedItem as GameChoice;},Log);var tradeTab=new TabPage("Trade macros");tradeTab.Controls.Add(tradeMacros);
            tabs.TabPages.AddRange(new[]{homeTab,routeTab,settingsTab,lootTab,mapTab,skillingTab,toolsTab,performanceTab,tradeTab});mainLayout.Controls.Add(tabs);
            editor.TextChanged += delegate { routePanel.Reload(editor.Text); huntSettings.Reload(editor.Text); };
            var statusRow=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=2,RowCount=1};statusRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));statusRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            status.Dock = DockStyle.Fill; status.Text = "Bereit.";status.Padding=new Padding(3,4,0,0);statusRow.Controls.Add(status);
            logToggle=Button("Protokoll",ToggleLog);logToggle.Height=25;statusRow.Controls.Add(logToggle);mainLayout.Controls.Add(statusRow);
            output.Multiline = true; output.ReadOnly = true; output.Dock = DockStyle.Fill; output.ScrollBars = ScrollBars.Vertical;
            output.Font = new Font("Consolas", 9);output.Visible=false;mainLayout.Controls.Add(output);
            currentFile = DefaultHuntProfile(); editor.Text = EditorText(File.ReadAllText(currentFile, Encoding.UTF8)); nativeData.Checked = true;
            Shown += delegate {
                instanceHotkeys=new InstanceHotkeys(Handle);hotkey=instanceHotkeys.Acquire();
                if(hotkey){Log("This window's shortcuts: "+instanceHotkeys.Range+". F8 remains an emergency stop for all sessions.");UpdateClientIdentity();}
                else Log("No shortcut set is available (F5-F10, Ctrl, Alt or Ctrl+Alt). Close an unused bot window and restart; LIVE is disabled.");
                UpdateCalibrationShortcut();UpdateButtons();
            };
            FormClosing += delegate { Stop(); if (worker != null && worker.IsAlive) worker.Join(1500); timer.Stop(); if(instanceHotkeys!=null)instanceHotkeys.Dispose();hotkey=false; };
            FormClosing += delegate {
                if(profileRunTracked){profileRunTracked=false;CaptureRuntimeProfile("Fenster geschlossen / letzter Messstand",true,!profilePauseCaptured);}
                WaitForProfileWrites(400);
                SaveSession(true); if (captureData != null) captureData.Dispose();
            };
            games.SelectedIndexChanged += delegate { if(tradeMacros!=null&&tradeMacros.Active)tradeMacros.StopHelper(); UpdateClientIdentity(); if (captureData != null) captureData.Dispose(); captureData = null; RefreshCaptureDisplay(); lootPanel.RefreshClientNames(false); };
            timer.Interval = 75; timer.Tick += delegate { UpdateDiagnosticDemand();Drain(); UpdateButtons(); UpdateOverlay(); SaveSession(false); PollRuntimeProfile(); if (DateTime.UtcNow >= capturePollAt && (worker == null || !worker.IsAlive)) RefreshCaptureDisplay(); };
            tabs.SelectedIndexChanged+=delegate{UpdateDiagnosticDemand();};Resize+=delegate{UpdateDiagnosticDemand();};VisibleChanged+=delegate{UpdateDiagnosticDemand();};
            overlay=new ControlOverlay(new OverlayCommands {
                Start=delegate {if(live.Enabled){overlay.SetRouteMode(false);Start(true);}},Pause=delegate{OverlayPause(false);},Resume=delegate{OverlayPause(true);},Stop=Stop,
                ToggleDefensive=ToggleDefensive,ToggleSkin=ToggleSkin,ChangeDistance=ChangeKiteDistance,RouteModeChanged=OverlayRouteModeChanged,
                DismissMarker=DismissMarker,ReportProblem=SaveProblemReport,
                AddWaypoint=delegate{OverlayRouteAdd(routePanel.AppendWaypoint,"Wegpunkt gespeichert");},
                AddStair=delegate{OverlayRouteAdd(routePanel.AppendStair,"Treppe gespeichert");},
                AddTeleport=delegate{OverlayRouteAdd(routePanel.AppendTeleport,"F2-Punkt gespeichert");},
                AddRightClickUp=delegate{OverlayRouteAdd(routePanel.AppendRightClickUp,"Rechtsklick-hoch-Punkt gespeichert");},
                UndoWaypoint=OverlayRouteUndo,
                SetDirection=delegate(int value){OverlayRouteAction(delegate{routePanel.StairDirection=value;},"Treppenrichtung: "+new[]{"Nord","Ost","Sued","West"}[value]);},
                ToggleFloor=delegate{OverlayRouteAction(routePanel.ToggleStairFloor,"Zieletage geaendert");}
            });
            UiEnglish.Attach(this);
            timer.Start(); RefreshGames(); RestoreSession(); if(games.Items.Count>1)games.SelectedIndex=-1; UpdateClientIdentity();
            if(persistSettings)try {var report=RuntimeProfileStore.Load(root);if(report!=null){lastRuntimeProfile=report.Snapshot;DateTime.TryParse(report.CapturedUtc??report.SavedUtc,null,System.Globalization.DateTimeStyles.RoundtripKind,out lastProfileCapturedUtc);profileSession=report.Session??"idle";profilerPanel.ShowCapturedSnapshot(report.Snapshot,"letzte Messung: "+(report.CapturedUtc??report.SavedUtc)+" (UTC)");}}catch(Exception e){Log("Letzte Laufzeitmessung konnte nicht geladen werden: "+e.Message);}
            if(HuntSettings.Supports(editor.Text))carriedHuntSettings=HuntSettings.Read(editor.Text);
        }
        static Button Button(string text, Action action)
        {
            var button = new Button { Text = text, AutoSize = true, Height = 30, Margin=new Padding(3,2,3,2) };
            button.Click += delegate { action(); }; return button;
        }
        void ToggleLog()
        {
            bool show=!output.Visible;
            output.Visible=show;logRowStyle.Height=show ? 130 : 0;
            logToggle.Text=show ? "Protokoll ausblenden" : "Protokoll";
            if(show)FlushLogDisplay(true);
        }
        void SetRecorderMode(int mode){
            recorderMode=mode>=0&&mode<=2?mode:0;
            for(int index=0;index<recorderModeItems.Length;index++)if(recorderModeItems[index]!=null)recorderModeItems[index].Checked=index==recorderMode;
            var recorder=flightRecorder;if(recorder!=null){recorder.CaptureIntervalMs=recorderMode==1?200:500;recorder.Enabled=recorderMode!=2;}
        }
        void UpdateDiagnosticDemand(){
            fullMapRequested=Visible&&WindowState!=FormWindowState.Minimized&&debugMap.WantsLiveDetails;
            var recorder=flightRecorder;if(recorder!=null){int interval=recorderMode==1?200:500;bool enabled=recorderMode!=2;if(recorder.CaptureIntervalMs!=interval)recorder.CaptureIntervalMs=interval;if(recorder.Enabled!=enabled)recorder.Enabled=enabled;}
        }
        void FlushLogDisplay(bool force=false){
            if(!output.Visible||pendingLogDisplay.Length==0||!force&&DateTime.UtcNow<nextLogDisplayAt)return;
            nextLogDisplayAt=DateTime.UtcNow.AddMilliseconds(250);output.AppendText(pendingLogDisplay.ToString());pendingLogDisplay.Length=0;
            if(output.TextLength>40000)output.Text=output.Text.Substring(output.TextLength-25000);
            output.SelectionStart=output.TextLength;output.ScrollToCaret();
        }
        public static void DiagnosticsUiTest(string root){
            using(var form=new MainForm(root,false)){
                form.timer.Stop();form.Log("fixture hidden log");form.Drain();
                if(form.output.TextLength!=0||form.pendingLogDisplay.Length==0)throw new Exception("A hidden log should buffer without formatting its TextBox.");
                form.Show();Application.DoEvents();form.timer.Stop();form.tabs.SelectedTab=form.homeTab;form.UpdateDiagnosticDemand();
                if(form.fullMapRequested)throw new Exception("Home must request only summary snapshots.");
                form.tabs.SelectedTab=form.mapTab;form.UpdateDiagnosticDemand();if(!form.fullMapRequested)throw new Exception("The visible map must request full details.");
                form.WindowState=FormWindowState.Minimized;form.UpdateDiagnosticDemand();if(form.fullMapRequested)throw new Exception("A minimized app must not request full map details.");
                form.WindowState=FormWindowState.Normal;form.tabs.SelectedTab=form.homeTab;
                form.ToggleLog();form.Drain();form.FlushLogDisplay(true);
                if(!form.output.Text.Contains("fixture hidden log")||form.pendingLogDisplay.Length!=0)throw new Exception("Showing the log must flush the retained latest lines.");
                form.ToggleLog();int before=form.output.TextLength;
                for(int index=0;index<600;index++)form.Log("fixture "+index+" "+new string('x',100));form.Drain();
                if(form.output.TextLength!=before||form.pendingLogDisplay.Length>30000)throw new Exception("Hidden display work must stay bounded without touching TextBox text.");
                form.flightRecorder=new FlightRecorder();form.SetRecorderMode(2);if(form.flightRecorder.Enabled)throw new Exception("Recorder off mode must apply during a session.");
                form.SetRecorderMode(1);if(!form.flightRecorder.Enabled||form.flightRecorder.CaptureIntervalMs!=200)throw new Exception("Detailed recording must apply its live cadence.");
                form.SetRecorderMode(0);if(!form.flightRecorder.Enabled||form.flightRecorder.CaptureIntervalMs!=500)throw new Exception("Lightweight recording must remain the default cadence.");
                form.Close();
            }
            Console.WriteLine("PASS: hidden/minimized map demand, bounded hidden log display and live recording modes; no game input");
        }
        void RestartApp()
        {
            try {
                SaveSession(true);
                var info=new ProcessStartInfo {
                    FileName=Application.ExecutablePath,
                    Arguments="--data-root \""+Directory.GetParent(root).FullName+"\" --profile \""+Path.GetFileName(root)+"\" --wait-pid "+Process.GetCurrentProcess().Id,
                    UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,
                    WorkingDirectory=root
                };
                Process.Start(info);runStatus="Neustart: Einstellungen gespeichert; neuer Stand wird geladen.";Close();
            } catch(Exception e) {Log("Neustart fehlgeschlagen: "+e.Message);}
        }
        string CurrentTabKey()
        {
            if(tabs.SelectedTab==homeTab)return "home";
            if(tabs.SelectedTab==routeTab)return "route";
            if(tabs.SelectedTab==settingsTab)return "hunt";
            if(tabs.SelectedTab==lootTab)return "loot";
            if(tabs.SelectedTab==mapTab)return "map";
            if(tabs.SelectedTab==skillingTab)return "skilling";
            if(tabs.SelectedTab==performanceTab)return "performance";
            if(tradeMacros!=null&&tabs.SelectedTab==tradeMacros.Parent)return "trade";
            return "tools";
        }
        void RestoreSavedTab(SavedSession saved)
        {
            if(toolTabs!=null)toolTabs.SelectedIndex=saved.ToolTabKey=="gameplay" ? 0 : saved.ToolTabKey=="lua" ? 1 : saved.ToolTabKey=="alerts" ? 2 : saved.ToolTabKey=="packing" ? 3 : Math.Max(1,Math.Min(2,saved.ToolTab+1));
            if(!String.IsNullOrEmpty(saved.TabKey)) {
                tabs.SelectedTab=saved.TabKey=="home" ? homeTab : saved.TabKey=="hunt" ? settingsTab : saved.TabKey=="loot" ? lootTab : saved.TabKey=="map" ? mapTab : saved.TabKey=="tools" ? toolsTab : saved.TabKey=="skilling" ? skillingTab : saved.TabKey=="performance" ? performanceTab : saved.TabKey=="trade" ? (TabPage)tradeMacros.Parent : routeTab;
                return;
            }
            // Migration from the former seven top-level tabs.
            if(saved.Tab==1)tabs.SelectedTab=settingsTab;
            else if(saved.Tab==3)tabs.SelectedTab=mapTab;
            else if(saved.Tab==4)tabs.SelectedTab=lootTab;
            else if(saved.Tab==2 || saved.Tab==5 || saved.Tab==6) {
                tabs.SelectedTab=toolsTab;toolTabs.SelectedIndex=saved.Tab==5 ? 2 : 1;
            } else tabs.SelectedTab=routeTab;
        }
        static string Error(Exception e)
        {
            var lua = e as InterpreterException;
            return "Fehler: " + (lua == null ? e.Message : lua.DecoratedMessage ?? lua.Message);
        }
        internal static string EditorText(string text) { return text.Replace("\r\n", "\n").Replace("\r", "\n").Replace("\n", "\r\n"); }
        internal void ShowLootForSmokeTest() {tabs.SelectedTab=lootTab;lootPanel.ShowNamesForSmokeTest();}
        internal void ShowLootCalibrationForSmokeTest() {tabs.SelectedTab=lootTab;lootPanel.ShowCalibrationForSmokeTest();}
        internal void ShowLootItemsForSmokeTest() {tabs.SelectedTab=lootTab;lootPanel.ShowItemsForSmokeTest();}
        internal void ShowLootAlertForSmokeTest() {tabs.SelectedTab=toolsTab;toolTabs.SelectedIndex=2;}
        internal void ShowGameplayToolsForSmokeTest(bool afterCombat) {tabs.SelectedTab=toolsTab;toolTabs.SelectedIndex=0;if(afterCombat)gameplayTools.ShowAfterCombatForSmokeTest();}
        internal void ShowSkillingForSmokeTest() {tabs.SelectedTab=skillingTab;}
        internal void ShowTradeMacrosForSmokeTest() {tabs.SelectedTab=tradeMacros.Parent as TabPage;}
#if TESTS
        internal void ShowTradeDelaysForSmokeTest() {ShowTradeMacrosForSmokeTest();tradeMacros.ShowDelaysForSmokeTest();}
#endif
        internal void ShowVirtualSpeedForSmokeTest() {
            tabs.SelectedTab=homeTab;virtualClicks.Checked=true;virtualLootSpeed.SelectedIndex=2;PerformLayout();Application.DoEvents();
            if(!virtualLootSpeed.Visible||!virtualLootSpeed.Parent.ClientRectangle.Contains(virtualLootSpeed.Bounds)||virtualLootSpeed.SelectedIndex!=2)throw new Exception("Virtual speed selector is clipped or unavailable.");
        }
        internal void ShowSettingsForSmokeTest() {tabs.SelectedTab=settingsTab;}
        internal void ShowProfilerForSmokeTest() {tabs.SelectedTab=performanceTab;profilerPanel.SetSnapshotForSmoke(RuntimeProfilerPanel.Fixture());}
        internal void ShowCompactHomeForSmokeTest(bool protective) {
            tabs.SelectedTab=homeTab;UpdateButtons();
            if(protective){home.SetObservation(new DebugMapFrame {Health=30,MaxHealth=100,Mana=80,RouteIndex=10,TerrainTiles=3721,Action="wait",WaitReason="Protective hold: critical HP; automatic healing remains active"});home.RefreshState("Fixture | Client: offline preview",29,lootPanel.SetupSummary,"Running",false,true,true);}
            PerformLayout();home.CheckLayout();
        }
        internal void ShowRouteCacheForSmokeTest(){
            tabs.SelectedTab=homeTab;home.SetObservation(new DebugMapFrame {Health=786,MaxHealth=786,Mana=1800,RouteIndex=3,TerrainTiles=3721,RouteCacheHits=220,RouteCacheSuffixHits=174,RouteCacheMisses=15,Action="step LEFT",WaitReason="loot approach: 32331:32136:8",SelectedLootReady=false,SelectedLootBlockedReason="Destination window 2 contains gold pouch (type 23721); expected backpack type 26500."});
            home.RefreshState("Fixture | Client: offline preview",5,lootPanel.SetupSummary,"Running",false,true,true);PerformLayout();home.CheckLayout();
        }
        internal void ShowManaPotionForSmokeTest() {ShowSettingsForSmokeTest();huntSettings.ShowManaPotionForSmokeTest();}
        internal void ShowSpellOptionsForSmokeTest() {ShowSettingsForSmokeTest();huntSettings.ShowSpellOptionsForSmokeTest();}
        string DefaultHuntProfile()
        {
            string mage=Path.Combine(root,"scripts","starter.lua");
            return File.Exists(mage) ? mage : Path.Combine(root,"scripts","minotaur-world.lua");
        }
        string Shortcut(int number) { return instanceHotkeys==null ? "F"+number : instanceHotkeys.Key(number); }
        void UpdateCalibrationShortcut()
        {
            calibrateView.Text=calibrateView.Checked ? Shortcut(6)+" armed: hover right tile" : "Calibrate view ("+Shortcut(6)+")";
            huntSettings.RuneCaptureShortcut=Shortcut(10);
        }
        public static void ShortcutUiTest(string root)
        {
            // Exercise the real startup and Start-button gate on two hidden
            // windows. Fixture clients cannot be opened; no input is sent.
            using(var first=new MainForm(root,false))
            using(var second=new MainForm(root,false))
            {
                try
                {
                    var forms=new[]{first,second};
                    for(int index=0;index<forms.Length;index++)
                    {
                        var form=forms[index];form.timer.Stop();form.overlayEnabled.Checked=false;
                        form.games.Items.Clear();
                        form.OnShown(EventArgs.Empty);
                        if(form.live.Enabled)throw new Exception("Start must require a selected client.");
                        form.games.Items.Add(new GameChoice {Handle=form.Handle,Pid=int.MaxValue-index,Title="Offline fixture "+index});
                        form.games.SelectedIndex=0;form.UpdateButtons();
                        if(!form.live.Enabled)throw new Exception("Each bot must allow Start with its own client and shortcut set.");
                        if(!form.calibrateView.Text.Contains(form.Shortcut(6))||!form.pauseButton.Text.Contains(form.Shortcut(9)))throw new Exception("Shortcut labels must match this window's registrations.");
                    }
                    if(first.instanceHotkeys.Modifiers==second.instanceHotkeys.Modifiers)throw new Exception("Bot windows must use distinct shortcut sets.");
                    Console.WriteLine("PASS: two bot windows enable Start with separate clients and display their assigned shortcuts; no gameplay input");
                }
                finally
                {
                    first.timer.Stop();second.timer.Stop();
                    if(first.instanceHotkeys!=null)first.instanceHotkeys.Dispose();
                    if(second.instanceHotkeys!=null)second.instanceHotkeys.Dispose();
                    first.Close();second.Close();
                }
            }
        }
        void UpdateHuntSettingsText(string text)
        {
            editor.Text=EditorText(text);
            if(HuntSettings.Supports(editor.Text))carriedHuntSettings=HuntSettings.Read(editor.Text);
        }
        void CaptureCarriedHuntSettings()
        {
            if(!HuntSettings.Supports(editor.Text))return;
            huntSettings.Commit();
            carriedHuntSettings=HuntSettings.Read(editor.Text);
        }
        internal static string ApplyCarriedHuntSettings(string incoming,HuntSettings settings)
        {
            if(settings==null || !HuntSettings.Supports(incoming))return incoming;
            return settings.Write(incoming);
        }
        void LoadProfile(string file,bool preserveSettings)
        {
            var data=File.ReadAllText(file,Encoding.UTF8);if(data.Length>65536)throw new ArgumentException("Skript maximal 64 KiB.");
            if(preserveSettings)data=ApplyCarriedHuntSettings(data,carriedHuntSettings);
            editor.Text=EditorText(data);currentFile=file;
        }
        void Open()
        {
            try {CaptureCarriedHuntSettings();} catch(Exception e) {Log(Error(e));return;}
            using (var dialog = new OpenFileDialog { Filter = "Lua script|*.lua", InitialDirectory = Path.Combine(root, "scripts") })
                if (dialog.ShowDialog(this) == DialogResult.OK)
                    try { LoadProfile(dialog.FileName,true);Log("Geoeffnet: "+currentFile+"; Jagd-Einstellungen beibehalten."); }
                    catch (Exception e) { Log(Error(e)); }
        }
        void Save()
        {
            try { CaptureCarriedHuntSettings(); if (routePanel.HasRoute) routePanel.Commit(); } catch (Exception e) { Log(Error(e)); return; }
            using (var dialog = new SaveFileDialog { Filter = "Lua script|*.lua", FileName = currentFile, DefaultExt = "lua" })
                if (dialog.ShowDialog(this) == DialogResult.OK)
                    try { File.WriteAllText(dialog.FileName, editor.Text, new UTF8Encoding(false)); currentFile = dialog.FileName; Log("Gespeichert: " + currentFile); }
                    catch (Exception e) { Log(Error(e)); }
        }
        void RefreshGames()
        {
            var previous = games.SelectedItem as GameChoice;
            games.Items.Clear();
            foreach (var process in Process.GetProcessesByName("TibiaScape"))
                using (process)
                    try
                    {
                        string title = String.IsNullOrWhiteSpace(process.MainWindowTitle) ? "TibiaScape" : process.MainWindowTitle;
                        string characterName=null;
                        try { using (var data = new ClientData(process.Id)) title = characterName = data.Player().Name; } catch { }
                        games.Items.Add(new GameChoice { Handle = process.MainWindowHandle, Pid = process.Id, Title = title,CharacterName=characterName });
                    }
                    catch (InvalidOperationException) { }
            if (games.Items.Count == 1) games.SelectedIndex = 0;
            if (previous != null) for (int i = 0; i < games.Items.Count; i++) if (((GameChoice)games.Items[i]).Pid == previous.Pid) games.SelectedIndex = i;
        }
        void SetupCave()
        {
            if ((worker != null && worker.IsAlive) || caveSetup != null) return;
            try
            {
                var setup = new CaveSetup(root, games.SelectedItem as GameChoice);
                caveSetup = setup;
                setup.FormClosed += delegate
                {
                    caveSetup = null;
                    try { if (setup.LoadHunt) { CaptureCarriedHuntSettings();LoadProfile(Path.Combine(root,"scripts","hunting.lua"),true);Log("Hunting-Skript geladen; Jagd-Einstellungen beibehalten. Zuerst TESTLAUF pruefen."); } }
                    catch (Exception e) { Log(Error(e)); }
                    UpdateButtons();
                };
                setup.Show(this); UpdateButtons();
            }
            catch (Exception e) { caveSetup = null; Log(Error(e)); }
        }
        volatile FlightRecorder flightRecorder;
        string flightLibraryHash;
        bool reportSaving;
        int automaticHoldReport;
        void SaveAutomaticReport(FlightRecorder recorder,string hash,string reason) {
            if(!persistSettings||recorder==null)return;
            recorder.Event("Automatic diagnostic: "+reason);
            System.Threading.Tasks.Task.Factory.StartNew(delegate {
                try {var report=recorder.Snapshot(hash);Log("Automatic diagnostic saved ("+reason+"): "+FlightRecorder.Save(root,report));}
                catch(Exception e){Log("Automatic diagnostic could not be saved: "+e.Message);}
            });
        }
        void SaveProblemReport() {
            if(reportSaving)return;
            var recorder=flightRecorder;
            if(recorder==null){Log("Problembericht: Zuerst LIVE starten.");overlay.Notify("Zuerst LIVE starten",true);return;}
            var report=recorder.Snapshot(flightLibraryHash);
            reportSaving=true;overlay.Notify("Bericht wird gespeichert",false);
            System.Threading.Tasks.Task.Factory.StartNew(delegate {
                string message;bool error=false;
                try {message="Problembericht gespeichert: "+FlightRecorder.Save(root,report);}
                catch(Exception e){message="Problembericht: "+e.Message;error=true;}
                Log(message);
                if(!IsDisposed && IsHandleCreated)try {BeginInvoke((Action)delegate {reportSaving=false;runStatus=message;overlay.Notify(error ? "Bericht fehlgeschlagen: Protokoll" : "Bericht gespeichert",error);});}catch(InvalidOperationException){}
            });
        }
        void Log(string text)
        {
            if(routeInsights!=null)routeInsights.Log(text);
            var recorder=flightRecorder;if(recorder!=null)recorder.Event(text);
            if(gameplayTools!=null && text!=null && (text.StartsWith("Sorter ",StringComparison.Ordinal) || text.StartsWith("Sorter:",StringComparison.Ordinal)))gameplayTools.ReportSorterStatus(text);
            if(gameplayTools!=null && text!=null && text.StartsWith("After-combat looter",StringComparison.Ordinal))gameplayTools.ReportLooterStatus(text);
            text=UiEnglish.Text(text);
            string line=DateTime.Now.ToString("HH:mm:ss")+" ["+clientIdentity+"] "+text;
            var writer=runtimeLog;if(writer!=null)writer.Append(line+Environment.NewLine);
            if (messages.Count < 500) messages.Enqueue(line);
        }
        void QueueRuntimeProfile(ProfilerSnapshot snapshot,string captureStatus,bool notify){
            if(!persistSettings||!RuntimeProfileStore.HasData(snapshot)){if(notify)Log("Noch keine Laufzeitmessung zum Speichern vorhanden.");return;}
            lock(profileSaveGate){
                pendingProfileSave=new RuntimeProfileReport {Session=profileSession,Status=captureStatus,Snapshot=snapshot,CapturedUtc=(snapshot==lastRuntimeProfile&&lastProfileCapturedUtc!=DateTime.MinValue?lastProfileCapturedUtc:DateTime.UtcNow).ToString("o")};pendingProfileNotify|=notify;
                if(profileWriteRunning)return;profileWriteRunning=true;
            }
            System.Threading.Tasks.Task.Factory.StartNew(delegate {
                while(true){
                    RuntimeProfileReport report;bool announce;
                    lock(profileSaveGate){report=pendingProfileSave;announce=pendingProfileNotify;pendingProfileSave=null;pendingProfileNotify=false;if(report==null){profileWriteRunning=false;Monitor.PulseAll(profileSaveGate);return;}}
                    try {string path=RuntimeProfileStore.Save(root,report);profileSaveErrorLogged=false;if(announce)Log("Laufzeitmessung gespeichert: "+path);}
                    catch(Exception e){if(!profileSaveErrorLogged||announce)Log("Laufzeitmessung konnte nicht gespeichert werden: "+e.Message);profileSaveErrorLogged=true;}
                }
            });
        }
        bool WaitForProfileWrites(int timeoutMs){
            lock(profileSaveGate){var deadline=DateTime.UtcNow.AddMilliseconds(timeoutMs);while(profileWriteRunning){int remaining=(int)(deadline-DateTime.UtcNow).TotalMilliseconds;if(remaining<=0)return false;Monitor.Wait(profileSaveGate,remaining);}return true;}
        }
        void CaptureRuntimeProfile(string captureStatus,bool final,bool sample=true){
            if(sample){var snapshot=runtimeProfiler.Snapshot();if(RuntimeProfileStore.HasData(snapshot)){lastRuntimeProfile=snapshot;lastProfileCapturedUtc=DateTime.UtcNow;}}
            if(lastRuntimeProfile==null)return;
            QueueRuntimeProfile(lastRuntimeProfile,captureStatus,false);
            if(final)profilerPanel.ShowCapturedSnapshot(lastRuntimeProfile,captureStatus);
        }
        void PollRuntimeProfile(){
            if(!profileRunTracked)return;
            bool running=worker!=null&&worker.IsAlive;
            if(!running){profileRunTracked=false;CaptureRuntimeProfile("Lauf beendet / letzter Messstand",true,!profilePauseCaptured);return;}
            if(pauseSession!=null&&pauseSession.Requested){
                if(!profilePauseCaptured){profilePauseCaptured=true;CaptureRuntimeProfile("Pause / letzter aktiver Messstand",true);}
                return;
            }
            if(profilePauseCaptured){profilePauseCaptured=false;nextProfileCapture=DateTime.MinValue;profilerPanel.ResumeLiveView();}
            if(!runtimeProfiler.Enabled||DateTime.UtcNow<nextProfileCapture)return;
            nextProfileCapture=DateTime.UtcNow.AddSeconds(2);CaptureRuntimeProfile("running",false);
        }
        void Drain()
        {
            if(insightsPanel!=null&&insightsPanel.Visible&&DateTime.UtcNow>=nextInsightsRefresh){nextInsightsRefresh=DateTime.UtcNow.AddSeconds(1);insightsPanel.RefreshReport(latestPacing);}
            var map=Interlocked.Exchange(ref pendingDebugMap,null);
            if(map!=null) { if(map.FullDetail)debugMap.Apply(map);home.SetObservation(map); if(overlay!=null) { markerOrigin=map.Player; displayedMarkers=FilterMarkers(map.Markers); overlay.SetMarkers(displayedMarkers,markerOrigin); }
                if(runtimeProfiler.Enabled&&(map.Action??"").StartsWith("step",StringComparison.Ordinal)&&!String.IsNullOrEmpty(map.MovementIntent)&&lastMovementIntent!=map.MovementIntent){
                    lastMovementIntent=map.MovementIntent;Log("Movement intent: "+map.MovementIntent+"; from="+(map.Player==null?"unknown":map.Player.Key)+"; waypoint="+map.RouteIndex+"; path reuse/new="+map.RouteCacheHits+"/"+map.RouteCacheMisses);
                }
                if(persistSettings&&(map.WaitReason??"").StartsWith("Protective hold",StringComparison.Ordinal)&&Interlocked.Exchange(ref automaticHoldReport,1)==0){
                    try {System.Media.SystemSounds.Exclamation.Play();}catch{}SaveAutomaticReport(flightRecorder,flightLibraryHash,"critical HP protective hold");
                }
            }
            debugMap.SetSessionState(worker==null || !worker.IsAlive ? "Stopped / last snapshot" : pauseSession!=null && pauseSession.Requested ? "Paused / last snapshot" : "Running");
            string line;while(messages.TryDequeue(out line))pendingLogDisplay.AppendLine(line);
            if(pendingLogDisplay.Length>30000)pendingLogDisplay.Remove(0,pendingLogDisplay.Length-25000);
            FlushLogDisplay();
        }
        static string MarkerToken(MapPoint marker)
        {
            if(marker==null)return "";
            return (marker.Category??"")+":"+(marker.Instance??"")+":"+marker.Key;
        }
        MapPoint[] FilterMarkers(MapPoint[] source)
        {
            if(source==null||source.Length==0)return new MapPoint[0];
            var result=new List<MapPoint>();
            foreach(var marker in source) if(marker!=null&&!dismissedMarkers.Contains(MarkerToken(marker))) result.Add(marker);
            return result.ToArray();
        }
        void DismissMarker(string token)
        {
            if(displayedMarkers==null||displayedMarkers.Length==0)return;
            MapPoint chosen=null;
            foreach(var marker in displayedMarkers)if(MarkerToken(marker)==token){chosen=marker;break;}
            if(chosen==null)return;
            dismissedMarkers.Add(MarkerToken(chosen));
            displayedMarkers=FilterMarkers(displayedMarkers);
            if(overlay!=null) { overlay.SetMarkers(displayedMarkers,markerOrigin); overlay.Notify("Meldung entfernt",false); }
            Log("Overlay: Meldung entfernt: "+(String.IsNullOrEmpty(chosen.Name) ? "unbekannt" : chosen.Name));
        }
        void UpdateButtons()
        {
            if(editor.Text!=calibrationSource){calibrationSource=editor.Text;ReadCalibration(calibrationSource);}
            bool running = worker != null && worker.IsAlive;
            if(tradeMacros!=null)tradeMacros.UpdateHuntState(running);
            if(insightsPanel!=null)insightsPanel.SetBusy(running);
            live.Visible=pauseButton.Visible=true;
            lootPanel.Enabled=!running;
            pauseButton.Enabled=running && pauseSession!=null;
            pauseButton.Text=(pauseSession!=null && pauseSession.Requested ? "Resume" : "Pause")+(hotkey ? " / "+instanceHotkeys.Key(9) : "");
            routePanel.Enabled = !running&&!routeRecordingOpen; huntSettings.Enabled = !running; editor.ReadOnly = running;
            preview.Enabled = !running && caveSetup == null && !routePlannerOpen && !routeRecordingOpen && !lootImportOpen;
            bool taskReady = !running && hotkey && games.SelectedItem is GameChoice && ((GameChoice)games.SelectedItem).Handle!=IntPtr.Zero && caveSetup == null && !routePlannerOpen && !routeRecordingOpen && !lootImportOpen;
            if(skillingPanel!=null)skillingPanel.SetAvailable(taskReady);
            if(gameplayTools!=null)gameplayTools.SetAvailable(taskReady);
            advancedLive.Enabled=taskReady;
            live.Enabled=taskReady&&(tabs.SelectedTab==skillingTab||routePanel.HasRoute&&routePanel.PointCount>0&&CalibrationIssue()==null);
            live.Text=tabs.SelectedTab==skillingTab ? "Start skilling" : "Start hunt";
            refresh.Enabled = !running && caveSetup == null; games.Enabled = !running && caveSetup == null;
            caveButton.Enabled = !running && caveSetup == null;
            restartButton.Enabled = caveSetup==null && !routePlannerOpen && !routeRecordingOpen && !lootImportOpen;
            dataButton.Enabled = !running && caveSetup == null; nativeData.Enabled = !running; virtualClicks.Enabled = !running;virtualLootSpeed.Enabled=!running&&virtualClicks.Checked;
            calibrateView.Enabled=!running&&caveSetup==null;
            backgroundInput.Enabled=!running&&!routeRecordingOpen;
            if(backgroundInput.Checked){virtualClicks.Enabled=false;nativeData.Enabled=false;}
            if(home!=null){var selected=games.SelectedItem as GameChoice;string file=String.IsNullOrEmpty(currentFile)?"Unsaved profile":Path.GetFileName(currentFile);profileLabel.Text=file;
                string source=editor.Text;
                if(source!=homeSettingsSource){homeSettingsSource=source;homeHuntProfile=HuntSettings.Supports(source);homeProtectionWarning=false;
                    try {var settings=homeHuntProfile?HuntSettings.Read(source):null;
                        homeProtection=settings==null?"Open a Hunt profile for protection settings.":"Healing: "+(settings.HealingEnabled?settings.HealingMode+" below "+settings.HealingPercent+"%":"OFF")+"  |  Attack range: "+settings.AttackRange+"  |  Skin: "+(settings.SkinEnabled?"on":"off");
                        homeProtectionWarning=settings!=null&&!settings.HealingEnabled;
                    }catch(Exception){homeProtection="Profile settings need attention. Open Hunt setup.";homeProtectionWarning=true;}
                }
                home.SetProtection(homeProtection,homeProtectionWarning);
                home.RefreshState(file+"\nClient: "+(selected==null?"Select a client above":selected.Title),routePanel.PointCount,lootPanel.SetupSummary,
                    UiEnglish.Text(String.IsNullOrEmpty(runStatus)?"Ready — configure your profile, then start.":runStatus),taskReady,running,pauseButton.Enabled,homeHuntProfile&&CalibrationIssue()==null,pauseSession!=null&&pauseSession.Requested);}
            status.AutoEllipsis=true;
            if (!running) status.Text = UiEnglish.Text(String.IsNullOrEmpty(runStatus) ? "Ready. " + (hotkey ? instanceHotkeys.Key(8)+" stops. Preview sends no game inputs." : "No shortcut set available; LIVE disabled.") : runStatus);
            else status.Text = UiEnglish.Text(runStatus);
            if(home!=null)home.SetReadiness(StartReadiness());
        }
        void Stop() { if(tradeMacros!=null&&(tradeMacros.Active||tradeMacros.Busy))tradeMacros.StopHelper(); if(routeRecorderWindow!=null&&!routeRecorderWindow.IsDisposed)routeRecorderWindow.StopCapture(); if (cancel != null) cancel.Cancel(); if (caveSetup != null) caveSetup.CancelCapture(); }
        void OverlayPause(bool resume)
        {
            if (worker==null || !worker.IsAlive || pauseSession==null) return;
            if (resume) pauseSession.RequestResume(); else pauseSession.RequestPause();
            UpdateButtons(); UpdateOverlay();
        }
        void ToggleDefensive(){
            try{var settings=HuntSettings.Read(editor.Text);settings.DefensivePositioning=worker!=null&&worker.IsAlive?!sessionDefensivePositioning:!settings.DefensivePositioning;
                editor.Text=EditorText(settings.Write(editor.Text));sessionDefensivePositioning=settings.DefensivePositioning;
                Log("Defensive positioning "+(settings.DefensivePositioning?"ON":"OFF")+"; applies to the next planning decision.");UpdateOverlay();
            }catch(Exception e){Log(Error(e));}
        }
        void ToggleSkin()
        {
            try {
                var settings=HuntSettings.Read(editor.Text);
                settings.SkinEnabled=(worker!=null && worker.IsAlive) ? !sessionSkinEnabled : !settings.SkinEnabled;
                editor.Text=EditorText(settings.Write(editor.Text)); sessionSkinEnabled=settings.SkinEnabled;
                Log("Skinnen "+(settings.SkinEnabled ? "AN" : "AUS")+"; eine bereits begonnene Eingabe kann noch abgeschlossen werden.");
                UpdateOverlay();
            } catch (Exception e) { Log(Error(e)); }
        }
        void ChangeKiteDistance(int delta)
        {
            try {
                var settings=HuntSettings.Read(editor.Text);
                int current=worker!=null && worker.IsAlive ? sessionKiteDistance : settings.KiteDistance;
                settings.KiteDistance=Math.Max(2,Math.Min(6,current+delta));
                editor.Text=EditorText(settings.Write(editor.Text)); sessionKiteDistance=settings.KiteDistance;
                Log("Kiting-Zielabstand: "+settings.KiteDistance+" Felder (maximal Waffenreichweite)."); UpdateOverlay();
            } catch (Exception e) { Log(Error(e)); }
        }
        void OverlayRouteModeChanged(bool enabled)
        {
            if(enabled) {
                overlayRouteBaseline=routePanel.PointCount;overlayRouteCaptures.Clear();
                Log("Wegpunkt-Aufnahme im Overlay gestartet. Neue Punkte werden am Routenende angehaengt.");
            } else {
                Log("Wegpunkt-Aufnahme beendet. "+overlayRouteCaptures.Count+" neue Punkte bleiben im Entwurf gespeichert.");
                overlayRouteCaptures.Clear();
            }
            UpdateOverlay();
        }
        void OverlayRouteAdd(Func<string> capture,string success)
        {
            try {
                if(routeRecordingOpen||worker!=null&&worker.IsAlive)throw new InvalidOperationException("Wegpunkte koennen nur bei gestoppter Jagd aufgenommen werden.");
                overlayRouteCaptures.Push(capture());overlay.Notify(success+" · "+routePanel.PointCount+" gesamt",false);UpdateOverlay();
            } catch(Exception e) {string message=Error(e);Log(message);overlay.Notify(message,true);UpdateOverlay();}
        }
        void OverlayRouteUndo()
        {
            try {
                if(routeRecordingOpen)throw new InvalidOperationException("Finish automatic route recording first.");
                if(overlayRouteCaptures.Count==0)throw new InvalidOperationException("In dieser Aufnahme wurde noch kein Punkt hinzugefuegt.");
                routePanel.UndoRecorded(overlayRouteBaseline,overlayRouteCaptures.Peek());overlayRouteCaptures.Pop();
                overlay.Notify("Letzte Aufnahme entfernt · "+routePanel.PointCount+" gesamt",false);UpdateOverlay();
            } catch(Exception e) {string message=Error(e);Log(message);overlay.Notify(message,true);UpdateOverlay();}
        }
        void OverlayRouteAction(Action action,string success)
        {
            try {
                if(routeRecordingOpen||worker!=null&&worker.IsAlive)throw new InvalidOperationException("Wegpunkte koennen nur bei gestoppter Jagd aufgenommen werden.");
                action();overlay.Notify(success+" · "+routePanel.PointCount+" gesamt",false);UpdateOverlay();
            } catch(Exception e) {
                string message=Error(e);Log(message);overlay.Notify(message,true);UpdateOverlay();
            }
        }
        void UpdateOverlay()
        {
            if (overlay==null || overlay.IsDisposed) return;
            var game=games.SelectedItem as GameChoice;
            if (!persistSettings || !Visible || !overlayEnabled.Checked || game==null || Native.GetForegroundWindow()!=game.Handle || !Native.Matches(game.Handle,game.Pid)) { overlay.Hide(); return; }
            try {
                bool running=worker!=null && worker.IsAlive;
                if(!running) { displayedMarkers=new MapPoint[0]; markerOrigin=null; overlay.SetMarkers(displayedMarkers,null); }
                bool paused=running && pauseSession!=null && pauseSession.Paused;
                bool waiting=running && pauseSession!=null && pauseSession.Requested && !paused;
                overlay.SetState(game.Title+" · "+(!running ? "Ready" : paused ? "Paused" : waiting ? "Waiting" : sessionSkilling ? sessionToolName : "Running"),live.Enabled,pauseButton.Enabled,running,paused,waiting);
                bool supports=!(running && sessionSkilling) && HuntSettings.Supports(editor.Text);
                HuntSettings settings=supports ? HuntSettings.Read(editor.Text) : null;
                bool skin=running ? sessionSkinEnabled : settings!=null&&settings.SkinEnabled;
                overlay.SetDefensive(running?sessionDefensivePositioning:settings!=null&&settings.DefensivePositioning,supports);overlay.SetSkin(skin,supports);overlay.SetDistance(running ? sessionKiteDistance : settings!=null ? settings.KiteDistance : 3);
                overlay.SetRoute(!running&&!routeRecordingOpen&&routePanel.HasRoute,routePanel.OverlaySummary(overlayRouteCaptures.Count),routePanel.OverlayDirection,routePanel.OverlayFloor);
                overlay.Track(Native.Bounds(game.Handle));
                if (!overlay.Visible) overlay.Show();
            } catch (InvalidOperationException) { overlay.Hide(); }
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) { timer.Stop(); timer.Dispose(); if (overlay!=null) overlay.Dispose(); if(runtimeLog!=null){runtimeLog.Dispose();runtimeLog=null;} }
            base.Dispose(disposing);
        }
        void TogglePause()
        {
            if (worker==null || !worker.IsAlive || pauseSession==null) return;
            pauseSession.Toggle();
            if (pauseSession.Resuming) runStatus="Fortsetzen: Zum gewaehlten Spielfenster wechseln. F8 stoppt.";
            else if (!pauseSession.Paused) runStatus="Pause angefordert; laufende Eingabe wird abgeschlossen.";
            UpdateButtons();
        }
        void PauseFromButton()
        {
            if (worker==null || !worker.IsAlive || pauseSession==null) return;
            // Clicking the app can auto-pause before this click is dispatched.
            // Honor the button the user saw rather than toggling the new state back.
            if (pauseButton.Text.StartsWith("Fortsetzen")) pauseSession.RequestResume();
            else pauseSession.RequestPause();
            if (pauseSession.Resuming) runStatus="Fortsetzen: Zum gewaehlten Spielfenster wechseln. F8 stoppt.";
            UpdateButtons();
        }
        void NewRoute()
        {
            if ((worker != null && worker.IsAlive)) return;
            int end = editor.Text.IndexOf("-- ROUTE END", StringComparison.Ordinal);
            var start = System.Text.RegularExpressions.Regex.Match(editor.Text, @"\broute\s*=\s*\{");
            if (!start.Success || end < start.Index + start.Length) { Log("Keine markierte route-Tabelle gefunden."); return; }
            int begin = start.Index + start.Length;
            try{routeBeforeClear=RouteDocument.Read(editor.Text).Points;routeClearFile=currentFile;}catch(Exception){routeBeforeClear=null;}
            editor.Text = editor.Text.Remove(begin, end - begin).Insert(begin, "\r\n        ");
            Log("Route cleared. Use More > Undo last route clear to restore its points.");
        }
        PlayerSnapshot ReadSelectedPlayer()
        {
            var game = games.SelectedItem as GameChoice;
            if (game == null) throw new InvalidOperationException("Zuerst oben den richtigen Client auswaehlen.");
            var foreground = Native.GetForegroundWindow();
            foreach (GameChoice other in games.Items)
                if (other.Pid != game.Pid && Native.Matches(foreground, other.Pid))
                    throw new InvalidOperationException("Aufnahme abgebrochen: Du spielst gerade in " + other.Title + ", oben ist aber " + game.Title + " ausgewaehlt. Oben den bewegten Charakter waehlen.");
            var p = CapturePlayer(game); routePanel.ShowCapture(p); return p;
        }
        void OpenRouteRecorder(){
            if(routeRecordingOpen||worker!=null&&worker.IsAlive)return;
            try{
                huntSettings.Commit();routePanel.Commit();var game=games.SelectedItem as GameChoice;if(game==null)throw new InvalidOperationException("Select a game client first.");
                int pid=game.Pid;routeRecordingOpen=true;UpdateButtons();
                var form=new RouteRecordingForm(delegate{var selected=games.SelectedItem as GameChoice;if(selected==null||selected.Pid!=pid)throw new InvalidOperationException("Recording stopped: selected client changed.");return ReadSelectedPlayer();},delegate{return editor.Text;},delegate(string next){editor.Text=EditorText(next);},Log,Shortcut(8),routePanel.RopeItemId);
                routeRecorderWindow=form;form.FormClosed+=delegate{routeRecorderWindow=null;routeRecordingOpen=false;UpdateButtons();};form.Show(this);
            }catch(Exception e){routeRecordingOpen=false;UpdateButtons();Log(Error(e));}
        }
        void OpenRoutePlanner()
        {
            if(routeRecordingOpen||worker!=null && worker.IsAlive) {Log("Routenplaner: Jagd zuerst stoppen; der Planer veraendert keine laufende Route.");return;}
            huntSettings.Commit();routePanel.Commit();
            routePlannerOpen=true;UpdateButtons();
            try { using(var planner=new RoutePlannerForm(root,delegate{return editor.Text;},delegate(string text){editor.Text=EditorText(text);},ReadSelectedPlayer,delegate{var game=games.SelectedItem as GameChoice;return game==null ? 0 : game.Pid;},Log))planner.ShowDialog(this); }
            finally {routePlannerOpen=false;UpdateButtons();}
        }
        PlayerSnapshot CapturePlayer(GameChoice game)
        {
            if (captureData == null || captureData.Info.Pid != game.Pid)
            { if (captureData != null) captureData.Dispose(); captureData = null; captureData = new ClientData(game.Pid); }
            return captureData.Player();
        }
        void RefreshCaptureDisplay()
        {
            capturePollAt = DateTime.UtcNow.AddSeconds(1);
            try { var game = games.SelectedItem as GameChoice; if (game == null) { routePanel.CaptureUnavailable(); return; } routePanel.ShowCapture(CapturePlayer(game)); }
            catch { capturePollAt = DateTime.UtcNow.AddSeconds(5); routePanel.CaptureUnavailable(); }
        }
        void RecordStair()
        {
            if(routeRecordingOpen)return;
            if (worker != null && worker.IsAlive) return;
            try {
                if(overlay!=null&&overlay.RouteMode){overlayRouteCaptures.Push(routePanel.AppendStair());overlay.Notify("Treppe gespeichert · "+routePanel.PointCount+" gesamt",false);}
                else routePanel.AddStair();
            } catch (Exception e) { Log(Error(e));if(overlay!=null&&overlay.RouteMode)overlay.Notify(Error(e),true); }
        }
        void RecordWorld(bool calibrate)
        {
            if(routeRecordingOpen)return;
            if (worker != null && worker.IsAlive) return;
            if(calibrate&&!calibrateView.Checked){Log("F6 calibration is locked. Enable Calibrate view on Home first; existing calibration kept.");return;}

            try
            {
                var game = games.SelectedItem as GameChoice;
                if (game == null || game.Handle == IntPtr.Zero || Native.GetForegroundWindow() != game.Handle) throw new InvalidOperationException("Ausgewaehltes Spielfenster muss im Vordergrund sein.");
                if (!calibrate) {
                    if(overlay!=null&&overlay.RouteMode){overlayRouteCaptures.Push(routePanel.AppendWaypoint());overlay.Notify("Wegpunkt gespeichert · "+routePanel.PointCount+" gesamt",false);}
                    else routePanel.AddWaypoint();
                    return;
                }
                using (var connection = new ClientData(game.Pid))
                {
                    var player = connection.Player();
                    var bounds = Native.Bounds(game.Handle); var cursor = Cursor.Position;
                    if (!bounds.Contains(cursor) || !Native.Owns(game.Handle,cursor)) throw new InvalidOperationException("Maus muss ueber dem gewaehlten Spiel liegen.");
                    var point = new Point(cursor.X - bounds.X, cursor.Y - bounds.Y);
                    if(player.Walking)throw new InvalidOperationException("Zur Sichtkalibrierung bitte stehen bleiben.");
                    var ground=((IGroundUiData)connection).GroundUi();
                    var center=ClientUiTargets.PlayerCentre(ground,bounds.Size);
                    int step = point.X - center.X;
                    var after=connection.Player();
                    if (after.Walking || player.X!=after.X || player.Y!=after.Y || player.Z!=after.Z || step < 8 || step > 200 || Math.Abs(point.Y - center.Y) > 5)
                        throw new InvalidOperationException("F6 ungueltig: im Stand genau die Mitte des rechten Nachbar-Tiles anklicken.");
                    var lines = editor.Text.Split(new[] { "\r\n" }, StringSplitOptions.None); bool replaced = false;
                    for (int i = 0; i < lines.Length; i++) if (lines[i].Contains("-- VIEW"))
                    { lines[i] = "    view = {cx=" + center.X + ", cy=" + center.Y + ", step=" + step + ", width=" + bounds.Width + ", height=" + bounds.Height + "}, -- VIEW"; replaced = true; break; }
                    if (!replaced) throw new InvalidOperationException("Profil braucht eine view-Zeile mit -- VIEW.");
                    editor.Text = String.Join("\r\n", lines);calibrateView.Checked=false; Log("Skin-Projektion kalibriert: " + step + " Pixel/Tile. Calibration locked again; save the profile.");
                }
            }
            catch (Exception e) { Log(Error(e)); }
        }
        void RecordRune()
        {
            if (worker!=null && worker.IsAlive) return;
            try {
                var game=games.SelectedItem as GameChoice;
                if (game==null || game.Handle==IntPtr.Zero || Native.GetForegroundWindow()!=game.Handle) throw new InvalidOperationException(Shortcut(10)+" requires the selected game client in the foreground.");
                var bounds=Native.Bounds(game.Handle); var cursor=Cursor.Position;
                if (!bounds.Contains(cursor) || !Native.Owns(game.Handle,cursor)) throw new InvalidOperationException("Maus muss ueber dem gewaehlten Spiel liegen.");
                HuntSettings.Read(editor.Text);
                var p=ReadSelectedPlayer(); if (p.Walking) throw new InvalidOperationException("Zur Runenaufnahme bitte stehen bleiben.");
                var point=new Point(cursor.X-bounds.X,cursor.Y-bounds.Y);
                using(var connection=new ClientData(game.Pid)) {
                    var before=connection.Player();if(before.Walking || before.X!=p.X || before.Y!=p.Y || before.Z!=p.Z)throw new InvalidOperationException("Charakter hat sich waehrend der Aufnahme bewegt.");
                    var rune=RuneHealingSettings.Capture(connection.ContainerUi(),((IGroundUiData)connection).GroundUi(),point);
                    var after=connection.Player();if(after.Walking || before.X!=after.X || before.Y!=after.Y || before.Z!=after.Z)throw new InvalidOperationException("Charakter hat sich waehrend der Aufnahme bewegt.");
                    var settings=HuntSettings.Read(editor.Text);settings.Rune=rune;
                    if(settings.HealingMode!="hybrid")settings.HealingMode="rune";
                    editor.Text=EditorText(settings.Write(editor.Text));
                    Log("Runenheilung aufgenommen: Item "+rune.RuneItemId+" in "+rune.RuneContainerName+", Platz "+(rune.RuneSlot+1)+". Rucksack und Charaktermitte werden vor jedem Klick neu erkannt; Profil speichern.");
                }
            }
            catch (Exception e) { Log(Error(e)); }
        }
        void StartLootTest(LootOptions options)
        {
            if((worker!=null && worker.IsAlive) || caveSetup!=null || routePlannerOpen || routeRecordingOpen || lootImportOpen)return;
            var game=games.SelectedItem as GameChoice;
            if(!hotkey || game==null || game.Handle==IntPtr.Zero){Log("Loot test: select a client; a shortcut set must be available.");return;}
            options.Validate();
            var profile=HuntSettings.Supports(editor.Text) ? HuntSettings.Read(editor.Text) : null;
            var rune=profile==null ? null : profile.Rune;
            bool useVirtualClicks=virtualClicks.Checked;
            var selectedLootSpeed=useVirtualClicks?(VirtualLootSpeed)Math.Max(0,virtualLootSpeed.SelectedIndex):VirtualLootSpeed.Normal;
            if(cancel!=null)cancel.Dispose();cancel=new CancellationTokenSource();var token=cancel.Token;pauseSession=null;
            runStatus="Loot-Test: Zur geoeffneten Leiche im Client wechseln. Echte Item-Transfers; F8 stoppt.";Log(runStatus);
            worker=new Thread(delegate() {
                try {
                    using(var connection=new ClientData(game.Pid)) {
                        var waiting=Stopwatch.StartNew();
                        while(Native.GetForegroundWindow()!=game.Handle || !Native.ControlsReleased) {
                            token.ThrowIfCancellationRequested();if(Native.StopHeld)throw new OperationCanceledException();
                            if(waiting.ElapsedMilliseconds>15000)throw new InvalidOperationException("Loot-Test: Kein freier Spielfokus innerhalb von 15 Sekunden.");
                            if(token.WaitHandle.WaitOne(25))token.ThrowIfCancellationRequested();
                        }
                        if(token.WaitHandle.WaitOne(300))token.ThrowIfCancellationRequested();
                        var native=new LiveSink(game.Handle,game.Pid,virtualClicks:useVirtualClicks,virtualLootSpeed:selectedLootSpeed);
                        var input=new RuneGuardSink(native,delegate {return rune;},Log);
                        var guarded=new ContainerLootSink(input,connection.ContainerUi,options);
                        ContainerSnapshot corpse=null,bag=null;var openContainers=connection.Containers();
                        bag=options.ResolveDestination(openContainers,true,Log);
                        foreach(var container in openContainers)if(container.Id==options.CorpseContainerId)corpse=container;
                        var snapshot=connection.ContainerUi();ContainerDragCheck.Window(snapshot,corpse);ContainerDragCheck.Window(snapshot,bag);
                        var start=connection.Player();
                        if(start.Walking)throw new InvalidOperationException("Loot-Test: Zum Testen neben der Leiche stehen bleiben.");
                        var session=new SelectiveLootSession(options,connection,guarded,Log);var clock=Stopwatch.StartNew();session.BeginOpened(corpse,bag,0);
                        Func<bool> valid=delegate {input.Check();var p=connection.Player();return !p.Walking && p.X==start.X && p.Y==start.Y && p.Z==start.Z && p.Health>0 && p.Health>=start.Health;};
                        string result;
                        do {
                            token.ThrowIfCancellationRequested();input.Check();
                            result=session.TickOpened(clock.ElapsedMilliseconds,valid,token);
                            if(result=="pending" || result=="busy")if(token.WaitHandle.WaitOne(100))token.ThrowIfCancellationRequested();
                        }while((result=="pending" || result=="busy") && clock.ElapsedMilliseconds<16000);
                        runStatus=result=="complete" ? "Loot-Test fertig: "+session.VerifiedTransfers+" Transfers bestaetigt; Leiche geschlossen." : "Loot-Test nicht abgeschlossen. Grund steht im Protokoll; Fensterzuordnung und sichtbare Plaetze pruefen.";
                        Log(runStatus);
                    }
                }catch(OperationCanceledException){runStatus="Loot-Test gestoppt.";Log(runStatus);}
                catch(Exception e){runStatus="Loot-Test: "+e.Message;Log(runStatus);}
            });
            worker.IsBackground=true;worker.Name="Corpse loot test";worker.Start();UpdateButtons();
        }
        void ChooseRopeTool() {
            if(worker!=null&&worker.IsAlive||routeRecordingOpen||lootImportOpen)return;
            var selected=games.SelectedItem as GameChoice;if(selected==null)throw new InvalidOperationException("Select the logged-in game client first.");
            int pid=selected.Pid;lootImportOpen=true;UpdateButtons();
            try {
                using(var picker=new BackpackLootForm("rope/tool",delegate(bool names) {
                    using(var connection=new ClientData(pid)) {
                        var result=new BackpackLootSnapshot {Pid=pid,Character=connection.Player().Name,Containers=connection.Containers()};
                        if(names)try{result.Names=connection.ItemNames();}catch(Exception){result.Notice="Item names unavailable. Choose by backpack slot and enter its name.";}
                        return result;
                    }
                },new HashSet<int>(),true)) {
                    if(picker.ShowDialog(this)!=DialogResult.OK)return;
                    var current=games.SelectedItem as GameChoice;if(current==null||current.Pid!=pid)throw new InvalidOperationException("Client changed. Select the rope/tool again.");
                    var tool=picker.Selection[0];routePanel.SetRopeTool(tool.Id,tool.Name);Log("Rope/tool selected: "+tool.Name+". Stand on the rope spot and choose + Rope up.");
                }
            }finally{lootImportOpen=false;UpdateButtons();}
        }
        ContainerSnapshot[] ReadToolContainers() {
            var game=games.SelectedItem as GameChoice;if(game==null)throw new InvalidOperationException("Select a logged-in client first.");
            using(var data=new ClientData(game.Pid))return data.Containers();
        }
        void Start(bool isLive, bool dataOnly = false, int gameplayMode=0)
        {
            if ((worker != null && worker.IsAlive) || caveSetup != null || routePlannerOpen || routeRecordingOpen || lootImportOpen) return;
            if(tradeMacros!=null&&tradeMacros.Busy){Log("Wait for the current trade/coin action to finish before starting the hunt.");return;}
            bool assistant=isLive && gameplayMode>0;
            bool skilling=isLive && !assistant && tabs.SelectedTab==skillingTab;
            try { if (!skilling && !assistant && routePanel.HasRoute) routePanel.Commit(); } catch (Exception e) { Log(Error(e)); return; }
            try
            {
                if(!skilling && !assistant)huntSettings.Commit();
                if (!skilling && !assistant && routePanel.HasRoute && editor.Text.Contains("Hunt.run"))
                {
                    var settings=HuntSettings.Supports(editor.Text) ? HuntSettings.Read(editor.Text) : null;
                    if (settings!=null && settings.HealingEnabled && (settings.HealingMode=="rune" || settings.HealingMode=="hybrid") && settings.Rune==null) throw new InvalidOperationException("Record the healing rune first: hover the rune in the open backpack and press "+Shortcut(10)+".");
                    routePanel.ValidateForStart(settings!=null && (settings.ReturnToStart || settings.Rounds>1));
                }
            }
            catch (Exception e) { Log(Error(e)); return; }

            var game = games.SelectedItem as GameChoice;
            if (isLive && (!hotkey || game == null || game.Handle == IntPtr.Zero)) { Log("Select a game client; a shortcut set must be available."); return; }
            if (dataOnly && game == null) { Log("Bitte einen TibiaScape-Prozess waehlen."); return; }
            bool readClient = dataOnly || skilling || assistant || (isLive && nativeData.Checked);
            bool useBackgroundInput=isLive&&backgroundInput.Checked;
            bool useVirtualClicks = virtualClicks.Checked||useBackgroundInput;
            var selectedLootSpeed=useVirtualClicks?(VirtualLootSpeed)Math.Max(0,virtualLootSpeed.SelectedIndex):VirtualLootSpeed.Normal;
            string source;try {source=skilling ? skillingPanel.Source() : editor.Text;}catch(Exception e){Log(Error(e));return;}
            bool insightsSupported=isLive&&!assistant&&!skilling&&HuntSettings.Supports(source);
            bool collectRouteInsights=insightsSupported&&insightsPanel.AnalyzeRoute;
            var pacing=insightsSupported&&insightsPanel.AutomaticTiming?new ClientResponsePacing(true,useBackgroundInput,selectedLootSpeed):null;
            latestPacing=pacing;
            if(useBackgroundInput&&(!readClient||skilling||assistant||!HuntSettings.Supports(source))){Log("Experimental unfocused input currently supports native-data Hunts only.");return;}
            if(isLive&&!skilling&&!assistant&&HuntSettings.Supports(source)){try{var view=ViewCalibration.Read(source);if(view==null&&ViewCalibration.Required(source))throw new InvalidOperationException("Calibrate view on Home before using loot or skin clicks.");if(view!=null){string issue=view.Issue(Native.Bounds(game.Handle).Size);if(issue!=null)throw new InvalidOperationException(issue);}}catch(Exception error){Log(error.Message);runStatus=error.Message;UpdateButtons();return;}}
            LootSortSettings sortOptions=null;
            if(assistant)try {
                if(gameplayMode==1){sortOptions=gameplayTools.Snapshot();source="bot.log('Loot sorter active.') while true do World.checkpoint();World.sortLoot();bot.wait(200) end";}
                else {if(!HuntSettings.Supports(editor.Text))throw new InvalidOperationException("Open a calibrated hunt profile to use its F6 view and Loot settings.");
                    source=System.Text.RegularExpressions.Regex.Replace(editor.Text,@"(?m)^[ \t]*Hunt\.run\(([A-Za-z_][A-Za-z_0-9]*)\)[ \t]*\r?$","GameplayLoot.run($1,"+gameplayTools.MonsterRadius+","+gameplayTools.QuietMs+")");}
            }catch(Exception e){Log(Error(e));return;}
            LootOptions lootOptions=null;
            HuntSettings profileSettings=null;
            try {
                if(HuntSettings.Supports(source))profileSettings=HuntSettings.Read(source);
                else if(gameplayMode==2)profileSettings=HuntSettings.Read(editor.Text);
                if(isLive && profileSettings!=null) {
                    lootOptions=lootPanel.Snapshot();
                    lootOptions.AddRuntimeNormalMonsterNames(profileSettings.TargetNames,profileSettings.SafeMonsterNames,profileSettings.SkinTargets);
                }
            } catch(Exception e) {Log(Error(e));return;}
            if (profileSettings!=null) { sessionDefensivePositioning=profileSettings.DefensivePositioning;sessionSkinEnabled=profileSettings.SkinEnabled; sessionKiteDistance=profileSettings.KiteDistance; }
            var caveConfig = new CaveConfig();
            // The world hunt has no dependency on old minimap calibration files.
            if (source.Contains("bot.walkTo") || source.Contains("bot.routeSize"))
                try { caveConfig = CaveConfig.Load(root).Copy(); } catch (Exception e) { Log(Error(e)); return; }
            try { Runner.Validate(source); } catch (Exception e) { Log(Error(e)); return; }
            if (cancel != null) cancel.Dispose();
            cancel = new CancellationTokenSource(); var token = cancel.Token;
            if(tradeMacros!=null&&!tradeMacros.TryEnterHunt()){Log("Finish the trade action or point recording before starting the hunt.");return;}
            sessionSkilling=skilling || assistant;sessionToolName=skilling ? "Skilling" : gameplayMode==1 ? "Loot sorter" : gameplayMode==2 ? "After-combat looter" : null;
            pauseSession=isLive && readClient && (skilling || assistant || HuntSettings.Supports(source)) ? new PauseSession(
                delegate { return useBackgroundInput?Native.UnfocusedWindowAvailable(game.Handle,game.Pid):Native.GetForegroundWindow()==game.Handle; },
                delegate { return Native.StopHeld; },
                delegate(string message) { runStatus=message.Replace("F9",Shortcut(9)); Log(runStatus); }, delegate { return useBackgroundInput||Native.ControlsReleased; }) : null;
            var sessionPause=pauseSession;
            runStatus = dataOnly ? "DATEN: Echte Client-Werte lesen; STOPP beendet das Skript." : isLive ? "LIVE: Innerhalb von 15 Sekunden zum gewaehlten Spielfenster wechseln. Chat schliessen." : "TESTLAUF: Aktionen werden nur protokolliert.";
            Log(dataOnly ? "Verbinde mit Client PID " + game.Pid + " ..." : isLive ? "LIVE wartet auf das ausgewaehlte Spielfenster ..." : "TESTLAUF gestartet.");
            dismissedMarkers.Clear(); displayedMarkers=new MapPoint[0]; markerOrigin=null;
            debugMap.Reset(); Interlocked.Exchange(ref pendingDebugMap,null);
            home.SetObservation(null);
            runtimeProfiler.Reset();
            lastRuntimeProfile=null;lastProfileCapturedUtc=DateTime.MinValue;profilePauseCaptured=false;lastMovementIntent=null;profileSession=(isLive?"LIVE":dataOnly?"DATA":"PREVIEW")+" "+Guid.NewGuid().ToString("N");
            nextProfileCapture=DateTime.MinValue;profileRunTracked=true;profilerPanel.ResumeLiveView();
            automaticHoldReport=0;
            if(isLive){flightRecorder=null;flightLibraryHash=null;}
            worker = new Thread(delegate()
            {
                ClientData connection = null;
                try
                {
                    if (readClient)
                    {
                        connection = new ClientData(game.Pid);
                        connection.UiReadCancellation=token;
                        connection.UiReadSafetyCheck=delegate {
                            if(Native.StopHeld)throw new OperationCanceledException();
                            PlayerSafety.RequireAlive(connection.Player());
                        };
                        var player = connection.Player();
                        ClientSelection.Require(game,connection.Info.Pid,player.Name);
                        if(collectRouteInsights)routeInsights.Begin(source,player.Name,useBackgroundInput);
                        Log("Client connected: " + player.Name + " | PID " + game.Pid + " | HWND 0x" + game.Handle.ToInt64().ToString("X") + " | HP " + player.Health + "/" + player.MaxHealth + " | Mana " + player.Mana + "/" + player.MaxMana);
                    }
                    IActionSink sink;
                    if (isLive)
                    {
                        var timeout = Stopwatch.StartNew();
                        while (!useBackgroundInput&&Native.GetForegroundWindow() != game.Handle)
                        {
                            token.ThrowIfCancellationRequested();
                            if (Native.StopHeld) throw new OperationCanceledException();
                            if (timeout.ElapsedMilliseconds > 15000) throw new InvalidOperationException("Kein Spielfokus innerhalb von 15 Sekunden.");
                            token.WaitHandle.WaitOne(25);
                        }
                        if (token.WaitHandle.WaitOne(400)) token.ThrowIfCancellationRequested();
                        var liveSink = new LiveSink(game.Handle, game.Pid,virtualClicks:useVirtualClicks,virtualLootSpeed:selectedLootSpeed,background:useBackgroundInput,backgroundGuard:delegate {
                            if(ChatTypingGuard.Active(((IGroundUiData)connection).GroundUi()))throw new BackgroundInputUnavailableException("Unfocused hunt paused: close the game's chat input, then Resume.");
                        },adaptiveSpeed:pacing==null?null:(Func<VirtualLootSpeed>)delegate{return pacing.LootSpeed;});
                        liveSink.HuntRuneTiming=useVirtualClicks && !skilling && !assistant && HuntSettings.Supports(source);
                        if(useBackgroundInput)Log("Experimental unfocused hunt: keys and clicks target only the selected game window. Keep it open and non-minimized; F8 stops.");
                        else if(useVirtualClicks)Log("Experimental virtual mouse input enabled: clicks, runes, container controls, verified drags and scrolling. Keyboard input and game-focus requirements remain active.");
                        if(useVirtualClicks)Log("Virtual loot/skin speed: "+selectedLootSpeed+". Max removes artificial gesture delays; transfers and skin results still require observation.");
                        sink=sessionPause==null ? (IActionSink)liveSink : new PausableSink(liveSink,sessionPause);
                        if (sessionPause==null) sink.Check();
                        runStatus=sessionPause==null ? "LIVE running. F8 stops; loss of focus ends the session." : "LIVE running. "+Shortcut(9)+" pauses; F8 stops; loss of focus pauses."; Log("LIVE gestartet.");
                        if(useBackgroundInput)runStatus="LIVE running with experimental unfocused input. Keep the game non-minimized. F8 stops; "+Shortcut(9)+" pauses.";
                        if(assistant)Log(sessionToolName+" active; manual gameplay mode.");
                        else if(skilling)Log("Skilling aktiv: Zauberintervall und HP-Heilung.");
                        else if(lootOptions!=null && lootOptions.Enabled)Log("Item-Loot: zugewiesene Leichen-/Zielfenster; automatische Item-Plaetze und bestaetigter Eingang im Ziel.");
                        else if(lootOptions!=null && lootOptions.SpecialLootWhenGoldOnly) {
                            Log("Item-Loot: AUS; Sondermob-Zusatzloot EIN, normale Leichen bleiben Gold-only.");
                            if(lootOptions.RuntimeNormalMonsterNames!=null && lootOptions.RuntimeNormalMonsterNames.Count>0)
                                Log("Sondermob-Basisnamen aus Jagdprofil: "+String.Join(", ",lootOptions.RuntimeNormalMonsterNames.ToArray()));
                        }
                        else Log("Item-Loot: AUS; es wird nur der Gold-Rechtsklick-Pass verwendet. Fuer Taschen-Items Loot-Auswahl aktivieren.");
                    }
                    else sink = dataOnly ? (IActionSink)new DataOnlySink() : new PreviewSink();
                    string sessionLibrary=Runner.LoadHuntLibrary(root);
                    if(isLive){flightLibraryHash=FlightRecorder.Hash(sessionLibrary);var recorder=new FlightRecorder();recorder.CaptureIntervalMs=recorderMode==1?200:500;recorder.Enabled=recorderMode!=2;flightRecorder=recorder;}
                    var runner=new Runner(sink, Log, caveConfig, connection, sessionLibrary, sessionPause,delegate { return sessionSkinEnabled; },delegate { return sessionKiteDistance; },delegate(DebugMapFrame frame) { Interlocked.Exchange(ref pendingDebugMap,frame); },lootOptions,isLive ? new AdaptiveStore(root,Log) : null,isLive ? new GreetingStore(root,Log) : null) { DefensivePositioning=delegate{return sessionDefensivePositioning;},ResponsePacing=pacing,RouteAnalysis=collectRouteInsights?routeInsights:null,Recorder=isLive ? flightRecorder : null,Profiler=runtimeProfiler,DebugDetailsRequested=delegate{return fullMapRequested;},ThrottleVisualDiagnostics=true,SortOptions=sortOptions,ExperimentalLootSpeed=isLive?selectedLootSpeed:VirtualLootSpeed.Normal,PreciseTargeting=isLive&&useVirtualClicks };
                    if(isLive&&connection!=null&&tradeMacros!=null){
                        IWindowActionSink coinSink=useVirtualClicks?sink as IWindowActionSink:new LiveSink(game.Handle,game.Pid,virtualClicks:true,virtualLootSpeed:selectedLootSpeed,background:useBackgroundInput);
                        if(!useVirtualClicks&&sessionPause!=null)coinSink=new PausableSink(coinSink,sessionPause);
                        var coinClock=Stopwatch.StartNew();var coins=new CoinConverter(connection,coinSink,delegate{return coinClock.ElapsedMilliseconds;},Log,delegate{return tradeMacros.GoldEnabled;},delegate{return tradeMacros.PlatinumEnabled;},delegate{return runner.AuxiliaryInventoryAllowed;});
                        runner.AuxiliaryAction=delegate(CancellationToken ct){if(sessionPause!=null&&sessionPause.Requested)return;try{coins.Tick(ct);}catch(PauseInterrupted){}};
                    }
                    runner.Run(source, token);
                    runStatus="Skript beendet."; Log(runStatus);
                }
                catch (OperationCanceledException) { runStatus="Gestoppt."; Log(runStatus); }
                catch (Exception e) { runStatus=Error(e); Log(runStatus);if(isLive)SaveAutomaticReport(flightRecorder,flightLibraryHash,"runtime failure: "+runStatus); }
                finally
                {
                    if(collectRouteInsights)try{routeInsights.EndAndSave();}catch(Exception error){Log("Route report could not be saved: "+error.Message);}
                    try { if (connection != null) connection.Dispose(); }
                    finally { if (isLive) { try { System.Media.SystemSounds.Beep.Play(); } catch { } } }
                }
            });
            worker.IsBackground = true; worker.Name = "Lua Actions"; worker.Start(); UpdateButtons();
        }
        protected override void WndProc(ref Message message)
        {
            if (message.Msg == 0x0312 && message.WParam.ToInt32() == 701) Stop();
            if (message.Msg == 0x0312 && message.WParam.ToInt32() == 702) RecordWorld(false);
            if (message.Msg == 0x0312 && message.WParam.ToInt32() == 703) RecordWorld(true);
            if (message.Msg == 0x0312 && message.WParam.ToInt32() == 704) RecordStair();
            if (message.Msg == 0x0312 && message.WParam.ToInt32() == 705) TogglePause();
            if (message.Msg == 0x0312 && message.WParam.ToInt32() == 706) RecordRune();
            base.WndProc(ref message);
        }
    }
    public static class App
    {
        public static void Run(string root)
        {
            Native.SetProcessDPIAware(); Application.EnableVisualStyles(); Application.Run(new MainForm(root));
        }
#if TESTS
        public static void SmokeTest(string root)
        {
            UiEnglish.Install(root);
            Native.SetProcessDPIAware(); Application.EnableVisualStyles();
            BotHome.Test();HuntSettingsPanel.QuickSettingsTest(root);RouteRecordingTests.Run(root);
            NamedLootPanel.SelectionSmokeTest();
            RoutePlannerTests.SmokeTest(root);
            BackpackLootTests.SmokeTest(root);
            RuntimeProfilerPanel.Smoke(root);
            using (var form = new MainForm(root, false))
            {
                form.Show(); Application.DoEvents();
                using (var bitmap = new Bitmap(form.Width, form.Height))
                { form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size)); bitmap.Save(Path.Combine(root, "ui-smoke.png")); }
                form.ShowCompactHomeForSmokeTest(true);Application.DoEvents();form.ShowCompactHomeForSmokeTest(true);
                using(var bitmap=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size));bitmap.Save(Path.Combine(root,"home-protective-ui-smoke.png"));}
                form.ShowRouteCacheForSmokeTest();Application.DoEvents();form.ShowRouteCacheForSmokeTest();
                using(var bitmap=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size));bitmap.Save(Path.Combine(root,"route-cache-home-ui-smoke.png"));}
                form.ShowSkillingForSmokeTest(); Application.DoEvents();
                using(var bitmap=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size));bitmap.Save(Path.Combine(root,"skilling-ui-smoke.png"));}
                form.ShowProfilerForSmokeTest();Application.DoEvents();
                using(var bitmap=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size));bitmap.Save(Path.Combine(root,"runtime-profiler-main-ui-smoke.png"));}
                form.ShowVirtualSpeedForSmokeTest();Application.DoEvents();
                using(var bitmap=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size));bitmap.Save(Path.Combine(root,"virtual-loot-speed-ui-smoke.png"));}
                form.ShowSettingsForSmokeTest(); Application.DoEvents();
                using (var bitmap = new Bitmap(form.Width, form.Height))
                { form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size)); bitmap.Save(Path.Combine(root, "settings-ui-smoke.png")); }
                form.ShowTradeMacrosForSmokeTest();Application.DoEvents();
                using(var bitmap=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size));bitmap.Save(Path.Combine(root,"trade-macros-ui-smoke.png"));}
                form.ShowTradeDelaysForSmokeTest();Application.DoEvents();
                using(var bitmap=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size));bitmap.Save(Path.Combine(root,"trade-delays-ui-smoke.png"));}
                form.ShowManaPotionForSmokeTest();Application.DoEvents();
                using(var bitmap=new Bitmap(form.Width,form.Height))
                {form.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size));bitmap.Save(Path.Combine(root,"mana-potion-ui-smoke.png"));}
                form.ShowSpellOptionsForSmokeTest();Application.DoEvents();
                using(var bitmap=new Bitmap(form.Width,form.Height))
                {form.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size));bitmap.Save(Path.Combine(root,"spell-target-ui-smoke.png"));}
                form.ShowLootForSmokeTest(); Application.DoEvents();
                using (var bitmap = new Bitmap(form.Width, form.Height))
                { form.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size));bitmap.Save(Path.Combine(root,"loot-ui-smoke.png")); }
                form.ShowLootItemsForSmokeTest();Application.DoEvents();
                using(var bitmap=new Bitmap(form.Width,form.Height)) {form.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size));bitmap.Save(Path.Combine(root,"loot-items-ui-smoke.png"));}
                form.ShowLootCalibrationForSmokeTest();Application.DoEvents();
                using(var bitmap=new Bitmap(form.Width,form.Height)) {form.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size));bitmap.Save(Path.Combine(root,"loot-calibration-ui-smoke.png"));}
                form.ShowLootAlertForSmokeTest();Application.DoEvents();
                using(var bitmap=new Bitmap(form.Width,form.Height)) {form.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size));bitmap.Save(Path.Combine(root,"loot-alert-ui-smoke.png"));}
                form.ShowGameplayToolsForSmokeTest(false);Application.DoEvents();
                using(var bitmap=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size));bitmap.Save(Path.Combine(root,"loot-sorter-ui-smoke.png"));}
                form.ShowGameplayToolsForSmokeTest(true);Application.DoEvents();
                using(var bitmap=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size));bitmap.Save(Path.Combine(root,"after-combat-ui-smoke.png"));}
                form.Size=form.MinimumSize;form.ShowCompactHomeForSmokeTest(false);Application.DoEvents();form.ShowCompactHomeForSmokeTest(false);
                using(var bitmap=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size));bitmap.Save(Path.Combine(root,"home-minimum-ui-smoke.png"));}
                form.ShowRouteCacheForSmokeTest();Application.DoEvents();form.ShowRouteCacheForSmokeTest();
                using(var bitmap=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size));bitmap.Save(Path.Combine(root,"route-cache-home-minimum-ui-smoke.png"));}
                form.ShowProfilerForSmokeTest();Application.DoEvents();
                using(var bitmap=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size));bitmap.Save(Path.Combine(root,"runtime-profiler-minimum-ui-smoke.png"));}
                form.ShowLootForSmokeTest();Application.DoEvents();
                using (var bitmap = new Bitmap(form.Width, form.Height))
                { form.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size));bitmap.Save(Path.Combine(root,"loot-minimum-ui-smoke.png")); }
                form.Close();
            }
            using (var setup = new CaveSetup(root, null))
            {
                setup.Show(); Application.DoEvents();
                using (var bitmap = new Bitmap(setup.Width, setup.Height))
                { setup.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size)); bitmap.Save(Path.Combine(root, "cavebot-ui-smoke.png")); }
                setup.Hide(); Application.DoEvents();
                if (setup.IsDisposed) throw new Exception("Calibration window closed while hidden.");
                setup.Show(); setup.Close();
            }
            Console.WriteLine("UI smoke test OK (keine Spieleingaben).");
        }
#endif
    }
}
