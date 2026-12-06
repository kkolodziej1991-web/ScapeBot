local count=0
local function check(ok,name) assert(ok,name);count=count+1;bot.log('PASS: quiet spell '..name) end
local function world()
    local w={player={x=100,y=100,z=7,health=245,maxHealth=245,mana=1000},targetId=0,creatures={},tiles={}}
    for y=99,101 do for x=99,101 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,blocksSight=false,items={}} end end
    return w
end
local function monster(id)
    return {id=id,name='Minotaur',kind='monster',healthPercent=100,removed=false,x=101,y=100,z=7}
end
local p={route={{x=100,y=100,z=7}},attackSpells={{enabled=true,key='F',mana=10,cooldownMs=1000,range=3,minTargets=1,onlyWhenNoMonsters=true}}}
local w=world();local s=Hunt.session();local a=Hunt.next(p,s,w,0)
check(a.kind=='spell' and a.key=='F' and not a.targetId,'quiet attack spell casts without a target when no living monster is visible')
w=world();w.creatures={monster(17)};w.targetId=17;s=Hunt.session();a=Hunt.next(p,s,w,0)
check(a.kind~='spell','quiet attack spell is skipped while a living monster is visible')
p.attackSpells={{enabled=true,key='F',mana=10,cooldownMs=1000,range=3,minTargets=1,onlyWhenNoMonsters=true},{enabled=true,key='G',mana=0,cooldownMs=1000,range=3,minTargets=1}}
s=Hunt.session();a=Hunt.next(p,s,w,1000)
check(a.kind=='spell' and a.key=='G','ordinary attack spell remains eligible when quiet spell is suppressed')
w=world();w.creatures={monster(17)};w.creatures[1].healthPercent=0;w.targetId=0;s=Hunt.session();a=Hunt.next(p,s,w,0)
check(a.kind=='spell' and a.key=='F','dead visible entries do not block a quiet attack spell')
bot.log(tostring(count)..' quiet-spell tests passed')
