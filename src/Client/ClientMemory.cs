using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace LuaActions
{
    public sealed class ClientInfo
    {
        public int Pid, Size;
        public long Base, Window;
        public string File;
    }
    public sealed class PeImage
    {
        public sealed class Section { public uint Rva, Size, Raw, RawSize; }
        public readonly byte[] Bytes;
        public readonly List<Section> Sections = new List<Section>();
        public readonly ulong PreferredBase;
        public PeImage(string file)
        {
            Bytes = System.IO.File.ReadAllBytes(file);
            int pe = BitConverter.ToInt32(Bytes, 60), opt = pe + 24;
            if (BitConverter.ToUInt32(Bytes, pe) != 0x4550 || BitConverter.ToUInt16(Bytes, pe + 4) != 0x8664 || BitConverter.ToUInt16(Bytes, opt) != 0x20b) throw new InvalidDataException("x64-PE-Datei erwartet.");
            PreferredBase = BitConverter.ToUInt64(Bytes, opt + 24);
            int table = opt + BitConverter.ToUInt16(Bytes, pe + 20), count = BitConverter.ToUInt16(Bytes, pe + 6);
            for (int i = 0; i < count; i++)
            {
                int at = table + i * 40;
                Sections.Add(new Section { Rva = BitConverter.ToUInt32(Bytes, at + 12), Size = BitConverter.ToUInt32(Bytes, at + 8), Raw = BitConverter.ToUInt32(Bytes, at + 20), RawSize = BitConverter.ToUInt32(Bytes, at + 16) });
            }
        }
        public uint Rva(int offset)
        {
            foreach (var s in Sections) if (offset >= s.Raw && offset < s.Raw + s.RawSize) return s.Rva + (uint)offset - s.Raw;
            throw new ArgumentException("Dateiposition ausserhalb der PE-Sektionen.");
        }
        public int Offset(uint rva)
        {
            foreach (var s in Sections) if (rva >= s.Rva && rva < s.Rva + s.RawSize) return (int)(s.Raw + rva - s.Rva);
            throw new ArgumentException("RVA ohne Dateidaten.");
        }
        // MSVC x64 RTTI: type descriptor -> complete object locator -> primary vtable.
        public List<uint> Vtables(string className)
        {
            byte[] name = Encoding.ASCII.GetBytes(".?AV" + className + "@@\0");
            var descriptors = new List<uint>();
            for (int i = 16; i <= Bytes.Length - name.Length; i++)
            {
                if (Bytes[i] != name[0]) continue;
                int j = 1; while (j < name.Length && Bytes[i + j] == name[j]) j++;
                if (j == name.Length) descriptors.Add(Rva(i - 16));
            }
            var locators = new List<uint>();
            for (int i = 0; i < Bytes.Length - 24; i += 4)
                if (BitConverter.ToUInt32(Bytes, i) == 1 && BitConverter.ToUInt32(Bytes, i + 4) == 0 && descriptors.Contains(BitConverter.ToUInt32(Bytes, i + 12)))
                { uint rva = Rva(i); if (BitConverter.ToUInt32(Bytes, i + 20) == rva) locators.Add(rva); }
            var result = new List<uint>();
            for (int i = 0; i < Bytes.Length - 16; i += 8)
            {
                ulong pointer = BitConverter.ToUInt64(Bytes, i);
                if (pointer < PreferredBase || pointer - PreferredBase > UInt32.MaxValue || !locators.Contains((uint)(pointer - PreferredBase))) continue;
                ulong first = BitConverter.ToUInt64(Bytes, i + 8);
                if (first >= PreferredBase && first < PreferredBase + 0x4000000) result.Add(Rva(i + 8));
            }
            return result;
        }
    }
    public sealed class MemoryScan
    {
        public List<long> Objects = new List<long>();
        public long BytesScanned;
        public bool Complete;
    }
    public sealed class ClientMemory : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)] struct REGION
        {
            public IntPtr Address, AllocationBase;
            public uint AllocationProtect;
            public UIntPtr Size;
            public uint State, Protect, Type;
        }
        [DllImport("kernel32.dll", SetLastError = true)] static extern SafeProcessHandle OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool ReadProcessMemory(SafeProcessHandle process, IntPtr address, byte[] data, UIntPtr count, out UIntPtr read);
        [DllImport("kernel32.dll", SetLastError = true)] static extern UIntPtr VirtualQueryEx(SafeProcessHandle process, IntPtr address, out REGION region, UIntPtr size);
        readonly SafeProcessHandle handle;
        public readonly ClientInfo Info;
        public ClientMemory(int pid)
        {
            if (IntPtr.Size != 8) throw new InvalidOperationException("Bitte 64-Bit PowerShell verwenden.");
            using (var process = Process.GetProcessById(pid))
            {
                if (!String.Equals(process.ProcessName, "TibiaScape", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Nur TibiaScape kann verbunden werden.");
                var module = process.MainModule;
                Info = new ClientInfo { Pid = pid, Base = module.BaseAddress.ToInt64(), Size = module.ModuleMemorySize, File = module.FileName, Window = process.MainWindowHandle.ToInt64() };
                handle = OpenProcess(0x410, false, pid);
                if (handle.IsInvalid) { int error = Marshal.GetLastWin32Error(); handle.Dispose(); throw new Win32Exception(error, "Client-Speicherzugriff fehlgeschlagen."); }
            }
        }
        public byte[] Read(long address, int count)
        {
            if (address < 0x10000 || count < 1 || count > 1048576 || address > 0x7fffffffffffL - count) throw new ArgumentOutOfRangeException("address", "Ungueltiger Lesebereich.");
            var data = new byte[count]; UIntPtr read;
            if (!ReadProcessMemory(handle, new IntPtr(address), data, new UIntPtr((uint)count), out read) || read.ToUInt64() != (ulong)count) throw new Win32Exception(Marshal.GetLastWin32Error(), "Client-Speicherbereich nicht vollstaendig lesbar.");
            return data;
        }
        public string ReadValue(long address, string type)
        {
            switch (type)
            {
                case "byte": return Read(address, 1)[0].ToString(CultureInfo.InvariantCulture);
                case "ushort": return BitConverter.ToUInt16(Read(address, 2), 0).ToString(CultureInfo.InvariantCulture);
                case "dword": return BitConverter.ToUInt32(Read(address, 4), 0).ToString(CultureInfo.InvariantCulture);
                case "double": return BitConverter.ToDouble(Read(address, 8), 0).ToString("R", CultureInfo.InvariantCulture);
                case "pointer": return "0x" + BitConverter.ToUInt64(Read(address, 8), 0).ToString("X");
            }
            if (type.StartsWith("char[") && type.EndsWith("]"))
            {
                int length; if (Int32.TryParse(type.Substring(5, type.Length - 6), out length) && length >= 1 && length <= 256)
                { byte[] text = Read(address, length); int end = Array.IndexOf(text, (byte)0); return Encoding.UTF8.GetString(text, 0, end < 0 ? text.Length : end); }
            }
            throw new ArgumentException("Lesetyp: byte, ushort, dword, double, pointer oder char[1..256].");
        }
        public MemoryScan FindObjects(List<uint> vtables, CancellationToken token)
        {
            var result = new MemoryScan(); var targets = new HashSet<ulong>();
            foreach (uint vtable in vtables) targets.Add((ulong)Info.Base + vtable);
            if (targets.Count == 0) { result.Complete = true; return result; }
            long address = 0; var watch = Stopwatch.StartNew();
            while (address < 0x7fffffffffffL && result.BytesScanned < 3L * 1024 * 1024 * 1024 && watch.ElapsedMilliseconds < 25000)
            {
                token.ThrowIfCancellationRequested(); REGION region;
                if (VirtualQueryEx(handle, new IntPtr(address), out region, new UIntPtr((uint)Marshal.SizeOf(typeof(REGION)))) == UIntPtr.Zero) { result.Complete = true; return result; }
                long start = region.Address.ToInt64(), size = (long)region.Size.ToUInt64();
                if (size <= 0 || start > Int64.MaxValue - size || start + size <= address) break;
                address = start + size;
                if (region.State != 0x1000 || region.Type != 0x20000 || (region.Protect & 0x100) != 0 || (region.Protect & 0x66) == 0) continue;
                for (long offset = 0; offset < size; offset += 1048576)
                {
                    token.ThrowIfCancellationRequested();
                    if (result.BytesScanned >= 3L * 1024 * 1024 * 1024 || watch.ElapsedMilliseconds >= 25000) return result;
                    int count = (int)Math.Min(1048576, size - offset); byte[] data;
                    try { data = Read(start + offset, count); } catch (Win32Exception) { continue; }
                    result.BytesScanned += count;
                    for (int i = 0; i <= count - 8; i += 8) if (targets.Contains(BitConverter.ToUInt64(data, i)))
                    { result.Objects.Add(start + offset + i); if (result.Objects.Count >= 32) return result; }
                }
            }
            return result;
        }
        public void Dispose() { handle.Dispose(); }
    }
}
