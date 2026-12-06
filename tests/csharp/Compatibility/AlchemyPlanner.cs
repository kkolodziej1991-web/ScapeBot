using System;
using System.Collections.Generic;
namespace LuaActions {
    public sealed class AlchemyRune {public string Identity,SourcePath;public int ItemId,Charges;public bool Verified;}
    public sealed class AlchemyPlan {public List<AlchemyRune> Runes=new List<AlchemyRune>();public int Charges,Slots;}
    internal static class AlchemyPlanner {
        sealed class Choice {public int Index;public Choice Previous;}
        public static AlchemyPlan Choose(IList<AlchemyRune> runes,int runeType,int occupiedSlots,int existingCharges,bool preferSlots){
            if(occupiedSlots<0||occupiedSlots>12||existingCharges<0||existingCharges>100)throw new ArgumentException("Invalid table state: maximum 12 slots and 100 charges.");
            int slots=12-occupiedSlots,limit=100-existingCharges;var choices=new Choice[slots+1,limit+1];var reachable=new bool[slots+1,limit+1];reachable[0,0]=true;var seen=new HashSet<string>();
            for(int index=0;index<runes.Count;index++){var rune=runes[index];if(rune.ItemId!=runeType||!rune.Verified||rune.Charges<1||rune.Charges>limit||String.IsNullOrEmpty(rune.Identity)||!seen.Add(rune.Identity))continue;for(int count=slots;count>=1;count--)for(int sum=limit;sum>=rune.Charges;sum--)if(!reachable[count,sum]&&reachable[count-1,sum-rune.Charges]){reachable[count,sum]=true;choices[count,sum]=new Choice {Index=index,Previous=choices[count-1,sum-rune.Charges]};}}
            int bestSlots=0,bestCharges=0;for(int count=0;count<=slots;count++)for(int sum=0;sum<=limit;sum++)if(reachable[count,sum]&&(preferSlots?(count>bestSlots||count==bestSlots&&sum>bestCharges):(sum>bestCharges||sum==bestCharges&&count>bestSlots))){bestSlots=count;bestCharges=sum;}
            var result=new AlchemyPlan {Slots=bestSlots,Charges=bestCharges};for(var node=choices[bestSlots,bestCharges];node!=null;node=node.Previous)result.Runes.Add(runes[node.Index]);result.Runes.Reverse();return result;
        }

#if TESTS
internal static void Test(){var runes=new List<AlchemyRune>();for(int i=0;i<12;i++)runes.Add(new AlchemyRune {Identity="small-"+i,ItemId=3160,Charges=i%4+1,Verified=true});runes.Add(new AlchemyRune {Identity="large-a",ItemId=3160,Charges=50,Verified=true});runes.Add(new AlchemyRune {Identity="large-b",ItemId=3160,Charges=50,Verified=true});var slots=Choose(runes,3160,0,0,true);if(slots.Slots!=12||slots.Charges>100)throw new Exception("Alchemy must prefer 12 slots when requested without exceeding 100 charges.");var charge=Choose(runes,3160,0,0,false);if(charge.Charges!=100||charge.Slots!=2)throw new Exception("Charge-first alchemy must allow two 50-charge runes.");runes.Add(new AlchemyRune {Identity="unknown",ItemId=3160,Charges=100,Verified=false});runes.Add(new AlchemyRune {Identity="wrong-type",ItemId=999,Charges=100,Verified=true});var partial=Choose(runes,3160,11,98,true);if(partial.Slots>1||partial.Charges>2)throw new Exception("Alchemy must respect already occupied table slots and charges.");if(Choose(runes,3160,12,100,true).Slots!=0)throw new Exception("A full table cannot receive more runes.");var duplicate=new List<AlchemyRune> {runes[0],runes[0]};if(Choose(duplicate,3160,0,0,true).Slots!=1)throw new Exception("The same physical rune must not be planned twice.");}
#endif

    }
}
