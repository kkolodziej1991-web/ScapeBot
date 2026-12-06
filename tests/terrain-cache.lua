local function world()
    local w={player={x=100,y=100,z=7,health=100,maxHealth=100,mana=0},targetId=0,creatures={},tiles={}}
    for y=98,104 do for x=99,106 do
        w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,stepable=true,blocksSight=false,items={}}
    end end
    return w
end
local function tile(w,x,y)
    for _,t in ipairs(w.tiles) do if t.x==x and t.y==y then return t end end
end
local p={diagonalWalking=false,route={{x=104,y=100,z=7}},loot={enabled=false},skin={enabled=false}}
local function session(w)
    local s=Hunt.session();s.routeStartResolved=true;Hunt.next(p,s,w,0);return s
end
local function compare(s,w,goal,fields,diagonal,explore,blocked)
    goal=goal or p.route[1]
    local cached={player=w.player,creatures=w.creatures,tiles=s.terrainList,_terrainGraph=s.terrainGraph,_pathBlocked=blocked}
    local fresh={player=w.player,creatures=w.creatures,tiles=s.terrainList,_pathBlocked=blocked}
    local a,b,c=Hunt.path(cached,goal,0,nil,explore,fields,diagonal)
    local x,y,z=Hunt.path(fresh,goal,0,nil,explore,fields,diagonal)
    assert(a==x and b==y and c==z,'learned terrain graph must match a fresh passability graph')
    return a,b,c
end
local w=world();local s=session(w);local graph=s.terrainGraph
assert(graph and graph.source==s.terrainList and graph.count==#w.tiles and s.terrainGraphBuilds==1,'the first observation builds one learned terrain graph')
local updates,hits=graph.updates,graph.hits
assert(Hunt.next(p,s,w,100).key=='RIGHT','learned geometry keeps the ordinary route direction')
assert(s.terrainGraph==graph and graph.updates==updates and graph.hits>hits and s.terrainGraphBuilds==1,'unchanged observations reuse graph entries and path lookups')

local changed=tile(w,101,100);changed.walkable=false;changed.stepable=false
Hunt.next(p,s,w,200)
assert(graph.updates==updates+1 and graph.clean[101+100*65536]==false and graph.additionalStepable==0,'a fresh wall immediately invalidates its learned passability')
assert(compare(s,w)=='UP','the changed wall cannot be crossed by a cached route')
changed.stepable=true;Hunt.next(p,s,w,300)
assert(graph.updates==updates+2 and graph.additionalStepable==1,'a newly passable field updates both route modes and the field counter')
assert(compare(s,w,nil,false)=='UP' and compare(s,w,nil,true)=='RIGHT','clean and field routes remain distinct')
changed.stepable=false;changed.emergencyOnly=true;changed.emergencyStepable=true;Hunt.next(p,s,w,400)
assert(graph.additionalStepable==0 and graph.emergency[101+100*65536] and not graph.fields[101+100*65536],'emergency lava is never promoted to an ordinary field')
assert(compare(s,w,nil,false)=='UP' and compare(s,w,nil,true)=='UP' and compare(s,w,nil,'emergency')=='RIGHT','only explicit emergency escape may plan over lava')
changed.walkable=true;changed.stepable=true;changed.emergencyOnly=false;changed.emergencyStepable=nil;Hunt.next(p,s,w,500)
assert(compare(s,w)=='RIGHT' and graph.additionalStepable==0 and s.terrainGraphBuilds==1,'reopened terrain updates incrementally without rebuilding the graph')

updates=graph.updates
w.creatures={{x=101,y=100,z=7,kind='player',healthPercent=100}}
assert(compare(s,w)=='UP','current player occupancy blocks the learned route')
w.creatures[1].x=102
assert(compare(s,w)=='UP','current occupancy is read again when a creature moves')
w.creatures={}
assert(compare(s,w)=='RIGHT' and graph.updates==updates and graph.clean[101+100*65536],'departed creatures never poison the learned geometry')
w.creatures={{x=101,y=100,z=8,kind='monster',healthPercent=100},
    {x=101,y=100,z=7,kind='monster',healthPercent=0},
    {x=101,y=100,z=7,kind='monster',healthPercent=100,removed=true}}
assert(compare(s,w)=='RIGHT','other floors, dead and removed creatures do not occupy this route')
w.creatures={}
assert(compare(s,w,nil,false,false,false,{[101+100*65536]=true})=='UP','temporary exclusions affect only their current call')
assert(compare(s,w)=='RIGHT' and graph.clean[101+100*65536],'temporary exclusions leave static geometry intact')
local _,unknownArrived,unknownSteps=compare(s,w,{x=120,y=120,z=7},false,false,false)
assert(not unknownArrived and unknownSteps==nil,'an unknown destination is never claimed to have a complete route')
compare(s,w,{x=120,y=120,z=7},false,false,true)

-- Movement feedback temporarily changes the legacy tile view as well. The
-- incremental graph stays static and receives the same per-decision overlay.
w.failedStep={x=100,y=100,z=7,key='RIGHT',sequence=1}
local action=Hunt.next(p,s,w,600)
assert(action.key=='UP' and graph.clean[101+100*65536] and s.terrain['101:100:7'].walkable,'unconfirmed movement is avoided without corrupting learned flags')
assert(w._pathBlocked==nil,'decision-local exclusions cannot leak into a reused observation')
w.failedStep=nil;action=Hunt.next(p,s,w,2200)
assert(action.key=='RIGHT' and s.terrainGraph==graph and graph.updates==updates,'expired movement quarantine needs no graph rebuild')

-- A diagnostic replay retains old offscreen terrain but intentionally drops
-- derived caches. Its first observation must reconstruct all remembered cells.
local rememberedCount=graph.count;local visible=w.tiles;w.tiles={tile(w,100,100),tile(w,101,100)}
s.terrainGraph=nil;Hunt.next(p,s,w,2300)
assert(s.terrainGraphBuilds==2 and s.terrainGraph.count==rememberedCount and compare(s,w)=='RIGHT','a cold replay rebuilds all remembered terrain, including offscreen cells')
graph=s.terrainGraph
Hunt.resume(p,s,w,2400)
assert(s.terrainGraph==graph and s.terrainList==graph.source,'same-floor pause retains learned geometry')
w.tiles[2].walkable=false;w.tiles[2].stepable=false;Hunt.next(p,s,w,2500)
assert(s.terrainGraph==graph and not graph.clean[101+100*65536] and compare(s,w)=='UP','fresh terrain after a pause overrides the retained graph')
w.tiles=visible

local floorProfile={diagonalWalking=false,route={{x=104,y=100,z=8}},loot={enabled=false},skin={enabled=false}}
w.player.z=8;for _,t in ipairs(w.tiles) do t.z=8 end
Hunt.next(floorProfile,s,w,2600)
assert(s.terrainGraph~=graph and s.terrainGraph.floor==8 and s.terrainGraphBuilds==3 and s.terrainFloor==8,'a floor change starts a new geometry graph')
graph=s.terrainGraph;s.terrainCount=4097;Hunt.next(floorProfile,s,w,2700)
assert(s.terrainGraph~=graph and s.terrainGraphBuilds==4 and s.terrainGraph.count==#w.tiles,'the terrain memory limit invalidates the old graph')

-- Cached and uncached searches must keep identical tie and corner behavior,
-- including dynamic occupancy on an otherwise unknown frontier coordinate.
w=world();s=session(w)
for _,diagonal in ipairs({false,true}) do for _,fields in ipairs({false,true,'emergency'}) do
    for y=97,105 do for x=98,107 do
        compare(s,w,{x=x,y=y,z=7},fields,diagonal,true)
    end end
end end
w.creatures={{x=107,y=100,z=7,kind='player',healthPercent=100}}
compare(s,w,{x=107,y=100,z=7},false,false,true)
bot.log('PASS: incremental learned terrain reuses unchanged graphs and invalidates walls, fields, lava, occupancy, failed moves, floors, pause and replay correctly')
