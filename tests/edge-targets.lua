local function check(ok,message) assert(ok,message);bot.log('PASS: edge targeting '..message) end
local function world(dx,dy)
    local w=World.state()
    -- Exercise the actual C# -> Lua tile snapshot, not a hand-built larger map.
    for _,t in ipairs(w.tiles) do t.walkable=true;t.blocksSight=false;t.items={} end
    w.creatures={{id=71,name='Minotaur',kind='monster',healthPercent=80,removed=false,
        x=w.player.x+dx,y=w.player.y+dy,z=w.player.z}}
    w.targetId=0;w.player.mana=1000
    return w
end
local function profile(w,range,kiting)
    return {route={{x=w.player.x+2,y=w.player.y+2,z=w.player.z}},attackRange=range,
        experimentalKiting=kiting,kiteDistance=3,focusTarget=true,
        loot={enabled=false},skin={enabled=false}}
end

local w=world(0,-6)
local count,minX,maxX,minY,maxY=0,math.huge,-math.huge,math.huge,-math.huge
for _,t in ipairs(w.tiles) do
    count=count+1;minX=math.min(minX,t.x);maxX=math.max(maxX,t.x);minY=math.min(minY,t.y);maxY=math.max(maxY,t.y)
end
check(count==221 and minX==w.player.x-8 and maxX==w.player.x+8 and minY==w.player.y-6 and maxY==w.player.y+6,
    'runtime terrain covers all 17 by 13 creature-read tiles')

-- Reproduce the original failure: the creature is present, but its tile was omitted.
local truncated={player=w.player,creatures=w.creatures,tiles={}}
for _,t in ipairs(w.tiles) do
    if math.abs(t.x-w.player.x)<=7 and math.abs(t.y-w.player.y)<=5 then truncated.tiles[#truncated.tiles+1]=t end
end
check(not Hunt.reachableTarget(profile(w,7,false),truncated,w.creatures[1]),
    'old 15 by 11 snapshot incorrectly rejects the visible top-row target')
check(Hunt.clearShot(w,w.player,w.creatures[1]),'top-row target has clear sight with the complete map')

for _,offset in ipairs({{0,-6},{0,6},{-8,0},{8,0},{-8,-6},{8,-6},{-8,6},{8,6}}) do
    for _,range in ipairs({1,7}) do
        for _,kiting in ipairs({false,true}) do
            w=world(offset[1],offset[2]);local p=profile(w,range,kiting)
            check(Hunt.reachableTarget(p,w,w.creatures[1]),
                'edge '..offset[1]..','..offset[2]..' is reachable at range '..range..', kiting='..tostring(kiting))
            local s=Hunt.session();local a=Hunt.next(p,s,w,100)
            check(a.kind=='key' and a.key=='SPACE','edge target is acquired before continuing the route')
            w.targetId=71;a=Hunt.next(p,s,w,400)
            check((a.kind=='wait' or a.kind=='step') and not (s.wallTargets and s.wallTargets[71]),
                'selected edge target stays in combat or is approached instead of deferred')
        end
    end
end

w=world(0,-6);local p=profile(w,7,true);local s=Hunt.session();w.targetId=71
p.attackSpells={{enabled=true,key='F',mana=25,cooldownMs=1000,range=7}}
local a=Hunt.next(p,s,w,100)
check(a.kind=='spell' and a.key=='F','eligible spell attacks the top-row target')

w=world(0,-5);p=profile(w,7,false);s=Hunt.session();w.targetId=71
Hunt.next(p,s,w,100)
w=world(0,-6);w.targetId=71;a=Hunt.next(p,s,w,400)
check((a.kind=='wait' or a.kind=='step') and s.focus and s.focus.id==71 and not (s.wallTargets and s.wallTargets[71]),
    'moving onto the outer row does not lose target focus')

w=world(0,-6);p=profile(w,7,false)
for _,t in ipairs(w.tiles) do if t.y==w.player.y-3 then t.walkable=false;t.blocksSight=true end end
check(not Hunt.clearShot(w,w.player,w.creatures[1]) and not Hunt.reachableTarget(p,w,w.creatures[1]),
    'a real solid wall still blocks sight and reachability')
w=world(0,-6);p=profile(w,7,false)
for _,t in ipairs(w.tiles) do if t.x==w.creatures[1].x and t.y==w.creatures[1].y then t.walkable=false;t.blocksSight=true end end
check(not Hunt.reachableTarget(p,w,w.creatures[1]),'unloaded target tile is still unknown, never assumed clear')
w.creatures[1].z=w.player.z+1
check(not Hunt.reachableTarget(p,w,w.creatures[1]),'other-floor target remains unreachable')
