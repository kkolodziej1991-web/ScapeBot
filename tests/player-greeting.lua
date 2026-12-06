local p={greetPlayers=true,route={{x=103,y=100,z=7}},attackSpells={{enabled=true,key='4',mana=0,cooldownMs=1,range=6,minTargets=1,onlyWhenNoMonsters=true}}}
local w={player={name='Syndra',x=100,y=100,z=7,health=100,maxHealth=100,mana=1000,maxMana=1000,walking=false},targetId=0,creatures={{id=77,name='Runara',kind='player',healthPercent=100,x=101,y=100,z=7,removed=false}},tiles={}}
for y=98,102 do for x=98,104 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,items={}} end end
local s=Hunt.session(); Hunt.next(p,s,w,0); Hunt.next(p,s,w,1000)
local action=Hunt.next(p,s,w,3001); assert(action.kind=='greet' and action.name=='Runara','visible player greeting wins over a quiet spell after three seconds')
assert(Hunt.next(p,s,w,4000).kind~='greet','the same player is not scheduled twice in one hunt')
bot.log('PASS: player greeting takes priority over idle spells and remains once per hunt')
