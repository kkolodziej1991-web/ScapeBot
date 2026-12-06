local count=0
local function check(ok,message) assert(ok,message);count=count+1;bot.log('PASS: target priority '..message) end
local function fixture()
    local p={targetMode='all',experimentalKiting=true,focusTarget=false,priorityTargets={'Necromancer'},
        focusPursuitMaxNearby=1,focusPursuitRange=3,attackRange=6,kiteDistance=3,
        route={{x=99,y=100,z=7}},skin={enabled=false},loot={enabled=false}}
    local necro={id=17,name='Necromancer',kind='monster',healthPercent=100,x=105,y=100,z=7}
    local summon={id=18,name='Ghoul',kind='monster',healthPercent=100,x=101,y=100,z=7}
    local w={player={x=100,y=100,z=7,health=100,maxHealth=100,mana=100},creatures={summon,necro},targetId=18,tiles={}}
    for y=94,106 do for x=94,110 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,items={}} end end
    return p,Hunt.session(),w,necro,summon
end

local p,s,w,necro,summon=fixture()
local a=Hunt.next(p,s,w,0)
check(a.kind=='key' and a.key=='SPACE' and s.focus and s.focus.id==17 and s.focus.priority,
    'switches from a nearby summon to the configured distant monster')
w.targetId=17
a=Hunt.next(p,s,w,100)
check(a.kind=='step' and a.reason=='following focused target',
    'follows the priority monster around the occupied summon tile while the configured pressure limit permits it')

p,s,w,necro,summon=fixture();p.focusPursuitMaxNearby=0
a=Hunt.next(p,s,w,0)
check(not s.focus or not s.focus.priority,
    'does not start priority pursuit when nearby monster pressure exceeds the limit')
w.creatures={necro,summon};summon.x=100;summon.y=104
a=Hunt.next(p,s,w,100)
check(s.focus and s.focus.id==17 and s.focus.priority,
    'starts priority pursuit once other monsters leave the configured radius')

p,s,w,necro,summon=fixture()
necro.name='Infernal Unstoppable Necromancer';necro.novelMonster=true
check(Hunt.priorityMatch(p,necro),'recognizes a client-confirmed generated variant by its base-name suffix')
local servant={id=19,name='Necromancer Servant',kind='monster',healthPercent=100,x=104,y=100,z=7}
check(not Hunt.priorityMatch(p,servant),'does not treat an ordinary longer name as the configured base monster')

p,s,w,necro,summon=fixture();w.creatures={necro};w.targetId=17
Hunt.next(p,s,w,0)
necro.healthPercent=0;w.targetId=0
Hunt.next(p,s,w,100)
check(not s.focus,'releases priority focus after confirmed death')

p,s,w,necro,summon=fixture();w.targetId=17
Hunt.next(p,s,w,0)
a=Hunt.retarget(p,s,w,100,necro)
check(a==nil and s.focus and s.focus.id==17,'protects a selected priority target from ordinary proximity retargeting')

p,s,w,necro,summon=fixture()
Hunt.next(p,s,w,0)
-- SPACE never confirms the desired target; the current summon is attackable.
Hunt.next(p,s,w,4000)
check(not s.focus and s.priorityRetryAt==9000,'failed selection enters a bounded cooldown')
Hunt.next(p,s,w,4100)
check(not s.focus or not s.focus.priority,'does not immediately restart failed SPACE cycling')
Hunt.next(p,s,w,9001)
check(s.focus and s.focus.priority and s.focus.id==necro.id,'priority targeting retries after the cooldown')
-- A distant target must yield to a nearby attackable threat when no shot is available.
for _,focus in ipairs({false,true}) do
    p,s,w,necro,summon=fixture();p.focusTarget=focus;p.priorityTargets={};w.targetId=17;necro.x=107
    a=Hunt.next(p,s,w,0)
    check(a.kind=='key' and a.key=='SPACE' and s.focus.id==18 and s.defensiveTargetId==18,
        'out-of-range ordinary target yields to nearby threat; focus='..tostring(focus))
    w.targetId=18
    Hunt.next(p,s,w,100)
    check(s.focus.id==18,'keeps nearby defense instead of immediately reselecting the priority monster')
    summon.healthPercent=0;w.targetId=0;p.priorityTargets={"Necromancer"}
    Hunt.next(p,s,w,200)
    check(not s.defensiveTargetId and s.focus and s.focus.id==17,'returns to priority targeting after nearby threat dies')
end
p,s,w,necro,summon=fixture();p.priorityTargets={};w.targetId=17
for _,tile in ipairs(w.tiles) do if tile.x==103 and tile.y==100 then tile.blocksSight=true end end
a=Hunt.next(p,s,w,0)
check(s.defensiveTargetId==18 and s.focus.id==18,'blocked line of sight yields even when a path around the obstruction exists')
p,s,w,necro,summon=fixture();w.targetId=17
Hunt.next(p,s,w,0)
check(not s.defensiveTargetId and s.focus.id==17,'shootable distant monster keeps configured priority')
p,s,w,necro,summon=fixture();w.targetId=17;necro.x=107;summon.z=8
Hunt.next(p,s,w,0)
check(not s.defensiveTargetId,'another-floor creature never triggers nearby defense')
p,s,w,necro,summon=fixture();w.targetId=17;necro.x=107;p.targetMode='listed';p.targets={'Necromancer'}
Hunt.next(p,s,w,0)
check(not s.defensiveTargetId,'nearby defense respects permitted monster names')
p,s,w,necro,summon=fixture();p.priorityTargets={};w.targetId=17;necro.x=107
Hunt.next(p,s,w,0);Hunt.next(p,s,w,4000);Hunt.next(p,s,w,4100)
check(not s.defensiveTargetId and s.defenseRetryAt==9000,'failed defense selection has bounded retries without immediate restart')
p,s,w,necro,summon=fixture();p.priorityMinNearby=1;p.focusPursuitMaxNearby=2
Hunt.next(p,s,w,0)
check(s.focus and s.focus.id==17,'minimum is inclusive and counts nearby other monsters')
w.targetId=17;summon.healthPercent=0
Hunt.next(p,s,w,100)
check(not s.focus,'priority focus is released when count falls below minimum')
p,s,w,necro,summon=fixture();p.priorityMinNearby=1;w.creatures={necro};w.targetId=17;necro.x=102
Hunt.next(p,s,w,0)
check(not s.focus,'priority target itself does not satisfy the minimum')
p,s,w,necro,summon=fixture();p.priorityMinNearby=1;summon.z=8
Hunt.next(p,s,w,0)
check(not s.focus,'another-floor monster does not satisfy the minimum')
p,s,w,necro,summon=fixture();p.priorityMinNearby=1;summon.x=104
Hunt.next(p,s,w,0)
check(not s.focus,'outside-radius monster does not satisfy the minimum')
local configured={};Hunt.configure(configured,{priorityMinNearby=2,focusPursuitMaxNearby=3})
check(configured.priorityMinNearby==2,'managed minimum reaches the planner')
p,s,w,necro,summon=fixture();p.focusTarget=true;w.targetId=17
Hunt.next(p,s,w,0)
check(s.focus.id==17,'exact maximum still permits priority focus')
w.creatures[3]={id=19,name='Ghoul',kind='monster',healthPercent=100,x=100,y=101,z=7}
a=Hunt.next(p,s,w,100)
check(a.key=='SPACE' and s.focus.id==18 and s.pressureDefenseId==18,'exceeding maximum interrupts shootable priority focus and selects nearby enemy')
local restoreAt=s.focus.restoreAt
Hunt.next(p,s,w,200)
check(s.focus.id==18 and s.focus.restoreAt==restoreAt,'pressure does not restart the target selection budget each snapshot')
w.targetId=18
a=Hunt.next(p,s,w,500)
check(a.kind=='step' and a.reason~='following focused target','confirmed nearby target is attacked while defensive kiting resumes')
local chosen=SpellTargets.choose(p,s,w,600,{range=6},1)
check(chosen and chosen.id==18,'highest-health spells cannot pull selection back into the overloaded priority chase')
summon.healthPercent=0;w.creatures[3].healthPercent=0;w.targetId=0
Hunt.next(p,s,w,700)
check(s.focus and s.focus.id==17 and not s.pressureDefenseId,'normal priority resumes after nearby threats are cleared')
p,s,w,necro,summon=fixture();p.focusTarget=true;p.attackRange=3;p.focusPursuitRange=4;p.focusPursuitMaxNearby=4
for i=1,3 do w.creatures[#w.creatures+1]={id=20+i,name='Ghoul',kind='monster',healthPercent=100,x=99,y=98+i,z=7} end
a=Hunt.next(p,s,w,0)
check(s.focus and s.focus.id==17 and not s.defensiveTargetId,'saved Necromancer settings prioritize the distant target with four nearby monsters')
w.targetId=17
Hunt.next(p,s,w,100)
check(s.focus.id==17 and not s.defensiveTargetId,'short weapon range cannot override an eligible configured priority')
w.creatures[#w.creatures+1]={id=30,name='Ghoul',kind='monster',healthPercent=100,x=100,y=102,z=7}
Hunt.next(p,s,w,200)
check(s.defensiveTargetId and s.focus.id~=17,'fifth other monster still triggers pressure defense')
bot.log(count..' target priority tests passed')
