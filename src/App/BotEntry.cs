using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace LuaActions {
    public static class BotEntry {
        [STAThread] public static void Main(string[] args) {
            bool checkInstall=false;
            try {
                string dataRoot=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TibiaScape-Bot","workspaces");
                string profile="default";
                int waitPid=0;
                for(int index=0;index<args.Length;index++) {
                    if(args[index]=="--data-root"&&index+1<args.Length)dataRoot=args[++index];
                    else if(args[index]=="--profile"&&index+1<args.Length)profile=args[++index];
                    else if(args[index]=="--wait-pid"&&index+1<args.Length)waitPid=Int32.Parse(args[++index]);
                    else if(args[index]=="--check-install")checkInstall=true;
                    else throw new ArgumentException("Unknown or incomplete option: "+args[index]);
                }
                if(waitPid>0)try{using(var previous=System.Diagnostics.Process.GetProcessById(waitPid))if(!previous.WaitForExit(15000))throw new InvalidOperationException("The previous bot window is still closing.");}catch(ArgumentException){}
                using(var workspace=BotWorkspace.Acquire(dataRoot,profile)) {
                    string root=AppPaths.Prepare(AppDomain.CurrentDomain.BaseDirectory,workspace.Directory);
                    if(checkInstall){Runner.Validate(File.ReadAllText(Path.Combine(root,"scripts","starter.lua")));Runner.LoadHuntLibrary(root);Console.WriteLine("PASS: standalone installation assets and Lua interpreter; no UI or game input.");return;}
                    Native.SetProcessDPIAware();Application.EnableVisualStyles();
                    using(var form=new MainForm(root))Application.Run(form);
                }
            } catch(Exception error) {if(checkInstall)Console.Error.WriteLine(error);else MessageBox.Show(error.Message,"TibiaScape Bot",MessageBoxButtons.OK,MessageBoxIcon.Error);Environment.ExitCode=1;}
        }
    }
}
