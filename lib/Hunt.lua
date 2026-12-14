-- Shared hunting policy. No client offsets, screenshots or Minotaur-specific rules.
Hunt = {}
-- Measurement-only counters. Never used to choose an action or cache world data.
local planningWork
local CORPSE_POINTER_SETTLE_MS=750
local portalHazardIds={[24021]=true}
-- A Nightmare Portal can disappear from the loaded map before its danger has
-- actually expired. Keep the live client connected in active escape mode for
-- a full safety interval after the first portal observation.
local portalSafetyWaitMs=20*60*1000
local routeDiagonalSteps={UP_LEFT={-1,-1},UP_RIGHT={1,-1},DOWN_LEFT={-1,1},DOWN_RIGHT={1,1}}
local function cell(p) return p.x .. ':' .. p.y .. ':' .. p.z end
local function identity(i) return i.instance .. ':' .. i.id end
local function distance(a, b)
    if a.z ~= b.z then return math.huge end
    return math.max(math.abs(a.x-b.x), math.abs(a.y-b.y))
end
local function diagonalWalking(p)
    -- Walking diagonals are an ordinary path-planning capability. Profiles
    -- written before this option existed acquire it automatically; combat
    -- circling is controlled independently by diagonalKiting.
    return p.diagonalWalking~=false
end
local function integer(n, low, high)
    return type(n)=='number' and n==math.floor(n) and n>=low and n<=high
end
local function position(p)
    return type(p)=='table' and integer(p.x,0,65534) and integer(p.y,0,65534) and integer(p.z,0,15)
end
function Hunt.validate(p)
    assert(type(p)=='table', 'Hunt profile required')
    assert(p.lootBeforeCombat==nil or type(p.lootBeforeCombat)=='boolean','Loot before combat must be boolean')
    assert(p.rightClickLootWhileMoving==nil or type(p.rightClickLootWhileMoving)=='boolean','Moving right-click loot must be boolean')
    assert(p.targetMode==nil or p.targetMode=='all' or p.targetMode=='listed', 'targetMode must be all or listed')
    if p.targetMode=='listed' then assert(type(p.targets)=='table' and #p.targets>0, 'Add target names') end
    if p.targets then
        assert(type(p.targets)=='table', 'targets must be a list')
        for _,name in ipairs(p.targets) do assert(type(name)=='string' and #name>0, 'Invalid target name') end
    end
    assert(type(p.route)=='table' and #p.route>0 and #p.route<=500, 'Record or generate a route first (1-500 points)')
    for index,point in ipairs(p.route) do
        assert(position(point), 'Invalid waypoint '..index)
        assert(point.radius==nil or integer(point.radius,0,3),'Waypoint radius must be 0-3')
        assert(not (point.transition or point.step) or (point.radius or 0)==0,'Route actions must be exact')
        local t=point.transition
        assert(point.step==nil or routeDiagonalSteps[point.step]~=nil,'Waypoint '..index..': diagonal step must be UP_LEFT, UP_RIGHT, DOWN_LEFT or DOWN_RIGHT')
        assert(not (point.step and t),'Waypoint '..index..': diagonal step and floor transition cannot share one point')
        if t then
            assert(type(t)=='table' and (position(t.to) or integer(t.toZ,0,15)), 'Waypoint '..index..': transition needs a destination floor')
            assert(t.key=='UP' or t.key=='DOWN' or t.key=='LEFT' or t.key=='RIGHT' or t.key=='F2' or t.key=='RIGHT_CLICK_UP' or t.key=='ROPE', 'Waypoint '..index..': transition key must be an arrow direction, F2, right-click up or ROPE')
            assert(t.key~='F2' or (t.to and t.to.z or t.toZ)==point.z-1,'F2 transition must go up one floor')
            assert(t.key~='RIGHT_CLICK_UP' or (t.to and t.to.z or t.toZ)==point.z-1,'Right-click-up transition must go up one floor')
            assert(t.key~='ROPE' or ((t.to and t.to.z or t.toZ)==point.z-1 and integer(t.itemId,1,65535)),'Rope up needs a selected tool item and must go up one floor')
            assert(math.abs((t.to and t.to.z or t.toZ)-point.z)==1, 'Waypoint '..index..': record each stair floor separately')
            assert(integer(t.timeoutMs or 3000,500,10000), 'Invalid stair timeout')
        end
    end
    for index,point in ipairs(p.route) do
        local nextPoint=p.route[index+1]
        if not nextPoint and ((p.rounds or 1)>1 or p.returnToStart) then nextPoint=p.route[1] end
        local exitZ=point.transition and (point.transition.to and point.transition.to.z or point.transition.toZ) or point.z
        assert(not nextPoint or exitZ==nextPoint.z,
            'Floor change after waypoint '..index..': add a stair entry with direction and destination floor in the route UI')
    end
    assert(integer(p.rounds or 1,1,1000), 'Rounds must be 1-1000')
    assert(integer(p.roundDelayMs or 0,0,3600000), 'Round delay must be 0-3600000 ms')
    assert(p.returnToStart==nil or type(p.returnToStart)=='boolean', 'returnToStart must be true or false')
    assert(not p.roundDelayMs or p.roundDelayMs==0 or p.returnToStart, 'Enable returnToStart for a delay at the first waypoint')
    local function spell(v,light)
        assert(type(v)=='table', 'Spell settings must be a table')
        assert(v.highestHealth==nil or type(v.highestHealth)=='boolean','Spell highestHealth must be boolean')
        assert(v.onlyWhenNoMonsters==nil or type(v.onlyWhenNoMonsters)=='boolean','Spell onlyWhenNoMonsters must be boolean')
        if not light and v.blockedTargets then
            assert(type(v.blockedTargets)=='table' and #v.blockedTargets<=64,
                'Spell blockedTargets must be a list of at most 64 names')
            for _,name in ipairs(v.blockedTargets) do
                assert(type(name)=='string' and #name>0 and #name<=80, 'Invalid spell-blocked monster name')
            end
        end
        if not v.enabled then return end
        assert(type(v.key)=='string' and (string.match(v.key,'^[A-Z0-9]$') or string.match(v.key,'^F[1-9]$') or v.key=='F10' or v.key=='F11' or v.key=='F12' or v.key=='^'), 'Spell key must be a letter, number, F key or ^')
        assert(v.key~='F5' and v.key~='F6' and v.key~='F7' and v.key~='F8' and v.key~='F9' and v.key~='F10' and v.key~='W' and v.key~='A' and v.key~='S' and v.key~='D', 'Spell key conflicts with movement or F5-F10 controls')
        assert(integer(v.mana,0,1000000), 'Spell mana must be 0-1000000')
        assert(integer(light and v.intervalMs or v.cooldownMs,250,3600000), 'Spell interval must be 250-3600000 ms')
        if not light then
            assert(integer(v.range or p.attackRange or 1,1,7), 'Spell range must be 1-7')
            assert(integer(v.minTargets or 1,1,64), 'Spell minimum targets must be 1-64')
        end
    end
    if p.attackSpells then
        assert(type(p.attackSpells)=='table' and #p.attackSpells<=8, 'Use at most 8 attack spells')
        for _,v in ipairs(p.attackSpells) do spell(v,false) end
    end
    if p.spellBlockedTargets then
        assert(type(p.spellBlockedTargets)=='table' and #p.spellBlockedTargets<=64,
            'spellBlockedTargets must be a list of at most 64 names')
        for _,name in ipairs(p.spellBlockedTargets) do
            assert(type(name)=='string' and #name>0 and #name<=80, 'Invalid spell-blocked monster name')
        end
    end
    if p.lightSpell then
        spell(p.lightSpell,true)
        assert(p.lightSpell.onlyWhenNoMonsters==nil or type(p.lightSpell.onlyWhenNoMonsters)=='boolean','onlyWhenNoMonsters must be boolean')
    end
    if p.healing then
        assert(type(p.healing)=='table' and type(p.healing.enabled)=='boolean', 'Invalid healing settings')
        assert(p.healing.mode==nil or p.healing.mode=='key' or p.healing.mode=='rune' or p.healing.mode=='hybrid','Healing mode must be key, rune or hybrid')
        if p.healing.enabled then
            if p.healing.mode=='hybrid' then spell({enabled=true,key=p.healing.key,mana=0,cooldownMs=p.healing.cooldownMs,range=1},false); assert(integer(p.healing.manaAbove or 200,0,1000000),'Invalid hybrid mana threshold') end
            if p.healing.mode=='rune' or p.healing.mode=='hybrid' then
                local r=p.healing.rune
                assert(type(r)=='table', 'Rune im offenen Rucksack anzeigen und einmal mit F10 aufnehmen')
                assert(integer(r.width,100,16384) and integer(r.height,100,16384), 'Invalid rune window size')
                assert(integer(r.runeX,0,r.width-1) and integer(r.runeY,0,r.height-1) and integer(r.selfX,0,r.width-1) and integer(r.selfY,0,r.height-1), 'Invalid rune calibration')
                assert(r.runeX~=r.selfX or r.runeY~=r.selfY,'Rune and character clicks must differ')
            else spell({enabled=true,key=p.healing.key,mana=0,cooldownMs=p.healing.cooldownMs,range=1},false) end
            assert(integer(p.healing.belowPercent,1,100), 'Invalid healing HP threshold')
            assert(integer(p.healing.cooldownMs,250,1500), 'Healing cooldown must be 250-1500 ms')
        end
    end
    assert(p.recoveryPriority==nil or p.recoveryPriority=='heal,health,mana' or p.recoveryPriority=='health,heal,mana','Invalid healing priority')
    if p.healthPotion then
        local v=p.healthPotion
        assert(type(v)=='table' and type(v.enabled)=='boolean','Invalid health potion settings')
        if v.enabled then
            spell({enabled=true,key=v.key,mana=0,intervalMs=v.intervalMs or 1000},true)
            assert(integer(v.belowPercent,1,100),'Health potion threshold must be 1-100 percent')
            assert(integer(v.intervalMs or 1000,250,60000),'Health potion interval must be 250-60000 ms')
        end
    end
    if p.manaPotion then
        local v=p.manaPotion
        assert(type(v)=='table' and type(v.enabled)=='boolean','Invalid mana potion settings')
        if v.enabled then
            spell({enabled=true,key=v.key,mana=0,intervalMs=v.intervalMs or 1000},true)
            assert(integer(v.belowMana,1,1000000),'Mana potion threshold must be 1-1000000 mana points')
            assert(integer(v.intervalMs or 1000,250,60000),'Mana potion interval must be 250-60000 ms')
        end
    end
    if p.food then
        assert(type(p.food)=='table' and type(p.food.enabled)=='boolean','Invalid auto-food settings')
        if p.food.enabled then
            assert(type(p.food.itemName)=='string' and #p.food.itemName>0 and #p.food.itemName<=200,'Invalid food item name')
            assert(integer(p.food.intervalMs or 60000,10000,3600000),'Food interval must be 10000-3600000 ms')
            assert(p.food.eatFromCorpses==nil or type(p.food.eatFromCorpses)=='boolean','eatFromCorpses must be boolean')
        end
    end
    assert(integer(p.minHealthPercent or 40,1,100), 'Invalid HP stop threshold')
    assert(integer(p.attackRange or 1,1,7), 'Attack range must be 1-7 tiles')
    assert(integer(p.lootDistance or 3,1,10), 'Loot distance must be 1-10 tiles')
    assert(p.lootBeforeRoute==nil or type(p.lootBeforeRoute)=='boolean','lootBeforeRoute must be boolean')
    assert(p.passableShortcuts==nil or type(p.passableShortcuts)=='boolean','passableShortcuts must be boolean')
    assert(p.escapeForeignMonsters==nil or type(p.escapeForeignMonsters)=='boolean','escapeForeignMonsters must be boolean')
    assert(p.escapePortalMonsters==nil or type(p.escapePortalMonsters)=='boolean','escapePortalMonsters must be boolean')
    if p.escapeForeignMonsters then assert(type(p.safeMonsterNames)=='table' and #p.safeMonsterNames>0,'Add at least one safe monster name for foreign-monster retreat') end
    if p.safeMonsterNames then
        assert(type(p.safeMonsterNames)=='table' and #p.safeMonsterNames<=64,'safeMonsterNames must be a list of at most 64 names')
        for _,name in ipairs(p.safeMonsterNames) do assert(type(name)=='string' and #name>0 and #name<=80,'Invalid safe monster name') end
    end
    assert(p.experimentalKiting==nil or type(p.experimentalKiting)=='boolean','Experimental kiting must be boolean')
    assert(p.defensivePositioning==nil or type(p.defensivePositioning)=='boolean','Defensive positioning must be boolean')
    assert(p.kiteTowardLastWaypoint==nil or type(p.kiteTowardLastWaypoint)=='boolean','Route-directed kiting must be boolean')
    assert(p.diagonalWalking==nil or type(p.diagonalWalking)=='boolean','Diagonal walking must be boolean')
    assert(p.diagonalKiting==nil or type(p.diagonalKiting)=='boolean','Diagonal kiting must be boolean')
    assert(p.preferDiagonal==nil or type(p.preferDiagonal)=='boolean','Legacy diagonal preference must be boolean')
    assert(p.focusTarget==nil or type(p.focusTarget)=='boolean','Target focus must be boolean')
    assert(integer(p.focusPursuitMaxNearby or 0,0,20),'Focused pursuit nearby-monster limit must be 0-20')
    assert(integer(p.priorityMinNearby or 0,0,p.focusPursuitMaxNearby or 0),'Priority minimum must be between zero and the nearby maximum')
    assert(integer(p.focusPursuitRange or 3,1,7),'Focused pursuit radius must be 1-7 tiles')
    if p.priorityTargets then
        assert(type(p.priorityTargets)=='table' and #p.priorityTargets<=64,'priorityTargets must be a list of at most 64 names')
        for _,name in ipairs(p.priorityTargets) do assert(type(name)=='string' and #name>0 and #name<=80,'Invalid priority target name') end
    end
    assert(p.greetPlayers==nil or type(p.greetPlayers)=='boolean','Player greeting must be boolean')
    assert(p.experimentalAdaptive==nil or type(p.experimentalAdaptive)=='boolean','Adaptive hunting must be boolean')
    assert(integer(p.kiteDistance or 3,2,6),'Kiting distance must be 2-6 tiles')
    if p.loot and p.loot.enabled then
        assert(p.loot.mode=='rightClick', 'Supported loot mode: rightClick (uses the client\'s configured corpse action)')
    end
    if p.skin and p.skin.targets then
        assert(type(p.skin.targets)=='table', 'skin.targets must be a list of creature names')
        for _,name in ipairs(p.skin.targets) do assert(type(name)=='string' and #name>0, 'Invalid skin target name') end
    end
    if p.skin then assert(integer(p.skin.confirmMs or 400,0,1500), 'skin.confirmMs must be 0-1500 ms') end
    if (p.skin and p.skin.enabled) or (p.loot and p.loot.enabled) then
        assert(type(p.view)=='table', 'Rechtes Nachbarfeld einmal mit F6 kalibrieren, oder Skin und Loot deaktivieren')
        assert(integer(p.view.width,100,16384) and integer(p.view.height,100,16384), 'Invalid calibrated window size')
        assert(integer(p.view.cx,0,p.view.width-1) and integer(p.view.cy,0,p.view.height-1) and integer(p.view.step,8,200), 'Invalid tile calibration')
    end
end
local function transitionAction(t,reason)
    if t.key=='RIGHT_CLICK_UP' then return {kind='rightClickPlayer',stairs=true,reason=reason} end
    if t.key=='ROPE' then return {kind='ropeUp',itemId=t.itemId,stairs=true,reason=reason} end
    return {kind='step',key=t.key,stairs=true,reason=reason}
end
function Hunt.configure(profile,settings)
    if settings.lootBeforeCombat~=nil then profile.lootBeforeCombat=settings.lootBeforeCombat end
    if settings.rightClickLootWhileMoving~=nil then profile.rightClickLootWhileMoving=settings.rightClickLootWhileMoving end
    -- Configured LIVE profiles stay resident on recoverable safety holds;
    -- movement, target and loot failures must never end the session.
    profile.neverAbort=true
    if settings.skinEnabled~=nil then
        profile.skin=profile.skin or {key='1'}; profile.skin.enabled=settings.skinEnabled
    end
    if settings.skinTargets~=nil then
        profile.skin=profile.skin or {key='1'}; profile.skin.targets=settings.skinTargets
    elseif profile.skin and profile.skin.targets and #profile.skin.targets==4 then
        -- Upgrade only the original four-name template. Explicit managed lists
        -- and custom profiles keep their restrictions. A running old editor
        -- can overwrite an on-disk edit, so compatibility belongs in the code.
        local legacy={['minotaur']=true,['minotaur mage']=true,['minotaur guard']=true,['minotaur archer']=true}
        local exact=true
        for _,name in ipairs(profile.skin.targets) do
            if type(name)~='string' or not legacy[string.lower(name)] then exact=false;break end
            legacy[string.lower(name)]=nil
        end
        if exact then profile.skin.targets={'Minotaur','Minotaur Mage','Minotaur Guard','Minotaur Archer','Dragon'} end
    end
    for _,key in ipairs({'rounds','roundDelayMs','returnToStart','attackRange','attackSpells','spellBlockedTargets','lightSpell','healing','healthPotion','recoveryPriority','manaPotion','food','experimentalKiting','defensivePositioning','kiteTowardLastWaypoint','experimentalAdaptive','diagonalWalking','diagonalKiting','preferDiagonal','focusTarget','focusPursuitMaxNearby','priorityMinNearby','focusPursuitRange','priorityTargets','greetPlayers','kiteDistance','lootDistance','lootBeforeRoute','passableShortcuts','escapeForeignMonsters','escapePortalMonsters','safeMonsterNames'}) do
        if settings[key]~=nil then profile[key]=settings[key] end
    end
end
local function normalizedMonsterWords(value)
    if type(value)~='string' then return ' ' end
    return ' '..string.lower(value):gsub('[^%w]+',' ')..' '
end
-- Attack-spell exclusions are separate from hunting permission. The monster
-- remains a valid autoattack, movement and corpse target. Exact names always
-- match; a client-confirmed generated variant also inherits the exclusion of
-- its base-name suffix (for example Infernal Minotaur Guard -> Minotaur Guard).
function Hunt.spellBlocked(p,creature,spell)
    if not creature or type(creature.name)~='string' then return false end
    local actual=string.lower(creature.name)
    local normalizedActual=normalizedMonsterWords(creature.name)
    -- spellBlockedTargets is the short-lived 0.25.44 global format. It stays
    -- as a Lua fallback so hand-written or unsaved profiles migrate safely;
    -- managed profiles now persist blockedTargets on each spell row.
    local blocked=spell and spell.blockedTargets
    if blocked==nil then blocked=p.spellBlockedTargets end
    for _,name in ipairs(blocked or {}) do
        if actual==string.lower(name) then return true end
        if creature.novelMonster then
            local wanted=normalizedMonsterWords(name)
            if #wanted>2 and #normalizedActual>=#wanted and string.sub(normalizedActual,-#wanted)==wanted then return true end
        end
    end
    return false
end
function Hunt.matches(p, creature)
    if creature.kind~='monster' or creature.removed or creature.healthPercent<=0 then return false end
    if p.targetMode~='listed' then return true end
    for _,name in ipairs(p.targets) do if string.lower(name)==string.lower(creature.name) then return true end end
    -- Generated special names keep the normal monster name after one or more
    -- modifiers (for example "Plagued Minotaur Archer").  A listed hunt must
    -- still attack that variant; otherwise the exact-name filter drops it
    -- before tracking, corpse attribution, or the overlay can see it.  The
    -- client-side novelMonster flag is the guard that prevents ordinary names
    -- such as "Troll Champion" from being treated as variants.
    if creature.novelMonster then
        local actual=normalizedMonsterWords(creature.name)
        for _,name in ipairs(p.targets) do
            local wanted=normalizedMonsterWords(name)
            if #wanted>2 and string.find(actual,wanted,1,true) then return true end
        end
    end
    return false
end
function Hunt.priorityMatch(p,creature)
    if not Hunt.matches(p,creature) or type(creature.name)~='string' then return false end
    local actual=string.lower(creature.name)
    local normalizedActual=normalizedMonsterWords(creature.name)
    for _,name in ipairs(p.priorityTargets or {}) do
        if actual==string.lower(name) then return true end
        -- Generated variants retain the configured base monster at the end of
        -- their name, for example "Infernal Unstoppable Necromancer".
        if creature.novelMonster then
            local wanted=normalizedMonsterWords(name)
            if #wanted>2 and #normalizedActual>=#wanted and string.sub(normalizedActual,-#wanted)==wanted then return true end
        end
    end
    return false
end
function Hunt.safeMonsterName(p,name)
    local actual=normalizedMonsterWords(name)
    for _,allowed in ipairs(p.safeMonsterNames or {}) do
        local wanted=normalizedMonsterWords(allowed)
        if #wanted>2 and string.find(actual,wanted,1,true) then return true end
    end
    return false
end
function Hunt.foreignMonster(p,w)
    if not p.escapeForeignMonsters and not p.escapePortalMonsters then return nil end
    local nearest,cause
    for _,c in ipairs(w.creatures or {}) do
        local portal=p.escapePortalMonsters and string.find(normalizedMonsterWords(c.name),' portal ',1,true)~=nil
        local foreign=p.escapeForeignMonsters and not Hunt.safeMonsterName(p,c.name)
        if c.kind=='monster' and not c.removed and c.healthPercent>0 and (portal or foreign) and
            (not nearest or distance(w.player,c)<distance(w.player,nearest)) then
            nearest=c;cause=portal and 'portal' or 'foreign'
        end
    end
    if p.escapePortalMonsters then
        for _,t in ipairs(w.tiles or {}) do if t.z==w.player.z then
            for _,item in ipairs(t.items or {}) do if portalHazardIds[item.id] and
                (not nearest or cause~='portal' or distance(w.player,t)<distance(w.player,nearest)) then
                nearest={id=item.id,name='Nightmare Portal field (item '..item.id..')',kind='hazard',healthPercent=100,removed=false,x=t.x,y=t.y,z=t.z}
                cause='portal'
            end end
        end end
    end
    return nearest,cause
end
-- Breadth-first search over the currently loaded, same-floor tile grid.
-- Unknown terrain stays blocked. Recompute after each observed move.
local function updateTerrainGraph(graph,tile)
    if tile.z~=graph.floor then return end
    local k=tile.x+tile.y*65536
    local clean=tile.walkable or false
    local fields=clean or tile.stepable or false
    local emergency=fields or tile.emergencyStepable or false
    local oldClean,oldFields,oldEmergency=graph.clean[k],graph.fields[k],graph.emergency[k]
    if oldClean==clean and oldFields==fields and oldEmergency==emergency then return end
    if oldClean==nil then
        graph.count=graph.count+1
        graph.minX=math.min(graph.minX,tile.x);graph.maxX=math.max(graph.maxX,tile.x)
        graph.minY=math.min(graph.minY,tile.y);graph.maxY=math.max(graph.maxY,tile.y)
    elseif oldFields and not oldClean then graph.additionalStepable=graph.additionalStepable-1 end
    if fields and not clean then graph.additionalStepable=graph.additionalStepable+1 end
    if graph.pathCache then
        graph.pathCache=nil;graph.routeInvalidations=(graph.routeInvalidations or 0)+1
    end
    graph.clean[k]=clean;graph.fields[k]=fields;graph.emergency[k]=emergency
    graph.updates=graph.updates+1
end
local function ensureTerrainGraph(s)
    local graph=s.terrainGraph
    if graph and graph.source==s.terrainList and graph.floor==s.terrainFloor then return graph end
    s.terrainGraphBuilds=(s.terrainGraphBuilds or 0)+1
    graph={source=s.terrainList,floor=s.terrainFloor,clean={},fields={},emergency={},count=0,
        minX=math.huge,maxX=-math.huge,minY=math.huge,maxY=-math.huge,additionalStepable=0,updates=0,hits=0}
    -- Diagnostic replay omits this derived graph. Rebuild once from all
    -- remembered terrain, including tiles outside the current visible window.
    for _,tile in ipairs(s.terrainList) do updateTerrainGraph(graph,tile) end
    s.terrainGraph=graph
    return graph
end
local function validSuffix(entry,start,goal,allowed,blocked,diagonal)
    local index=entry.positions[start.x+start.y*65536]
    if not index or index>=#entry.nodes then return nil end
    local remaining=#entry.nodes-index;local nextNode=entry.nodes[index+1]
    if index>1 and diagonal then
        local manhattan=math.abs(goal.x-start.x)+math.abs(goal.y-start.y)
        -- A shortest-path suffix retains BFS's direction ordering, except
        -- when the caller's equal-length cardinal preference can change it.
        -- Those ambiguous suffixes are replanned rather than changing ties.
        if entry.policy=='cardinal' then
            if remaining~=manhattan or start.x~=goal.x and start.y~=goal.y then return nil end
        elseif string.find(nextNode.move,'_',1,true) and remaining>=manhattan then return nil end
    end
    local previous=entry.nodes[index]
    for i=index+1,#entry.nodes do
        local node=entry.nodes[i]
        if not allowed[node.numeric] or blocked[node.numeric] then return nil end
        if node.x~=previous.x and node.y~=previous.y then
            local a,b=node.x+previous.y*65536,previous.x+node.y*65536
            if not allowed[a] or blocked[a] or not allowed[b] or blocked[b] then return nil end
        end
        previous=node
    end
    return nextNode.move,remaining,index
end
local function routeEntry(graph,entry,start,goal,allowed,blocked,blockedCount,diagonal)
    if not entry or entry.revision~=graph.updates or entry.blockedCount~=blockedCount then return nil end
    for k in pairs(blocked) do if not entry.blocked[k] then return nil end end
    local move,remaining,index=validSuffix(entry,start,goal,allowed,blocked,diagonal)
    if not move then return nil end
    graph.routeHits=(graph.routeHits or 0)+1
    if index>1 then graph.routeSuffixHits=(graph.routeSuffixHits or 0)+1 end
    return move,remaining
end
local function cachedRoute(graph,cacheKey,start,goal,allowed,blocked,blockedCount,diagonal)
    local cache=graph.pathCache;if not cache then return nil end
    local originKey=cacheKey..':'..(start.x+start.y*65536)
    local exact=cache.entries[originKey]
    local key,steps=routeEntry(graph,exact,start,goal,allowed,blocked,blockedCount,diagonal)
    if key then return key,steps end
    -- Keep bounded alternate origins when a suffix needs its own cardinal
    -- tie decision. Returning on the next lap can then reuse that decision.
    for _,storedKey in ipairs(cache.order) do
        local entry=cache.entries[storedKey]
        if entry~=exact and entry.context==cacheKey then
            key,steps=routeEntry(graph,entry,start,goal,allowed,blocked,blockedCount,diagonal)
            if key then return key,steps end
        end
    end
end
local function rememberRoute(context,node,policy)
    if not context or not node or node.steps>128 or node.steps<1 then return end
    local reverse={};local current=node
    while current do reverse[#reverse+1]=current;current=current.parent end
    if #reverse~=node.steps+1 then return end
    local entry={context=context.key,revision=context.graph and context.graph.updates,blocked=context.blocked,blockedCount=context.blockedCount,
        nodes={},positions={},policy=policy,steps=node.steps}
    for i=#reverse,1,-1 do
        local at=reverse[i];local numeric=at.x+at.y*65536
        entry.nodes[#entry.nodes+1]={x=at.x,y=at.y,numeric=numeric,move=at.move}
        entry.positions[numeric]=#entry.nodes
    end
    if context.pursuit then
        entry.expires=context.expires
        context.pursuit.approachPath=entry
        return
    end
    local graph=context.graph;local cache=graph.pathCache
    if not cache then cache={entries={},order={},steps=0};graph.pathCache=cache end
    local originKey=context.key..':'..entry.nodes[1].numeric
    local old=cache.entries[originKey]
    if old then cache.steps=cache.steps-old.steps else cache.order[#cache.order+1]=originKey end
    cache.entries[originKey]=entry;cache.steps=cache.steps+entry.steps
    while #cache.order>16 or cache.steps>2048 do
        local oldest=table.remove(cache.order,1);local discarded=cache.entries[oldest]
        if discarded then cache.steps=cache.steps-discarded.steps;cache.entries[oldest]=nil end
    end
end
function Hunt.path(world, goal, range, acceptable, explore, allowFields, diagonal, pursuit, now)
    if planningWork then planningWork.paths=planningWork.paths+1 end
    local start=world.player
    if distance(start,goal)<=range and (not acceptable or acceptable(start)) then return nil, true, 0 end
    if start.z~=goal.z then return nil, false end
    local graph=world._terrainGraph
    if graph and (graph.source~=world.tiles or graph.floor~=start.z) then graph=nil end
    local allowed,blocked={},{}
    local minX,maxX,minY,maxY=math.huge,-math.huge,math.huge,-math.huge
    -- Same-floor grid keys avoid allocating coordinate strings for every BFS
    -- edge. World coordinates are unsigned 16-bit values (see position()).
    if graph then
        allowed=allowFields=='emergency' and graph.emergency or allowFields and graph.fields or graph.clean
        minX=graph.minX;maxX=graph.maxX;minY=graph.minY;maxY=graph.maxY
        graph.hits=graph.hits+1
    else
        for _,t in ipairs(world.tiles) do
            if t.z==start.z then
                allowed[t.x+t.y*65536]=t.walkable or (allowFields and t.stepable) or (allowFields=='emergency' and t.emergencyStepable) or false
                minX=math.min(minX,t.x); maxX=math.max(maxX,t.x); minY=math.min(minY,t.y); maxY=math.max(maxY,t.y)
            end
        end
    end
    -- Dynamic blockers belong to this call, never to the learned terrain.
    -- A creature leaving, or a failed-step quarantine expiring, needs no
    -- geometry rebuild and cannot leave a permanently blocked cache entry.
    for k in pairs(world._pathBlocked or {}) do blocked[k]=true end
    for _,c in ipairs(world.creatures) do
        if c.z==start.z and not c.removed and c.healthPercent>0 and c.kind~='self' then blocked[c.x+c.y*65536]=true end
    end
    local cardinalDirections={{0,-1,'UP'},{1,0,'RIGHT'},{0,1,'DOWN'},{-1,0,'LEFT'}}
    -- A diagonal is legal only when both cardinal corner tiles are currently
    -- passable. This prevents cutting through wall/object corners.
    local diagonalDirections={{-1,-1,'UP_LEFT',true},{1,-1,'UP_RIGHT',true},{1,1,'DOWN_RIGHT',true},{-1,1,'DOWN_LEFT',true},{0,-1,'UP'},{1,0,'RIGHT'},{0,1,'DOWN'},{-1,0,'LEFT'}}
    local goalKey=goal.x+goal.y*65536
    local incompleteGoal=goal.x<minX or goal.x>maxX or goal.y<minY or goal.y>maxY or (explore and allowed[goalKey]==nil and not blocked[goalKey])
    local routeContext
    -- One short-lived path per focus. Validate the entire remainder against
    -- this observation, including occupied corners and the final firing line.
    if pursuit and not allowFields and not incompleteGoal and acceptable then
        local context=cell(goal)..':'..range..':'..tostring(not not diagonal)
        local path=pursuit.approachPath
        if path and path.context==context and now<path.expires then
            local last=path.nodes[#path.nodes]
            local move,steps=validSuffix(path,start,last,allowed,blocked,diagonal)
            if move and acceptable({x=last.x,y=last.y,z=start.z}) then return move,false,steps end
        end
        pursuit.approachPath=nil
        routeContext={key=context,pursuit=pursuit,expires=now+600}
    end
    if graph and world._cacheRoute and range==0 and not acceptable and not incompleteGoal then
        local count=0;for _ in pairs(blocked) do count=count+1 end
        local cacheKey=goalKey..':'..(allowFields=='emergency' and 'emergency' or allowFields and 'fields' or 'clean')..':'..tostring(not not diagonal)
        local reused,steps=cachedRoute(graph,cacheKey,start,goal,allowed,blocked,count,diagonal)
        if reused then return reused,false,steps end
        graph.routeMisses=(graph.routeMisses or 0)+1
        routeContext={graph=graph,key=cacheKey,blocked=blocked,blockedCount=count}
    end
    local function finish(key,arrived,steps,node,policy)
        rememberRoute(routeContext,node,policy)
        return key,arrived,steps
    end
    -- Prove an optimal route before traversing the full remembered graph.
    -- Every chosen edge must reduce the obstacle-free lower bound by one,
    -- use the same direction order as BFS, and pass all live occupancy and
    -- corner checks. A dead end falls back to BFS without using this result.
    -- Only exact terrain destinations qualify; firing positions, acceptable
    -- predicates and unknown-map frontier exploration retain the full search.
    if range==0 and not acceptable and not incompleteGoal and allowed[goalKey] and not blocked[goalKey] then
        local function monotone(directions,diagonalDistance)
            local x,y=start.x,start.y;local firstKey
            local dx,dy=math.abs(goal.x-x),math.abs(goal.y-y)
            local remaining=diagonalDistance and math.max(dx,dy) or dx+dy
            local steps=remaining
            if steps>128 then return nil end
            local routeNode=routeContext and {x=x,y=y,steps=0} or nil
            while remaining>0 do
                local moved=false
                for _,d in ipairs(directions) do
                    local nx,ny=x+d[1],y+d[2]
                    if allowed[nx+ny*65536] and not blocked[nx+ny*65536] and (not d[4] or
                        allowed[nx+y*65536] and not blocked[nx+y*65536] and allowed[x+ny*65536] and not blocked[x+ny*65536]) then
                        local ax,ay=math.abs(goal.x-nx),math.abs(goal.y-ny)
                        local nextDistance=diagonalDistance and math.max(ax,ay) or ax+ay
                        if nextDistance==remaining-1 then
                            if routeNode then routeNode={x=nx,y=ny,steps=steps-nextDistance,move=d[3],parent=routeNode} end
                            firstKey=firstKey or d[3];x=nx;y=ny;remaining=nextDistance;moved=true;break
                        end
                    end
                end
                if not moved then return nil end
            end
            return firstKey,steps,routeNode
        end
        local direct,steps,node=monotone(diagonal and diagonalDirections or cardinalDirections,diagonal)
        if direct then
            if diagonal and string.find(direct,'_',1,true) and steps==math.abs(goal.x-start.x)+math.abs(goal.y-start.y) then
                local cardinal,cardinalSteps,cardinalNode=monotone(cardinalDirections,false)
                if cardinal then return finish(cardinal,false,cardinalSteps,cardinalNode,'cardinal') end
            end
            return finish(direct,false,steps,node,diagonal and 'diagonal' or 'cardinal')
        end
    end
    local function search(directions,maxSteps,withFallback)
        local queue,first={{x=start.x,y=start.y,z=start.z,steps=0}},1
        local seen={[start.x+start.y*65536]=true}
        local bestKey,bestDistance=nil,distance(start,goal)
        local frontierKey,frontierDistance=nil,math.huge
        while first<=#queue do
            local n=queue[first]; first=first+1
            if not maxSteps or n.steps<maxSteps then
                for _,d in ipairs(directions) do
                    local x,y=n.x+d[1],n.y+d[2]
                    local k=x+y*65536
                    local corners=true
                    if d[4] and allowed[k] and not blocked[k] and not seen[k] then
                        corners=allowed[x+n.y*65536] and not blocked[x+n.y*65536] and allowed[n.x+y*65536] and not blocked[n.x+y*65536]
                    end
                    if corners and allowed[k] and not blocked[k] and not seen[k] then
                        local next={x=x,y=y,z=n.z,key=n.key or d[3],steps=n.steps+1}
                        if routeContext and next.steps<=128 then next.parent=n;next.move=d[3] end
                        local goalDistance=distance(next,goal)
                        if goalDistance<=range and (not acceptable or acceptable(next)) then return next.key,false,next.steps,true,next end
                        -- Frontier scores cannot affect a goal inside the known map.
                        -- Only inspect boundary neighbours when this candidate can win.
                        if withFallback and incompleteGoal then
                            if goalDistance<bestDistance then bestDistance=goalDistance;bestKey=next.key end
                            if explore and goalDistance<frontierDistance then
                                for _,edge in ipairs(directions) do
                                    local edgeKey=x+edge[1]+(y+edge[2])*65536
                                    if allowed[edgeKey]==nil and not blocked[edgeKey] then
                                        frontierKey=next.key;frontierDistance=goalDistance;break
                                    end
                                end
                            end
                        end
                        seen[k]=true;queue[#queue+1]=next
                    end
                end
            end
        end
        if withFallback and incompleteGoal then
            return (explore and frontierKey or nil) or bestKey,false,nil,false
        end
        return nil,false,nil,false
    end
    -- Frontier movement cannot prove a complete shortcut yet. Search it once
    -- with cardinal steps instead of doing both full graph traversals.
    local directions=diagonal and not incompleteGoal and diagonalDirections or cardinalDirections
    local key,arrived,steps,complete,node=search(directions,nil,true)
    if directions==cardinalDirections or not key or not string.find(key,'_',1,true) then
        return finish(key,arrived,steps,complete and node or nil,directions==cardinalDirections and 'cardinal' or 'diagonal')
    end
    -- The allowed map is shared with this bounded cardinal counter-search.
    -- An equal-length route stays cardinal; a longer cardinal route proves
    -- that the diagonal avoids a real detour.
    if complete then
        local cardinalLowerBound=math.max(0,math.abs(goal.x-start.x)-range)+math.max(0,math.abs(goal.y-start.y)-range)
        if steps<cardinalLowerBound then return finish(key,arrived,steps,node,'diagonal') end
        local cardinalKey,cardinalArrived,cardinalSteps,cardinalComplete,cardinalNode=search(cardinalDirections,steps,false)
        if cardinalComplete then return finish(cardinalKey,cardinalArrived,cardinalSteps,cardinalNode,'cardinal') end
        return finish(key,arrived,steps,node,'diagonal')
    end
    local cardinalKey,cardinalArrived,cardinalSteps,cardinalComplete,cardinalNode=search(cardinalDirections,nil,true)
    return finish(cardinalKey,cardinalArrived,cardinalSteps,cardinalComplete and cardinalNode or nil,'cardinal')
end
-- No alternative terrain can beat the distance on an obstacle-free grid.
local function canShorten(p,player,goal,steps)
    if not steps then return true end
    local dx,dy=math.abs(player.x-goal.x),math.abs(player.y-goal.y)
    return steps>(diagonalWalking(p) and math.max(dx,dy) or dx+dy)
end
local function hasAdditionalStepableTiles(w)
    local graph=w._terrainGraph
    if graph and graph.source==w.tiles and graph.floor==w.player.z then return graph.additionalStepable>0 end
    for _,t in ipairs(w.tiles) do
        if t.z==w.player.z and t.stepable and not t.walkable then return true end
    end
    return false
end
local function sightChecker(world,target)
    local targetKey=cell(target)
    if world._shotChecks and world._shotChecks[targetKey] then return world._shotChecks[targetKey] end
    local tiles=world._tileLookup or {}
    if not world._tileLookup then for _,t in ipairs(world.tiles) do tiles[cell(t)]=t end end
    local function clear(x,y)
        local t=tiles[cell({x=x,y=y,z=target.z})]
        return t and (t.blocksSight==false or (t.blocksSight==nil and t.walkable))
    end
    local function trace(from)
        if planningWork then planningWork.traces=planningWork.traces+1 end
        if from.z~=target.z then return false end
        local x,y=from.x,from.y
        local dx,dy=target.x-x,target.y-y
        local nx,ny=math.abs(dx),math.abs(dy)
        local sx,sy=dx>=0 and 1 or -1,dy>=0 and 1 or -1
        local ix,iy=0,0
        while ix<nx or iy<ny do
            local a,b=(1+2*ix)*ny,(1+2*iy)*nx
            if a==b then
                -- Conservatively reject shooting diagonally across wall corners.
                if not clear(x+sx,y) or not clear(x,y+sy) then return false end
                x=x+sx; y=y+sy; ix=ix+1; iy=iy+1
            elseif a<b then x=x+sx; ix=ix+1
            else y=y+sy; iy=iy+1 end
            if not clear(x,y) then return false end
        end
        return true
    end
    local results={}
    local function check(from)
        if planningWork then planningWork.shots=planningWork.shots+1 end
        local key=cell(from)
        if results[key]==nil then results[key]=trace(from) end
        return results[key]
    end
    if world._shotChecks then world._shotChecks[targetKey]=check end
    return check
end
function Hunt.clearShot(world,from,target)
    return sightChecker(world,target)(from)
end
function Hunt.firingStep(world,target,range,allowFields,diagonal,pursuit,now)
    return Hunt.path(world,target,range,sightChecker(world,target),false,allowFields,diagonal,pursuit,now)
end
function Hunt.reachableTarget(p,w,target,allowFields)
    if planningWork then planningWork.reachable=planningWork.reachable+1 end
    local range=p.attackRange or 1
    local shot=sightChecker(w,target)
    if distance(w.player,target)<=range and shot(w.player) then return true end
    local cacheName=allowFields and '_reachableFields' or '_reachable'
    local reachable=w[cacheName]
    if not reachable then
        if planningWork then planningWork.builds=planningWork.builds+1 end
        local allowed={}
        for _,t in ipairs(w.tiles) do if t.z==w.player.z and (t.walkable or (allowFields and t.stepable)) then allowed[cell(t)]=t end end
        for _,c in ipairs(w.creatures) do if c.kind~='self' and not c.removed and c.healthPercent>0 then allowed[cell(c)]=nil end end
        reachable={w.player}; local first=1; local seen={[cell(w.player)]=true}
        local directions={{0,-1},{1,0},{0,1},{-1,0}}
        if diagonalWalking(p) then directions={{-1,-1,true},{1,-1,true},{1,1,true},{-1,1,true},{0,-1},{1,0},{0,1},{-1,0}} end
        while first<=#reachable do
            local at=reachable[first]; first=first+1
            for _,d in ipairs(directions) do
                local k=(at.x+d[1])..':'..(at.y+d[2])..':'..at.z
                local corners=true
                if d[3] then corners=allowed[(at.x+d[1])..':'..at.y..':'..at.z] and allowed[at.x..':'..(at.y+d[2])..':'..at.z] end
                if corners and allowed[k] and not seen[k] then seen[k]=true; reachable[#reachable+1]=allowed[k] end
            end
        end
        if w._tileLookup then w[cacheName]=reachable end
    end
    for _,at in ipairs(reachable) do if distance(at,target)<=range and shot(at) then return true end end
    return false
end
-- Combat may cross a damage field only when clean walkable terrain cannot
-- reach a firing position. Route movement and retreats continue using the
-- clean graph, so fields do not become ordinary cavewalking shortcuts.
function Hunt.combatReachable(p,w,target)
    if Hunt.reachableTarget(p,w,target,false) then return true,false end
    if Hunt.reachableTarget(p,w,target,true) then return true,true end
    return false,false
end
function Hunt.session()
    return {index=1,round=1,routeStartResolved=false,diagnostics={},queue={},handled={},pending={},checks={},spellTimes={},greetingSeen={},attackAttempts=0,lastAttack=-10000,markers={},markerSeen={},lootAlerts={}}
end
local function visiblePlayerGreeting(p,s,w,now)
    if not p.greetPlayers then return nil end
    s.greetingSeen=s.greetingSeen or {}
    local candidate
    for _,creature in ipairs(w.creatures or {}) do
        if creature.kind=='player' and not creature.removed and type(creature.name)=='string' and #creature.name>0 and
            string.lower(creature.name)~=string.lower(w.player.name or '') then
            local key=string.lower(creature.name)
            local record=s.greetingSeen[key]
            if not record or now-(record.lastSeen or 0)>3000 then
                record={firstSeen=now,lastSeen=now,attempted=false};s.greetingSeen[key]=record
                s.diagnostics[#s.diagnostics+1]='Spieler sichtbar: '..creature.name..'; Begruessung nach 3 Sekunden Ruhe'
            else record.lastSeen=now end
            if not record.attempted and now-record.firstSeen>=3000 then
                candidate=creature.name
            end
        end
    end
    return candidate
end
-- Isolated opt-in policy: bounded local search scores clearance and group pressure.
-- Safer retreat takes priority over maintaining a shot when surrounded.
local function diagonalOffset(pos,target)
    return math.abs(math.abs(pos.x-target.x)-math.abs(pos.y-target.y))
end
local function focusFollowRange(p,s,target)
    if s.focus and (p.focusTarget or s.focus.priority) and s.focus.id==target.id and s.focus.following then
        return math.min(p.kiteDistance or 3,p.attackRange or 1)
    end
end
-- A fleeing held target may be chased through bounded local pressure. The
-- count deliberately includes every visible living monster, not only hunt
-- targets: an unselected blocker is still real pressure around the player.
-- Creature-occupied tiles remain unavailable to Hunt.path/firingStep and to
-- the native pre-step guard; this policy only suppresses defensive retreat.
local function pursuitPressure(p,w,ignoredId)
    if not w.player then return false,0 end
    local radius=p.focusPursuitRange or 3
    local count=0
    for _,c in ipairs(w.creatures or {}) do
        if c.kind=='monster' and not c.removed and c.healthPercent>0 and c.z==w.player.z and c.id~=ignoredId and
            distance(w.player,c)<=radius then count=count+1 end
    end
    return count<=(p.focusPursuitMaxNearby or 0),count
end
local function focusPursuitAllowed(p,s,w,f,now)
    if not f or (not p.focusTarget and not f.priority) or not f.following or not w.player then return false,0 end
    local allowed,count=pursuitPressure(p,w,f.id)
    if f.priority and s.defensiveTargetId~=f.id and count<(p.priorityMinNearby or 0) then allowed=false end
    local radius=p.focusPursuitRange or 3
    if allowed and count>0 and s.diagnostics and now and now>=(f.pursuitReportAt or 0) then
        s.diagnostics[#s.diagnostics+1]=(f.priority and 'Priority pursuit continues: ' or 'Focused pursuit continues: ')..count..' other monster(s) within '..radius..' tiles'
        f.pursuitReportAt=now+5000
    end
    return allowed,count
end
local function rememberFocus(p,s,w,now,f,target)
    -- Compare both target positions against the SAME player position: our own
    -- retreat must not look like a fleeing monster. Copy coordinates because
    -- subsequent snapshots may reuse creature tables.
    local gap=math.min(p.kiteDistance or 3,p.attackRange or 1)
    local away=f.position and distance(w.player,target)>distance(w.player,f.position)
    local following=distance(w.player,target)>gap and (f.priority or f.following or away or target.healthPercent<=30)
    if following and not f.following and now>=(f.followReportAt or 0) then
        s.diagnostics[#s.diagnostics+1]='Following focused target: '..target.name..'; keeping '..gap..' tiles distance'
        f.followReportAt=now+5000
    end
    f.following=following
    f.position={x=target.x,y=target.y,z=target.z}; f.seenAt=now
end
-- Local cover detours are bounded to four cardinal steps from their episode origin.
-- Keep a destination across decisions so normal melee approach cannot undo a retreat.
function Hunt.defensiveStep(p,s,w,now,target)
    local player=w.player
    local function note(message) if s.diagnostics then s.diagnostics[#s.diagnostics+1]='Cover: '..message end end
    local function abandon(reason)
        if s.cover then note(reason) end
        s.cover=nil;s.defensiveNextAt=now+2000
    end
    if not p.defensivePositioning then s.cover=nil;s.coverOrigin=nil;return nil end
    if s.coverOrigin and s.coverOrigin.z~=player.z then s.cover=nil;s.coverOrigin=nil end
    if s.escape or s.transition or s.floorRecovery or s.afterStair or s.recovery then s.cover=nil;s.coverOrigin=nil;return nil end
    if not target or target.removed or target.healthPercent<=0 or target.z~=player.z then return nil end
    if w.healingBlocksMovement or s.corpseHold or s.stackMove or s.lootOwner or (w.lootOwner and w.lootOwner~='') or player.health*100/player.maxHealth<(p.minHealthPercent or 40) then return nil end
    local threats,occupied,nearby={},{},0
    for _,c in ipairs(w.creatures) do
        if not c.removed and c.healthPercent>0 and c.z==player.z then
            occupied[cell(c)]=true
            if c.kind=='monster' and distance(player,c)<=8 then
                threats[#threats+1]=c;if distance(player,c)<=4 then nearby=nearby+1 end
            end
        end
    end
    if #threats<2 then s.cover=nil;s.coverOrigin=nil;return nil end
    if not s.cover and nearby<2 then return nil end
    local tiles={};for _,t in ipairs(w.tiles) do if t.z==player.z then tiles[cell(t)]=t end end
    local dirs={{0,-1,'UP'},{1,0,'RIGHT'},{0,1,'DOWN'},{-1,0,'LEFT'}}
    local forbidden={}
    for _,point in ipairs(p.route or {}) do if point.transition or point.step then forbidden[cell(point)]=true end end
    local function clean(pos)
        local t=tiles[cell(pos)]
        return t and t.walkable and not t.emergencyOnly and not forbidden[cell(pos)]
    end
    local function openings(pos)
        local count=0
        for y=-1,1 do for x=-1,1 do if x~=0 or y~=0 then
            local t=tiles[cell({x=pos.x+x,y=pos.y+y,z=pos.z})]
            if not t or t.walkable or t.stepable or t.emergencyStepable or t.emergencyOnly then count=count+1 end
        end end end
        return count
    end
    local function pressure(pos)
        local adjacent,nearest=0,99
        for _,c in ipairs(threats) do local d=distance(pos,c);if d<=1 then adjacent=adjacent+1 end;nearest=math.min(nearest,d) end
        return adjacent,nearest
    end
    local state=s.cover
    if state then
        if now>=state.untilTime or not clean(state.goal) or (occupied[cell(state.goal)] and cell(state.goal)~=cell(player)) then abandon('destination expired or blocked; normal combat resumes');return nil end
        if cell(player)==cell(state.goal) then
            state.arrivedAt=state.arrivedAt or now
            if openings(player)>state.openings then abandon('cover changed; normal combat resumes');return nil end
            if distance(player,target)<=(p.attackRange or 1) and Hunt.clearShot(w,player,target) then return nil end
            for _,c in ipairs(threats) do
                if c.id~=target.id and Hunt.matches(p,c) and not Hunt.deferred(p,s,w,c,now) and distance(player,c)<=(p.attackRange or 1) and Hunt.clearShot(w,player,c) then
                    s.focus=nil;s.spellFocusId=nil;s.acquireCandidate=c.id
                    if s.spellTarget then SpellTargets.cancel(s,now,'attack a monster that reached cover') end
                    return nil
                end
            end
            if now-state.arrivedAt>=4000 then abandon('monsters did not approach within four seconds; normal combat resumes');return nil end
            return {kind='wait',ms=40,reason='cover: waiting at chokepoint for monsters'}
        end
    end
    if player.walking or now<(s.defensiveNextAt or 0) then
        if state then return {kind='wait',ms=25,reason='cover: continuing committed detour'} end
        return nil
    end
    s.defensiveNextAt=now+400
    local origin=s.coverOrigin or {x=player.x,y=player.y,z=player.z}
    local initialOpen=openings(player);local initialAdjacent,initialNearest=pressure(player)
    local queue,head={{x=player.x,y=player.y,z=player.z,depth=0,adjacent=initialAdjacent,nearest=initialNearest}},1
    local seen={[cell(player)]=true};local best,bestScore=nil,math.huge
    while head<=#queue do
        local node=queue[head];head=head+1
        if node.depth<4 then for _,d in ipairs(dirs) do
            local pos={x=node.x+d[1],y=node.y+d[2],z=node.z,depth=node.depth+1,key=node.key or d[3]}
            local k=cell(pos)
            if not seen[k] and math.abs(pos.x-origin.x)+math.abs(pos.y-origin.y)<=4 and clean(pos) and not occupied[k] and distance(pos,target)<=7 then
                local adjacent,nearest=pressure(pos)
                if adjacent<=node.adjacent and nearest>=node.nearest then
                    seen[k]=true;pos.adjacent=adjacent;pos.nearest=nearest;queue[#queue+1]=pos
                    if state then
                        if k==cell(state.goal) then best=pos;break end
                    else
                        local open=openings(pos);local exits=0
                        for _,edge in ipairs(dirs) do local e={x=pos.x+edge[1],y=pos.y+edge[2],z=pos.z};if clean(e) and not occupied[cell(e)] then exits=exits+1 end end
                        local score=open*100+adjacent*200+pos.depth*10
                        if exits>0 and open<=initialOpen-2 and Hunt.clearShot(w,pos,target) and score<bestScore then best=pos;bestScore=score;best.openings=open end
                    end
                end
            end
        end end
        if state and best then break end
    end
    if not best then if state then abandon('no safe path to destination; normal combat resumes') end;return nil end
    if not state then
        s.coverOrigin=origin
        s.cover={goal={x=best.x,y=best.y,z=best.z},openings=best.openings,untilTime=now+10000}
        note('detour to '..cell(best)..'; exposed sides '..initialOpen..' -> '..best.openings..'; route waypoint retained')
    end
    return {kind='step',key=best.key,reason='defensive positioning: fewer exposed melee sides'}
end
function Hunt.kite(p,s,w,now,target)
    if not p.experimentalKiting or (p.attackRange or 1)<2 then return nil end
    local player=w.player
    local threats={}
    for _,c in ipairs(w.creatures) do
        if c.kind=='monster' and not c.removed and c.healthPercent>0 and not Hunt.deferred(p,s,w,c,now) and (distance(player,c)<=1 or Hunt.clearShot(w,player,c)) then threats[#threats+1]=c end
    end
    local clearanceCache={}
    local function clearance(pos)
        local key=cell(pos)
        if clearanceCache[key] then return clearanceCache[key] end
        local nearest=math.huge
        for _,c in ipairs(threats) do
            if c.kind=='monster' and not c.removed and c.healthPercent>0 then nearest=math.min(nearest,distance(pos,c)) end
        end
        clearanceCache[key]=nearest; return nearest
    end
    local current=clearance(player)
    local desired=math.min(p.kiteDistance or 3,p.attackRange or 1)
    -- The last confirmed route checkpoint is the part of the cave we just
    -- cleared. It is a preference, never a movement permission: clearance,
    -- pressure, walkability and occupied-tile guards below remain decisive.
    local routeAnchor=p.kiteTowardLastWaypoint and s.checkpoint and s.checkpoint.z==player.z and s.checkpoint or nil
    local anchorDistance=routeAnchor and distance(player,routeAnchor) or nil
    -- Defensive retreat remains first; optional diagonal sidesteps must not
    -- let a fleeing focus leave the screen while we circle in place.
    local diagonal=p.diagonalKiting and target and not focusFollowRange(p,s,target) and target.z==player.z and distance(player,target)<=(p.attackRange or 1) and Hunt.clearShot(w,player,target)
    local initialOffset=diagonal and diagonalOffset(player,target) or 0
    local retreating=current<desired
    if s.kiting then s.kiting.pressured=false end
    if not retreating and (not diagonal or initialOffset==0) then return nil end
    if not s.kiting then s.kiting={origin={x=player.x,y=player.y,z=player.z},nextAt=0,started=now} end
    local state=s.kiting; state.pressured=retreating
    if player.walking then return {kind='wait',ms=25} end
    local tiles={}
    for _,t in ipairs(w.tiles) do tiles[cell(t)]=t.walkable end
    local canShoot=sightChecker(w,target)
    for _,c in ipairs(w.creatures) do if not c.removed and c.healthPercent>0 then tiles[cell(c)]=false end end
    local pressureCache={}
    local function pressure(pos)
        local key=cell(pos)
        if pressureCache[key] then return pressureCache[key] end
        local risk=0
        for _,c in ipairs(threats) do
            local d=distance(pos,c)
            if d<=7 then risk=risk+100/((d+0.5)*(d+0.5)) end
        end
        pressureCache[key]=risk; return risk
    end
    local initialPressure=pressure(player)
    local directions={{0,-1,'UP'},{1,0,'RIGHT'},{0,1,'DOWN'},{-1,0,'LEFT'}}
    local queue,first={{x=player.x,y=player.y,z=player.z,depth=0,safe=current,risk=initialPressure}},1
    local seen={[cell(player)]=true}
    local best,bestScore=nil,-math.huge
    local escape,escapeScore=nil,-math.huge
    local learned,lootPreference
    local preferenceCache={}
    local function preference(pos)
        if not lootPreference then
            learned=p.experimentalAdaptive and AdaptiveHunt.preference(p,s,w,now,threats)
            lootPreference=Hunt.lootPreference(p,s,w,now)
        end
        local key=cell(pos)
        if preferenceCache[key]==nil then preferenceCache[key]=lootPreference(pos)+(learned and learned(pos) or 0)*0.01 end
        return preferenceCache[key]
    end
    local bestNode,escapeNode
    while first<=#queue do
        local node=queue[first]; first=first+1
        if node.depth<3 then for _,d in ipairs(directions) do
            local pos={x=node.x+d[1],y=node.y+d[2],z=node.z,depth=node.depth+1,key=node.key or d[3]}
            local k=cell(pos); local safe=clearance(pos); local risk=pressure(pos)
            local shooting=distance(pos,target)<=(p.attackRange or 1) and canShoot(pos)
            -- Every step must preserve minimum clearance and avoid increasing
            -- pressure from the pack, not merely improve the final endpoint.
            if tiles[k] and not seen[k] and safe>=node.safe and risk<=node.risk+0.001 and distance(pos,state.origin)<=12 then
                pos.safe=safe; pos.risk=risk; pos.shotPath=(node.shotPath~=false and shooting)
                seen[k]=true; queue[#queue+1]=pos
                local offset=diagonal and diagonalOffset(pos,target) or 0
                if (retreating and (safe>current or risk<initialPressure-0.01)) or
                    (not retreating and pos.shotPath and offset<initialOffset) then
                    local exits=0
                    for _,edge in ipairs(directions) do if tiles[cell({x=pos.x+edge[1],y=pos.y+edge[2],z=pos.z})] then exits=exits+1 end end
                    local score=math.min(safe,desired)*1000-risk*10+exits*3-pos.depth*10
                    if routeAnchor then
                        score=score+(anchorDistance-distance(pos,routeAnchor))*25
                    end
                    if diagonal then
                        if retreating then score=score-offset*15
                        else score=-offset*100-pos.depth*10 end
                    end
                    if state.previous and k==state.previous and now<(state.reverseAt or 0) then score=score-5 end
                    -- Build loot/learning preferences only for an actual tie;
                    -- most escape decisions have a unique safer candidate.
                    if pos.shotPath and (score>bestScore or (score==bestScore and preference(pos)>preference(bestNode))) then best=pos.key;bestScore=score;bestNode=pos end
                    if not best and (score>escapeScore or (score==escapeScore and preference(pos)>preference(escapeNode))) then escape=pos.key;escapeScore=score;escapeNode=pos end
                end
            end
        end end
    end
    -- With several close enemies, allow breaking sight if no safer firing
    -- position exists. The selected target stays selected for automatic shots.
    if not best and retreating and #threats>=2 then best=escape end
    if best then
        state.previous=cell(player); state.reverseAt=now+1000
        return {kind='step',key=best}
    end
    -- No safe escape: retain autoattack and let spell/heal policy run.
    return nil
end
local function stop(message) return {kind='stop',message=message} end
function Hunt.safeApproach(p,s,w,key,now,allowNearbyPressure)
    if not p.experimentalKiting or not key then return true end
    if allowNearbyPressure then return true end
    local dx=key=='RIGHT' and 1 or key=='LEFT' and -1 or 0
    local dy=key=='DOWN' and 1 or key=='UP' and -1 or 0
    local pos={x=w.player.x+dx,y=w.player.y+dy,z=w.player.z}
    local desired=math.min(p.kiteDistance or 3,p.attackRange or 1)
    for _,c in ipairs(w.creatures) do
        if c.kind=='monster' and not c.removed and c.healthPercent>0 and not Hunt.deferred(p,s,w,c,now) and
            distance(pos,c)<math.min(desired,distance(w.player,c)) then return false end
    end
    return true
end
function Hunt.deferred(p,s,w,c,now)
    local entry=s.wallTargets and s.wallTargets[c.id]
    if not entry then return false end
    -- A resumed/older session can contain a partially written wall entry.
    -- Treat it as stale instead of comparing an absent position and stopping
    -- the hunt with a Lua nil-number error.
    if type(now)~='number' or type(entry.untilTime)~='number' or not entry.player or entry.player.x==nil or entry.player.y==nil or entry.player.z==nil or
        not w.player or w.player.x==nil or w.player.y==nil or w.player.z==nil or not c or c.x==nil or c.y==nil or c.z==nil or
        not entry.position then
        s.wallTargets[c.id]=nil; return false
    end
    if now>=entry.untilTime or cell(c)~=entry.position or distance(w.player,entry.player)>=3 or
        (not entry.noProgress and distance(w.player,c)<=(p.attackRange or 1) and Hunt.clearShot(w,w.player,c)) then
        s.wallTargets[c.id]=nil; return false
    end
    return true
end
local function deferTarget(p,s,w,target,now,noProgress)
    s.wallTargets=s.wallTargets or {}
    for id,entry in pairs(s.wallTargets) do if now>=entry.untilTime then s.wallTargets[id]=nil end end
    s.wallTargets[target.id]={position=cell(target),player={x=w.player.x,y=w.player.y,z=w.player.z},untilTime=now+5000,noProgress=noProgress}
    if s.focus and s.focus.id==target.id then
        s.diagnostics[#s.diagnostics+1]='Target focus released: '..target.name..' - '..(noProgress and 'combat timeout' or 'unreachable')
        s.focus=nil;s.spellFocusId=nil
    end
    s.active=nil; s.retargeting=nil; s.wallClearAt=now+500; s.wallClearAttempts=1
    s.diagnostics[#s.diagnostics+1]='Target '..target.name..(noProgress and ' has no combat progress' or ' has no reachable firing position in loaded map')..'; deferred for up to 5 seconds while route continues'
    return {kind='key',key='COMMA',ms=25}
end
-- Client selection is not durable: rune cursor cleanup can clear it with ESC.
-- Retain the creature ID separately and verify selection after each normal
-- attack-key input. Never assume SPACE selected the remembered creature.
local focusedCorpseEvidence
function Hunt.focusAction(p,s,w,now,target,ready)
    if not p.focusTarget and not s.spellFocusId and not (s.focus and s.focus.priority) then s.focus=nil; return nil end
    local f=s.focus
    if not f then
        if (p.focusTarget or s.spellFocusId) and target and target.z==w.player.z and Hunt.matches(p,target) and
            not Hunt.deferred(p,s,w,target,now) and Hunt.combatReachable(p,w,target) then
            s.focus={id=target.id,name=target.name,z=target.z}
            rememberFocus(p,s,w,now,s.focus,target)
        end
        return nil
    end
    local function release(reason)
        s.diagnostics[#s.diagnostics+1]='Target focus released: '..f.name..' - '..reason
        s.focus=nil; s.spellFocusId=nil; s.retargeting=nil
    end
    if f.z~=w.player.z then release('floor changed'); return nil end
    local wanted
    for _,c in ipairs(w.creatures) do if c.id==f.id then wanted=c; break end end
    local function defend(reason)
        if focusPursuitAllowed(p,s,w,f,now) then
            return {kind='wait',ms=40,reason=reason}
        end
        local threat=wanted
        if not threat then
            for _,c in ipairs(w.creatures) do
                if Hunt.matches(p,c) and c.z==w.player.z and not Hunt.deferred(p,s,w,c,now) and
                    (not threat or distance(w.player,c)<distance(w.player,threat)) then threat=c end
            end
        end
        if threat and not s.corpseHold and not s.recovery then
            local retreat=Hunt.kite(p,s,w,now,threat)
            if retreat then return retreat end
        end
        return {kind='wait',ms=40,reason=reason}
    end
    if not wanted then
        f.missingAt=f.missingAt or now
        if not s.stackMove and not (s.corpseHold and (now<s.corpseHold.untilTime or w.player.walking)) then
            local evidence=focusedCorpseEvidence(s,w,f)
            if evidence then
                release('new corpse/container at last seen position (item '..evidence.id..')')
                if w.targetId==f.id then return {kind='key',key='COMMA',ms=25} end
                return nil
            end
        end
        -- Keep brief battle-list gaps, but do not spend the full pursuit grace
        -- on an invisible monster while a visible one is already attackable.
        -- A visible fleeing target still retains its focus, including after healing.
        if ready and now-f.missingAt>=300 and not focusPursuitAllowed(p,s,w,f,now) and not s.stackMove and
            not (s.corpseHold and (now<s.corpseHold.untilTime or w.player.walking)) then
            release('not visible; '..ready.name..' is in attack range with clear sight')
            return nil
        end
        -- A pursued monster may leave the loaded view for a moment. Follow
        -- only its last observed position, never extrapolate through unknown
        -- terrain or keep cycling attack keys at an invisible creature.
        local pursuing=f.following and f.position and f.seenAt
        local grace=pursuing and now-f.seenAt<3000 or not pursuing and now-f.missingAt<1000
        if grace then
            local defensive=defend('focused target temporarily missing')
            if defensive.kind~='wait' or not pursuing or w.player.walking or s.corpseHold or s.stackMove or s.recovery then return defensive end
            local toward=Hunt.path(w,f.position,1,nil,nil,nil,diagonalWalking(p))
            if toward and Hunt.safeApproach(p,s,w,toward,now,focusPursuitAllowed(p,s,w,f,now)) then
                return {kind='step',key=toward,reason='following focused target last seen position'}
            end
            return defensive
        end
        release(pursuing and 'not visible within 3-second pursuit grace' or 'not visible for 1 second')
        if w.targetId==f.id then return {kind='key',key='COMMA',ms=25} end
        return nil
    end
    f.missingAt=nil
    if wanted.z~=w.player.z or not Hunt.matches(p,wanted) or wanted.name~=f.name then
        release('dead, removed or no longer permitted'); return nil
    end
    rememberFocus(p,s,w,now,f,wanted)
    if Hunt.deferred(p,s,w,wanted,now) then release('target deferred'); return nil end
    if not Hunt.combatReachable(p,w,wanted) then
        f.blockedAt=f.blockedAt or now
        if now-f.blockedAt<1500 then return defend('focused target: checking temporary path blockage') end
        release('no reachable firing position for 1.5 seconds'); return nil
    end
    f.blockedAt=nil
    if w.preciseTargeting and w.targetId~=f.id and not Hunt.clearShot(w,w.player,wanted) and not s.stackMove and
        not (s.corpseHold and (now<s.corpseHold.untilTime or w.player.walking)) then
        local toward=Hunt.firingStep(w,wanted,p.attackRange or 1,nil,diagonalWalking(p))
        if not toward then toward=Hunt.firingStep(w,wanted,p.attackRange or 1,true,diagonalWalking(p)) end
        if toward and not w.player.walking and Hunt.safeApproach(p,s,w,toward,now,focusPursuitAllowed(p,s,w,f,now)) then
            return {kind='step',key=toward,reason='moving to a clear firing position before target selection'}
        end
        return {kind='wait',ms=25,reason='focused target has no current line of sight'}
    end
    if target and target.id==f.id then
        if f.restoreAt then s.diagnostics[#s.diagnostics+1]='Target focus restored: '..f.name..' ('..f.id..')' end
        f.restoreAt=nil; f.attempts=nil; f.retryAt=nil; s.retargeting=nil
        return nil
    end
    if not f.restoreAt then
        f.restoreAt=now; f.attempts=0; f.retryAt=now
        s.diagnostics[#s.diagnostics+1]='Restoring target focus: '..f.name..' ('..f.id..') after selection changed'
    end
    if now-f.restoreAt>=4000 or (f.attempts>=math.min(16,math.max(5,#w.creatures+1)) and now>=f.retryAt) then
        if s.defensiveTargetId==f.id then s.defensiveTargetId=nil;s.defenseRetryAt=now+5000 end
        if f.priority then
            -- A failed SPACE cycle must not immediately restart with the same
            -- or another priority monster. Let ordinary combat progress first.
            s.priorityRetryAt=now+5000
            s.diagnostics[#s.diagnostics+1]='Priority selection cooldown: 5 seconds; current combat target remains available'
        end
        release('reselection not confirmed within retry budget'); return nil
    end
    -- Do not inject keys into a pending corpse-use gesture. Healing is gated
    -- before this policy, and defensive movement remains possible between keys.
    if s.corpseHold and (now<s.corpseHold.untilTime or w.player.walking) then
        return {kind='wait',ms=40,reason='target focus: corpse input settling'}
    end
    if now>=f.retryAt then
        f.attempts=f.attempts+1; f.retryAt=now+350; s.lastAttack=now
        if w.preciseTargeting then return {kind='key',key=p.attackKey or 'SPACE',ms=25,selectTarget=wanted,selectRange=0,fastTargets={wanted.id}} end
        return {kind='key',key=p.attackKey or 'SPACE',ms=25}
    end
    return defend('target focus: waiting for selection confirmation')
end
function Hunt.retarget(p,s,w,now,target)
    if not p.experimentalKiting or w.player.walking then return nil end
    -- Keep a living selected monster even when it runs beyond weapon range
    -- or around a reachable corner. Ordinary approach and retreat still apply.
    -- Unreachable/deferred targets and combat timeouts retain their fallbacks.
    if target and (p.focusTarget or s.spellFocusId==target.id or (s.focus and s.focus.priority and s.focus.id==target.id)) and target.id==w.targetId and Hunt.matches(p,target) and
        not Hunt.deferred(p,s,w,target,now) and Hunt.combatReachable(p,w,target) then
        s.retargeting=nil; return nil
    end
    local best,bestDistance=nil,math.huge
    local count=0
    for _,c in ipairs(w.creatures) do
        if Hunt.matches(p,c) and not Hunt.deferred(p,s,w,c,now) then
            count=count+1
            local d=distance(w.player,c)
            if d<=(p.attackRange or 1) and Hunt.clearShot(w,w.player,c) and
                (d<bestDistance or (d==bestDistance and target and c.id==target.id)) then best=c; bestDistance=d end
        end
    end
    if not best or not target or best.id==target.id then s.retargeting=nil; return nil end
    local r=s.retargeting
    if not r then r={attempts=0,nextAt=0}; s.retargeting=r end
    if now<r.nextAt then return nil end
    if r.attempts>=math.min(count+1,8) then r.attempts=0; r.cleared=nil; r.nextAt=now+2000; return nil end
    r.attempts=r.attempts+1; r.nextAt=now+350
    if not r.cleared and not Hunt.clearShot(w,w.player,target) then
        r.cleared=true
        return {kind='key',key='COMMA',ms=25}
    end
    return {kind='key',key=p.attackKey or 'SPACE',ms=25}
end
local function advance(p,s,player,now)
    s.forcedStep=nil
    s.checkpoint={x=player.x,y=player.y,z=player.z}
    s.recovery=nil; s.recoveryTried=nil
    s.routeRetryAt=nil; s.routeBlockCount=nil; s.routeBlockReportAt=nil
    s.afterStair=nil
    s.progressAt=now; s.lastPosition=cell(player); s.travelAt=nil
    s.index=s.index+1
    if s.escape then
        if s.index>#p.route then s.index=1 end
        return {kind='log',message='Fremdmonster-Rueckzug: aufgezeichneter Wegpunkt erreicht; weiter zu '..s.index}
    end
    if s.index>#p.route then
        if p.returnToStart then s.index=1; s.returning=true; return {kind='log',message='Round '..s.round..' route finished; returning to first waypoint'} end
        s.index=1; s.round=s.round+1
        if s.round>(p.rounds or 1) then return {kind='done',message='Route finished'} end
    end
    return {kind='log',message='Waypoint reached; next '..s.index}
end
-- Flexible points belong only to explicitly recorded walking corridors.
-- A known clear path is required; closeness across a wall is not arrival.
function Hunt.flexibleRoutePassed(p,s,w)
    if s.returning or s.transition or s.recovery or s.afterStair or s.escape or s.forcedStep or s.restUntil then return false end
    local index=s.index
    if not index or index<=1 or index>=#p.route then return false end
    local point,nextPoint=p.route[index],p.route[index+1]
    local radius=point.radius or 0
    if radius<=0 or point.transition or point.step or w.player.z~=point.z then return false end
    if distance(w.player,point)<=radius then
        local key,arrived,steps=Hunt.path(w,point,0,nil,false,nil,diagonalWalking(p))
        if (key or arrived) and steps and steps<=radius then return true end
    end
    -- If combat/looting already carried us along the next segment, do not
    -- backtrack. Never cross an action, floor, final point or unknown path.
    if nextPoint.z~=point.z then return false end
    local dx,dy=nextPoint.x-point.x,nextPoint.y-point.y
    local length=dx*dx+dy*dy
    if length==0 or distance(point,nextPoint)>8 then return false end
    local px,py=w.player.x-point.x,w.player.y-point.y
    local progress=(px*dx+py*dy)/length
    if progress<=0 or progress>1 then return false end
    local cross=px*dy-py*dx
    if cross*cross>radius*radius*length then return false end
    local key,arrived,steps=Hunt.path(w,nextPoint,0,nil,false,nil,diagonalWalking(p))
    return not not ((key or arrived) and steps and steps<=8)
end
local function forcedStepAction(p,s,player,now,goal,reason)
    local delta=routeDiagonalSteps[goal.step]
    if not delta then return nil end
    local f=s.forcedStep
    if not f or f.index~=s.index or f.round~=s.round or f.key~=goal.step then
        f={index=s.index,round=s.round,key=goal.step,
            from={x=goal.x,y=goal.y,z=goal.z},to={x=goal.x+delta[1],y=goal.y+delta[2],z=goal.z},attempts=1,retryAt=now+750}
        s.forcedStep=f
        return {kind='step',key=f.key,explicitRouteDiagonal=true,reason=reason or 'aufgezeichneter Diagonalschritt'}
    end
    if cell(player)==cell(f.to) then
        if player.walking then return {kind='wait',ms=25,reason='Diagonalschritt: Bewegung abschliessen'} end
        s.forcedStep=nil
        return advance(p,s,player,now)
    end
    if cell(player)~=cell(f.from) then
        s.forcedStep=nil
        return {kind='log',message='Diagonalschritt landete nicht auf dem erwarteten Feld; Routenpunkt '..s.index..' bleibt aktiv'}
    end
    if player.walking then return {kind='wait',ms=25,reason='Diagonalschritt: Bewegung abschliessen'} end
    if now<(f.retryAt or 0) then return {kind='wait',ms=25,reason='Diagonalschritt: bestaetigte Wiederholung abwarten'} end
    if f.attempts>=5 then
        f.attempts=0;f.retryAt=now+5000
        return {kind='log',message='Diagonalschritt bei Wegpunkt '..s.index..' blockiert; Route bleibt aktiv und versucht es in 5 Sekunden erneut'}
    end
    f.attempts=f.attempts+1;f.retryAt=now+750
    return {kind='step',key=f.key,explicitRouteDiagonal=true,reason=reason or 'aufgezeichneten Diagonalschritt wiederholen'}
end
local function escapePrefix(e) return e.cause=='portal' and 'Portal-Rueckzug' or 'Fremdmonster-Rueckzug' end
local function escapeThreatCreature(foreign,c)
    if not c or c.kind~='monster' then return false end
    if foreign and c.id==foreign.id then return true end
    return string.find(normalizedMonsterWords(c.name),' portal ',1,true)~=nil
end
local function escapeFollowerVisible(p,s,w,foreign,now)
    for _,c in ipairs(w.creatures or {}) do
        local permitted=(s.escape and s.escape.cause=='portal') or Hunt.matches(p,c)
        if not escapeThreatCreature(foreign,c) and permitted and c.kind=='monster' and
            not c.removed and c.healthPercent>0 and
            not Hunt.deferred(p,s,w,c,now) then return true end
    end
    return false
end
local function resolveInitialWaypoint(p,s,w,now)
    if s.routeStartResolved then return end
    -- A non-default index is an explicit restored/manual starting point.
    -- Only a brand-new session at waypoint 1 gets automatic alignment.
    if s.index~=1 then s.routeStartResolved=true;return end
    s.routeStartResolved=true
    local current=w.player
    -- If the route begins on another floor, retain waypoint 1 so the normal
    -- floor-recovery logic can rejoin the recorded stair sequence safely.
    if p.route[1] and p.route[1].z~=current.z then
        s.checkpoint={x=current.x,y=current.y,z=current.z}
        s.progressAt=now;s.lastPosition=cell(current)
        return
    end
    local nearest,nearestDistance
    for index,point in ipairs(p.route or {}) do
        if point.z==current.z then
            local d=distance(current,point)
            if not nearestDistance or d<nearestDistance then
                nearest=index;nearestDistance=d
            end
        end
    end
    s.checkpoint={x=current.x,y=current.y,z=current.z}
    s.progressAt=now;s.lastPosition=cell(current)
    if nearest and nearest~=s.index then
        local previous=s.index
        s.index=nearest
        s.travelAt=nil;s.travelGoal=nil;s.routeRetryAt=nil;s.routeBlockCount=nil;s.routeBlockReportAt=nil
        s.diagnostics[#s.diagnostics+1]='Starting at nearest waypoint '..nearest..' ('..cell(p.route[nearest])..') instead of waypoint '..previous
    end
end
local function beginForeignEscape(s,foreign,now,cause)
    local previousCause=s.escape and s.escape.cause
    if cause=='portal' and (previousCause~='portal' or type(s.portalCooldownUntil)~='number') then
        s.portalCooldownUntil=now+portalSafetyWaitMs
    end
    if cause=='portal' and foreign then
        s.portalMarker={x=foreign.x,y=foreign.y,z=foreign.z,id=foreign.id or 24021,instance=tostring(foreign.id or 24021),name=foreign.name or 'Nightmare Portal',kind='portal',icon='!'}
    end
    if not s.escape then
        s.escape={name=foreign.name,id=foreign.id,cause=cause,started=now,lastPosition=nil,progressAt=now,clearAttempts=0,
            clearSelection=true,originZ=foreign.z}
        s.diagnostics[#s.diagnostics+1]=(cause=='portal' and 'Gefahrenportal erkannt: ' or 'Fremdes Monster erkannt: ')..foreign.name..'; Rueckzug zum ersten Wegpunkt'..(cause=='portal' and '; 20-Minuten-Sicherheitswartezeit ab Erkennung' or '')
    else
        s.escape.name=foreign.name;s.escape.id=foreign.id;s.escape.cause=cause or s.escape.cause;s.escape.clearSince=nil
        if cause=='portal' and s.escape.originZ==nil then s.escape.originZ=foreign.z end
    end
    s.active=nil;s.focus=nil;s.spellFocusId=nil;s.retargeting=nil;s.kiting=nil;s.acquireCandidate=nil;s.attackAttempts=0
    s.localPickup=nil;s.lootDetouring=nil;s.stackMove=nil;s.corpseHold=nil;s.lootRoutePass=nil;s.passedWaypoint=nil;s.forcedStep=nil
    s.returning=nil;s.restUntil=nil;s.recovery=nil;s.recoveryTried=nil;s.afterStair=nil
    s.floorRecovery=nil
end
local function escapeGoal(p,s,player)
    if not s.escape.patrol and p.route[1].z==player.z then return p.route[1],true end
    local count=#p.route
    for offset=0,count-1 do
        local index=((s.index-1+offset)%count)+1
        if p.route[index].z==player.z then s.index=index;return p.route[index],false end
    end
end
local function foreignEscapeAction(p,s,w,now,foreign)
    local e=s.escape
    local prefix=escapePrefix(e)
    local selectedThreat=false
    if w.targetId~=0 then
        for _,c in ipairs(w.creatures or {}) do if c.id==w.targetId and escapeThreatCreature(foreign,c) then selectedThreat=true;break end end
    end
    -- Clear the selection that existed when the emergency began once. Later
    -- permitted targets remain selected so autoattack can continue while the
    -- route keeps moving. Portal/foreign threats themselves are always cleared.
    if e.clearSelection==nil then e.clearSelection=not e.patrol end
    if w.targetId==0 then e.clearSelection=false;e.clearAttempts=0 end
    if w.targetId~=0 and (e.clearSelection or selectedThreat) and (e.clearAttempts or 0)<3 then
        e.clearAttempts=(e.clearAttempts or 0)+1
        return {kind='key',key='COMMA',ms=20,reason=prefix..': Angriff beenden'}
    end
    if w.player.walking then return {kind='wait',ms=20,reason=prefix..': Schritt abschliessen'} end
    local combat=Hunt.escapeCombatAction and Hunt.escapeCombatAction(p,s,w,now,foreign)
    if combat then return combat end
    local goal,direct=escapeGoal(p,s,w.player)
    if not goal then return {kind='wait',ms=100,reason=prefix..': kein aufgezeichneter Punkt auf dieser Etage'} end
    if e.lastPosition~=cell(w.player) then e.lastPosition=cell(w.player);e.progressAt=now end
    local navigationWorld=w
    if s.terrain then navigationWorld={player=w.player,creatures=w.creatures,tiles=s.terrainList,
        _terrainGraph=s.terrainGraph,_pathBlocked=w._pathBlocked} end
    local clean,arrived,cleanSteps=Hunt.path(navigationWorld,goal,0,nil,true,nil,diagonalWalking(p))
    local field,fieldArrived,fieldSteps
    if not arrived and canShorten(p,w.player,goal,cleanSteps) and hasAdditionalStepableTiles(navigationWorld) then
        field,fieldArrived,fieldSteps=Hunt.path(navigationWorld,goal,0,nil,true,true,diagonalWalking(p))
    end
    local key=clean
    if fieldArrived or (field and (not clean or (fieldSteps and cleanSteps and fieldSteps<cleanSteps))) then key=field;arrived=fieldArrived end
    -- Lava is not a shorter-route option, even in escape mode. Try it only
    -- when both the clean and ordinary-field graphs provide no next step.
    local emergencyLava=false
    if not key and not arrived then
        key,arrived=Hunt.path(navigationWorld,goal,0,nil,true,'emergency',diagonalWalking(p))
        emergencyLava=key~=nil
    end
    if arrived then
        if direct then
            if e.cause=='portal' and s.portalCooldownUntil and now<s.portalCooldownUntil then
                e.patrol=true;e.originZ=e.originZ or w.player.z;s.index=1
                if not p.route[1].transition and not p.route[1].step and #p.route>1 then s.index=2 end
                return {kind='log',message='Gefahrenportal: Startpunkt erreicht; aktive Flucht zu Wegpunkt '..s.index..' bis zu einem aufgezeichneten Etagenwechsel'}
            end
            if foreign then
                e.clearSince=nil
                if #p.route==1 and not p.route[1].transition and not p.route[1].step then return {kind='wait',ms=100,reason=prefix..': kein weiterer Wegpunkt vorhanden'} end
                e.patrol=true;s.index=1
                if not p.route[1].transition and not p.route[1].step and #p.route>1 then s.index=2 end
                return {kind='log',message=(e.cause=='portal' and 'Gefahrenportal' or 'Fremdes Monster')..' am ersten Wegpunkt weiterhin sichtbar; Ausweichlauf zu Wegpunkt '..s.index}
            end
            e.clearSince=e.clearSince or now
            if now-e.clearSince<3000 then return {kind='wait',ms=50,reason=prefix..': Startpunkt drei Sekunden pruefen'} end
            s.escape=nil;s.index=1;s.progressAt=now;s.travelAt=nil;s.travelGoal=nil;s.checkpoint={x=w.player.x,y=w.player.y,z=w.player.z}
            return {kind='log',message=prefix..' abgeschlossen; Route beginnt wieder bei Wegpunkt 1'}
        end
        if e.cause=='portal' and s.portalCooldownUntil and now<s.portalCooldownUntil then
            local safeFloor=e.originZ~=nil and w.player.z~=e.originZ
            local follower=escapeFollowerVisible(p,s,w,foreign,now)
            if safeFloor and not foreign and not follower then
                local remaining=math.ceil((s.portalCooldownUntil-now)/1000)
                return {kind='wait',ms=math.min(1000,s.portalCooldownUntil-now),reason=prefix..': andere Etage erreicht; Sicherheitswartezeit noch '..remaining..' Sekunden'}
            end
            if goal.transition then
                local t=goal.transition
                local transitionZ=t.to and t.to.z or t.toZ
                if safeFloor and transitionZ==e.originZ then
                    return {kind='wait',ms=50,reason=prefix..': sichere Etage halten; nicht zum Portal zurueckwechseln'}
                end
                s.transition={from=goal,to=t.to,toZ=t.to and t.to.z or t.toZ,deadline=now+(t.timeoutMs or 3000)}
                return transitionAction(t,prefix..' ueber aufgezeichneten Etagenwechsel')
            end
            if goal.step then return forcedStepAction(p,s,w.player,now,goal,prefix..' ueber aufgezeichneten Diagonalschritt') end
            return advance(p,s,w.player,now)
        end
        if not foreign then
            e.clearSince=e.clearSince or now
            if now-e.clearSince<3000 then return {kind='wait',ms=50,reason=prefix..': aktuellen Wegpunkt drei Sekunden pruefen'} end
            s.escape=nil;s.progressAt=now;s.travelAt=nil;s.travelGoal=nil;s.checkpoint={x=w.player.x,y=w.player.y,z=w.player.z}
            return {kind='log',message=(e.cause=='portal' and 'Gefahrenportal' or 'Fremdmonster')..' nicht mehr sichtbar; normale Route wird bei Wegpunkt '..s.index..' fortgesetzt'}
        end
        if goal.transition then
            local t=goal.transition
            s.transition={from=goal,to=t.to,toZ=t.to and t.to.z or t.toZ,deadline=now+(t.timeoutMs or 3000)}
            return transitionAction(t,prefix..' ueber aufgezeichneten Etagenwechsel')
        end
        if goal.step then return forcedStepAction(p,s,w.player,now,goal,prefix..' ueber aufgezeichneten Diagonalschritt') end
        return advance(p,s,w.player,now)
    end
    if key then
                return {kind='step',key=key,emergencyLava=emergencyLava,reason=emergencyLava and prefix..': letzter Fluchtweg ueber Lava' or field==key and prefix..' ueber kuerzesten physisch begehbaren Weg' or prefix..' zum ersten Wegpunkt'}
    end
    if now-(e.reportAt or 0)>=5000 then
        e.reportAt=now
        s.diagnostics[#s.diagnostics+1]=prefix..' wartet auf freien Weg bei '..cell(w.player)..'; Aufgabe bleibt aktiv'
    end
    return {kind='wait',ms=100,reason=prefix..': Weg momentan blockiert'}
end
local function visibleLivingMonster(w)
    for _,creature in ipairs(w.creatures or {}) do
        if creature.kind=='monster' and not creature.removed and (creature.healthPercent or 0)>0 then return true end
    end
    return false
end
local function spellAction(p,s,w,now,target,allowSelection)
    if w.healingBlocksSpells or w.reserveRune then return nil end
    if now<(s.nextSpellAt or 0) then return nil end
    -- This planner only runs BETWEEN completed input gestures. Walking and
    -- waiting for a container/skin acknowledgement do not own the keyboard.
    local light=p.lightSpell
    if not w.preciseTargeting and light and light.enabled and (w.player.mana or 0)>=light.mana and now>=(s.lightAt or 0) and
        (not light.onlyWhenNoMonsters or not visibleLivingMonster(w)) then
        return {kind='spell',key=light.key,light=true}
    end
    local visibleMonster=visibleLivingMonster(w)
    local quietSpellAvailable=false
    if not visibleMonster then
        for _,v in ipairs(p.attackSpells or {}) do
            if v.enabled and v.onlyWhenNoMonsters then quietSpellAvailable=true;break end
        end
    end
    if target or SpellTargets.enabled(p) or quietSpellAvailable then
        local counts={}
        local function targetsInRange(range,spell,index)
            if counts[index]~=nil then return counts[index] end
            local count=0
            for _,creature in ipairs(w.creatures) do
                if creature.z==w.player.z and Hunt.matches(p,creature) and not Hunt.spellBlocked(p,creature,spell) and distance(w.player,creature)<=range and
                    (distance(w.player,creature)<=1 or Hunt.clearShot(w,w.player,creature)) then count=count+1 end
            end
            counts[index]=count
            return count
        end
        -- Mana thresholds also define the fallback priority: when several
        -- spells are ready, prefer the most expensive available spell. This
        -- lets a high-mana finisher (for example key 4 at 900 mana) win over
        -- the regular fallback (for example F at 200 mana), while a cooling
        -- down or otherwise ineligible spell is skipped automatically.
        local best,bestIndex
        for index,v in ipairs(p.attackSpells or {}) do
            local range=v.range or p.attackRange or 1
            local quiet=v.onlyWhenNoMonsters and not visibleMonster
            if v.enabled and (not v.onlyWhenNoMonsters or quiet) and (w.player.mana or 0)>=v.mana and now>=(s.spellTimes[index] or 0) and
                (not v.highestHealth or now>=((s.spellTargetRetry or {})[index] or 0)) then
                local chosen=quiet and nil or target
                if v.highestHealth and not quiet then chosen=SpellTargets.choose(p,s,w,now,v,index) end
                local eligible=quiet or (chosen and Hunt.matches(p,chosen) and not Hunt.spellBlocked(p,chosen,v) and distance(w.player,chosen)<=range and Hunt.clearShot(w,w.player,chosen) and
                    (allowSelection or chosen.id==w.targetId) and targetsInRange(range,v,index)>=(v.minTargets or 1))
                if eligible then
                    if not best or (v.mana or 0)>(best.mana or 0) or
                        (v.mana or 0)==(best.mana or 0) and index<bestIndex then
                        best={kind='spell',key=v.key,index=index,targetId=chosen and chosen.id or nil,highestHealth=(not quiet and v.highestHealth) or false,target=chosen,range=(not quiet and (v.highestHealth or w.preciseTargeting)) and range or nil,mana=v.mana or 0}
                        bestIndex=index
                    end
                end
            end
        end
        if best then best.mana=nil;return best end
    end
    if w.preciseTargeting and light and light.enabled and (w.player.mana or 0)>=light.mana and now>=(s.lightAt or 0) and
        (not light.onlyWhenNoMonsters or not visibleMonster) then return {kind='spell',key=light.key,light=true} end
end
-- During an escape patrol the route still has priority, but a permitted
-- ordinary monster standing in attack range should not be ignored. The portal
-- or configured foreign monster remains excluded; direct emergency retreat
-- never enters this helper until the first waypoint has been reached.
function Hunt.escapeCombatAction(p,s,w,now,foreign)
    local selected,ready
    local range=p.attackRange or 1
    for _,c in ipairs(w.creatures or {}) do
        local permitted=(s.escape and s.escape.cause=='portal') or Hunt.matches(p,c)
        if not escapeThreatCreature(foreign,c) and permitted and c.kind=='monster' and
            not c.removed and c.healthPercent>0 and
            not Hunt.deferred(p,s,w,c,now) and Hunt.combatReachable(p,w,c) then
            local d=distance(w.player,c)
            if c.id==w.targetId then selected=c end
            if d<=range and Hunt.clearShot(w,w.player,c) and
                (not ready or d<distance(w.player,ready) or d==distance(w.player,ready) and c.id<ready.id) then ready=c end
        end
    end
    if selected and selected.healthPercent>0 and not selected.removed and
        distance(w.player,selected)<=range and Hunt.clearShot(w,w.player,selected) then
        local cast=spellAction(p,s,w,now,selected,false)
        if cast then return cast end
        -- Selection already drives client autoattack. Yield this planner turn
        -- to escape movement instead of repeatedly pressing SPACE or waiting.
        return nil
    end
    if ready and w.targetId==0 and now-(s.lastAttack or 0)>=250 then
        -- Allow a fresh danger-target check after cycling. A SPACE press can
        -- land on the portal in a mixed battle list; the next snapshot must
        -- get the three bounded COMMA clears again.
        local e=s.escape
        if e then e.clearAttempts=0 end
        s.lastAttack=now
        return {kind='key',key=p.attackKey or 'SPACE',ms=25,reason='Portal-Rueckzug: erlaubtes Monster aus der Naehe waehlen'}
    end
end
function Hunt.spellResult(p,s,a,now,w)
    if s.spellTarget and a.index==s.spellTarget.index then s.spellTarget=nil end
    if a.highestHealth and a.target and w then
        -- A successful cast commits the new attack focus; never restore the
        -- previous low-health monster just because keep-target is enabled.
        s.spellFocusId=a.targetId
        s.focus={id=a.targetId,name=a.target.name,z=a.target.z}
        rememberFocus(p,s,w,now,s.focus,a.target)
        s.retargeting=nil
    end
    s.nextSpellAt=now+250
    if a.light then s.lightAt=now+p.lightSpell.intervalMs
    else s.spellTimes[a.index]=now+p.attackSpells[a.index].cooldownMs end
end
local function corpseSet(world)
    local set={}
    -- Baseline all items, including bags and small bodies without LyingCorpse.
    for _,t in ipairs(world.tiles) do
        local containers=0
        for _,i in ipairs(t.items) do
            set[identity(i)]=true
            local key='count:'..cell(t)..':'..i.id; set[key]=(set[key] or 0)+1
            if i.corpse or i.container then containers=containers+1 end
        end
        set['containers:'..cell(t)]=containers
    end
    return set
end
local function corpseTile(w,c)
    if w._tileLookup then return w._tileLookup[cell(c)] end
    for _,t in ipairs(w.tiles) do if cell(t)==cell(c) then return t end end
end
focusedCorpseEvidence=function(s,w,focus)
    for _,entry in ipairs(s.pending) do if entry.target.id==focus.id then
        local t=corpseTile(w,entry.target)
        local baseline=entry.baseline
        local before=entry.containerCount
        if t and before~=nil and t.z==w.player.z then
            local count=0
            for _,item in ipairs(t.items) do if item.corpse or item.container then count=count+1 end end
            -- Existing corpses, pointer reloads and decay must not end pursuit.
            -- Use the same last-position container evidence as the corpse queue,
            -- with an additional increase against the last living snapshot.
            if count>before then for _,item in ipairs(t.items) do
                if (item.corpse or item.container) and not baseline[identity(item)] and
                    (item.corpse or item.knownCorpse or (item.id~=2853 and item.id~=2854 and item.id~=1987 and item.id~=1988)) then return item end
            end end
        end
    end end
end
local function trackMonsters(p,s,w,now)
    if not ((p.loot and p.loot.enabled) or (p.skin and p.skin.enabled)) then return end
    local visible={}; local baseline
    for _,c in ipairs(w.creatures) do
        if Hunt.matches(p,c) then
            baseline=baseline or corpseSet(w)
            local t=corpseTile(w,c);local containers=t and 0 or nil
            if t then for _,item in ipairs(t.items) do if item.corpse or item.container then containers=containers+1 end end end
            -- Count only monster tiles, not every map tile. Zero proves that
            -- the last living observation included an empty container stack.
            visible[c.id]={target=c,baseline=baseline,containerCount=containers}
        end
    end
    for i=#s.pending,1,-1 do
        if visible[s.pending[i].target.id] then table.remove(s.pending,i) end
    end
    for id,last in pairs(s.observedMonsters or {}) do
        if not visible[id] then
            local exists=false
            for _,entry in ipairs(s.pending) do if entry.target.id==id then exists=true; break end end
            if not exists then
                if #s.pending>=128 then table.remove(s.pending,1) end
                s.pending[#s.pending+1]={target=last.target,baseline=last.baseline,containerCount=last.containerCount,untilTime=now+120000,waitUntil=now+2500}
            end
        end
    end
    s.observedMonsters=visible
end
local function corpseExists(w,c)
    local t=corpseTile(w,c)
    if t then for _,i in ipairs(t.items) do
        if (i.corpse or i.container) and i.instance==c.instance and i.id==c.id then return true end
    end end
    return false
end
local function covered(w,c,allowSelf)
    for _,v in ipairs(w.creatures) do
        if not v.removed and v.healthPercent>0 and cell(v)==cell(c) and
            not (allowSelf and v.kind=='self' and cell(v)==cell(w.player)) then return true end
    end
    return not allowSelf and cell(w.player)==cell(c)
end
-- Verified on this client: the user-opened already-skinned Minotaur is
-- container 4273, named "dead minotaur", despite its corpse flag being false.
local skinnedCorpseNames={[4273]='Minotaur',[4287]='Dragon'}
local skinCorpseSuccessors={[4272]={id=4273,name='minotaur'},[4286]={id=4287,name='dragon'}}
local function skinSuccessor(p,id)
    local learned=p.learnedCorpses and p.learnedCorpses[id]
    if learned and learned.successor and learned.successor>0 then return {id=learned.successor,name=string.lower(learned.name)} end
    return skinCorpseSuccessors[id]
end
local function skinEligible(p,id,name)
    local learned=p.learnedCorpses and p.learnedCorpses[id]
    if learned and (learned.skin=='skinned' or learned.skin=='not-skinnable') then return false end
    if skinnedCorpseNames[id] then return false end
    -- An explicitly configured terminal successor is stronger than a generic
    -- species-name match, even if its own entry still says unknown. Observed
    -- changes after a use key never create this type-level classification.
    for _,entry in pairs(p.learnedCorpses or {}) do
        if entry.skin=='skinnable' and entry.successor==id and type(entry.name)=='string' and
            type(name)=='string' and string.lower(entry.name)==string.lower(name) then return false end
    end
    -- A registered item type proves a corpse, not its skinnability.
    if name=='' then return false end
    if learned and learned.skin=='skinnable' then return true end
    if p.skin and p.skin.targets then
        local match=false
        for _,allowed in ipairs(p.skin.targets) do if name and string.lower(name)==string.lower(allowed) then match=true end end
        if not match then return false end
    end
    if not p.skin or not p.skin.corpseIds or #p.skin.corpseIds==0 then return true end
    for _,allowed in ipairs(p.skin.corpseIds) do if id==allowed then return true end end
    return false
end
local knownCorpseNames={[6023]='Larva',[6070]='Pirate Skeleton',[10431]='Terramite',[18174]='Necromancer',[18175]='Necromancer',[18190]='Pirate Buccaneer',[18195]='Pirate Corsair',[18202]='Pirate Marauder'}
-- The supplied Wyvern observations replace 6301 with container type 6302.
-- Keep this explicit: adjacent item IDs are not generally corpse stages.
-- The 2026-09-27 log shows fresh Necromancers as 18174, then 18175
-- without a skin input. Neither type alone proves successful skinning.
local lootCorpseSuccessors={[6301]={id=6302,name='wyvern'},[18174]={id=18175,name='necromancer'}}
local function recoverLootStage(s,w,t,records,now)
    local missing={}
    for _,c in ipairs(records) do
        local nextType=lootCorpseSuccessors[c.id]
        if nextType and type(c.targetName)=='string' and string.lower(c.targetName)==nextType.name then
            if corpseExists(w,c) then
                if c.nextStageAbsent==nil then
                    -- Record whether the explicit successor was absent while
                    -- the original body was still present. This also lets a
                    -- completed corpse retain its state after decay/skinning,
                    -- without inheriting an older successor from a stack.
                    c.nextStageAbsent=true
                    for _,item in ipairs(t.items) do if item.id==nextType.id then c.nextStageAbsent=false; break end end
                end
            else missing[#missing+1]=c end
        end
    end
    -- Never merge a stack, inherit completed work, or change the key of an
    -- active container transaction. Its ordinary timeout/backoff still applies.
    if #missing~=1 then return end
    local c=missing[1]; local nextType=lootCorpseSuccessors[c.id]
    if c.lootPending or c.lifecycle and c.lifecycle.skin=='awaiting' or not c.nextStageAbsent or (not c.rememberUntil and now>=c.expires) or
        (s.stackMove and s.stackMove.corpse==c) then return end
    local candidate; local count=0
    for _,item in ipairs(t.items) do
        if item.id==nextType.id and item.container then
            count=count+1; candidate=item
        end
    end
    if count~=1 or s.handled[identity(candidate)] or s.corpseRecords[identity(candidate)] then return end
    local oldId=c.id; local oldKey=identity(c)
    s.handled[oldKey]=nil; s.corpseRecords[oldKey]=nil
    c.id=candidate.id; c.instance=candidate.instance
    c.missingSince=nil; c.missingReads=nil; c.absentSince=nil; c.absentReads=nil; c.nextStageAbsent=nil
    s.handled[identity(c)]=true; s.corpseRecords[identity(c)]=c
    if c.rememberUntil then c.rememberUntil=now+3600000 end
    s.diagnostics[#s.diagnostics+1]='Corpse stage changed: '..c.targetName..' '..oldId..' -> '..c.id..' at '..cell(c)..'; '..(c.rememberUntil and 'processed state retained' or 'unfinished task retained')
end
local function itemCount(t,id)
    local count=0
    if t then for _,i in ipairs(t.items) do if i.id==id then count=count+1 end end end
    return count
end
-- Native addresses identify this snapshot, not an item across tile reloads.
-- Rebind only on observed tile recreation or a revisit. Match surviving exact
-- identities first, then equal types from the bottom so a new top corpse stays new.
local historyOverflow=__historyOverflow
local function reconcileCorpses(s,w,now)
    s.corpseMemory=s.corpseMemory or {}; s.corpseTick=(s.corpseTick or 0)+1
    local tick=s.corpseTick; local changed=false
    for _,t in ipairs(w.tiles) do
        local old=s.corpseMemory[cell(t)]
        if not old then if #t.items>0 then changed=true; break end
        elseif old.tick<tick-1 or #old.items~=#t.items then changed=true; break
        else for n,i in ipairs(t.items) do
            if i.id~=old.items[n].id or i.instance~=old.items[n].instance then changed=true; break end
        end end
        if changed then break end
    end
    if not changed and now<(s.corpseMaintainAt or 0) and not s.stackMove and not s.corpseAbsencePending then
        for _,t in ipairs(w.tiles) do local old=s.corpseMemory[cell(t)]; if old then old.tick=tick; old.seen=now end end
        return
    end
    s.corpseMaintainAt=now+1000
    s.corpseAbsencePending=false
    local records={}
    for _,c in ipairs(s.completedCorpses or {}) do records[#records+1]=c end
    for _,c in ipairs(s.queue) do records[#records+1]=c end
    local byTile={}; s.corpseRecords={}
    for _,c in ipairs(records) do
        local k=cell(c); byTile[k]=byTile[k] or {}; byTile[k][#byTile[k]+1]=c
        s.corpseRecords[identity(c)]=c
    end
    for _,t in ipairs(w.tiles) do
        local k=cell(t); local old=s.corpseMemory[k]; local ground=nil
        for _,i in ipairs(t.items) do if not i.corpse and not i.container then ground=identity(i); break end end
        local sameTypes=old and #old.items==#t.items
        local pointerRefresh=false
        if sameTypes then for n,i in ipairs(t.items) do
            if i.id~=old.items[n].id then sameTypes=false;break end
            if i.instance~=old.items[n].instance then pointerRefresh=true end
        end end
        local recentlyProcessed=false
        for _,c in ipairs(byTile[k] or {}) do
            if (c.looted or c.basicLootSent or c.skinned or c.rememberUntil) and c.processedAt and now-c.processedAt<=CORPSE_POINTER_SETTLE_MS then recentlyProcessed=true;break end
        end
        local deathEvidence=false
        if pointerRefresh and recentlyProcessed then for _,pending in ipairs(s.pending or {}) do
            if pending.target.z==t.z and math.max(math.abs(pending.target.x-t.x),math.abs(pending.target.y-t.y))<=1 then deathEvidence=true;break end
        end end
        -- Opening/closing or skinning can briefly recreate an item's native address
        -- while leaving the exact tile/type layout unchanged. Preserve very recent
        -- processed state unless a newly disappeared monster supplies death
        -- evidence for this tile. Count/type changes remain new work.
        local reload=old and (old.tick<tick-1 or (old.ground and ground and old.ground~=ground) or
            (sameTypes and pointerRefresh and recentlyProcessed and not deathEvidence))
        if old and reload then
            local used={}; local unmatched={}; local remap={}
            for _,i in ipairs(old.items) do
                local exact=false
                for n,j in ipairs(t.items) do if identity(i)==identity(j) then used[n]=true; exact=true; break end end
                if not exact then unmatched[#unmatched+1]=i end
            end
            for n=#unmatched,1,-1 do
                local i=unmatched[n]
                for m=#t.items,1,-1 do local j=t.items[m]
                    if not used[m] and i.id==j.id then remap[identity(i)]=j; used[m]=true; break end
                end
            end
            for _,c in ipairs(byTile[k] or {}) do
                local key=identity(c); local replacement=remap[key]
                if replacement and not (s.stackMove and s.stackMove.corpse==c) then
                    s.corpseRecords[key]=nil
                    s.handled[key]=nil; c.instance=replacement.instance; s.handled[identity(c)]=true
                    s.corpseRecords[identity(c)]=c
                    c.missingSince=nil; c.missingReads=nil
                end
            end
            for _,i in ipairs(old.items) do if remap[identity(i)] then s.handled[identity(i)]=nil end end
            for _,c in ipairs(byTile[k] or {}) do s.handled[identity(c)]=true end
        end
        -- A continuously observed native instance changing to another learned
        -- type of the same species retains work, but is never skin evidence.
        if old and old.tick==tick-1 then for _,c in ipairs(byTile[k] or {}) do
            if not corpseExists(w,c) and not c.lootPending and not (c.lifecycle and c.lifecycle.skin=='awaiting') and not (s.stackMove and s.stackMove.corpse==c) then
                local replacement;local matches=0
                for _,item in ipairs(t.items) do
                    if item.instance==c.instance and item.id~=c.id and item.container and item.corpseName and
                        string.lower(item.corpseName)==string.lower(c.targetName or '') then replacement=item;matches=matches+1 end
                end
                for _,entry in pairs(s.observedMonsters or {}) do if cell(entry.target)==cell(c) then matches=0 end end
                for _,entry in ipairs(s.pending or {}) do if cell(entry.target)==cell(c) then matches=0 end end
                if matches==1 and not s.corpseRecords[identity(replacement)] then
                    local prior=identity(c);s.handled[prior]=nil;s.corpseRecords[prior]=nil
                    c.id=replacement.id;s.handled[identity(c)]=true;s.corpseRecords[identity(c)]=c
                    s.diagnostics[#s.diagnostics+1]='Learned corpse stage retained: '..c.targetName..' item '..c.id..'; work state unchanged'
                end
            end
        end end
        if byTile[k] then recoverLootStage(s,w,t,byTile[k],now) end
        -- Repeated loaded absence retires completion history. Going out of view
        -- does not: the next visit must still know which corpses were processed.
        for _,c in ipairs(byTile[k] or {}) do
            if corpseExists(w,c) then
                c.absentSince=nil; c.absentReads=nil
                if c.rememberUntil then c.rememberUntil=now+3600000 end
            else
                s.corpseAbsencePending=true
                c.absentSince=c.absentSince or now; c.absentReads=(c.absentReads or 0)+1
                if c.rememberUntil and now-c.absentSince>=1000 and c.absentReads>=3 and not (s.stackMove and s.stackMove.corpse==c) then
                    c.rememberUntil=0; s.handled[identity(c)]=nil
                end
            end
        end
        -- Keep the last nonempty observation during a transient empty read.
        if not old or #t.items>0 or now-old.seen>=1000 then
            local same=old and #old.items==#t.items
            if same then for n,i in ipairs(t.items) do if i.id~=old.items[n].id or i.instance~=old.items[n].instance then same=false; break end end end
            if same then old.tick=tick; old.seen=now
            elseif #t.items>0 or old or byTile[k] then
                local copy={}
                for _,i in ipairs(t.items) do copy[#copy+1]={id=i.id,instance=i.instance} end
                s.corpseMemory[k]={items=copy,ground=ground,tick=tick,seen=now}
            end
        end
    end
    for i=#(s.completedCorpses or {}),1,-1 do
        local c=s.completedCorpses[i]
        if now>=(c.rememberUntil or c.expires) then s.handled[identity(c)]=nil; table.remove(s.completedCorpses,i) end
    end
    s.corpsePruneAt=s.corpsePruneAt or now+10000
    if now>=s.corpsePruneAt then
        if planningWork then __profilePhase('Hunt.next / corpse history pruning') end
        s.corpsePruneAt=now+10000
        local count=0;local expired={}
        for k,v in pairs(s.corpseMemory) do
            count=count+1
            if count>4096 then break end
            if now-v.seen>=3600000 then expired[#expired+1]=k end
        end
        if count>4096 then
            -- Preserve the existing oldest-record eviction order, including
            -- timestamp ties, whenever there actually is excess history.
            local keys,total
            if historyOverflow then keys,total=historyOverflow(s.corpseMemory,now) end
            if keys then
                expired=keys;count=total
            else
                local ordered={};count=0;expired={}
                for k,v in pairs(s.corpseMemory) do count=count+1;ordered[count]={key=k,seen=v.seen} end
                table.sort(ordered,function(a,b) return a.seen<b.seen end)
                for index,v in ipairs(ordered) do
                    if now-v.seen>=3600000 or index<=count-4096 then expired[#expired+1]=v.key end
                end
            end
        end
        for _,key in ipairs(expired) do
            for _,i in ipairs(s.corpseMemory[key].items) do s.handled[identity(i)]=nil end
            s.corpseMemory[key]=nil
        end
        if planningWork then planningWork.historyEntries=count end
        s.handled={}
        for _,c in ipairs(s.queue) do s.handled[identity(c)]=true end
        for _,c in ipairs(s.completedCorpses or {}) do s.handled[identity(c)]=true end
    end
end
local function promoteLootPriority(s,c,priority)
    if not priority or c.lootPriority then return end
    c.lootPriority=true
    for index,v in ipairs(s.queue) do if v==c then table.remove(s.queue,index);table.insert(s.queue,1,c);return end end
end
-- Keep the special-variant identity separate from lootPriority.  The latter
-- is deliberately disabled when the user has selected gold-only pass loot,
-- while the former is still needed for the overlay and for the next visit
-- when item loot is enabled again.
local function specialTarget(target)
    return target and (target.novelMonster or target.lootPriority) or false
end
local function enqueueCorpse(s,t,item,name,now,discovery,priority,special)
    local key=identity(item)
    -- An address reused on another tile must not inherit old completion.
    local old=s.corpseRecords and s.corpseRecords[key]
    if s.handled[key] and old and old.rememberUntil and cell(old)~=cell(t) then old.rememberUntil=0; s.handled[key]=nil end
    if s.handled[key] then return false end
    -- Reserve all existing tasks as well (including restored/manual queues).
    if old and not old.rememberUntil then s.handled[key]=true; return false end
    -- Do not evict older unfinished work or mark a rejected task handled.
    if #s.queue>=256 then return false end
    s.handled[key]=true
    local task={x=t.x,y=t.y,z=t.z,id=item.id,instance=item.instance,targetName=name,expires=now+600000,createdAt=now,discovery=discovery,lootPriority=priority or nil,novelMonster=special or nil}
    if item.lootState=='looted' then task.looted=true;task.clientLootState='looted';CorpseLifecycle.loot(task,'client-looted',now) end
    if priority then table.insert(s.queue,1,task) else s.queue[#s.queue+1]=task end
    s.corpseRecords=s.corpseRecords or {}; s.corpseRecords[key]=task
    s.diagnostics[#s.diagnostics+1]=(discovery=='known ID' and 'Known ground corpse: ' or 'Corpse candidate: ')..(name~='' and name or 'unassigned')..' item '..item.id..' at '..cell(t)..' (lying='..tostring(item.corpse)..', container='..tostring(item.container or false)..')'
    return true
end
-- Opening a corpse may recreate only its native ground address. During an
-- already-owned transaction, a unique accessible item of the same type on the
-- exact tile is the safe successor. It is never used to open a new task.
local function activeLootReplacement(w,c)
    local t=corpseTile(w,c)
    if not t then return nil end
    local bodies=0;local tops=0;local top=nil;local matches={}
    for _,item in ipairs(t.items) do
        if item.corpse or item.container then
            bodies=bodies+1
            if item.id==c.id then matches[#matches+1]=item end
        end
        if item.dragTop then tops=tops+1;top=item end
    end
    if tops>1 then return nil end
    if top then return top.id==c.id and top or nil end
    if bodies==1 and #matches==1 then return matches[1] end
    return nil
end
local function rebindActiveLoot(s,c,item)
    if not item or item.instance==c.instance then return end
    local old=identity(c)
    s.handled[old]=nil
    if s.corpseRecords then s.corpseRecords[old]=nil end
    c.instance=item.instance;c.missingSince=nil;c.missingReads=nil;c.absentSince=nil;c.absentReads=nil
    s.handled[identity(c)]=true
    s.corpseRecords=s.corpseRecords or {};s.corpseRecords[identity(c)]=c
end
local function scanKnownCorpses(p,s,w,now)
    if not ((p.loot and p.loot.enabled) or (p.skin and p.skin.enabled)) then return end
    if now<(s.groundScanAt or 0) and s.groundScanFloor==w.player.z then return end
    s.groundScanAt=now+250; s.groundScanFloor=w.player.z
    for _,c in ipairs(s.queue) do if not c.looted and not c.basicLootSent and not c.lootPending and c~=s.lootOwner then
        local tile=corpseTile(w,c)
        if tile then for _,item in ipairs(tile.items) do if item.id==c.id and item.instance==c.instance and item.lootState=='looted' then
            c.looted=true;c.clientLootState='looted';CorpseLifecycle.loot(c,'client-looted',now)
        end end end
    end end
    -- Only inspect this snapshot. No extra client reads, movement, or sleeps.
    for _,t in ipairs(w.tiles) do if t.z==w.player.z then
        for _,item in ipairs(t.items) do
            local name=item.corpseName or skinnedCorpseNames[item.id] or knownCorpseNames[item.id] or ''
            local ownedRefresh=s.lootOwner and s.lootOwner.lootPending and s.lootOwner.id==item.id and cell(s.lootOwner)==cell(t)
            if (item.lootState=='unlooted' or item.knownCorpse or skinnedCorpseNames[item.id] or knownCorpseNames[item.id]) and (item.corpse or item.container) and type(item.instance)=='string' and item.instance~='' and
                ((p.loot and p.loot.enabled and item.lootState~='looted') or p.skin and p.skin.enabled and skinEligible(p,item.id,name)) and not ownedRefresh then
                enqueueCorpse(s,t,item,name,now,'known ID')
            end
        end
    end end
end
-- Shared ground IDs name the base monster, not the creature that died. Bind a
-- witnessed death before combat/owned-loot branches can return early. Keeping
-- the exact name is also necessary when a generated modifier is not yet known
-- to the profile: the opened corpse title can classify it later.
-- Only a unique new body on the final tile (or one neighbour) is evidence;
-- old bodies, address reloads and competing deaths must not inherit the name.
local function attributeWitnessedCorpses(s,w,now)
    local needed=false
    for _,pending in ipairs(s.pending) do
        if not pending.attributed then needed=true;break end
    end
    if not needed then return end
    local creatures={};for _,c in ipairs(w.creatures) do creatures[c.id]=c end
    local proposals={};local claims={}
    for _,pending in ipairs(s.pending) do if not pending.attributed and now<pending.untilTime then
        local seen=creatures[pending.target.id]
        local last=seen or pending.target
        if not seen or seen.removed or seen.healthPercent<=0 then
            local candidates={}
            local function inspect(position)
                local t=corpseTile(w,position)
                if not t then return end
                local before=pending.baseline['containers:'..cell(t)]
                if before==nil and cell(t)==cell(pending.target) then before=pending.containerCount end
                if before==nil then return end
                local count=0;for _,item in ipairs(t.items) do if item.corpse or item.container then count=count+1 end end
                if count<=before then return end
                for _,item in ipairs(t.items) do
                    local k=identity(item)
                    if not pending.baseline[k] and (item.corpse or item.container) and
                        (item.corpse or item.knownCorpse or (item.id~=2853 and item.id~=2854 and item.id~=1987 and item.id~=1988)) then
                        candidates[#candidates+1]={tile=t,item=item,key=k}
                    end
                end
            end
            inspect(last)
            if #candidates==0 then
                for dx=-1,1 do for dy=-1,1 do if dx~=0 or dy~=0 then inspect({x=last.x+dx,y=last.y+dy,z=last.z}) end end end
            end
            for _,candidate in ipairs(candidates) do claims[candidate.key]=(claims[candidate.key] or 0)+1 end
            if #candidates==1 then
                local candidate=candidates[1]
                proposals[#proposals+1]={pending=pending,candidate=candidate}
            end
        end
    end end
    for _,proposal in ipairs(proposals) do
        local pending=proposal.pending;local candidate=proposal.candidate
        if claims[candidate.key]==1 then
            local isSpecial=specialTarget(pending.target)
            local task=s.corpseRecords and s.corpseRecords[candidate.key]
            if not task and not s.handled[candidate.key] then
                enqueueCorpse(s,candidate.tile,candidate.item,pending.target.name,now,isSpecial and 'observed special death' or 'observed death',pending.target.lootPriority,isSpecial)
                task=s.corpseRecords and s.corpseRecords[candidate.key]
            end
            if task and not task.looted and not task.lootPending and not task.rememberUntil and cell(task)==cell(candidate.tile) and
                (not task.sourceMonsterId or task.sourceMonsterId==pending.target.id) and
                (task.discovery=='known ID' or task.discovery=='observed death' or task.discovery=='observed special death' or task.targetName=='') then
                task.targetName=pending.target.name;task.discovery=isSpecial and 'observed special death' or 'observed death'
                task.sourceMonsterId=pending.target.id
                task.novelMonster=task.novelMonster or isSpecial
                if pending.target.lootPriority then promoteLootPriority(s,task,true) end
                pending.attributed=true
                if isSpecial then s.diagnostics[#s.diagnostics+1]='Special corpse identified: '..task.targetName..' item '..task.id..' at '..cell(task)..'; extra loot enabled' end
            end
        end
    end
end
local function recordDebug(s,c,status,now)
    s.debugHistory=s.debugHistory or {}
    if #s.debugHistory>=128 then table.remove(s.debugHistory,1) end
    s.debugHistory[#s.debugHistory+1]={x=c.x,y=c.y,z=c.z,id=c.id,instance=c.instance,targetName=c.targetName,status=status,at=now}
end
local function lootAlertKey(c)
    return 'corpse:'..identity(c)
end
local function retainLootAlert(s,c,now,status)
    if not c then return end
    local special=c.novelMonster or c.lootPriority
    local hasItems=type(c.lootAlertItems)=='string' and c.lootAlertItems~=''
    -- Ordinary corpses become interesting only after the existing selective
    -- container read finds an item selected for that monster. Special corpses
    -- retain their identity marker even before their contents are available.
    if not special and not hasItems then return end
    s.lootAlerts=s.lootAlerts or {}
    local key=lootAlertKey(c)
    if c.lootVerified and not hasItems then s.lootAlerts[key]=nil;return end
    local old=s.lootAlerts[key]
    if not old then
        old={x=c.x,y=c.y,z=c.z,id=c.id,instance=identity(c),name=c.targetName or (special and 'Sonderleiche' or 'Loot'),createdAt=c.createdAt or now,expires=now+600000}
        s.lootAlerts[key]=old
    else
        old.x=c.x;old.y=c.y;old.z=c.z;old.id=c.id;old.instance=identity(c);old.expires=math.max(old.expires or 0,now+600000)
    end
    old.kind=special and 'special' or old.kind or 'loot'
    old.verified=c.lootVerified or false
    if hasItems then old.lootAlertItems=c.lootAlertItems end
    old.status=status or old.status or (special and 'Sonderleiche: Loot ausstehend' or 'Ausgewaehlter Loot gefunden')
end
-- The overlay consumes this compact, already-read state. It reuses both the
-- special-monster decisions and selected items found by the normal container
-- transaction instead of scanning the client a second time. Portal markers
-- survive a disappearing field for the configured safety interval.
function Hunt.debugMarkers(p,s,w,now)
    local markers={};local portalCells={};local present={}
    s.diagnostics=s.diagnostics or {}
    s.markerSeen=s.markerSeen or {}
    s.markerAt=s.markerAt or {}
    local function add(kind,icon,target,name,status,priority,instance,createdAt)
        if not target or not position(target) or target.looted then return end
        local markerInstance=instance or tostring(target.id or '')
        present[kind..':'..markerInstance]=true
        markers[#markers+1]={x=target.x,y=target.y,z=target.z,id=target.id or 0,instance=markerInstance,name=name or '',kind=kind,icon=icon,status=status or '',priority=priority or 0,createdAt=createdAt or target.createdAt or now}
    end
    -- Portal recognition is only a read of the already published tile list;
    -- show it even when automatic retreat is disabled so the overlay can
    -- still confirm what the client exposed.
    for _,t in ipairs(w.tiles or {}) do if t.z==w.player.z then
        for _,item in ipairs(t.items or {}) do if portalHazardIds[item.id] then
            local key=cell(t);portalCells[key]=true
            if not s.markerSeen['portal:'..key] then s.markerSeen['portal:'..key]=true;s.diagnostics[#s.diagnostics+1]='Overlay-Marker: Gefahrenportal erkannt bei '..key end
            add('portal','!',t,'Nightmare Portal','Gefahrenfeld erkannt',1000,tostring(item.instance or '')..':'..tostring(item.id))
        end end
    end end
    if s.portalMarker and type(s.portalCooldownUntil)=='number' and now<s.portalCooldownUntil then
        local key=cell(s.portalMarker)
        if not portalCells[key] then
            local remaining=math.ceil((s.portalCooldownUntil-now)/1000)
            add('portal','!',s.portalMarker,s.portalMarker.name or 'Nightmare Portal','Sicherheitswartezeit: '..remaining..' s',950,s.portalMarker.instance,s.portalMarker.createdAt or now)
        end
    elseif s.portalMarker and type(s.portalCooldownUntil)=='number' and now>=s.portalCooldownUntil then
        s.portalMarker=nil
    end
    for _,c in ipairs(w.creatures or {}) do
        if c.kind=='monster' and not c.removed and (c.healthPercent or 0)>0 and (c.novelMonster or c.lootPriority) then
            local key='special:'..tostring(c.id)
            if not s.markerSeen[key] then s.markerSeen[key]=true;s.diagnostics[#s.diagnostics+1]='Overlay-Marker: Sondermonster erkannt: '..(c.name or 'unbekannt') end
            add('special','★',c,c.name,'Sondermonster erkannt',800,tostring(c.id))
        end
    end
    -- A fast kill can remove the creature between two client snapshots. Keep
    -- the witnessed special target visible while its bounded corpse search is
    -- still active, even before the ground container has been associated.
    for _,pending in ipairs(s.pending or {}) do
        if pending.target and (pending.target.novelMonster or pending.target.lootPriority) and not pending.attributed and now<(pending.untilTime or now) then
            local key='pending:'..tostring(pending.target.id or '')
            if not s.markerSeen[key] then s.markerSeen[key]=true;s.diagnostics[#s.diagnostics+1]='Overlay-Marker: Sonderleiche wird gesucht: '..(pending.target.name or 'unbekannt') end
            add('special','★',pending.target,pending.target.name or 'Sondermonster','Sondermonster: Leiche wird gesucht',850,tostring(pending.target.id or ''))
        end
    end
    for _,c in ipairs(s.queue or {}) do
        local special=c.novelMonster or c.lootPriority
        local selectedItems=type(c.lootAlertItems)=='string' and c.lootAlertItems~=''
        if (special or selectedItems) and not c.rememberUntil and now<c.expires then
            local kind=special and 'special' or 'loot'
            local key=kind..':'..identity(c)
            retainLootAlert(s,c,now,c.lootVerified and 'Item-Loot bestaetigt' or c.looted and 'Item-Loot nicht bestaetigt; manuell pruefen' or nil)
            if selectedItems and not s.markerSeen[key] then
                s.markerSeen[key]=true
                s.diagnostics[#s.diagnostics+1]='Overlay-Marker: ausgewaehlter Loot erkannt: '..c.lootAlertItems..' bei '..(c.targetName~='' and c.targetName or 'unbekannt')
            elseif special and not c.looted and not s.markerSeen[key] then
                s.markerSeen[key]=true;s.diagnostics[#s.diagnostics+1]='Overlay-Marker: Sonderleiche erkannt: '..(c.targetName~='' and c.targetName or 'unbekannt')
            end
            local detail=selectedItems and ('Loot: '..c.lootAlertItems) or 'Sonderleiche: Loot ausstehend'
            add(kind,kind=='special' and '*' or '$',c,c.targetName~='' and c.targetName or (special and 'Sonderleiche' or 'Loot'),detail,900,identity(c))
        end
    end
    -- Keep discovered selected loot visible after the task leaves the queue so
    -- a fast verified transfer cannot make the notification disappear between
    -- two UI refreshes. Entries remain time ordered and manually dismissible.
    local expired={}
    for key,alert in pairs(s.lootAlerts or {}) do
        if now>=(alert.expires or now) then expired[#expired+1]=key
        else
            local kind=alert.kind or 'special'
            if not present[kind..':'..(alert.instance or '')] and not present['corpse:'..(alert.instance or '')] then
                local detail
                if type(alert.lootAlertItems)=='string' and alert.lootAlertItems~='' then
                    detail=(alert.verified and 'Eingesammelt: ' or 'Loot: ')..alert.lootAlertItems
                else detail=alert.status or 'Sonderleiche: Loot ausstehend' end
                add(kind,kind=='special' and '*' or '$',alert,alert.name or (kind=='special' and 'Sonderleiche' or 'Loot'),detail,900,alert.instance or key,alert.createdAt or now)
            end
        end
    end
    for _,key in ipairs(expired) do s.lootAlerts[key]=nil end
    table.sort(markers,function(a,b)
        if a.kind~=b.kind and (a.kind=='portal' or b.kind=='portal') then return a.kind=='portal' end
        if a.createdAt~=b.createdAt then return a.createdAt<b.createdAt end
        if a.priority~=b.priority then return a.priority>b.priority end
        local da=distance(w.player,a);local db=distance(w.player,b)
        return da<db
    end)
    s.markers=markers
    return markers
end
local function lootActionNeeded(p,w,c)
    return p.loot and p.loot.enabled and not c.looted and
        (not c.basicLootSent or w.selectedLootReady~=false or c.lootPending)
end
function Hunt.corpseWorkReady(p,w,c,approach)
    local passOnly=approach and p.rightClickLootWhileMoving and w.passLootEnabled and c.movingLootOnPass
    return (not passOnly and lootActionNeeded(p,w,c)) or
        (p.skin and p.skin.enabled and not c.skinned and (not approach or not c.skinRetryOnPass) and skinEligible(p,c.id,c.targetName))
end
local function corpseDone(p,c)
    return (not p.loot or not p.loot.enabled or c.looted) and
        (not p.skin or not p.skin.enabled or CorpseLifecycle.skinDone(c) or not skinEligible(p,c.id,c.targetName))
end
local function rememberCompleted(s,c,now)
    s.completedCorpses=s.completedCorpses or {}
    for i=#s.completedCorpses,1,-1 do
        local old=s.completedCorpses[i]
        if old==c or now>=(old.rememberUntil or old.expires) then table.remove(s.completedCorpses,i) end
    end
    if #s.completedCorpses>=4096 then local old=table.remove(s.completedCorpses,1); s.handled[identity(old)]=nil end
    c.rememberUntil=now+3600000
    c.completedAt=now; c.processedAt=c.processedAt or now
    s.completedCorpses[#s.completedCorpses+1]=c
end
local function rememberSkinChanges(p,s,w,now)
    for _,check in ipairs(s.checks) do
        local c=check.corpse
        local nextType=c and skinSuccessor(p,c.id)
        if c and check.before and not check.rebound and not check.lostView and now<check.untilTime and
            c.skinned and not c.lootPending then
            local t=corpseTile(w,c)
            if not t then check.lostView=true
            elseif not corpseExists(w,c) and distance(w.player,c)<=1 and not s.stackMove and
                (not check.ground or t.items[1] and identity(t.items[1])==check.ground) then
                local present={};local candidate=nil;local added=0
                for _,i in ipairs(t.items) do if i.corpse or i.container then
                    local k=identity(i);present[k]=true
                    if not check.before[k] then added=added+1;candidate=i end
                end end
                local unique=added==1 and candidate.container and candidate.id~=2853 and candidate.id~=2854 and candidate.id~=1987 and candidate.id~=1988
                local candidateName=candidate and (candidate.corpseName or skinnedCorpseNames[candidate.id] or knownCorpseNames[candidate.id])
                if candidateName and string.lower(candidateName)~=string.lower(c.targetName or '') then unique=false end
                for k in pairs(check.before) do if k~=identity(c) and not present[k] then unique=false end end
                -- A simultaneous death on this tile makes a replacement ambiguous.
                for _,entry in pairs(s.observedMonsters or {}) do if cell(entry.target)==cell(c) then unique=false end end
                for _,entry in ipairs(s.pending or {}) do if cell(entry.target)==cell(c) then unique=false end end
                if unique and not s.handled[identity(candidate)] and not (s.corpseRecords and s.corpseRecords[identity(candidate)]) then
                    local old=identity(c);s.handled[old]=nil
                    if s.corpseRecords then s.corpseRecords[old]=nil end
                    c.id=candidate.id;c.instance=candidate.instance;c.missingSince=nil;c.missingReads=nil;c.absentSince=nil;c.absentReads=nil
                    local verified=nextType and candidate.id==nextType.id and type(c.targetName)=='string' and string.lower(c.targetName)==nextType.name
                    CorpseLifecycle.skinSettled(c,verified and 'verified' or 'unverified',now,verified and 'known skinned successor; yield unverified' or 'unique replacement; skin outcome unknown')
                    if corpseDone(p,c) then rememberCompleted(s,c,now) end
                    s.handled[identity(c)]=true
                    s.corpseRecords=s.corpseRecords or {};s.corpseRecords[identity(c)]=c
                    check.rebound=true
                    recordDebug(s,c,CorpseLifecycle.status(c),now)
                    s.diagnostics[#s.diagnostics+1]=(verified and 'Skinned corpse identified: ' or 'Corpse replacement retained (skin unverified): ')..(c.targetName or 'unassigned')..' item '..c.id..' at '..cell(c)..'; previous loot status retained'
                end
            end
        end
    end
end
-- Settle observations before combat/route early returns. A pending skin input
-- never monopolizes the planner and never retires the corpse prematurely.
local function settleSkinChecks(p,s,w,now)
    for index=#s.checks,1,-1 do
        local check=s.checks[index];local c=check.corpse
        local loaded=corpseTile(w,check)~=nil
        local unchanged=corpseExists(w,check)
        if not loaded then check.lostView=true end
        if check.rebound or (loaded and not unchanged) or now>=check.untilTime then
            table.remove(s.checks,index)
            if c then
                if not check.rebound then
                    local reason=not loaded and 'out of view' or unchanged and 'corpse unchanged' or 'unclassified corpse change'
                    local ledger=CorpseLifecycle.get(c)
                    local retry=unchanged and not check.lostView and ledger.skinAttempts<2
                    CorpseLifecycle.skinSettled(c,retry and 'retry' or 'unverified',now,reason)
                    s.diagnostics[#s.diagnostics+1]='Skin '..(retry and 'retry in 5 seconds' or 'unverified; automatic attempts finished')..': '..(c.targetName or '')..' at '..cell(c)..' - '..reason
                end
                recordDebug(s,c,CorpseLifecycle.status(c),now)
                for _,task in ipairs(s.queue) do
                    if task~=c and cell(task)==cell(c) and task.retryAt==check.untilTime then task.retryAt=now;task.routeDeferUntil=nil end
                end
                if s.corpseHold and s.corpseHold.corpse==c then s.corpseHold=nil end
                if corpseDone(p,c) then
                    rememberCompleted(s,c,now)
                    for n=#s.queue,1,-1 do if s.queue[n]==c then table.remove(s.queue,n) end end
                end
            end
        end
    end
end
-- DragTop identifies the first usable common item. A bag above a corpse
-- must never be mistaken for that corpse, even when there is only one task.
local function accessibleCorpse(t,c)
    local bodies=0; local top=nil; local tops=0
    for _,item in ipairs(t.items) do
        if item.corpse or item.container then bodies=bodies+1 end
        if item.dragTop then top=item; tops=tops+1 end
    end
    if tops>1 then return false end
    if top then return identity(top)==identity(c) end
    return bodies==1
end
-- Snapshot-only tie breaker; clearance, sight and pack pressure keep priority.
function Hunt.lootPreference(p,s,w,now)
    local corpses={}
    if p.loot and p.loot.enabled then for _,c in ipairs(s.queue) do
        if lootActionNeeded(p,w,c) and now<c.expires and now>=(c.retryAt or 0) and
            distance(w.player,c)<=math.min(p.lootDistance or 3,6) and corpseExists(w,c) and not covered(w,c) then
            corpses[#corpses+1]=c
            if #corpses==16 then break end
        end
    end end
    local goal=p.route and p.route[s.index]
    return function(pos)
        local value=0
        for _,c in ipairs(corpses) do
            local d=distance(pos,c)
            if d>0 and d<=3 and Hunt.clearShot(w,pos,c) then value=value+1/(d*d) end
        end
        if goal and not goal.transition and not goal.step and goal.z==pos.z and Hunt.clearShot(w,pos,goal) then
            value=value+0.01/(1+distance(pos,goal))
        end
        return value
    end
end
local function stackDropState(w,pos)
    local t=corpseTile(w,pos)
    if not t or not t.walkable then return 'blocked' end
    for _,i in ipairs(t.items) do if i.corpse or i.container then return 'container' end end
    for _,v in ipairs(w.creatures) do if v.kind~='self' and not v.removed and v.healthPercent>0 and cell(v)==cell(pos) then return 'occupied' end end
    return 'free'
end
local function stackSignature(w,c,watchDrop)
    local t=corpseTile(w,c)
    if not t then return nil end
    local parts={}
    -- Blood, terrain pointers and the player's route do not make an unknown
    -- covering item usable. Only watch stack contents and top classification.
    for _,i in ipairs(t.items) do if i.corpse or i.container or i.dragTop then
        parts[#parts+1]=identity(i)..(i.dragTop and ':top' or '')..((i.corpse or i.knownCorpse or skinnedCorpseNames[i.id]) and ':known' or '')
    end end
    if watchDrop then
        parts[#parts+1]=covered(w,c) and 'covered' or 'clear'
        parts[#parts+1]='drop:'..cell(w.player)..':'..stackDropState(w,w.player)
        for _,d in ipairs({{0,-1},{1,0},{0,1},{-1,0}}) do
            local at={x=w.player.x+d[1],y=w.player.y+d[2],z=w.player.z}
            if distance(at,c)==1 then parts[#parts+1]=cell(at)..':'..stackDropState(w,at) end
        end
    end
    return table.concat(parts,'|')
end
local function wakeChangedStacks(s,w,now)
    if now<(s.stackWatchAt or 0) then return end
    s.stackWatchAt=now+250
    local signatures={}
    for _,c in ipairs(s.queue) do if c.stackWatch then
        local watch=c.stackWatch
        -- Drop-space retries need an adjacent, settled approach. Moving away
        -- must not wake the stack and immediately pull the route back to it.
        if not watch.drop or distance(w.player,c)<=1 and not w.player.walking then
            local k=cell(c)..(watch.drop and ':drop' or ':source')
            if signatures[k]==nil then signatures[k]=stackSignature(w,c,watch.drop) or false end
            local signature=signatures[k]
            if signature and watch.signature and signature~=watch.signature then
                c.retryAt=now;c.routeDeferUntil=nil;c.stackTries=0;c.stackReported=nil;c.stackBlockReason=nil
                c.debugReason='stack blocking condition changed; checking again';c.stackWatch=nil
            elseif signature then watch.signature=signature end
        end
    end end
end
local function deferStack(s,c,now,reason,watchDrop)
    local snapshot=s.stackSnapshot and s.stackSnapshot[cell(c)]
    for _,task in ipairs(s.queue) do if cell(task)==cell(c) then
        task.retryAt=now+30000; task.routeDeferUntil=now+30000; task.stackTries=0; task.movedByBot=nil
        task.lastDragFrom=nil; task.dragSidestepTried=nil
        task.debugReason=reason
        task.stackBlockReason=reason
        task.stackWatch={signature=snapshot and (watchDrop and snapshot.drop or snapshot.source),drop=watchDrop}
    end end
    s.localPickup=nil
    recordDebug(s,c,'Stack deferred: '..reason,now)
    s.diagnostics[#s.diagnostics+1]='Stack deferred for 30 seconds; route may continue at '..cell(c)..' - '..reason
end
local function updateStackMove(s,w,now)
    local move=s.stackMove
    if not move then return end
    local source=corpseTile(w,move.from); local destination=corpseTile(w,move.to)
    local oldPresent=false; local match=nil; local matches=0
    if source then for _,i in ipairs(source.items) do if i.id==move.corpse.id and i.instance==move.corpse.instance then oldPresent=true end end end
    if destination then for _,i in ipairs(destination.items) do
        if i.id==move.corpse.id and (i.corpse or i.container) then match=i; matches=matches+1 end
    end end
    -- Destination was rechecked free of containers before dropping. Some clients
    -- recreate the item pointer, so require source loss AND one matching arrival.
    local remaining=itemCount(source,move.corpse.id)
    local countMoved=move.sourceCount and remaining==move.sourceCount-1
    local exactMoved=match and match.instance==move.instance and not oldPresent
    if source and destination and matches==1 and not oldPresent and (countMoved or exactMoved or not move.sourceCount) then
        local c=move.corpse
        recordDebug(s,c,'Drag confirmed: source cleared',now)
        for _,task in ipairs(s.queue) do if cell(task)==cell(move.from) then task.retryAt=now; task.routeDeferUntil=nil; task.stackTries=0; task.lastDragFrom=nil; task.dragSidestepTried=nil end end
        c.x=move.to.x; c.y=move.to.y; c.z=move.to.z; c.instance=match.instance
        c.retryAt=now; c.missingSince=nil; c.missingReads=nil; c.routeDeferUntil=nil
        s.handled[identity(c)]=true
        for i,v in ipairs(s.queue) do if v==c then table.remove(s.queue,i); break end end
        rememberCompleted(s,c,now)
        -- Finish the exposed source tile before unrelated nearby pickups.
        local ordered={}
        for _,task in ipairs(s.queue) do if cell(task)==cell(move.from) then ordered[#ordered+1]=task end end
        for _,task in ipairs(s.queue) do if cell(task)~=cell(move.from) then ordered[#ordered+1]=task end end
        s.queue=ordered
        recordDebug(s,c,'Processed upper corpse moved; lower corpse exposed',now)
        s.diagnostics[#s.diagnostics+1]='Processed upper corpse moved to '..cell(c)..'; continuing with lower corpse'
        s.stackMove=nil; s.localPickup=nil
    elseif now>=move.deadline then
        s.stackMove=nil
        move.driver.lastDragFrom=move.to
        s.diagnostics[#s.diagnostics+1]='Corpse drag not confirmed at '..cell(move.from)..'; source count '..tostring(remaining)..'/'..tostring(move.sourceCount or '?')..', destination count '..matches..'; '..(source and destination and 'both tiles loaded' or 'tile outside loaded map')
        recordDebug(s,move.corpse,'Drag not confirmed; loot remains pending',now)
        if (move.driver.stackTries or 0)>=2 then deferStack(s,move.driver,now,'two drag attempts were not confirmed',true)
        else move.driver.retryAt=now+300 end
    end
end
local function stackAction(p,s,w,c,t,now)
    s.stackSnapshot=s.stackSnapshot or {}
    s.stackSnapshot[cell(c)]={source=stackSignature(w,c,false),drop=stackSignature(w,c,true)}
    if (c.stackTries or 0)>=2 then deferStack(s,c,now,'stack attempts exhausted',true); return nil end
    local top=nil
    local tops=0
    for _,item in ipairs(t.items) do if item.dragTop then top=item; tops=tops+1 end end
    if tops>1 then top=nil end
    -- A new stack can appear before the client identifies its top. Give
    -- only fresh, adjacent stacks a bounded chance to settle without input.
    if tops==0 and c.createdAt and now-c.createdAt<1500 and not visibleLivingMonster(w) then
        c.topCheckUntil=c.topCheckUntil or now+300
        if now<c.topCheckUntil then return {kind='wait',ms=25,reason='waiting for exposed corpse on fresh stack'} end
    end
    local known=nil
    if top then for _,task in ipairs(s.queue) do if task.id==top.id and task.instance==top.instance and cell(task)==cell(c) then known=task; break end end end
    if top and not known then
        for _,task in ipairs(s.completedCorpses or {}) do
            if task.id==top.id and task.instance==top.instance and now<(task.rememberUntil or task.expires) then known=task; break end
        end
    end
    if top and not known and (top.corpse or top.knownCorpse) then
        enqueueCorpse(s,t,top,top.corpseName or knownCorpseNames[top.id] or '',now,'known ID')
        for _,task in ipairs(s.queue) do if identity(task)==identity(top) then known=task; break end end
    end
    if known and now<(known.retryAt or 0) then
        c.retryAt=known.retryAt
        if now<(known.routeDeferUntil or 0) then
            c.routeDeferUntil=known.routeDeferUntil
            c.debugReason='upper corpse interaction deferred; retry after it becomes available'
        end
        return nil
    end
    if known and not corpseDone(p,known) then
        if lootActionNeeded(p,w,known) then return {kind='loot',corpse=known} end
        if p.skin and p.skin.enabled and not known.skinned and skinEligible(p,known.id,known.targetName) then return {kind='skin',corpse=known} end
        return nil
    end
    -- Only a processed upper corpse blocking this concrete unfinished lower
    -- task needs moving. A bag below an accessible corpse needs no movement.
    if known and corpseDone(p,known) and identity(known)~=identity(c) and not corpseDone(p,c) then
        -- After an unconfirmed diagonal drop, one safe adjacent sidestep gives
        -- the retry a cardinal approach instead of repeating identical input.
        if c.lastDragFrom and cell(w.player)==cell(c.lastDragFrom) and not c.dragSidestepTried and
            math.abs(w.player.x-c.x)==1 and math.abs(w.player.y-c.y)==1 then
            c.dragSidestepTried=true
            for _,d in ipairs({{1,0,'RIGHT'},{-1,0,'LEFT'},{0,1,'DOWN'},{0,-1,'UP'}}) do
                local pos={x=w.player.x+d[1],y=w.player.y+d[2],z=w.player.z}
                local candidate=corpseTile(w,pos); local free=candidate and candidate.walkable and not covered(w,pos)
                if candidate then for _,i in ipairs(candidate.items) do if i.corpse or i.container then free=false end end end
                if free and math.abs(pos.x-c.x)+math.abs(pos.y-c.y)==1 and Hunt.safeApproach(p,s,w,d[3],now) then
                    s.diagnostics[#s.diagnostics+1]='Retrying corpse drag from an adjacent side at '..cell(pos)
                    return {kind='step',key=d[3]}
                end
            end
        end
        local dest=corpseTile(w,w.player)
        local free=dest and dest.walkable
        if dest then for _,item in ipairs(dest.items) do if item.corpse or item.container then free=false end end end
        for _,v in ipairs(w.creatures) do if v.kind~='self' and not v.removed and v.healthPercent>0 and cell(v)==cell(w.player) then free=false end end
        if not free then
            -- A previously separated top may now be under us. One safe step
            -- creates a fresh drop tile for the next layer, without piling the
            -- corpses up again or chasing another tile across the room.
            local target
            for _,v in ipairs(w.creatures) do if v.id==w.targetId and not v.removed and v.healthPercent>0 then target=v end end
            for _,d in ipairs({{0,-1,'UP'},{1,0,'RIGHT'},{0,1,'DOWN'},{-1,0,'LEFT'}}) do
                local pos={x=w.player.x+d[1],y=w.player.y+d[2],z=w.player.z}
                local at=corpseTile(w,pos);local clear=at and at.walkable and not covered(w,pos)
                if at then for _,i in ipairs(at.items) do if i.corpse or i.container then clear=false end end end
                if clear and distance(pos,c)==1 and Hunt.safeApproach(p,s,w,d[3],now) and
                    (not target or distance(pos,target)<=(p.attackRange or 1) and Hunt.clearShot(w,pos,target)) then
                    return {kind='step',key=d[3],lootDetour=true}
                end
            end
            deferStack(s,c,now,'no free safe drop tile beside the stack',true); return nil
        end
        known.x=t.x; known.y=t.y; known.z=t.z
        return {kind='moveCorpse',corpse=known,driver=c,sourceCount=itemCount(t,known.id),to={x=w.player.x,y=w.player.y,z=w.player.z},from={x=c.x,y=c.y,z=c.z}}
    end
    local detail=top and ('top '..top.id..'@'..top.instance..', container='..tostring(top.container)..', corpse='..tostring(top.corpse)..', known='..tostring(top.knownCorpse)) or ('draggable top count='..tops)
    deferStack(s,c,now,'top item is not an identified accessible corpse; '..detail)
    return nil
end
local function explainPendingLoot(p,s,w,now,action)
    -- A task on an unavailable floor is still queued, not a fresh failure
    -- every five seconds. Re-arm its notice when that floor is visited again,
    -- even if the visit falls inside the global diagnostic cooldown.
    if s.lootExplainFloor~=w.player.z then
        s.lootExplainFloor=w.player.z
        for _,c in ipairs(s.queue) do if c.z==w.player.z then c.awayLootReported=nil end end
    end
    -- Seeing the tile again re-arms its absence notice, even during the log
    -- cooldown. This uses the existing snapshot lookup, not another map read.
    for _,c in ipairs(s.queue) do if c.unloadedLootReported and corpseTile(w,c) then c.unloadedLootReported=nil end end
    if now<(s.lootExplainAt or 0) then return end
    if not ((p.loot and p.loot.enabled) or (p.skin and p.skin.enabled)) then return end
    for offset=1,#s.queue do
        local index=((s.lootExplainIndex or 0)+offset-1)%#s.queue+1
        local c=s.queue[index]
        if action.corpse~=c and not (s.localPickup and s.localPickup.corpse==c) and now<c.expires then
            local reason
            if c.basicLootSent and w.selectedLootReady==false and not Hunt.corpseWorkReady(p,w,c) then reason='basic corpse action already sent; selected items suspended: '..(w.selectedLootBlockedReason or 'destination unavailable')
            elseif c.z~=w.player.z then reason='different floor'
            elseif not corpseTile(w,c) then reason='tile outside loaded map'
            elseif not corpseExists(w,c) then reason='identity no longer present on recorded tile'
            elseif cell(w.player)==cell(c) then reason='player standing on corpse'
            elseif covered(w,c) then reason='tile occupied by a creature'
            elseif distance(w.player,c)>(p.lootDistance or 3) then reason='outside configured loot distance'
            elseif now<(c.retryAt or 0) then reason=c.pickupTimedOutAt and 'pickup movement timeout (retry cooldown)' or 'retry cooldown'
            elseif w.healingBlocksMovement then reason='healing has movement priority'
            elseif s.corpseHold and s.corpseHold.corpse~=c then reason='another corpse interaction is settling'
            elseif w.targetId~=0 then reason='not selected during this combat decision'
            elseif w.player.walking and distance(w.player,c)<=1 then reason='waiting for movement to settle'
            else reason='not selected by current path/detour checks' end
            c.debugReason=reason
            if (reason~='different floor' or not c.awayLootReported) and (reason~='tile outside loaded map' or not c.unloadedLootReported) then
                c.awayLootReported=reason=='different floor' or nil
                if reason=='tile outside loaded map' then c.unloadedLootReported=true end
                s.lootExplainAt=now+5000
                s.lootExplainIndex=index
                s.diagnostics[#s.diagnostics+1]='Loot pending: item '..c.id..' at '..cell(c)..' - '..reason..(reason=='different floor' and '; retained for next visit to floor '..c.z or reason=='tile outside loaded map' and '; retained for next pass; route may continue' or '')
                return
            end
        end
    end
    -- A queue consisting of already-reported off-floor work still needs
    -- only one diagnostic pass per interval, not one pass per decision.
    if #s.queue>0 then s.lootExplainAt=now+5000 end
end
-- A confirmed special corpse gets first choice inside the configured loot
-- radius. Keep this predicate read-only and cheap: it uses the current world
-- snapshot and never starts a transaction by itself. Cooldowns and blocked
-- creature tiles remain non-actionable so one difficult corpse cannot freeze
-- all other work.
local function priorityLootTask(p,s,w,now)
    if not p.loot or not p.loot.enabled then return nil end
    for _,c in ipairs(s.queue) do
        if c.lootPriority and lootActionNeeded(p,w,c) and c.z==w.player.z and now<c.expires and now>=(c.retryAt or 0) and
            distance(w.player,c)<=(p.lootDistance or 3) and corpseExists(w,c) and not covered(w,c,true) then return c end
    end
end
local function corpseAction(p,s,w,now)
    if s.stackMove then return {kind='wait',ms=25,reason='corpse drag confirmation'} end
    -- A transaction owns the source window even while combat interrupts it.
    -- Never replace it with another corpse and spend fifteen seconds on busy replies.
    if s.lootOwner then
        local c=s.lootOwner
        if not w.player.walking and distance(w.player,c)<=1 and not covered(w,c,true) and corpseExists(w,c) and now>=(c.retryAt or 0) then
            return {kind='loot',corpse=c}
        end
        return nil
    end
    -- Finish the owned open container before opening another nearby corpse.
    -- Combat/kiting still run outside this function and may interrupt movement.
    if not w.player.walking then for _,c in ipairs(s.queue) do
        if p.loot and p.loot.enabled and c.lootPending and now<c.expires and now>=(c.retryAt or 0) and
            (not s.corpseHold or s.corpseHold.corpse==c) and distance(w.player,c)<=1 and not covered(w,c,true) and corpseExists(w,c) then
            if accessibleCorpse(corpseTile(w,c),c) then return {kind='loot',corpse=c} end
        end
    end end
    local priorityWaiting=priorityLootTask(p,s,w,now)
    for _,c in ipairs(s.queue) do if c.movedByBot and not c.looted then
        if now-c.movedByBot>=5000 then deferStack(s,c,now,'moved corpse could not be exposed for loot')
        elseif distance(w.player,c)==0 then
            if lootActionNeeded(p,w,c) and not w.player.walking and not covered(w,c,true) and corpseExists(w,c) and
                now>=(c.retryAt or 0) and accessibleCorpse(corpseTile(w,c),c) then return {kind='loot',corpse=c} end
            local target=nil
            for _,v in ipairs(w.creatures) do if v.id==w.targetId and v.healthPercent>0 and not v.removed then target=v end end
            return Hunt.lootStep(p,s,w,now,p.route[s.index],target) or {kind='wait',ms=50}
        end
    end end
    for index,c in ipairs(s.queue) do
        if s.skinDisabledLive and (not p.loot or not p.loot.enabled or c.looted) and (not p.skin or not p.skin.enabled) then
            table.remove(s.queue,index); return {kind='log',message='Corpse task complete with current loot/skin settings'}
        end
        if now>c.expires then
            recordDebug(s,c,'Task expired',now)
            table.remove(s.queue,index)
            return {kind='log',message='Corpse task expired; skipped at '..cell(c)}
        end
        if corpseTile(w,c) and not corpseExists(w,c) then
            -- Follow a known corpse moved manually while its identity survives.
            for _,t in ipairs(w.tiles) do for _,item in ipairs(t.items) do
                if item.id==c.id and item.instance==c.instance then c.x=t.x; c.y=t.y; c.z=t.z end
            end end
        end
        local currentTile=corpseTile(w,c)
        local present=corpseExists(w,c)
        if currentTile and not present then
            c.missingSince=c.missingSince or now; c.missingReads=(c.missingReads or 0)+1
            if now-c.missingSince>=1000 and c.missingReads>=3 then
                local items={}
                for _,item in ipairs(currentTile.items) do if #items<12 then items[#items+1]=item.id..'@'..tostring(item.instance) end end
                table.remove(s.queue,index)
                recordDebug(s,c,'Identity missing; task removed',now)
                return {kind='log',message='Corpse identity missing across repeated reads; skipped at '..cell(c)..'; expected '..c.id..'@'..c.instance..'; observed '..table.concat(items,',')}
            end
            if c.missingReads==1 then
                s.diagnostics[#s.diagnostics+1]='Corpse identity temporarily missing at '..cell(c)..'; retaining task for recheck'
            end
        else c.missingSince=nil; c.missingReads=nil end
        if Hunt.corpseWorkReady(p,w,c) and (not priorityWaiting or c==priorityWaiting or c.lootPending) and present and
            (not s.corpseHold or s.corpseHold.corpse==c) and distance(w.player,c)<=1 and not w.player.walking and not covered(w,c,lootActionNeeded(p,w,c)) and now>=(c.retryAt or 0) then
            local t=corpseTile(w,c)
            if not accessibleCorpse(t,c) then
                if not corpseDone(p,c) then
                    local action=stackAction(p,s,w,c,t,now)
                    if action then return action end
                end
                if not c.stackReported then
                    c.stackReported=true
                    return {kind='log',message='Stacked corpse/container items at '..cell(c)..'; retaining task until exposed or separated'}
                end
            else
            c.stackReported=nil
            if lootActionNeeded(p,w,c) then return {kind='loot',corpse=c} end
            if p.skin and p.skin.enabled and not c.skinned and skinEligible(p,c.id,c.targetName) then return {kind='skin',corpse=c} end
            end
        end
    end
end
-- Prepare a small gold-only pickup during the current step. The native adapter
-- normally waits for settlement; the optional moving mode verifies the camera
-- projection and defers any uncertain click instead.
local function passLootAction(p,s,w,now)
    if not w.passLootEnabled or not w.player.walking or not p.loot or not p.loot.enabled or
        s.recovery or s.transition or s.afterStair or s.corpseHold or s.stackMove then return nil end
    local priorityWaiting=priorityLootTask(p,s,w,now)
    local candidate,count=nil,0
    for _,c in ipairs(s.queue) do
        if (not priorityWaiting or c==priorityWaiting) and lootActionNeeded(p,w,c) and now<c.expires and distance(w.player,c)==1 and corpseExists(w,c) then
            count=count+1
            if count>3 then return nil end
            if not candidate and not c.lootPending and now>=(c.retryAt or 0) and not covered(w,c) and accessibleCorpse(corpseTile(w,c),c) then candidate=c end
        end
    end
    if candidate then return {kind='loot',corpse=candidate,onPass=true,gap=p.experimentalKiting and math.min(p.kiteDistance or 3,p.attackRange or 1) or 1} end
end
local function awaitingCorpse(p,s,w,now)
    for _,entry in ipairs(s.pending) do
        if now<(entry.waitUntil or entry.untilTime) and distance(w.player,entry.target)<=(p.lootDistance or 3) and corpseTile(w,entry.target) then return true end
    end
    return false
end
-- Compare complete loaded-map paths, allowing a small detour around obstacles.
-- Unknown waypoint paths keep the conservative fallback instead of guessing.
function Hunt.lootStep(p,s,w,now,routeGoal,target,maxApproachSteps)
    if #s.queue==0 then s.localPickup=nil;return nil end
    if planningWork then planningWork.approaches=planningWork.approaches+1 end
    local strict=p.lootBeforeRoute and p.loot and p.loot.enabled
    local priority=priorityLootTask(p,s,w,now)
    -- Special loot is strict only for this bounded approach. It can use the
    -- loaded path inside lootDistance even when that path temporarily points
    -- away from the route. An unreachable/cooling corpse is excluded above
    -- and therefore cannot hold navigation.
    local strictSearch=strict or priority~=nil
    local movedUnder=false
    for _,c in ipairs(s.queue) do if c.movedByBot and not c.looted and distance(w.player,c)==0 then movedUnder=true end end
    local maxSteps=strictSearch and math.min(256,#w.tiles) or 2*((p.lootDistance or 3)-1)
    if movedUnder then maxSteps=math.max(1,maxSteps) end
    if maxApproachSteps then maxSteps=math.min(maxSteps,maxApproachSteps) end
    local current=s.localPickup
    if priority and current and current.corpse~=priority and not current.corpse.lootPriority then s.localPickup=nil;current=nil end
    if current then
        local present=false
        for _,c in ipairs(s.queue) do if c==current.corpse then present=true end end
        local c=current.corpse
        if not Hunt.corpseWorkReady(p,w,c,true) or not present or distance(w.player,c)<=1 and not current.approach or distance(w.player,c)>(p.lootDistance or 3) or
            now>=c.expires or now<(c.retryAt or 0) or not corpseExists(w,c) or covered(w,c) then s.localPickup=nil
        elseif distance(w.player,c)>1 and now-current.started>=math.max(3000,((p.lootDistance or 3)-1)*1000) then
            current.corpse.pickupTimedOutAt=now
            current.corpse.debugReason='pickup movement budget exhausted'
            if s.diagnostics then s.diagnostics[#s.diagnostics+1]='Loot approach movement budget exhausted after '..math.floor(now-current.started)..' ms at '..cell(current.corpse)..'; retry in 5 seconds' end
            current.corpse.retryAt=now+5000; s.localPickup=nil; return nil
        end
    end
    current=s.localPickup
    if current and distance(w.player,current.corpse)==1 then
        -- Arrival is part of the same approach. The main planner owns its
        -- bounded settlement/gesture hold; do not unlock another direction.
        return nil
    end
    if (not strictSearch and not movedUnder and distance(w.player,routeGoal)==0) or w.player.z~=routeGoal.z then return nil end
    local wanted={}
    local priorityWanted=false
    for _,c in ipairs(s.queue) do
        local gap=distance(w.player,c)
        -- Even a diagonal step can close at most one tile of the gap.
        if gap<=maxSteps+1 and gap<=(p.lootDistance or 3) and now<c.expires and now>=(c.retryAt or 0) and
            (gap>1 or (strict or c.movedByBot) and gap==0) and Hunt.corpseWorkReady(p,w,c,true) and
            corpseExists(w,c) and (not covered(w,c) or (strict or c.movedByBot) and gap==0) then
            local n=0
            for _,i in ipairs(corpseTile(w,c).items) do if i.corpse or i.container then n=n+1 end end
            if (not priority or c==priority) and (n==1 or strictSearch and n>1) then wanted[#wanted+1]=c;if c.lootPriority and not c.looted then priorityWanted=true end end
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
    local groupCounts,groupBound=nil,0
    if #wanted>1 then
        groupCounts={};local counted={};local maxCount=0
        for _,c in ipairs(wanted) do
            local k=cell(c);local t=corpseTile(w,c)
            if not counted[k] and t and accessibleCorpse(t,c) then
                counted[k]=true
                for dx=-1,1 do for dy=-1,1 do if dx~=0 or dy~=0 then
                    local at=(c.x+dx)..':'..(c.y+dy)..':'..c.z
                    groupCounts[at]=(groupCounts[at] or 0)+1;maxCount=math.max(maxCount,groupCounts[at])
                end end end
            end
        end
        groupBound=math.min(0.003,math.max(0,maxCount-1)*0.001)
    end
    local allowed={}
    for _,t in ipairs(w.tiles) do if t.walkable and t.z==w.player.z then allowed[cell(t)]=true end end
    for _,c in ipairs(w.creatures) do if c.kind~='self' and not c.removed and c.healthPercent>0 then allowed[cell(c)]=nil end end
    allowed[cell(w.player)]=true
    if current and current.approach and
        (not allowed[cell(current.approach)] or distance(current.approach,current.corpse)~=1) then current.approach=nil end
    local directions={{0,-1,'UP'},{1,0,'RIGHT'},{0,1,'DOWN'},{-1,0,'LEFT'}}
    local routeDistances={}
    -- Strict mode scores only distance to loot, never route-detour cost.
    if not strictSearch and allowed[cell(routeGoal)] then
        local q={routeGoal}; local first=1; routeDistances[cell(routeGoal)]=0
        while first<=#q do
            local at=q[first]; first=first+1
            for _,d in ipairs(directions) do
                local next={x=at.x+d[1],y=at.y+d[2],z=at.z}; local k=cell(next)
                local corners=true
                if d[4] then corners=allowed[(at.x+d[1])..':'..at.y..':'..at.z] and allowed[at.x..':'..(at.y+d[2])..':'..at.z] end
                if corners and allowed[k] and routeDistances[k]==nil then routeDistances[k]=routeDistances[cell(at)]+1; q[#q+1]=next end
            end
        end
    end
    local direct=routeDistances[cell(w.player)]
    local threats
    local function safe(at)
        if not target then return true end
        if distance(at,target)>(p.attackRange or 1) or not Hunt.clearShot(w,at,target) then return false end
        -- Do not alternate between a loot detour and diagonal repositioning.
        -- Adjacent corpses can still be used; other loot stays queued for after combat.
        if p.experimentalKiting and p.diagonalKiting and diagonalOffset(at,target)>diagonalOffset(w.player,target) then return false end
        if not threats then
            threats={}
            local gap=math.min(p.kiteDistance or 3,p.attackRange or 1)
            for _,c in ipairs(w.creatures) do
                if Hunt.matches(p,c) and Hunt.clearShot(w,w.player,c) then threats[#threats+1]={creature=c,gap=math.min(gap,distance(w.player,c))} end
            end
        end
        for _,threat in ipairs(threats) do if distance(at,threat.creature)<threat.gap then return false end end
        return true
    end
    local best,bestScore
    local queue={{x=w.player.x,y=w.player.y,z=w.player.z,depth=0}}; local first=1; local seen={[cell(w.player)]=true}
    while first<=#queue do
        local at=queue[first]; first=first+1
        -- BFS visits increasing depths. Detour cost is nonnegative, so a
        -- remaining candidate cannot beat this score; preserve the first tie.
        -- Grouping only breaks equal approach costs; it never buys an extra
                -- walking step. Keep the small tie credit in the pruning bound.
        if bestScore and at.depth+1-groupBound-(priorityWanted and 10000 or 0)>=bestScore then break end
        if at.depth<maxSteps then
            for _,d in ipairs(directions) do
                local next={x=at.x+d[1],y=at.y+d[2],z=at.z,depth=at.depth+1,key=at.key or d[3]}
                local k=cell(next)
                local corners=true
                if d[4] then corners=allowed[(at.x+d[1])..':'..at.y..':'..at.z] and allowed[at.x..':'..(at.y+d[2])..':'..at.z] end
                if corners and allowed[k] and not seen[k] and safe(next) and (strictSearch or movedUnder or direct or distance(next,routeGoal)<=distance(at,routeGoal)) then
                    seen[k]=true
                    local adjacent=wanted
                    if beside then adjacent=beside[k] or empty end
                    local count=groupCounts and (groupCounts[k] or 0) or 1;local chosen=nil
                    for _,c in ipairs(adjacent) do if beside or distance(next,c)==1 then
                        if (not s.localPickup or s.localPickup.corpse==c) and (not chosen or c.lootPriority and not c.looted and not (chosen.lootPriority and not chosen.looted)) then chosen=c end
                    end end
                    if chosen and (not current or not current.approach or cell(next)==cell(current.approach)) then
                        local extra=direct and routeDistances[k] and next.depth+routeDistances[k]-direct or not direct and 0 or math.huge
                        if strictSearch or movedUnder or extra<=4 then
                            local score=(strictSearch and next.depth or extra*100+next.depth)-math.min(0.003,math.max(0,count-1)*0.001)-(chosen.lootPriority and not chosen.looted and 10000 or 0)
                            if not bestScore or score<bestScore then
                                best={kind='step',key=next.key,corpse=chosen,lootGroup=count,approach={x=next.x,y=next.y,z=next.z}}; bestScore=score
                            end
                        end
                    end
                    queue[#queue+1]=next
                end
            end
        end
    end
    if best then
        if not s.localPickup then
            s.localPickup={corpse=best.corpse,started=now}
            best.corpse.pickupTimedOutAt=nil
        end
        s.localPickup.approach=best.approach
        return best
    end
    if current and current.approach then
        current.approach=nil
        return {kind='wait',ms=25,reason='loot approach: replanning unavailable interaction tile'}
    end
    -- The strict search exhausted the loaded component. A corpse in another
    -- room cannot hold the route indefinitely; retain it for a later visit.
    if strictSearch and not target then for _,c in ipairs(wanted) do
        local reachable=false
        for _,at in ipairs(queue) do if distance(at,c)==1 then reachable=true;break end end
        if not reachable then
            c.retryAt=now+1500;c.routeDeferUntil=now+1500
            c.debugReason='no reachable adjacent tile; retained for a later approach'
        end
    end end
end
-- Input completion and verification are separate. A disappearing/changing corpse
-- is only an observation, never proof of an item arriving in the backpack.
function Hunt.result(p,s,action,sent,now,w)
    local c=action.corpse
    if action.kind=='loot' and sent=='healing-pause' then
        c.debugReason='healing interrupted loot; recheck after recovery'
        s.lootPausedAt=s.lootPausedAt or now
        return
    end
    if action.kind=='loot' and c and c.basicLootSent then c.processedAt=now end
    if action.kind=='loot' and type(sent)=='string' then
        if sent=='moving-sent' or sent=='moving-deferred' then
            c.movingLootOnPass=true;c.retryAt=now+1000;c.routeDeferUntil=c.retryAt
            c.debugReason=sent=='moving-sent' and 'moving right-click sent; awaiting client loot state' or 'moving click deferred; retry on next safe pass'
            s.localPickup=nil
            return
        elseif sent=='busy' then
            -- Another corpse owns the transaction. This task did not open.
            c.retryAt=now+300
            return
        elseif sent=='pending' then
            CorpseLifecycle.loot(c,'awaiting',now)
            c.cancelReasonLogged=nil
            c.lootNativeKey=c.lootNativeKey or cell(c)..':'..c.id..':'..c.instance
            if s.lootOwner~=c then c.ownerAttackTried=nil end
            s.lootOwner=c
            -- The input adapter owns the 100 ms corpse-click deadline.
            -- Container acknowledgements can otherwise be polled sooner.
            local poll=math.max(2,math.min(25,w and w.lootPollMs or 25))
            c.lootPending=true; c.retryAt=now+poll
            c.movedByBot=nil; s.corpseHold={corpse=c,stage='loot',untilTime=now+poll}
            return
        elseif sent=='deferred' or sent=='basic-only' then
            CorpseLifecycle.loot(c,'unverified',now)
            if sent=='basic-only' then
                c.basicLootSent=true;c.processedAt=now
                if w and not corpseExists(w,c) then
                    local deathEvidence=false
                    for _,entry in pairs(s.observedMonsters or {}) do if cell(entry.target)==cell(c) then deathEvidence=true end end
                    for _,entry in ipairs(s.pending or {}) do if cell(entry.target)==cell(c) then deathEvidence=true end end
                    if not deathEvidence then rebindActiveLoot(s,c,activeLootReplacement(w,c)) end
                end
            end
            if s.lootOwner==c then s.lootOwner=nil end
            c.lootPending=nil;c.lootNativeKey=nil; c.retryAt=now+30000; c.routeDeferUntil=now+30000
            if c.basicLootSent and w and w.selectedLootReady==false then c.retryAt=now;c.routeDeferUntil=nil end
            c.debugReason='selected loot unverified; inspect container/bag log'; s.corpseHold=nil
            recordDebug(s,c,'Selected loot deferred; task retained',now)
            return
        elseif sent=='complete' then
            CorpseLifecycle.loot(c,'verified',now)
            if s.lootOwner==c then s.lootOwner=nil end
            if w and not corpseExists(w,c) then rebindActiveLoot(s,c,activeLootReplacement(w,c)) end
            c.lootPending=nil;c.lootNativeKey=nil; c.lootVerified=true; sent=true
        else error('Unknown selective loot result') end
    end
    if action.kind=='moveCorpse' then
        for _,task in ipairs(s.queue) do if cell(task)==cell(action.from) then task.stackTries=(task.stackTries or 0)+1; task.retryAt=now+300 end end
        recordDebug(s,c,sent and 'Drag input sent; awaiting map confirmation' or 'Drag input rejected; loot pending',now)
        if sent then s.stackMove={corpse=c,instance=c.instance,sourceCount=action.sourceCount,driver=action.driver,from=action.from,to=action.to,deadline=now+1500}
        elseif (action.driver.stackTries or 0)>=2 then deferStack(s,action.driver,now,'two drag inputs were rejected',true) end
        return
    end
    recordDebug(s,c,sent and (action.kind=='loot' and c.lootVerified and 'Selected loot verified: no selected items remain' or action.kind=='skin' and 'Skin input sent (unverified)' or action.kind=='lootStack' and 'Stack click sent (unverified)' or 'Loot click sent (unverified)') or 'Input deferred; no click confirmed',now)
    if action.kind=='lootStack' then
        for _,task in ipairs(s.queue) do if cell(task)==cell(c) then task.stackTries=(task.stackTries or 0)+1 end end
        s.stackLootAt=s.stackLootAt or {}
        for k,untilTime in pairs(s.stackLootAt) do if now>=untilTime then s.stackLootAt[k]=nil end end
        s.stackLootAt[action.stackKey]=now+(sent and 10000 or 1000)
        c.retryAt=now+1000
        -- A tile click cannot identify which stacked container opened.
        -- Keep every individual corpse pending rather than marking it looted.
        return
    end
    if sent then
        if action.kind=='loot' then
            CorpseLifecycle.loot(c,c.lootVerified and 'verified' or 'opened',now)
            c.looted=true; c.processedAt=now; c.retryAt=now+(c.lootVerified and 0 or 100)
            retainLootAlert(s,c,now,c.lootVerified and 'Item-Loot bestaetigt' or 'Item-Loot nicht bestaetigt; manuell pruefen')
            if p.skin and p.skin.enabled and skinEligible(p,c.id,c.targetName) then
                s.corpseHold={corpse=c,stage='loot',untilTime=now+1200}
            end
        else
            CorpseLifecycle.skinSent(c,now)
            c.skinned=true; c.processedAt=now
            c.retryAt=now+2500;c.routeDeferUntil=now+2500
            s.checks[#s.checks+1]={x=c.x,y=c.y,z=c.z,id=c.id,instance=c.instance,untilTime=now+2500,corpse=c,before=action.skinBefore,ground=action.skinGround}
            s.corpseHold={corpse=c,stage='skin',untilTime=now+(p.skin.confirmMs or 400)}
        end
        c.failures=0
    else
        c.failures=(c.failures or 0)+1; c.retryAt=now+math.min(1500,300*c.failures)
        if action.kind=='skin' and c.failures>=3 then
            CorpseLifecycle.skinSettled(c,'unverified',now,'three rejected skin inputs')
            recordDebug(s,c,CorpseLifecycle.status(c),now)
            s.diagnostics[#s.diagnostics+1]='Skin unverified: three rejected inputs; manual check at '..cell(c)
        elseif action.kind=='loot' and c.failures>=3 then
            c.retryAt=now+30000;c.routeDeferUntil=c.retryAt
            CorpseLifecycle.loot(c,'unverified',now)
        end
        if s.corpseHold and s.corpseHold.corpse==c then s.corpseHold=nil end
    end
    if corpseDone(p,c) then
        rememberCompleted(s,c,now)
        for index,v in ipairs(s.queue) do if v==c then table.remove(s.queue,index); break end end
    end
end
function Hunt.cancelLootResult(p,s,action,cancelled,now,w)
    if not cancelled then return false end
    local finished={}
    local function finish(c)
        if not c or finished[c] then return end
        finished[c]=true
        Hunt.result(p,s,{kind='loot',corpse=c},'deferred',now,w)
        if action.combatPriority then c.retryAt=now+250;c.routeDeferUntil=c.retryAt;c.debugReason='loot interrupted for combat; retained for next opportunity' end
        c.debugReason=action.reason
    end
    finish(action.corpse or s.lootOwner)
    -- There is only one native transaction. Once cleanup releases it, no
    -- queued record can still own an open transfer, including a record whose
    -- safe pointer rebind changed the original native transaction key.
    for _,c in ipairs(s.queue) do if c.lootPending then finish(c) end end
    s.lootOwner=nil;s.localPickup=nil;s.corpseHold=nil
    return true
end
local function combatFirst(p,s,w,now)
    if not w.preciseTargeting or not p.view or w.healingBlocksMovement or w.healingBlocksSpells or s.escape or s.transition or s.floorRecovery or
        s.recovery or (w.lootPhase and string.sub(w.lootPhase,1,14)=='AwaitingCancel') then return nil end
    local player=w.player;local selected,ready,priority,visible,held
    if s.selectionWatch and w.targetId==s.selectionWatch.id then s.selectionWatch=nil end
    if p.focusTarget and s.focus and not s.spellTarget then
        for _,c in ipairs(w.creatures) do
            if c.id==s.focus.id and c.name==s.focus.name and c.z==player.z and Hunt.matches(p,c) and not Hunt.deferred(p,s,w,c,now) and Hunt.clearShot(w,player,c) and Hunt.combatReachable(p,w,c) then
                held=c;break -- Keep the remembered creature ahead of proximity acquisition.
            end
        end
    end
    local range=p.attackRange or 1
    -- Keep melee travel independent of the client's current attack selection.
    -- Reuse the visibility scan and reachability cache, then path only to the winner.
    local chase,otherCount=nil,0
    local canChase=range==1 and p.priorityTargets and #p.priorityTargets>0 and now>=(s.priorityRetryAt or 0)
        and not s.spellTarget and not s.spellFocusId and not s.stackMove and not s.corpseHold and not s.lootOwner
        and not s.forcedStep and not s.afterStair and not s.cover
        and (not w.lootPhase or w.lootPhase=='Idle')
    for _,c in ipairs(w.creatures) do
        if c.id==w.targetId then selected=c end
        if canChase and c.kind=='monster' and c.z==player.z and not c.removed and c.healthPercent>0 and
            distance(player,c)<=(p.focusPursuitRange or 3) then otherCount=otherCount+1 end
        if Hunt.matches(p,c) and c.z==player.z and not Hunt.deferred(p,s,w,c,now) and Hunt.clearShot(w,player,c) and
            Hunt.combatReachable(p,w,c) then
            if not visible or distance(player,c)<distance(player,visible) or distance(player,c)==distance(player,visible) and c.id<visible.id then visible=c end
            if canChase and distance(player,c)>range and Hunt.priorityMatch(p,c) then
                local sticky=s.focus and s.focus.id or w.targetId
                if not chase or c.id==sticky or chase.id~=sticky and distance(player,c)<distance(player,chase) then chase=c end
            end
        end
        if Hunt.matches(p,c) and c.z==player.z and not Hunt.deferred(p,s,w,c,now) and distance(player,c)<=range and Hunt.clearShot(w,player,c) then
            if not ready or distance(player,c)<distance(player,ready) or distance(player,c)==distance(player,ready) and c.id<ready.id then ready=c end
            if Hunt.priorityMatch(p,c) then
                local _,pressure=pursuitPressure(p,w,c.id)
                if pressure>=(p.priorityMinNearby or 0) and pressure<=(p.focusPursuitMaxNearby or 0) and
                    (not priority or c.id==w.targetId or priority.id~=w.targetId and distance(player,c)<distance(player,priority)) then priority=c end
            end
        end
    end
    if chase and not priority and (w.targetId==0 or selected and Hunt.matches(p,selected) and selected.z==player.z) then
        local pressure=otherCount-(distance(player,chase)<=(p.focusPursuitRange or 3) and 1 or 0)
        if pressure>=(p.priorityMinNearby or 0) and pressure<=(p.focusPursuitMaxNearby or 0) then
            local f=s.focus
            if not f or f.id~=chase.id or not f.priority then
                f={id=chase.id,name=chase.name,z=chase.z,priority=true}
                s.focus=f;s.defensiveTargetId=nil;s.retargeting=nil
            end
            rememberFocus(p,s,w,now,f,chase)
            held=chase
            if w.targetId~=chase.id then
                f.approachAt=f.approachAt or now
                if now-f.approachAt<4000 then
                    if player.walking then
                        -- One optional adjacent attack on a long approach. Never
                        -- retry a missed side target or walk towards it.
                        if ready and w.targetId==0 and not f.passAttempt and distance(player,chase)>=4 and
                            not s.selectionWatch and now>=(s.acquireRetryAt or 0) and now-s.lastAttack>=350 then
                            f.passAttempt=true;s.lastAttack=now
                            return {kind='key',key=p.attackKey or 'SPACE',ms=0,selectTarget=ready,selectRange=1,
                                targetId=ready.id,combatSelection=true,fastTargets={ready.id},optionalAttack=true}
                        end
                    end
                    local key=Hunt.firingStep(w,chase,range,nil,diagonalWalking(p),f,now)
                    if key and Hunt.safeApproach(p,s,w,key,now) then
                        s.selectionWatch=nil
                        return {kind='step',key=key,pursuitId=chase.id,reason='closing on priority target: '..chase.name}
                    end
                end
            end
        end
    end
    if priority and canChase and held and held.id~=priority.id and not Hunt.priorityMatch(p,held) then held=nil end
    if held and w.targetId==held.id then s.attackAttempts=0;s.acquireRetryAt=nil;s.acquireCandidate=nil;return nil end
    if held then priority=held;ready=held end
    local active=selected and Hunt.matches(p,selected) and selected.z==player.z and not Hunt.deferred(p,s,w,selected,now) and
        Hunt.clearShot(w,player,selected) and (distance(player,selected)<=range or not ready and Hunt.combatReachable(p,w,selected))
    if active and (not s.acquireCandidate or s.acquireCandidate==selected.id) then s.attackAttempts=0;s.acquireRetryAt=nil;s.acquireCandidate=nil end
    if active and s.focus and s.focus.id~=selected.id and not s.spellTarget and not (priority and s.focus.id==priority.id) then
        if not s.pressureDefenseId then s.defensiveTargetId=nil end
        s.focus={id=selected.id,name=selected.name,z=selected.z};s.spellFocusId=nil;s.retargeting=nil
        rememberFocus(p,s,w,now,s.focus,selected)
    end
    if active or s.spellTarget then
        local spell=SpellTargets.plan(p,s,w,now,selected,spellAction)
        if spell then return spell end
    end
    if active and (not priority or priority.id==selected.id) then return nil end
    local wanted=priority or ready or visible
    if wanted then
        local watch=s.selectionWatch
        if not watch or watch.id~=wanted.id then watch={id=wanted.id,started=now};s.selectionWatch=watch end
        if now-watch.started>=4000 then
            deferTarget(p,s,w,wanted,now,true)
            s.selectionWatch=nil;s.acquireCandidate=nil;s.acquireRetryAt=nil;s.attackAttempts=0
            s.diagnostics[#s.diagnostics+1]='Target selection timed out: '..wanted.name..' ('..wanted.id..'); temporarily skipped so other monsters and route movement can continue'
            return {kind='wait',ms=10,reason='unconfirmed target deferred'}
        end
        -- A pending loot/skin acknowledgement is not a mouse gesture. Select
        -- combat targets between completed gestures before doing another loot tick.
        if (s.acquireRetryAt or 0)>now+100 then s.acquireRetryAt=now+100 end
        if now<(s.acquireRetryAt or 0) then return {kind='wait',ms=10,reason='combat: bounded selection retry cooldown'} end
        if now-s.lastAttack<10 then return {kind='wait',ms=2,reason='combat: awaiting target selection confirmation'} end
        if s.attackAttempts>=16 then s.attackAttempts=0;s.acquireRetryAt=now+100;return {kind='wait',ms=10,reason='combat: selection retry budget exhausted'} end
        s.attackAttempts=s.attackAttempts+1;s.lastAttack=now;s.acquireCandidate=wanted.id
        if not s.focus or s.focus.id~=wanted.id then s.focus={id=wanted.id,name=wanted.name,z=wanted.z,priority=priority~=nil} end
        s.spellFocusId=nil;s.retargeting=nil
        rememberFocus(p,s,w,now,s.focus,wanted)
        if selected and selected.id~=wanted.id and not active then s.defensiveTargetId=wanted.id end
        local allowed={wanted.id}
        if not priority then for _,c in ipairs(w.creatures) do if c.id~=wanted.id and Hunt.matches(p,c) and c.z==player.z and
            (ready and distance(player,c)<=range or not ready and Hunt.combatReachable(p,w,c)) and not Hunt.deferred(p,s,w,c,now) and Hunt.clearShot(w,player,c) then allowed[#allowed+1]=c.id end end end
        return {kind='key',key=p.attackKey or 'SPACE',ms=0,selectTarget=wanted,selectRange=0,targetId=wanted.id,combatSelection=true,fastTargets=allowed}
    end
    local approach,approachTarget,bestSteps
    for _,c in ipairs(w.creatures) do if Hunt.matches(p,c) and c.z==player.z and not Hunt.deferred(p,s,w,c,now) then
        local key,arrived,steps=Hunt.firingStep(w,c,range,nil,diagonalWalking(p))
        if not steps then key,arrived,steps=Hunt.firingStep(w,c,range,true,diagonalWalking(p)) end
        if key and steps and (not bestSteps or steps<bestSteps) and Hunt.safeApproach(p,s,w,key,now) then
            approach=key;approachTarget=c;bestSteps=steps or math.huge
        end
    end end
    if approach then
        if s.lootOwner then return {kind='cancelLoot',corpse=s.lootOwner,combatPriority=true,reason='combat needs movement; preserve corpse for another pass'} end
        if player.walking then return {kind='wait',ms=5,reason='combat: current step finishing before approach'} end
        s.corpseHold=nil;s.localPickup=nil
        if selected and selected.id~=approachTarget.id then s.focus=nil;s.spellFocusId=nil;s.retargeting=nil end
        return {kind='step',key=approach,reason='combat: reaching a firing position for '..approachTarget.name}
    end
end
local function nextAction(p,s,w,now)
    s.diagnostics={}
    p.learnedCorpses=w.learnedCorpses or p.learnedCorpses
    if planningWork then __profilePhase('Hunt.next / stack updates') end
    wakeChangedStacks(s,w,now)
    s.stackSnapshot={}
    updateStackMove(s,w,now)
    if planningWork then __profilePhase('Hunt.next / corpse reconciliation') end
    if (p.loot and p.loot.enabled) or (p.skin and p.skin.enabled) or #s.queue>0 or #(s.completedCorpses or {})>0 then reconcileCorpses(s,w,now) end
    if planningWork then __profilePhase('Hunt.next / skin and corpse discovery') end
    rememberSkinChanges(p,s,w,now)
    settleSkinChecks(p,s,w,now)
    scanKnownCorpses(p,s,w,now)
    attributeWitnessedCorpses(s,w,now)
    if planningWork then __profilePhase('Hunt.next / health and loot ownership') end
    local player=w.player
    if player.health~=player.health or player.maxHealth~=player.maxHealth or player.maxHealth<=0 or
        player.maxHealth==math.huge or player.health<0 or player.health>player.maxHealth then
        return stop('Invalid HP data; session stopped before further input')
    end
    if player.health==0 then return stop('Player is not alive; session stopped') end
    if w.healingBlocksMovement or w.healingRecoveryPending then
        s.lootPausedAt=s.lootPausedAt or now
    elseif s.lootPausedAt then
        -- Re-evaluate the stack on the first fresh snapshot after healing.
        -- Leave transfer retries, expiry and ambiguous-item guards intact.
        s.stackWatchAt=now
        wakeChangedStacks(s,w,now)
        s.lootPausedAt=nil
    end
    if player.health/player.maxHealth*100<(p.minHealthPercent or 40) then
        local healingEnabled=w.healingEnabled
        if healingEnabled==nil then healingEnabled=w.healingRecoveryPending or p.healing and p.healing.enabled or p.healthPotion and p.healthPotion.enabled end
        if healingEnabled then
            if not s.healthWaitingAt then
                s.healthWaitingAt=now
                s.diagnostics[#s.diagnostics+1]='HP critical: protective hold; healing stays active, movement, loot and offensive spells deferred'
            end
            return {kind='wait',ms=25,protectiveHold=true,reason='Protective hold: critical HP; automatic healing remains active'}
        end
        return stop('HP below configured threshold ('..(p.minHealthPercent or 40)..'%): '..player.health..'/'..player.maxHealth..'; automatic healing is disabled')
    end
    if s.healthWaitingAt then
        if s.transition then s.transition.deadline=s.transition.deadline+now-s.healthWaitingAt end
        s.healthWaitingAt=nil
        s.diagnostics[#s.diagnostics+1]='HP recovered: protective hold released; route and combat may resume'
    end
    if w.healingBlocksMovement then return {kind='wait',ms=25,reason='healing recovery'} end
    -- Native transaction state is authoritative when present; Lua's reference
    -- also supports deterministic snapshot tests and pause/resume.
    if w.lootOwner~=nil then
        local previousOwner=s.lootOwner
        if w.lootOwner=='' then
            if s.lootOwner then s.lootOwner.lootPending=nil;s.lootOwner.lootNativeKey=nil;CorpseLifecycle.loot(s.lootOwner,'unverified',now) end
            s.lootOwner=nil
        elseif not s.lootOwner or cell(s.lootOwner)..':'..s.lootOwner.id..':'..s.lootOwner.instance~=w.lootOwner then
            s.lootOwner=nil
            for _,c in ipairs(s.queue) do if cell(c)..':'..c.id..':'..c.instance==w.lootOwner or c.lootPending and c.lootNativeKey==w.lootOwner then s.lootOwner=c;break end end
        end
        if w.lootOwner~='' and not s.lootOwner then return {kind='cancelLoot',corpse=previousOwner,reason='loot owner is no longer tracked'} end
    end
    local foreign,escapeCause=Hunt.foreignMonster(p,w)
    if foreign then beginForeignEscape(s,foreign,now,escapeCause) end
    local owner=s.lootOwner
    if s.escape and owner then return {kind='cancelLoot',corpse=owner,reason=escapePrefix(s.escape)..': aktive Loot-Transaktion abbrechen'} end
    -- Cover movement is decided before new loot and normal melee approach.
    -- Existing input ownership, healing and escape keep their priority.
    if not p.defensivePositioning then s.cover=nil;s.coverOrigin=nil end
    if p.defensivePositioning and not s.escape and not s.transition and not s.floorRecovery and not s.forcedStep and player.z==(s.afterStair or p.route[s.index]).z and not s.lootOwner and not s.corpseHold and not s.stackMove then
        local coverTarget
        for _,c in ipairs(w.creatures) do if c.id==w.targetId and c.kind=='monster' and not c.removed and c.healthPercent>0 and Hunt.matches(p,c) then coverTarget=c;break end end
        if coverTarget then
            -- Urgent ranged kiting can override the detour; ordinary pursuit cannot.
            local urgent=false
            if p.experimentalKiting and (p.attackRange or 1)>1 then
                for _,c in ipairs(w.creatures) do if c.kind=='monster' and not c.removed and c.healthPercent>0 and c.z==player.z and distance(player,c)<math.min(p.kiteDistance or 3,p.attackRange or 1) then urgent=true;break end end
            end
            if not urgent then
                local coverAction=Hunt.defensiveStep(p,s,w,now,coverTarget)
                if coverAction then
                    local cast=Hunt.clearShot(w,player,coverTarget) and spellAction(p,s,w,now,coverTarget)
                    if cast then if coverAction.kind=='step' then coverAction.spell=cast else return cast end end
                    return coverAction
                end
            else s.cover=nil end
        else
            local living=0;for _,c in ipairs(w.creatures) do if c.kind=='monster' and not c.removed and c.healthPercent>0 and c.z==player.z and distance(player,c)<=8 then living=living+1 end end
            if living<2 then s.cover=nil;s.coverOrigin=nil end
        end
    end
    local lootFirst=p.lootBeforeCombat and p.loot and p.loot.enabled and not s.escape and not s.floorRecovery and not s.transition and not s.recovery and not s.stackMove
    if planningWork then __profilePhase('Hunt.next / loot-first policy') end
    if lootFirst and not owner and not (w.selectedLootReady==false and w.passLootEnabled==false) then
        for _,c in ipairs(s.queue) do
            if lootActionNeeded(p,w,c) and now<c.expires and now>=(c.retryAt or 0) and distance(player,c)<=1 and corpseExists(w,c) and not covered(w,c,true) and accessibleCorpse(corpseTile(w,c),c) then
                if player.walking then
                    if p.rightClickLootWhileMoving and w.passLootEnabled then
                        local moving=passLootAction(p,s,w,now)
                        if moving then return moving end
                    end
                    if c.createdAt and now-c.createdAt<=1000 then
                        local settling=s.lootFirstSettle
                        if not settling or settling.instance~=c.instance then settling={instance=c.instance,untilTime=now+750};s.lootFirstSettle=settling end
                        if now<settling.untilTime then
                            -- Acquire through the keyboard while the current
                            -- step finishes, without starting another approach
                            -- or abandoning the nearby corpse's priority.
                            if w.targetId==0 then
                                for _,v in ipairs(w.creatures) do if Hunt.matches(p,v) and not Hunt.deferred(p,s,w,v,now) and Hunt.clearShot(w,player,v) then
                                    local selection=combatFirst(p,s,w,now)
                                    if selection and selection.combatSelection then return selection end
                                    break
                                end end
                            end
                            return {kind='wait',ms=25,reason='loot first: fresh kill movement settling'}
                        end
                    end
                else
                s.lootFirstSettle=nil
                if (w.corpseInputReadyInMs or 0)>0 then return {kind='wait',ms=math.min(25,w.corpseInputReadyInMs),reason='loot first: input settling'} end
                return {kind='loot',corpse=c,reason='loot killed mob before next target'}
                end
            end
        end
    end
    local urgentLootThreat=false
    if lootFirst and p.experimentalKiting then
        for _,v in ipairs(w.creatures) do if Hunt.matches(p,v) and Hunt.clearShot(w,player,v) and
            distance(player,v)<math.min(p.kiteDistance or 3,p.attackRange or 1) then urgentLootThreat=true;break end end
    end
    if lootFirst and not urgentLootThreat and not owner and w.targetId==0 and not player.walking and
        not (w.selectedLootReady==false and w.passLootEnabled==false) and
        (not s.localPickup or distance(player,s.localPickup.corpse)<=3) then
        local closeProfile={}
        for k,v in pairs(p) do closeProfile[k]=v end
        closeProfile.lootDistance=math.min(3,p.lootDistance or 3);closeProfile.lootBeforeRoute=true
        local pickup=Hunt.lootStep(closeProfile,s,w,now,p.route[s.index],nil,2)
        if pickup and pickup.kind=='step' then pickup.reason='loot first: nearby corpse before next target';return pickup end
    end
    if planningWork then __profilePhase('Hunt.next / combat-first policy') end
    local combat=not (lootFirst and owner) and combatFirst(p,s,w,now)
    if combat then return combat end
    if planningWork then __profilePhase('Hunt.next / active loot and transitions') end
    if owner then
        if w.lootPhase=='AwaitingCancelOpen' or w.lootPhase=='AwaitingCancelClose' then
            return {kind='cancelLoot',corpse=owner,reason='finishing interrupted loot cleanup'}
        end
        local exactGround=corpseExists(w,owner)
        local refreshedGround=not exactGround and w.lootPhase and w.lootPhase~='Idle' and activeLootReplacement(w,owner) or nil
        if distance(player,owner)>1 or (not exactGround and not refreshedGround) or now>=owner.expires or (w.lootAgeMs or 0)>=14000 then
            local why=distance(player,owner)>1 and 'player left adjacency' or
                (not exactGround and not refreshedGround) and 'ground identity missing or ambiguous' or
                now>=owner.expires and 'corpse task expired' or 'transaction exceeded 14 seconds'
            return {kind='cancelLoot',corpse=owner,reason=why..'; player='..cell(player)..'; corpse='..cell(owner)..'; expected='..owner.id..'@'..owner.instance..'; phase='..tostring(w.lootPhase)}
        end
        local urgent=false;local attackable=false
        for _,v in ipairs(w.creatures) do if Hunt.matches(p,v) and Hunt.clearShot(w,player,v) then
            if distance(player,v)<math.min(p.kiteDistance or 3,p.attackRange or 1) then urgent=true end
            if distance(player,v)<=(p.attackRange or 1) then attackable=true end
        end end
        if not urgent or not p.experimentalKiting then
            if player.walking then return {kind='wait',ms=25,reason='active loot: movement settling'} end
            if not lootFirst and w.targetId==0 and attackable and not owner.ownerAttackTried and now-s.lastAttack>=250 then
                owner.ownerAttackTried=true;s.lastAttack=now;return {kind='key',key=p.attackKey or 'SPACE',ms=25}
            end
            if covered(w,owner,true) then return {kind='cancelLoot',corpse=owner,reason='corpse covered during active loot'} end
            if now<(owner.retryAt or 0) or (w.corpseInputReadyInMs or 0)>0 then return {kind='wait',ms=math.max(2,math.min(25,w.lootPollMs or 25)),reason='active loot: container update'} end
            return {kind='loot',corpse=owner}
        end
    end
    if s.floorRecovery and not s.escape then return FloorRecovery.action(p,s,w,now) end
    if s.transition then
        local t=s.transition
        if player.z==t.toZ then
            if math.max(math.abs(player.x-t.from.x),math.abs(player.y-t.from.y))>4 then
                s.transition=nil
                return FloorRecovery.action(p,s,w,now,t.from.z,'unexpected stair displacement from '..cell(t.from))
            end
            if player.walking then
                if now>=t.deadline and now>=(t.settleReportAt or 0) then
                    t.settleReportAt=now+5000
                    return {kind='log',message='Stair floor reached at '..cell(player)..'; movement still settling, keeping session active'}
                end
                return {kind='wait',ms=30,reason='stair landing: waiting for movement settlement'}
            end
            s.transition=nil; s.active=nil; s.focus=nil; s.spellFocusId=nil; s.checks={}; s.corpseHold=nil
            s.checkpoint={x=player.x,y=player.y,z=player.z}
            s.attackAttempts=0; s.travelGoal=nil
            if t.to and cell(player)~=cell(t.to) then
                s.afterStair=t.to; s.progressAt=now; s.lastPosition=cell(player); s.travelAt=nil
                return {kind='log',message='Stair floor confirmed at '..cell(player)..'; walking to recorded point '..cell(t.to)}
            end
            return advance(p,s,player,now)
        end
        if player.z~=t.from.z then
            s.transition=nil
            return FloorRecovery.action(p,s,w,now,t.from.z,'unexpected stair floor (destination was '..t.toZ..')')
        end
        if now>=t.deadline then
            -- Recheck the floor above before every retry: a late landing must
            -- never trigger another stair or teleport input.
            if player.walking then return {kind='wait',ms=100} end
            if cell(player)~=cell(t.from) then
                local back=Hunt.path(w,t.from,0,nil,nil,nil,diagonalWalking(p))
                if not back then back=Hunt.path(w,t.from,0,nil,false,true,diagonalWalking(p)) end
                if back then return {kind='step',key=back} end
                t.deadline=now+1000
                return {kind='wait',ms=100}
            end
            t.attempts=(t.attempts or 1)+1
            if t.attempts>5 then
                t.attempts=0; t.deadline=now+10000
                return {kind='log',message='Stair still blocked at waypoint '..s.index..'; keeping route and retrying after 10 seconds (F9 for manual takeover)'}
            end
            t.deadline=now+(t.from.transition.timeoutMs or 3000)
            s.diagnostics[#s.diagnostics+1]='Retrying stair at waypoint '..s.index..' (attempt '..t.attempts..'/5)'
            return transitionAction(t.from.transition,nil)
        end
        return {kind='wait',ms=100}
    end
    if s.escape then s.cover=nil;s.coverOrigin=nil;return foreignEscapeAction(p,s,w,now,foreign) end
    if player.z~=(s.afterStair or p.route[s.index]).z then
        return FloorRecovery.action(p,s,w,now,(s.afterStair or p.route[s.index]).z)
    end
    if s.forcedStep then
        local forcedGoal=p.route[s.index]
        if not forcedGoal or not forcedGoal.step then s.forcedStep=nil
        elseif cell(player)==cell(s.forcedStep.to) or cell(player)~=cell(s.forcedStep.from) then
            return forcedStepAction(p,s,player,now,forcedGoal)
        end
    end
    if planningWork then __profilePhase('Hunt.next / target evaluation') end
    local target, candidates, ready
    local priority,priorityRank,priorityDistance,priorityPressureCount
    local pressureRadius=p.focusPursuitRange or 3
    local nearbyPressure=0
    local hasPriorityTargets=not s.spellFocusId and now>=(s.priorityRetryAt or 0) and p.priorityTargets and #p.priorityTargets>0
    local priorityCandidates=hasPriorityTargets and {} or nil
    candidates=0
    for _,c in ipairs(w.creatures) do
        if hasPriorityTargets and c.kind=='monster' and not c.removed and c.healthPercent>0 and c.z==player.z and distance(player,c)<=pressureRadius then
            nearbyPressure=nearbyPressure+1
        end
        if c.id==w.targetId then target=c end
        if Hunt.matches(p,c) and not Hunt.deferred(p,s,w,c,now) and Hunt.combatReachable(p,w,c) then
            candidates=candidates+1
            if hasPriorityTargets and Hunt.priorityMatch(p,c) then priorityCandidates[#priorityCandidates+1]=c end
            if distance(player,c)<=(p.attackRange or 1) and Hunt.clearShot(w,player,c) then
                local nearest=not ready or distance(player,c)<distance(player,ready) or distance(player,c)==distance(player,ready) and
                    (c.id==s.acquireCandidate or ready.id~=s.acquireCandidate and c.id<ready.id)
                local stable=not ready or c.id==s.acquireCandidate or ready.id~=s.acquireCandidate and
                    (distance(player,c)<distance(player,ready) or distance(player,c)==distance(player,ready) and c.id<ready.id)
                if w.preciseTargeting and nearest or not w.preciseTargeting and stable then ready=c end
            end
        end
    end
    if priorityCandidates then for _,c in ipairs(priorityCandidates) do
        local pressure=nearbyPressure-(distance(player,c)<=pressureRadius and 1 or 0)
        if pressure>=(p.priorityMinNearby or 0) and pressure<=(p.focusPursuitMaxNearby or 0) then
            local rank=(s.focus and s.focus.priority and s.focus.id==c.id) and 0 or (c.id==w.targetId and 1 or 2)
            local d=distance(player,c)
            if not priority or rank<priorityRank or (rank==priorityRank and (d<priorityDistance or (d==priorityDistance and c.id<priority.id))) then
                priority=c;priorityRank=rank;priorityDistance=d;priorityPressureCount=pressure
            end
        end
    end end
    local overloaded
    local pressureTarget=target
    if s.focus and s.focus.priority and s.defensiveTargetId~=s.focus.id then
        for _,c in ipairs(w.creatures) do if c.id==s.focus.id then pressureTarget=c;break end end
    end
    if pressureTarget and pressureTarget.z==player.z and Hunt.priorityMatch(p,pressureTarget) and s.defensiveTargetId~=pressureTarget.id then
        local _,count=pursuitPressure(p,w,pressureTarget.id)
        if count>(p.focusPursuitMaxNearby or 0) then
            overloaded=pressureTarget;priority=nil
            if s.priorityOverloadedId~=pressureTarget.id then
                s.diagnostics[#s.diagnostics+1]='Priority pressure exceeded: '..count..' other monsters within '..pressureRadius..' tiles; defend nearby and kite back'
            end
            if s.focus and s.focus.id==pressureTarget.id then s.focus=nil;s.retargeting=nil end
            if s.spellFocusId==pressureTarget.id then s.spellFocusId=nil end
        end
    end
    s.priorityOverloadedId=overloaded and overloaded.id or nil
    if s.focus and s.focus.priority and s.defensiveTargetId~=s.focus.id then
        local _,count=pursuitPressure(p,w,s.focus.id)
        if count<(p.priorityMinNearby or 0) then s.focus=nil;s.retargeting=nil end
    end
    -- Finish a reachable nearby threat before resuming an obstructed distant
    -- target. A path to a firing position is not the same as being able to
    -- attack now, especially while kiting away from intervening creatures.
    local defensive
    for _,c in ipairs(w.creatures) do
        if c.id==s.defensiveTargetId and Hunt.matches(p,c) and c.z==player.z and
            distance(player,c)<=math.min(w.preciseTargeting and (p.attackRange or 1) or pressureRadius,p.attackRange or 1) and
            not Hunt.deferred(p,s,w,c,now) and Hunt.clearShot(w,player,c) then defensive=c;break end
    end
    if s.defensiveTargetId and not defensive and s.focus and s.focus.id==s.defensiveTargetId then
        s.focus=nil;s.spellFocusId=nil;s.retargeting=nil
    end
    s.defensiveTargetId=defensive and defensive.id or nil
    if not defensive then s.pressureDefenseId=nil end
    -- An eligible configured priority wins over the ordinary proximity fallback.
    -- Only excess pressure can override it; weapon range alone is not pressure.
    if priority and not overloaded and (not w.preciseTargeting or Hunt.clearShot(w,player,priority)) then
        if defensive and s.focus and s.focus.id==defensive.id then s.focus=nil;s.retargeting=nil end
        defensive=nil;s.defensiveTargetId=nil;s.pressureDefenseId=nil
    end
    if overloaded and not defensive and now>=(s.defenseRetryAt or 0) then
        for _,c in ipairs(w.creatures) do
            if c.id~=overloaded.id and c.z==player.z and Hunt.matches(p,c) and
                distance(player,c)<=math.min(pressureRadius,p.attackRange or 1) and
                not Hunt.deferred(p,s,w,c,now) and Hunt.clearShot(w,player,c) and
                (not defensive or distance(player,c)<distance(player,defensive) or distance(player,c)==distance(player,defensive) and c.id<defensive.id) then defensive=c end
        end
        if defensive then
            s.defensiveTargetId=defensive.id;s.pressureDefenseId=defensive.id
            if s.spellTarget then SpellTargets.cancel(s,now,'nearby defense takes priority') end
        end
    end
    local obstructed=target
    if s.focus then
        for _,c in ipairs(w.creatures) do if c.id==s.focus.id then obstructed=c;break end end
    end
    -- Observe the held monster's current movement before proximity defense.
    -- Otherwise its first step beyond weapon range steals focus before
    -- focusAction can mark it as fleeing and apply the configured allowance.
    local heldPursuit=false
    if s.focus and obstructed and s.focus.id==obstructed.id and obstructed.z==player.z and Hunt.matches(p,obstructed) then
        rememberFocus(p,s,w,now,s.focus,obstructed)
        heldPursuit=focusPursuitAllowed(p,s,w,s.focus,now)
    end
    local wallAlternative=w.preciseTargeting and obstructed and Hunt.matches(p,obstructed) and obstructed.z==player.z and ready and ready.id~=obstructed.id and not Hunt.clearShot(w,player,obstructed)
    if wallAlternative and not s.stackMove and not (s.corpseHold and (now<s.corpseHold.untilTime or player.walking)) and now>=(s.defenseRetryAt or 0) then
        defensive=ready;s.defensiveTargetId=ready.id;priority=nil
        s.focus=nil;s.spellFocusId=nil;s.retargeting=nil
        if s.spellTarget then SpellTargets.cancel(s,now,'selected target is behind a wall; visible target available') end
        s.diagnostics[#s.diagnostics+1]='Blocked target: '..obstructed.name..'; selecting nearest attackable monster '..ready.name
    end
    if not priority and not defensive and not heldPursuit and now>=(s.defenseRetryAt or 0) and obstructed and Hunt.matches(p,obstructed) and obstructed.z==player.z and
        ready and ready.id~=obstructed.id and distance(player,ready)<=pressureRadius and Hunt.combatReachable(p,w,obstructed) and
        distance(player,ready)<distance(player,obstructed) and
        (distance(player,obstructed)>(p.attackRange or 1) or not Hunt.clearShot(w,player,obstructed)) then
        defensive=ready;s.defensiveTargetId=ready.id
        s.diagnostics[#s.diagnostics+1]='Nearby defense: '..ready.name..'; '..obstructed.name..' cannot be attacked from current position'
        s.focus=nil;s.spellFocusId=nil;s.retargeting=nil
    end
    if defensive then priority=defensive;priorityPressureCount=nearbyPressure end
    w._selectionCandidate=ready
    if priority and (not s.focus or not s.focus.priority or s.focus.id~=priority.id) then
        s.focus={id=priority.id,name=priority.name,z=priority.z,priority=true}
        rememberFocus(p,s,w,now,s.focus,priority)
        s.diagnostics[#s.diagnostics+1]='Priority target: '..priority.name..'; '..priorityPressureCount..' other monster(s) within '..pressureRadius..' tiles'
    end
    if overloaded and not defensive then
        if s.corpseHold or s.stackMove then return {kind='wait',ms=25,reason='pressure retreat: input settling'} end
        local retreat=Hunt.kite(p,s,w,now,overloaded)
        return retreat or {kind='wait',ms=40,reason='priority pressure exceeded; no reachable nearby target or safe retreat step'}
    end
    if target and target.healthPercent>0 and not target.removed and not Hunt.matches(p,target) then
        s.active=nil; s.focus=nil; s.spellFocusId=nil; s.retargeting=nil
        s.diagnostics[#s.diagnostics+1]='Selected target outside this profile: '..target.name..' ('..target.kind..'); selection cleared, route continues'
        return {kind='key',key='COMMA',ms=25}
    end
    if target and Hunt.matches(p,target) and not Hunt.deferred(p,s,w,target,now) then
        s.acquireCandidate=nil; s.acquireRetryAt=nil; s.attackAttempts=0
    elseif ready and ready.id~=s.acquireCandidate then
        -- Legacy key cycling keeps a candidate stable. Precise clicks can
        -- choose a newly closer monster, but share their retry/backoff budget
        -- so moving candidates cannot create unbounded selection attempts.
        s.acquireCandidate=ready.id
        if not w.preciseTargeting then s.acquireRetryAt=nil;s.attackAttempts=0 end
    end
    if target or w.targetId==0 then s.missingTarget=nil end
    local rememberedFocus=s.focus
    if not s.focus and SpellTargets.enabled(p) then Hunt.focusAction(p,s,w,now,target,ready) end
    local spellTarget=SpellTargets.plan(p,s,w,now,target,spellAction)
    if spellTarget then return spellTarget end
    local focused=Hunt.focusAction(p,s,w,now,target,ready)
    if focused then return focused end
    if w.targetId~=0 and not target then
        -- The target pointer and the battle list can change in separate client updates.
        if not s.missingTarget then
            s.missingTargetAt=now; s.missingTargetRetries=0; s.missingTargetRetryAt=now+1500; s.missingTargetAcquire=nil
            -- Reuse observed absence for prompt acquisition, but start the
            -- recovery deadline here, after any permitted focus pursuit.
            s.missingTargetObservedAt=rememberedFocus and rememberedFocus.missingAt or now
        end
        s.missingTarget=w.targetId
        if now-s.missingTargetAt>=5000 then
            s.diagnostics[#s.diagnostics+1]='Selected target '..w.targetId..' remained missing; selection cleared and route continues'
            s.missingTargetAt=now; s.missingTargetRetries=0; s.missingTargetRetryAt=now+1000; s.missingTargetAcquire=nil; s.attackAttempts=0
            return {kind='key',key='COMMA',ms=25}
        end
        if ready and now-s.missingTargetObservedAt>=300 and not s.stackMove and
            not (s.corpseHold and (now<s.corpseHold.untilTime or player.walking)) and
            now>=(s.acquireRetryAt or 0) and now-s.lastAttack>=250 then
            if s.attackAttempts<math.min(16,math.max(5,#w.creatures+1)) then
                s.attackAttempts=s.attackAttempts+1; s.lastAttack=now
                if not s.missingTargetAcquire then
                    s.missingTargetAcquire=true
                    s.diagnostics[#s.diagnostics+1]='Target data missing; acquiring a visible monster in attack range'
                end
                return {kind='key',key=p.attackKey or 'SPACE',ms=25}
            end
            s.attackAttempts=0; s.acquireRetryAt=now+(w.preciseTargeting and 100 or 2000)
        end
        if now>=s.missingTargetRetryAt and s.missingTargetRetries<3 then
            s.missingTargetRetries=s.missingTargetRetries+1; s.missingTargetRetryAt=now+1000
            s.diagnostics[#s.diagnostics+1]='Target data temporarily missing; clearing stale selection (attempt '..s.missingTargetRetries..'/3)'
            return {kind='key',key='ESC',ms=20}
        end
        return {kind='wait',ms=50,reason='selected target data missing'}
    end
    s.missingTarget=nil
    if target and not target.removed and target.healthPercent>0 and not Hunt.deferred(p,s,w,target,now) and not Hunt.combatReachable(p,w,target) then
        return deferTarget(p,s,w,target,now)
    end
    if target and Hunt.deferred(p,s,w,target,now) then
        s.active=nil
        if now<(s.wallClearAt or 0) then return {kind='wait',ms=50,reason='clearing unreachable target / retry timer'} end
        if (s.wallClearAttempts or 0)>=3 then
            s.wallClearAttempts=0; s.wallClearAt=now+2000
            s.diagnostics[#s.diagnostics+1]='Deferred target still selected; clearing attack and retrying after 2 seconds'
            return {kind='key',key='COMMA',ms=25}
        end
        s.wallClearAt=now+500; s.wallClearAttempts=(s.wallClearAttempts or 0)+1
        return {kind='key',key=candidates>0 and (p.attackKey or 'SPACE') or 'COMMA',ms=25}
    end
    s.wallClearAttempts=0
    -- A lost target schedules a last-position check, not a claim of death.
    if s.active and (not target or target.id~=s.active.id or target.removed or target.healthPercent<=0) then
        local last=s.active
        local stillAlive=false
        for _,c in ipairs(w.creatures) do if c.id==last.id then last=c; stillAlive=not c.removed and c.healthPercent>0; break end end
        -- Live monsters remain in the independent observer across retargeting.
        local tracked=false
        for _,entry in ipairs(s.pending) do if entry.target.id==last.id then tracked=true; break end end
        if not tracked and not stillAlive then
            if #s.pending>=128 then table.remove(s.pending,1) end
            s.pending[#s.pending+1]={target=last,baseline=s.baseline or {},untilTime=now+120000,waitUntil=not stillAlive and now+2500 or now}
        end
        s.active=nil; s.attackAttempts=0; s.progressAt=now; s.lastPosition=cell(player)
    end
    if planningWork then __profilePhase('Hunt.next / pending corpses and combat') end
    for index=#s.pending,1,-1 do
        local pending=s.pending[index]; local found=pending.attributed or false
        local loaded=corpseTile(w,pending.target)
        if loaded and not pending.loadedUntil then pending.loadedUntil=now+10000 end
        local alive=false
        for _,c in ipairs(w.creatures) do
            if c.id==pending.target.id then
                -- The last snapshot can already say dead/removed while exposing
                -- a newer position than the final living snapshot.
                pending.target=c; alive=not c.removed and c.healthPercent>0
                if alive then pending.waitUntil=now end
                break
            end
        end
        local t=corpseTile(w,pending.target)
        if not found and not alive and t then
            local hasCorpse=false
            for _,i in ipairs(t.items) do if i.corpse or i.knownCorpse then hasCorpse=true; break end end
            local containerCount=0
            for _,i in ipairs(t.items) do if i.corpse or i.container then containerCount=containerCount+1 end end
            local containerIncrease=pending.containerCount~=nil and containerCount>pending.containerCount
            for _,item in ipairs(t.items) do
                local key=identity(item)
                local eligible=(p.loot and p.loot.enabled) or skinEligible(p,item.id,pending.target.name)
                -- Known/native corpses at the last position can be opened
                -- even if already seen. An unknown container must be new. A
                -- larger container stack proves that a fresh body can sit on
                -- an older corpse; do not reject it merely because one corpse
                -- was already present on the tile.
                local previousCount=pending.baseline['count:'..cell(t)..':'..item.id]
                local confirmedCorpse=(item.corpse or item.knownCorpse) and
                    (not containerIncrease or not pending.baseline[key])
                local newContainer=item.container and item.id~=2853 and item.id~=2854 and item.id~=1987 and item.id~=1988 and
                    not pending.baseline[key] and (containerIncrease or not hasCorpse) and
                    (previousCount==nil or itemCount(t,item.id)>previousCount)
                if (item.corpse or item.container) and eligible and (confirmedCorpse or newContainer) then
                    if enqueueCorpse(s,t,item,pending.target.name,now,'last target position',pending.target.lootPriority,specialTarget(pending.target)) then found=true
                    elseif s.handled[key] then
                        -- The independent scan may already have reserved or
                        -- completed this exact corpse. Retire the matching
                        -- death search without adding a duplicate task. Exact
                        -- witnessed names are assigned earlier, but only when
                        -- the strict unique-new-body checks prove ownership.
                        found=true
                        for _,c in ipairs(s.queue) do if identity(c)==key and c.targetName=='' and not pending.baseline[key] then c.targetName=pending.target.name;c.novelMonster=c.novelMonster or specialTarget(pending.target);promoteLootPriority(s,c,pending.target.lootPriority) end end
                    end
                end
            end
            -- Fast creatures can move one tile between the final living and
            -- first dead snapshots. Search only the immediate neighbours and
            -- accept only one unambiguous container that was absent from the
            -- living baseline. This cannot turn an old map container or a
            -- normal dropped backpack into a corpse task.
            if not found then
                local nearby={}
                for dx=-1,1 do for dy=-1,1 do if dx~=0 or dy~=0 then
                    local candidateTile=corpseTile(w,{x=pending.target.x+dx,y=pending.target.y+dy,z=pending.target.z})
                    if candidateTile then
                        for _,item in ipairs(candidateTile.items) do
                            local key=identity(item)
                            if (item.corpse or item.container) and not pending.baseline[key] and not s.handled[key] and
                                (item.corpse or item.knownCorpse or (item.id~=2853 and item.id~=2854 and item.id~=1987 and item.id~=1988)) then
                                nearby[#nearby+1]={tile=candidateTile,item=item}
                            end
                        end
                    end
                end end end
                if #nearby==1 then
                    local candidate=nearby[1]
                    if enqueueCorpse(s,candidate.tile,candidate.item,pending.target.name,now,'near last target position',pending.target.lootPriority,specialTarget(pending.target)) then found=true end
                end
            end
        end
        if not found and not alive and not pending.reported and now>=(pending.waitUntil or pending.untilTime) then
            pending.reported=true
                local ids={}; local t=corpseTile(w,pending.target)
                if t then for _,i in ipairs(t.items) do if #ids<12 then ids[#ids+1]=tostring(i.id) end end end
                s.diagnostics[#s.diagnostics+1]='Last target position checked for '..pending.target.name..' at '..cell(pending.target)..'; tile items: '..(t and table.concat(ids,',') or 'out of view')..(t and '; no corpse yet, bounded background recheck' or '; retained for revisit')
        end
        pending.status=loaded and 'Last target position: bounded corpse check (not a confirmed death)' or 'Last target position outside loaded map; check on revisit'
        if found or alive or now>=pending.untilTime or (loaded and now>=pending.loadedUntil) then
            table.remove(s.pending,index)
        end
    end
    local notice
    -- Keep movement local to the current interaction. The client can process
    -- the use click after SendInput returns; do not immediately walk away.
    local hold=s.corpseHold
    local urgent
    if p.experimentalKiting and not s.recovery then
        local limit=math.min(p.kiteDistance or 3,p.attackRange or 1)
        for _,c in ipairs(w.creatures) do
            if Hunt.matches(p,c) and distance(player,c)<limit and not Hunt.deferred(p,s,w,c,now) and
                (distance(player,c)<=1 or Hunt.clearShot(w,player,c)) and (not urgent or distance(player,c)<distance(player,urgent)) then urgent=c end
        end
        -- Loot input has completed before this policy turn. Defer its pending
        -- skin phase rather than reserving up to 1.2 seconds while approached.
        if urgent and hold and hold.stage=='loot' then s.corpseHold=nil; hold=nil end
    end
    if hold and player.walking then
        s.waitingHold=hold
        hold.walkingSince=hold.walkingSince or now
        if now-hold.walkingSince>=2000 then
            -- Do not turn a stale post-input walking flag into a fatal hunt
            -- stop. Keep the transaction/corpse owned, release this local
            -- hold and let combat or route planning continue until the next
            -- settled snapshot can resume it.
            hold.walkingSince=nil
            hold.corpse.retryAt=math.max(hold.corpse.retryAt or 0,now+3000)
            s.corpseHold=nil; s.waitingHold=nil; s.progressAt=now
            return {kind='log',message='Corpse input movement did not settle; transaction retained and route continues'}
        end
        return {kind='wait',ms=25,reason='movement after corpse input'}
    end
    if hold then hold.walkingSince=nil end
    if hold and (now>=hold.untilTime or distance(player,hold.corpse)>1 or not corpseExists(w,hold.corpse) or (hold.stage=='loot' and covered(w,hold.corpse))) then
        s.corpseHold=nil; hold=nil
    end
    if urgent and not target and not hold then
        -- Acquire while closing threats are present, then keep retreating
        -- between rate-limited attempts instead of waiting for the desired gap.
        if candidates>0 and now>=(s.acquireRetryAt or 0) and now-s.lastAttack>=250 then
            if s.attackAttempts<math.min(16,math.max(5,#w.creatures+1)) then
                s.attackAttempts=s.attackAttempts+1; s.lastAttack=now
                return {kind='key',key=p.attackKey or 'SPACE',ms=25}
            end
            s.attackAttempts=0; s.acquireRetryAt=now+(w.preciseTargeting and 100 or 2000)
        end
        local retreat=Hunt.kite(p,s,w,now,urgent)
        if retreat then return retreat end
    end
    -- Nearby corpse gestures take one turn even if another monster has arrived.
    -- Autoattack continues; distant corpses never pull the player out of combat.
    local postponeCorpse=false
    if p.experimentalKiting and not hold then
        for _,c in ipairs(w.creatures) do if c.kind=='monster' and not c.removed and c.healthPercent>0 and distance(player,c)<math.min(p.kiteDistance or 3,p.attackRange or 1) and not Hunt.deferred(p,s,w,c,now) and Hunt.clearShot(w,player,c) then postponeCorpse=true end end
    end
    local nearby=not postponeCorpse and not s.recovery and not (hold and hold.stage=='skin') and
        (corpseAction(p,s,w,now) or passLootAction(p,s,w,now))
    if target and not target.removed and target.healthPercent>0 then
        if not s.active or s.active.id~=target.id then
            s.combatAt=now; s.damageAt=now; s.lastHP=target.healthPercent; s.baseline=corpseSet(w)
        elseif target.healthPercent<s.lastHP then s.damageAt=now; s.lastHP=target.healthPercent end
        s.active=target; s.progressAt=now; s.travelAt=nil; s.lastPosition=cell(player)
        if now-s.damageAt>20000 or now-s.combatAt>120000 then return deferTarget(p,s,w,target,now,true) end
        local forceFocusedPursuit=focusPursuitAllowed(p,s,w,s.focus,now)
        if forceFocusedPursuit then s.kiting=nil end
        local combatSpell=Hunt.clearShot(w,player,target) and spellAction(p,s,w,now,target)
        local function combatAction(a)
            if combatSpell then
                if a.kind=='step' or a.kind=='loot' or a.kind=='skin' then a.spell=combatSpell
                else return combatSpell end
            end
            return a
        end
        if p.experimentalKiting and not hold and not s.recovery then
            if not forceFocusedPursuit and s.kiting and now-s.kiting.started>120000 then
                return deferTarget(p,s,w,target,now,true)
            end
            -- Cast and advance movement/loot in the same decision. The runner
            -- completes the key before the guarded movement or mouse gesture.
            if not forceFocusedPursuit then
                local retreat=Hunt.kite(p,s,w,now,target)
                if retreat then return combatAction(retreat) end
                -- Selection is verified after immediate retreat, not before it.
                local change=not combatSpell and Hunt.retarget(p,s,w,now,target)
                if change then return change end
                if s.kiting and s.kiting.pressured then
                    return combatAction({kind='wait',ms=50})
                end
            end
        end

        if not hold and not Hunt.clearShot(w,player,target) then
            if player.walking then return {kind='wait',ms=25} end
            local toward=Hunt.firingStep(w,target,p.attackRange or 1,nil,diagonalWalking(p))
            local crossedField=false
            if not toward then toward=Hunt.firingStep(w,target,p.attackRange or 1,true,diagonalWalking(p));crossedField=toward~=nil end
            if toward then
                if not Hunt.safeApproach(p,s,w,toward,now,forceFocusedPursuit) then return {kind='wait',ms=50} end
                return {kind='step',key=toward,reason=crossedField and 'crossing damage field to reach target' or nil}
            end
            return deferTarget(p,s,w,target,now)
        end
        if hold then
            if nearby then return combatAction(nearby) end
            if combatSpell then return combatSpell end
            if notice then return notice end
            return {kind='wait',ms=30,reason=hold.stage..' settling'}
        end
        local weaponRange=p.attackRange or 1
        local followRange=focusFollowRange(p,s,target)
        if followRange and not s.recovery and not s.stackMove then
            local pursuit=w.preciseTargeting and forceFocusedPursuit and s.focus.priority and s.defensiveTargetId~=target.id and
                weaponRange==1 and Hunt.priorityMatch(p,target) and s.focus or nil
            if player.walking and not pursuit then return combatAction({kind='wait',ms=25,reason='focused pursuit: current step finishing'}) end
            -- Focused pursuit uses the same verified walking shortcuts as
            -- routes. It never inherits the separate diagonal-kiting option.
            local approach=Hunt.firingStep(w,target,followRange,nil,diagonalWalking(p),pursuit,now)
            if player.walking and not approach then return combatAction({kind='wait',ms=5,reason='priority approach: rechecking path'}) end
            local crossedField=false
            if not approach then approach=Hunt.firingStep(w,target,followRange,true,diagonalWalking(p));crossedField=approach~=nil end
            if approach and Hunt.safeApproach(p,s,w,approach,now,forceFocusedPursuit) then
                return combatAction({kind='step',key=approach,pursuitId=pursuit and target.id,reason=crossedField and 'following focused target across damage field' or 'following focused target'})
            end
            -- The preferred gap may be inaccessible (for example across a
            -- fence). Keep firing from available range, not a permanent chase.
        end
        if weaponRange>1 and nearby then return combatAction(nearby) end
        if distance(player,target)>(p.attackRange or 1) then
            local approach=Hunt.path(w,target,p.attackRange or 1,nil,nil,nil,diagonalWalking(p))
            local crossedField=false
            if not approach then approach=Hunt.path(w,target,p.attackRange or 1,nil,false,true,diagonalWalking(p));crossedField=approach~=nil end
            if approach then
                if not Hunt.safeApproach(p,s,w,approach,now,forceFocusedPursuit) then return combatAction({kind='wait',ms=50}) end
                return combatAction({kind='step',key=approach,reason=crossedField and 'crossing damage field to reach target' or nil})
            end
            return deferTarget(p,s,w,target,now)
        end
        if nearby then return combatAction(nearby) end
        -- Sharing an adjacent gesture must not start a distant loot detour
        -- on a spell turn or charge combat time to its movement deadline.
        if combatSpell then return combatSpell end
        if not s.recovery and weaponRange>1 and not (s.kiting and s.kiting.pressured) and not postponeCorpse and ((p.loot and p.loot.enabled) or (p.skin and p.skin.enabled)) then
            local pickup=Hunt.lootStep(p,s,w,now,p.route[s.index],target)
            if pickup then return pickup end
        end
        if notice then return notice end
        local idle={kind='wait',ms=40,reason='combat: target still alive'}
        if w.preciseTargeting and not player.walking and not s.spellTarget and not s.lootOwner and
            not s.corpseHold and not s.stackMove and not s.retargeting and not s.kiting and not s.recovery and
            not w.healingBlocksMovement and not w.healingRecoveryPending then
            local deadline=now+40
            local function due(at)
                if at and at>now and at<deadline then deadline=at end
            end
            due(w.sharedCooldownUntil);due(s.nextSpellAt);due(s.lightAt)
            for _,at in pairs(s.spellTimes) do due(at) end
            idle.observeUntil=deadline
        end
        return idle
    end
    -- Select the next monster before a corpse gesture. Never press the attack key
    -- inside a skin key/click pair; the selected monster's autoattack can continue.
    if candidates>0 and now>=(s.acquireRetryAt or 0) then
        if w.preciseTargeting and not ready then
            local approach,approachTarget,bestSteps
            for _,c in ipairs(w.creatures) do if Hunt.matches(p,c) and not Hunt.deferred(p,s,w,c,now) then
                local key,arrived,steps=Hunt.firingStep(w,c,p.attackRange or 1,nil,diagonalWalking(p))
                if not key then key,arrived,steps=Hunt.firingStep(w,c,p.attackRange or 1,true,diagonalWalking(p)) end
                if key and (not bestSteps or (steps or math.huge)<bestSteps) then approach=key;approachTarget=c;bestSteps=steps or math.huge end
            end end
            if approach and not player.walking and Hunt.safeApproach(p,s,w,approach,now) then
                return {kind='step',key=approach,reason='moving to a clear firing position for '..approachTarget.name}
            end
            return {kind='wait',ms=25,reason='no monster attackable from the current tile'}
        end
        s.progressAt=now; s.travelAt=nil; s.lastPosition=cell(player)
        if now-s.lastAttack<250 then return {kind='wait',ms=30,reason='target acquisition cooldown'} end
        if s.attackAttempts>=math.min(16,math.max(5,#w.creatures+1)) then
            s.attackAttempts=0; s.acquireRetryAt=now+(w.preciseTargeting and 100 or 2000)
            return {kind='log',message='No eligible target selected; continuing route and retrying target acquisition in '..(w.preciseTargeting and '100 ms' or '2 seconds')}
        end
        s.attackAttempts=s.attackAttempts+1; s.lastAttack=now
        return {kind='key',key=p.attackKey or 'SPACE',ms=25}
    end
    if planningWork then __profilePhase('Hunt.next / route decision') end
    s.kiting=nil; s.retargeting=nil
    if nearby then return nearby end
    if notice then return notice end
    if hold then
        s.progressAt=now; s.travelAt=nil; s.lastPosition=cell(player)
        return {kind='wait',ms=30,reason=hold.stage..' settling'}
    end
    local cast=spellAction(p,s,w,now,nil)
    if cast then return cast end
    if s.restUntil then
        if cell(player)~=cell(p.route[1]) then
            s.returning=true; s.restUntil=nil
        elseif now<s.restUntil then return {kind='wait',ms=50,reason='configured round delay'}
        else
            s.restUntil=nil; s.round=s.round+1; s.index=1
            return {kind='log',message='Starting round '..s.round..' / '..(p.rounds or 1)}
        end
    end
    s.attackAttempts=0
    if Hunt.flexibleRoutePassed(p,s,w) then return advance(p,s,player,now) end
    local goal, range=s.recovery or s.afterStair or p.route[s.index],0
    local routePass=s.lootRoutePass
    if routePass and routePass.round==s.round and routePass.positions[s.index] and not p.route[s.index].step and not s.returning and not s.transition and not s.recovery and not s.afterStair then
        return advance(p,s,routePass.positions[s.index],now)
    end
    local visited=p.experimentalAdaptive and AdaptiveHunt.passed(p,s)
    if visited then s.passedWaypoint=nil;return advance(p,s,visited,now) end
    local passed=s.passedWaypoint
    if passed and passed.index==s.index and passed.round==s.round and not s.returning and not s.recovery and not s.afterStair then
        s.passedWaypoint=nil
        return advance(p,s,passed.position,now)
    end
    -- Corpses never choose a walking direction. Only reserve settlement at an
    -- already adjacent corpse; otherwise leave it pending for a later pass.
    if not s.recovery and ((p.skin and p.skin.enabled) or (p.loot and p.loot.enabled)) and #s.queue>0 then
        local nearest
        local priorityWaiting=priorityLootTask(p,s,w,now)
        for _,c in ipairs(s.queue) do
            if (not priorityWaiting or c==priorityWaiting) and Hunt.corpseWorkReady(p,w,c) and c.z==player.z and now<c.expires and now>=(c.retryAt or 0) and corpseExists(w,c) and distance(player,c)==1 and
                (not covered(w,c) or cell(player)==cell(c)) and
                (not nearest or c.lootPriority and not c.looted and not (nearest.lootPriority and not nearest.looted) or
                    (c.lootPriority and not c.looted)==(nearest.lootPriority and not nearest.looted) and distance(player,c)<distance(player,nearest)) then nearest=c end
        end
        if nearest then goal=nearest; range=1 end
    end
    if range==0 and not s.recovery and ((p.loot and p.loot.enabled) or (p.skin and p.skin.enabled)) then
        local pickup=Hunt.lootStep(p,s,w,now,goal)
        if pickup then return pickup end
    end
    -- Available loot already had priority above. A blocked, unavailable or
    -- cooling-down task stays queued, but cannot hold route movement here.
    -- Adjacent settlement and an owned container still use their own guards.
    local travelGoal=(s.recovery and 'recovery:' or range==1 and 'corpse:' or 'waypoint:'..s.index..':')..cell(goal)
    if s.travelGoal~=travelGoal or not s.travelAt then
        s.travelGoal=travelGoal; s.travelAt=now; s.progressAt=now; s.lastPosition=cell(player)
    end
    if s.routeRetryAt then
        local retry=s.blockedRoute
        local changed=retry and (retry.origin~=cell(player) or retry.goal~=travelGoal or
            retry.revision~=s.terrainGraph.updates)
        if not changed and now<s.routeRetryAt then return {kind='wait',ms=100,reason='route obstruction cooldown; combat and map changes remain active'} end
        if changed then s.routeBlockCount=nil;s.progressAt=now end
        s.routeRetryAt=nil
        s.blockedRoute=nil
    end
    local navigationWorld=w
    if (range==0 or not corpseTile(w,goal)) and s.terrain then
        navigationWorld={player=player,creatures=w.creatures,tiles=s.terrainList,
            _terrainGraph=s.terrainGraph,_pathBlocked=w._pathBlocked,_cacheRoute=range==0}
    end
    local key, arrived, cleanSteps=Hunt.path(navigationWorld,goal,range,nil,range==0,nil,diagonalWalking(p))
    local passableShortcut=false
    if not arrived and range==0 and (not key or (p.passableShortcuts~=false and canShorten(p,player,goal,cleanSteps))) and hasAdditionalStepableTiles(navigationWorld) then
        local objectKey,objectArrived,objectSteps=Hunt.path(navigationWorld,goal,range,nil,true,true,diagonalWalking(p))
        -- Client flag notWalkable remains a hard wall. stepable-only tiles use
        -- the separate notPathable flag and are accepted only when they form a
        -- genuinely shorter complete path. Equal routes keep clean terrain.
        if objectArrived or (objectKey and (not key or ((p.passableShortcuts~=false) and objectSteps and cleanSteps and objectSteps<cleanSteps))) then
            key,arrived=objectKey,objectArrived
            passableShortcut=objectKey~=nil and objectSteps~=nil and (cleanSteps==nil or objectSteps<cleanSteps)
        end
    end
    -- Seeing a distant goal once does not prove that the remembered tiles
    -- connect to it. When both complete searches fail, use only currently
    -- visible clean ground to get a better view. Never count this as arrival.
    if not key and not arrived and range==0 and not s.recovery and not s.afterStair and
        not goal.transition and not goal.step and goal.z==player.z and not corpseTile(w,goal) and
        navigationWorld~=w and s.terrain[cell(goal)] then
        -- With exploration off an off-screen goal yields a partial path
        -- only to a reachable tile strictly closer than the player's tile.
        key=Hunt.path(w,goal,0,nil,false,false,false)
        if key and now>=(s.approachReportAt or 0) then
            s.approachReportAt=now+5000
            s.diagnostics[#s.diagnostics+1]='No complete remembered path; approaching waypoint '..s.index..
                ' via visible terrain from '..cell(player)..' toward '..cell(goal)
        end
    end
    if arrived then
        s.progressAt=now; s.lastPosition=cell(player)
        s.blockedRoute=nil;s.missingRouteGoal=nil
        s.routeRetryAt=nil; s.routeBlockCount=nil; s.routeBlockReportAt=nil
        if s.recovery then
            if player.walking then return {kind='wait',ms=25} end
            s.recovery=nil; s.travelAt=nil; s.travelGoal=nil
            -- Reattempt the same waypoint, not the checkpoint's stair action.
            return {kind='log',message='Checkpoint reached; retrying waypoint '..s.index}
        end
        if range==1 then
            -- Position updates arrive before the step animation finishes. Keep
            -- this destination while settling; backoff here would switch to the
            -- route and immediately walk away from the corpse again.
            if player.walking then
                s.waitingCorpse=goal
                goal.settlingAt=goal.settlingAt or now
                if now-goal.settlingAt>=2000 then
                    -- A corpse approach can outlive the client animation or
                    -- lose its acknowledgement during combat. Retain the
                    -- corpse with a bounded retry and release the route; a
                    -- single stalled pickup must never terminate the hunt.
                    goal.settlingAt=nil; goal.retryAt=now+3000
                    s.waitingCorpse=nil; s.travelAt=nil; s.travelGoal=nil; s.progressAt=now
                    return {kind='log',message='Corpse movement did not settle; task retained and route continues'}
                end
                return {kind='wait',ms=25,reason='step settling beside corpse'}
            end
            goal.settlingAt=nil
            if cell(player)==cell(goal) then
                for _,d in ipairs({{0,-1},{1,0},{0,1},{-1,0}}) do
                    local away=Hunt.path(w,{x=player.x+d[1],y=player.y+d[2],z=player.z},0)
                    if away then return {kind='step',key=away} end
                end
            end
            -- A gesture gate can defer the first settled observation. Keep
            -- the arrival local for a few fresh decisions rather than applying
            -- a short retry that immediately walks back toward the waypoint.
            s.waitingCorpse=goal;goal.gestureWaitAt=goal.gestureWaitAt or now
            if now-goal.gestureWaitAt<250 then
                return {kind='wait',ms=25,reason='loot approach: awaiting safe adjacent interaction'}
            end
            goal.gestureWaitAt=nil;goal.retryAt=now+5000;goal.routeDeferUntil=goal.retryAt
            goal.debugReason='adjacent interaction unavailable; approach deferred'
            if s.localPickup and s.localPickup.corpse==goal then s.localPickup=nil end
            s.waitingCorpse=nil
            return {kind='log',message='Adjacent corpse interaction unavailable; task retained for a later pass at '..cell(goal)}
        end
        if s.returning then
            if awaitingCorpse(p,s,w,now) and ((p.skin and p.skin.enabled) or (p.loot and p.loot.enabled)) then return {kind='wait',ms=30,reason='corpse evidence before finishing round'} end
            if player.walking then return {kind='wait',ms=30} end
            s.returning=nil
            if s.round>=(p.rounds or 1) then return {kind='done',message='All '..s.round..' rounds finished at the first waypoint'} end
            s.restUntil=now+(p.roundDelayMs or 0)
            return {kind='log',message='Back at first waypoint; waiting '..((p.roundDelayMs or 0)/1000)..' seconds before round '..(s.round+1)}
        end
        if awaitingCorpse(p,s,w,now) and ((p.skin and p.skin.enabled) or (p.loot and p.loot.enabled)) and
            (goal.transition or goal.step or (s.index==#p.route and s.round==(p.rounds or 1))) then
            return {kind='wait',ms=50,reason='corpse evidence before transition or route end'}
        end
        if goal.transition then
            if player.walking then return {kind='wait',ms=25} end
            local t=goal.transition
            s.transition={from=goal,to=t.to,toZ=t.to and t.to.z or t.toZ,deadline=now+(t.timeoutMs or 3000)}
            return transitionAction(t,nil)
        end
        if goal.step then return forcedStepAction(p,s,player,now,goal) end
        return advance(p,s,player,now)
    end
    if not s.lastPosition or s.lastPosition~=cell(player) then s.progressAt=now; s.lastPosition=cell(player) end
    -- A newly available step must get a chance before checkpoint recovery.
    -- Repeated unacknowledged movement still uses the normal stall timer.
    if key and s.missingRouteGoal==travelGoal then s.progressAt=now end
    s.missingRouteGoal=not key and travelGoal or nil
    s.navigating=true
    local destination='waypoint '..s.index..' ('..cell(goal)..') from '..cell(player)
    if now-(s.travelAt or now)>60000 then
        -- A route obstruction is not a session-fatal condition. The map window
        -- may be disconnected temporarily by a creature, field or closed choke
        -- point. Keep the exact waypoint (especially stair transitions), let
        -- combat and healing run on every decision, and replan from fresh data.
        s.travelAt=now; s.progressAt=now; s.recovery=nil; s.recoveryTried=nil
        s.routeRetryAt=now+(range==1 and 5000 or 2000)
        return {kind='log',message=(range==1 and 'Corpse route' or 'Route')..' unavailable for 60 seconds; task retained and retrying without stopping: '..destination}
    end
    if range==1 and not key then
        goal.retryAt=now+1500; s.progressAt=now
        return {kind='wait',ms=25}
    end
    if now-s.progressAt>5000 then
        if range==1 then goal.retryAt=now+1500; s.progressAt=now; return {kind='log',message='Corpse approach deferred; retained for retry'} end
        if not s.recovery and not s.recoveryTried and s.checkpoint and s.checkpoint.z==player.z and cell(s.checkpoint)~=cell(player) then
            s.recovery={x=s.checkpoint.x,y=s.checkpoint.y,z=s.checkpoint.z}
            s.recoveryTried=true; s.travelAt=nil; s.travelGoal=nil; s.progressAt=now
            return {kind='log',message='Route blocked; returning to last reached checkpoint '..cell(s.checkpoint)..' before retrying waypoint '..s.index}
        end
        local reason='movement input did not change position'
        if not key then
            local goalTile=corpseTile(w,goal)
            local remembered=s.terrain and s.terrain[cell(goal)]
            reason=not goalTile and ('destination outside current view; '..(not remembered and 'not yet observed' or
                remembered.walkable and 'remembered walkable but no connected path' or 'remembered blocked')) or
                (not goalTile.walkable and 'destination tile is blocked' or 'path blocked by terrain or occupied tiles')
            if goalTile and not goalTile.walkable then
                local ids={}; for _,item in ipairs(goalTile.items) do ids[#ids+1]=tostring(item.id) end
                reason=reason..' (items '..table.concat(ids,',')..')'
            end
        end
        local wasRecovery=s.recovery~=nil
        if wasRecovery then s.recovery=nil;s.travelGoal=nil end
        s.routeBlockCount=(s.routeBlockCount or 0)+1
        local delay=math.min(5000,500+s.routeBlockCount*500)
        s.routeRetryAt=now+delay;s.progressAt=now
        s.blockedRoute={origin=cell(player),goal=travelGoal,revision=s.terrainGraph.updates}
        local message=(wasRecovery and 'Checkpoint recovery currently blocked; retrying original ' or
            s.recoveryTried and 'Route retry still blocked; retaining ' or 'Route currently blocked; retaining ')..destination..'; '..reason..'; retry in '..delay..' ms'
        if now>=(s.routeBlockReportAt or 0) then
            s.routeBlockReportAt=now+15000
            return {kind='log',message=message}
        end
        return {kind='wait',ms=100,reason='route remains blocked; retained waypoint retry'}
    end
    if not key then return {kind='wait',ms=200,reason='route path unavailable; awaiting retry'} end
    s.routeBlockCount=nil; s.routeBlockReportAt=nil
    return {kind='step',key=key,reason=passableShortcut and 'shorter physically passable object route' or nil}
end
local function applyMovementFeedback(s,w,now)
    s.failedMoves=s.failedMoves or {}
    w._pathBlocked={}
    local failure=w.failedStep
    local notice=nil
    if failure and failure.sequence~=s.failedStepSequence then
        s.failedStepSequence=failure.sequence
        -- A full native settlement timeout is already proof that the sent
        -- step did not get acknowledged. It may leave the client walking
        -- flag stale, so do not wait forever for that flag to clear before
        -- quarantining the failed destination. Ordinary pre-input guards
        -- still require a settled player.
        local timedOut=failure.timeout==true
        if cell(w.player)==cell(failure) and (not w.player.walking or timedOut) and not w.healingBlocksMovement then
            local direction={UP={0,-1},RIGHT={1,0},DOWN={0,1},LEFT={-1,0},UP_LEFT={-1,-1},UP_RIGHT={1,-1},DOWN_LEFT={-1,1},DOWN_RIGHT={1,1}}
            local delta=direction[failure.key]
            if delta then
                local x,y=failure.x+delta[1],failure.y+delta[2]
                local key=x..':'..y..':'..failure.z
                local old=s.failedMoves[key]
                local repeated=old and old.origin==cell(failure) and now-old.at<=2000
                -- A completed input with no position change is reliable
                -- evidence that the destination is currently unusable. Block
                -- it immediately so a field/object cannot make the planner
                -- alternate between the same two directions. Repeated
                -- failures receive a longer quarantine before retrying.
                s.failedMoves[key]={origin=cell(failure),at=now,expires=now+(repeated and 6000 or 3000),untilTime=now+(repeated and 4000 or 1500)}
                notice=(repeated and 'Movement unconfirmed twice toward ' or 'Movement unconfirmed toward ')..key..'; trying another path for '..(repeated and '4' or '1.5')..' seconds'
            end
        end
    end
    local restored={}
    for key,entry in pairs(s.failedMoves) do
        if now>=entry.expires or key==cell(w.player) then s.failedMoves[key]=nil
        elseif now<entry.untilTime then
            -- Apply only to planning; keep the real map flags and remembered
            -- terrain intact when returning the decision / debug snapshot.
            for _,tile in ipairs({w._tileLookup[key] or false,s.terrain[key] or false}) do
                if tile then
                    w._pathBlocked[tile.x+tile.y*65536]=true
                    restored[#restored+1]={tile=tile,walkable=tile.walkable,stepable=tile.stepable}
                    tile.walkable=false;tile.stepable=false
                end
            end
        end
    end
    return restored,notice
end
function Hunt.waitStatus(s,w,action,now)
    local reason=action.reason or (action.kind=='wait' and 'planner wait') or
        (action.kind=='loot' and action.corpse and action.corpse.lootPending and 'selected-item container transaction')
    if not reason then s.waitStatus=nil;return end
    action.reason=reason
    -- Show expected combat/round rests on the map without periodic log noise.
    if reason=='combat: target still alive' or reason=='configured round delay' then s.waitStatus=nil;return end
    local key=reason..':'..cell(w.player)..':'..s.index
    if not s.waitStatus or s.waitStatus.key~=key then s.waitStatus={key=key,since=now,reportAt=now+1000} end
    if now>=s.waitStatus.reportAt then
        s.diagnostics=s.diagnostics or {}
        s.diagnostics[#s.diagnostics+1]='Hunt waiting: '..reason..'; '..math.floor(now-s.waitStatus.since)..' ms at '..cell(w.player)..'; waypoint '..s.index
        s.waitStatus.reportAt=now+5000
    end
end
-- Count observed tile changes, never requested keys. Repeated short circuits
-- otherwise keep the ordinary no-position-change watchdog alive. Three
-- identical laps are required; a normal detour or one retraced edge is valid.
function Hunt.guardNavigationLoop(p,s,w,now,action)
    if w.targetId~=0 or visibleLivingMonster(w) or s.escape or s.transition or s.floorRecovery or action.stairs or action.explicitRouteDiagonal then
        s.navigationLoop=nil;return action
    end
    if action.kind~='step' then return action end
    local context=s.round..':'..s.index..':'..w.player.z
    local history=s.navigationLoop
    if not history or history.context~=context or now-history.at>5000 then
        history={context=context,positions={},at=now};s.navigationLoop=history
    end
    local positions=history.positions;local current=cell(w.player)
    if positions[#positions]~=current then
        positions[#positions+1]=current;history.at=now
        if #positions>18 then table.remove(positions,1) end
    end
    local count=#positions;local period
    for length=2,6 do
        if count>=length*3 then
            local repeated=true
            for offset=0,length*2-1 do
                if positions[count-offset]~=positions[count-offset-length] then repeated=false;break end
            end
            if repeated then period=length;break end
        end
    end
    if not period then return action end
    local delta=({UP={0,-1},RIGHT={1,0},DOWN={0,1},LEFT={-1,0},UP_LEFT={-1,-1},UP_RIGHT={1,-1},DOWN_LEFT={-1,1},DOWN_RIGHT={1,1}})[action.key]
    local destination=delta and {x=w.player.x+delta[1],y=w.player.y+delta[2],z=w.player.z}
    -- A newly available exit already breaks the loop; keep that decision.
    if not destination or cell(destination)~=positions[count-period+1] then s.navigationLoop=nil;return action end
    local corpse=action.corpse or s.localPickup and s.localPickup.corpse
    if corpse then
        corpse.retryAt=now+5000;corpse.routeDeferUntil=corpse.retryAt
        corpse.debugReason='repeated movement loop; approach deferred'
        s.localPickup=nil
    end
    local goal=s.recovery or s.afterStair or p.route[s.index]
    if destination then
        -- Never quarantine the recorded stair entry/destination itself.
        if not goal or cell(destination)~=cell(goal) then
            s.failedMoves=s.failedMoves or {}
            s.failedMoves[cell(destination)]={origin=current,at=now,expires=now+3000,untilTime=now+1500}
        end
    end
    s.navigationLoop=nil;s.navigating=false
    local cycle={};for index=count-period+1,count do cycle[#cycle+1]=positions[index] end
    s.diagnostics[#s.diagnostics+1]='Navigation loop: '..table.concat(cycle,' -> ')..' -> '..cycle[1]..'; waypoint '..s.index..
        ' at '..(goal and cell(goal) or 'unknown')..(corpse and '; corpse approach deferred for 5 seconds' or '; replanning without the repeated step')
    return {kind='wait',ms=25,reason='navigation loop interrupted; retaining recorded waypoint',spell=action.spell}
end
function Hunt.next(p,s,w,now)
    local profiling=__profiling and __profilePlanBegin and __profilePlanEnd and __profilePhase
    planningWork=nil
    if profiling then
        planningWork={paths=0,reachable=0,builds=0,shots=0,traces=0,approaches=0,historyEntries=-1}
        __profilePlanBegin(#w.tiles,#w.creatures,#s.queue,#s.pending,#s.checks,s.terrainCount or 0)
        __profilePhase('Hunt.next / terrain preparation')
    end
    w._selectionCandidate=nil
    TerrainSafety.prepare(w)
    -- Remember terrain only, never cached creatures or corpse identities. Fresh
    -- snapshots overwrite visible cells and the native step gate rechecks input.
    if not s.terrain or s.terrainFloor~=w.player.z or s.terrainCount>4096 then
        s.terrain={}; s.terrainList={}; s.terrainCount=0; s.terrainFloor=w.player.z
        s.terrainGraph=nil
    end
    local terrainGraph=ensureTerrainGraph(s)
    w._tileLookup={}; w._shotChecks={}; w._reachable=nil; w._reachableFields=nil
    for _,tile in ipairs(w.tiles) do
        local k=cell(tile)
        w._tileLookup[k]=tile
        local remembered=s.terrain[k]
        if not remembered then
            remembered={x=tile.x,y=tile.y,z=tile.z}; s.terrain[k]=remembered
            s.terrainList[#s.terrainList+1]=remembered; s.terrainCount=s.terrainCount+1
        end
        remembered.walkable=tile.walkable
        remembered.stepable=tile.stepable
        remembered.emergencyOnly=tile.emergencyOnly
        remembered.emergencyStepable=tile.emergencyStepable
        updateTerrainGraph(terrainGraph,tile)
    end
    -- A fresh hunt may be started from anywhere in the spawn. Resolve its
    -- first destination once, using the nearest waypoint on the current
    -- floor. Pause/resume keeps its existing index and never re-resolves it.
    if profiling then __profilePhase('Hunt.next / route bookkeeping') end
    resolveInitialWaypoint(p,s,w,now)
    -- Only time spent navigating counts toward route-stall deadlines.
    -- Corpse gestures, spell inputs and intentional rests can leave position unchanged.
    if s.localPickup and s.lastPlanAt and not s.pickupNavigating then
        -- A pickup interrupted by combat/healing must not return with an
        -- already expired movement budget and then block strict loot for 5 s.
        s.localPickup.started=s.localPickup.started+math.max(0,now-s.lastPlanAt)
    end
    if s.lastPlanAt and not s.navigating then
        local paused=math.max(0,now-s.lastPlanAt)
        if s.progressAt then s.progressAt=s.progressAt+paused end
        if s.travelAt then s.travelAt=s.travelAt+paused end
    end
    s.lastPlanAt=now; s.navigating=false
    local previousWait=s.waitingCorpse
    local previousHold=s.waitingHold
    s.waitingCorpse=nil
    s.waitingHold=nil
    -- Observe before target clearing / transition waits can return early.
    if profiling then __profilePhase('Hunt.next / creature and corpse tracking') end
    trackMonsters(p,s,w,now)
    if p.experimentalAdaptive then AdaptiveHunt.observe(p,s,w,now);AdaptiveHunt.observeRoute(p,s,w) end
    -- Remember consecutive ordinary points actually passed during a detour.
    -- No geometric shortcut over unvisited points, stairs, teleports or the end.
    if profiling then __profilePhase('Hunt.next / movement feedback and route progress') end
    if s.transition or s.forcedStep or s.returning or s.recovery or s.afterStair or s.restUntil then s.lootRoutePass=nil
    elseif w.targetId~=0 or s.localPickup or s.lootDetouring then
        local pass=s.lootRoutePass
        if not pass or pass.round~=s.round or pass.last<s.index-1 then
            pass={round=s.round,last=s.index-1,positions={}};s.lootRoutePass=pass
        end
        local i=math.max(s.index,pass.last+1);local point=p.route[i]
        if i<#p.route and point and not point.transition and not point.step and distance(w.player,point)<=1 then
            local t=corpseTile(w,point)
            if t and t.walkable and Hunt.clearShot(w,w.player,point) then
                pass.last=i;pass.positions[i]={x=w.player.x,y=w.player.y,z=w.player.z}
            end
        end
    end
    local point=p.route[s.index]
    if point and s.index<#p.route and not point.transition and not point.step and not s.transition and not s.returning and not s.recovery and not s.afterStair and
        (w.targetId~=0 or s.localPickup) and distance(w.player,point)<=1 then
        local t=corpseTile(w,point)
        if t and t.walkable and Hunt.clearShot(w,w.player,point) then
            s.passedWaypoint={index=s.index,round=s.round,position={x=w.player.x,y=w.player.y,z=w.player.z}}
        end
    end
    local restore,moveNotice=applyMovementFeedback(s,w,now)
    if profiling then __profilePhase('Hunt.next / action selection') end
    local action=nextAction(p,s,w,now)
    if profiling then __profilePhase('Hunt.next / greeting and spell rules') end
    -- Greetings are intentionally lowest priority: wait until the scene is
    -- clear and no transaction, retreat, healing or movement is active. The
    -- visible-player timer is separate from the persisted daily name claim.
    local greeting=visiblePlayerGreeting(p,s,w,now)
    if greeting and not action.protectiveHold and not s.escape and not s.transition and not s.floorRecovery and not s.lootOwner and
        not s.corpseHold and not s.stackMove and not w.healingBlocksMovement and not w.healingBlocksSpells and
        w.targetId==0 and not visibleLivingMonster(w) and not w.player.walking and
        (action.kind=='wait' or action.kind=='step' or action.kind=='log' or action.kind=='spell') then
        s.greetingSeen[string.lower(greeting)].attempted=true
        action={kind='greet',name=greeting,reason='Spieler '..greeting..' drei Sekunden sichtbar'}
    end
    if s.spellTarget and (s.escape or s.transition or s.floorRecovery or action.kind=='stop' or action.kind=='done' or w.healingBlocksSpells or w.reserveRune) then
        SpellTargets.cancel(s,now,'healing, retreat or route transition has priority')
    end
    -- An owned container returns early from nextAction. A due spell can share
    -- that turn without replacing the loot action or extending its retry timer.
    -- The runner serializes the key and complete mouse gesture; no reentrancy.
    if (action.kind=='loot' or action.kind=='skin' or action.kind=='wait' or w.preciseTargeting and
        (action.kind=='step' or action.combatSelection or action.kind=='cancelLoot' and action.combatPriority)) and
        not s.escape and not s.transition and not s.floorRecovery and not s.spellTarget and not w.healingBlocksMovement and
        w.player.maxHealth>0 and w.player.health/w.player.maxHealth*100>=(p.minHealthPercent or 40) and
        not (w.lootPhase and string.sub(w.lootPhase,1,14)=='AwaitingCancel') then
        local target
        for _,v in ipairs(w.creatures) do if v.id==w.targetId then target=v;break end end
        if target then action.spell=spellAction(p,s,w,now,target) end
    end
    if action.kind=='skin' and action.corpse then
        local learned=p.learnedCorpses and p.learnedCorpses[action.corpse.id]
        action.skinKey=learned and learned.tool~='' and learned.tool or nil
        local t=corpseTile(w,action.corpse)
        if t then
            action.skinBefore={}
            for _,i in ipairs(t.items) do if i.corpse or i.container then action.skinBefore[identity(i)]=true end end
            if t.items[1] and not t.items[1].corpse and not t.items[1].container then action.skinGround=identity(t.items[1]) end
        end
    end
    if profiling then __profilePhase('Hunt.next / safety and navigation guards') end
    action=TerrainSafety.guard(w,action)
    action=Hunt.guardNavigationLoop(p,s,w,now,action)
    s.lootDetouring=action.kind=='step' and (action.lootDetour or action.corpse~=nil)
    s.pickupNavigating=action.kind=='step' and s.localPickup~=nil and action.corpse==s.localPickup.corpse
    for _,entry in ipairs(restore) do entry.tile.walkable=entry.walkable;entry.tile.stepable=entry.stepable end
    if moveNotice then s.diagnostics[#s.diagnostics+1]=moveNotice end
    if profiling then __profilePhase('Hunt.next / pending loot and wait diagnostics') end
    explainPendingLoot(p,s,w,now,action)
    Hunt.waitStatus(s,w,action,now)
    -- Only consecutive waits for this corpse count. Combat, healing, another
    -- corpse, or a route step ends the previous settlement episode.
    if previousWait and previousWait~=s.waitingCorpse then previousWait.settlingAt=nil;previousWait.gestureWaitAt=nil end
    if previousHold and previousHold~=s.waitingHold then previousHold.walkingSince=nil end
    if profiling then __profilePhase('Hunt.next / target finalization and cleanup') end
    if w.preciseTargeting and p.view and action.kind=='key' and action.key==(p.attackKey or 'SPACE') and not action.selectTarget then
        local wantedId=s.spellTarget and s.spellTarget.id or s.focus and s.focus.id
        local chosen=w._selectionCandidate
        if not chosen then for _,c in ipairs(w.creatures) do
            if Hunt.matches(p,c) and not Hunt.deferred(p,s,w,c,now) and distance(w.player,c)<=(p.attackRange or 1) and Hunt.clearShot(w,w.player,c) and
                (not chosen or distance(w.player,c)<distance(w.player,chosen) or distance(w.player,c)==distance(w.player,chosen) and c.id<chosen.id) then chosen=c end
        end end
        if wantedId then for _,c in ipairs(w.creatures) do if c.id==wantedId and Hunt.matches(p,c) and Hunt.clearShot(w,w.player,c) then chosen=c;break end end end
        if chosen and Hunt.clearShot(w,w.player,chosen) then action.selectTarget=chosen;action.targetId=chosen.id
        else action={kind='wait',ms=25,reason='selection deferred until a clear firing position is available'} end
    end
    if s.preciseSelection and w.targetId==s.preciseSelection.id then
        s.diagnostics[#s.diagnostics+1]='Exact target confirmed: '..s.preciseSelection.name..' ('..s.preciseSelection.id..')'
        s.preciseSelection=nil
    end
    -- Movement intent is diagnostic metadata, not a reason to enter the
    -- wait watchdog or change pending-corpse scheduling above.
    if action.kind=='step' and not action.reason and not action.intent then
        if action.stairs then action.intent='recorded floor transition: waypoint '..s.index
        elseif action.explicitRouteDiagonal then action.intent='recorded diagonal: waypoint '..s.index
        elseif s.escape then action.intent=(s.escape.cause=='portal' and 'portal escape' or 'foreign-monster escape')..': waypoint '..s.index
        elseif action.corpse then action.intent='loot approach: '..cell(action.corpse)
        elseif s.floorRecovery then action.intent='floor recovery: waypoint '..s.index
        elseif s.recovery then action.intent='checkpoint recovery: waypoint '..s.index
        elseif w.targetId~=0 or visibleLivingMonster(w) then action.intent='combat movement: waypoint '..s.index
        else
            action.intent='route: waypoint '..s.index
            action.clearRoute=not action.lootDetour and not s.lootOwner and not s.corpseHold and not s.stackMove
        end
    end
    w._selectionCandidate=nil;w._tileLookup=nil; w._shotChecks=nil; w._reachable=nil; w._reachableFields=nil;w._pathBlocked=nil
    if profiling then
        __profilePlanEnd(action.kind,action.reason or action.intent or '',planningWork.paths,planningWork.reachable,planningWork.builds,planningWork.shots,planningWork.traces,planningWork.approaches,planningWork.historyEntries,#(s.completedCorpses or {}))
    end
    planningWork=nil
    return action
end
function Hunt.resume(p,s,w,now)
    local old={checks=s.checks,index=s.index,round=s.round,returning=s.returning,restUntil=s.restUntil,
        afterStair=s.afterStair,transition=s.transition,forcedStep=s.forcedStep,spellTimes=s.spellTimes,lightAt=s.lightAt,nextSpellAt=s.nextSpellAt,checkpoint=s.checkpoint,
        queue=s.queue,handled=s.handled,debugHistory=s.debugHistory,stackMove=s.stackMove,completedCorpses=s.completedCorpses,
        corpseMemory=s.corpseMemory,corpseTick=s.corpseTick,corpsePruneAt=s.corpsePruneAt,learning=s.learning,lootRoutePass=s.lootRoutePass,lootOwner=s.lootOwner,escape=s.escape,portalCooldownUntil=s.portalCooldownUntil,portalMarker=s.portalMarker,routeStartResolved=s.routeStartResolved,greetingSeen=s.greetingSeen,
        terrain=s.terrain,terrainList=s.terrainList,terrainCount=s.terrainCount,terrainFloor=s.terrainFloor,terrainGraph=s.terrainGraph,terrainGraphBuilds=s.terrainGraphBuilds}
    local fresh=Hunt.session()
    for key in pairs(s) do s[key]=nil end
    for key,value in pairs(fresh) do s[key]=value end
    -- Retain only learned geometry across a same-floor pause. Dynamic
    -- occupancy, failed moves and active paths are replanned from new data.
    if old.terrainFloor==w.player.z then
        s.terrain=old.terrain;s.terrainList=old.terrainList;s.terrainCount=old.terrainCount;s.terrainFloor=old.terrainFloor
        s.terrainGraph=old.terrainGraph;s.terrainGraphBuilds=old.terrainGraphBuilds
    end
    s.index=old.index; s.round=old.round; s.returning=old.returning; s.restUntil=old.restUntil
    s.checkpoint=old.checkpoint
    s.learning=old.learning
    s.lootRoutePass=old.lootRoutePass
    s.lootOwner=old.lootOwner
    s.escape=old.escape
    s.portalCooldownUntil=old.portalCooldownUntil
    s.portalMarker=old.portalMarker
    s.routeStartResolved=old.routeStartResolved~=false
    s.greetingSeen=old.greetingSeen or {}
    s.handled=old.handled or {}
    s.debugHistory=old.debugHistory
    s.completedCorpses=old.completedCorpses
    -- Pause is an unobserved map interval even if ground pointers survived.
    -- Force revisit matching on the next snapshot before discovering new corpses.
    s.corpseMemory=old.corpseMemory; s.corpseTick=(old.corpseTick or 0)+1; s.corpsePruneAt=old.corpsePruneAt
    s.checks={}
    for _,check in ipairs(old.checks or {}) do
        if check.corpse and check.corpse.lifecycle and check.corpse.lifecycle.skin=='awaiting' then
            check.lostView=true;s.checks[#s.checks+1]=check
        end
    end
    s.stackMove=old.stackMove
    if s.stackMove then s.stackMove.deadline=now+1500 end
    for _,c in ipairs(old.queue or {}) do
        if position(c) and integer(c.id,1,65535) and type(c.instance)=='string' and type(c.expires)=='number' and now<c.expires then
            c.settlingAt=nil; c.retryAt=now; c.stackReported=nil; c.missingSince=nil; c.missingReads=nil
            s.queue[#s.queue+1]=c
        end
    end
    s.afterStair=old.afterStair; s.spellTimes=old.spellTimes; s.lightAt=old.lightAt; s.nextSpellAt=old.nextSpellAt
    s.progressAt=now; s.lastPosition=cell(w.player)
    if old.transition and w.player.z==old.transition.toZ and
        math.max(math.abs(w.player.x-old.transition.from.x),math.abs(w.player.y-old.transition.from.y))<=4 then
        if w.player.walking then
            s.transition=old.transition;s.transition.deadline=now+3000
            return {kind='wait',ms=30,reason='stair landing: waiting for movement settlement after resume'}
        end
        if old.transition.to and cell(w.player)~=cell(old.transition.to) then
            s.afterStair=old.transition.to
        else return advance(p,s,w.player,now) end
    end
    if old.forcedStep then
        s.forcedStep=old.forcedStep;s.forcedStep.retryAt=now
        local goal=p.route[s.index]
        if goal and goal.step then
            if cell(w.player)==cell(s.forcedStep.to) or cell(w.player)~=cell(s.forcedStep.from) then
                return forcedStepAction(p,s,w.player,now,goal)
            end
        else s.forcedStep=nil end
    end
    local expected=(s.afterStair or p.route[s.index]).z
    if w.player.z~=expected then return FloorRecovery.action(p,s,w,now,expected,'resumed on another floor') end
    return {kind='log',message='Resumed round '..s.round..', waypoint '..s.index..' from '..cell(w.player)..'; '..#s.queue..' confirmed corpse tasks retained; movement and combat replanned'}
end
function Hunt.run(profile)
    Hunt.validate(profile)
    World.recoverySetup(true)
    local health=profile.healthPotion or {enabled=false}
    World.healthPotion(health.enabled,health.key,health.belowPercent,health.intervalMs,profile.recoveryPriority)
    local heal=profile.healing or {enabled=true,key='2',belowPercent=50,cooldownMs=1000}
    if heal.mode=='rune' or heal.mode=='hybrid' then World.runeHealing(heal.enabled,heal.rune,heal.belowPercent,heal.cooldownMs,profile.minHealthPercent or 40,heal.mode=='hybrid' and heal.key or nil,heal.mode=='hybrid' and (heal.manaAbove or 200) or nil)
    else World.healing(heal.enabled,heal.key,heal.belowPercent,heal.cooldownMs,profile.minHealthPercent or 40) end
    local potion=profile.manaPotion or {enabled=false}
    World.manaPotion(potion.enabled,potion.key,potion.belowMana,potion.intervalMs)
    World.recoverySetup(false)
    local s=Hunt.session()
    bot.log('World-coordinate hunt: '..(profile.name or 'custom'))
    local perf={}; local reportAt=World.now()+30000
    bot.log('Targets: '..(profile.targetMode=='listed' and table.concat(profile.targets,', ') or 'ALL MONSTERS')..'; loot='..tostring(profile.loot and profile.loot.enabled or false)..'; skin='..tostring(profile.skin and profile.skin.enabled or false)..'; greetPlayers='..tostring(profile.greetPlayers or false))
    while true do
        if World.checkpoint() then s.resumePending=true end
        local readStarted=World.now()
        local w=World.state()
        local readMs=World.now()-readStarted
        if type(w)=='table' and type(w.defensivePositioning)=='boolean' then profile.defensivePositioning=w.defensivePositioning end
        if type(w)=='table' and type(w.kiteDistance)=='number' then profile.kiteDistance=w.kiteDistance end
        if type(w)=='table' and type(w.skinEnabled)=='boolean' then
            s.skinDisabledLive=not w.skinEnabled
            profile.skin=profile.skin or {key='1'}
            if profile.skin.enabled~=w.skinEnabled then profile.skin.enabled=w.skinEnabled; Hunt.validate(profile) end
            if not w.skinEnabled and s.corpseHold and s.corpseHold.stage=='loot' then s.corpseHold=nil end
        end
        local now=World.now()
        if type(w)=='table' then
        if profile.experimentalAdaptive and not s.learning then s.learning=World.learning(AdaptiveHunt.context(profile,w.player.name)) end
        local action
        if __flightBefore then __flightBefore(w,s,profile,now,s.resumePending==true) end
        local planStarted=World.now()
        if s.resumePending then action=Hunt.resume(profile,s,w,now)
        else action=Hunt.next(profile,s,w,now) end
        local planMs=World.now()-planStarted
        if __flightAfter then __flightAfter(action,s) end
        local group='empty'
        for _,c in ipairs(w.creatures) do if c.kind=='monster' and not c.removed and c.healthPercent>0 then group='combat'; break end end
        local measure=perf[group] or {n=0,read=0,plan=0,maxRead=0,maxPlan=0,steps=0,waits=0,loot=0,skin=0,action=0,maxAction=0,cycle=0,maxCycle=0,age=0,maxAge=0,span=0,maxSpan=0}
        perf[group]=measure; measure.n=measure.n+1
        measure.read=measure.read+readMs; measure.plan=measure.plan+planMs
        measure.maxRead=math.max(measure.maxRead,readMs); measure.maxPlan=math.max(measure.maxPlan,planMs)
        if action.kind=='step' then measure.steps=measure.steps+1 end
        if action.kind=='wait' then measure.waits=measure.waits+1 end
        if action.kind=='loot' or action.kind=='lootStack' then measure.loot=measure.loot+1 end
        if action.kind=='skin' then measure.skin=measure.skin+1 end
        local food=profile.food
        if food and food.enabled then
            local foodAllowed=not action.protectiveHold and group=='empty' and not s.escape and not s.lootOwner and not s.corpseHold and not s.stackMove and
                (action.kind=='step' or action.kind=='wait' or action.kind=='log')
            World.food(true,food.itemName,food.intervalMs or 60000,foodAllowed)
        end
        if __visualDue==nil or __visualDue then
            Hunt.debugMarkers(profile,s,w,now)
            World.debug(w,s,profile,action,now)
        end
        for _,message in ipairs(s.diagnostics or {}) do bot.log(message) end
        local dispatchStarted=World.now()
        local observationAge=math.max(0,dispatchStarted-(w.observedAtMs or now))
        local observationSpan=math.max(0,w.observationSpanMs or readMs)
        measure.age=measure.age+observationAge;measure.maxAge=math.max(measure.maxAge,observationAge)
        measure.span=measure.span+observationSpan;measure.maxSpan=math.max(measure.maxSpan,observationSpan)
        if World.checkpoint() then s.resumePending=true
        else
        if action.kind=='stop' then World.huntStop(action.message) end
        if action.kind=='done' then World.healthPotion(false); World.manaPotion(false); World.healing(false); bot.log(action.message); return end
        if action.spell and World.cast(action.spell.key,action.spell.targetId,action.spell.range) then
            Hunt.spellResult(profile,s,action.spell,World.now(),w)
        end
        if action.kind=='step' then
            local sent=World.step(action.key,profile.minHealthPercent or 40,action.stairs,action.explicitRouteDiagonal,action.emergencyLava,action.clearRoute and group=='empty',action.pursuitId)
            if action.key=='F2' and not sent then s.transition=nil; bot.wait(25) end
        elseif action.kind=='rightClickPlayer' then local sent=World.rightClickPlayer(); if not sent then bot.wait(25) end
        elseif action.kind=='ropeUp' then local sent=World.ropeUp(action.itemId,profile.minHealthPercent or 40); if not sent then bot.wait(25) end
        elseif action.kind=='greet' then
            if not World.greet(action.name) then bot.wait(25) end
        elseif action.kind=='key' then
            if action.selectTarget then
                local result=World.acquireTarget(action.selectTarget,profile.view,action.selectRange or 0,action.fastTargets,action.optionalAttack)
                if result then
                    local id=type(result)=='number' and result or action.selectTarget.id;local name=action.selectTarget.name
                    for _,c in ipairs(w.creatures) do if c.id==id then name=c.name;break end end
                    s.preciseSelection={id=id,name=name}
                else bot.wait(5) end
            else bot.key(action.key,15); bot.wait(action.ms) end
        elseif action.kind=='spell' then
            if World.cast(action.key,action.targetId,action.range) then Hunt.spellResult(profile,s,action,World.now(),w)
            else bot.wait(25) end
        elseif action.kind=='wait' then
            if w.preciseTargeting then
                local ms=group=='combat' and math.min(action.ms,5) or action.ms
                if action.observeUntil and not action.spell then ms=math.max(0,action.observeUntil-World.now()) end
                World.combatWait(ms,action.reason or 'hunt wait')
            else bot.wait(action.ms,action.reason or 'hunt wait') end
        elseif action.kind=='log' then bot.log(action.message)
        elseif action.kind=='cancelLoot' then
            if not action.corpse or not action.corpse.cancelReasonLogged then
                bot.log('Loot cancellation: '..(action.reason or 'unspecified'))
                if action.corpse then action.corpse.cancelReasonLogged=true end
            end
            local cancelled=World.cancelLoot()
            if not Hunt.cancelLootResult(profile,s,action,cancelled,World.now(),w) then bot.wait(25) end
        elseif action.kind=='skin' or action.kind=='loot' or action.kind=='lootStack' or action.kind=='moveCorpse' then
            local sent
            if action.kind=='moveCorpse' then sent=World.moveCorpse(action.corpse,profile.view,action.to)
            elseif action.kind=='skin' then sent=World.skin(action.corpse,profile.view,action.skinKey or profile.skin.key or '1')
            elseif action.kind=='lootStack' then sent=World.lootStack(action.corpse,profile.view)
            else
                local food=profile.food
                sent=World.loot(action.corpse,profile.view,action.onPass,action.gap,
                    food and food.enabled and food.itemName or '',
                    food and food.enabled and food.eatFromCorpses or false,
                    food and food.intervalMs or 60000,profile.rightClickLootWhileMoving==true)
            end
            Hunt.result(profile,s,action,sent,World.now(),w)
            if not sent then bot.log('Corpse input deferred: player, corpse or tile occupant changed') end
        end
        end
        local finished=World.now()
        local actionMs=finished-dispatchStarted
        local cycleMs=finished-readStarted
        if __profileSlow and cycleMs>=100 then __profileSlow(action.kind,action.reason or '',cycleMs,readMs,planMs,actionMs) end
        measure.action=measure.action+actionMs;measure.maxAction=math.max(measure.maxAction,actionMs)
        measure.cycle=measure.cycle+cycleMs;measure.maxCycle=math.max(measure.maxCycle,cycleMs)
        if finished>=reportAt then
            for name,m in pairs(perf) do
                bot.log('Timing '..name..': decisions='..m.n..'; read avg/max='..math.floor(m.read/m.n)..'/'..m.maxRead..' ms; plan avg/max='..math.floor(m.plan/m.n)..'/'..m.maxPlan..' ms; planned steps/waits/loot/skin='..m.steps..'/'..m.waits..'/'..m.loot..'/'..m.skin..'; action avg/max='..math.floor(m.action/m.n)..'/'..m.maxAction..' ms; cycle avg/max='..math.floor(m.cycle/m.n)..'/'..m.maxCycle..' ms; observation span avg/max='..math.floor(m.span/m.n)..'/'..m.maxSpan..' ms; observation age at dispatch avg/max='..math.floor(m.age/m.n)..'/'..m.maxAge..' ms')
            end
            perf={};reportAt=finished+30000
        end
        end
    end
end
