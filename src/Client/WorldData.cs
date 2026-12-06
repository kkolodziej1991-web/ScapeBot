using System;
using System.Collections.Generic;
using System.Text;

namespace LuaActions
{
    public sealed class CreatureSnapshot
    {
        public uint Id;
        public string Name, Kind;
        public int X, Y, Z, HealthPercent;
        public bool Removed;
    }
    public sealed class WorldSnapshot
    {
        public PlayerSnapshot Player;
        public uint TargetId;
        public CreatureSnapshot[] Creatures;
    }
    public interface IWorldData { WorldSnapshot World(); }

    // Creature visibility and terrain must cover the same local rectangle.
    // Otherwise the LOS/path checks reject monsters on the outermost row.
    internal static class WorldReadArea
    {
        internal const int RadiusX=8, RadiusY=6;
        internal static bool Contains(PlayerSnapshot player,int x,int y,int z)
        {
            return x>=0 && x<65535 && y>=0 && y<65535 && z==player.Z &&
                Math.Abs((long)x-player.X)<=RadiusX && Math.Abs((long)y-player.Y)<=RadiusY;
        }
    }

    // All executable-specific offsets stay in the adapter. Hunt.lua has none.
    public sealed partial class ClientData
    {
        const int CreatureTreeRva = 0xEFD840, TargetPointerRva = 0xEFD380;
        long Pointer(long address,[System.Runtime.CompilerServices.CallerMemberName] string context=null) { return BitConverter.ToInt64(ReadClient(address, 8,context), 0); }
        CreatureSnapshot Creature(long address)
        {
            var data = ReadClient(address, 0x180);
            long type = BitConverter.ToInt64(data, 0) - Info.Base;
            string kind;
            switch (profile.OriginalRva(checked((int)type)))
            {
                case 0xB66500: kind = "self"; break;
                case 0xB663C0: kind = "player"; break;
                case 0xB72A60: kind = "monster"; break;
                case 0xB72C38: kind = "npc"; break;
                case 0xB65888: kind = "creature"; break;
                default: throw new InvalidOperationException("Unknown creature type; reconnect or verify client profile.");
            }
            ulong length = BitConverter.ToUInt64(data, 0x58), capacity = BitConverter.ToUInt64(data, 0x60);
            if (length == 0 || length > 64 || capacity < length || capacity > 65535)
                throw new InvalidOperationException("Creature name changed during read.");
            var name = capacity <= 15 ? data : ReadClient(BitConverter.ToInt64(data, 0x48), (int)length);
            var result = new CreatureSnapshot {
                Id = BitConverter.ToUInt32(data, 0x40), Kind = kind,
                Name = new UTF8Encoding(false, true).GetString(name, capacity <= 15 ? 0x48 : 0, (int)length),
                X = BitConverter.ToInt32(data, 0x20), Y = BitConverter.ToInt32(data, 0x24), Z = BitConverter.ToInt16(data, 0x28),
                HealthPercent = data[0x68], Removed = data[0x17e] != 0
            };
            if (result.Id == 0 || result.HealthPercent > 100) throw new InvalidOperationException("Invalid creature data.");
            return result;
        }
        public WorldSnapshot World()
        {
            itemFlags.Clear();
            // Reading is not atomic. Retry changing collections; never report a failed read as an empty battle list.
            Exception last = null;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    var player = Player();
                    long target = Pointer(Info.Base + profile.Rva(TargetPointerRva));
                    var header = ReadClient(Info.Base + profile.Rva(CreatureTreeRva), 16);
                    long head = BitConverter.ToInt64(header, 0), count = BitConverter.ToInt64(header, 8);
                    if (head == 0 || count < 0 || count > 4096) throw new InvalidOperationException("Invalid creature collection.");
                    var pending = new Stack<long>(); var visited = new HashSet<long>(); var creatures = new List<CreatureSnapshot>();
                    pending.Push(Pointer(head + 8));
                    while (pending.Count != 0)
                    {
                        long node = pending.Pop();
                        if (node == head) continue;
                        if (!visited.Add(node) || visited.Count > count) throw new InvalidOperationException("Creature collection changed.");
                        var bytes = ReadClient(node, 56);
                        if (bytes[25] != 0) throw new InvalidOperationException("Invalid creature tree node.");
                        pending.Push(BitConverter.ToInt64(bytes, 0)); pending.Push(BitConverter.ToInt64(bytes, 16));
                        var creature = Creature(BitConverter.ToInt64(bytes, 40));
                        if (creature.Id != BitConverter.ToUInt32(bytes, 32)) throw new InvalidOperationException("Creature identity changed.");
                        // Keep nearby dead entries for confirmed-kill callbacks, but never target removed entries.
                        if (WorldReadArea.Contains(player,creature.X,creature.Y,creature.Z))
                            creatures.Add(creature);
                    }
                    var after = ReadClient(Info.Base + profile.Rva(CreatureTreeRva), 16);
                    if (visited.Count != count || BitConverter.ToInt64(after, 0) != head || BitConverter.ToInt64(after, 8) != count || Pointer(Info.Base + profile.Rva(TargetPointerRva)) != target)
                        throw new InvalidOperationException("World changed during read.");
                    uint targetId = target == 0 ? 0 : Creature(target).Id;
                    var check = Player();
                    if (check.X != player.X || check.Y != player.Y || check.Z != player.Z) continue;
                    return new WorldSnapshot { Player = player, TargetId = targetId, Creatures = creatures.ToArray() };
                }
                catch (InvalidOperationException e) { last = e; }
            }
            throw new InvalidOperationException("Could not read a stable world snapshot: " + (last == null ? "player kept moving" : last.Message), last);
        }
    }
}
