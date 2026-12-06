local function check(ok,msg) assert(ok,msg);bot.log('PASS: blinking hunt '..msg) end
local function fixture(state,id,skin)
 local p={lootDistance=3,loot={enabled=true},skin={enabled=skin,key='1'},route={{x=104,y=100,z=7}}}
 local item={id=id or 4272,instance='body',container=true,corpse=true,knownCorpse=true,corpseName='Minotaur',dragTop=true,lootState=state}
 local w={player={x=100,y=100,z=7,health=100,maxHealth=100,mana=0},targetId=0,creatures={},tiles={}}
 for y=98,102 do for x=98,104 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,blocksSight=false,items=x==101 and y==100 and {item} or {}} end end
 return p,Hunt.session(),w,item
end
local p,s,w,item=fixture('looted',4272,false)
local a=Hunt.next(p,s,w,0)
check(a.kind~='loot' and #s.queue==0,'client-marked looted corpse is not reopened when skinning is disabled')
p,s,w,item=fixture('looted',4272,true)
a=Hunt.next(p,s,w,0)
check(a.kind=='skin' and a.corpse.looted and not a.corpse.lootVerified,'client loot evidence keeps skinning eligible without inventing a verified item transfer')
p,s,w,item=fixture('unlooted',60000,false);item.knownCorpse=false;item.corpseName=nil
a=Hunt.next(p,s,w,0)
check(a.kind=='loot' and a.corpse.id==60000,'blinking shader discovers a corpse even without a registered type ID')
p,s,w,item=fixture('unknown',4272,false)
a=Hunt.next(p,s,w,0)
check(a.kind=='loot','unknown shader state keeps existing loot eligibility')
p,s,w,item=fixture('looted',4272,false)
local c={x=101,y=100,z=7,id=4272,instance='body',expires=100000,targetName='Minotaur'};s.queue={c}
Hunt.result(p,s,{kind='loot',corpse=c},'pending',0,w);w.lootOwner='101:100:7:4272:body';w.lootPhase='AwaitingTransfer'
a=Hunt.next(p,s,w,100)
check(a.kind=='loot' and not c.looted and c.lootPending,'shader evidence never completes an owned pending transfer')
