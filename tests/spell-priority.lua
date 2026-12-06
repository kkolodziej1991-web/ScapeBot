local count=0
local function check(ok,message) assert(ok,message);count=count+1;bot.log('PASS: spell mana priority '..message) end
local function fixture(mana)
    local p={targetMode='listed',targets={'Troll'},route={{x=104,y=100,z=7}},attackRange=3,
        attackSpells={
            {enabled=true,key='F',mana=200,cooldownMs=1000,range=3,minTargets=1},
            {enabled=true,key='4',mana=900,cooldownMs=1000,range=3,minTargets=1}
        }}
    local w={player={x=100,y=100,z=7,health=245,maxHealth=245,mana=mana},targetId=17,creatures={},tiles={}}
    for x=96,104 do for y=96,104 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,blocksSight=false,items={}} end end
    w.creatures={{id=17,name='Troll',kind='monster',healthPercent=100,removed=false,x=101,y=100,z=7}}
    return p,Hunt.session(),w
end
local p,s,w=fixture(1000);Hunt.validate(p)
local a=Hunt.next(p,s,w,0)
check(a.kind=='spell' and a.key=='4' and a.index==2,'uses the highest-mana ready spell first')
Hunt.spellResult(p,s,a,0,w)
p,s,w=fixture(500);Hunt.validate(p);a=Hunt.next(p,s,w,0)
check(a.kind=='spell' and a.key=='F' and a.index==1,'falls back to the lower threshold when mana is below the higher one')
p,s,w=fixture(1000);Hunt.validate(p);s.spellTimes[2]=1000;a=Hunt.next(p,s,w,0)
check(a.kind=='spell' and a.key=='F' and a.index==1,'falls back while the high-mana spell is cooling down')
bot.log(count..' spell mana priority tests passed')
