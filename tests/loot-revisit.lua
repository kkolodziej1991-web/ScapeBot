local function check(ok,message) assert(ok,message);bot.log('PASS: loot revisit '..message) end
local function fixture()
 local p={loot={enabled=true},skin={enabled=false},lootBeforeRoute=true,lootDistance=10,route={{x=105,y=100,z=7}}}
 local w={player={x=100,y=100,z=7,health=100,maxHealth=100,mana=0},targetId=0,creatures={},tiles={}}
 for x=98,106 do for y=98,102 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,stepable=true,items={}} end end
 return p,Hunt.session(),w
end
local function corpse(s,w,x,y,id)
 local c={x=x,y=y,z=7,id=6301,instance=id,expires=600000,targetName='Wyvern'}
 s.queue[#s.queue+1]=c
 for _,t in ipairs(w.tiles) do if t.x==x and t.y==y then t.items={{id=c.id,instance=id,container=true}} end end
 return c
end
local p,s,w=fixture()
local offscreen=corpse(s,w,108,100,'out-of-view')
local nearby=corpse(s,w,102,100,'nearby')
s.localPickup={corpse=offscreen,started=0}
local a=Hunt.next(p,s,w,100)
check(a.kind=='step' and a.corpse==nearby,'an old off-screen approach cannot prevent approaching another loaded corpse')
check(#s.queue==2 and not offscreen.looted,'releasing an off-screen approach preserves its unlooted task')

p,s,w=fixture();local retry=corpse(s,w,102,100,'cooldown');retry.retryAt=10000;s.localPickup={corpse=retry,started=0}
a=Hunt.next(p,s,w,100)
check(a.kind=='step' and not a.corpse and not s.localPickup,'a retry cooldown releases movement to the route rather than waiting beside it')
check(#s.queue==1 and not retry.looted and retry.retryAt==10000,'continuing preserves the pending item and its input cooldown')
w.player.x=101
a=Hunt.next(p,s,w,10001)
check(a.kind=='loot' and a.corpse==retry,'passing the queued corpse after its cooldown selects it normally')

p,s,w=fixture();offscreen=corpse(s,w,108,100,'later-visit');s.localPickup={corpse=offscreen,started=0}
a=Hunt.next(p,s,w,0)
check(a.kind=='step' and not a.corpse and not s.localPickup,'off-screen loot alone never requests movement to its remembered position')
check(#s.diagnostics>0,'the first unavailable-map observation remains visible in the log')
Hunt.next(p,s,w,5000)
local repeated=false;for _,line in ipairs(s.diagnostics) do if string.find(line,'tile outside loaded map',1,true) then repeated=true end end
check(not repeated and #s.queue==1,'an unchanged off-screen corpse is not logged every five seconds or discarded')
w.player.x=107;p.route={{x=110,y=100,z=7}};w.tiles={}
for x=106,111 do for y=98,102 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,stepable=true,items=x==108 and y==100 and {{id=6301,instance=offscreen.instance,container=true}} or {}} end end
a=Hunt.next(p,s,w,6000)
check(a.kind=='loot' and a.corpse==offscreen,'a later pass selects the same queued corpse once its actual tile is loaded and adjacent')
Hunt.result(p,s,a,true,6000)
check(#s.queue==0 and offscreen.looted,'successful loot on a later pass completes the retained task')

p,s,w=fixture();local missing=corpse(s,w,102,100,'missing')
for _,t in ipairs(w.tiles) do if t.x==102 and t.y==100 then t.items={} end end
a=Hunt.next(p,s,w,0)
check(a.kind=='step' and not a.corpse and #s.queue==1 and not missing.looted,'a temporarily missing corpse can be rechecked without locking route movement')

p,s,w=fixture();local blocked=corpse(s,w,102,100,'blocked')
w.creatures={{id=99,name='NPC',kind='npc',healthPercent=100,x=102,y=100,z=7}}
a=Hunt.next(p,s,w,0)
check(a.kind=='step' and not a.corpse and #s.queue==1 and not blocked.looted,'a covered corpse releases the route without clicking through its occupant')

p,s,w=fixture();offscreen=corpse(s,w,108,100,'absence-notice');Hunt.next(p,s,w,0)
w.tiles[#w.tiles+1]={x=108,y=100,z=7,walkable=true,items={{id=6301,instance=offscreen.instance,container=true}}}
Hunt.next(p,s,w,100)
table.remove(w.tiles,#w.tiles);Hunt.next(p,s,w,5100)
local notices=0;for _,line in ipairs(s.diagnostics) do if string.find(line,'tile outside loaded map',1,true) then notices=notices+1 end end
check(notices==1 and not offscreen.looted,'seeing the tile within the log cooldown re-arms a later absence notice')
