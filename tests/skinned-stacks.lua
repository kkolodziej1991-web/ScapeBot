local function check(ok,message) assert(ok,message);bot.log('PASS: skinned stack '..message) end
local function tile(w,x,y) for _,t in ipairs(w.tiles) do if t.x==x and t.y==y then return t end end end
local function item(id,name,top) return {id=id,instance=name,container=true,dragTop=top or false} end
local function fixture()
 local p={lootBeforeRoute=true,lootDistance=6,loot={enabled=true},skin={enabled=true,targets={'Minotaur'}},route={{x=104,y=100,z=7}}}
 local w={player={x=100,y=100,z=7,health=100,maxHealth=100,mana=0},targetId=0,creatures={},tiles={}}
 for x=98,104 do for y=98,102 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,stepable=true,items={{id=410,instance=x..':'..y}}} end end
 local c={id=4272,instance='upper',targetName='Minotaur',x=101,y=100,z=7,expires=600000}
 local lower={id=4272,instance='lower',targetName='Minotaur',x=101,y=100,z=7,expires=600000}
 local s=Hunt.session();s.queue={lower,c};local t=tile(w,101,100)
 t.items[2]=item(4272,'upper',true);t.items[3]=item(4272,'lower')
 return p,s,w,c,lower,t
end
local p,s,w,c,lower,t=fixture()
s.queue={lower};t.items[2]=item(4273,'already-skinned',true)
local a=Hunt.next(p,s,w,0)
check(a.kind=='loot' and a.corpse.id==4273 and a.corpse.targetName=='Minotaur','verified skinned Minotaur type is recognized despite the client corpse flag being false')
local upper=a.corpse;Hunt.result(p,s,a,'complete',0)
a=Hunt.next(p,s,w,500)
check(a.kind=='moveCorpse' and a.corpse==upper and a.driver==lower and upper.lootVerified,'a skinned top with no history is looted once then separated without another skin attempt')

local function afterSkin()
 local p,s,w,c,lower,t=fixture()
 local a=Hunt.next(p,s,w,0);assert(a.kind=='loot' and a.corpse==c)
 Hunt.result(p,s,a,'complete',0)
 a=Hunt.next(p,s,w,1300);assert(a.kind=='skin' and a.corpse==c and a.skinBefore)
 Hunt.result(p,s,a,true,1300)
 return p,s,w,c,lower,t
end
p,s,w,c,lower,t=fixture()
a=Hunt.next(p,s,w,0);assert(a.kind=='loot' and a.corpse==c);Hunt.result(p,s,a,'complete',0)
t.items[2]=item(4272,'same-upper-reloaded',true)
a=Hunt.next(p,s,w,300)
check(c.instance=='same-upper-reloaded' and c.looted and #s.queue==2 and a.kind~='loot','pointer refresh between loot and skin keeps partial state without another loot click')

p,s,w,c,lower,t=afterSkin();t.items[2]=item(4273,'skinned-result',true)
Hunt.next(p,s,w,1400)
check(c.id==4273 and c.instance=='skinned-result' and c.looted and c.lootVerified and c.skinned,'one observed supported skin replacement retains its exact previous loot status')
check(#s.queue==1 and s.queue[1]==lower,'the recognized skin result is not enqueued again as fresh loot')
a=Hunt.next(p,s,w,1900)
check(a.kind=='moveCorpse' and a.corpse==c and a.driver==lower,'processed skin result can expose the lower corpse after skin settling')

do
 local dragonProfile={loot={enabled=true},skin={enabled=true,targets={'Dragon'}},route={{x=104,y=100,z=7}}}
 local dragonWorld={player={x=100,y=100,z=7,health=100,maxHealth=100,mana=0},targetId=0,creatures={},tiles={}}
 for x=98,104 do for y=98,102 do dragonWorld.tiles[#dragonWorld.tiles+1]={x=x,y=y,z=7,walkable=true,items={{id=410,instance=x..':'..y}}} end end
 local dragon={id=4286,instance='dragon-fresh',targetName='Dragon',x=101,y=100,z=7,expires=600000}
 local dragonSession=Hunt.session();dragonSession.queue={dragon};local dragonTile=tile(dragonWorld,101,100);dragonTile.items[2]=item(4286,'dragon-fresh',true)
 local dragonAction=Hunt.next(dragonProfile,dragonSession,dragonWorld,0);assert(dragonAction.kind=='loot');Hunt.result(dragonProfile,dragonSession,dragonAction,'complete',0)
 dragonAction=Hunt.next(dragonProfile,dragonSession,dragonWorld,1300);assert(dragonAction.kind=='skin' and dragonAction.skinBefore);Hunt.result(dragonProfile,dragonSession,dragonAction,true,1300)
 dragonTile.items[2]=item(4287,'dragon-skinned',true);dragonAction=Hunt.next(dragonProfile,dragonSession,dragonWorld,1400)
 check(dragon.id==4287 and dragon.instance=='dragon-skinned' and dragon.looted and dragon.skinned and #dragonSession.queue==0,'observed Dragon skin result retains completion and is not looted or skinned again')
 check(dragonAction.kind~='loot' and dragonAction.kind~='skin','processed Dragon skin stage resumes normal planning without another corpse input')
end

for _,scenario in ipairs({'bag','two-results','other-body-lost','ground-reloaded','out-of-view','too-late','wrong-species'}) do
 p,s,w,c,lower,t=afterSkin()
 if scenario=='out-of-view' then
  local old=w.tiles;w.tiles={tile(w,100,100)};Hunt.next(p,s,w,1350);w.tiles=old
 end
 if scenario=='wrong-species' then c.targetName='Minotaur Mage' end
 t.items[2]=item(scenario=='bag' and 2853 or 4273,'replacement',true)
 if scenario=='two-results' then t.items[4]=item(4273,'other-result') end
 if scenario=='other-body-lost' then t.items[3]=nil end
 if scenario=='ground-reloaded' then t.items[1]={id=410,instance='other-ground'} end
 a=Hunt.next(p,s,w,scenario=='too-late' and 3900 or 1400)
 check(c.id==4272 and c.instance=='upper','does not inherit completed status for '..scenario)
 for _,pending in ipairs(s.queue) do if pending.id==4273 then check(not pending.looted and not pending.lootVerified,'independently recognized replacement still needs looting for '..scenario) end end
 check(a.kind~='moveCorpse','does not drag an unprocessed or ambiguous skin replacement for '..scenario)
end
