using System;
using System.Drawing;
using System.Threading;

namespace LuaActions {
    internal enum VerifiedClickKind { ContainerOpen, ContainerClose, ContainerBack, RuneUse, RuneSelf,RuneSelfMoving, FoodUse, AlchemyStart,TargetAttack,ToolUse,ToolTarget,NpcTrade,MovingLoot,SequenceClick,CoinConvert,FastSequenceClick,MaxSequenceClick }
    internal sealed class InputTargetChangedException : InvalidOperationException {
        public InputTargetChangedException(string message,Exception cause) : base(message,cause) { }
    }

    // An input capability, not a client API. Verification runs once after mouse
    // positioning, immediately before pressing. Never recheck the old container
    // after releasing: a successful open/close intentionally changes that state.
    internal interface IVerifiedClickSink {
        bool CanVerifyClicks { get; }
        void ClickVerified(Point point,VerifiedClickKind kind,Action verifyBeforePress,CancellationToken token);
    }
    internal static class VerifiedInput {
        internal static bool IsRune(VerifiedClickKind kind) {
            return kind==VerifiedClickKind.RuneUse || kind==VerifiedClickKind.RuneSelf||kind==VerifiedClickKind.RuneSelfMoving;
        }
        internal static string Button(VerifiedClickKind kind) {
            switch(kind) {
                case VerifiedClickKind.ContainerOpen: case VerifiedClickKind.RuneUse: case VerifiedClickKind.FoodUse: case VerifiedClickKind.AlchemyStart:case VerifiedClickKind.TargetAttack:case VerifiedClickKind.ToolUse:case VerifiedClickKind.MovingLoot:case VerifiedClickKind.CoinConvert: return "right";
                case VerifiedClickKind.ContainerClose: case VerifiedClickKind.ContainerBack: case VerifiedClickKind.RuneSelf:case VerifiedClickKind.RuneSelfMoving:case VerifiedClickKind.ToolTarget:case VerifiedClickKind.NpcTrade:case VerifiedClickKind.SequenceClick:case VerifiedClickKind.FastSequenceClick:case VerifiedClickKind.MaxSequenceClick: return "left";
                default: throw new ArgumentOutOfRangeException("kind");
            }
        }
        internal static int HoldMs(VerifiedClickKind kind,bool virtualHunt=false) {
            if(virtualHunt && kind==VerifiedClickKind.RuneUse)return 40;
            if(virtualHunt && kind==VerifiedClickKind.RuneSelf)return 35;
            return kind==VerifiedClickKind.MovingLoot||kind==VerifiedClickKind.MaxSequenceClick?0:kind==VerifiedClickKind.FastSequenceClick?8:kind==VerifiedClickKind.RuneSelfMoving ? 10 : kind==VerifiedClickKind.FoodUse ? 100 : Button(kind)=="right" ? 75 : kind==VerifiedClickKind.RuneSelf ? 50 : 25;
        }
        internal static bool UsesLootTiming(VerifiedClickKind kind) {
            return kind==VerifiedClickKind.ContainerOpen||kind==VerifiedClickKind.ContainerClose||kind==VerifiedClickKind.ContainerBack||kind==VerifiedClickKind.SequenceClick||kind==VerifiedClickKind.CoinConvert;
        }
        internal static bool Available(IActionSink sink) {
            var verified=sink as IVerifiedClickSink;return verified!=null && verified.CanVerifyClicks;
        }
        internal static void Send(IActionSink sink,Point point,VerifiedClickKind kind,Action verify,CancellationToken token) {
            if(verify==null)throw new ArgumentNullException("verify");
            token.ThrowIfCancellationRequested();
            var verified=sink as IVerifiedClickSink;
            if(verified==null || !verified.CanVerifyClicks)throw new InvalidOperationException("Verified mouse input is unavailable for this backend.");
            verified.ClickVerified(point,kind,verify,token);
        }
    }
}
