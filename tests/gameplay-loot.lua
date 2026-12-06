local function world()
 return {player={x=100,y=100,z=7,walking=false,health=200,maxHealth=200},targetId=9,tiles={},creatures={{id=9,name='Infernal Necromancer',kind='monster',healthPercent=100,x=101,y=100,z=7}}}
end
local w=world();local s=GameplayLoot.session()
assert(not GameplayLoot.observe(s,w,0,7,1000),'living monster blocks looting')
w.creatures={};w.tiles={{x=101,y=100,z=7,items={{id=18174,instance='fresh',container=true}}}}
assert(not GameplayLoot.observe(s,w,100,7,1000),'quiet delay must elapse')
assert(#s.queue==1 and s.queue[1].targetName=='Infernal Necromancer','new corpse preserves exact monster name')
assert(GameplayLoot.observe(s,w,1100,7,1000));assert(#s.queue==1,'corpse not queued repeatedly')
assert(GameplayLoot.choose(s,w,1100)==s.queue[1]);s.queue[1].done=true;assert(not GameplayLoot.choose(s,w,1100),'completed corpse not repeated')
s.queue[1].identityRefreshUntil=6100
w.tiles[1].items[1].instance='opened-ground-object';GameplayLoot.observe(s,w,1300,7,1000)
assert(#s.queue==1 and not GameplayLoot.choose(s,w,1300),'opening-induced ground replacement retains completed state')
table.insert(w.tiles[1].items,{id=18174,instance='new-stacked-body',knownCorpse=true});GameplayLoot.observe(s,w,1400,7,1000)
assert(#s.queue==2 and GameplayLoot.choose(s,w,1400).instance=='new-stacked-body','new corpse beside visible completed identity remains lootable')
-- Preserve transaction keys while the client refreshes the ground object.
s.active=s.queue[2];w.tiles[1].items[2].instance='stacked-opened';GameplayLoot.observe(s,w,1500,7,1000)
assert(#s.queue==2 and s.active.instance=='new-stacked-body','pending transaction identity is stable')
s.active=nil;assert(GameplayLoot.choose(s,w,1500).instance=='stacked-opened','unfinished corpse uses refreshed identity on next attempt')
w=world();w.creatures={};w.tiles={{x=101,y=100,z=7,items={{id=18174,instance='stack-a',knownCorpse=true},{id=18174,instance='stack-b',knownCorpse=true}}}};s=GameplayLoot.session();GameplayLoot.observe(s,w,0,7,0)
for _,c in ipairs(s.queue) do c.done=true end
w.tiles[1].items={{id=18174,instance='new-a',knownCorpse=true},{id=18174,instance='new-b',knownCorpse=true}};GameplayLoot.observe(s,w,200,7,0)
assert(#s.queue==4,'ambiguous stacked replacements are never marked completed by guesswork')
w=world();w.creatures={};w.tiles={{x=101,y=100,z=7,items={{id=18174,instance='completed-old',knownCorpse=true}}}};s=GameplayLoot.session();GameplayLoot.observe(s,w,0,7,0);s.queue[1].done=true;s.queue[1].identityRefreshUntil=5000
w.tiles[1].items[1].instance='later-kill';GameplayLoot.observe(s,w,6000,7,0)
assert(#s.queue==2 and GameplayLoot.choose(s,w,6000).instance=='later-kill','later kill on same tile is not suppressed')
w=world();w.tiles={{x=101,y=100,z=7,items={{id=18174,instance='old',container=true}}}};s=GameplayLoot.session();GameplayLoot.observe(s,w,0,7,0);w.creatures={};GameplayLoot.observe(s,w,100,7,0);assert(#s.queue==0,'old nearby container not attributed to kill')
w=world();s=GameplayLoot.session();GameplayLoot.observe(s,w,0,7,0);w.creatures={};w.tiles={{x=101,y=100,z=7,items={{id=2854,instance='bag',container=true}}}};GameplayLoot.observe(s,w,100,7,0);assert(#s.queue==0,'ordinary backpack not treated as corpse')
w=world();w.creatures[1].z=8;s=GameplayLoot.session();assert(GameplayLoot.observe(s,w,0,7,0),'other floor does not block')
w.creatures[1].z=7;w.creatures[1].x=108;assert(GameplayLoot.observe(s,w,1,7,0),'outside configured radius does not block');w.creatures[1].x=107;assert(not GameplayLoot.observe(s,w,2,7,0),'radius boundary blocks')
w=world();w.creatures={};w.tiles={{x=103,y=100,z=7,items={{id=18174,instance='known',knownCorpse=true}}}};s=GameplayLoot.session();GameplayLoot.observe(s,w,0,7,0);assert(#s.queue==0 and not GameplayLoot.choose(s,w,0),'tool only discovers adjacent corpses and never walks');w.player.x=102;GameplayLoot.observe(s,w,1,7,0);assert(GameplayLoot.choose(s,w,1));w.player.walking=true;assert(not GameplayLoot.choose(s,w,0),'no corpse input while player walks');GameplayLoot.observe(s,w,120002,7,0);assert(#s.queue==0,'queue bounded by expiry')
-- Exercise the actual run loop with detached APIs, including interruption.
w=world();w.creatures={};w.tiles={{x=101,y=100,z=7,items={{id=18174,instance='body',knownCorpse=true}}}}
local ticks,cancels,loots=0,0,0
World.checkpoint=function() return false end
World.gameplayLootReady=function() return '' end
World.now=function() return ticks*200 end
World.state=function() ticks=ticks+1;if ticks==2 then w.creatures={{id=1,kind='monster',healthPercent=100,x=101,y=101,z=7}} end;if ticks==4 then assert(loots==1 and cancels==1,'new threat cancels pending transaction without another loot click');bot.log('PASS: after-combat radius, quiet delay, identity, prefix preservation, manual movement, expiry and threat interruption; no game inputs');bot.stop() end;return w end
World.loot=function() loots=loots+1;return 'pending' end
World.cancelLoot=function() cancels=cancels+1;return true end
bot.wait=function() end
GameplayLoot.run({view={}},7,0)
