local count=0
local function check(ok,message) assert(ok,message);count=count+1;bot.log('PASS: focus pursuit '..message) end
local function fixture()
    local p={targetMode='all',experimentalKiting=true,focusTarget=true,attackRange=6,kiteDistance=3,
        route={{x=99,y=100,z=7}},skin={enabled=false},loot={enabled=false}}
    local dragon={id=17,name='Dragon',kind='monster',healthPercent=10,x=105,y=100,z=7}
    local w={player={x=100,y=100,z=7,health=100,maxHealth=100,mana=100},creatures={dragon},targetId=17,tiles={}}
    for y=94,106 do for x=94,110 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,items={}} end end
    return p,Hunt.session(),w,dragon
end
local p,s,w,dragon=fixture()
p.diagonalKiting=true
check(Hunt.next(p,s,w,0).key=='RIGHT' and s.focus.id==17,'wounded target inside weapon range is followed before optional diagonal sidesteps')
w.player.x=101
check(Hunt.next(p,s,w,100).key=='RIGHT','pursuit continues toward the configured gap')
w.player.x=102;p.diagonalKiting=false
check(Hunt.next(p,s,w,200).kind=='wait' and not s.focus.following,'pursuit stops at three tiles without walking into melee')
p.diagonalKiting=true
check(Hunt.next(p,s,w,300).key=='UP','diagonal positioning resumes once the pursuit gap is reached')

p,s,w,dragon=fixture();dragon.healthPercent=100
check(Hunt.next(p,s,w,0).kind=='wait','healthy stationary target is not unnecessarily approached')
w.player.x=99
check(Hunt.next(p,s,w,100).kind=='wait' and not s.focus.following,'player retreat alone is not mistaken for a fleeing target')
dragon.x=106
check(Hunt.next(p,s,w,200).key=='RIGHT' and s.focus.following,'actual movement away starts pursuit even above red HP')
dragon.healthPercent=80;dragon.x=105;w.player.x=102
check(Hunt.next(p,s,w,300).kind=='wait' and not s.focus.following,'a returning target ends pursuit at the configured gap')

p,s,w,dragon=fixture();p.focusTarget=false
check(Hunt.next(p,s,w,0).kind=='wait' and not s.focus,'disabled checkbox retains ordinary weapon-range behavior')
p,s,w,dragon=fixture();p.experimentalKiting=false
check(Hunt.next(p,s,w,0).key=='RIGHT','focus pursuit also works without experimental kiting')
p,s,w,dragon=fixture();p.kiteDistance=5
check(Hunt.next(p,s,w,0).kind=='wait','a larger configured distance is respected')
dragon.x=106
check(Hunt.next(p,s,w,100).key=='RIGHT','following starts when the larger configured gap is exceeded')
p,s,w,dragon=fixture();p.attackRange=1
check(Hunt.next(p,s,w,0).key=='RIGHT','melee profile approaches to weapon range')
w.player.x=104
check(Hunt.next(p,s,w,100).kind=='wait','melee pursuit stops beside the target')

p,s,w,dragon=fixture()
local threat={id=18,name='Dragon',kind='monster',healthPercent=100,x=101,y=100,z=7}
w.creatures[2]=threat
local a=Hunt.next(p,s,w,0)
check(a.kind=='step' and a.key~='RIGHT' and s.focus.id==17,'nearby threats force retreat without replacing the pursued target')

p,s,w,dragon=fixture();p.focusPursuitMaxNearby=1;p.focusPursuitRange=2
threat={id=18,name='Dragon',kind='monster',healthPercent=100,x=101,y=100,z=7}
w.creatures[2]=threat
a=Hunt.next(p,s,w,0)
check(a.kind=='step' and a.reason=='following focused target' and a.key~='RIGHT' and s.focus.id==17,
    'configured pressure allowance pursues around one occupied monster tile')
local second={id=19,name='Dragon',kind='monster',healthPercent=100,x=100,y=101,z=7}
w.creatures[3]=second
a=Hunt.next(p,s,w,100)
check(a.kind=='step' and a.reason~='following focused target' and s.focus.id==17,
    'pressure above the configured monster count restores defensive movement without changing focus')

p,s,w,dragon=fixture();p.focusPursuitMaxNearby=1;p.focusPursuitRange=2
threat={id=18,name='Dragon',kind='monster',healthPercent=100,x=100,y=104,z=7}
w.creatures[2]=threat
a=Hunt.next(p,s,w,0)
check(a.key=='RIGHT' and a.reason=='following focused target',
    'other monsters outside the configured radius do not interrupt pursuit')

p,s,w,dragon=fixture();p.focusPursuitMaxNearby=1;p.focusPursuitRange=2
Hunt.next(p,s,w,0)
threat={id=18,name='Dragon',kind='monster',healthPercent=100,x=101,y=100,z=7}
w.creatures={threat}
a=Hunt.next(p,s,w,400)
check(a.kind=='step' and a.reason=='following focused target last seen position' and a.key~='RIGHT' and s.focus.id==17,
    'permitted nearby monster does not steal an offscreen fleeing focus')
w.creatures={threat,{id=19,name='Dragon',kind='monster',healthPercent=100,x=100,y=101,z=7}}
Hunt.next(p,s,w,800)
check(not s.focus,'too many nearby monsters restore the bounded offscreen-focus release')

p,s,w,dragon=fixture();Hunt.next(p,s,w,0);w.healingBlocksMovement=true
check(Hunt.next(p,s,w,100).kind=='wait' and s.focus.id==17,'healing blocks pursuit movement')
p,s,w,dragon=fixture();w.player.walking=true
check(Hunt.next(p,s,w,0).kind=='wait','pursuit does not send a second step during an unfinished step')
p,s,w,dragon=fixture()
p.attackSpells={{enabled=true,key='F',mana=25,cooldownMs=1000,range=6}}
a=Hunt.next(p,s,w,0)
check(a.key=='RIGHT' and a.spell and a.spell.key=='F' and a.spell.targetId==17,'ready spell hits the focused target in the same turn as pursuit')
Hunt.spellResult(p,s,a.spell,0)
check(Hunt.next(p,s,w,100).key=='RIGHT' and s.active.id==17,'pursuit continues between spell cooldowns without retargeting')
p,s,w,dragon=fixture()
local corpse={x=100,y=101,z=7,id=4286,instance='held-corpse',corpse=true}
for _,t in ipairs(w.tiles) do if t.x==corpse.x and t.y==corpse.y then t.items={corpse} end end
s.corpseHold={corpse=corpse,stage='skin',untilTime=1000}
check(Hunt.next(p,s,w,0).kind=='wait','an in-flight skin gesture settles before pursuit moves')

p,s,w,dragon=fixture()
for _,t in ipairs(w.tiles) do if t.x==101 then t.walkable=false;t.blocksSight=false end end
check(Hunt.next(p,s,w,0).kind=='wait' and s.focus.id==17 and not s.wallTargets,'an inaccessible preferred gap preserves a usable ranged shot across a fence')

p,s,w,dragon=fixture();Hunt.next(p,s,w,0);w.creatures={}
a=Hunt.next(p,s,w,400)
check(a.key=='RIGHT' and s.focus.id==17,'stale selected target data permits bounded pursuit of the last known tile')
check(Hunt.next(p,s,w,1500).key=='RIGHT','a fleeing target gets more than one missing-snapshot second')
dragon.x=106;w.creatures={dragon}
check(Hunt.next(p,s,w,1700).key=='RIGHT' and s.focus.id==17 and not s.focus.missingAt,'reappearing monster retains its original focus and updates pursuit')
w.creatures={}
check(Hunt.next(p,s,w,2000).key=='RIGHT','last-seen grace is refreshed by real visibility')
a=Hunt.next(p,s,w,4700)
check(a.key=='COMMA' and not s.focus,'three seconds without visibility releases focus and clears its stale selection')
w.targetId=0
check(Hunt.next(p,s,w,4800).kind~='stop','ordinary route and corpse recovery resume after bounded pursuit')

p,s,w,dragon=fixture();Hunt.next(p,s,w,0);w.targetId=0;w.creatures={}
check(Hunt.next(p,s,w,400).key=='RIGHT' and s.focus.id==17,'client deselection at the screen edge does not discard pursuit')
check(Hunt.next(p,s,w,3000).kind~='stop' and not s.focus,'deselected invisible target also expires without ending the hunt')
p,s,w,dragon=fixture();Hunt.next(p,s,w,0);w.creatures={};w.tiles={{x=100,y=100,z=7,walkable=true,items={}}}
check(Hunt.next(p,s,w,400).kind=='wait','last-position pursuit does not guess through unknown terrain')
p,s,w,dragon=fixture();Hunt.next(p,s,w,0)
w.creatures={{id=18,name='Dragon',kind='monster',healthPercent=100,x=101,y=100,z=7}}
a=Hunt.next(p,s,w,400)
check(a.kind=='step' and a.key~='RIGHT' and s.focus.id==17,'defensive retreat remains first while the focused monster is offscreen')
p,s,w,dragon=fixture();Hunt.next(p,s,w,0);dragon.healthPercent=0;w.targetId=0
Hunt.next(p,s,w,100)
check(not s.focus,'confirmed death immediately cancels pursuit')
-- Report 2026-09-28: 5%-HP Wyvern moves from range 3 to 4 while a
-- 72%-HP Wyvern is nearby. Pursuit allowance is six other mobs / radius 3.
for _,health in ipairs({5,72}) do
    p,s,w,dragon=fixture();p.attackRange=3;p.focusPursuitRange=3;p.focusPursuitMaxNearby=6
    dragon.name='Wyvern';dragon.healthPercent=health;dragon.x=103
    threat={id=18,name='Wyvern',kind='monster',healthPercent=72,x=101,y=99,z=7}
    w.creatures[2]=threat
    Hunt.next(p,s,w,0)
    check(s.focus and s.focus.id==17 and not s.focus.following,'Wyvern stays held at range three; HP='..health)
    dragon.x=104
    a=Hunt.next(p,s,w,100)
    check(s.focus and s.focus.id==17 and s.focus.following and not s.defensiveTargetId and a.kind=='step',
        'first fleeing step beyond weapon range keeps held Wyvern within pressure allowance; HP='..health)
    p.focusPursuitMaxNearby=0
    a=Hunt.next(p,s,w,200)
    check(s.defensiveTargetId==18 and s.focus.id==18 and a.key=='SPACE',
        'exceeded pressure allowance still selects nearby defense; HP='..health)
end
bot.log(count..' focus pursuit tests passed')
