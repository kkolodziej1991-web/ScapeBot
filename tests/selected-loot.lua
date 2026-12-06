local function check(ok,message) assert(ok,message);bot.log('PASS: '..message) end
local p={lootBeforeRoute=true,lootDistance=3,loot={enabled=true,mode='rightClick'},skin={enabled=false},route={{x=103,y=100,z=7}}}
local s=Hunt.session()
local c={x=101,y=100,z=7,id=18190,instance='body',expires=600000,movedByBot=0}
s.queue={c}
local action={kind='loot',corpse=c}
Hunt.result(p,s,action,'pending',100)
check(c.lootPending and not c.looted and #s.queue==1 and c.movedByBot==nil,'pending selected loot does not complete the corpse or inherit the drag exposure deadline')
Hunt.result(p,s,action,'busy',200)
check(not c.looted and #s.queue==1,'another active container transaction does not falsely mark this corpse looted')
Hunt.result(p,s,action,'deferred',300)
check(c.routeDeferUntil==30300 and c.retryAt==30300 and not c.looted and s.corpseHold==nil,'unverified selected loot remains queued and releases route priority')
local w={player={x=100,y=100,z=7,health=245,maxHealth=245,mana=0},targetId=0,creatures={},tiles={}}
for x=98,104 do for y=98,102 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,blocksSight=false,items=x==101 and y==100 and {{id=18190,instance='body',container=true}} or {}} end end
check(Hunt.next(p,s,w,400).kind=='step','full or unverified container does not hold the mandatory-loot route')
Hunt.result(p,s,action,'complete',500)
check(c.looted and c.lootVerified and #s.queue==0 and s.debugHistory[#s.debugHistory].status=='Selected loot verified: no selected items remain','only explicit selected-loot confirmation completes the task and records verified map history')

s=Hunt.session();c={x=101,y=100,z=7,id=6301,instance='wyvern-selected',targetName='Wyvern',createdAt=600,expires=600000,lootAlertItems='silver seraph'};s.queue={c}
local markers=Hunt.debugMarkers(p,s,w,600)
check(#markers==1 and markers[1].kind=='loot' and markers[1].name=='Wyvern' and markers[1].status=='Loot: silver seraph','selected item in an ordinary corpse creates a directional loot overlay marker')
Hunt.result(p,s,{kind='loot',corpse=c},'complete',700)
markers=Hunt.debugMarkers(p,s,w,700)
check(#s.queue==0 and #markers==1 and markers[1].kind=='loot' and markers[1].status=='Eingesammelt: silver seraph','verified fast transfer remains visible as a dismissible loot notification')
s=Hunt.session();c={x=101,y=100,z=7,id=6301,instance='wyvern-empty-selection',targetName='Wyvern',createdAt=800,expires=600000};s.queue={c}
check(#Hunt.debugMarkers(p,s,w,800)==0,'ordinary corpse without a selected item does not create overlay noise')
s=Hunt.session();c={x=101,y=100,z=7,id=6301,instance='special-no-selection',targetName='Infernal Wyvern',createdAt=900,expires=600000,novelMonster=true};s.queue={c}
check(#Hunt.debugMarkers(p,s,w,900)==1,'special corpse retains its identity marker before contents are known')
Hunt.result(p,s,{kind='loot',corpse=c},'complete',1000)
check(#Hunt.debugMarkers(p,s,w,1000)==0,'verified special corpse without selected contents does not leave a stale loot notice')

s=Hunt.session();c={x=101,y=100,z=7,id=18190,instance='legacy',expires=600000};s.queue={c}
Hunt.result(p,s,{kind='loot',corpse=c},true,0)
check(c.looted and not c.lootVerified,'legacy click mode stays explicitly unverified')
