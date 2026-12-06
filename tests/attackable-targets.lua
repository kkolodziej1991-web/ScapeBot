local function check(ok,message) assert(ok,message);bot.log('PASS: attackable targeting '..message) end
local function fixture()
    local p={targetMode='all',focusTarget=true,experimentalKiting=false,attackRange=6,kiteDistance=3,
        route={{x=100,y=105,z=7}},skin={enabled=false},loot={enabled=false},view={width=800,height=600,cx=400,cy=300,step=32}}
    local blocked={id=17,name='Near',kind='monster',healthPercent=100,x=102,y=100,z=7}
    local open={id=18,name='Open',kind='monster',healthPercent=100,x=100,y=104,z=7}
    local w={player={x=100,y=100,z=7,health=100,maxHealth=100,mana=100},targetId=0,creatures={blocked,open},tiles={},preciseTargeting=true}
    for y=94,106 do for x=92,108 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=not(x==101 and y==100),blocksSight=x==101 and y==100,items={}} end end
    return p,Hunt.session(),w,blocked,open
end
local p,s,w,blocked,open=fixture()
local a=Hunt.next(p,s,w,0)
check(a.key=='SPACE' and a.selectTarget and a.selectTarget.id==18,'initial acquisition clicks the farther visible monster rather than the nearest monster behind a wall')
p,s,w,blocked,open=fixture();w.targetId=17
a=Hunt.next(p,s,w,0)
check(a.selectTarget and a.selectTarget.id==18 and s.focus.id==18,'selected blocked monster yields to an attackable alternative outside the pursuit radius')
p,s,w,blocked,open=fixture();w.targetId=17;p.priorityTargets={'Near'}
a=Hunt.next(p,s,w,0)
check(a.selectTarget and a.selectTarget.id==18,'blocked configured priority yields to a monster that can be attacked now')
w.targetId=18;s.preciseSelection={id=18,name='Open'}
a=Hunt.next(p,s,w,100)
check(s.focus.id==18 and not s.preciseSelection and (not a.selectTarget or a.selectTarget.id==18),'selected-ID readback confirms the choice and preserves an attackable focus')
local other={id=19,name='Other',kind='monster',healthPercent=100,x=100,y=105,z=7}
open.x=102;open.y=100;w.creatures={open,other}
a=Hunt.next(p,s,w,400)
check(a.selectTarget and a.selectTarget.id==19,'focus is replaced when the monster moves behind a wall')
p,s,w,blocked,open=fixture();w.creatures={blocked}
a=Hunt.next(p,s,w,0)
check(a.kind=='step' and not a.selectTarget,'moves toward a reachable firing position when no monster is attackable yet')
p,s,w,blocked,open=fixture();w.creatures={blocked}
for _,t in ipairs(w.tiles) do if t.x==101 then t.walkable=false;t.blocksSight=true end end
a=Hunt.next(p,s,w,0)
check(not a.selectTarget and a.key~='SPACE','never selects a monster with no reachable firing position')
p,s,w,blocked,open=fixture();w.creatures={open};p.attackRange=3
a=Hunt.next(p,s,w,0)
check(a.selectTarget and a.selectTarget.id==18,'visible out-of-range monsters are selected before approaching')
p,s,w,blocked,open=fixture();s.acquireCandidate=18
local closer={id=19,name='Closer',kind='monster',healthPercent=100,x=100,y=102,z=7};w.creatures={open,closer}
a=Hunt.next(p,s,w,0)
check(a.selectTarget and a.selectTarget.id==19,'acquisition prefers the closest attackable monster over a farther pending candidate')
p,s,w,blocked,open=fixture();s.acquireCandidate=18;s.acquireRetryAt=2000;s.lastAttack=0;w.creatures={open,closer}
a=Hunt.next(p,s,w,100)
check(not a.selectTarget and s.acquireRetryAt==200,'a changed nearest monster retains a bounded 100 ms virtual acquisition backoff')
p,s,w,blocked,open=fixture();w.preciseTargeting=false
a=Hunt.next(p,s,w,0)
check(a.key=='SPACE' and not a.selectTarget,'physical-input mode retains its existing attack-hotkey backend')
