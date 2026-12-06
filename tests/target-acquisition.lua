local count=0
local function check(ok,message) assert(ok,message);count=count+1;bot.log('PASS: target acquisition '..message) end
local function fixture()
    local p={targetMode='all',experimentalKiting=true,focusTarget=true,attackRange=6,kiteDistance=3,
        route={{x=99,y=100,z=7}},skin={enabled=false},loot={enabled=false}}
    local old={id=17,name='Wyvern',kind='monster',healthPercent=10,x=105,y=100,z=7}
    local near={id=18,name='Wyvern',kind='monster',healthPercent=100,x=100,y=103,z=7}
    local w={player={x=100,y=100,z=7,health=100,maxHealth=100,mana=100},creatures={old},targetId=17,tiles={}}
    for y=94,106 do for x=94,110 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,items={}} end end
    local s=Hunt.session();Hunt.next(p,s,w,0)
    return p,s,w,old,near
end
local p,s,w,old,near=fixture()
w.creatures={near};w.targetId=0
Hunt.next(p,s,w,100)
check(s.focus and s.focus.id==17,'one missing snapshot preserves the pursued target')
Hunt.next(p,s,w,399)
check(s.focus and s.focus.id==17,'brief battle-list gaps do not trigger a target switch')
check(Hunt.next(p,s,w,400).key=='SPACE' and not s.focus,'attackable nearby monster is acquired after 300 ms instead of the full three-second pursuit grace')
check(string.find(table.concat(s.diagnostics,' '),'in attack range with clear sight',1,true)~=nil,'early handoff explains its cause in the log')

p,s,w,old,near=fixture();w.creatures={near}
Hunt.next(p,s,w,100)
check(Hunt.next(p,s,w,400).key=='SPACE' and not s.focus,'a stale selected ID does not add another missing-target delay to the handoff')
check(Hunt.next(p,s,w,500).kind=='wait' and s.lastAttack==400,'stale selection retries retain the 250 ms key interval')
check(Hunt.next(p,s,w,650).key=='SPACE','unconfirmed handoff retries without clearing the newly selected attack')
w.targetId=18;p.attackSpells={{enabled=true,key='F',mana=25,cooldownMs=1000,range=6}}
check(Hunt.next(p,s,w,700).key=='F' and s.focus.id==18,'fresh readback confirms the new focus and allows its attack spell')
check(not s.missingTarget and not s.acquireRetryAt,'confirmed selection clears acquisition recovery state')

p,s,w,old,near=fixture();w.creatures={old,near};near.x=101;near.y=100
local a=Hunt.next(p,s,w,400)
check(a.kind=='step' and s.focus.id==17,'a visible fleeing target stays focused even with an adjacent alternative')
w.targetId=0
check(Hunt.next(p,s,w,700).key=='SPACE' and s.focus.id==17,'selection loss after healing still restores the visible original target')

p,s,w,old,near=fixture();w.creatures={near};w.targetId=0
Hunt.next(p,s,w,100);w.healingBlocksMovement=true
check(Hunt.next(p,s,w,400).kind=='wait' and s.focus.id==17,'healing blocks early handoff')
w.healingBlocksMovement=false
s.corpseHold={stage='skin',untilTime=800}
check(Hunt.next(p,s,w,500).kind=='wait' and s.focus.id==17,'an in-flight skin gesture blocks early handoff')
s.corpseHold=nil;s.stackMove={deadline=1000,from={x=100,y=100,z=7},to={x=99,y=100,z=7},corpse={id=4286,instance='moving-corpse'}}
Hunt.next(p,s,w,600)
check(s.focus and s.focus.id==17,'pending corpse relocation does not receive an acquisition key')
s.stackMove=nil
check(Hunt.next(p,s,w,800).key=='SPACE','acquisition resumes once protected gestures finish')

p,s,w,old,near=fixture();w.creatures={near};near.x=103;near.y=100
for _,t in ipairs(w.tiles) do if t.x==101 and t.y==100 then t.blocksSight=true;t.walkable=false end end
Hunt.next(p,s,w,100);Hunt.next(p,s,w,500)
check(s.focus and s.focus.id==17,'a nearby monster behind a corner does not qualify as immediately attackable')
p,s,w,old,near=fixture();w.creatures={near};near.x=107
Hunt.next(p,s,w,100);Hunt.next(p,s,w,500)
check(s.focus and s.focus.id==17,'a monster outside weapon range does not shorten pursuit grace')
p,s,w,old,near=fixture();w.creatures={near};near.z=8
Hunt.next(p,s,w,100);Hunt.next(p,s,w,500)
check(s.focus and s.focus.id==17,'a monster on another floor does not shorten pursuit grace')
p,s,w,old,near=fixture();w.creatures={near};near.healthPercent=0
Hunt.next(p,s,w,100);Hunt.next(p,s,w,500)
check(s.focus and s.focus.id==17,'a dead alternative does not trigger acquisition')

p,s,w,old,near=fixture();p.focusTarget=false;s=Hunt.session();w.targetId=999;w.creatures={near}
check(Hunt.next(p,s,w,0).kind=='wait','ordinary stale selection tolerates a brief snapshot gap')
check(Hunt.next(p,s,w,300).key=='SPACE','ordinary stale selection also acquires an attackable alternative after 300 ms')
for now=550,1300,250 do check(Hunt.next(p,s,w,now).key=='SPACE','bounded acquisition attempt is available') end
Hunt.next(p,s,w,1550)
check(s.acquireRetryAt==3550,'unchanged candidate exhausts its attempt budget and keeps a real backoff')
Hunt.next(p,s,w,1800)
check(s.acquireRetryAt==3550,'the same candidate cannot reset its backoff each snapshot')
w.creatures={old}
check(Hunt.next(p,s,w,1900).key=='SPACE' and s.acquireCandidate==17,'a genuinely new attackable monster does not inherit the old candidate backoff')
w.targetId=998
Hunt.next(p,s,w,2000)
check(s.missingTargetAt==0,'changing missing IDs cannot extend the bounded recovery deadline')

p,s,w,old,near=fixture();p.focusTarget=false;s=Hunt.session();w.targetId=0;w.creatures={near}
s.acquireCandidate=99;s.acquireRetryAt=2000;s.attackAttempts=5;s.lastAttack=-1000
check(Hunt.next(p,s,w,100).key=='SPACE' and s.acquireCandidate==18,'new ready candidate clears stale ordinary acquisition backoff')
s.acquireRetryAt=2000;s.attackAttempts=0;w.creatures={old,near};old.x=101
Hunt.next(p,s,w,200)
check(s.acquireCandidate==18 and s.acquireRetryAt==2000,'distance changes and creature ordering cannot alternate candidate IDs to bypass retry limits')
s.acquireCandidate=99;s.acquireRetryAt=2000;s.lastAttack=250;w.creatures={near}
check(Hunt.next(p,s,w,300).kind=='wait' and s.lastAttack==250,'new candidate still respects the last attack-key timestamp')

p,s,w,old,near=fixture();p.focusTarget=false;s=Hunt.session();w.targetId=0;w.creatures={near}
near.x=103;near.y=100
for _,t in ipairs(w.tiles) do if t.x==101 and t.y==100 then t.blocksSight=true;t.walkable=false end end
s.acquireCandidate=99;s.acquireRetryAt=2000;s.lastAttack=-1000
Hunt.next(p,s,w,100)
check(s.acquireRetryAt==2000 and s.lastAttack==-1000,'an around-corner monster cannot bypass acquisition backoff')

p,s,w,old,near=fixture();w.creatures={}
Hunt.next(p,s,w,100)
check(Hunt.next(p,s,w,3000).key=='COMMA' and not s.focus,'pursuit without an alternative still uses the full three-second grace')
check(Hunt.next(p,s,w,3100).kind=='wait' and s.missingTargetAt==3100,'missing-data recovery starts after permitted pursuit instead of consuming its time budget')
check(Hunt.next(p,s,w,5100).kind~='stop','permitted pursuit cannot cause an earlier missing-data stop')
bot.log(count..' target acquisition tests passed')
