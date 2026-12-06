using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace LuaActions {
    public static class AppPaths {
        public static string Prepare(string assets,string data) {
            data=Path.GetFullPath(data);Directory.CreateDirectory(data);
            foreach(string folder in new[]{"lib","scripts","scripts/caves","diagnostics"})Directory.CreateDirectory(Path.Combine(data,folder));
            foreach(string file in Directory.GetFiles(Path.Combine(assets,"lib"),"*.lua"))File.Copy(file,Path.Combine(data,"lib",Path.GetFileName(file)),true);
            foreach(string file in Directory.GetFiles(Path.Combine(assets,"scripts"),"*.lua")) {
                string target=Path.Combine(data,"scripts",Path.GetFileName(file));if(!File.Exists(target))File.Copy(file,target);
            }
            foreach(string file in new[]{"ui-english.json","loot-sort-defaults.json"})File.Copy(Path.Combine(assets,file),Path.Combine(data,file),true);
            return data;
        }
    }
    public sealed class BotWorkspace : IDisposable {
        readonly Mutex mutex;
        public readonly string Directory;
        BotWorkspace(Mutex mutex,string directory){this.mutex=mutex;Directory=directory;}
        public static BotWorkspace Acquire(string root,string profile) {
            if(!Regex.IsMatch(profile,@"\A[A-Za-z0-9_-]{1,48}\z"))throw new ArgumentException("Invalid workspace name.");
            for(int index=1;index<=32;index++) {
                string name=index==1?profile:profile+"-"+index;
                string directory=Path.GetFullPath(Path.Combine(root,name));string hash;
                using(var sha=SHA256.Create())hash=BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(directory.ToUpperInvariant()))).Replace("-","");
                var mutex=new Mutex(false,"Local\\TibiaScapeBot-"+hash);
                bool acquired;try{acquired=mutex.WaitOne(0);}catch(AbandonedMutexException){acquired=true;}
                if(acquired)return new BotWorkspace(mutex,directory);
                mutex.Dispose();
            }
            throw new InvalidOperationException("No free workspace. Close an unused bot window.");
        }
        public void Dispose(){mutex.ReleaseMutex();mutex.Dispose();}
    }
}
