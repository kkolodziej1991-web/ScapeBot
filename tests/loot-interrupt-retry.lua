local function check(ok,message) assert(ok,message);bot.log('PASS: loot interrupt/retry '..message) end
local function tile(w,x,y) for _,t in ipairs(w.tiles) do if t.x==x and t.y==y then return t end end end
local function fixture()
 local p={loot={enabled=true},skin={enabled=false},lootBeforeRoute=true,lootDistance=6,route={{x=105,y=100,z=7}}}
 local w={player={x=100,y=100,z=7,health=100,maxHealth=100,mana=0},targetId=0,creatures={},tiles={},selectedLootReady=false}
 for x=98,106 do for y=98,102 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,items={}} end end
 tile(w,101,100).items={{id=231,instance='ground'},{id=4249,instance='body',corpse=true,container=true,knownCorpse=true,corpseName='Troll'}}
 local s=Hunt.session();local a=Hunt.next(p,s,w,0)
 return p,s,w,a.corpse,a
end
local p,s,w,c,a=fixture()
c.basicLootSent=true;Hunt.result(p,s,a,'pending',0,w)
w.lootOwner='101:100:7:4249:body';w.lootPhase='AwaitingOpen';w.lootAgeMs=100
tile(w,101,100).items[2].instance='opened-refresh'
a=Hunt.next(p,s,w,100)
check(c.instance=='opened-refresh' and a.kind=='loot' and c.lootNativeKey==w.lootOwner,'safe ground refresh retains the native transaction key and continues looting')
w.player.x=98
a=Hunt.next(p,s,w,105)
check(a.kind=='cancelLoot' and a.corpse==c and a.reason:find('player left adjacency',1,true),'real movement still cancels with a concrete diagnostic reason')
Hunt.cancelLootResult(p,s,a,true,110,w)
check(c.basicLootSent and not c.lootPending and not c.looted and c.lifecycle.loot=='unverified','completed interrupted cleanup clears pending ownership while preserving basic and unverified item evidence')
w.lootOwner='';w.lootPhase='Idle';w.lootAgeMs=0
w.player.x=100
a=Hunt.next(p,s,w,200)
check(a.kind~='loot' and not a.corpse,'interrupted basic-only opening is not sent again after cleanup')

p,s,w,c,a=fixture();c.basicLootSent=true;c.lootPending=true;s.lootOwner=nil
Hunt.cancelLootResult(p,s,{kind='cancelLoot',reason='orphaned transaction'},true,100,w)
check(not c.lootPending and c.basicLootSent and not c.lootVerified,'successful native cleanup also clears a pending record whose owner reference was already lost')

p,s,w,c,a=fixture();p.skin={enabled=true,key='1'};c.looted=true
Hunt.result(p,s,{kind='skin',corpse=c,skinBefore={['body:4249']=true}},true,0,w)
Hunt.next(p,s,w,2501)
check(c.lifecycle.skin=='retry' and c.skinRetryOnPass and not c.skinned,'unchanged first skin attempt retains one unverified retry on a later pass')
check(not Hunt.corpseWorkReady(p,w,c,true) and Hunt.corpseWorkReady(p,w,c),'skin retry remains available to adjacent work but cannot start a fresh remote approach')
a=Hunt.next(p,s,w,7600)
check(a.kind=='skin' and a.corpse==c,'the one bounded retry still runs when the character is naturally adjacent')

p,s,w,c,a=fixture();p.skin={enabled=true,key='1'};c.basicLootSent=true;c.id=3987
w.learnedCorpses={[4249]={name='Troll',skin='skinnable',successor=3987},[3987]={name='Troll',skin='unknown',successor=0}}
Hunt.next(p,s,w,0)
check(not Hunt.corpseWorkReady(p,w,c),'an explicitly learned skinned-successor ID cannot be skinned again just because its own entry says unknown')
w.learnedCorpses={};p.learnedCorpses={}
check(Hunt.corpseWorkReady(p,w,c),'an unclassified corpse type is not globally declared skinned from a prior use-key observation')
