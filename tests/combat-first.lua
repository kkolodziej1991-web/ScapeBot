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
local function own(s,w,c)
    Hunt.result({loot={enabled=true}},s,{kind='loot',corpse=c},'pending',0,w)
    w.lootOwner='101:100:7:6301:body';w.lootPhase='AwaitingTransfer';w.lootAgeMs=100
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
check(settling.kind=='wait' and settling.reason=='loot first: fresh kill movement settling','fresh adjacent kill briefly reserves movement settlement before new target acquisition')
w.player.walking=false
check(Hunt.next(p,s,w,150).kind=='loot','settled player loots immediately without a fixed extra sleep')
p,s,w,enemy,c=fixture();p.lootBeforeCombat=true;c.createdAt=0;w.player.walking=true
Hunt.next(p,s,w,100)
check(Hunt.next(p,s,w,400).kind=='wait','fresh kill keeps priority while a normal movement step finishes')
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
