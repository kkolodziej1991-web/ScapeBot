-- Exhaustive unpruned search oracle for grouping and optimized BFS pruning.
local function cell(p) return p.x..':'..p.y..':'..p.z end
local function distance(a,b) if a.z~=b.z then return math.huge end;return math.max(math.abs(a.x-b.x),math.abs(a.y-b.y)) end
local function corpseTile(w,c) return w._tileLookup[cell(c)] end
local function corpseExists(w,c) local t=corpseTile(w,c);if t then for _,i in ipairs(t.items) do if (i.corpse or i.container) and i.id==c.id and i.instance==c.instance then return true end end end;return false end
local function covered(w,c) for _,v in ipairs(w.creatures) do if not v.removed and v.healthPercent>0 and cell(v)==cell(c) then return true end end;return cell(w.player)==cell(c) end
local function reference(p,s,w,now,routeGoal,target)
    local strict=p.lootBeforeRoute and p.loot and p.loot.enabled
    local movedUnder=false
    for _,c in ipairs(s.queue) do if c.movedByBot and not c.looted and distance(w.player,c)==0 then movedUnder=true end end
    local maxSteps=strict and math.min(256,#w.tiles) or 2*((p.lootDistance or 3)-1)
    if movedUnder then maxSteps=math.max(1,maxSteps) end
    local current=s.localPickup
    if current then
        local present=false
        for _,c in ipairs(s.queue) do if c==current.corpse then present=true end end
        local c=current.corpse
        if not present or distance(w.player,c)<=1 or distance(w.player,c)>(p.lootDistance or 3) or
            now>=c.expires or now<(c.retryAt or 0) or not corpseExists(w,c) or covered(w,c) then s.localPickup=nil
        elseif now-current.started>=math.max(3000,((p.lootDistance or 3)-1)*1000) then
            current.corpse.retryAt=now+5000; s.localPickup=nil; return nil
        end
    end
    if (not strict and not movedUnder and distance(w.player,routeGoal)==0) or w.player.z~=routeGoal.z then return nil end
    local wanted={}
    for _,c in ipairs(s.queue) do
        if (distance(w.player,c)>1 or (strict or c.movedByBot) and distance(w.player,c)==0) and distance(w.player,c)<=(p.lootDistance or 3) and now<c.expires and now>=(c.retryAt or 0) and corpseExists(w,c) and (not covered(w,c) or (strict or c.movedByBot) and distance(w.player,c)==0) then
            local n=0
            for _,i in ipairs(corpseTile(w,c).items) do if i.corpse or i.container then n=n+1 end end
            if n==1 or strict and n>1 then wanted[#wanted+1]=c end
        end
    end
    if #wanted==0 then return nil end
    -- With a larger queue, index which corpses can be used from each adjacent
    -- tile. Keep insertion order so equal-cost choices retain queue priority.
    local beside=nil
    local empty={}
    if #wanted>3 then
        beside={}
        for _,c in ipairs(wanted) do for dx=-1,1 do for dy=-1,1 do
            if dx~=0 or dy~=0 then
                local key=(c.x+dx)..':'..(c.y+dy)..':'..c.z
                if not beside[key] then beside[key]={} end
                beside[key][#beside[key]+1]=c
            end
        end end end
    end
    local allowed={}
    for _,t in ipairs(w.tiles) do if t.walkable and t.z==w.player.z then allowed[cell(t)]=true end end
    for _,c in ipairs(w.creatures) do if c.kind~='self' and not c.removed and c.healthPercent>0 then allowed[cell(c)]=nil end end
    allowed[cell(w.player)]=true
    local directions={{0,-1,'UP'},{1,0,'RIGHT'},{0,1,'DOWN'},{-1,0,'LEFT'}}
    local routeDistances={}
    -- Strict mode scores only distance to loot, never route-detour cost.
    if not strict and allowed[cell(routeGoal)] then
        local q={routeGoal}; local first=1; routeDistances[cell(routeGoal)]=0
        while first<=#q do
            local at=q[first]; first=first+1
            for _,d in ipairs(directions) do
                local next={x=at.x+d[1],y=at.y+d[2],z=at.z}; local k=cell(next)
                if allowed[k] and routeDistances[k]==nil then routeDistances[k]=routeDistances[cell(at)]+1; q[#q+1]=next end
            end
        end
    end
    local direct=routeDistances[cell(w.player)]
    local function safe(at)
        if not target then return true end
        if distance(at,target)>(p.attackRange or 1) or not Hunt.clearShot(w,at,target) then return false end
        local gap=math.min(p.kiteDistance or 3,p.attackRange or 1)
        for _,c in ipairs(w.creatures) do
            if Hunt.matches(p,c) and Hunt.clearShot(w,w.player,c) and distance(at,c)<math.min(gap,distance(w.player,c)) then return false end
        end
        return true
    end
    local best,bestScore
    local queue={{x=w.player.x,y=w.player.y,z=w.player.z,depth=0}}; local first=1; local seen={[cell(w.player)]=true}
    while first<=#queue do
        local at=queue[first]; first=first+1
        if at.depth<maxSteps then
            for _,d in ipairs(directions) do
                local next={x=at.x+d[1],y=at.y+d[2],z=at.z,depth=at.depth+1,key=at.key or d[3]}
                local k=cell(next)
                if allowed[k] and not seen[k] and safe(next) and (strict or movedUnder or direct or distance(next,routeGoal)<=distance(at,routeGoal)) then
                    seen[k]=true
                    local adjacent=wanted
                    if beside then adjacent=beside[k] or empty end
                    -- Fixtures have one independently accessible corpse per tile.
                    local count=0
                    for _,candidate in ipairs(wanted) do if distance(next,candidate)==1 then count=count+1 end end
                    for _,c in ipairs(adjacent) do if beside or distance(next,c)==1 then
                        local extra=direct and routeDistances[k] and next.depth+routeDistances[k]-direct or not direct and 0 or math.huge
                        if strict or movedUnder or extra<=4 then
                            local score=(strict and next.depth or extra*100+next.depth)-math.min(0.003,math.max(0,count-1)*0.001)
                            if (not s.localPickup or s.localPickup.corpse==c) and (not bestScore or score<bestScore) then best={kind='step',key=next.key,corpse=c}; bestScore=score end
                        end
                    end end
                    queue[#queue+1]=next
                end
            end
        end
    end
    if best then
        if not s.localPickup then s.localPickup={corpse=best.corpse,started=now} end
        return best
    end
    -- The strict search exhausted the loaded component. A corpse in another
    -- room cannot hold the route indefinitely; retain it for a later visit.
    if strict and not target then for _,c in ipairs(wanted) do
        local reachable=false
        for _,at in ipairs(queue) do if distance(at,c)==1 then reachable=true;break end end
        if not reachable then
            c.retryAt=now+1500;c.routeDeferUntil=now+1500
            c.debugReason='no reachable adjacent tile; retained for a later approach'
        end
    end end
end

local function clone(v) if type(v)~='table' then return v end;local r={};for k,x in pairs(v) do r[k]=clone(x) end;return r end
local seed=1729
local function random(n) seed=(seed*48271)%2147483647;return seed%n+1 end
local function outcome(a,s)
 local r={a and (a.kind..':'..a.key..':'..a.corpse.instance) or 'nil',s.localPickup and s.localPickup.corpse.instance or '-'}
 for _,c in ipairs(s.queue) do r[#r+1]=c.instance..':'..tostring(c.retryAt)..':'..tostring(c.routeDeferUntil) end
 return table.concat(r,'|')
end
for trial=1,160 do
 local w={player={x=100,y=100,z=7},creatures={},tiles={},_tileLookup={},_shotChecks={}}
 for y=95,105 do for x=93,107 do
  local open=random(6)>1 or x==100 and y==100
  local t={x=x,y=y,z=7,walkable=open,blocksSight=not open,items={}}
  w.tiles[#w.tiles+1]=t;w._tileLookup[cell(t)]=t
 end end
 local p={loot={enabled=true},lootBeforeRoute=trial%2==0,lootDistance=random(10),attackRange=6,kiteDistance=random(5)+1,targets={'Monster'},targetMode=trial%5==0 and 'listed' or 'all'}
 local s=Hunt.session();local used={}
 for i=1,random(16) do
  local t=w.tiles[random(#w.tiles)]
  if not used[cell(t)] then
   used[cell(t)]=true;local c={x=t.x,y=t.y,z=7,id=123,instance='c'..i,expires=100000}
   t.items={{id=c.id,instance=c.instance,corpse=true}};s.queue[#s.queue+1]=c
  end
 end
 if trial%7==0 and #s.queue>0 then s.localPickup={corpse=s.queue[1],started=0} end
 local goal={x=trial%9==0 and 120 or 106,y=103,z=7}
 local target
 if trial%3==0 then
  for i=1,random(8) do w.creatures[i]={x=100+random(5),y=96+random(8),z=7,id=i,name=i%2==0 and 'Monster' or 'Other',kind='monster',healthPercent=100} end
  target=w.creatures[1]
 end
 local aState=clone(s);local bState=clone(s)
 if s.localPickup then aState.localPickup.corpse=aState.queue[1];bState.localPickup.corpse=bState.queue[1] end
 local a=reference(p,aState,w,5000,goal,target)
 local b=Hunt.lootStep(p,bState,w,5000,goal,target)
 assert(outcome(a,aState)==outcome(b,bState),'Loot-search choice changed in fixture '..trial..': '..outcome(a,aState)..' vs '..outcome(b,bState))
end
bot.log('PASS: 160 deterministic grouped loot searches match exhaustive unpruned actions, detour limits and retry outcomes')
