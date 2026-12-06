local count=0
local function check(ok,message) assert(ok,message);count=count+1;bot.log('PASS: spell target count '..message) end
local function fixture(minimum)
    local p={targetMode='all',route={{x=104,y=100,z=7}},attackRange=6,attackSpells={{enabled=true,key='F',mana=25,cooldownMs=1000,range=3,minTargets=minimum}}}
    local w={player={x=100,y=100,z=7,health=245,maxHealth=245,mana=100},targetId=1,creatures={},tiles={}}
    for x=96,104 do for y=96,104 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,blocksSight=false,items={}} end end
    local function mob(id,x,y,name) return {id=id,name=name or 'Larva',kind='monster',healthPercent=100,removed=false,x=x,y=y,z=7} end
    w.creatures={mob(1,101,100)}
    return p,Hunt.session(),w,mob
end
local p,s,w,mob=fixture(2)
Hunt.validate(p)
check(Hunt.next(p,s,w,0).kind~='spell','waits while only one permitted monster is in range')
w.creatures[#w.creatures+1]=mob(2,102,100)
check(Hunt.next(p,s,w,100).key=='F','casts as soon as the configured second monster enters range')
p,s,w,mob=fixture(2);w.creatures[#w.creatures+1]=mob(2,104,100)
check(Hunt.next(p,s,w,0).kind~='spell','does not count a monster outside the individual spell range')
p,s,w,mob=fixture(2);w.creatures[#w.creatures+1]=mob(2,103,100)
for _,tile in ipairs(w.tiles) do if tile.x==102 and tile.y==100 then tile.walkable=false;tile.blocksSight=true end end
check(Hunt.next(p,s,w,0).kind~='spell','does not count a monster behind a sight-blocking tile')
p,s,w,mob=fixture(nil)
check(Hunt.next(p,s,w,0).key=='F','existing spells without a minimum keep the one-target behavior')
p,s,w,mob=fixture(2);p.targetMode='listed';p.targets={'Larva'};w.creatures[#w.creatures+1]=mob(2,102,100,'Dragon')
check(Hunt.next(p,s,w,0).kind~='spell','does not count a monster excluded by the hunt target list')
bot.log(count..' spell target count tests passed')
