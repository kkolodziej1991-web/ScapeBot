local count=0
local function check(ok,name) assert(ok,name);count=count+1;bot.log('PASS: quiet light '..name) end
local function world()
    local w={player={x=100,y=100,z=7,health=245,maxHealth=245,mana=100},targetId=0,creatures={},tiles={}}
    for y=99,101 do for x=99,101 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,blocksSight=false,items={}} end end
    return w
end
local function monster(id)
    return {id=id,name='Minotaur',kind='monster',healthPercent=100,removed=false,x=101,y=100,z=7}
end
local p={route={{x=100,y=100,z=7}},lightSpell={enabled=true,key='^',mana=10,intervalMs=60000,onlyWhenNoMonsters=true}}
local w=world();local s=Hunt.session();local a=Hunt.next(p,s,w,0)
check(a.kind=='spell' and a.light,'quiet-only light casts when no living monster is visible')
w=world();w.creatures={monster(17)};s=Hunt.session();a=Hunt.next(p,s,w,0)
check(a.kind~='spell','quiet-only light waits while a living monster is visible')
w.creatures[1].healthPercent=0;s=Hunt.session();a=Hunt.next(p,s,w,0)
check(a.kind=='spell' and a.light,'dead visible entries do not block quiet-only light')
w.creatures[1].healthPercent=100;w.creatures[1].kind='npc';s=Hunt.session();a=Hunt.next(p,s,w,0)
check(a.kind=='spell' and a.light,'non-monster entries do not block quiet-only light')
bot.log(tostring(count)..' quiet-light tests passed')
