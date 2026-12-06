local count=0
local function check(ok,message) assert(ok,message);count=count+1;bot.log('PASS: highest-HP spell '..message) end
local function setup(enabled,focus)
    local p={route={{x=106,y=104,z=7}},attackRange=6,focusTarget=focus,
        attackSpells={{enabled=true,key='F',mana=25,cooldownMs=1000,range=3,minTargets=1,highestHealth=enabled}}}
    local w={player={x=100,y=100,z=7,health=200,maxHealth=200,mana=100},targetId=1,tiles={},creatures={}}
    for y=94,106 do for x=92,108 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,blocksSight=false,items={}} end end
    for i=1,3 do w.creatures[i]={id=i,name='Troll',kind='monster',healthPercent=i==1 and 20 or i==2 and 100 or 90,
        x=100+i,y=100,z=7,removed=false} end
    return p,Hunt.session(),w
end
local function casts(a) return a.kind=='spell' or a.spell~=nil end
local p,s,w=setup(false,true)
local a=Hunt.next(p,s,w,0)
check(a.kind=='spell' and a.targetId==1 and not s.spellTarget,'unchecked spells keep the current target')

for _,focus in ipairs({false,true}) do
    p,s,w=setup(true,focus);Hunt.validate(p)
    a=Hunt.next(p,s,w,0)
    check(a.kind=='key' and a.key=='SPACE' and s.spellTarget.id==2,'starts selection of the healthiest permitted mob, focus='..tostring(focus))
    a=Hunt.next(p,s,w,100)
    check(a.kind=='wait' and not casts(a),'does not cast or repeat attack input before selection confirmation')
    w.targetId=3;a=Hunt.next(p,s,w,350)
    check(a.kind=='key' and a.key=='SPACE' and s.spellTarget.id==2,'an intermediate cycle target is not used for the spell')
    w.targetId=2;w.creatures[2].healthPercent=89;a=Hunt.next(p,s,w,400)
    check(a.kind=='spell' and a.targetId==2 and a.range==3,'pins one attempt despite an autoattack HP tick and checks its own range')
    Hunt.spellResult(p,s,a,400,w)
    check(not s.spellTarget and s.focus.id==2 and s.spellFocusId==2 and s.spellTimes[1]==1400,'successful cast commits the new attack focus and spell cooldown')
    a=Hunt.next(p,s,w,500)
    check(a.kind=='wait' and not casts(a) and s.focus.id==2,'does not restore the old target after casting')
    p.experimentalKiting=true;p.kiteDistance=2
    check(Hunt.retarget(p,s,w,800,w.creatures[2])==nil,'nearest-target optimization does not undo the spell target')
    w.targetId=1;a=Hunt.next(p,s,w,850)
    check(a.kind=='key' and a.key=='SPACE' and s.focus.id==2,'a later accidental target change restores the new focus')
end

p,s,w=setup(true,true);w.creatures[1].healthPercent=100
a=Hunt.next(p,s,w,0)
check(a.kind=='spell' and a.targetId==1,'equal HP prefers the already selected monster without cycling')
p,s,w=setup(true,false);w.creatures[3].healthPercent=100
check(SpellTargets.choose(p,s,w,0,p.attackSpells[1],1).id==2,'equal noncurrent HP uses distance as a stable tie-break')

for _,reason in ipairs({'outside','floor','dead','removed','player','excluded','wall'}) do
    p,s,w=setup(true,false)
    local c=w.creatures[2]
    w.creatures[3].healthPercent=10
    if reason=='outside' then c.x=104
    elseif reason=='floor' then c.z=8
    elseif reason=='dead' then c.healthPercent=0
    elseif reason=='removed' then c.removed=true
    elseif reason=='player' then c.kind='player'
    elseif reason=='excluded' then p.targetMode='listed';p.targets={'Troll'};c.name='Demon'
    elseif reason=='wall' then for _,t in ipairs(w.tiles) do if t.x==102 and t.y==100 then t.blocksSight=true end end end
    a=Hunt.next(p,s,w,0)
    check(a.kind=='spell' and a.targetId==1,'ignores higher-HP candidate: '..reason)
end

for _,reason in ipairs({'mana','cooldown','globalCooldown','minimumTargets','healing','walking'}) do
    p,s,w=setup(true,true)
    if reason=='mana' then w.player.mana=24
    elseif reason=='cooldown' then s.spellTimes[1]=1000
    elseif reason=='globalCooldown' then s.nextSpellAt=1000
    elseif reason=='minimumTargets' then p.attackSpells[1].minTargets=4
    elseif reason=='healing' then w.healingBlocksSpells=true
    elseif reason=='walking' then w.player.walking=true end
    a=Hunt.next(p,s,w,0)
    check(not s.spellTarget and not casts(a),'does not start selection while blocked by '..reason)
end

p,s,w=setup(true,true);Hunt.next(p,s,w,0);w.creatures[2].x=104
a=Hunt.next(p,s,w,350)
check(not s.spellTarget and not casts(a) and s.spellTargetRetry[1]>350,'leaving spell range cancels the attempt without a cast')
p,s,w=setup(true,true);Hunt.next(p,s,w,0);w.creatures[2].healthPercent=0;w.targetId=2
a=Hunt.next(p,s,w,350)
check(not s.spellTarget and not casts(a),'dead intended target cannot receive the spell')
p,s,w=setup(true,true);Hunt.next(p,s,w,0)
a=Hunt.next(p,s,w,2500)
check(not s.spellTarget and s.spellTargetRetry[1]==5500 and a.kind~='stop' and not casts(a),'selection timeout backs off without stopping the hunt')
p,s,w=setup(true,true);Hunt.next(p,s,w,0);w.healingBlocksSpells=true
a=Hunt.next(p,s,w,100)
check(not s.spellTarget and not casts(a),'healing cancels an in-progress switch before a spell')

p,s,w=setup(true,true);Hunt.next(p,s,w,0);p.escapePortalMonsters=true
w.creatures[3].name='Nightmare Portal'
a=Hunt.next(p,s,w,100)
check(s.escape and not s.spellTarget and not casts(a),'portal retreat preempts spell targeting')
p,s,w=setup(true,true);p.lightSpell={enabled=true,key='^',mana=10,intervalMs=60000}
a=Hunt.next(p,s,w,0)
check(a.kind=='spell' and a.light and not s.spellTarget,'existing spell ordering still honors a due light spell')

p,s,w=setup(true,true);p.loot={enabled=true,mode='rightClick'}
local corpse={x=100,y=101,z=7,id=6301,instance='corpse',targetName='Troll',expires=60000}
for _,t in ipairs(w.tiles) do if t.x==100 and t.y==101 then t.items={{id=6301,instance='corpse',container=true,dragTop=true}} end end
s.queue={corpse};Hunt.result(p,s,{kind='loot',corpse=corpse},'pending',0)
w.lootOwner='100:101:7:6301:corpse';w.lootPhase='AwaitingTransfer';w.lootAgeMs=100
a=Hunt.next(p,s,w,100)
check(a.kind=='loot' and not s.spellTarget and not a.spell,'owned container transfer is not interrupted by target cycling')
w.targetId=2;a=Hunt.next(p,s,w,200)
check(a.kind=='loot' and a.spell and a.spell.targetId==2,'an already selected highest-HP target can be cast on during loot verification')
bot.log(count..' highest-HP spell checks passed')
