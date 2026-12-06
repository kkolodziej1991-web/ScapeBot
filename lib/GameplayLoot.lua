GameplayLoot={}
local function distance(a,b) if a.z~=b.z then return math.huge end return math.max(math.abs(a.x-b.x),math.abs(a.y-b.y)) end
local function key(i) return i.id..'@'..i.instance end
local function corpse(i,s) return i.corpse or i.knownCorpse or i.lootState=='unlooted' or s.corpseTypes[i.id] end
local function deathAt(s,living,t,now,processed)
    for id,m in pairs(s.monsters) do if id~=processed.ownerId and not living[id] and now-m.lastSeen<=10000 and distance(t,m)==0 then return true end end
    return false
end
function GameplayLoot.session() return {queue={},seen={},monsters={},corpseTypes={},quietSince=nil,active=nil} end
function GameplayLoot.complete(s,c,now) c.done=true;c.finishedByHelper=true;c.expires=now+600000 end
local function reconcile(s,w,now,living)
    -- Container opening may replace the ground object. Only match a single
    -- disappeared object to a single new object of the same type on that tile.
    -- Ambiguous stacks keep their separate identities.
    for _,t in ipairs(w.tiles) do
        local visible={};local fresh={};local freshCount=0
        for _,i in ipairs(t.items or {}) do
            visible[key(i)]=true
            if not s.seen[key(i)] and corpse(i,s) then
                fresh[i.id]=fresh[i.id] or {};table.insert(fresh[i.id],i)
                freshCount=freshCount+1
            end
        end
        for id,items in pairs(fresh) do if #items==1 then
            local missing={}
            for _,c in ipairs(s.queue) do
                if c.x==t.x and c.y==t.y and c.z==t.z and (c.id==id or c.finishedByHelper and freshCount==1) and now<=c.expires and (s.active==c or c.finishedByHelper or now<=(c.identityRefreshUntil or -1)) and not (c.done and deathAt(s,living,t,now,c)) and not visible[c.id..'@'..(c.observedInstance or c.instance)] then table.insert(missing,c) end
            end
            if #missing==1 then
                local c=missing[1];if c.done then c.id=id end;c.observedInstance=items[1].instance
                if s.active~=c then c.instance=c.observedInstance end
                s.seen[key(items[1])]=now
            end
        end end
    end
end
function GameplayLoot.observe(s,w,now,radius,quietMs)
    local living={}
    local threatened=false
    for _,c in ipairs(w.creatures) do if c.kind=='monster' and not c.removed and c.healthPercent>0 then
        living[c.id]=true
        if radius>0 and distance(w.player,c)<=radius then threatened=true end
        if distance(w.player,c)<=8 then
            local previous=s.monsters[c.id] or {baseline={}}
            if not s.monsters[c.id] then for _,t in ipairs(w.tiles) do for _,i in ipairs(t.items or {}) do if i.container or i.corpse then previous.baseline[key(i)]=true end end end end
            previous.x=c.x;previous.y=c.y;previous.z=c.z;previous.name=c.name;previous.lastSeen=now;s.monsters[c.id]=previous
        end
    end end
    reconcile(s,w,now,living)
    for _,t in ipairs(w.tiles) do for _,i in ipairs(t.items or {}) do
        local identity=key(i)
        if i.lootState=='looted' then
            s.seen[identity]=now
            for _,pending in ipairs(s.queue) do if pending.id==i.id and (pending.instance==i.instance or pending.observedInstance==i.instance) then GameplayLoot.complete(s,pending,now) end end
        elseif distance(w.player,t)==1 and not s.seen[identity] and (corpse(i,s) or i.container) then
            local owner=nil
            if not (i.id==2853 or i.id==2854 or i.id==1987 or i.id==1988) then
                for id,m in pairs(s.monsters) do if not living[id] and now-m.lastSeen<=10000 and distance(t,m)<=1 and not m.baseline[identity] then m.id=id
                    if owner then owner=false;break end;owner=m
                end end
            end
            if corpse(i,s) or owner then
                s.corpseTypes[i.id]=true;s.seen[identity]=now;s.queue[#s.queue+1]={id=i.id,instance=i.instance,x=t.x,y=t.y,z=t.z,targetName=owner and owner.name or '',ownerId=owner and owner.id or nil,expires=now+120000,retryAt=0}
            end
        end
    end end
    for id,m in pairs(s.monsters) do if now-m.lastSeen>10000 then s.monsters[id]=nil end end
    for identity,seen in pairs(s.seen) do if now-seen>600000 then s.seen[identity]=nil end end
    for index=#s.queue,1,-1 do if s.active~=s.queue[index] and now>s.queue[index].expires then table.remove(s.queue,index) end end
    while #s.queue>128 do table.remove(s.queue,1) end
    if threatened then s.quietSince=nil;return false end
    s.quietSince=s.quietSince or now
    return radius==0 or now-s.quietSince>=quietMs
end
function GameplayLoot.choose(s,w,now,allowed)
    if w.player.walking then return nil end
    for _,c in ipairs(s.queue) do if not c.done and (not allowed or allowed[c]) and now>=c.retryAt and distance(w.player,c)==1 then c.instance=c.observedInstance or c.instance;return c end end
end
function GameplayLoot.status(s,w,now,radius,quietMs,readyReason)
    local count,nearest,name=0,math.huge,''
    for _,m in ipairs(w.creatures) do if m.kind=='monster' and not m.removed and m.healthPercent>0 then local d=distance(w.player,m);if radius>0 and d<=radius then count=count+1;if d<nearest then nearest=d;name=m.name or 'monster' end end end end
    if count>0 then return 'Waiting: '..count..' monster(s) within '..radius..' tiles; nearest '..name..' at '..nearest..' tiles' end
    if w.player.walking then return s.active and 'Waiting: walking; current corpse retained while in reach' or 'Waiting: stop beside a corpse' end
    local remaining=radius==0 and 0 or quietMs-(now-(s.quietSince or now))
    if remaining>0 then return 'Waiting: combat quiet time '..string.format('%.1f',remaining/1000)..' s' end
    if readyReason~='' then return 'Waiting: '..readyReason end
    if w.healingBlocksMovement then return 'Waiting: healing' end
    if (w.player.maxHealth or 0)>0 and (w.player.health or 0)*100/w.player.maxHealth<40 then return 'Waiting: low health' end
    if s.active then return 'Looting corpse - keep still' end
    if GameplayLoot.choose(s,w,now) then return 'Ready: adjacent corpse available' end
    for _,c in ipairs(s.queue) do if not c.done and distance(w.player,c)==1 and now<c.retryAt then return 'Waiting: corpse retry '..string.format('%.1f',(c.retryAt-now)/1000)..' s' end end
    return 'Ready: no unprocessed corpse beside you'
end
function GameplayLoot.run(profile,radius,quietMs)
    assert(profile.view,'Calibrate corpse clicks with F6 first')
    local s=GameplayLoot.session();if radius==0 then quietMs=0 end;local pollMs=profile.pollMs or 100
    local scanNearby=false;local nextReadyCheck=0;local readyReason='';local lastStatus=nil;local nextStatusAt=0;local nextAttempt=0
    local lastTrigger=0;local requested=false;local passTargets=nil
    bot.log('After-combat looter active; adjacent corpses only, no walking. Monster radius='..radius..'; quiet wait='..quietMs..' ms. Blinking means items remain, including after gold-only looting.')
    while true do
        if World.checkpoint() then if World.cancelLoot()==true then s.active=nil end end
        local scannedNearby=scanNearby;local w=World.state(scanNearby and 1 or 0,radius);local now=World.now()
        local control=World.looterControl and World.looterControl() or {manualOnly=false,suspended=false,sequence=0,hotkey='F11'}
        if control.sequence~=lastTrigger then lastTrigger=control.sequence;requested=true;passTargets=nil;nextAttempt=0;nextReadyCheck=0;if s.active then s.activeStarted=now end end
        local quiet=GameplayLoot.observe(s,w,now,radius,quietMs);scanNearby=quiet and not w.player.walking
        if now>=nextReadyCheck then
            readyReason=World.gameplayLootReady(profile.view);nextReadyCheck=now+250
        end
        if control.manualOnly and requested and not passTargets and quiet and scannedNearby and not w.player.walking and not control.suspended then
            passTargets={};for _,c in ipairs(s.queue) do if not c.done and distance(w.player,c)==1 then passTargets[c]=true end end
        end
        local permitted=not control.suspended and (not control.manualOnly or requested and passTargets~=nil)
        if permitted and s.active and (not quiet or distance(w.player,s.active)~=1 or now-(s.activeStarted or now)>15000) then
            if World.cancelLoot()==true then if passTargets then passTargets[s.active]=nil end;s.active.retryAt=now+250;s.active=nil;nextReadyCheck=0 end
        elseif permitted and readyReason=='' and now>=nextAttempt and quiet and not w.player.walking and not w.healingBlocksMovement and w.player.maxHealth>0 and w.player.health*100/w.player.maxHealth>=(profile.minHealthPercent or 40) then
            if not s.active then s.active=GameplayLoot.choose(s,w,now,control.manualOnly and passTargets or nil);s.activeStarted=now end
            if s.active then
                s.active.monsterRadius=radius
                s.active.identityRefreshUntil=now+5000
                local result=World.loot(s.active,profile.view,false)
                if result==true or result=='complete' then GameplayLoot.complete(s,s.active,now);s.active=nil
                elseif result=='manual-control' then control.suspended=true -- retain the owned transaction until the resume key
                elseif result==false or result=='deferred' or result=='failed' then if passTargets then passTargets[s.active]=nil end;s.active.retryAt=now+750;s.active=nil;nextAttempt=now+100;nextReadyCheck=0 end
            end
        end
        if control.manualOnly and requested and passTargets and not s.active then local remaining=false;for c in pairs(passTargets) do if not c.done and distance(w.player,c)==1 then remaining=true end end;if not remaining then requested=false;passTargets=nil end end
        local status=control.suspended and ('Waiting: manual mouse control; press '..control.hotkey..' to resume') or control.manualOnly and not requested and ('Waiting: press '..control.hotkey..' for one nearby loot pass') or GameplayLoot.status(s,w,now,radius,quietMs,readyReason)
        if status~=lastStatus and now>=nextStatusAt then bot.log('After-combat looter '..status);lastStatus=status;nextStatusAt=now+250 end
        bot.wait(pollMs)
    end
end
