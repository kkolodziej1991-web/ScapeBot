local function tile(w,x,y)
    for _,t in ipairs(w.tiles) do if t.x==x and t.y==y then return t end end
end
local function fixture()
    local p={targetMode='listed',targets={'Troll'},attackRange=3,experimentalKiting=true,kiteDistance=3,
        diagonalWalking=false,lootBeforeRoute=true,lootDistance=8,loot={enabled=true,mode='rightClick'},
        skin={enabled=true,key='1',corpseIds={123}},route={{x=110,y=90,z=7}}}
    local w={player={x=100,y=100,z=7,health=100,maxHealth=100,mana=0,walking=false},targetId=0,creatures={},tiles={}}
    for y=89,106 do for x=98,112 do
        w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,stepable=true,blocksSight=false,items={}}
    end end
    local c={x=100,y=104,z=7,id=123,instance='committed-body',targetName='Troll',looted=true,expires=600000}
    tile(w,100,104).items={{id=c.id,instance=c.instance,corpse=true,container=true}}
    local s=Hunt.session();s.routeStartResolved=true;s.queue={c}
    return p,s,w,c
end

-- Reproduce the live shape: move away from a waypoint toward a corpse, observe
-- the adjacent position while still walking, then defer one gesture turn.
-- A transient threat guard must not turn arrival into a 500 ms corpse cooldown
-- that sends the route in the opposite direction before the next observation.
local p,s,w,c=fixture()
assert(Hunt.next(p,s,w,0).key=='DOWN','the fixture commits a short loot/skin approach away from the waypoint')
for y=101,102 do
    w.player.y=y;w.player.walking=true
    assert(Hunt.next(p,s,w,(y-100)*100).key=='DOWN','the pending approach keeps its selected corpse while movement advances')
end
w.player.y=103;w.player.walking=true
assert(Hunt.next(p,s,w,300).kind=='wait','arrival waits for actual movement settlement')
w.player.walking=false
w.creatures={{id=900,name='Bat',kind='monster',healthPercent=100,x=101,y=102,z=7}}
local a=Hunt.next(p,s,w,400)
assert(a.kind=='wait' and not c.retryAt and s.localPickup and s.localPickup.corpse==c,
    'one deferred adjacent gesture keeps the committed approach instead of releasing it into route/loot oscillation')
w.creatures={}
a=Hunt.next(p,s,w,500)
assert(a.kind=='skin' and a.corpse==c,'the first settled safe observation finishes the intended interaction without walking away')
bot.log('PASS: committed corpse approach survives movement settlement and one deferred gesture without opposite route movement')

p,s,w,c=fixture();Hunt.next(p,s,w,0)
w.player.y=103;w.player.walking=false
w.creatures={{id=900,name='Bat',kind='monster',healthPercent=100,x=101,y=102,z=7}}
assert(Hunt.next(p,s,w,100).kind=='wait','an unavailable adjacent action gets a bounded fresh-observation hold')
a=Hunt.next(p,s,w,400)
assert(a.kind=='log' and c.retryAt==5400 and not s.localPickup and not c.skinned,
    'a persistently blocked interaction defers without claiming completion or trapping the route')
assert(Hunt.next(p,s,w,500).key=='UP' and #s.queue==1,'the retained blocked task releases movement toward the waypoint')

p,s,w,c=fixture();Hunt.next(p,s,w,0)
local old=s.localPickup.approach
tile(w,old.x,old.y).walkable=false;tile(w,old.x,old.y).stepable=false
w.player.y=101
a=Hunt.next(p,s,w,100)
assert(a.kind=='step' and a.corpse==c and s.localPickup.approach and
    (s.localPickup.approach.x~=old.x or s.localPickup.approach.y~=old.y),'fresh terrain can replace a blocked interaction cell without changing the corpse')

p,s,w,c=fixture();Hunt.next(p,s,w,0)
w.player.y=101
for _,t in ipairs(w.tiles) do if t.y==102 then t.walkable=false;t.stepable=false end end
a=Hunt.next(p,s,w,100)
assert(a.kind=='wait' and not s.localPickup.approach,'a disconnected committed cell is released for a bounded fresh approach search')
a=Hunt.next(p,s,w,200)
assert(a.kind=='step' and a.key=='UP' and c.retryAt>200 and not c.skinned,'an unreachable corpse cannot monopolize navigation after replanning')

p,s,w,c=fixture();Hunt.next(p,s,w,0)
w.healingBlocksMovement=true
assert(Hunt.next(p,s,w,100).reason=='healing recovery' and s.localPickup,'healing preempts the approach without losing its selected work')
w.healingBlocksMovement=false
w.targetId=17;w.creatures={{id=17,name='Troll',kind='monster',healthPercent=100,x=101,y=100,z=7}}
a=Hunt.next(p,s,w,200)
assert(a.kind~='loot' and a.kind~='skin','a committed loot approach cannot override nearby combat pressure')
bot.log('PASS: approach commitment remains bounded, replans fresh obstructions and preserves healing/combat priority')
