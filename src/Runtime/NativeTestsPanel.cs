using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;
using System.Web.Script.Serialization;

namespace LuaActions
{
    // An opt-in addon package, not a replacement input sink for the hunt.
    public static class NativeTestPackage
    {
        public static readonly string[] Files = {"actions.lua", "panel.lua", "native_test.otmod"};
        const string Manifest = "lua-actions-owned-files.json";
        public const string UnavailableReason = "Nicht verfuegbar: Dieser Client beendet den Start mit 'unable to decrypt file', wenn er das unverschluesselte Test-Addon liest. Installation und Aktivierung sind gesperrt.";
        public static bool InstallationAvailable {get{return false;}}
        public static string InstalledPath(string root)
        {
            return Path.Combine(Directory.GetParent(Path.GetFullPath(root)).FullName,"modules","lua_actions_native_test");
        }
        static void CheckDirectory(string path)
        {
            for(var p=new DirectoryInfo(Path.GetFullPath(path));p!=null;p=p.Parent)
                if(p.Exists && (p.Attributes & FileAttributes.ReparsePoint)!=0)
                    throw new IOException("Addon-Pfad enthaelt einen Verweis/Junction; Installation abgebrochen.");
        }
        static string Hash(string path)
        {
            if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException("Addon-Datei ist ein Verweis.");
            using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-","");
        }
        static Dictionary<string,string> VerifyOwned(string path)
        {
            CheckDirectory(path);
            var manifest=Path.Combine(path,Manifest);
            if(!File.Exists(manifest))throw new IOException("Vorhandener Addon-Ordner hat keinen Besitznachweis; keine Dateien geaendert.");
            if(new FileInfo(manifest).Length>4096 || (File.GetAttributes(manifest)&FileAttributes.ReparsePoint)!=0)throw new IOException("Addon-Dateiliste ungueltig.");
            var known=new JavaScriptSerializer().Deserialize<Dictionary<string,string>>(File.ReadAllText(manifest));
            if(known==null || known.Count!=Files.Length || Files.Any(f=>!known.ContainsKey(f)))throw new IOException("Addon-Dateiliste stimmt nicht.");
            foreach(string name in Files)if(!File.Exists(Path.Combine(path,name)) || Hash(Path.Combine(path,name))!=known[name])
                throw new IOException("Addon-Datei wurde ausserhalb des Installers geaendert: "+name+". Sie wird nicht ueberschrieben/entfernt.");
            return known;
        }
        public static void Install(string root)
        {
            // A live startup confirmed a fatal decryption error. No installable
            // client build is validated; do not offer this path as a live test.
            throw new InvalidOperationException(UnavailableReason);
        }
        public static void Remove(string root)
        {
            string target=InstalledPath(root);CheckDirectory(target);
            if(!Directory.Exists(target))return;
            if(File.Exists(Path.Combine(target,"DISABLED.txt")) && !File.Exists(Path.Combine(target,Manifest)) && Files.All(f=>!File.Exists(Path.Combine(target,f))))return;
            VerifyOwned(target);
            if(!File.Exists(Path.Combine(target,"DISABLED.txt")))File.WriteAllText(Path.Combine(target,"DISABLED.txt"),
                "Disabled: the client rejects this plaintext addon at startup. This marker prevents older installers from reinstalling it.",new UTF8Encoding(false));
            // Descriptor first; leave a marker without a manifest so the older
            // installer also rejects this directory as not an owned installation.
            File.Delete(Path.Combine(target,"native_test.otmod"));
            File.Delete(Path.Combine(target,Manifest));
            foreach(string name in Files.Where(f=>f!="native_test.otmod"))File.Delete(Path.Combine(target,name));
        }
        public static string RecentLog(string root)
        {
            string path=Path.Combine(Directory.GetParent(Path.GetFullPath(root)).FullName,"TibiaScape.log");
            if(!File.Exists(path))return "Noch kein Client-Protokoll vorhanden.";
            using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                long length=Math.Min(131072,stream.Length);stream.Seek(-length,SeekOrigin.End);
                using(var reader=new StreamReader(stream,Encoding.UTF8)){
                    var lines=reader.ReadToEnd().Split('\n').Where(l=>l.Contains("LuaActionsNativeTest") || l.Contains("lua_actions_native_test")).ToArray();
                    return lines.Length==0 ? "Kein Addon-Eintrag gefunden. Noch nicht geladen oder vom Client abgelehnt. Funktionsnamen in der EXE allein sind kein Nachweis." :
                        "Letzte Addon-Eintraege (koennen aus einer frueheren Sitzung stammen):\r\n"+String.Join("\r\n",lines.Skip(Math.Max(0,lines.Length-18)).Select(l=>l.TrimEnd('\r')));
                }
            }
        }
    }
    public sealed class NativeTestLease
    {
        readonly string path;
        readonly string token=Guid.NewGuid().ToString("N");
        public NativeTestLease(string root){path=Path.Combine(root,"native-test-gate.txt");}
        static long Epoch(DateTime utc){return (long)(utc.ToUniversalTime()-new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc)).TotalSeconds;}
        public void Renew(string character,DateTime now)
        {
            if(String.IsNullOrWhiteSpace(character) || character.Length>100 || character.Any(Char.IsControl))throw new InvalidOperationException("Gueltigen eingeloggten Charakter auswaehlen.");
            if(File.Exists(path)){
                if(new FileInfo(path).Length>512 || (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException("Test-Freigabe ungueltig.");
                string[] lines=File.ReadAllLines(path);long expires;
                if(lines.Length==4 && lines[0]=="native-test-v1" && lines[1]!=token && Int64.TryParse(lines[3],out expires) && expires>=Epoch(now))
                    throw new InvalidOperationException("Eine andere Bot-Instanz hat den Testmodus aktiviert.");
            }
            string text="native-test-v1\n"+token+"\n"+character+"\n"+Epoch(now.AddSeconds(4))+"\n";
            string temp=path+"."+token+".tmp";
            File.WriteAllText(temp,text,new UTF8Encoding(false));
            if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
        }
        public void End()
        {
            if(!File.Exists(path))return;
            if(new FileInfo(path).Length>512 || (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)return;
            string[] lines=File.ReadAllLines(path);
            if(lines.Length==4 && lines[1]==token)File.Delete(path);
        }
    }
    public sealed class NativeTestsPanel : UserControl
    {
        readonly Action<string> log;
        readonly TextBox report=new TextBox {Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,Dock=DockStyle.Fill};
        readonly Label state=new Label {AutoSize=true,MaximumSize=new Size(850,0)};
        public bool TestModeActive {get{return false;}}
        public NativeTestsPanel(string root,Func<GameChoice> selected,Action<string> log)
        {
            this.log=log;
            Dock=DockStyle.Fill;
            var layout=new TableLayoutPanel {Dock=DockStyle.Fill,Padding=new Padding(12),ColumnCount=1,RowCount=4};
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));Controls.Add(layout);
            layout.Controls.Add(new Label {AutoSize=true,MaximumSize=new Size(850,0),Text="Native Client-Tests: derzeit nicht verfuegbar\n\n"+NativeTestPackage.UnavailableReason+"\n\nDie bisherigen Jagd-Funktionen koennen normal verwendet werden.\nFalls das Addon noch installiert ist: unten entfernen, Fehlermeldung schliessen und das Spiel erneut starten.\nDer Ordner darf eine DISABLED.txt enthalten; diese verhindert eine erneute Installation durch alte Bot-Versionen.\n\nDie simulierten Tests pruefen unsere Logik. Sie beweisen keine Kompatibilitaet mit dem geschlossenen Client."});
            var buttons=new FlowLayoutPanel {AutoSize=true,Dock=DockStyle.Fill};layout.Controls.Add(buttons);
            buttons.Controls.Add(new Button {Text="Installation nicht verfuegbar",AutoSize=true,Enabled=false,Margin=new Padding(0,10,8,10)});
            Add(buttons,"Test-Addon entfernen",delegate{NativeTestPackage.Remove(root);state.Text="Die verifizierten Addon-Dateien sind entfernt. Fehlermeldung schliessen und das Spiel erneut starten.";log(state.Text);});
            Add(buttons,"Client-Testprotokoll lesen",delegate{report.Text=NativeTestPackage.RecentLog(root);});
            layout.Controls.Add(state);layout.Controls.Add(report);
            state.Text="Gesperrt. Kein Testmodus aktiv; kein Einfluss auf Jagd-Start oder Spieleingaben.";
        }
        void Add(Control parent,string text,Action action)
        {
            var button=new Button {Text=text,AutoSize=true,Margin=new Padding(0,10,8,10)};
            button.Click+=delegate{try{action();}catch(Exception e){state.Text=e.Message;log("Client-Tests: "+e.Message);}};parent.Controls.Add(button);
        }
        public void Tick() { }
        public void StopMode() { }
    }
}
