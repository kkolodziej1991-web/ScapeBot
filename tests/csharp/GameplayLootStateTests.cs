using System;
using System.IO;
using MoonSharp.Interpreter;
namespace LuaActions {
    internal static class GameplayLootStateTests {
        internal static void Test(string root){
            CorpseHighlight.Test();var script=new Script();script.DoString(File.ReadAllText(Path.Combine(root,"lib","GameplayLoot.lua")));
            script.DoString(@"
local function body(id,instance,state) return {id=id,instance=instance,corpse=true,container=true,lootState=state or 'unlooted'} end
local function world(items,creatures) return {player={x=100,y=100,z=7,walking=false},targetId=1,creatures=creatures or {},tiles={{x=101,y=100,z=7,items=items}}} end
local s=GameplayLoot.session()
local w=world({body(4249,'unopened'),body(4249,'cleared','looted')})
assert(not GameplayLoot.observe(s,w,0,7,1000))
assert(not GameplayLoot.observe(s,w,999,7,1000))
assert(GameplayLoot.observe(s,w,1000,7,1000))
assert(#s.queue==1 and GameplayLoot.choose(s,w,1000).instance=='unopened','cleared client markers must be skipped')
GameplayLoot.complete(s,s.queue[1],1000)
w=world({body(4249,'refreshed')})
GameplayLoot.observe(s,w,10000,7,1000)
assert(#s.queue==1 and GameplayLoot.choose(s,w,10000)==nil,'completed corpses must survive late native object refresh')
w=world({body(3987,'decayed')})
GameplayLoot.observe(s,w,20000,7,1000)
assert(#s.queue==1 and s.queue[1].id==3987 and s.queue[1].done,'decay must retain processed state')
local mob={id=1,kind='monster',name='Troll',x=101,y=100,z=7,healthPercent=100,removed=false}
GameplayLoot.observe(s,world({body(3987,'decayed')},{mob}),21000,7,1000)
w=world({body(3987,'new-kill')})
GameplayLoot.observe(s,w,21200,7,1000)
assert(#s.queue==2 and not s.queue[2].done,'a new kill at the same position must not inherit completed state')
assert(not GameplayLoot.observe(s,w,22199,7,1000) and GameplayLoot.observe(s,w,22200,7,1000),'combat must restart the quiet interval')
local distant=world({body(4249,'far')});distant.tiles[1].x=103
local t=GameplayLoot.session();GameplayLoot.observe(t,distant,0,7,0)
assert(#t.queue==0 and GameplayLoot.choose(t,distant,0)==nil,'the stationary looter must never enqueue distant corpses')
w.player.walking=true;assert(GameplayLoot.choose(s,w,30000)==nil,'manual walking must block corpse input')
local npc={id=2,kind='npc',x=100,y=100,z=7,healthPercent=100,removed=false}
assert(GameplayLoot.observe(GameplayLoot.session(),world({}, {npc}),0,7,0),'NPCs must not block the monster radius')
local statusWorld=world({},{{id=3,kind='monster',name='Troll',x=103,y=103,z=7,healthPercent=100}})
local statusState=GameplayLoot.session();statusState.quietSince=0
assert(GameplayLoot.observe(GameplayLoot.session(),statusWorld,0,0,300000),'radius zero must allow combat looting without the quiet timer')
assert(not GameplayLoot.status(statusState,statusWorld,0,0,300000,''):find('Waiting:'),'combat mode must not display a monster or quiet-time block')
assert(GameplayLoot.status(statusState,statusWorld,1000,3,0,''):find('nearest Troll at 3 tiles'),'diagonal radius must show the actual blocking distance')
statusWorld.creatures[1].x=104
assert(not GameplayLoot.status(statusState,statusWorld,1000,3,0,''):find('monster%(s%)'),'a monster outside radius 3 cannot be reported as the blocker')
local ticks,loots,cancels=0,0,0;local runWorld=world({body(4249,'smooth-body')});runWorld.player.health=200;runWorld.player.maxHealth=200
World={checkpoint=function() return false end,gameplayLootReady=function() return '' end,now=function() return ticks*100 end,cancelLoot=function() cancels=cancels+1;return true end}
World.state=function() ticks=ticks+1;runWorld.player.walking=ticks==2;return runWorld end
World.loot=function() loots=loots+1;return loots==1 and 'pending' or 'complete' end
bot={log=function() end,wait=function(ms) assert(ms==100);if ticks>=4 then error('fixture finished') end end}
local ok=pcall(function() GameplayLoot.run({view={}},3,0) end)
assert(not ok and loots==2 and cancels==0,'brief manual movement within reach must retain and resume the corpse instead of cancelling it')
ticks,loots,cancels=0,0,0;runWorld=world({body(4249,'blocked'),body(4249,'other')});runWorld.player.health=200;runWorld.player.maxHealth=200
World.state=function() ticks=ticks+1;return runWorld end
World.loot=function(c) loots=loots+1;if ticks==1 then assert(c.instance=='blocked');return 'deferred' end;assert(ticks==2 and c.instance=='other','one deferred corpse must not impose a global five-second delay');return 'complete' end
bot.wait=function() if ticks>=3 then error('fixture finished') end end
pcall(function() GameplayLoot.run({view={}},3,0) end);assert(loots==2)
ticks,loots,cancels=0,0,0;runWorld=world({body(4249,'key-body')});runWorld.player.health=200;runWorld.player.maxHealth=200
World.state=function() ticks=ticks+1;return runWorld end
World.looterControl=function() return {manualOnly=true,suspended=false,sequence=ticks>=3 and 1 or 0,hotkey='F11'} end
World.loot=function() assert(ticks==3,'test mode must not loot before its key press');loots=loots+1;return 'complete' end
bot.wait=function() if ticks>=6 then error('fixture finished') end end
pcall(function() GameplayLoot.run({view={}},0,0) end);assert(loots==1,'one key press must perform one nearby loot pass only')
ticks,loots,cancels=0,0,0;runWorld=world({body(4249,'interrupted')});runWorld.player.health=200;runWorld.player.maxHealth=200
World.looterControl=function() return {manualOnly=false,suspended=ticks>=2 and ticks<5,sequence=ticks>=5 and 1 or 0,hotkey='F11'} end
World.loot=function() loots=loots+1;if loots==1 then return 'manual-control' end;assert(ticks==5,'manual takeover must require the resume key');return 'complete' end
bot.wait=function() if ticks>=7 then error('fixture finished') end end
pcall(function() GameplayLoot.run({view={}},0,0) end);assert(loots==2 and cancels==0,'takeover must retain the owned transaction and resume without a full pause')
");
            var corpse=new Table(script);corpse.Set("monsterRadius",DynValue.NewNumber(3));var world=new WorldSnapshot {Player=new PlayerSnapshot {X=100,Y=100,Z=7},Creatures=new[]{new CreatureSnapshot {Kind="monster",X=103,Y=100,Z=7,HealthPercent=100}}};
            if(!Runner.GameplayCorpseThreat(world,corpse))throw new Exception("A monster entering the configured radius must cancel stationary corpse input.");world.Creatures[0].X=104;if(Runner.GameplayCorpseThreat(world,corpse))throw new Exception("Monsters outside the configured radius must not block the looter.");
            corpse.Set("monsterRadius",DynValue.NewNumber(0));world.Creatures[0].X=100;if(Runner.GameplayCorpseThreat(world,corpse))throw new Exception("Radius zero must disable the input-time monster gate.");
        }
    }
}
