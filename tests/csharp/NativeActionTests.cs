using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
using MoonSharp.Interpreter;

namespace LuaActions
{
    public static class NativeActionTests
    {
        static void Check(bool ok,string message){if(!ok)throw new Exception("FAIL: native tests "+message);Console.WriteLine("PASS: native tests "+message);}
        static void Reject(Action action,string message){bool failed=false;try{action();}catch(IOException){failed=true;}catch(InvalidOperationException){failed=true;}Check(failed,message);}
        public static void Run(string root)
        {
            var lua=new Script(CoreModules.Preset_Complete);
            string source=Path.Combine(root,"native-client-test");
            lua.DoString(File.ReadAllText(Path.Combine(source,"actions.lua")),null,"native-actions");
            lua.LoadString(File.ReadAllText(Path.Combine(source,"panel.lua")),null,"native-panel");
            var result=lua.DoString(File.ReadAllText(Path.Combine(root,"tests","native-actions.lua")),null,"native-fixtures");
            Check(result.Type==DataType.Number && result.Number>=40,result.Number+" action checks: stale identities, wrong destinations, explicit inputs, cancellation and observed outcomes");
            var panel=new Script(CoreModules.Preset_Complete);
            panel.DoString(File.ReadAllText(Path.Combine(root,"tests","native-panel-fixture.lua")));
            panel.DoString(File.ReadAllText(Path.Combine(source,"actions.lua")));
            panel.DoString(File.ReadAllText(Path.Combine(source,"panel.lua")));
            var uiResult=panel.DoString("return PanelFixture.verify()");
            Check(uiResult.Number>=10,uiResult.Number+" addon UI checks: idle load, explicit button actions, lease expiry and unload");
            string temp=Path.Combine(Path.GetTempPath(),"LuaActions-native-tests-"+Guid.NewGuid().ToString("N"));
            string testRoot=Path.Combine(temp,"lua-action-prototype");Directory.CreateDirectory(Path.Combine(testRoot,"native-client-test"));
            foreach(string f in NativeTestPackage.Files)File.Copy(Path.Combine(source,f),Path.Combine(testRoot,"native-client-test",f));
            string unrelated=Path.Combine(temp,"modules","existing-client-module.lua");Directory.CreateDirectory(Path.GetDirectoryName(unrelated));File.WriteAllText(unrelated,"preserve");
            string installed=NativeTestPackage.InstalledPath(testRoot);
            Check(!NativeTestPackage.InstallationAvailable,"rejected client integration cannot be activated");
            Reject(delegate{NativeTestPackage.Install(testRoot);},"installation is blocked before any module file is written");
            Check(!Directory.Exists(installed),"blocked installer creates no discoverable module");
            // Reproduce the previous installation only under this temporary test root.
            Directory.CreateDirectory(installed);var hashes=new Dictionary<string,string>();
            foreach(string name in NativeTestPackage.Files){
                string path=Path.Combine(installed,name);File.Copy(Path.Combine(source,name),path);
                using(var sha=SHA256.Create())hashes[name]=BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-","");
            }
            File.WriteAllText(Path.Combine(installed,"lua-actions-owned-files.json"),new JavaScriptSerializer().Serialize(hashes));
            string edited=Path.Combine(installed,"panel.lua"),original=File.ReadAllText(edited);File.WriteAllText(edited,original+"\n-- user change");
            Reject(delegate{NativeTestPackage.Install(testRoot);},"modified addon is not overwritten");
            Reject(delegate{NativeTestPackage.Remove(testRoot);},"modified addon is not deleted");
            File.WriteAllText(edited,original);NativeTestPackage.Remove(testRoot);
            Check(!File.Exists(Path.Combine(installed,"native_test.otmod")) && File.Exists(Path.Combine(installed,"DISABLED.txt")) && !File.Exists(Path.Combine(installed,"lua-actions-owned-files.json")) && File.ReadAllText(unrelated)=="preserve","remove startup descriptor and leave marker blocking older installers");
            File.WriteAllText(Path.Combine(installed,"foreign.txt"),"preserve");NativeTestPackage.Remove(testRoot);
            Check(File.ReadAllText(Path.Combine(installed,"foreign.txt"))=="preserve","repeated cleanup preserves unrelated files");
            Reject(delegate{NativeTestPackage.Install(testRoot);},"disabled installation cannot be recreated");
            string unownedRoot=Path.Combine(temp,"unowned","lua-action-prototype"),unowned=NativeTestPackage.InstalledPath(unownedRoot);
            Directory.CreateDirectory(unowned);File.WriteAllText(Path.Combine(unowned,"foreign.txt"),"preserve");
            Reject(delegate{NativeTestPackage.Remove(unownedRoot);},"unowned directory is not cleaned up");
            var a=new NativeTestLease(testRoot);var b=new NativeTestLease(testRoot);var now=DateTime.UtcNow;
            a.Renew("Fixture",now);string gate=Path.Combine(testRoot,"native-test-gate.txt");
            Check(File.ReadAllText(gate).StartsWith("native-test-v1\n") && File.ReadAllLines(gate).Length==4,"short-lived plain-data permission format");
            Reject(delegate{b.Renew("Fixture",now);},"second instance cannot replace a live test permission");
            b.End();Check(File.Exists(gate),"another instance cannot revoke owner's permission");
            a.End();Check(!File.Exists(gate),"stop removes permission");
            Reject(delegate{a.Renew("Bad\nName",now);},"malformed character rejected");
            a.Renew("Fixture",now.AddSeconds(-10));b.Renew("Fixture",now);b.End();
            Check(!File.Exists(gate),"expired permission can be replaced");
            using(var disabledPanel=new NativeTestsPanel(testRoot,delegate{return new GameChoice{Pid=123,Title="Fixture"};},delegate(string s){})){
                disabledPanel.Tick();disabledPanel.StopMode();
                Check(!disabledPanel.TestModeActive && !File.Exists(gate),"unavailable panel stays inactive and writes no live permission");
            }
            File.WriteAllText(Path.Combine(temp,"TibiaScape.log"),"private unrelated text\n[LuaActionsNativeTest] LOADED; idle\n");
            string log=NativeTestPackage.RecentLog(testRoot);
            Check(log.Contains("LOADED; idle") && !log.Contains("private unrelated"),"diagnostic reader includes addon lines only");
        }
    }
}
