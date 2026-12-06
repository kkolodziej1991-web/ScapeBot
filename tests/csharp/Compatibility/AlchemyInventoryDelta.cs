using System;
using System.Collections.Generic;
namespace LuaActions {
    internal static class AlchemyInventoryDelta {
        public static int Added(IList<string> before,IList<string> after){
            if(after.Count!=before.Count+1)return -1;var counts=new Dictionary<string,int>();foreach(string key in before){int n;counts.TryGetValue(key,out n);counts[key]=n+1;}int added=-1;
            for(int i=0;i<after.Count;i++){int n;if(counts.TryGetValue(after[i],out n)&&n>0)counts[after[i]]=n-1;else{if(added>=0)return -1;added=i;}}
            foreach(int n in counts.Values)if(n!=0)return -1;return added;
        }
        public static int ContainerSlot(ContainerSnapshot before,ContainerSnapshot after,int type,int semanticSlot){var old=new HashSet<string>();foreach(var item in before.Items)old.Add(item.Instance);int found=-1;for(int i=0;i<after.Items.Length;i++)if(after.Items[i].Id==type&&!old.Contains(after.Items[i].Instance)){if(found>=0)return before.Count(type)==0?semanticSlot:-1;found=i;}return found>=0?found:before.Count(type)==0?semanticSlot:-1;}

#if TESTS
internal static void Test(){if(Added(new[]{"bag","rune:25"},new[]{"rune:4","bag","rune:25"})!=0)throw new Exception("Harvest confirmation must handle front insertion and preserve charge identity.");if(Added(new[]{"rune:4","bag"},new[]{"rune:4","rune:4","bag"})<0)throw new Exception("An additional identical charged rune must be recognized independently of slot order.");if(Added(new[]{"bag","rune:25"},new[]{"bag","rune:3","rune:4"})!=-1)throw new Exception("Unrelated inventory replacements must not confirm a rune pickup.");var before=new ContainerSnapshot {Items=new[]{new ContainerItem {Id=2854,Count=1,Instance="old-bag"}}};var after=new ContainerSnapshot {Items=new[]{new ContainerItem {Id=2854,Count=1,Instance="new-bag"},before.Items[0]}};if(ContainerSlot(before,after,2854,1)!=0)throw new Exception("Spare rollover must open the actual front-inserted bag rather than an older identical bag.");after.Items[1]=new ContainerItem {Id=2854,Count=1,Instance="refreshed-old-bag"};if(ContainerSlot(before,after,2854,1)!=-1)throw new Exception("Ambiguous refreshed identical backpacks must not be guessed.");}
#endif

    }
}
