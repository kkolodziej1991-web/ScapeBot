local function fixture()
    local p={minHealthPercent=40,healing={enabled=true},route={{x=104,y=100,z=7}},loot={enabled=true},
        attackSpells={{enabled=true,key='F',mana=0,cooldownMs=1000,range=3}}}
    local w={player={x=100,y=100,z=7,health=30,maxHealth=100,mana=100},targetId=17,
        healingEnabled=true,healingRecoveryPending=true,creatures={{id=17,name='Minotaur',kind='monster',x=102,y=100,z=7,healthPercent=100}},tiles={}}
    for y=98,102 do for x=98,105 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,blocksSight=false,items={}} end end
    return p,Hunt.session(),w
end
local function check(ok,message) assert(ok,message);bot.log('PASS: '..message) end
local p,s,w=fixture()
local holdEntries=0
for _,now in ipairs({0,1500,5000,60000}) do
    w.healingRecoveryPending=now<1500
    local a=Hunt.next(p,s,w,now)
    check(a.kind=='wait' and a.ms<=25 and a.protectiveHold and not a.spell and s.index==1,
        'critical HP retains healing without route, loot or offense at '..now..' ms')
    check(a.reason and string.find(a.reason,'Protective hold',1,true),'protective hold has an explicit decision reason')
    for _,message in ipairs(s.diagnostics) do
        if string.find(message,'HP critical: protective hold',1,true) then holdEntries=holdEntries+1 end
    end
end
check(holdEntries==1,'unchanged protective hold does not repeat its entry log')
w.player.health=40;w.healingRecoveryPending=false
local a=Hunt.next(p,s,w,60025)
check(not a.protectiveHold and not s.healthWaitingAt and a.kind~='stop','observed recovery releases protective hold at the configured threshold')
p,s,w=fixture();p.neverAbort=true;w.healingEnabled=false
check(Hunt.next(p,s,w,0).kind=='stop','critical HP with automatic healing disabled still stops even in persistent profiles')
for _,hp in ipairs({0,-1,101,math.huge}) do
    p,s,w=fixture();p.neverAbort=true;w.player.health=hp
    check(Hunt.next(p,s,w,0).kind=='stop','dead or invalid HP '..hp..' never enters a protective wait')
end
p,s,w=fixture();p.neverAbort=true;w.player.health=0/0
check(Hunt.next(p,s,w,0).kind=='stop','NaN HP never enters a protective wait')
bot.log('Protective hold planner regressions passed; no gameplay input.')
