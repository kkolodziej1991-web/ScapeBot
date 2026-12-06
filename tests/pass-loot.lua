local function check(v,message) assert(v,message);bot.log('PASS: pass loot '..message) end
local function fixture()
 local p={loot={enabled=true},skin={enabled=false},lootDistance=6,attackRange=6,experimentalKiting=true,kiteDistance=3,route={{x=106,y=100,z=7}}}
 local w={player={x=100,y=100,z=7,health=245,maxHealth=245,mana=0,walking=true},targetId=0,creatures={},tiles={},passLootEnabled=true}
 for y=95,105 do for x=93,107 do
  w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,blocksSight=false,items=x==101 and y==101 and {{id=18190,instance='body',container=true,knownCorpse=true,dragTop=true}} or {}}
 end end
 return p,Hunt.session(),w
end
local p,s,w=fixture();local a=Hunt.next(p,s,w,0)
check(a.kind=='loot' and a.onPass and a.corpse.instance=='body','plans an adjacent corpse during the current route step')
Hunt.result(p,s,a,true,100)
check(#s.queue==0,'sent pass loot retains completion instead of scheduling a second click')
Hunt.resume(p,s,w,110);a=Hunt.next(p,s,w,120)
check(a.kind~='loot' and #s.queue==0,'pause/resume retains pass-loot completion')
p,s,w=fixture();w.passLootEnabled=false;a=Hunt.next(p,s,w,0)
check(not a.onPass,'selected-item mode keeps its stationary transaction flow')
p,s,w=fixture();w.targetId=17;w.creatures={{id=17,name='Pirate',kind='monster',healthPercent=100,x=105,y=100,z=7}};a=Hunt.next(p,s,w,0)
check(a.kind=='loot' and a.onPass,'safe ranged combat can pick up a passing corpse without cancelling attack')
p,s,w=fixture();w.targetId=17;w.creatures={{id=17,name='Pirate',kind='monster',healthPercent=100,x=101,y=100,z=7}};a=Hunt.next(p,s,w,0)
check(not a.onPass and a.kind~='loot','close enemy pressure has priority over passing loot')
p,s,w=fixture();w.creatures={{id=17,name='Pirate',kind='monster',healthPercent=100,x=101,y=101,z=7}};a=Hunt.next(p,s,w,0)
check(not a.onPass,'occupied corpse is never clicked on pass')
p,s,w=fixture()
for _,t in ipairs(w.tiles) do if (t.x==99 and t.y>=99 and t.y<=101) then t.items={{id=18190,instance=t.x..':'..t.y,container=true,knownCorpse=true,dragTop=true}} end end
a=Hunt.next(p,s,w,0)
check(#s.queue==4 and not a.onPass,'four nearby unfinished corpses use ordinary looting instead of pass pickup')
p,s,w=fixture();a=Hunt.next(p,s,w,0);a.corpse.retryAt=1000;a=Hunt.next(p,s,w,100)
check(not a.onPass,'existing corpse retry timer is respected')
p,s,w=fixture();w.player.walking=false;a=Hunt.next(p,s,w,0)
check(a.kind=='loot' and not a.onPass,'normal stationary loot is unchanged')
