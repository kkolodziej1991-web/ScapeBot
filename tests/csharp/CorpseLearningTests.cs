using System;
using System.Collections.Generic;
namespace LuaActions {
    public static class CorpseLearningTests {
        static void Check(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("PASS: corpse learning "+name);}
        public static void Run() {
            var options=new LootOptions();
            var c=new ContainerSnapshot {Id=6,ItemId=24000,Instance="fresh",Name="dead new beast"};
            options.LearnCorpse(c,c,"New Beast","skinnable","3",0);
            Check(options.KnownIds().Contains(24000) && options.CorpseMonster(24000)=="New Beast","new species is available without a website catalog");
            var skinned=new ContainerSnapshot {Id=6,ItemId=24001,Instance="after",Name="dead new beast"};
            options.LearnCorpse(skinned,skinned,"New Beast","skinned","",0);
            options.LearnCorpse(c,c,"New Beast","skinnable","3",24001);
            var copy=options.Copy();copy.ValidateCorpseLearning();
            Check(copy.LearnedCorpses.Count==2 && copy.LearnedCorpses.Find(x=>x.Id==24000).SuccessorId==24001,"state, tool and explicit successor survive settings serialization");
            bool rejected=false;
            try{options.LearnCorpse(c,skinned,"New Beast","unknown","",0);}catch(InvalidOperationException){rejected=true;}
            Check(rejected && options.LearnedCorpses.Find(x=>x.Id==24000).Skin=="skinnable","stale window cannot overwrite a saved observation");
            rejected=false;try{options.LearnCorpse(c,c,"Another Beast","unknown","",0);}catch(ArgumentException){rejected=true;}
            Check(rejected,"conflicting species assignments are rejected");
            var bag=new ContainerSnapshot {Id=0,ItemId=2854,Instance="bag",Name="backpack"};
            rejected=false;try{options.LearnCorpse(bag,bag,"New Beast","skinnable","3",0);}catch(InvalidOperationException){rejected=true;}
            Check(rejected,"a backpack cannot be registered as a corpse");
            rejected=false;try{options.LearnCorpse(c,c,"New Beast","skinnable","3",24002);}catch(ArgumentException){rejected=true;}
            Check(rejected,"unobserved successor cannot be treated as proven skinned type");
            using(var form=new CorpseLearningForm(c,options.LearnedCorpses.Find(x=>x.Id==24000),""))
                Check(form.Monster=="New Beast" && form.Skin=="skinnable" && form.Tool=="3" && form.Successor==24001,"learning dialog restores the saved observation");
            options.ForgetCorpse(24001);options.ValidateCorpseLearning();
            Check(!options.KnownIds().Contains(24001) && options.LearnedCorpses[0].SuccessorId==0,"forgetting a learned type removes dependent successor claims");
        }
    }
}
