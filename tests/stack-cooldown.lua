local function check(ok,message) assert(ok,message);bot.log('PASS: stack cooldown '..message) end
local function tile(w,x,y) for _,t in ipairs(w.tiles) do if t.x==x and t.y==y then return t end end end
local function fixture()
 local p={lootBeforeRoute=true,lootDistance=6,loot={enabled=true},skin={enabled=false},route={{x=104,y=100,z=7}}}
 local w={player={x=100,y=100,z=7,health=100,maxHealth=100,mana=0},targetId=0,creatures={},tiles={}}
 for x=98,104 do for y=98,102 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,stepable=true,items={}} end end
 local lower={id=4272,instance='lower',targetName='Minotaur',x=101,y=100,z=7,expires=600000}
 local s=Hunt.session();s.queue={lower}
 tile(w,101,100).items={{id=410,instance='ground'},{id=2889,instance='splash'},{id=2853,instance='unknown-top',container=true,dragTop=true},{id=4272,instance='lower',container=true}}
 return p,s,w,lower
end
do
 local p,s,w,c=fixture();c.createdAt=0
 tile(w,101,100).items[3].dragTop=nil
 local a=Hunt.next(p,s,w,0)
 check(a.kind=='wait' and not c.retryAt,'missing fresh top waits without a click or long cooldown')
 w.healingBlocksMovement=true
 check(Hunt.next(p,s,w,100).kind=='wait','healing keeps priority during stack observation')
 w.healingBlocksMovement=false
 tile(w,101,100).items={{id=4272,instance='lower',container=true,dragTop=true}}
 a=Hunt.next(p,s,w,750)
 check(a.kind=='loot' and a.corpse==c,'recovered player loots newly exposed corpse')
 p,s,w,c=fixture();c.createdAt=0
 tile(w,101,100).items[3].dragTop=nil
 Hunt.next(p,s,w,0);Hunt.next(p,s,w,301)
 check(c.stackWatch and c.retryAt==30301,'persistently ambiguous stack remains protected')
end
local p,s,w,c=fixture()
Hunt.next(p,s,w,0)
w.player.y=101
local a=Hunt.next(p,s,w,250)
check(c.retryAt==30000 and a.kind=='step' and not a.corpse,'walking past an unidentified top does not reset the thirty-second deferral or stop the route')

p,s,w,c=fixture();Hunt.next(p,s,w,0)
for now=250,2000,250 do
 tile(w,101,100).items[2]={id=2888,instance='splash-'..now}
 a=Hunt.next(p,s,w,now)
 check(c.retryAt==30000 and not c.looted,'ground splash changes leave the same unidentified top deferred at '..now..' ms')
end
local warnings=0;for _,line in ipairs(s.diagnostics) do if string.find(line,'Stack deferred',1,true) then warnings=warnings+1 end end
check(warnings==0 and #s.queue==1,'an unchanged blocked stack keeps its pending task without repeated stack warnings')
tile(w,101,100).items={{id=410,instance='ground'},{id=4272,instance='lower',container=true,dragTop=true}}
a=Hunt.next(p,s,w,2250)
check(a.kind=='loot' and a.corpse==c and not c.routeDeferUntil,'removing the actual covering item immediately makes the lower corpse eligible')

p,s,w,c=fixture();Hunt.next(p,s,w,0)
Hunt.next(p,s,w,30000)
check(c.retryAt==60000 and not c.looted,'a still unknown top has one bounded fallback after thirty seconds')

p,s,w,c=fixture()
local otherLayer={id=4272,instance='second-layer',targetName='Minotaur',x=101,y=100,z=7,expires=600000}
local otherStack={id=4272,instance='other-stack',targetName='Minotaur',x=99,y=100,z=7,expires=600000}
s.queue[#s.queue+1]=otherLayer;s.queue[#s.queue+1]=otherStack
tile(w,101,100).items[#tile(w,101,100).items+1]={id=4272,instance='second-layer',container=true}
tile(w,99,100).items={{id=2853,instance='other-bag',container=true,dragTop=true},{id=4272,instance='other-stack',container=true}}
Hunt.next(p,s,w,0);Hunt.next(p,s,w,50);w.player.y=101
a=Hunt.next(p,s,w,500)
check(c.retryAt==30000 and otherLayer.retryAt==30000 and otherStack.retryAt==30050 and a.kind=='step','each blocked tile keeps its shared cooldown while the route passes multiple stacks')

p,s,w,c=fixture()
local top={id=123,instance='processed-top',x=101,y=100,z=7,looted=true,expires=600000,rememberUntil=600000}
s.completedCorpses={top};s.handled['processed-top:123']=true
tile(w,101,100).items={{id=123,instance='processed-top',container=true,dragTop=true},{id=4272,instance='lower',container=true}}
tile(w,100,100).items={{id=2853,instance='occupied-drop',container=true}}
tile(w,100,99).walkable=false;tile(w,100,101).walkable=false;tile(w,99,100).walkable=false
Hunt.next(p,s,w,0)
check(c.stackWatch and c.stackWatch.drop and c.retryAt==30000,'a processed top blocked by drop space watches that specific condition')
tile(w,100,99).walkable=true
a=Hunt.next(p,s,w,250)
check(a.kind=='step' and a.lootDetour and a.key=='UP','a newly free adjacent drop position wakes the deferred processed stack without waiting thirty seconds')
