using System;
using System.IO;
namespace LuaActions {
    public static class ClientProfileTests {
        static int passed;
        static void Check(bool ok,string name){if(!ok)throw new Exception("FAIL: "+name);passed++;Console.WriteLine("PASS: "+name);}
        static void Reject(Action action,string name){bool rejected=false;try{action();}catch(InvalidOperationException){rejected=true;}Check(rejected,name);}
        public static void Run(string root){
            byte[] baseline=File.ReadAllBytes(Path.Combine(root,"client-baseline.exe"));
            byte[] current=File.ReadAllBytes(Path.Combine(root,"..\\TibiaScape.exe"));
            Check(ClientProfile.Fingerprint(baseline)==ClientProfile.BaselineFingerprint,"original executable keeps original layout");
            Check(ClientProfile.Fingerprint(current)==ClientProfile.DecemberFingerprint,"current executable matches new layout");
            Check(ClientProfile.Load(Path.Combine(root,"client-baseline.exe"),16625664).Rva(0xEFD370)==0xEFD370,"baseline address remains unchanged");
            var profile=ClientProfile.Load(Path.Combine(root,"..\\TibiaScape.exe"),17096704);
            Check(profile.Rva(0xEFD370)==0xF6C990 && profile.Rva(0xB66140)==0xBC7110 && profile.Rva(0xF00610)==0xF6FC10,"player, item and UI addresses use selected profile");
            Check(profile.OriginalRva(0xBD3A68)==0xB72A60,"creature classification uses selected vtables");
            Reject(delegate{ClientProfile.Load(Path.Combine(root,"..\\TibiaScape.exe"),16625664);},"loaded image from a different build is rejected, including cached profiles");
            int pe=BitConverter.ToInt32(current,60),table=pe+24+BitConverter.ToUInt16(current,pe+20),sections=BitConverter.ToUInt16(current,pe+6);
            string scratch=Path.Combine(root,"profile-test-client.tmp");
            try {
                for(int i=0;i<sections;i++){
                    int at=table+i*40;string name=System.Text.Encoding.ASCII.GetString(current,at,8).TrimEnd('\0');
                    int raw=BitConverter.ToInt32(current,at+20),size=BitConverter.ToInt32(current,at+16);if(size==0)continue;
                    var changed=(byte[])current.Clone();changed[raw+size/2]^=1;
                    File.WriteAllBytes(scratch,changed);
                    if(name==".rsrc")Check(ClientProfile.Load(scratch,17096704).Rva(0xEFD370)==0xF6C990,"resource-only future client is accepted without a new whole-file hash");
                    else Reject(delegate{ClientProfile.Load(scratch,17096704);},"changed "+name+" section requires verification");
                }
            }finally{if(File.Exists(scratch))File.Delete(scratch);}
            Console.WriteLine(passed+" client profile tests passed.");
        }
    }
}
