using System;
using System.Collections.Generic;
using System.Threading;
using System.IO;

namespace LuaActions {
    public static class ObservationTests {
        sealed class SerialReader : IClientData,IWorldData,IMapData {
            readonly ClientData source;
            public SerialReader(ClientData source){this.source=source;}
            public ClientInfo Info {get{return source.Info;}}
            public PlayerSnapshot Player(){return source.Player();}
            public WorldSnapshot World(){return source.World();}
            public TileSnapshot Tile(int x,int y,int z){return source.Tile(x,y,z);}
            public string ReadValue(long address,string kind){return source.ReadValue(address,kind);}
        }
        public static void Benchmark(string root,int pid) {
            if(pid<=0)throw new ArgumentException("Select a running client with -ClientPid.");
            using(var client=new ClientData(pid)) {
                string script=File.ReadAllText(Path.Combine(root,"scripts","world-benchmark.lua"));
                var serial=new Runner(new DataOnlySink(),Console.WriteLine,new CaveConfig(),new SerialReader(client));
                var batch=new Runner(new DataOnlySink(),Console.WriteLine,new CaveConfig(),client);
                serial.Run("World.state()",CancellationToken.None);batch.Run("World.state()",CancellationToken.None);
                // Repeat in reverse order to expose simple warmup/order effects.
                foreach(bool reverse in new[]{false,true}) {
                    Console.WriteLine("Read-only observation comparison; order="+(reverse?"batch then serial":"serial then batch"));
                    if(reverse){Console.WriteLine("Batched map reader:");batch.Run(script,CancellationToken.None);Console.WriteLine("Serial per-tile reader:");serial.Run(script,CancellationToken.None);}
                    else {Console.WriteLine("Serial per-tile reader:");serial.Run(script,CancellationToken.None);Console.WriteLine("Batched map reader:");batch.Run(script,CancellationToken.None);}
                }
            }
        }
        static void Check(bool ok,string message){if(!ok)throw new Exception(message);Console.WriteLine("PASS: observation "+message);}
        public static void Run() {
            int reads=0;
            Func<int,long> resolve=key=>{reads++;return key*16L+4096;};
            var blocks=new MapBlockObservation(resolve);var keys=new HashSet<int>();int tiles=0;
            for(int y=94;y<=106;y++)for(int x=92;x<=108;x++) {
                int key=(y/32)*2048+x/32;keys.Add(key);tiles++;
                CheckNode(blocks.Node(x,y),key*16L+4096);
            }
            blocks.Validate();
            Check(tiles==221&&keys.Count==4&&reads==8,"221-tile view resolves four blocks once and revalidates each once (8 lookups)");
            long current=100;blocks=new MapBlockObservation(key=>current);
            blocks.Node(100,100);current=200;bool failed=false;
            try{blocks.Validate();}catch(InvalidOperationException){failed=true;}
            Check(failed,"a replaced block invalidates the observation");
            current=0;blocks=new MapBlockObservation(key=>current);Check(blocks.Node(100,100)==0,"missing blocks remain unknown");current=200;failed=false;
            try{blocks.Validate();}catch(InvalidOperationException){failed=true;}
            Check(failed,"a block appearing during scanning invalidates the observation");
            current=200;blocks=new MapBlockObservation(key=>current);blocks.Node(100,100);current=0;failed=false;
            try{blocks.Validate();}catch(InvalidOperationException){failed=true;}
            Check(failed,"a disappearing block invalidates the observation");
            reads=0;blocks=new MapBlockObservation(resolve);blocks.Node(100,100);blocks.Validate();
            blocks=new MapBlockObservation(resolve);blocks.Node(100,100);blocks.Validate();
            Check(reads==4,"successive observations never reuse cached block addresses");
        }
        static void CheckNode(long actual,long expected){if(actual!=expected)throw new Exception("Block lookup differs from uncached lookup.");}
    }
}
