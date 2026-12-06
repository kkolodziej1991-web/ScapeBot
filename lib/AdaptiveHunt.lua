-- Optional, bounded observations. Preferences break equal planner scores only.
AdaptiveHunt = {}
local A=AdaptiveHunt
local function cell(v) return v.x..':'..v.y..':'..v.z end
local function distance(a,b)
    if a.z~=b.z then return math.huge end
    return math.max(math.abs(a.x-b.x),math.abs(a.y-b.y))
end
function A.context(p,name)
    local parts={'adaptive-v1',name or '',p.targetMode or 'all',table.concat(p.targets or {},',')}
    for _,v in ipairs(p.route) do
        local t=v.transition
        parts[#parts+1]=cell(v)..(t and ('/'..t.key..'/'..(t.to and cell(t.to) or tostring(t.toZ))) or v.step and ('/'..v.step) or '')
    end
    return table.concat(parts,'|')
end
function A.threatContext(p,w,threats)
    local names,set={},{}
    for _,c in ipairs(threats) do
        local name=c.name or '?'
        if not set[name] then names[#names+1]=name;set[name]=true end
    end
    table.sort(names)
    -- Exact enemy mix/count and live distance settings keep unlike encounters apart.
    return tostring(p.attackRange or 1)..'/'..tostring(p.kiteDistance or 3)..'/'..#threats..'/'..table.concat(names,',')
end
function A.observe(p,s,w,now)
    if not p.experimentalAdaptive then return end
    s.learning=s.learning or {}
    if now<(s.learnAt or 0) then return end
    s.learnAt=now+500
    local threats,target={},nil
    for _,c in ipairs(w.creatures) do
        if c.kind=='monster' and not c.removed and c.healthPercent>0 and not Hunt.deferred(p,s,w,c,now) and (distance(w.player,c)<=1 or Hunt.clearShot(w,w.player,c)) then
            threats[#threats+1]=c
            if c.id==w.targetId then target=c end
        end
    end
    local context=A.threatContext(p,w,threats)
    local key=cell(w.player)..'|'..context
    local old=s.learnLast
    local valid=#threats>0 and not s.transition and not s.recovery and not w.healingBlocksMovement
    local hp=100*w.player.health/math.max(1,w.player.maxHealth)
    -- Only a stationary interval in the same encounter is attributed to a tile.
    if valid and old and old.key==key and now-old.time<=1000 and old.maxHealth==w.player.maxHealth then
        local r=s.learning[key]
        if not r then
            local count,least,leastN=0,nil,math.huge
            for k,v in pairs(s.learning) do count=count+1;if v.n<leastN then least=k;leastN=v.n end end
            if count>=512 then s.learning[least]=nil end
            r={x=w.player.x,y=w.player.y,z=w.player.z,context=context,n=0,visits=0,loss=0,shots=0}
            s.learning[key]=r
        end
        if s.learnVisit~=key then r.visits=math.min(10000,r.visits+1);s.learnVisit=key end
        r.n=math.min(10000,r.n+1)
        local weight=1/math.min(32,r.n)
        -- Net HP drop is a proxy; healing can hide damage. Shots are opportunities, not hits.
        r.loss=r.loss+(math.max(0,old.hp-hp)*1000/(now-old.time)-r.loss)*weight
        local shot=target and distance(w.player,target)<=(p.attackRange or 1) and 1 or 0
        r.shots=r.shots+(shot-r.shots)*weight
    elseif not old or old.key~=key or not valid then s.learnVisit=nil end
    s.learnLast=valid and {key=key,hp=hp,time=now,maxHealth=w.player.maxHealth} or nil
end
function A.preference(p,s,w,now,threats)
    local context=A.threatContext(p,w,threats)
    local corpses={}
    if p.loot and p.loot.enabled then
        for _,c in ipairs(s.queue) do
            if not c.looted and now<c.expires and now>=(c.retryAt or 0) and distance(w.player,c)<=math.min(p.lootDistance or 3,6) then
                local t=w._tileLookup and w._tileLookup[cell(c)]
                if t then for _,item in ipairs(t.items) do
                    if item.id==c.id and item.instance==c.instance then corpses[#corpses+1]=c;break end
                end end
            end
            if #corpses>=16 then break end
        end
    end
    return function(pos)
        local value=0
        local r=(s.learning or {})[cell(pos)..'|'..context]
        if r and r.n>=6 and r.visits>=3 then value=r.shots*.25-math.min(1,r.loss/10) end
        local nearest=math.huge
        for _,c in ipairs(corpses) do
            if Hunt.clearShot(w,pos,c) then nearest=math.min(nearest,distance(pos,c)) end
        end
        if nearest<math.huge then value=value+1/(1+nearest) end
        return value
    end
end
function A.observeRoute(p,s,w)
    if not p.experimentalAdaptive or s.transition or s.forcedStep or s.returning or s.recovery or s.afterStair or s.restUntil then s.visitedRoute=nil;return end
    local visited=s.visitedRoute
    if not visited or visited.round~=s.round or visited.first>s.index or visited.last<s.index-1 then
        visited={round=s.round,first=s.index,last=s.index-1,positions={}};s.visitedRoute=visited
    end
    -- Consume only consecutive, actually visited points. Final point still needs normal arrival.
    local index=math.max(s.index,visited.last+1)
    local point=p.route[index]
    if index>=#p.route or not point or point.transition or point.step or distance(w.player,point)>1 then return end
    local tile=w._tileLookup[cell(point)]
    if tile and tile.walkable and Hunt.clearShot(w,w.player,point) then
        visited.last=index;visited.positions[index]={x=w.player.x,y=w.player.y,z=w.player.z}
    end
end
function A.passed(p,s)
    local v=s.visitedRoute
    if p.experimentalAdaptive and v and v.round==s.round and s.index>=v.first and s.index<=v.last and not s.returning and not s.transition and not s.recovery and not s.afterStair then return v.positions[s.index] end
end
