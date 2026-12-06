using System;
using System.Drawing;
using System.Text.RegularExpressions;
namespace LuaActions {
    public sealed class ViewCalibration {
        public readonly int Width,Height;
        ViewCalibration(int width,int height){Width=width;Height=height;}
        public static ViewCalibration Read(string source) {
            var view=Regex.Match(source,@"(?m)^\s*view\s*=\s*\{([^}]*)\}");if(!view.Success)return null;
            return new ViewCalibration(Number(view.Groups[1].Value,"width"),Number(view.Groups[1].Value,"height"));
        }
        static int Number(string source,string name){var match=Regex.Match(source,@"\b"+name+@"\s*=\s*(\d+)");int value;if(!match.Success||!Int32.TryParse(match.Groups[1].Value,out value)||value<100||value>16384)throw new FormatException("The view calibration is incomplete. Calibrate view on Home.");return value;}
        public string Issue(Size size){return size.Width==Width&&size.Height==Height?null:"Calibrate view for this client: saved "+Width+"x"+Height+", current "+size.Width+"x"+size.Height+". Keep the game window at that size.";}
        public static bool Required(string source){return Regex.IsMatch(source,@"\b(?:loot|skin)\s*=\s*\{\s*enabled\s*=\s*true")||Regex.IsMatch(source,@"\bskinEnabled\s*=\s*true");}
    }
}
