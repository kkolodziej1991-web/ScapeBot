local moves={UP={0,-1},RIGHT={1,0},DOWN={0,1},LEFT={-1,0},UP_LEFT={-1,-1},UP_RIGHT={1,-1},DOWN_LEFT={-1,1},DOWN_RIGHT={1,1}}
local function world(size)
    local w={player={x=100,y=100,z=7,health=100,maxHealth=100,mana=0},targetId=0,creatures={},tiles={}}
    for y=99,99+size do for x=99,99+size do
        w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,stepable=true,blocksSight=false,items={}}
    end end
    return w
end
local function tile(w,x,y)
    for _,t in ipairs(w.tiles) do if t.x==x and t.y==y then return t end end
end
local p={diagonalWalking=false,route={{x=104,y=100,z=7}},loot={enabled=false},skin={enabled=false}}
local function session(w,profile)
    local s=Hunt.session();s.routeStartResolved=true;Hunt.next(profile or p,s,w,0);return s
end
do
    local clear=world(7)
    tile(clear,101,101).walkable=false
    local first=session(clear)
    assert(first.terrainGraph.routeMisses==1,'optimal clean route skips a redundant field search')
    tile(clear,101,100).walkable=false
    p.passableShortcuts=false
    assert(session(clear).terrainGraph.routeMisses==1,'disabled shortcuts skip a redundant field search')
    p.passableShortcuts=true
    assert(session(clear).terrainGraph.routeMisses==2,'detour still compares an enabled shortcut')
    p.passableShortcuts=nil
end
do
    -- Two observations on the same static floor, with an unseen strip
    -- between them. The destination is known but initially disconnected.
    local goal={x=62544,y=31763,z=6}
    local profile={diagonalWalking=false,passableShortcuts=false,
        route={{x=62537,y=31797,z=6},{x=62524,y=31774,z=6},goal,{x=62590,y=31765,z=6}}}
    local function view(x,y)
        local w={player={x=x,y=y,z=6,health=100,maxHealth=100,mana=0},targetId=0,creatures={},tiles={}}
        for dy=-6,6 do for dx=-8,8 do
            w.tiles[#w.tiles+1]={x=x+dx,y=y+dy,z=6,walkable=true,stepable=true,blocksSight=false,items={}}
        end end
        return w
    end
    local s=Hunt.session();s.index=3;s.routeStartResolved=true
    Hunt.next(profile,s,view(62552,31768),0)
    local x,y=62524,31775
    s.checkpoint={x=x,y=y,z=6};s.recoveryTried=true
    local enclosed=view(x,y)
    for _,t in ipairs(enclosed.tiles) do
        if math.abs(t.x-x)+math.abs(t.y-y)==1 then t.walkable=false;t.stepable=false end
    end
    assert(Hunt.next(profile,s,enclosed,10).kind=='wait','no intermediate step through a sealed exit')
    local occupied=view(x,y)
    occupied.creatures={{kind='player',id=28,name='Other',x=x+1,y=y,z=6,healthPercent=100}}
    local detour=Hunt.next(profile,s,occupied,20)
    assert(detour.kind=='step' and detour.key~='RIGHT','visible approach respects an occupied tile')
    for i=1,32 do
        local w=view(x,y)
        local a=Hunt.next(profile,s,w,i*180)
        assert(a.kind=='step' and s.index==3 and not s.recovery,'must keep walking toward disconnected waypoint 3')
        local d=moves[a.key];x=x+d[1];y=y+d[2]
        assert(tile(w,x,y).walkable,'intermediate movement requires a visible walkable tile')
    end
    assert(x==goal.x and y==goal.y,'recovery reaches the exact destination')
    Hunt.next(profile,s,view(x,y),6000)
    assert(s.index==4,'advance only after waypoint 3 is reached')
    bot.log('PASS: disconnected observations recover waypoint 3 in 32 steps on unchanged terrain')
end
do
    local w=world(7)
    local goal=tile(w,104,100)
    goal.walkable=false;goal.stepable=false
    local s=session(w)
    Hunt.next(p,s,w,5100)
    assert(s.routeRetryAt>5100,'blocked waypoint backs off')
    goal.walkable=true
    assert(Hunt.next(p,s,w,5110).key=='RIGHT','new evidence interrupts route retry cooldown')
end
local function query(s,w,goal,fields,diagonal,blocked)
    local cached={player=w.player,tiles=s.terrainList,creatures=w.creatures,_terrainGraph=s.terrainGraph,_cacheRoute=true,_pathBlocked=blocked}
    local fresh={player=w.player,tiles=s.terrainList,creatures=w.creatures,_terrainGraph=s.terrainGraph,_pathBlocked=blocked}
    local a,b,c=Hunt.path(cached,goal,0,nil,true,fields,diagonal)
    local x,y,z=Hunt.path(fresh,goal,0,nil,true,fields,diagonal)
    assert(a==x and b==y and c==z,'cached route differs at '..w.player.x..':'..w.player.y..' to '..goal.x..':'..goal.y..
        ': '..tostring(a)..'/'..tostring(c)..' versus '..tostring(x)..'/'..tostring(z)..'; diagonal='..tostring(diagonal)..'; fields='..tostring(fields))
    return a,b,c
end
local w=world(9);local s=session(w);local graph=s.terrainGraph
assert(graph.routeMisses==1 and graph.pathCache and graph.pathCache.steps==4,'a complete ordinary route is cached after its first evaluation')
local action=Hunt.next(p,s,w,100)
assert(action.key=='RIGHT' and action.intent=='route: waypoint 1' and action.reason==nil and graph.routeHits==1 and graph.routeMisses==1,'unchanged observations reuse the route and identify movement without changing decision reasons')
w.player.x=101
assert(query(s,w,p.route[1],false,false)=='RIGHT' and graph.routeSuffixHits==1 and graph.routeMisses==1,'an observed step reuses the exact remaining route suffix')
w.player.x=100
assert(query(s,w,p.route[1],false,false)=='RIGHT' and graph.routeMisses==1,'returning on a later lap can reuse the original learned segment')

local misses=graph.routeMisses
w.creatures={{x=101,y=100,z=7,kind='player',healthPercent=100}}
assert(query(s,w,p.route[1],false,false)=='UP' and graph.routeMisses==misses+1,'new occupancy forces a fresh route rather than following a stale edge')
w.creatures={}
assert(query(s,w,p.route[1],false,false)=='RIGHT' and graph.routeMisses==misses+2,'a departed blocker restores a shorter route on the next decision')
assert(query(s,w,p.route[1],false,false,{[101+100*65536]=true})=='UP','failed-step exclusions invalidate an otherwise reusable route')
assert(query(s,w,p.route[1],false,false)=='RIGHT','expired exclusions do not poison the cached segment')
local changed=tile(w,101,100);changed.walkable=false;changed.stepable=false
local invalidations=graph.routeInvalidations or 0
Hunt.next(p,s,w,200)
assert(graph.routeInvalidations==invalidations+1 and query(s,w,p.route[1],false,false)=='UP','a changed wall invalidates route chains through the learned graph revision')
changed.stepable=true;Hunt.next(p,s,w,300)
assert(query(s,w,p.route[1],false,false)=='UP' and query(s,w,p.route[1],true,false)=='RIGHT','clean and field routes use separate cache entries')
changed.stepable=false;changed.emergencyOnly=true;changed.emergencyStepable=true;Hunt.next(p,s,w,400)
assert(query(s,w,p.route[1],true,false)=='UP' and query(s,w,p.route[1],'emergency',false)=='RIGHT','emergency route entries cannot leak into ordinary navigation')

-- A matching geometry revision is necessary but not sufficient. Validate
-- all remaining destinations and diagonal corners before reusing a suffix.
w=world(9);s=session(w);graph=s.terrainGraph
local diagonalGoal={x=104,y=104,z=7}
query(s,w,diagonalGoal,false,true)
local corner=101+100*65536;graph.clean[corner]=false
query(s,w,diagonalGoal,false,true)
graph.clean[corner]=true;graph.updates=graph.updates+1
query(s,w,diagonalGoal,false,true)
graph.clean[102+102*65536]=false
query(s,w,diagonalGoal,false,true)
graph.clean[102+102*65536]=true;graph.updates=graph.updates+1

-- The cache has a hard bound even when an editor visits many destinations.
w=world(20);s=session(w);graph=s.terrainGraph
for y=100,105 do for x=100,115 do query(s,w,{x=x,y=y,z=7},false,false) end end
assert(#graph.pathCache.order<=16 and graph.pathCache.steps<=2048,'route memory remains bounded across changing goals')

-- Repeated traversal must preserve the planner's directional tie rules,
-- including diagonal paths whose suffix acquires a cardinal preference.
local seed=179;local comparisons=0
local function random(n) seed=(seed*48271)%2147483647;return seed%n end
for fixture=1,40 do
    w=world(10)
    for _,t in ipairs(w.tiles) do
        local kind=random(8)
        if t.x>100 and t.x<108 and t.y>100 and t.y<108 then
            t.walkable=kind>2;t.stepable=kind>1;t.emergencyStepable=kind>0
        end
    end
    s=session(w)
    for _,diagonal in ipairs({false,true}) do for _,fields in ipairs({false,true,'emergency'}) do
        w.player.x=100;w.player.y=100
        local goal={x=108,y=108,z=7};local previous=false
        for n=1,40 do
            local key,arrived,steps=query(s,w,goal,fields,diagonal)
            local repeatedKey,repeatedArrived,repeatedSteps=query(s,w,goal,fields,diagonal)
            assert(key==repeatedKey and arrived==repeatedArrived and steps==repeatedSteps,'duplicate reads reuse the same route result')
            comparisons=comparisons+2
            if arrived or not key then break end
            assert(type(steps)=='number' and (not previous or type(previous)=='number'),'route lengths must be numeric: '..type(steps)..'/'..type(previous))
            assert(not previous or steps==previous-1,'following a cached suffix makes shortest-path progress without revisiting an old tile')
            previous=steps;local delta=moves[key];w.player.x=w.player.x+delta[1];w.player.y=w.player.y+delta[2]
        end
    end end
end
bot.log('PASS: bounded route and suffix caches preserve '..comparisons..' fresh-search comparisons, blockers, failed moves, geometry changes, mode separation, corner checks and movement intents')
