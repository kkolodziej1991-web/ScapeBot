using System;
namespace LuaActions {
    internal static class ClientSelection {
        public static void Require(GameChoice selected,int actualPid,string actualCharacter) {
            if(selected==null||selected.Pid!=actualPid)throw new InvalidOperationException("The selected game process changed. Refresh the Client list and choose the intended character.");
            if(!String.IsNullOrEmpty(selected.CharacterName)&&!String.Equals(selected.CharacterName,actualCharacter,StringComparison.Ordinal))throw new InvalidOperationException("The character in this client changed from "+selected.CharacterName+" to "+actualCharacter+". Refresh the Client list before starting.");
        }
    }
}
