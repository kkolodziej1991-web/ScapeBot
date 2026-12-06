local function check(ok,message) assert(ok,message);bot.log('PASS: special loot '..message) end
local p={loot={enabled=true},skin={enabled=false},lootBeforeRoute=true,lootDistance=6,route={{x=105,y=100,z=7}}}
local w={player={x=100,y=100,z=7,health=100,maxHealth=100},targetId=0,creatures={},tiles={}}
for x=96,106 do for y=98,102 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,stepable=true,items={}} end end
local function corpse(x,id,priority)
 local c={x=x,y=100,z=7,id=6000,instance=id,expires=600000,targetName=priority and 'Forsaken Goblin' or 'Goblin',lootPriority=priority}
 for _,t in ipairs(w.tiles) do if t.x==x and t.y==100 then t.items={{id=c.id,instance=id,container=true}} end end
 return c
end
local normal=corpse(102,'normal',false);local special=corpse(97,'special',true)
local s=Hunt.session();s.queue={normal,special}
local a=Hunt.lootStep(p,s,w,0,p.route[1])
check(a and a.kind=='step' and a.key=='LEFT' and a.corpse==special,'prefers a reachable special corpse within the configured loot radius')
special.retryAt=1000;s.localPickup=nil
a=Hunt.lootStep(p,s,w,1,p.route[1])
check(a and a.kind=='step' and a.key=='RIGHT' and a.corpse==normal,'uses ordinary corpses while a special corpse is cooling down')

-- Special priority must work independently of the global loot-before-route
-- option. A normal adjacent body must not consume the next action while a
-- reachable special corpse is waiting behind the player.
p.lootBeforeRoute=false
local nearNormal=corpse(101,'near-normal',false);local farSpecial=corpse(96,'far-special',true)
s=Hunt.session();s.queue={nearNormal,farSpecial}
a=Hunt.next(p,s,w,10)
check(a and a.kind=='step' and a.key=='LEFT' and a.corpse==farSpecial,
 'reachable special corpse preempts an adjacent normal corpse and a forward route without global strict loot')
