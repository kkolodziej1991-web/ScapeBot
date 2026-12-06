using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace LuaActions
{
    public static class BackpackLootTests
    {
        static void Check(bool ok,string message){if(!ok)throw new Exception("FAIL: backpack loot "+message);Console.WriteLine("PASS: backpack loot "+message);}
        static BackpackLootSnapshot Sample()
        {
            return new BackpackLootSnapshot {Pid=123,Character="Fixture",Names=new Dictionary<int,string>{{3071,"wand of inferno"},{3031,"gold coin"},{5948,"red dragon scale"}},Containers=new[]{
                new ContainerSnapshot {Id=5,Name="evil backpack",ItemId=26500,Instance="bag-a",ItemInstance="root-a",Capacity=24,Items=new[]{
                    new ContainerItem {Id=3071,Count=1,Slot=0,Instance="wand"},new ContainerItem {Id=5948,Count=4,Slot=1,Instance="scales"},new ContainerItem {Id=65000,Count=1,Slot=2,Instance="unknown"}}},
                new ContainerSnapshot {Id=3,Name="dead dragon",ItemId=4286,Instance="corpse",ItemInstance="body",Capacity=30,Items=new ContainerItem[0]}
            }};
        }
        static BackpackLootSelection Item(int id=3071,string name="wand of inferno",int slot=0,string instance="wand") {return new BackpackLootSelection {Id=id,Name=name,Slot=slot,Instance=instance};}
        static void Reject(Action action,string message){bool rejected=false;try{action();}catch(ArgumentException){rejected=true;}catch(InvalidOperationException){rejected=true;}Check(rejected,message);}
        public static void Run()
        {
            var original=Sample();var chosen=new List<BackpackLootSelection>{Item()};
            BackpackLootImport.Verify(original,original.Containers[0],Sample(),chosen);Check(true,"unchanged source verifies without game inputs");
            var fresh=Sample();fresh.Containers[0].Items[0].Count=3;BackpackLootImport.Verify(original,original.Containers[0],fresh,chosen);Check(true,"stack count changes do not change an item's type");
            fresh=Sample();fresh.Containers[0].Items[0].Id=99;Reject(delegate{BackpackLootImport.Verify(original,original.Containers[0],fresh,chosen);},"replacement item type rejected");
            fresh=Sample();fresh.Containers[0].Items[0].Instance="another";Reject(delegate{BackpackLootImport.Verify(original,original.Containers[0],fresh,chosen);},"same-type replacement instance rejected");
            fresh=Sample();fresh.Containers[0].Instance="reopened";Reject(delegate{BackpackLootImport.Verify(original,original.Containers[0],fresh,chosen);},"reused window ID rejected");
            fresh=Sample();fresh.Containers[0].FirstIndex=24;Reject(delegate{BackpackLootImport.Verify(original,original.Containers[0],fresh,chosen);},"changed container page rejected");
            fresh=Sample();fresh.Pid=456;Reject(delegate{BackpackLootImport.Verify(original,original.Containers[0],fresh,chosen);},"different client rejected");
            fresh=Sample();fresh.Character="Other";Reject(delegate{BackpackLootImport.Verify(original,original.Containers[0],fresh,chosen);},"different character rejected");
            fresh=Sample();fresh.Containers=new ContainerSnapshot[0];Reject(delegate{BackpackLootImport.Verify(original,original.Containers[0],fresh,chosen);},"closed source rejected");
            Check(BackpackLootImport.IsBag(original.Containers[0],new HashSet<int>()) && !BackpackLootImport.IsBag(original.Containers[1],new HashSet<int>()),"picker lists backpacks and excludes named corpses");
            Check(!BackpackLootImport.IsBag(original.Containers[0],new HashSet<int>{26500}),"registered corpse types are excluded even without a corpse name");

            var options=new LootOptions {DestinationContainerId=5,DestinationBagType=26500,CorpseContainerId=3,ItemIds="42"};
            options.MergeCatalog(LootCatalog.Dragon());
            var added=BackpackLootImport.Add(options,"Dragon",chosen);
            var wand=added.Items.Single(i=>i.ClientId==3071);
            Check(added.Items.Count==17 && wand.CapturedFromContainer && wand.Selected,"matching website row is selected and captured without a duplicate");
            Check(options.PriorityIds("Dragon",0,null).Contains(3071) && !options.PriorityIds("Wyvern",0,null).Contains(3071),"selection is restricted to the chosen monster");
            Check(options.DestinationContainerId==5 && options.DestinationBagType==26500 && options.CorpseContainerId==3 && options.ItemIds=="42" && !options.Enabled,"import preserves bag assignment, gold-only mode and global loot rules");
            AutomaticLootNames.Apply(options,new Dictionary<int,string>{{9000,"wand of inferno"},{9001,"wand of inferno"}});
            Check(wand.ClientId==3071,"captured type survives ambiguous or changed name catalog");
            AutomaticLootNames.Apply(options,new Dictionary<int,string>());Check(wand.ClientId==3071,"missing item-name catalog cannot erase a captured type");
            options.MergeCatalog(LootCatalog.Dragon());Check(added.Items.Count==17 && wand.Selected && wand.ClientId==3071 && wand.CapturedFromContainer,"website refresh preserves explicitly captured type and selection");
            BackpackLootImport.Add(options,"Dragon",chosen);Check(options.MonsterRules.First(r=>r.Monster=="Dragon").Items.Count==17,"repeated import of the same item type is idempotent");
            var custom=BackpackLootImport.Add(options,"Custom Monster",new List<BackpackLootSelection>{Item(65000,"Eigener Gegenstand",2,"unknown")});
            Check(custom.Items.Count==1 && custom.Items[0].ClientId==65000 && custom.SourceUrl==null,"new monster list works without a website page or known item name");
            AutomaticLootNames.Apply(options,new Dictionary<int,string>());Check(custom.Items[0].ClientId==65000,"custom display label does not affect the captured type");
            options.MergeCatalog(new MonsterLootRule {Monster="Custom Monster",SourceUrl="https://tibiascape.com/library/monsters/custom-monster",Items=new List<NamedLootItem>{new NamedLootItem {Name="Eigener Gegenstand",Slug="different-web-slug"}}});
            Check(custom.Items.Count==1 && custom.Items[0].Selected,"website entry with same unique name does not duplicate a captured item");
            BackpackLootImport.Add(options,"Custom Monster",new List<BackpackLootSelection>{Item(65001,"Eigener Gegenstand")});
            custom=options.MonsterRules.First(r=>r.Monster=="Custom Monster");Check(custom.Items.Count==2 && custom.Items.Select(i=>i.ClientId).Distinct().Count()==2,"same display name for different real types keeps distinct entries");
            var repeated=BackpackLootImport.Add(options,"New Monster",new List<BackpackLootSelection>{Item(),Item(slot:4)});Check(repeated.Items.Count==1,"multiple stacks of a type create one loot rule");
            var copy=options.Copy();Check(copy.PriorityIds("Custom Monster",0,null).Contains(65000) && copy.MonsterRules.First(r=>r.Monster=="Custom Monster").Items.All(i=>i.CapturedFromContainer),"serialized copies preserve captured IDs and per-monster choices");
            string folder=Path.Combine(Path.GetTempPath(),"backpack-loot-test-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);options.Save(folder);var restored=LootOptions.Load(folder);AutomaticLootNames.Apply(restored,new Dictionary<int,string>());Check(restored.PriorityIds("Custom Monster",0,null).Contains(65000),"restart retains explicit inventory mapping even without item names");
            int count=options.MonsterRules.Count;Reject(delegate{BackpackLootImport.Add(options,"Bad",new List<BackpackLootSelection>{Item(),Item(65001,"")});},"invalid batch rejected");Check(options.MonsterRules.Count==count,"rejected batch creates no partial monster list");
            var full=new LootOptions();var specimens=Enumerable.Range(1000,128).Select(id=>Item(id,"Item "+id)).ToList();BackpackLootImport.Add(full,"Full",specimens);Reject(delegate{BackpackLootImport.Add(full,"Full",new[]{Item(999,"Overflow")});},"per-monster limit remains bounded");Check(full.MonsterRules[0].Items.Count==128,"capacity failure leaves existing choices intact");
            Check(BackpackLootImport.MonsterName("https://tibiascape.com/library/monsters/minotaur-mage")=="minotaur mage","existing official URL input resolves to a monster name");
            Reject(delegate{BackpackLootImport.MonsterName("");},"empty monster input rejected");
        }
        public static void SmokeTest(string root)
        {
            int reads=0;
            using(var form=new BackpackLootForm("Dragon",delegate(bool names){reads++;return Sample();},new HashSet<int>())) {
                form.Show();var timeout=System.Diagnostics.Stopwatch.StartNew();while(reads==0 && timeout.ElapsedMilliseconds<3000){Application.DoEvents();System.Threading.Thread.Sleep(10);}Application.DoEvents();
                // Deterministic preview, with no process access or synthetic game input.
                form.Present(Sample());form.SelectFirstForTest();Application.DoEvents();
                using(var image=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(image,new Rectangle(Point.Empty,image.Size));image.Save(Path.Combine(root,"backpack-loot-ui-smoke.png"));}
                var task=form.ConfirmForTest();while(!task.IsCompleted && timeout.ElapsedMilliseconds<5000){Application.DoEvents();System.Threading.Thread.Sleep(10);}task.GetAwaiter().GetResult();
                if(form.Selection==null || form.Selection.Count!=1 || form.Selection[0].Id!=3071)throw new Exception("Backpack selection UI did not return the rechecked item");
            }
            Console.WriteLine("PASS: backpack item picker displays slots/names/counts and confirms by read-only recheck");
            using(var form=new BackpackLootForm("rope/tool",delegate(bool names){return Sample();},new HashSet<int>(),true)) {
                form.Show();var timeout=System.Diagnostics.Stopwatch.StartNew();Application.DoEvents();form.Present(Sample());form.SelectFirstForTest();Application.DoEvents();
                using(var image=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(image,new Rectangle(Point.Empty,image.Size));image.Save(Path.Combine(root,"rope-tool-picker-ui-smoke.png"));}
                var task=form.ConfirmForTest();while(!task.IsCompleted&&timeout.ElapsedMilliseconds<5000){Application.DoEvents();System.Threading.Thread.Sleep(10);}task.GetAwaiter().GetResult();
                if(form.Selection==null||form.Selection.Count!=1||form.Selection[0].Id!=3071)throw new Exception("Rope tool picker did not return exactly one verified item.");
            }
            Console.WriteLine("PASS: rope tool picker confirms one item without moving it or sending game input");
        }
    }
}
