local count=0
local function check(ok,message) assert(ok,message);count=count+1;bot.log('PASS: corpse decay '..message) end
local function body(id,key) return {id=id,instance=key,container=true,dragTop=true} end
local function fixture()
    local p={loot={enabled=true},skin={enabled=false},lootBeforeRoute=true,lootDistance=10,route={{x=106,y=100,z=7}}}
    local c={id=6301,instance='fresh',targetName='Wyvern',x=101,y=100,z=7,expires=600000,retryAt=500}
    local s=Hunt.session();s.queue={c};s.handled['fresh:6301']=true
    local t={x=101,y=100,z=7,walkable=true,items={{id=231,instance='ground'},body(6301,'fresh')}}
    local w={player={x=100,y=100,z=7,health=100,maxHealth=100,mana=0},targetId=0,creatures={},tiles={t}}
    return p,s,w,c,t
end
local p,s,w,c,t=fixture();Hunt.next(p,s,w,0)
t.items={{id=231,instance='ground'},body(6302,'decayed')}
Hunt.next(p,s,w,100)
check(#s.queue==1 and s.queue[1]==c and c.id==6302 and c.instance=='decayed','a missing fresh Wyvern retains its task for the uniquely observed next stage')
check(not c.looted and c.expires==600000 and c.retryAt==500,'recovery preserves completion, expiry and retry policy')
local a=Hunt.next(p,s,w,600)
check(a.kind=='loot' and a.corpse==c,'the recovered stage becomes lootable through the normal guarded path')
Hunt.result(p,s,a,true,600)
check(#s.queue==0 and c.looted,'only a successful loot result completes the recovered task')

-- A new stage may be found after a floor visit; no extra trip is forced.
p,s,w,c,t=fixture();Hunt.next(p,s,w,0)
w.player.z=8;w.tiles={};p.route={{x=106,y=100,z=8}};Hunt.next(p,s,w,100)
check(c.id==6301 and #s.queue==1,'an unavailable tile neither replaces nor discards its task')
w.player.z=7;w.tiles={t};p.route={{x=106,y=100,z=7}};t.items={body(6302,'after-revisit')}
a=Hunt.next(p,s,w,600)
check(a.kind=='loot' and c.id==6302,'a uniquely changed stage on revisit can still be looted')

for _,scenario in ipairs({'old-stage','two-new-stages','bag','wrong-monster','not-container','already-tracked','completed','active-transfer','original-present','no-baseline'}) do
    p,s,w,c,t=fixture()
    if scenario=='old-stage' then t.items[#t.items+1]=body(6302,'next') end
    if scenario=='wrong-monster' then c.targetName='Dragon' end
    if scenario=='completed' then c.looted=true;c.processedAt=0;s.queue={};s.completedCorpses={c};c.rememberUntil=600000 end
    if scenario=='active-transfer' then c.lootPending=true end
    if scenario~='no-baseline' then Hunt.next(p,s,w,0) end
    local nextItem=body(scenario=='bag' and 2854 or 6302,'next')
    if scenario=='not-container' then nextItem.container=false end
    t.items={{id=231,instance='ground'},nextItem}
    if scenario=='two-new-stages' then t.items[#t.items+1]=body(6302,'other') end
    if scenario=='already-tracked' then
        s.queue[#s.queue+1]={id=6302,instance='next',targetName='Wyvern',x=101,y=100,z=7,expires=600000,retryAt=10000}
    end
    if scenario=='original-present' then t.items[#t.items+1]=body(6301,'fresh') end
    Hunt.next(p,s,w,100)
    if scenario=='completed' then
        check(c.id==6302 and c.instance=='next' and c.looted and #s.queue==0,'completed explicit decay stage retains prior loot state')
    else
        check(c.id==6301 and c.instance=='fresh','does not guess or overwrite identity for '..scenario)
    end
end

p,s,w,c,t=fixture();s.queue[#s.queue+1]={id=6301,instance='lower',targetName='Wyvern',x=101,y=100,z=7,expires=600000,retryAt=500}
t.items[#t.items+1]=body(6301,'lower');Hunt.next(p,s,w,0)
t.items={body(6302,'upper-new'),body(6302,'lower-new')};Hunt.next(p,s,w,100)
check(c.id==6301 and s.queue[2].id==6301,'simultaneous ambiguous stack changes do not merge separate corpse tasks')

p,s,w,c,t=fixture();c.lootPending=true;Hunt.next(p,s,w,0)
t.items={body(6302,'after-open-failure')};Hunt.next(p,s,w,100)
c.lootPending=nil;c.retryAt=30100;c.routeDeferUntil=30100;Hunt.next(p,s,w,200)
check(c.id==6302 and c.retryAt==30100 and c.routeDeferUntil==30100,'after a failed transfer the saved observation permits recovery without cancelling its backoff')
p,s,w,c,t=fixture();c.id=18174;c.targetName='Necromancer';s.handled={['fresh:18174']=true}
t.items={body(18174,'fresh')};Hunt.next(p,s,w,0)
t.items={body(18175,'aged-necromancer')};Hunt.next(p,s,w,100)
check(#s.queue==1 and s.queue[1]==c and c.id==18175 and not c.looted and not c.skinned,
    'observed Necromancer aging retains unfinished work and never invents a skin success')
bot.log(count..' corpse decay tests passed')
