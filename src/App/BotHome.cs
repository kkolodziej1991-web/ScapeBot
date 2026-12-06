using System;
using System.Drawing;
using System.Windows.Forms;
namespace LuaActions {
    internal sealed class BotHome : UserControl {
        readonly Label identity=TextLabel(12,FontStyle.Bold),readiness=TextLabel(10,FontStyle.Regular),activity=TextLabel(9,FontStyle.Regular),protection=TextLabel(9,FontStyle.Regular);
        readonly Button skill;
        readonly FlowLayoutPanel panel;
        readonly ToolTip tips=new ToolTip();
        DebugMapFrame observation;
        public BotHome(Control profileActions,Control inputOptions,Action hunt,Action skillAction,Action pauseAction,Action stopAction,Action huntSetup,Action routeSetup,Action lootSetup,Action skillSetup,Action tools,Control quickSettings=null,Action healingSetup=null) {
            Dock=DockStyle.Fill;Padding=new Padding(8);AutoScroll=true;BackColor=Color.FromArgb(246,248,251);Font=new Font("Segoe UI",9);
            panel=new FlowLayoutPanel {Dock=DockStyle.Top,AutoSize=true,FlowDirection=FlowDirection.TopDown,WrapContents=false,Margin=Padding.Empty};Controls.Add(panel);
            panel.Controls.Add(identity);
            var route=Group("1. Route",profileActions);panel.Controls.Add(route);
            var setup=new FlowLayoutPanel {AutoSize=true,WrapContents=true,Margin=Padding.Empty};
            Add(setup,"Record / edit route",routeSetup);Add(setup,"Healing",healingSetup??huntSetup);Add(setup,"Loot & skin",lootSetup);Add(setup,"Hunt settings",huntSetup);
            panel.Controls.Add(Group("2. Set up",setup));
            panel.Controls.Add(Group("View calibration & input",inputOptions));
            protection.Visible=false;protection.ForeColor=Color.FromArgb(150,53,58);panel.Controls.Add(protection);
            readiness.Padding=new Padding(0,4,0,4);panel.Controls.Add(readiness);
            panel.Controls.Add(activity);
            var other=new FlowLayoutPanel {AutoSize=true,WrapContents=true,Margin=Padding.Empty};
            skill=Add(other,"Start skilling",skillAction);Add(other,"Skilling settings",skillSetup);Add(other,"Gameplay tools",tools);panel.Controls.Add(Group("Other tasks",other));
            if(quickSettings!=null){var toggle=Add(panel,"Show quick hunt settings",delegate{});quickSettings.Visible=false;panel.Controls.Add(quickSettings);toggle.Click+=delegate{quickSettings.Visible=!quickSettings.Visible;toggle.Text=quickSettings.Visible?"Hide quick hunt settings":"Show quick hunt settings";};}
            SizeChanged+=delegate{Fit();};Fit();
        }
        static Label TextLabel(int size,FontStyle style){return new Label {AutoSize=true,Font=new Font("Segoe UI",size,style),Margin=new Padding(0,4,0,5)};}
        static GroupBox Group(string title,Control content){var group=new GroupBox {Text=title,AutoSize=true,Padding=new Padding(9,20,9,9),Margin=new Padding(0,3,0,6)};content.Dock=DockStyle.None;content.AutoSize=true;content.Location=new Point(9,20);var flow=content as FlowLayoutPanel;if(flow!=null)flow.WrapContents=true;group.Controls.Add(content);return group;}
        static Button Add(Control parent,string text,Action action){var button=new Button {Text=text,AutoSize=true,MinimumSize=new Size(90,31),Margin=new Padding(0,2,7,3),FlatStyle=FlatStyle.Flat};button.Click+=delegate{action();};parent.Controls.Add(button);return button;}
        static void Set(Control control,string value){if(control.Text!=value)control.Text=value;}
        void Fit(){int width=Math.Max(280,ClientSize.Width-Padding.Horizontal-22);panel.MaximumSize=new Size(width,0);foreach(Control child in panel.Controls){child.MaximumSize=new Size(width,0);var group=child as GroupBox;if(group!=null){group.MinimumSize=new Size(width,0);group.Width=width;foreach(Control content in group.Controls)content.MaximumSize=new Size(Math.Max(240,width-20),0);}}}
        public void SetReadiness(string reason){Set(readiness,reason);}
        public void RefreshState(string profile,int points,string loot,string state,bool canStart,bool running,bool canPause,bool huntProfile=true,bool paused=false){
            Set(identity,profile+"\n"+points+" route points");skill.Enabled=canStart;
            Set(activity,running&&!paused&&observation!=null?"HP "+observation.Health+"/"+observation.MaxHealth+"  | Mana "+observation.Mana+"  | Waypoint "+observation.RouteIndex+"\n"+(String.IsNullOrEmpty(observation.WaitReason)?observation.Action:observation.WaitReason):state);
            tips.SetToolTip(activity,loot+"\n"+(observation==null?"":observation.SelectedLootBlockedReason));
        }
        public void SetObservation(DebugMapFrame frame){observation=frame;}
        public void SetProtection(string text,bool warning){Set(protection,text);protection.Visible=warning;}
        internal void CheckLayout(){PerformLayout();Fit();foreach(Control child in panel.Controls)if(child.Visible&&child.Right>ClientSize.Width)throw new Exception("Home clips "+child.GetType().Name);}

#if TESTS
internal static void Test(){int routes=0;using(var form=new Form())using(var home=new BotHome(new FlowLayoutPanel(),new FlowLayoutPanel(),delegate{},delegate{},delegate{},delegate{},delegate{},delegate{routes++;},delegate{},delegate{},delegate{})){form.ClientSize=new Size(760,650);form.Controls.Add(home);form.Show();Application.DoEvents();var setup=(GroupBox)home.panel.Controls[2];((Button)setup.Controls[0].Controls[0]).PerformClick();if(routes!=1)throw new Exception("Route setup navigation failed.");home.CheckLayout();form.Close();}Console.WriteLine("PASS: guided Home navigation and layout");}
#endif

        protected override void Dispose(bool disposing){if(disposing)tips.Dispose();base.Dispose(disposing);}
    }
}
