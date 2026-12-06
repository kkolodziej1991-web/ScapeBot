using System;
namespace LuaActions {
    internal sealed class ChatSafeRuneSink : IWindowActionSink,IVerifiedClickSink {
        readonly IWindowActionSink inner;readonly Func<bool> chat;
        public ChatSafeRuneSink(IWindowActionSink inner,Func<bool> chat){this.inner=inner;this.chat=chat;}
        public System.Drawing.Size ClientSize {get{return inner.ClientSize;}}public void Check(){inner.Check();}public bool TryCancelWalk(){return !chat()&&inner.TryCancelWalk();}
        public void Key(string key,int hold,System.Threading.CancellationToken token){inner.Key(key,hold,token);}public void Click(int x,int y,string button,System.Threading.CancellationToken token){throw new InvalidOperationException("UH requires verified rune clicks.");}
        public bool CanVerifyClicks {get{return VerifiedInput.Available(inner);}}
        public void ClickVerified(System.Drawing.Point point,VerifiedClickKind kind,Action verify,System.Threading.CancellationToken token){VerifiedInput.Send(inner,point,kind,delegate{if(chat())throw new InputTargetChangedException("UH blocked: chat became active.",null);verify();},token);}
    }
    internal static class ChatTypingGuard {
        public static bool Active(UiWidgetSnapshot root){bool found=false,active=false;Walk(root,ref found,ref active);return !found||active;}
        static void Walk(UiWidgetSnapshot node,ref bool found,ref bool active){if(node==null)return;if(node.Id=="consoleTextEdit"||node.Id=="chatTextEdit"||node.Id=="chatInput"){found=true;active|=node.Visible&&node.Enabled;}foreach(var child in node.Children)Walk(child,ref found,ref active);}

#if TESTS
internal static void Test(){var root=new UiWidgetSnapshot();var input=new UiWidgetSnapshot {Id="consoleTextEdit",Visible=false,Enabled=true};root.Children.Add(input);if(Active(root))throw new Exception("Hidden console input must allow UH.");input.Visible=true;if(!Active(root))throw new Exception("Visible enabled chat must suppress UH.");root.Children.Clear();if(!Active(root))throw new Exception("Unknown chat UI state must suppress UH rather than guess.");var fixture=new ContainerInputTests.Fixture();bool chatting=false;fixture.BeforeClickPress=delegate{chatting=true;};var guard=new ChatSafeRuneSink(fixture,delegate{return chatting;});bool rejected=false;try{VerifiedInput.Send(guard,new System.Drawing.Point(410,110),VerifiedClickKind.RuneUse,delegate{},System.Threading.CancellationToken.None);}catch(InputTargetChangedException){rejected=true;}if(!rejected||fixture.ClickPresses!=0||guard.TryCancelWalk())throw new Exception("Chat opened during positioning must block the UH press and suppress Escape cleanup while typing.");}
#endif

    }
}
