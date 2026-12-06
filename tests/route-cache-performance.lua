-- Planner-only traversal of known terrain. No game reads or gameplay input.
local moves={UP={0,-1},RIGHT={1,0},DOWN={0,1},LEFT={-1,0},UP_LEFT={-1,-1},UP_RIGHT={1,-1},DOWN_LEFT={-1,1},DOWN_RIGHT={1,1}}
for _,fixture in ipairs({{name='open',size=61,offset=70,goal={x=128,y=128,z=7},diagonal=true},
    {name='wall detour cardinal',size=31,offset=85,goal={x=112,y=108,z=7},diagonal=false},
    {name='wall detour diagonal',size=31,offset=85,goal={x=112,y=108,z=7},diagonal=true}}) do
    local w={player={x=100,y=100,z=7,health=100,maxHealth=100,mana=0},targetId=0,creatures={},tiles={}}
    for y=fixture.offset,fixture.offset+fixture.size-1 do for x=fixture.offset,fixture.offset+fixture.size-1 do
        local open=fixture.name=='open' or x~=104 or y>=113
        w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=open,stepable=open,blocksSight=not open,items={}}
    end end
    local p={diagonalWalking=fixture.diagonal,route={fixture.goal},loot={enabled=false},skin={enabled=false}}
    local s=Hunt.session();s.routeStartResolved=true;Hunt.next(p,s,w,0)
    local graph=s.terrainGraph;local reference=referencePath or Hunt.path
    for _,useCache in ipairs({false,true}) do
        graph.pathCache=nil;graph.routeHits=0;graph.routeSuffixHits=0;graph.routeMisses=0
        local samples={};local queries=0;local travelled=0
        for round=1,5 do
            w.player.x=100;w.player.y=100
            local routeWorld={player=w.player,creatures=w.creatures,tiles=s.terrainList,_terrainGraph=graph,_cacheRoute=useCache}
            local planner=useCache and Hunt.path or reference
            local started=World.now()
            for n=1,129 do
                local key,arrived,steps=planner(routeWorld,fixture.goal,0,nil,true,nil,fixture.diagonal);queries=queries+1
                if arrived then break end
                assert(key and steps and steps<=128,'the benchmark uses a complete bounded route')
                local repeated,repeatedArrived,repeatedSteps=planner(routeWorld,fixture.goal,0,nil,true,nil,fixture.diagonal);queries=queries+1
                assert(repeated==key and not repeatedArrived and repeatedSteps==steps,'repeated observations preserve their selected route')
                local delta=moves[key];w.player.x=w.player.x+delta[1];w.player.y=w.player.y+delta[2];travelled=travelled+1
            end
            samples[#samples+1]=World.now()-started
            assert(w.player.x==fixture.goal.x and w.player.y==fixture.goal.y,'the route reaches its actual destination')
        end
        table.sort(samples)
        bot.log('Known route traversal '..fixture.name..' / '..#w.tiles..' tiles, cache='..tostring(useCache)..
            ': median='..samples[3]..' ms; max='..samples[5]..' ms; queries='..queries..'; steps='..travelled..
            '; route hits/misses/suffix='..graph.routeHits..'/'..graph.routeMisses..'/'..graph.routeSuffixHits)
    end
end
