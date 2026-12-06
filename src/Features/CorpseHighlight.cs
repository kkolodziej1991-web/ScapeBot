using System;
using System.Text;
namespace LuaActions {
    internal static class CorpseHighlight {
        public static string Read(Func<long,int,byte[]> read,long address){
            var header=read(address+0x98,32);long length=BitConverter.ToInt64(header,16),capacity=BitConverter.ToInt64(header,24);
            if(length<0||length>128||capacity<length||capacity>65535)throw new InvalidOperationException("Corpse shader string changed during read.");
            var bytes=capacity<=15?header:read(BitConverter.ToInt64(header,0),(int)length);string shader=length==0?"":Encoding.UTF8.GetString(bytes,0,(int)length);
            var after=read(address+0x98,32);for(int i=0;i<header.Length;i++)if(header[i]!=after[i])throw new InvalidOperationException("Corpse shader changed during read.");return shader;
        }
        public static string State(string shader,bool knownCorpse){if(String.Equals(shader,"corpse",StringComparison.OrdinalIgnoreCase))return "unlooted";return knownCorpse&&String.IsNullOrEmpty(shader)?"looted":"unknown";}

#if TESTS
internal static void Test(){if(State("corpse",false)!="unlooted"||State("",true)!="looted"||State("",false)!="unknown"||State("rare_rarity",true)!="unknown")throw new Exception("Corpse highlight state must not confuse normal bags or item rarity with looted corpses.");}
#endif

    }
}
