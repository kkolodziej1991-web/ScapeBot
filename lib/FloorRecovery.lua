-- Recovery from unplanned floor changes. This module chooses a recorded route
-- point; all subsequent walking/stair inputs still use the normal hunt guards.
FloorRecovery = {}
local R=FloorRecovery
local function cell(v) return v.x..':'..v.y..':'..v.z end
local function distance(a,b) return math.max(math.abs(a.x-b.x),math.abs(a.y-b.y)) end
local directions={{0,-1},{1,0},{0,1},{-1,0}}

function R.choose(p,s,w)
    local player=w.player
    -- A stair can briefly report its destination floor and then put the
    -- player back on the recorded source tile (blocked landing, latency or a
    -- server correction).  At that point advance() has already selected the
    -- next-floor waypoint.  Re-arm the exact preceding transition instead of
    -- choosing an earlier same-floor waypoint and oscillating toward it.
    local previous=s.index-1;if previous<1 then previous=#p.route end
    local source=p.route[previous]
    local transition=source and source.transition
    local destination=transition and (transition.to and transition.to.z or transition.toZ)
    local expected=s.floorRecovery and s.floorRecovery.expected or p.route[s.index].z
    if transition and source.z==player.z and destination==expected and distance(player,source)<=1 then
        return previous,'returned to previous stair source; transition will retry'
    end
    local candidates={}
    for offset=0,#p.route-1 do
        local index=((s.index-1+offset)%#p.route)+1
        if p.route[index].z==player.z then candidates[#candidates+1]=index end
    end
    if #candidates==0 then return end
    local tiles=(s.terrainFloor==player.z and s.terrainList) or w.tiles
    local allowed={}
    for _,t in ipairs(tiles) do if t.z==player.z then allowed[cell(t)]=t.walkable or t.stepable or false end end
    -- Terrain connectivity only: a monster temporarily blocking a corridor
    -- must not prevent rejoining the route and handling that monster normally.
    local seen={[cell(player)]=true};local queue={player};local first=1
    while first<=#queue and first<=4096 do
        local at=queue[first];first=first+1
        for _,d in ipairs(directions) do
            local next={x=at.x+d[1],y=at.y+d[2],z=player.z};local k=cell(next)
            if allowed[k] and not seen[k] and #queue<4096 then seen[k]=true;queue[#queue+1]=next end
        end
    end
    local nearest,nearestDistance
    -- Prefer continuation in recorded route order over skipping a reachable
    -- room just because a later stair happens to be closer to the landing.
    for _,index in ipairs(candidates) do
        local point=p.route[index]
        if seen[cell(point)] then return index,'connected recorded waypoint' end
        if allowed[cell(point)]==nil and (not nearest or distance(player,point)<nearestDistance) then
            nearest=index;nearestDistance=distance(player,point)
        end
    end
    if nearest then
        -- A distant recorded waypoint can use the same known frontier as
        -- ordinary route walking. No key across an unknown tile is invented.
        local nav={player=player,creatures={},tiles=tiles}
        local key=Hunt.path(nav,p.route[nearest],0,nil,true,true)
        if key then return nearest,'known approach toward recorded waypoint' end
    end
end

local function resetNavigation(s,player,now)
    for _,key in ipairs({'transition','afterStair','recovery','recoveryTried','returning','restUntil',
        'routeRetryAt','routeBlockCount','routeBlockReportAt','travelGoal','travelAt','passedWaypoint',
        'lootRoutePass','visitedRoute','localPickup','lootDetouring','corpseHold','stackMove',
        'active','focus','spellFocusId','spellTarget','retargeting','kiting','missingTarget','acquireCandidate','acquireRetryAt',
        'wallClearAt','wallClearAttempts','waitingCorpse','waitingHold'}) do s[key]=nil end
    s.attackAttempts=0;s.progressAt=now;s.lastPosition=cell(player);s.navigating=false
    s.checkpoint={x=player.x,y=player.y,z=player.z}
end

function R.action(p,s,w,now,expected,reason)
    if s.lootOwner or (w.lootOwner and w.lootOwner~='') then
        return {kind='cancelLoot',corpse=s.lootOwner,reason='floor recovery: close owned corpse before rejoining route'}
    end
    local player=w.player;local r=s.floorRecovery
    if r and player.z==r.expected then
        s.floorRecovery=nil
        return {kind='log',message='Floor recovery: expected floor restored at '..cell(player)..'; continuing waypoint '..s.index}
    end
    if not r or r.floor~=player.z then
        r={floor=player.z,expected=expected or (r and r.expected) or p.route[s.index].z,
            since=now,clearAttempts=0,clearAt=now,checkAt=now,reportAt=now+5000}
        s.floorRecovery=r
        return {kind='log',message='Floor recovery: '..(reason or 'unplanned floor change')..'; waypoint '..s.index..
            ' expected floor '..r.expected..', observed '..cell(player)..'; keeping session and corpse tasks active'}
    end
    if w.targetId~=0 and r.clearAttempts<3 and now>=r.clearAt then
        r.clearAttempts=r.clearAttempts+1;r.clearAt=now+500
        return {kind='key',key='COMMA',ms=20,reason='floor recovery: cancel stale attack/chase'}
    end
    if player.walking or now-r.since<100 then return {kind='wait',ms=25,reason='floor recovery: confirm settled floor'} end
    if now<r.checkAt and r.position==cell(player) then return {kind='wait',ms=100,reason='floor recovery: waiting for connected recorded route'} end
    r.position=cell(player);r.checkAt=now+500
    local index,evidence=R.choose(p,s,w)
    if index then
        local previous=s.index
        resetNavigation(s,player,now);s.index=index;s.floorRecovery=nil
        return {kind='log',message='Floor recovery: rejoined waypoint '..index..' on floor '..player.z..' from '..cell(player)..
            ' ('..evidence..'; previous waypoint '..previous..'); round '..s.round..' and corpse tasks retained'}
    end
    if now>=r.reportAt then
        r.reportAt=now+5000
        return {kind='log',message='Floor recovery waiting at '..cell(player)..': no connected recorded waypoint on floor '..player.z..
            '; retrying as map changes, F9 for manual control'}
    end
    return {kind='wait',ms=100,reason='floor recovery: waiting for connected recorded route'}
end
