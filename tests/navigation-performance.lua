-- No gameplay inputs. Includes accumulated terrain rather than only a new session.
for _,size in ipairs({15,31,61}) do
    local w={player={x=100,y=100,z=7,health=100,maxHealth=100,mana=0},targetId=0,creatures={},tiles={}}
    for y=100,100+size-1 do for x=100,100+size-1 do
        w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,stepable=true,blocksSight=false,items={}}
    end end
    local p={diagonalWalking=true,route={{x=100+size-2,y=100+size-2,z=7}},loot={enabled=false},skin={enabled=false}}
    local s=Hunt.session();s.routeStartResolved=true
    local samples={}
    for n=1,10 do
        local started=World.now();local a=Hunt.next(p,s,w,n*100);samples[n]=World.now()-started
        assert(a.kind=='step' and a.key=='DOWN_RIGHT')
    end
    table.sort(samples)
    bot.log('Accumulated route terrain '..#w.tiles..' tiles: median='..samples[5]..' ms; p90='..samples[9]..' ms')
end

-- Geometry learned on earlier route segments is much larger than the current
-- observation. Keep the warmed memory identical while reading only 221 tiles.
for _,size in ipairs({15,31,61}) do
    local offset=100-math.floor(size/2)
    local w={player={x=100,y=100,z=7,health=100,maxHealth=100,mana=0},targetId=0,creatures={},tiles={}}
    for y=offset,offset+size-1 do for x=offset,offset+size-1 do
        w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,stepable=true,blocksSight=false,items={}}
    end end
    local p={diagonalWalking=true,route={{x=offset+size-2,y=offset+size-2,z=7}},loot={enabled=false},skin={enabled=false}}
    local s=Hunt.session();s.routeStartResolved=true;Hunt.next(p,s,w,0)
    local visible={}
    for _,t in ipairs(w.tiles) do if t.x>=92 and t.x<=108 and t.y>=94 and t.y<=106 then visible[#visible+1]=t end end
    w.tiles=visible
    local samples={}
    for n=1,30 do
        local started=World.now();local a=Hunt.next(p,s,w,n*100);samples[n]=World.now()-started
        assert(a.kind=='step' and a.key=='DOWN_RIGHT')
    end
    table.sort(samples)
    local graph=s.terrainGraph
    bot.log('Warm route memory '..s.terrainCount..' / '..#visible..' visible tiles: median='..samples[15]..' ms; p90='..samples[27]..' ms'..
        (graph and '; graph builds='..s.terrainGraphBuilds..'; updated cells='..graph.updates..'; cached searches='..graph.hits or ''))
end
