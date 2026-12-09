using System;
using System.Collections.Generic;
using System.Threading;

namespace LuaActions
{
    public static class ClientDataTests
    {
        static int passed;
        static void Assert(bool value, string name) { if (!value) throw new Exception("FAIL: " + name); passed++; Console.WriteLine("PASS: " + name); }
        static void Put(byte[] data, int offset, byte[] value) { Array.Copy(value, 0, data, offset, value.Length); }
        sealed class Fake : IClientData
        {
            public ClientInfo Info { get { return new ClientInfo { Pid = 17, Base = 0x140000000, Size = 10000 }; } }
            public int Count;
            public PlayerSnapshot Player() { Count++; return new PlayerSnapshot { Name = "Example", X = 32001, Y = 32002, Z = 7, Health = 123, MaxHealth = 245, Mana = 234, MaxMana = 395 }; }
            public string ReadValue(long address, string type) { if (address != Info.Base || type != "char[2]") throw new Exception("Wrong memory address or type"); return "MZ"; }
        }
        public static void Run()
        {
            passed = 0;
            var bytes = new byte[0x708];
            Put(bytes, 0x20, BitConverter.GetBytes(63177)); Put(bytes, 0x24, BitConverter.GetBytes(31810));
            bytes[0x28] = 6; bytes[0x2a] = 0xf4; bytes[0x2b] = 0x7f;
            Put(bytes, 0x6c0, BitConverter.GetBytes(245.0)); Put(bytes, 0x6c8, BitConverter.GetBytes(245.0));
            Put(bytes, 0x6f8, BitConverter.GetBytes(280.0)); Put(bytes, 0x700, BitConverter.GetBytes(395.0));
            var player = ClientData.Decode(bytes, "Runara");
            Assert(player.Z == 6 && player.X == 63177 && player.Y == 31810, "position uses 16-bit floor, ignores struct padding");
            Assert(player.Health == 245 && player.Mana == 280 && player.MaxMana == 395, "current and maximum mana mapped separately");
            int uiReads=0,uiChecks=0,uiWaits=0;long uiNow=0;
            var afterLevel=UiSnapshotRecovery.Read(delegate {
                return ClientData.ReadSnapshot(delegate {
                    uiReads++;
                    if(uiReads<=4)throw new UiSnapshotChangedException("Client UI changed during the snapshot; read again.");
                    var leveled=(byte[])bytes.Clone();
                    Put(leveled,0x6c0,BitConverter.GetBytes(260.0));Put(leveled,0x6c8,BitConverter.GetBytes(260.0));
                    Put(leveled,0x6f8,BitConverter.GetBytes(400.0));Put(leveled,0x700,BitConverter.GetBytes(400.0));
                    return ClientData.Decode(leveled,"Runara");
                },"Game map UI");
            },delegate{uiChecks++;},CancellationToken.None,delegate{return uiNow;},delegate(int ms){uiWaits++;uiNow+=ms;});
            Assert(uiReads==5 && uiChecks==2 && uiWaits==1 && afterLevel.Health==260 && afterLevel.MaxHealth==260 && afterLevel.Mana==400 && afterLevel.MaxMana==400,
                "level-up UI changes beyond three immediate reads recover with fresh increased HP/mana values");
            uiReads=0;bool uiRejected=false;
            try{UiSnapshotRecovery.Read<int>(delegate{uiReads++;throw new InvalidOperationException("Invalid HP data");},delegate{},CancellationToken.None);}
            catch(InvalidOperationException){uiRejected=true;}
            Assert(uiRejected && uiReads==1,"UI recovery never retries invalid stats or profile errors");
            uiNow=0;uiReads=0;uiRejected=false;
            try{UiSnapshotRecovery.Read<int>(delegate{uiReads++;throw new UiSnapshotChangedException("UI moving");},delegate{},CancellationToken.None,
                delegate{return uiNow;},delegate(int ms){uiNow+=ms;});}
            catch(UiSnapshotChangedException){uiRejected=true;}
            Assert(uiRejected && uiNow==1500 && uiReads==61,"persistently unstable UI has a bounded recovery deadline");
            using(var uiCancel=new CancellationTokenSource()) {
                uiReads=0;uiRejected=false;
                try{UiSnapshotRecovery.Read<int>(delegate{uiReads++;throw new UiSnapshotChangedException("UI moving");},delegate{},uiCancel.Token,
                    delegate{return 0L;},delegate(int ms){uiCancel.Cancel();});}
                catch(OperationCanceledException){uiRejected=true;}
                Assert(uiRejected && uiReads==1,"Stop cancels UI recovery before another read or action");
            }
            Put(bytes, 0x6c0, BitConverter.GetBytes(Double.NaN)); bool rejected = false;
            try { ClientData.Decode(bytes, "Runara"); } catch (InvalidOperationException) { rejected = true; }
            Assert(rejected, "invalid player stats fail explicitly");
            Put(bytes, 0x6c0, BitConverter.GetBytes(300.0)); rejected = false;
            try { ClientData.Decode(bytes, "Runara"); } catch (InvalidOperationException) { rejected = true; }
            Assert(rejected, "HP above maximum rejected");
            var fake = new Fake(); var logs = new List<string>();
            new Runner(new DataOnlySink(), logs.Add, new CaveConfig(), fake).Run("local p=Self.Position(); bot.log(p.x..','..p.y..','..p.z); bot.log(Self.Name()); bot.log(Self.Health()); bot.log(Self.MaxHealth()); bot.log(Self.Mana()); bot.log(Self.MaxMana()); local s=Self.State(); bot.log(s.name..':'..s.health); local c=Rifbot.getClientInfo(); bot.log(c.pid); bot.log(Rifbot.MemoryRead(c.base,'char[2]'))", CancellationToken.None);
            Assert(String.Join("|", logs.ToArray()) == "32001,32002,7|Example|123|245|234|395|Example:123|17|MZ", "Lua Self and Rifbot data API values and returns");
            Assert(fake.Count == 7, "player requests read fresh data");
            logs.Clear(); new Runner(new DataOnlySink(), logs.Add, new CaveConfig(), fake).Run("bot.log(Rifbot.MemoryRead('0x140000000','char[2]'))", CancellationToken.None);
            Assert(logs.Count == 1 && logs[0] == "MZ", "hex memory address in Lua");
            rejected = false; try { new Runner(new PreviewSink(), delegate { }).Run("Self.Health()", CancellationToken.None); } catch (InvalidOperationException) { rejected = true; }
            Assert(rejected, "preview never invents client data");
            rejected = false; try { new Runner(new DataOnlySink(), delegate { }, new CaveConfig(), fake).Run("bot.key('SPACE')", CancellationToken.None); } catch (InvalidOperationException) { rejected = true; }
            Assert(rejected, "data-only mode rejects input");
            rejected = false; try { new Runner(new DataOnlySink(), delegate { }, new CaveConfig(), fake).Run("Rifbot.MemoryRead(0/0)", CancellationToken.None); } catch (ArgumentException) { rejected = true; }
            Assert(rejected, "invalid Lua address rejected");
            int reads=0, attempts=0;
            var recovered=ClientData.ReadSnapshot(delegate {
                attempts++;
                long address=attempts==1 ? 0 : 0x20000;
                return ClientData.ReadForAdapter(delegate(long a,int n) { reads++; if (a==0) throw new ArgumentOutOfRangeException("address","Ungueltiger Lesebereich."); return new byte[n]; },address,8,"Tile item");
            },"Tile 100,100,7");
            Assert(attempts==2 && reads==2 && recovered.Length==8,"invalid pointer retries the complete snapshot and reads its new address");
            attempts=0; rejected=false;
            try { ClientData.ReadSnapshot(delegate {
                attempts++;
                return ClientData.ReadForAdapter(delegate(long a,int n) { throw new ArgumentOutOfRangeException("address","Ungueltiger Lesebereich."); },0,72,"Tile item");
            },"Tile 100,100,7"); }
            catch (InvalidOperationException e) { rejected=e.Message.Contains("Tile 100,100,7") && e.Message.Contains("Tile item") && e.Message.Contains("0x0") && e.Message.Contains("72 Bytes"); }
            Assert(rejected && attempts==3,"persistent invalid pointers stop after three reads with tile, address and size context");
            attempts=0; rejected=false;
            try { ClientData.ReadSnapshot(delegate {
                attempts++;
                return ClientData.ReadForAdapter(delegate(long a,int n) { throw new System.ComponentModel.Win32Exception(299,"Partial copy"); },0x30000,8,"Creature");
            },"World"); }
            catch (InvalidOperationException e) { rejected=e.Message.Contains("Creature") && e.Message.Contains("0x30000"); }
            Assert(rejected && attempts==3,"unreadable process memory follows the same bounded snapshot retry");
            attempts=0; rejected=false;
            try { ClientData.ReadSnapshot<byte[]>(delegate { attempts++; throw new OperationCanceledException(); },"Cancelled"); }
            catch (OperationCanceledException) { rejected=true; }
            Assert(rejected && attempts==1,"snapshot retries never swallow cancellation");
            attempts=0; rejected=false;
            try { ClientData.ReadSnapshot(delegate {
                attempts++;
                return ClientData.ReadForAdapter(delegate(long a,int n) { throw new ArgumentOutOfRangeException("index"); },0x30000,8,"Other");
            },"Other"); }
            catch (ArgumentOutOfRangeException) { rejected=true; }
            Assert(rejected && attempts==1,"unrelated argument errors are not misclassified as changing client memory");
            Console.WriteLine(passed + " client-data tests passed; fake memory only.");
        }
    }
}
