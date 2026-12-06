local function check(value,name) assert(value,name);bot.log('PASS: '..name) end
local function world(x,y)
    local w={player={x=x or 104,y=y or 100,z=7,health=100,maxHealth=100},targetId=0,creatures={},tiles={}}
    for cy=95,105 do for cx=95,115 do w.tiles[#w.tiles+1]={x=cx,y=cy,z=7,walkable=true,items={}} end end
    return w
end
local function profile()
    return {targetMode='listed',targets={'Rat'},route={{x=100,y=100,z=7},{x=103,y=100,z=7,radius=2},{x=109,y=100,z=7}},rounds=1,skin={enabled=false},attackSpells={}}
end
local function session() local s=Hunt.session();s.index=2;return s end
local p,w,s=profile(),world(),session()
Hunt.validate(p)
check(Hunt.flexibleRoutePassed(p,s,w),'recorded walking point accepts a nearby reachable tile')
w=world(106,100)
check(Hunt.flexibleRoutePassed(p,s,w),'combat detour forward along the next corridor does not require backtracking')
w=world(106,104)
check(not Hunt.flexibleRoutePassed(p,s,w),'a detour far outside the corridor must rejoin the route')
w=world(103,101)
for _,t in ipairs(w.tiles) do if t.y==100 then t.walkable=false end end
check(not Hunt.flexibleRoutePassed(p,s,w),'nearby coordinates across a wall cannot skip a recorded point')
w=world();w.tiles={}
check(not Hunt.flexibleRoutePassed(p,s,w),'unknown paths cannot authorize corridor skipping')
p=profile();p.route[2].radius=nil;w=world()
check(not Hunt.flexibleRoutePassed(p,s,w),'legacy exact routes retain exact arrival')
p=profile();p.route[2].radius=0;p.route[2].transition={key='DOWN',toZ=8}
check(not Hunt.flexibleRoutePassed(p,s,w),'stairs remain exact regardless of nearby positions')
p=profile();p.route[2].radius=0;p.route[2].step='UP_RIGHT'
check(not Hunt.flexibleRoutePassed(p,s,w),'explicit diagonal actions cannot be skipped')
p=profile();s.index=1
check(not Hunt.flexibleRoutePassed(p,s,w),'the route start stays exact')
s.index=3;p.route[3].radius=2
check(not Hunt.flexibleRoutePassed(p,s,w),'the route finish stays exact')
p=profile();s=session()
for _,key in ipairs({'returning','transition','recovery','afterStair','escape','forcedStep','restUntil'}) do
    s[key]=true;check(not Hunt.flexibleRoutePassed(p,s,w),'flexible skipping is suspended during '..key);s[key]=nil
end
p=profile();w=world(106,100);s=session()
local action=Hunt.next(p,s,w,0)
check(action.kind=='log' and s.index==3,'normal replay advances past a flexible node without walking back')
p=profile();w=world(104,100);s=session();w.targetId=17;w.creatures={{id=17,name='Rat',kind='monster',healthPercent=100,x=105,y=100,z=7,removed=false}}
action=Hunt.next(p,s,w,0)
check(s.index==2 and action.kind~='done','combat keeps priority over flexible route progression')
