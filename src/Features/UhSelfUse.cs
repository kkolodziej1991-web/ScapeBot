using System;
using System.Threading;
using System.Diagnostics;
using System.Collections.Generic;
namespace LuaActions {
    internal static class UhSelfUse {
        static readonly Dictionary<string,UhBackpackSupply> supplies=new Dictionary<string,UhBackpackSupply>();
        public static void Use(ClientData client,IWindowActionSink sink,Action<string> log,CancellationToken token,bool allowWalking=false,int tilePitch=0,CompanionView calibration=null){
            var elapsed=Stopwatch.StartNew();
            if(ChatTypingGuard.Active(((IGroundUiData)client).GroundUi())){log("UH: ignored while chat is active.");return;}
            var key=client.Info.Pid+":"+client.Player().Name;UhBackpackSupply supply;if(!supplies.TryGetValue(key,out supply)){supply=new UhBackpackSupply();supplies[key]=supply;}
            var guarded=new ChatSafeRuneSink(sink,delegate{return ChatTypingGuard.Active(((IGroundUiData)client).GroundUi());});
            ContainerUiSnapshot ui=null;ContainerUiWindow chosen=null;ContainerUiSlot slot=null;
            for(int depth=0;depth<16;depth++){ui=client.ContainerUi();
            foreach(var window in ui.Windows){if(window.CorpseCandidate||!window.IdentityMatched||window.Container.Name=="alchemy table")continue;foreach(var candidate in window.Slots)if(candidate.ItemId==3160&&candidate.IdentityMatched&&candidate.Visible&&candidate.Unobstructed){var item=Array.Find(window.Container.Items,i=>i.Slot==candidate.Slot);if(item==null)continue;var detail=client.RuneDetails(item);if(detail.Unidentified||detail.Charges<1)continue;chosen=window;slot=candidate;break;}if(slot!=null)break;}
            if(slot!=null)break;if(!supply.OpenNext(client.ContainerUi,guarded,log,token))break;}
            if(slot==null)throw new InvalidOperationException("UH: keep an identified ultimate healing rune visible in an open backpack.");
            supply.Remember(chosen.Container);
            var settings=RuneHealingSettings.Capture(ui,((IGroundUiData)client).GroundUi(),ContainerDragCheck.Centre(slot.Bounds));
            if(allowWalking)settings.CalibrationValidator=delegate(UiWidgetSnapshot root){CompanionCalibration.Validate(calibration,root,sink.ClientSize);};settings.AllowWalking=allowWalking;settings.MovingTilePitch=tilePitch;settings.RuneArmDelayMs=20;

            if(settings.Use(client,guarded,token))log("UH: right-click rune and left-click self sent ("+elapsed.ElapsedMilliseconds+" ms).");else log("UH: use deferred: "+(settings.LastFailure??"player is moving"));
        }
    }
}
