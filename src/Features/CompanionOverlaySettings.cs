using System;
using System.IO;
using System.Web.Script.Serialization;
namespace LuaActions {
    public sealed class CompanionOverlaySettings {
        public bool Enabled=true,HasPosition;
        public int X,Y;
        public static CompanionOverlaySettings Load(string root){
            string path=Path.Combine(root,"companion-overlay.json");
            try{if(File.Exists(path))return new JavaScriptSerializer().Deserialize<CompanionOverlaySettings>(File.ReadAllText(path))??new CompanionOverlaySettings();}catch(ArgumentException){}catch(IOException){}
            return new CompanionOverlaySettings();
        }
        public void Save(string root){
            string path=Path.Combine(root,"companion-overlay.json"),temporary=path+".tmp";
            File.WriteAllText(temporary,new JavaScriptSerializer().Serialize(this));
            if(File.Exists(path))File.Replace(temporary,path,null);else File.Move(temporary,path);
        }
    }
}
