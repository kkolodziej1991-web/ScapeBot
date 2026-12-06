local function world()
    local w={player={x=100,y=100,z=7,health=100,maxHealth=100,mana=0},targetId=0,creatures={},tiles={}}
    for y=99,103 do for x=99,105 do
        w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,stepable=true,blocksSight=false,items={}}
    end end
    return w
end
local p={diagonalWalking=false,route={{x=104,y=100,z=7}},loot={enabled=false},skin={enabled=false}}
local path=Hunt.path
local calls=0
Hunt.path=function(...) calls=calls+1; return path(...) end
local w=world();local s=Hunt.session();s.routeStartResolved=true
local a=Hunt.next(p,s,w,100)
assert(a.kind=='step' and a.key=='RIGHT' and calls==1,'clean route searches its graph once')
w=world();s=Hunt.session();s.routeStartResolved=true;calls=0
for _,t in ipairs(w.tiles) do if t.x==102 and t.y==100 then t.walkable=false end end
a=Hunt.next(p,s,w,100)
assert(a.kind=='step' and a.key=='RIGHT' and calls==2,'stepable shortcut still competes with clean detour: '..tostring(a.kind)..'/'..tostring(a.key)..'/'..calls)
w=world();s=Hunt.session();s.routeStartResolved=true;calls=0
w._reachableFields={{x=104,y=100,z=7}}
a=Hunt.next(p,s,w,100)
assert(w._reachableFields==nil,'field reachability cannot leak from an earlier world snapshot')
Hunt.path=path
bot.log('PASS: navigation avoids duplicate graphs, retains field shortcuts and expires snapshot reachability')

w=world()
local directKey,directArrived,directSteps=Hunt.path(w,{x=104,y=102,z=7},0,nil,true,nil,true)
assert(directKey=='UP_RIGHT' and not directArrived and directSteps==4,'optimal open-map proof preserves the existing BFS direction tie order')
directKey,directArrived,directSteps=Hunt.path(w,{x=100,y=103,z=7},0,nil,true,nil,true)
assert(directKey=='DOWN' and not directArrived and directSteps==3,'an equal-length straight route retains cardinal movement')
for _,t in ipairs(w.tiles) do if t.x==102 and t.y==100 then t.walkable=false;t.stepable=false end end
directKey,directArrived,directSteps=Hunt.path(w,{x=104,y=102,z=7},0,nil,true,nil,true)
assert(directKey=='DOWN_RIGHT' and not directArrived and directSteps==4,'a dead end in the monotone proof falls back to the complete shortest-path search')
bot.log('PASS: exact-route shortcut proves shortest paths while preserving direction ties, cardinal preference and obstacle fallback')

-- Replay confirmed A/B movement from the client while a corpse approach and
-- route keep choosing opposite directions. Repeated unchanged reads alone
-- must not count as movement, and combat must still interrupt immediately.
w=world();s=Hunt.session();s.routeStartResolved=true
local corpse={x=99,y=100,z=7,id=4130,instance='loop-body',expires=600000}
s.localPickup={corpse=corpse,started=0}
for i=1,5 do
    w.player.x=i%2==1 and 100 or 101
    local step={kind='step',key=i%2==1 and 'RIGHT' or 'LEFT',corpse=corpse}
    assert(Hunt.guardNavigationLoop(p,s,w,i*100,step)==step,'ordinary observed movement remains available before loop evidence')
    assert(Hunt.guardNavigationLoop(p,s,w,i*100+1,step)==step,'duplicate snapshot does not advance the movement history')
end
w.player.x=101
a=Hunt.guardNavigationLoop(p,s,w,600,{kind='step',key='LEFT',corpse=corpse})
assert(a.kind=='wait' and corpse.retryAt==5600 and s.localPickup==nil,'confirmed alternating pickup loop releases the route and retains corpse for retry')
assert(s.failedMoves['100:100:7'].untilTime==2100 and s.index==1,'loop temporarily avoids the repeated step without skipping a waypoint')
assert(string.find(s.diagnostics[#s.diagnostics],'Navigation loop:',1,true),'loop diagnostic identifies both positions and waypoint')
s.routeStartResolved=true
assert(Hunt.next(p,s,w,625).key=='RIGHT','after a pickup loop the planner can continue toward the retained route')
s=Hunt.session();w=world()
for i=1,5 do w.player.x=i%2==1 and 100 or 101;Hunt.guardNavigationLoop(p,s,w,i*100,{kind='step',key='LEFT'}) end
w.player.x=101;a={kind='step',key='RIGHT'}
assert(Hunt.guardNavigationLoop(p,s,w,600,a)==a,'new route exit is used immediately instead of interrupting an already resolved loop')
s=Hunt.session();w=world()
for i=1,5 do w.player.x=i%2==1 and 100 or 101;Hunt.guardNavigationLoop(p,s,w,i*100,{kind='step',key='LEFT'}) end
w.targetId=17;w.player.x=101
a={kind='step',key='LEFT'}
assert(Hunt.guardNavigationLoop(p,s,w,600,a)==a and s.navigationLoop==nil,'combat movement bypasses and clears route oscillation detection')
s=Hunt.session();w=world()
for i=1,5 do w.player.x=i%2==1 and 100 or 101;Hunt.guardNavigationLoop(p,s,w,i*100,{kind='step',key='LEFT'}) end
w.player.x=101;a={kind='step',key='LEFT',stairs=true}
assert(Hunt.guardNavigationLoop(p,s,w,600,a)==a and s.navigationLoop==nil,'recorded stair input is never suppressed by the loop guard')
bot.log('PASS: observed navigation loops are bounded without delaying combat or recorded stairs')

-- Successful movement through a short circuit is still a stalled route.
-- All circuits use legal adjacent steps; diagonal movement permits odd laps.
local circuits={
    {{100,100},{101,100},{100,101}},
    {{100,100},{101,100},{101,101},{100,101}},
    {{100,100},{101,100},{102,101},{101,102},{100,101}},
    {{100,100},{101,100},{102,100},{102,101},{101,101},{100,101}}
}
local keys={['1:0']='RIGHT',['-1:0']='LEFT',['0:1']='DOWN',['0:-1']='UP',
    ['1:1']='DOWN_RIGHT',['-1:1']='DOWN_LEFT',['1:-1']='UP_RIGHT',['-1:-1']='UP_LEFT'}
local function circuitStep(circuit,index)
    local current=circuit[(index-1)%#circuit+1]
    local following=circuit[index%#circuit+1]
    return {kind='step',key=keys[(following[1]-current[1])..':'..(following[2]-current[2])]}
end
for _,circuit in ipairs(circuits) do
    s=Hunt.session();w=world()
    for i=1,#circuit*3-1 do
        local current=circuit[(i-1)%#circuit+1];w.player.x=current[1];w.player.y=current[2]
        local step=circuitStep(circuit,i)
        assert(Hunt.guardNavigationLoop(p,s,w,i*100,step)==step,'a circuit is not suppressed before three complete observed laps')
    end
    local current=circuit[#circuit];w.player.x=current[1];w.player.y=current[2]
    local step=circuitStep(circuit,#circuit*3);local spell={key='F1'};step.spell=spell
    a=Hunt.guardNavigationLoop(p,s,w,#circuit*300,step)
    assert(a.kind=='wait' and a.spell==spell and s.index==1,'three observed laps interrupt the circuit and preserve the due spell and waypoint')
    assert(s.failedMoves['100:100:7'],'the circuit entry is temporarily quarantined for replanning')
end

-- A blocked corridor may need retracing. Distinct observations that happen
-- to revisit tiles must never be mistaken for three identical complete laps.
s=Hunt.session();w=world()
for i=1,80 do
    w.player.x=100+i;w.player.y=100
    local step={kind='step',key='RIGHT'}
    assert(Hunt.guardNavigationLoop(p,s,w,i*100,step)==step,'ordinary forward progress remains available')
    assert(#s.navigationLoop.positions<=18,'loop observation storage remains bounded')
end
s=Hunt.session();w=world()
for i=1,5 do w.player.x=i%2==1 and 100 or 101;Hunt.guardNavigationLoop(p,s,w,i*100,{kind='step',key='LEFT'}) end
w.player.x=101;a={kind='step',key='LEFT'}
assert(Hunt.guardNavigationLoop(p,s,w,6000,a)==a and #s.navigationLoop.positions==1,'old movement evidence expires after a quiet interval')
s=Hunt.session();w=world()
for i=1,5 do w.player.x=i%2==1 and 100 or 101;Hunt.guardNavigationLoop(p,s,w,i*100,{kind='step',key='LEFT'}) end
s.index=2;local shifted={route={p.route[1],{x=104,y=101,z=7}}}
w.player.x=101;a={kind='step',key='LEFT'}
assert(Hunt.guardNavigationLoop(shifted,s,w,600,a)==a and #s.navigationLoop.positions==1,'advancing a waypoint resets old circuit evidence')
s=Hunt.session();w=world()
local entry={route={{x=100,y=100,z=7,transition={key='DOWN',toZ=8}}}}
for i=1,5 do w.player.x=i%2==1 and 100 or 101;Hunt.guardNavigationLoop(entry,s,w,i*100,{kind='step',key='LEFT'}) end
w.player.x=101;a=Hunt.guardNavigationLoop(entry,s,w,600,{kind='step',key='LEFT'})
assert(a.kind=='wait' and not s.failedMoves,'a recorded stair entry is never marked blocked by loop recovery')
bot.log('PASS: three-to-six-tile navigation circuits are bounded; storage, spell delivery, waypoint changes and stair entries remain safe')
