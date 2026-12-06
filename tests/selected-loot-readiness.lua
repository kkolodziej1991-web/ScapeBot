local function check(ok,message) assert(ok,message);bot.log('PASS: selected-loot readiness '..message) end
local function tile(w,x,y) for _,t in ipairs(w.tiles) do if t.x==x and t.y==y then return t end end end
local function fixture()
 local p={loot={enabled=true},skin={enabled=false},lootBeforeRoute=true,lootDistance=6,route={{x=105,y=100,z=7}}}
 local w={player={x=100,y=100,z=7,health=100,maxHealth=100,mana=0},targetId=0,creatures={},tiles={},selectedLootReady=false,selectedLootBlockedReason='destination is a gold pouch, not the saved backpack'}
 for x=97,106 do for y=98,102 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,stepable=true,items={}} end end
 tile(w,101,100).items={{id=231,instance='ground'},{id=18190,instance='body',corpse=true,container=true,knownCorpse=true,corpseName='Pirate Buccaneer'}}
 return p,Hunt.session(),w
end
local p,s,w=fixture()
local a=Hunt.next(p,s,w,0)
check(a.kind=='loot','broken optional destination still permits the first basic corpse action')
local c=a.corpse
Hunt.result(p,s,a,'basic-only',0,w)
check(c.basicLootSent and not c.looted and not c.lootVerified and c.lifecycle.loot=='unverified','basic-only records click evidence without declaring selected items collected')
a=Hunt.next(p,s,w,100)
check(a.kind=='step' and not a.corpse and #s.queue==1,'already-basic corpse cannot reserve adjacent movement or another click while destination is blocked')
a=Hunt.next(p,s,w,31000)
check(a.kind~='loot' and not a.corpse and not c.looted and Hunt.lootStep(p,s,w,31000,p.route[1])==nil,'a thirty-second retry does not attract another basic click or route detour')
tile(w,101,100).items[2].lootState='looted'
Hunt.next(p,s,w,31500)
check(not c.looted and not c.lootVerified,'client empty-corpse shader cannot falsely verify deferred selected items')
w.selectedLootReady=true
a=Hunt.next(p,s,w,32000)
check(a.kind=='loot' and a.corpse==c,'restoring the destination resumes the retained selected-item task')

p,s,w=fixture();a=Hunt.next(p,s,w,0);c=a.corpse;Hunt.result(p,s,a,'basic-only',0,w)
tile(w,101,100).items[2].instance='opened-pointer'
a=Hunt.next(p,s,w,100)
check(#s.queue==1 and c.instance=='opened-pointer' and c.basicLootSent and a.kind~='loot','unambiguous recent same-layout opening refresh retains basic-click evidence')
local mob={id=17,name='Pirate Buccaneer',kind='monster',healthPercent=100,removed=false,x=101,y=100,z=7}
w.creatures={mob};w.targetId=17;Hunt.next(p,s,w,200)
w.creatures={};w.targetId=0;tile(w,101,100).items[2].instance='new-kill'
a=Hunt.next(p,s,w,400)
local fresh
for _,task in ipairs(s.queue) do if task.instance=='new-kill' then fresh=task end end
check(fresh and fresh~=c and not fresh.basicLootSent,'a witnessed new same-type death cannot inherit an older basic click')

p,s,w=fixture();a=Hunt.next(p,s,w,0);c=a.corpse;Hunt.result(p,s,a,'basic-only',0,w)
tile(w,101,100).items={};c.x=98;tile(w,98,100).items={{id=c.id,instance=c.instance,corpse=true,container=true}}
s.localPickup={corpse=c,started=0}
check(Hunt.lootStep(p,s,w,100,p.route[1])==nil and not s.localPickup,'blocked item-only work releases an existing backward pickup approach')
local freshBody={x=103,y=101,z=7,id=18190,instance='fresh',expires=600000,targetName='Pirate Buccaneer'}
s.queue[#s.queue+1]=freshBody;tile(w,103,101).items={{id=freshBody.id,instance=freshBody.instance,corpse=true,container=true}}
a=Hunt.lootStep(p,s,w,200,p.route[1])
check(a and a.corpse==freshBody,'new basic work remains approachable while old selected-item work is suspended')

p,s,w=fixture();p.skin={enabled=true,key='1',corpseIds={18190}}
a=Hunt.next(p,s,w,0);c=a.corpse;Hunt.result(p,s,a,'basic-only',0,w)
a=Hunt.next(p,s,w,100)
check(a.kind=='skin' and a.corpse==c,'an actually eligible raw corpse can still be skinned with the optional item destination blocked')
c.skinned=true
check(not Hunt.corpseWorkReady(p,w,c),'finished skin and blocked optional item work cannot request a revisit')
c.skinned=nil;c.id=3987
check(not Hunt.corpseWorkReady(p,w,c),'a different corpse type outside the configured skin IDs cannot request a skin detour')
