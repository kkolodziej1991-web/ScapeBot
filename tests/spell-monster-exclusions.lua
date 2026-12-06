local count=0
local function check(ok,message) assert(ok,message);count=count+1;bot.log('PASS: spell exclusion '..message) end
local function fixture(name,novel)
    local p={targetMode='all',route={{x=104,y=100,z=7}},attackRange=3,
        attackSpells={{enabled=true,key='F',mana=25,cooldownMs=1000,range=3,minTargets=1,blockedTargets={'Minotaur Guard'}}}}
    local w={player={x=100,y=100,z=7,health=245,maxHealth=245,mana=100},targetId=17,creatures={},tiles={}}
    for x=96,104 do for y=96,104 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,blocksSight=false,items={}} end end
    w.creatures={{id=17,name=name,kind='monster',healthPercent=100,removed=false,x=101,y=100,z=7,novelMonster=novel}}
    return p,Hunt.session(),w
end
local function casts(a) return a and (a.kind=='spell' or a.spell~=nil) end

local p,s,w=fixture('Minotaur Guard',false);Hunt.validate(p)
local a=Hunt.next(p,s,w,0)
check(not casts(a) and Hunt.matches(p,w.creatures[1]),'blocks an exact target without removing it from the hunt')

p,s,w=fixture('minotaur guard',false);a=Hunt.next(p,s,w,0)
check(not casts(a),'matches exact names without case sensitivity')

p,s,w=fixture('Infernal Unstoppable Minotaur Guard',true);a=Hunt.next(p,s,w,0)
check(not casts(a),'inherits a base-name exclusion for a confirmed generated variant')

p,s,w=fixture('Infernal Unstoppable Minotaur Guard',false);a=Hunt.next(p,s,w,0)
check(casts(a),'does not infer a variant from ordinary unconfirmed names')

p,s,w=fixture('Troll',false);a=Hunt.next(p,s,w,0)
check(a.kind=='spell' and a.key=='F','continues casting against monsters outside the exclusion list')

p,s,w=fixture('Minotaur Guard',false)
p.attackSpells[2]={enabled=true,key='4',mana=50,cooldownMs=1000,range=3,minTargets=1,blockedTargets={}}
a=Hunt.next(p,s,w,0)
check(a.kind=='spell' and a.key=='4','keeps another spell row available against the same monster')

p,s,w=fixture('Troll',false);p.attackSpells[1].minTargets=2
w.creatures[2]={id=18,name='Minotaur Guard',kind='monster',healthPercent=100,removed=false,x=102,y=100,z=7}
a=Hunt.next(p,s,w,0)
check(not casts(a),'does not count excluded monsters toward a spell minimum')
w.creatures[3]={id=19,name='Wyvern',kind='monster',healthPercent=100,removed=false,x=100,y=102,z=7}
a=Hunt.next(p,s,w,100)
check(casts(a),'casts once enough permitted monsters satisfy the minimum')

p,s,w=fixture('Troll',false);p.attackSpells[1].highestHealth=true
w.creatures[1].healthPercent=50
w.creatures[2]={id=18,name='Minotaur Guard',kind='monster',healthPercent=100,removed=false,x=102,y=100,z=7}
check(SpellTargets.choose(p,s,w,0,p.attackSpells[1],1).id==17,'highest-health targeting skips a healthier excluded monster')

p,s,w=fixture('Minotaur Guard',false);p.spellBlockedTargets={'Minotaur Guard'};p.attackSpells[1].blockedTargets=nil
a=Hunt.next(p,s,w,0)
check(not casts(a),'retains the short-lived global format as a migration fallback')

p,s,w=fixture('Minotaur Guard',false);p.lightSpell={enabled=true,key='^',mana=10,intervalMs=60000}
a=Hunt.next(p,s,w,0)
check(a.kind=='spell' and a.light and a.key=='^','leaves light spells independent from attack exclusions')

bot.log(count..' spell exclusion checks passed')
