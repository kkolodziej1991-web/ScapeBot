local function check(ok,message) assert(ok,message);bot.log('PASS: combat first '..message) end
local function fixture()
    local p={targetMode='all',focusTarget=true,experimentalKiting=false,attackRange=3,kiteDistance=3,
        route={{x=105,y=100,z=7}},lootBeforeRoute=true,lootDistance=6,skin={enabled=true,key='1'},loot={enabled=true},
        view={width=800,height=600,cx=400,cy=300,step=32}}
    local enemy={id=17,name='Minotaur',kind='monster',healthPercent=100,x=100,y=102,z=7}
    local c={x=101,y=100,z=7,id=6301,instance='body',expires=600000,targetName='Minotaur'}
    local w={player={x=100,y=100,z=7,health=100,maxHealth=100,mana=100,walking=false},creatures={enemy},targetId=0,tiles={},preciseTargeting=true,lootPollMs=2}
    for y=94,106 do for x=92,108 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,blocksSight=false,items=x==101 and y==100 and {{id=c.id,instance=c.instance,container=true,dragTop=true}} or {}} end end
    local s=Hunt.session();s.queue={c}
    return p,s,w,enemy,c
end
do
    local p,s,w,eye=fixture()
    p.attackRange=1;p.priorityTargets={'Beholder'};p.focusPursuitMaxNearby=6;p.focusPursuitRange=3
    eye.name='Beholder';eye.x=105;eye.y=100;s.queue={}
    local mob={id=18,name='Skeleton',kind='monster',healthPercent=100,x=100,y=101,z=7}
    w.creatures[2]=mob
    local a=Hunt.next(p,s,w,100)
    check(a.kind=='step' and a.key=='RIGHT','start walking before optional combat')
    w.player.walking=true
    a=Hunt.next(p,s,w,150)
    check(a.optionalAttack and a.selectTarget==mob and s.focus.id==eye.id,'one adjacent attack retains the distant Beholder goal')
    local path=s.focus.approachPath
    a=Hunt.next(p,s,w,510)
    check(a.kind=='step' and a.pursuitId==17 and a.key=='RIGHT' and path and s.focus.approachPath==path,
        'prepare next priority step while walking without repeating side attack')
    w.player.walking=false
    a=Hunt.next(p,s,w,520)
    check(a.kind=='step' and a.key=='RIGHT','failed side attack does not retry or divert the route')
    w.targetId=18
    a=Hunt.next(p,s,w,600)
    check(a.kind=='step' and a.key=='RIGHT' and s.focus.id==17,'keep attacking Skeleton while advancing toward Beholder')
    eye.x=101
    a=Hunt.next(p,s,w,700)
    check(a.selectTarget==eye,'switch to priority immediately at melee range')
    eye.x=105;w.targetId=0;s=Hunt.session();p.focusPursuitMaxNearby=0
    a=Hunt.next(p,s,w,800)
    check(a.selectTarget==mob and s.focus.id==18,'pressure cap prevents priority approach')
    p.focusPursuitMaxNearby=6;w.creatures[2]=nil;s=Hunt.session()
    a=Hunt.next(p,s,w,900)
    check(a.kind=='step' and a.key=='RIGHT','empty approach advances before distant selection')
    local original=s.focus.approachPath
    w.player.x=101;w.player.walking=true;w.targetId=17
    a=Hunt.next(p,s,w,950)
    check(a.kind=='step' and a.pursuitId==17 and a.key=='RIGHT' and s.focus.approachPath==original,
        'confirmed target reuses the remaining path from the next tile during movement')
    w.creatures[2]={id=19,name='Skeleton',kind='monster',healthPercent=100,x=102,y=100,z=7}
    a=Hunt.next(p,s,w,1000)
    check(a.kind=='step' and a.key~='RIGHT' and s.focus.approachPath~=original,'new blocker invalidates the pursuit path')
    w.creatures[2]=nil;eye.x=101;eye.y=105
    a=Hunt.next(p,s,w,1050)
    check(a.kind=='step' and a.key=='DOWN' and a.pursuitId==17,'moving Beholder changes prepared direction')
    local changed=s.focus.approachPath
    a=Hunt.next(p,s,w,1650)
    check(a.kind=='step' and changed and changed~=s.focus.approachPath,'unchanged pursuit refreshes after 600 ms')
    w.healingBlocksMovement=true
    check(Hunt.next(p,s,w,1700).kind~='step','healing interrupts prepared pursuit')
end
do
    local p,s,w=fixture()
    p.loot.enabled=false;p.skin.enabled=false;s.queue={};w.targetId=17
    local idle=Hunt.next(p,s,w,100)
    check(idle.observeUntil==140,'stationary combat observes the scene until its bounded deadline')
    s.spellTimes[1]=128;w.sharedCooldownUntil=119
    check(Hunt.next(p,s,w,110).observeUntil==119,'shared cooldown wakes the combat planner')
    check(Hunt.next(p,s,w,120).observeUntil==128,'attack cooldown wakes the combat planner')
    w.player.walking=true
    check(not Hunt.next(p,s,w,125).observeUntil,'walking does not use the stationary wait')
end
local function own(s,w,c)
    Hunt.result({loot={enabled=true}},s,{kind='loot',corpse=c},'pending',0,w)
    w.lootOwner=c.x..':'..c.y..':'..c.z..':'..c.id..':'..c.instance;w.lootPhase='AwaitingTransfer';w.lootAgeMs=100
end
local p,s,w,enemy,c=fixture();own(s,w,c);c.ownerAttackTried=true;c.retryAt=9999
local a=Hunt.next(p,s,w,100)
check(a.selectTarget and a.selectTarget.id==17 and a.combatSelection and s.lootOwner==c,'owned loot cannot block acquisition even after its old one-shot attempt was consumed')
a=Hunt.next(p,s,w,150)
check(a.selectTarget and a.selectTarget.id==17,'unconfirmed selection gets another bounded attempt without finishing the loot first')
w.targetId=17;c.retryAt=0
p.attackSpells={{enabled=true,key='F',mana=25,cooldownMs=250,range=6,minTargets=1}}
p.lightSpell={enabled=true,key='^',mana=10,intervalMs=60000}
a=Hunt.next(p,s,w,200)
check(a.kind=='loot' and a.spell and a.spell.key=='F' and a.spell.range==6,'confirmed autoattack and a due offensive spell share an adjacent loot tick; combat spell beats light')
check(s.attackAttempts==0 and not s.acquireRetryAt,'confirmed combat resets acquisition attempts even while owned loot returns early')
Hunt.spellResult(p,s,a.spell,200,w)
a=Hunt.next(p,s,w,300)
check(not a.spell,'shared spell cooldown still blocks premature repeated casting')
a=Hunt.next(p,s,w,450)
check(a.spell and a.spell.key=='F','offensive spell is offered on the first due observation during owned loot')
p,s,w,enemy,c=fixture();s.corpseHold={corpse=c,stage='loot',untilTime=1500}
a=Hunt.next(p,s,w,100)
check(a.selectTarget and a.selectTarget.id==17,'post-loot skin settlement does not reserve the hunt ahead of a living monster')
p,s,w,enemy,c=fixture();own(s,w,c);w.targetId=17;enemy.x=106;enemy.y=100
a=Hunt.next(p,s,w,100)
check(a.kind=='loot' and s.lootOwner==c,'already-selected distant monster stays targeted while an adjacent owned corpse is looted')
s.lootOwner=nil;c.lootPending=nil;w.lootOwner='';w.lootPhase='Idle'
a=Hunt.next(p,s,w,110)
check((a.kind=='step' or a.kind=='loot') and not a.selectTarget and w.targetId==17,'approach or on-the-way loot retains the distant monster already selected')
p,s,w,enemy,c=fixture();own(s,w,c);w.player.walking=true
a=Hunt.next(p,s,w,100)
check(a.selectTarget and a.selectTarget.id==17 and not c.ownerAttackTried,'moving player can acquire through the keyboard without reserving the hunt for loot')
w.player.walking=false
a=Hunt.next(p,s,w,155)
check(a.selectTarget and a.selectTarget.id==17,'target acquisition runs on the first stationary observation')
p,s,w,enemy,c=fixture();own(s,w,c);w.targetId=17
local other={id=18,name='Minotaur',kind='monster',healthPercent=100,x=100,y=103,z=7};enemy.healthPercent=20;w.creatures={enemy,other}
p.attackSpells={{enabled=true,key='F',mana=25,cooldownMs=250,range=6,minTargets=1,highestHealth=true}}
a=Hunt.next(p,s,w,100)
check(a.selectTarget and a.selectTarget.id==18,'highest-health spell selection is not suppressed by an open owned corpse')
w.targetId=18
a=Hunt.next(p,s,w,110)
check(a.kind=='spell' and a.key=='F','highest-health spell casts on selected-ID confirmation before another loot tick')
p,s,w,enemy,c=fixture();w.healingBlocksMovement=true;w.healingBlocksSpells=true;own(s,w,c)
a=Hunt.next(p,s,w,100)
check(a.kind=='wait' and not a.selectTarget and not a.spell,'healing recovery remains ahead of combat and loot')
p,s,w,enemy,c=fixture();own(s,w,c);enemy.x=106;enemy.y=100
a=Hunt.next(p,s,w,100)
check(a.selectTarget and a.selectTarget.id==17 and a.selectRange==0,'visible reachable monster is selected before any walking or further loot, even outside weapon range')
w.targetId=17;c.retryAt=0
a=Hunt.next(p,s,w,110)
check(a.kind=='loot' and not a.selectTarget,'adjacent loot can proceed with the distant monster already selected')
p,s,w,enemy,c=fixture();s.attackAttempts=16
a=Hunt.next(p,s,w,100)
check(a.kind=='wait' and s.acquireRetryAt==200,'exhausted virtual acquisition pauses for 100 ms rather than two seconds')
a=Hunt.next(p,s,w,200)
check(a.selectTarget and a.selectTarget.id==17,'visible monster acquisition resumes as soon as the short cooldown expires')
p,s,w,enemy,c=fixture();w.targetId=17;s.focus={id=18,name='Old defense',z=7,priority=true};s.defensiveTargetId=18
w.creatures={enemy,{id=18,name='Other',kind='monster',healthPercent=100,x=100,y=103,z=7}}
a=Hunt.next(p,s,w,100)
check(s.focus.id==17 and not s.defensiveTargetId,'stale synthetic defense cannot restore a different target over a valid current attack')

p,s,w,enemy,c=fixture()
w.targetId=enemy.id
Hunt.next(p,s,w,0)
w.creatures[2]={id=18,name='Minotaur',kind='monster',healthPercent=100,x=101,y=100,z=7}
w.targetId=0
s.corpseHold=nil
local held=Hunt.next(p,s,w,500)
check(held.selectTarget and held.selectTarget.id==enemy.id and #held.fastTargets==1 and held.fastTargets[1]==enemy.id,'lost selection restores the first attacked creature even with a closer monster during looting')

p,s,w,enemy,c=fixture()
Hunt.next(p,s,w,100)
local originalFocus=s.focus
Hunt.next(p,s,w,300)
check(s.focus==originalFocus,'repeated acquisition preserves the focus object and its retry history')
local timeout=Hunt.next(p,s,w,4200)
check(timeout.kind=='wait' and s.wallTargets[enemy.id] and not s.focus,'an unconfirmed target is deferred after four seconds')
w.creatures[2]={id=18,name='Goblin',kind='monster',healthPercent=100,x=102,y=100,z=7}
local alternate=Hunt.next(p,s,w,4300)
check(alternate.selectTarget and alternate.selectTarget.id==18,'another monster can be selected after an unconfirmed target is deferred')

p,s,w,enemy,c=fixture();p.lootBeforeCombat=true
local first=Hunt.next(p,s,w,100)
check(first.kind=='loot' and first.corpse==c and not first.selectTarget,'loot-first option opens adjacent killed mob before acquiring another monster')
own(s,w,c)
first=Hunt.next(p,s,w,200)
check(first.kind=='loot' and first.corpse==c,'loot-first finishes the owned corpse before target acquisition')
w.healingBlocksMovement=true
check(Hunt.next(p,s,w,250).kind=='wait','healing still overrides loot-first')
p,s,w,enemy,c=fixture();p.lootBeforeCombat=true
c.retryAt=1000
check(Hunt.next(p,s,w,100).selectTarget~=nil,'deferred corpses do not block combat in loot-first mode')

p,s,w,enemy,c=fixture();p.lootBeforeCombat=true;c.createdAt=0;w.player.walking=true
local settling=Hunt.next(p,s,w,100)
check(settling.combatSelection and settling.selectTarget.id==enemy.id,'fresh adjacent kill permits target acquisition while the existing step finishes')
w.player.walking=false
check(Hunt.next(p,s,w,150).kind=='loot','settled player loots immediately without a fixed extra sleep')
p,s,w,enemy,c=fixture();p.lootBeforeCombat=true;c.createdAt=0;w.player.walking=true
Hunt.next(p,s,w,100);w.targetId=enemy.id
check(Hunt.next(p,s,w,400).kind=='wait','fresh kill keeps priority while a normal movement step finishes')
w.targetId=0
check(Hunt.next(p,s,w,850).selectTarget~=nil,'movement settlement reservation expires after 750 milliseconds')
p,s,w,enemy,c=fixture();p.lootBeforeCombat=true;c.createdAt=0;w.player.walking=true;w.healingBlocksMovement=true
check(Hunt.next(p,s,w,100).reason=='healing recovery','healing overrides the fresh-kill settlement reservation')

p,s,w,enemy,c=fixture();p.lootBeforeCombat=true;w.healingBlocksSpells=true
check(Hunt.next(p,s,w,100).kind=='loot','spell-only healing cooldown does not remove adjacent loot priority')

p,s,w,enemy,c=fixture();p.lootBeforeCombat=true
for _,t in ipairs(w.tiles) do if t.x==c.x and t.y==c.y then t.items={} end end
c.x=103
for _,t in ipairs(w.tiles) do if t.x==c.x and t.y==c.y then t.items={{id=c.id,instance=c.instance,container=true,dragTop=true}} end end
local approach=Hunt.next(p,s,w,100)
check(approach.kind=='step' and approach.key=='RIGHT' and approach.corpse==c,'nearby corpse gets a bounded approach before selecting the next monster')
w.player.x=102
check(Hunt.next(p,s,w,200).kind=='loot','nearby corpse approach finishes with opening rather than selecting the next monster')

p,s,w,enemy,c=fixture();p.lootBeforeCombat=true
for _,t in ipairs(w.tiles) do if t.x==c.x and t.y==c.y then t.items={} end end
c.x=105
for _,t in ipairs(w.tiles) do if t.x==c.x and t.y==c.y then t.items={{id=c.id,instance=c.instance,container=true,dragTop=true}} end end
check(Hunt.next(p,s,w,100).selectTarget~=nil,'far corpses do not delay the next combat target')

p,s,w,enemy,c=fixture();p.lootBeforeCombat=true;c.createdAt=0;w.player.walking=true
local acquired=Hunt.next(p,s,w,100)
check(acquired.combatSelection and acquired.kind=='key' and not acquired.corpse,'moving acquisition does not start a new approach away from nearby loot')
w.targetId=enemy.id;w.player.walking=false
check(Hunt.next(p,s,w,150).kind=='loot','after moving acquisition the next settled decision loots before starting another approach')

p,s,w,enemy,c=fixture();p.lootBeforeCombat=true;c.createdAt=0;w.player.walking=true
for _,t in ipairs(w.tiles) do if t.x==100 and t.y==101 then t.walkable=false;t.blocksSight=true end end
local blocked=Hunt.next(p,s,w,100)
check(blocked.kind=='wait' and not blocked.selectTarget,'loot settlement does not attempt blind selection or new movement behind a wall')

local function underfoot()
 local p,s,w,enemy,c=fixture();p.lootBeforeCombat=true
 for _,t in ipairs(w.tiles) do if t.x==c.x and t.y==c.y then t.items={} end end
 c.x=w.player.x;c.y=w.player.y
 for _,t in ipairs(w.tiles) do if t.x==c.x and t.y==c.y then t.items={{id=c.id,instance=c.instance,container=true,dragTop=true}} end end
 w.creatures[#w.creatures+1]={id=99,kind='self',name='Player',healthPercent=100,x=c.x,y=c.y,z=c.z}
 return p,s,w,enemy,c
end
p,s,w,enemy,c=underfoot()
local below=Hunt.next(p,s,w,100)
check(below.kind=='loot' and below.corpse==c,'an exposed corpse under the settled player is looted before acquiring the next target')
own(s,w,c)
check(Hunt.next(p,s,w,150).kind=='loot','an owned underfoot transaction is not cancelled just because distance is zero')
p,s,w,enemy,c=underfoot();c.movedByBot=50
check(Hunt.next(p,s,w,100).kind=='loot','a moved-underfoot corpse can be looted without stepping away first')
p,s,w,enemy,c=underfoot();w.creatures[#w.creatures+1]={id=18,kind='monster',name='Minotaur',healthPercent=100,x=c.x,y=c.y,z=c.z}
check(Hunt.next(p,s,w,100).kind~='loot','a living monster sharing the player tile still blocks an ambiguous corpse click')
p,s,w,enemy,c=underfoot();c.looted=true;p.loot.enabled=false
check(Hunt.next(p,s,w,100).kind~='skin','underfoot looting does not enable skin-tool clicks on the player')

p,s,w,enemy,c=fixture();p.lootBeforeCombat=true;p.rightClickLootWhileMoving=true;c.createdAt=0;w.player.walking=true;w.passLootEnabled=true
local passing=Hunt.next(p,s,w,100)
check(passing.kind=='loot' and passing.onPass and passing.corpse==c,'enabled right-click mode offers a moving pickup during fresh-kill settlement')
Hunt.result(p,s,passing,'moving-deferred',100,w)
check(not c.looted and not c.lootPending and #s.queue==1 and not s.corpseHold and c.movingLootOnPass,'a rejected moving click keeps the corpse without a transfer, false completion or movement hold')
p.lootBeforeRoute=true;p.skin.enabled=false;w.player.walking=false;w.player.x=98;w.creatures={};s.localPickup=nil
check(Hunt.lootStep(p,s,w,1500,p.route[1],nil)==nil,'a deferred moving pickup cannot trigger strict-loot backtracking')
p.skin.enabled=true
check(Hunt.corpseWorkReady(p,w,c,true),'moving right-click deferral preserves separate stationary skin work')
p.skin.enabled=false
p.rightClickLootWhileMoving=false
check(Hunt.corpseWorkReady(p,w,c,true),'disabling moving mode restores normal approach eligibility')

p,s,w,enemy,c=fixture();p.lootBeforeCombat=true;p.rightClickLootWhileMoving=true;c.createdAt=0;w.player.walking=true;w.passLootEnabled=true
passing=Hunt.next(p,s,w,100);Hunt.result(p,s,passing,'moving-sent',100,w)
check(not c.looted and c.movingLootOnPass,'a sent moving right-click is not itself proof of collected loot')
for _,t in ipairs(w.tiles) do if t.x==c.x and t.y==c.y then t.items[1].lootState='looted' end end
Hunt.next(p,s,w,400)
check(c.looted and c.clientLootState=='looted','a later client loot-state change confirms the moving pickup')

p,s,w,enemy,c=fixture();p.lootBeforeCombat=true;p.rightClickLootWhileMoving=true;c.createdAt=0;w.player.walking=true;w.passLootEnabled=false
check(not Hunt.next(p,s,w,100).onPass,'selected-item mode does not request a moving pickup')

-- Optional defensive positioning uses only a small, known local neighbourhood.
do
    local function defensiveFixture()
        local p={defensivePositioning=true,attackRange=1,minHealthPercent=40,targetMode='all',route={{x=110,y=100,z=7}}}
        local w={player={x=100,y=100,z=7,health=100,maxHealth=100},tiles={},creatures={}}
        for y=96,104 do for x=96,104 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=y~=98,blocksSight=y==98,items={}} end end
        for i,pos in ipairs({{101,100},{102,100},{102,101}}) do w.creatures[i]={id=i,name='Rat',kind='monster',healthPercent=100,x=pos[1],y=pos[2],z=7} end
        w.targetId=1
        return p,Hunt.session(),w,w.creatures[1]
    end
    local p,s,w,target=defensiveFixture()
    w.creatures[3]=nil -- Exactly two nearby monsters must activate the search.
    local a=Hunt.defensiveStep(p,s,w,1000,target)
    check(a and a.kind=='step' and a.key=='UP','defensive mode uses a nearby wall while keeping melee target in range')
    check(Hunt.defensiveStep(p,s,w,1100,target).kind=='wait','defensive search is throttled without abandoning the selected destination')
    p,s,w,target=defensiveFixture();w.healingBlocksSpells=true
    a=Hunt.defensiveStep(p,s,w,1000,target)
    check(a and a.key=='UP','spell-only cooldown does not prevent defensive movement')
    w.player.x=s.cover.goal.x;w.player.y=s.cover.goal.y
    local held=Hunt.defensiveStep(p,s,w,1500,target)
    check(not held or held.kind=='wait','defensive position remains stable at the committed destination')
    for _,reason in ipairs({'off','few','walking','healing','escape','loot','unknown','occupied','critical','hazard','sight'}) do
        p,s,w,target=defensiveFixture()
        if reason=='off' then p.defensivePositioning=false end
        if reason=='few' then w.creatures[3]=nil;w.creatures[2]=nil end
        if reason=='walking' then w.player.walking=true end
        if reason=='healing' then w.healingBlocksMovement=true end
        if reason=='escape' then s.escape={} end
        if reason=='loot' then s.lootOwner={} end
        if reason=='unknown' then for i=#w.tiles,1,-1 do if w.tiles[i].y==98 then table.remove(w.tiles,i) end end end
        if reason=='occupied' then w.creatures[#w.creatures+1]={id=10,kind='player',healthPercent=100,x=100,y=99,z=7} end
        if reason=='critical' then w.player.health=30 end
        if reason=='hazard' or reason=='sight' then for _,t in ipairs(w.tiles) do if t.y==99 then if reason=='hazard' then t.walkable=false;t.stepable=true else t.blocksSight=true end end end end
        local result=Hunt.defensiveStep(p,s,w,1000,target)
        if reason=='occupied' then check(not result or result.key~='UP','defensive mode routes around occupied fields') else check(not result,'defensive mode rejects '..reason) end
    end
    p,s,w,target=defensiveFixture()
    p.defensivePositioning=false;check(not Hunt.defensiveStep(p,s,w,1000,target),'disabled mode leaves no movement action')
    p.defensivePositioning=true;check(Hunt.defensiveStep(p,s,w,1000,target)~=nil,'live enable takes effect without a new session')
    p,s,w,target=defensiveFixture()
    a=Hunt.next(p,s,w,1000)
    check(a and a.kind=='step' and a.key=='UP' and a.reason=='defensive positioning: fewer exposed melee sides','normal combat planner uses defensive positioning with an active target')
end
