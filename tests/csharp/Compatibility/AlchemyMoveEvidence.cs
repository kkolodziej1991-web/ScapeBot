using System;
using System.Collections.Generic;
namespace LuaActions {
    internal sealed class AlchemyMoveEvidence {
        readonly string expected;readonly HashSet<string> originalDestination=new HashSet<string>();readonly int north,east;
        public AlchemyMoveEvidence(TileItem expected,TileItem[] source,TileItem[] destination){this.expected=expected.Instance;north=Count(source);east=Count(destination);foreach(var item in destination)if(item.Id==24364)originalDestination.Add(item.Instance);}
        public static int Count(TileItem[] items){int result=0;foreach(var item in items)if(item.Id==24364)result++;return result;}
        public bool Confirmed(TileItem[] source,TileItem[] destination){
            int a=Count(source),b=Count(destination);bool sourceStillPresent=false,newDestination=false;TileItem destinationTop=null;
            foreach(var item in source)if(item.Id==24364&&item.Instance==expected)sourceStillPresent=true;
            foreach(var item in destination)if(item.Id==24364){if(destinationTop==null)destinationTop=item;if(!String.IsNullOrEmpty(item.Instance)&&!originalDestination.Contains(item.Instance))newDestination=true;}
            // Verify both tile transitions. Either stack's exposed count may be capped.
            bool destinationChanged=b==east+1||east>0&&b==east&&destinationTop!=null&&!String.IsNullOrEmpty(destinationTop.Instance)&&!originalDestination.Contains(destinationTop.Instance);
            return !sourceStillPresent&&newDestination&&destinationChanged&&(a==north-1||a==north);
        }
        public string Describe(TileItem[] source,TileItem[] destination){bool present=Array.Exists(source,item=>item.Id==24364&&item.Instance==expected);return "north tables "+north+" -> "+Count(source)+", north-east tables "+east+" -> "+Count(destination)+", selected table still north="+present;}

#if TESTS
internal static void Test(){
            var selected=Table("selected");var state=new AlchemyMoveEvidence(selected,new[]{selected,Table("below")},new[]{Table("old-east")});
            if(!state.Confirmed(new[]{Table("below")},new[]{Table("new-east"),Table("old-east")}))throw new Exception("Normal verified table movement must succeed.");
            if(!state.Confirmed(new[]{Table("below"),Table("revealed")},new[]{Table("new-east"),Table("old-east")}))throw new Exception("A capped source stack must allow a revealed replacement table.");
            if(!state.Confirmed(new[]{Table("below"),Table("revealed")},new[]{Table("new-east")}))throw new Exception("A capped destination must verify its newly exposed top table even when both counts stay unchanged.");
            if(state.Confirmed(new[]{selected,Table("below")},new[]{Table("new-east"),Table("old-east")})||state.Confirmed(new[]{Table("below")},new[]{Table("old-east")}))throw new Exception("Source disappearance or destination gain alone is not proof of the selected table moving.");
        }
#endif

        static TileItem Table(string identity){return new TileItem {Id=24364,Instance=identity};}
    }
}
