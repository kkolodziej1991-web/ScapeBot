using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace LuaActions {
    // A profile describes addresses, not inferred object fields. Resource-only updates
    // may reuse it only when every other PE section and its layout match exactly.
    public sealed class ClientProfile {
        public readonly int ImageSize;
        public readonly string Name;
        readonly Dictionary<int,int> addresses;
        internal ClientProfile(string name,int size,Dictionary<int,int> addresses) {Name=name;ImageSize=size;this.addresses=addresses;}
        public int Rva(int original) {int value;return addresses.TryGetValue(original,out value)?value:original;}
        public int OriginalRva(int actual) {foreach(var pair in addresses)if(pair.Value==actual)return pair.Key;return actual;}
        public static int Rva(ClientProfile profile,int original) {return profile==null?original:profile.Rva(original);}
        public static int Size(ClientProfile profile) {return profile==null?16625664:profile.ImageSize;}
        static readonly object gate=new object();
        static readonly Dictionary<string,ClientProfile> cache=new Dictionary<string,ClientProfile>();
        public static ClientProfile Load(string file,int loadedSize) {
            byte[] bytes=File.ReadAllBytes(file);string hash=Hash(bytes);ClientProfile result;
            lock(gate) {
                if(!cache.TryGetValue(hash,out result)) {
                    string fingerprint=Fingerprint(bytes);
                    if(fingerprint==BaselineFingerprint)result=new ClientProfile("Original client layout",16625664,new Dictionary<int,int>());
                    else if(fingerprint==DecemberFingerprint)result=December();
                    else throw new InvalidOperationException("Client update changes the executable layout; no verified data profile. SHA256: "+hash+". A resource-only update is accepted automatically; code/layout changes need a new profile.");
                    cache.Add(hash,result);
                }
            }
            if(result.ImageSize!=loadedSize)throw new InvalidOperationException("Loaded client image size differs from the verified profile. Restart the game after updating.");
            return result;
        }
        internal static ClientProfile December() {
            return new ClientProfile("December 2026 client layout",17096704,new Dictionary<int,int> {
                {0xEFD370,0xF6C990},{0xEFD380,0xF6C9A0},{0xEFD3B0,0xF6C9D0},
                {0xEFD740,0xF6CD50},{0xEFD840,0xF6CE50},{0xEFE320,0xF6D930},
                {0xF00050,0xF6F630},{0xF00610,0xF6FC10},
                {0xB66500,0xBC74D0},{0xB663C0,0xBC7390},{0xB72A60,0xBD3A68},
                {0xB72C38,0xBD3C40},{0xB65888,0xBC6858},{0xB657E0,0xBC67B0},
                {0xB66140,0xBC7110},{0xB73048,0xBD4050},{0xB7F608,0xBE0448},
                {0xB730E8,0xBD40F0},{0xB731D8,0xBD41E0}
            });
        }
        internal const string BaselineFingerprint="1968328A7234451E86CFA41CD6F3D4413CD84E5844DC798F8052D3D08B274E03";
        internal const string DecemberFingerprint="F7583A5EF36FD80B3B2E3A2737FB58F40F905B5A25B23E6A6D5B2ACB7D17BD79";
        internal static string Hash(byte[] bytes) {using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","");}
        internal static string Fingerprint(byte[] bytes) {
            using(var input=new BinaryReader(new MemoryStream(bytes)))
            using(var output=new MemoryStream())using(var writer=new BinaryWriter(output)) {
                if(bytes.Length<64 || bytes[0]!='M' || bytes[1]!='Z')throw new InvalidDataException("Invalid client PE header.");
                input.BaseStream.Position=60;int pe=input.ReadInt32();
                if(pe<64 || pe>bytes.Length-264)throw new InvalidDataException("Invalid PE offset.");
                input.BaseStream.Position=pe;if(input.ReadUInt32()!=0x4550 || input.ReadUInt16()!=0x8664)throw new InvalidDataException("Expected x64 client.");
                int count=input.ReadUInt16();input.BaseStream.Position=pe+20;int optionalSize=input.ReadUInt16();int optional=pe+24;
                if(count<1 || count>32 || optionalSize<240 || optional+optionalSize+(long)count*40>bytes.Length)throw new InvalidDataException("Invalid PE sections.");
                input.BaseStream.Position=optional;if(input.ReadUInt16()!=0x20b)throw new InvalidDataException("Expected PE32+ client.");
                // Loader settings and data directories must match too. Only the PE
                // checksum and certificate table may vary independently of layout.
                var header=new byte[optionalSize];Array.Copy(bytes,optional,header,0,optionalSize);
                Array.Clear(header,64,4);Array.Clear(header,144,8);writer.Write(header);
                writer.Write(count);
                for(int i=0;i<count;i++) {
                    int at=optional+optionalSize+i*40;
                    input.BaseStream.Position=at;byte[] name=input.ReadBytes(8);uint size=input.ReadUInt32(),rva=input.ReadUInt32(),rawSize=input.ReadUInt32(),raw=input.ReadUInt32();
                    input.BaseStream.Position=at+36;uint flags=input.ReadUInt32();
                    if(raw+(long)rawSize>bytes.Length)throw new InvalidDataException("Truncated PE section.");
                    writer.Write(name);writer.Write(size);writer.Write(rva);writer.Write(rawSize);writer.Write(flags);
                    if(Encoding.ASCII.GetString(name).TrimEnd('\0')==".rsrc") {
                        if(flags!=0x40000040)throw new InvalidDataException("Unexpected resource section permissions.");
                    } else writer.Write(bytes,(int)raw,(int)rawSize);
                }
                writer.Flush();return Hash(output.ToArray());
            }
        }
    }
}
