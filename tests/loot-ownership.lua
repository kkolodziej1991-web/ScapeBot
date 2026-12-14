local function check(ok,message) assert(ok,message);bot.log('PASS: '..message) end
local function setup()
 local w={player={x=100,y=100,z=7,health=245,maxHealth=245,mana=100,walking=false},targetId=0,creatures={},tiles={}}
 for y=94,106 do for x=94,106 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,blocksSight=false,items={}} end end
 local p={lootBeforeRoute=true,lootDistance=6,loot={enabled=true,mode='rightClick'},skin={enabled=false},attackRange=6,kiteDistance=3,route={{x=104,y=100,z=7}}}
 return p,Hunt.session(),w
end
local function add(s,w,x,y,id)
 local c={x=x,y=y,z=7,id=6301,instance=id,expires=600000,targetName='Wyvern'};s.queue[#s.queue+1]=c
 for _,t in ipairs(w.tiles) do if t.x==x and t.y==y then t.items={{id=c.id,instance=id,container=true,dragTop=true}} end end
 return c
end
do
 local p,s,w=setup();local c=add(s,w,101,100,'heal')
 local a={kind='loot',corpse=c}
 Hunt.result(p,s,a,'pending',0)
 w.lootOwner='101:100:7:6301:heal';w.lootPhase='AwaitingTransfer';w.lootAgeMs=100
 Hunt.result(p,s,a,'healing-pause',50)
 w.healingBlocksMovement=true
 check(Hunt.next(p,s,w,60).kind=='wait' and s.lootOwner==c and c.lootPending and not c.failures,'UH pause preserves owned transfer without charging a failure')
 w.healingBlocksMovement=false
 local resume=Hunt.next(p,s,w,700)
 check(resume.kind=='loot' and resume.corpse==c and not c.looted,'after UH resume the owned corpse and verify pending transfer')
end
local p,s,w=setup();local old=add(s,w,103,100,'old');local owner=add(s,w,101,101,'bag')
s.localPickup={corpse=old,started=0}
Hunt.result(p,s,{kind='loot',corpse=owner},'pending',0)
w.lootOwner='101:101:7:6301:bag';w.lootPhase='AwaitingChild';w.lootAgeMs=100
local a=Hunt.next(p,s,w,100)
check(a.kind=='loot' and a.corpse==owner and s.index==1,'owned nested bag finishes before a previous pickup or route can take over')
Hunt.result(p,s,a,'pending',100)
a=Hunt.next(p,s,w,110)
check(a.kind=='wait' and a.reason=='active loot: container update','owned loot spaces container polls without walking elsewhere')
a=Hunt.next(p,s,w,125)
check(a.kind=='loot' and a.corpse==owner,'container acknowledgement is checked after 25 ms instead of adding another 100 ms after the click minimum')
w.player.walking=true;a=Hunt.next(p,s,w,250)
check(a.kind=='wait' and a.reason=='active loot: movement settling','unfinished loot cannot schedule another walk during movement settlement')
w.player.walking=false;w.healingBlocksMovement=true;a=Hunt.next(p,s,w,300)
check(a.kind=='wait' and a.reason=='healing recovery' and s.lootOwner==owner,'healing retains priority over the owned loot transaction')
w.healingBlocksMovement=false;w.targetId=17
w.creatures={{id=17,name='Wyvern',kind='monster',healthPercent=90,x=104,y=100,z=7,removed=false}}
a=Hunt.next(p,s,w,400)
check(a.kind=='loot' and a.corpse==owner,'safe ranged autoattack coexists with container processing without chasing another pickup')
p.experimentalKiting=true;w.creatures[1].x=101
a=Hunt.next(p,s,w,500)
check(a.kind=='step' and not owner.looted,'close enemy can still force an immediate defensive step during loot')
w.player.x=98;a=Hunt.next(p,s,w,600)
check(a.kind=='cancelLoot' and a.corpse==owner and not owner.looted,'moving away cancels owned loot instead of steering back and forth between corpses')
p,s,w=setup();owner=add(s,w,101,100,'owner')
Hunt.result(p,s,{kind='loot',corpse=owner},'pending',0)
w.lootOwner='101:100:7:6301:owner';w.lootAgeMs=14000
check(Hunt.next(p,s,w,200).kind=='cancelLoot','active loot ownership has a bounded deadline')
w.lootOwner='101:100:7:6301:other';w.lootAgeMs=0
check(Hunt.next(p,s,w,300).kind=='cancelLoot','orphan native transaction is cleaned up before another corpse is opened')
w.lootOwner='101:100:7:6301:owner';w.lootPhase='AwaitingOpen';w.lootAgeMs=100
for _,t in ipairs(w.tiles) do if t.x==101 and t.y==100 then t.items={{id=6301,instance='refreshed',container=true,dragTop=true,knownCorpse=true}} end end
a=Hunt.next(p,s,w,325)
check(a.kind=='loot' and a.corpse==owner and #s.queue==1,'ground pointer refresh during owned open is resumed instead of cancelled or duplicated')
Hunt.result(p,s,a,'complete',350,w)
check(owner.instance=='refreshed' and owner.looted,'verified loot completion rebinds the task to the refreshed ground identity for following skin work')
w.lootOwner='';s.lootOwner=owner;owner.lootPending=true;owner.retryAt=10000;owner.routeDeferUntil=10000
a=Hunt.next(p,s,w,400)
check(not s.lootOwner and not owner.lootPending and a.kind=='step','native idle state releases a stale Lua owner and allows route progress')
p,s,w=setup();local nearest=add(s,w,100,98,'near')
add(s,w,103,99,'east1');add(s,w,103,100,'east2');add(s,w,103,101,'east3')
a=Hunt.next(p,s,w,0)
check(a.kind=='step' and a.key=='UP' and a.corpse==nearest,'grouping no longer buys an extra walking step for a farther corpse cluster')
