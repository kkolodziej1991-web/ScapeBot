using System;
using System.Collections.Generic;
namespace LuaActions {
    internal static class AlchemyRuneAuto {
        public static int Type(int tableType,IList<AlchemyRune> candidates,bool identify){if(tableType>0)return tableType;foreach(var rune in candidates)if(rune.Charges>=1&&rune.Charges<=100&&(rune.Verified||identify))return rune.ItemId;return 0;}

#if TESTS
internal static void Test(){var runes=new List<AlchemyRune> {new AlchemyRune {ItemId=3160,Charges=150,Verified=true},new AlchemyRune {ItemId=3191,Charges=4,Verified=true},new AlchemyRune {ItemId=3160,Charges=2,Verified=true}};if(Type(0,runes,true)!=3191||Type(3160,runes,true)!=3160)throw new Exception("Auto detection must choose an eligible source rune and keep existing table types separate.");runes.RemoveAt(1);runes[1].Verified=false;if(Type(0,runes,false)!=0||Type(0,runes,true)!=3160)throw new Exception("Packed-rune eligibility must respect identification settings.");}
#endif

    }
}
