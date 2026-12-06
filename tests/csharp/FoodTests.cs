using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;

namespace LuaActions
{
    public static class FoodTests
    {
        sealed class Fixture : IClientData,IContainerData,IContainerUiData,IItemNameData,IWindowActionSink,IVerifiedClickSink
        {
            public long Time;
            public int FoodCount=3,FoodId=3725,Clicks,UiReads,NameReads,Waited;
            public bool Walking,Blocked,CorpseOnly,Transient,RuneProtected,Consume=true;
            public bool HoverOverlay;
            public string FoodInstance="food-1";
            public Action BeforePress;
            public string Button;
            public ClientInfo Info {get{return new ClientInfo();}}
            public Size ClientSize {get{return new Size(800,600);}}
            public PlayerSnapshot Player(){return new PlayerSnapshot{Name="Fixture",X=100,Y=100,Z=7,Health=100,MaxHealth=100,Walking=Walking};}
            public string ReadValue(long address,string type){throw new NotSupportedException();}
            public Dictionary<int,string> ItemNames(){NameReads++;return new Dictionary<int,string>{{3725,"brown mushroom"},{3577,"meat"},{3147,"ultimate healing rune"}};}
            ContainerSnapshot Bag(bool corpse) {
                return new ContainerSnapshot {Id=corpse ? 3 : 5,Capacity=8,FirstIndex=0,TotalSize=FoodCount>0 ? 1 : 0,ItemId=corpse ? 6301 : 2854,Name=corpse ? "dead wyvern" : "backpack",Instance=corpse ? "corpse-window" : "bag-window",ItemInstance=corpse ? "corpse-root" : "bag-root",Items=FoodCount>0 ? new[]{new ContainerItem{Id=FoodId,Count=FoodCount,Slot=0,Instance=FoodInstance}} : new ContainerItem[0]};
            }
            public ContainerSnapshot[] Containers(){return new[]{Bag(CorpseOnly)};}
            public ContainerUiSnapshot ContainerUi() {
                UiReads++;var c=Bag(CorpseOnly);var w=new ContainerUiWindow{Container=c,IdentityMatched=true,Transient=Transient,Bounds=new Rectangle(500,50,180,180),ContentBounds=new Rectangle(510,90,150,100)};
                for(int i=0;i<8;i++)w.Slots.Add(new ContainerUiSlot{Slot=i,ItemId=i==0 && FoodCount>0 ? FoodId : 0,Count=i==0 ? FoodCount : 0,Bounds=new Rectangle(520+(i%4)*34,100+(i/4)*34,30,30),IdentityMatched=true,Visible=true,Unobstructed=!Blocked});
                var result=new ContainerUiSnapshot{ClientBounds=new Rectangle(0,0,800,600)};result.Windows.Add(w);return result;
            }
            public void Check(){}
            public bool TryCancelWalk(){return true;}
            public void Key(string key,int hold,CancellationToken token){throw new Exception("unexpected key");}
            public void Click(int x,int y,string button,CancellationToken token){throw new Exception("unverified click");}
            public bool CanVerifyClicks {get{return true;}}
            public void ClickVerified(Point point,VerifiedClickKind kind,Action verify,CancellationToken token) {
                token.ThrowIfCancellationRequested();if(RuneProtected)throw new ProtectedRuneInputException("fixture rune slot");if(HoverOverlay)Blocked=true;if(BeforePress!=null)BeforePress();
                try {verify();}catch(InputTargetChangedException){throw;}catch(InvalidOperationException e){throw new InputTargetChangedException(e.Message,e);}
                Clicks++;Button=VerifiedInput.Button(kind);if(kind!=VerifiedClickKind.FoodUse)throw new Exception("wrong click kind");if(Consume && FoodCount>0)FoodCount--;
            }
            public FoodController Controller(List<string> log) {return new FoodController(this,this,delegate{return Time;},log.Add,delegate(ContainerSnapshot c){return c.ItemId==6301;},delegate(int ms,CancellationToken token){Waited+=ms;Time+=ms;});}
        }
        static void Check(bool value,string message){if(!value)throw new Exception(message);Console.WriteLine("PASS: auto food "+message);}
        public static void Run()
        {
            var log=new List<string>();var f=new Fixture();var controller=f.Controller(log);
            Check(!controller.Tick(false,"brown mushroom",60000,true,CancellationToken.None) && f.UiReads==0 && f.NameReads==0,"disabled setting has zero container and catalog reads");
            Check(!controller.Tick(true,"brown mushroom",60000,false,CancellationToken.None) && f.UiReads==0,"unsafe planner moments do no inventory work");
            Check(controller.Tick(true,"brown mushroom",60000,true,CancellationToken.None) && f.Clicks==1 && f.Button=="right" && f.FoodCount==2 && f.Waited==100,"visible own-bag mushroom receives one verified right-click and confirmed consumption");
            int reads=f.UiReads;Check(!controller.Tick(true,"brown mushroom",60000,true,CancellationToken.None) && f.UiReads==reads,"cooldown is a constant-time check without another UI scan");
            f.Time+=60000;Check(controller.Tick(true,"brown mushroom",60000,true,CancellationToken.None) && f.Clicks==2,"configured interval permits the next confirmed meal");

            log.Clear();f=new Fixture{FoodId=3577};controller=f.Controller(log);
            Check(controller.Tick(true,"meat, brown mushroom",10000,true,CancellationToken.None) && f.Clicks==1 && f.FoodCount==2 && log.Exists(delegate(string line){return line.Contains("meat gegessen");}),"ordered food list recognizes and eats looted Troll meat before the mushroom fallback");
            Check(FoodController.ParseNames("meat, brown mushroom, meat").Count==2,"food-name list keeps order and removes duplicates");

            log.Clear();f=new Fixture{Walking=true};controller=f.Controller(log);
            Check(!controller.Tick(true,"brown mushroom",60000,true,CancellationToken.None) && f.Clicks==0,"walking defers food without a click");
            f.Walking=false;f.Time+=250;Check(controller.Tick(true,"brown mushroom",60000,true,CancellationToken.None),"food resumes after movement settles");

            f=new Fixture{CorpseOnly=true};controller=f.Controller(new List<string>());
            Check(!controller.Tick(true,"brown mushroom",60000,true,CancellationToken.None) && f.Clicks==0,"food inside a corpse window is never used");
            f=new Fixture{Transient=true};controller=f.Controller(new List<string>());
            Check(!controller.Tick(true,"brown mushroom",60000,true,CancellationToken.None) && f.Clicks==0,"generic bag inside a transient corpse window is never mistaken for an own backpack");
            f=new Fixture{Blocked=true};controller=f.Controller(new List<string>());
            Check(!controller.Tick(true,"brown mushroom",60000,true,CancellationToken.None) && f.Clicks==0,"covered inventory slot receives no click");
            f=new Fixture{HoverOverlay=true};controller=f.Controller(new List<string>());
            Check(controller.Tick(true,"brown mushroom",60000,true,CancellationToken.None) && f.Clicks==1,"tooltip appearing only after hover does not suppress the verified right-click");
            f=new Fixture{RuneProtected=true};controller=f.Controller(new List<string>());
            Check(!controller.Tick(true,"brown mushroom",60000,true,CancellationToken.None) && f.Clicks==0,"stale rune calibration blocks food safely without ending the controller");

            f=new Fixture();controller=f.Controller(new List<string>());f.BeforePress=delegate{f.FoodInstance="replacement";};
            Check(!controller.Tick(true,"brown mushroom",60000,true,CancellationToken.None) && f.Clicks==0 && f.FoodCount==3,"same-type replacement before mouse-down fails identity recheck");
            f=new Fixture{Consume=false};controller=f.Controller(new List<string>());
            Check(!controller.Tick(true,"brown mushroom",60000,true,CancellationToken.None) && f.Clicks==1 && f.FoodCount==3,"unconfirmed right-click does not claim a meal or start success state");
            Check(VerifiedInput.Button(VerifiedClickKind.FoodUse)=="right" && VerifiedInput.HoldMs(VerifiedClickKind.FoodUse)==100 && !VerifiedInput.IsRune(VerifiedClickKind.FoodUse),"food input is a 100 ms right-click and cannot enter the rune pairing path");
        }
    }
}
