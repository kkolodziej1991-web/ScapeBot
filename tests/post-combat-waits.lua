local count=0
local function check(ok,message) assert(ok,message);count=count+1;bot.log('PASS: post-combat waits '..message) end
local function fixture()
    local p={targetMode='all',focusTarget=true,attackRange=6,lootDistance=10,lootBeforeRoute=true,
        loot={enabled=true},skin={enabled=false},route={{x=106,y=100,z=7}}}
    local mob={id=17,name='Wyvern',kind='monster',healthPercent=10,x=101,y=100,z=7}
    local w={player={x=100,y=100,z=7,health=100,maxHealth=100,mana=100},creatures={mob},targetId=17,tiles={}}
    for y=96,104 do for x=94,110 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,items={}} end end
    return p,Hunt.session(),w,mob
end
local function tile(w,x,y) for _,t in ipairs(w.tiles) do if t.x==x and t.y==y then return t end end end
local function body(instance,id) return {id=id or 6301,instance=instance,corpse=false,container=true} end
local function disappear(w) w.creatures={};w.targetId=0 end

local p,s,w,mob=fixture();Hunt.next(p,s,w,0);disappear(w)
tile(w,101,100).items={body('fresh')}
local a=Hunt.next(p,s,w,100)
check(a.kind=='loot' and a.corpse.instance=='fresh' and not s.focus,'new Wyvern container at the last observed tile can be looted in the first decision instead of waiting one second')
check(string.find(table.concat(s.diagnostics,' '),'new corpse/container at last seen position',1,true)~=nil,'early focus release records the observed evidence')

p,s,w,mob=fixture();mob.x=105;Hunt.next(p,s,w,0);disappear(w)
tile(w,105,100).items={body('fleeing-body')}
a=Hunt.next(p,s,w,100)
check(a.kind=='step' and a.corpse and a.corpse.instance=='fleeing-body' and not s.focus,'a pursued target with fresh corpse evidence starts its pickup without the three-second grace')

p,s,w,mob=fixture();Hunt.next(p,s,w,0);w.creatures={};tile(w,101,100).items={body('stale-selection')}
check(Hunt.next(p,s,w,100).key=='COMMA' and not s.focus,'fresh corpse evidence clears a stale selected pointer before looting')
w.targetId=0
check(Hunt.next(p,s,w,150).kind=='loot','cleared selection proceeds directly to the observed corpse')

p,s,w,mob=fixture();tile(w,101,100).items={body('old')};Hunt.next(p,s,w,0);disappear(w)
Hunt.next(p,s,w,100)
check(s.focus and s.focus.id==17,'an already present corpse does not prove the focused monster disappeared into a corpse')
tile(w,101,100).items={body('reloaded')};Hunt.next(p,s,w,200)
check(s.focus and s.focus.id==17,'pointer replacement without a container-count increase does not release focus')
tile(w,101,100).items={body('decayed',6302)};Hunt.next(p,s,w,300)
check(s.focus and s.focus.id==17,'decay to a different item ID without another container does not release focus')
tile(w,101,100).items={body('decayed',6302),body('new-on-top')}
Hunt.next(p,s,w,400)
check(not s.focus,'a new container on top of an existing corpse ends the missing-target grace')

p,s,w,mob=fixture();Hunt.next(p,s,w,0);disappear(w);tile(w,102,100).items={body('elsewhere')}
Hunt.next(p,s,w,100)
check(s.focus and s.focus.id==17,'a new container on another tile cannot release focus')
p,s,w,mob=fixture();Hunt.next(p,s,w,0);tile(w,101,100).items={body('while-alive')}
Hunt.next(p,s,w,100)
check(s.focus and s.focus.id==17,'visible living target retains focus regardless of ground changes')
p,s,w,mob=fixture();Hunt.next(p,s,w,0);disappear(w);tile(w,101,100).items={body('ordinary-bag',2853)}
Hunt.next(p,s,w,100)
check(s.focus and s.focus.id==17,'a newly dropped ordinary bag cannot short-circuit focus grace')
p,s,w,mob=fixture();Hunt.next(p,s,w,0);s.observedMonsters[17].containerCount=nil
disappear(w);tile(w,101,100).items={body('unknown-baseline')};Hunt.next(p,s,w,100)
check(s.focus and s.focus.id==17,'an unknown prior tile stack cannot be treated as newly appearing corpse evidence')

p,s,w,mob=fixture();Hunt.next(p,s,w,0);disappear(w);tile(w,101,100).items={body('healing-body')};w.healingBlocksMovement=true
check(Hunt.next(p,s,w,100).kind=='wait' and s.focus.id==17,'healing keeps priority over fresh corpse handling')
w.healingBlocksMovement=false;s.corpseHold={stage='skin',untilTime=700}
check(Hunt.next(p,s,w,200).kind=='wait' and s.focus.id==17,'an unfinished skin input keeps its settlement guard')
s.corpseHold=nil
check(Hunt.next(p,s,w,300).kind=='loot','pickup resumes immediately after the protected input')

local function pendingCase(x,y,z)
    local p,s,w=fixture();p.focusTarget=false;disappear(w)
    p.route={{x=100,y=100,z=7,transition={key='UP',toZ=6}},{x=100,y=99,z=6}}
    s.pending={{target={id=19,name='Wyvern',x=x,y=y,z=z},baseline={},waitUntil=2500,untilTime=120000}}
    return p,s,w
end
p,s,w=pendingCase(120,100,7)
check(Hunt.next(p,s,w,100).stairs and #s.pending==1,'unloaded last position stays queued without blocking stairs for 2.5 seconds')
p,s,w=pendingCase(101,100,8)
check(Hunt.next(p,s,w,100).stairs and #s.pending==1,'a last position on another floor does not block the route')
p,s,w=pendingCase(106,100,7);p.lootDistance=3
check(Hunt.next(p,s,w,100).stairs and #s.pending==1,'an observation outside pickup distance does not block a transition')
p,s,w=pendingCase(101,100,7)
check(Hunt.next(p,s,w,100).reason=='corpse evidence before transition or route end','nearby loaded last position retains the bounded evidence wait')
check(Hunt.next(p,s,w,2500).stairs and #s.pending==1,'nearby evidence wait expires without discarding the background search')
p,s,w=pendingCase(120,100,7);p.route={{x=100,y=100,z=7}};s.returning=true
check(Hunt.next(p,s,w,100).kind=='done' and #s.pending==1,'out-of-view observations do not hold the completed return leg')

p,s,w,mob=fixture();p.focusTarget=false;p.lootDistance=3;disappear(w)
local c={x=103,y=100,z=7,id=6301,instance='pickup',expires=100000}
s.queue={c};tile(w,103,100).items={body(c.instance)}
check(Hunt.next(p,s,w,0).corpse==c,'fixture starts a normal local pickup')
p.attackSpells={{enabled=true,key='F',mana=25,cooldownMs=1000,range=6}};w.targetId=17;mob.x=100;mob.y=103;w.creatures={mob}
check(Hunt.next(p,s,w,100).key=='F','combat interrupts the planned pickup')
check(Hunt.next(p,s,w,12000).key=='F','combat can continue beyond the pickup movement budget')
disappear(w);a=Hunt.next(p,s,w,12500)
check(a.kind=='step' and a.corpse==c and not c.retryAt,'combat time cannot create a five-second loot retry cooldown')
w.healingBlocksMovement=true
Hunt.next(p,s,w,12600);Hunt.next(p,s,w,20000)
w.healingBlocksMovement=false;a=Hunt.next(p,s,w,20100)
check(a.kind=='step' and a.corpse==c and not c.retryAt,'healing time also stays outside the pickup movement budget')
for now=20200,23000,100 do a=Hunt.next(p,s,w,now) end
check(c.retryAt and c.retryAt>23000 and not s.localPickup,'actual unsuccessful pickup movement still has a bounded retry')
check(c.pickupTimedOutAt and c.pickupTimedOutAt>=20200,'a real pickup timeout records when its movement budget was exhausted')
bot.log(count..' post-combat wait tests passed')
