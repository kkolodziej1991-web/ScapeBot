using System;
using System.IO;
using System.Windows.Forms;
namespace LuaActions {
    public sealed partial class MainForm {
        ViewCalibration homeCalibration;
        string calibrationSource;
        System.Collections.Generic.List<RoutePoint> routeBeforeClear;
        string routeClearFile;
        void UndoRouteClear(){if(routeBeforeClear==null||routeClearFile!=currentFile||worker!=null&&worker.IsAlive)return;try{editor.Text=EditorText(RouteDocument.Read(editor.Text).Write(routeBeforeClear));routeBeforeClear=null;Log("Route points restored; current hunt settings retained.");}catch(Exception error){Log(error.Message);}}
        bool homeCalibrationRequired;
        string calibrationIssue;
        DateTime nextCalibrationCheck;
        void ReadCalibration(string source){try{homeCalibration=ViewCalibration.Read(source);homeCalibrationRequired=ViewCalibration.Required(source);calibrationIssue=null;}catch(FormatException error){homeCalibration=null;homeCalibrationRequired=true;calibrationIssue=error.Message;}nextCalibrationCheck=DateTime.MinValue;}
        string CalibrationIssue() {
            var game=games.SelectedItem as GameChoice;
            if(homeCalibration==null)return homeCalibrationRequired?(calibrationIssue??"Calibrate view on Home before using loot or skin clicks."):null;
            if(game==null)return null;
            if(DateTime.UtcNow>=nextCalibrationCheck){nextCalibrationCheck=DateTime.UtcNow.AddMilliseconds(500);try{calibrationIssue=homeCalibration.Issue(Native.Bounds(game.Handle).Size);}catch(InvalidOperationException){calibrationIssue="The selected game window is unavailable or minimized.";}}
            return calibrationIssue;
        }
        void UpdateClientIdentity() {
            var game=games.SelectedItem as GameChoice;
            clientIdentity=game==null?"No client selected":game.Title+" | PID "+game.Pid;
            nextCalibrationCheck=DateTime.MinValue;
            Text="TibiaScape Bot — "+clientIdentity+" — "+Path.GetFileName(root)+(hotkey&&instanceHotkeys!=null?" ["+instanceHotkeys.Range+"]":"");
        }
        string StartReadiness() {
            if(backgroundInput.Checked&&worker!=null&&worker.IsAlive)return pauseSession!=null&&pauseSession.Requested?"Paused. Restore the game window and close its chat input, then Resume.":"Experimental unfocused hunt for "+clientIdentity+". Keep that game window non-minimized. F8 stops.";
            if(worker!=null&&worker.IsAlive)return pauseSession!=null&&pauseSession.Requested?"Paused. Return to this client and choose Resume.":"Running for "+clientIdentity+". Keep that game window in the foreground.";
            if(!(games.SelectedItem is GameChoice))return "Choose the character that should use this route in the Client selector above.";
            if(!hotkey)return "Waiting for this window's stop shortcut. See More > Hotkeys.";
            if(!routePanel.HasRoute)return "Open a Hunt profile or create a route first.";
            if(routePanel.PointCount==0)return "Your route is empty. Choose Record / edit route to add or record points.";
            if(routeRecordingOpen)return "Finish reviewing your recorded route, then Apply it.";
            string calibration=CalibrationIssue();if(calibration!=null)return calibration;
            return "Ready for "+clientIdentity+". Start hunt, then switch to that game window.";
        }
    }
}
