using System;
using System.Drawing;
using System.Threading;

namespace LuaActions {
    public static class GroundLootInputTests {
        static void Check(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("PASS: "+name);}
        static UiWidgetSnapshot Node(string id,Rectangle bounds){return new UiWidgetSnapshot {Id=id,Bounds=bounds,PaddingBounds=bounds,Visible=true,Enabled=true};}
        internal static UiWidgetSnapshot Scene(){
            var root=Node("root",new Rectangle(0,0,800,600));
            var map=Node("gameMapPanel",new Rectangle(100,50,600,500));map.IsMap=true;map.Address=100;
            root.Children.Add(map);return root;
        }
        static GroundDragCheck Guard(Func<UiWidgetSnapshot> read,Point from){return new GroundDragCheck(read,new Size(800,600),from,new Point(400,300),32);}
        sealed class Sink : IWindowActionSink,IVerifiedGroundDragSink {
            public Action During;public bool Released,Cancelled,Down;
            public Size ClientSize {get{return new Size(800,600);}}
            public void Check(){} public bool TryCancelWalk(){return true;}
            public void Key(string k,int ms,CancellationToken t){throw new Exception("Unexpected key");}
            public void Click(int x,int y,string b,CancellationToken t){throw new Exception("Unexpected click");}
            public bool DragGround(Point from,Point to,GroundDragCheck guard,Func<bool> validate,CancellationToken token){
                return Native.DragGesture(from,to,delegate{},delegate{Down=true;if(During!=null)During();},delegate{Released=true;},delegate{Cancelled=true;},Check,delegate{return guard.Verify() && validate();},token);
            }
        }
        public static void Run(){
            var root=Scene();var guard=Guard(delegate{return root;},new Point(432,300));
            Check(guard.Verify(),"ground drag accepts adjacent map points with a centred calibrated player");
            root.Children.Add(Node("inventory",new Rectangle(416,280,36,36)));
            Check(!guard.Verify(),"ground drag rejects inventory covering the source even inside the game window");
            root=Scene();root.Children.Add(Node("popup",new Rectangle(390,290,20,20)));
            Check(!Guard(delegate{return root;},new Point(432,300)).Verify(),"ground drag rejects an overlay over the destination");
            root=Scene();root.Children[0].IsMap=false;
            Check(!Guard(delegate{return root;},new Point(432,300)).Verify(),"widget name alone cannot authorize a ground drag");
            root=Scene();guard=Guard(delegate{return root;},new Point(432,300));guard.Verify();
            root.Children[0].PaddingBounds.Offset(1,0);
            Check(!guard.Verify(),"map layout changes during a drag cancel the drop");
            root=Scene();
            Check(new GroundDragCheck(delegate{return root;},new Size(800,600),new Point(400,268),new Point(432,268),32,new Point(400,300)).Verify(),"alchemy can move the north table to north-east with a verified player origin");
            Check(!new GroundDragCheck(delegate{return root;},new Size(800,600),new Point(400,268),new Point(464,268),32,new Point(400,300)).Verify(),"alchemy rejects a destination beyond the adjacent player tiles");
            Check(!Guard(delegate{return root;},new Point(750,300)).Verify(),"inventory point outside the map cannot start a ground drag");
            Check(!Guard(delegate{return root;},new Point(433,300)).Verify(),"unmatched tile pitch cannot start a ground drag");
            Check(!new GroundDragCheck(delegate{return root;},new Size(800,600),new Point(182,150),new Point(150,150),32).Verify(),"off-centre player calibration cannot enable corpse dragging");
            var sink=new Sink();guard=Guard(delegate{return root;},new Point(432,300));
            sink.During=delegate{root.Children.Add(Node("inventory",new Rectangle(416,280,36,36)));};
            Check(!sink.DragGround(new Point(432,300),new Point(400,300),guard,delegate{return true;},CancellationToken.None) && sink.Down && sink.Cancelled && sink.Released,"new overlay after mouse-down cancels and releases the ground gesture");
            root=Scene();sink=new Sink();
            var rune=new RuneHealingSettings {RuneX=432,RuneY=300,SelfX=400,SelfY=300,Width=800,Height=600};
            var protectedSink=new RuneGuardSink(sink,delegate{return rune;},delegate{});
            Check(!protectedSink.DragGround(new Point(432,300),new Point(400,300),Guard(delegate{return root;},new Point(432,300)),delegate{return true;},CancellationToken.None) && !sink.Down,"verified ground path retains protected healing-rune exclusion");
            sink=new Sink();var pause=new PauseSession(delegate{return true;},delegate{return false;},delegate{});
            var pausable=new PausableSink(sink,pause);sink.During=pause.RequestPause;
            bool interrupted=false;try{pausable.DragGround(new Point(432,300),new Point(400,300),Guard(delegate{return root;},new Point(432,300)),delegate{return true;},CancellationToken.None);}catch(PauseInterrupted){interrupted=true;}
            Check(interrupted && sink.Cancelled && sink.Released,"pause during verified corpse drag unwinds the held mouse");
        }
    }
}
