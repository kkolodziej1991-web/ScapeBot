local function check(ok,message) assert(ok,message); bot.log('PASS: '..message) end
local function world()
 local w={player={x=100,y=100,z=7,health=245,maxHealth=245,mana=0,walking=false},targetId=0,creatures={},tiles={}}
 for y=98,102 do for x=98,104 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,blocksSight=false,items={}} end end
 return w
end
local function monster(id) return {id=id,name='Minotaur',kind='monster',healthPercent=100,x=101,y=100,z=7,removed=false} end
local function tile(w,x,y) for _,t in ipairs(w.tiles) do if t.x==x and t.y==y then return t end end end
local w,s,action
w=world(); s=Hunt.session()
local strictLoot={lootBeforeRoute=true,lootDistance=6,loot={enabled=true,mode='rightClick'},route={{x=104,y=100,z=7}}}
for x=96,97 do w.tiles[#w.tiles+1]={x=x,y=100,z=7,walkable=true,blocksSight=false,items={}} end
local mustLoot={x=96,y=100,z=7,id=123,instance='strict-behind',expires=600000}
s.queue={mustLoot}; tile(w,96,100).items={{id=123,instance=mustLoot.instance,corpse=true}}
check(Hunt.next(strictLoot,s,w,0).key=='LEFT','loot-before-route permits backtracking beyond the normal detour budget')
mustLoot.retryAt=10000
check(Hunt.next(strictLoot,s,w,100).key=='RIGHT' and s.index==1 and #s.queue==1,'loot-before-route continues toward the waypoint during a pickup cooldown and retains the corpse')
w.creatures={monster(17)}
check(Hunt.next(strictLoot,s,w,500).key=='SPACE','new combat still interrupts mandatory looting')
w=world(); s=Hunt.session(); strictLoot.route={{x=100,y=100,z=7}}
local stackedBody={x=101,y=100,z=7,id=123,instance='strict-stack',expires=600000}
s.queue={stackedBody}; tile(w,101,100).items={{id=123,instance=stackedBody.instance,corpse=true},{id=124,instance='top',corpse=true}}
action=Hunt.next(strictLoot,s,w,0)
check(action.kind~='lootStack' and action.kind~='moveCorpse','mandatory loot never clicks or drags an unidentified top item')
check(stackedBody.routeDeferUntil==30000 and #s.queue==1 and not stackedBody.looted,'ambiguous stack retains loot without trapping mandatory route waiting')
w=world(); s=Hunt.session(); strictLoot.route={{x=100,y=100,z=7}}
s.queue={{x=100,y=100,z=7,id=123,instance='under-self',expires=600000}}
tile(w,100,100).items={{id=123,instance='under-self',corpse=true}}
action=Hunt.next(strictLoot,s,w,0)
check(action.kind=='loot' and action.corpse==s.queue[1],'mandatory loot opens an exposed underfoot corpse without leaving the route endpoint')
Hunt.result(strictLoot,s,action,'pending',0,w)
check(Hunt.next(strictLoot,s,w,50).kind=='loot','route endpoint retains the underfoot transaction until acknowledged')
Hunt.result(strictLoot,s,action,'complete',100,w)
check(Hunt.next(strictLoot,s,w,150).kind=='done','route endpoint finishes only after the underfoot transaction is complete')
w=world(); s=Hunt.session()
s.queue={{x=101,y=100,z=7,id=123,instance='last-body',expires=600000}}
tile(w,101,100).items={{id=123,instance='last-body',corpse=true}}
action=Hunt.next(strictLoot,s,w,0)
check(action.kind=='loot','mandatory mode loots adjacent final corpse')
Hunt.result(strictLoot,s,action,true,0)
check(Hunt.next(strictLoot,s,w,100).kind=='done','route finishes once remaining corpse interaction is completed')
