using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace LuaActions
{
    public sealed class PlayerSnapshot
    {
        public string Name;
        public int X, Y, Z;
        public double Health, MaxHealth, Mana, MaxMana;
        public bool Walking;
        public int WalkOffsetX,WalkOffsetY,WalkDirection;public bool HasWalkOffset;
    }
    public interface IClientData
    {
        ClientInfo Info { get; }
        PlayerSnapshot Player();
        string ReadValue(long address, string type);
    }
    public sealed partial class ClientData : IClientData, IWorldData, IDisposable
    {
        public const string SupportedHash = "D31ACF127C35733974D99B071D0584AF999131ED01FE4F64C88E730D32868802";
        public const int PlayerPointerRva = 0xEFD370, PlayerVtableRva = 0xB66500;
        readonly ClientMemory memory;
        readonly ClientProfile profile;
        readonly string expectedName;
        byte[] ReadClient(long address,int count,[System.Runtime.CompilerServices.CallerMemberName] string context=null)
        { return ReadForAdapter(memory.Read,address,count,context); }
        internal static byte[] ReadForAdapter(Func<long,int,byte[]> read,long address,int count,string context)
        {
            try { return read(address,count); }
            catch (ArgumentOutOfRangeException e) {
                if (e.ParamName!="address" && e.ParamName!="count") throw;
                throw ReadFailure(context,address,count,e);
            }
            catch (System.ComponentModel.Win32Exception e) { throw ReadFailure(context,address,count,e); }
        }
        static InvalidOperationException ReadFailure(string context,long address,int count,Exception error)
        {
            return new InvalidOperationException("Client-Daten " + context + ": Lesebereich 0x" + address.ToString("X") + " (" + count + " Bytes) nicht lesbar; Objekt geaendert oder Datenprofil unpassend. " + error.Message,error);
        }
        internal static T ReadSnapshot<T>(Func<T> read,string context)
        {
            Exception last=null;
            for (int attempt=0; attempt<3; attempt++) {
                try { return read(); }
                catch (InvalidOperationException e) { last=e; }
                // Retry the complete read, never an old address or partial result.
                if (attempt<2) Thread.Yield();
            }
            throw new InvalidOperationException(context + ": unstable after 3 read attempts. " + last.Message,last);
        }
        public ClientInfo Info { get { return memory.Info; } }
        public ClientData(int pid)
        {
            memory = new ClientMemory(pid);
            try
            {
                profile = ClientProfile.Load(memory.Info.File,Info.Size);
                expectedName = Player().Name;
            }
            catch { memory.Dispose(); throw; }
        }
        internal static PlayerSnapshot Decode(byte[] image, string name)
        {
            if (image.Length < 0x708) throw new ArgumentException("Spielerstruktur unvollstaendig.");
            var player = new PlayerSnapshot
            {
                Name = name,
                X = BitConverter.ToInt32(image, 0x20), Y = BitConverter.ToInt32(image, 0x24), Z = BitConverter.ToInt16(image, 0x28),
                Health = BitConverter.ToDouble(image, 0x6c0), MaxHealth = BitConverter.ToDouble(image, 0x6c8),
                Mana = BitConverter.ToDouble(image, 0x6f8), MaxMana = BitConverter.ToDouble(image, 0x700),
                Walking = image[0x2f8] != 0,
                // Signed native-pixel camera offsets, observed through prewalk and tile transitions.
                WalkOffsetX=BitConverter.ToInt32(image,0x330),WalkOffsetY=BitConverter.ToInt32(image,0x334),WalkDirection=BitConverter.ToInt32(image,0x340),HasWalkOffset=true
            };
            if (String.IsNullOrWhiteSpace(name) || name.Length > 64 || player.X < 0 || player.X >= 65535 || player.Y < 0 || player.Y >= 65535 || player.Z < 0 || player.Z > 15)
                throw new InvalidOperationException("Invalid player data or character logged out.");
            foreach (char c in name) if (Char.IsControl(c)) throw new InvalidOperationException("Invalid player name.");
            ValidateStat(player.Health, player.MaxHealth, "HP"); ValidateStat(player.Mana, player.MaxMana, "Mana");
            return player;
        }
        static void ValidateStat(double current, double max, string stat)
        {
            if (Double.IsNaN(current) || Double.IsInfinity(current) || Double.IsNaN(max) || Double.IsInfinity(max) || max < 0 || max > 100000000 || current < 0 || current > max)
                throw new InvalidOperationException(stat + "-Werte nicht plausibel; Datenprofil pruefen.");
        }
        public PlayerSnapshot Player()
        { return ReadSnapshot(ReadPlayer,"Spielerdaten"); }
        PlayerSnapshot ReadPlayer()
        {
            for (int attempt = 0; attempt < 3; attempt++)
            {
                long pointer = BitConverter.ToInt64(ReadClient(Info.Base + profile.Rva(PlayerPointerRva), 8), 0);
                if (pointer == 0) throw new InvalidOperationException("Kein eingeloggter Spieler im Client.");
                byte[] data = ReadClient(pointer, 0x708);
                if (BitConverter.ToInt64(data, 0) != Info.Base + profile.Rva(PlayerVtableRva)) throw new InvalidOperationException("Spielerobjekt passt nicht zum Client-Profil.");
                ulong length = BitConverter.ToUInt64(data, 0x58), capacity = BitConverter.ToUInt64(data, 0x60);
                if (length == 0 || length > 64 || capacity < length || capacity > 65535) throw new InvalidOperationException("Spielername noch nicht verfuegbar.");
                byte[] name = capacity <= 15 ? data : ReadClient(BitConverter.ToInt64(data, 0x48), (int)length);
                string text = new UTF8Encoding(false, true).GetString(name, capacity <= 15 ? 0x48 : 0, (int)length);
                if (BitConverter.ToInt64(ReadClient(Info.Base + profile.Rva(PlayerPointerRva), 8), 0) != pointer) continue;
                var player = Decode(data, text);
                if (expectedName != null && !String.Equals(expectedName, player.Name, StringComparison.Ordinal)) throw new InvalidOperationException("Charakter gewechselt; bitte neu verbinden.");
                return player;
            }
            throw new InvalidOperationException("Spielerobjekt wechselt; bitte erneut versuchen.");
        }
        public string ReadValue(long address, string type) { return memory.ReadValue(address, type); }
        public void Dispose() { memory.Dispose(); }
    }
    // This run mode is for real data queries. It cannot issue gameplay inputs.
    public sealed class DataOnlySink : IActionSink
    {
        public void Check() { }
        public void Key(string key, int holdMs, CancellationToken token) { throw new InvalidOperationException("DATEN-Modus: keine Spieleingaben. Fuer Eingaben LIVE verwenden."); }
        public void Click(int x, int y, string button, CancellationToken token) { throw new InvalidOperationException("DATEN-Modus: keine Spieleingaben. Fuer Eingaben LIVE verwenden."); }
    }
}
