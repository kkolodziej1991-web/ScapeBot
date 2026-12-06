local count=0
local function check(ok,message) assert(ok,message);count=count+1;bot.log('PASS: loot floor reporting '..message) end
local function tiles(z,corpse)
    local result={}
    for x=98,106 do for y=98,102 do
        local t={x=x,y=y,z=z,walkable=true,items={}}
        if corpse and x==corpse.x and y==corpse.y and z==corpse.z then t.items={{id=corpse.id,instance=corpse.instance,container=true}} end
        result[#result+1]=t
    end end
    return result
end
local function fixture()
    local p={loot={enabled=true},skin={enabled=false},lootBeforeRoute=true,lootDistance=10,rounds=3,returnToStart=true,roundDelayMs=15000,
        route={{x=100,y=100,z=8},{x=106,y=100,z=8}}}
    local c={id=6301,instance='queued-wyvern',x=101,y=100,z=7,expires=600000,targetName='Wyvern'}
    local s=Hunt.session();s.queue={c};s.restUntil=15000
    local w={player={x=100,y=100,z=8,health=100,maxHealth=100,mana=0},creatures={},targetId=0,tiles=tiles(8)}
    return p,s,w,c
end
local function lootMessages(s)
    local messages={}
    for _,line in ipairs(s.diagnostics) do if string.find(line,'Loot pending:',1,true) then messages[#messages+1]=line end end
    return messages
end
local p,s,w,c=fixture()
check(Hunt.next(p,s,w,0).reason=='configured round delay','an off-floor corpse does not change the configured round pause')
local messages=lootMessages(s)
check(#messages==1 and string.find(messages[1],'retained for next visit',1,true),'the first off-floor notice explains that the task is retained')
for _,now in ipairs({5000,10000,14000}) do
    check(Hunt.next(p,s,w,now).reason=='configured round delay' and #lootMessages(s)==0,'unchanged off-floor task does not repeat every five seconds')
end
check(#s.queue==1 and s.queue[1]==c and not c.looted,'silencing repeated diagnostics neither drops the corpse nor marks it looted')
check(Hunt.next(p,s,w,15000).kind=='log' and s.round==2 and not s.restUntil,'the full 15-second pause still ends at the configured time')

p,s,w,c=fixture();Hunt.next(p,s,w,0)
w.player.z=7;w.tiles=tiles(7,c);p.route={{x=106,y=100,z=7}};s.restUntil=nil
local a=Hunt.next(p,s,w,100)
check(a.kind=='loot' and a.corpse==c,'revisiting the floor immediately selects the still-present adjacent corpse')
Hunt.result(p,s,a,true,100)
check(#s.queue==0 and c.looted,'confirmed pickup on revisit retires the original task normally')

p,s,w,c=fixture();Hunt.next(p,s,w,0)
w.player.z=7;w.tiles=tiles(7,c);p.route={{x=106,y=100,z=7}};s.restUntil=nil
a=Hunt.next(p,s,w,100)
check(a.kind=='loot','a revisit inside the report cooldown still selects loot')
Hunt.result(p,s,a,'deferred',100)
w.player.z=8;w.tiles=tiles(8);p.route={{x=106,y=100,z=8}}
Hunt.next(p,s,w,5100)
check(#lootMessages(s)==1 and #s.queue==1 and not c.looted,'a newly unsuccessful revisit gets one new notice without losing its deferred task')

p,s,w,c=fixture();Hunt.next(p,s,w,0)
local current={id=6301,instance='current-floor',x=110,y=100,z=8,expires=600000}
s.queue[2]=current
Hunt.next(p,s,w,5000);messages=lootMessages(s)
check(#messages==1 and string.find(messages[1],'110:100:8',1,true),'an already-reported off-floor task cannot hide a current-floor diagnostic')
Hunt.next(p,s,w,10000);messages=lootMessages(s)
check(#messages==0 and #s.queue==2,'unchanged out-of-view tasks stay queued without repeating the same diagnostic')

p,s,w,c=fixture();w.player.z=7;w.tiles=tiles(7,c);s.restUntil=nil
p.route={{x=100,y=100,z=7,transition={key='UP',toZ=6}},{x=100,y=99,z=6}}
a=Hunt.next(p,s,w,0)
check(a.kind=='loot' and a.corpse==c and not s.transition,'available adjacent loot is still collected before leaving its floor')
Hunt.result(p,s,a,true,0)
check(Hunt.next(p,s,w,100).stairs,'the stair proceeds immediately after confirmed loot')
p,s,w,c=fixture();w.player.z=7;w.tiles=tiles(7,c);s.restUntil=nil;c.retryAt=30000;c.routeDeferUntil=30000
p.route={{x=100,y=100,z=7,transition={key='UP',toZ=6}},{x=100,y=99,z=6}}
check(Hunt.next(p,s,w,100).stairs and #s.queue==1,'an explicitly deferred transfer keeps the existing bounded fallback instead of trapping the route')
bot.log(count..' loot floor reporting tests passed')
