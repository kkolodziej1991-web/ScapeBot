local count=0
local function check(ok,label) assert(ok,label);count=count+1;bot.log('PASS: corpse lifecycle '..label) end
local function fixture()
    local p={targetMode='all',attackRange=6,route={{x=104,y=100,z=7}},loot={enabled=true},skin={enabled=true,key='1'}}
    local w={player={x=100,y=100,z=7,health=100,maxHealth=100,mana=100},creatures={},targetId=0,tiles={}}
    for y=98,102 do for x=98,104 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,items={}} end end
    local t=w.tiles[18];for _,tile in ipairs(w.tiles) do if tile.x==101 and tile.y==100 then t=tile end end
    t.items={{id=24000,instance='new-body',container=true,corpse=true}}
    local c={x=101,y=100,z=7,id=24000,instance='new-body',targetName='New Beast',expires=600000,createdAt=0}
    local s=Hunt.session();s.queue={c};s.handled['new-body:24000']=true;s.corpseRecords={['new-body:24000']=c}
    return p,s,w,c,t
end
local p,s,w,c,t=fixture()
Hunt.result(p,s,{kind='loot',corpse=c},true,0,w)
check(c.lifecycle.loot=='opened' and not c.lootVerified,'a right-click is not a verified item transfer')
Hunt.result(p,s,{kind='loot',corpse=c},'complete',10,w)
check(c.lifecycle.loot=='verified','only confirmed selective completion verifies loot')
Hunt.result(p,s,{kind='skin',corpse=c,skinBefore={['new-body:24000']=true}},true,20,w)
check(c.lifecycle.skin=='awaiting' and not c.rememberUntil and #s.queue==1,'sent skin input remains pending, not completed')
Hunt.next(p,s,w,2521)
check(c.lifecycle.skin=='retry' and not c.skinned and c.retryAt==7521,'unchanged corpse receives one delayed retry')
Hunt.result(p,s,{kind='skin',corpse=c,skinBefore={['new-body:24000']=true}},true,7600,w)
Hunt.next(p,s,w,10101)
check(c.lifecycle.skin=='unverified' and c.lifecycle.skinAttempts==2 and c.rememberUntil and #s.checks==0,'second unchanged result stops automatic attempts without claiming success')
local markers=Hunt.debugMarkers(p,s,w,10102)
check(#markers==0 and c.lifecycle.skin=='unverified','unverified skin keeps diagnostic evidence without an automatic overlay warning')

p,s,w,c,t=fixture();c.looted=true;c.lootVerified=true
Hunt.result(p,s,{kind='skin',corpse=c,skinBefore={['new-body:24000']=true}},true,0,w)
t.items={{id=24001,instance='replacement',container=true,corpse=true}}
Hunt.next(p,s,w,100)
check(c.id==24001 and c.lifecycle.skin=='unverified' and c.lootVerified and c.rememberUntil,'new unique stage preserves loot and uncertainty without reskinning')

p,s,w,c,t=fixture();c.looted=true
w.learnedCorpses={[24000]={name='New Beast',skin='skinnable',tool='3',successor=24001},[24001]={name='New Beast',skin='skinned',tool='',successor=0}}
local a=Hunt.next(p,s,w,0)
check(a.kind=='skin' and a.skinKey=='3' and a.skinBefore,'learned corpse uses its tool and captures pre-input stack evidence')
Hunt.result(p,s,a,true,0,w);t.items={{id=24001,instance='replacement',container=true}}
Hunt.next(p,s,w,100)
check(c.lifecycle.skin=='verified' and c.id==24001,'explicitly learned skinned successor confirms the state, not item yield')

p,s,w,c,t=fixture();c.looted=true
Hunt.result(p,s,{kind='skin',corpse=c,skinBefore={['new-body:24000']=true}},true,0,w)
t.items={{id=24001,instance='one',container=true},{id=24001,instance='two',container=true}}
Hunt.next(p,s,w,100)
check(c.id==24000 and c.lifecycle.skin=='unverified','ambiguous stacked replacements never inherit a corpse record')

p,s,w,c,t=fixture();c.looted=true
Hunt.result(p,s,{kind='skin',corpse=c},true,0,w)
Hunt.resume(p,s,w,3000);Hunt.next(p,s,w,3100)
check(c.lifecycle.skin=='unverified' and #s.checks==0,'pause preserves the pending check but cannot fabricate confirmation')

p,s,w,c,t=fixture();p.skin.enabled=false
Hunt.next(p,s,w,0);Hunt.result(p,s,{kind='loot',corpse=c},'complete',10,w)
t.items={{id=24001,instance='new-body',container=true,corpseName='New Beast'}}
Hunt.next(p,s,w,100)
check(c.id==24001 and c.lootVerified and not c.skinned,'continuously observed learned decay preserves loot without inventing skin success')

p,s,w,c,t=fixture();c.looted=true
w.learnedCorpses={[24000]={name='New Beast',skin='not-skinnable',tool='',successor=0}}
check(Hunt.next(p,s,w,0).kind~='skin','explicit non-skinnable observation overrides the generic skin policy')
bot.log(count..' corpse lifecycle tests passed')
