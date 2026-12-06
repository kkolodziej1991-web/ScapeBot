local function check(ok,message) assert(ok,message);bot.log('PASS: '..message) end
local function fixture()
    local p={attackRange=6,lootDistance=3,loot={enabled=true,mode='rightClick'},skin={enabled=false},route={{x=104,y=100,z=7}}}
    local w={player={x=100,y=100,z=7,health=245,maxHealth=245,mana=0},targetId=0,creatures={},tiles={}}
    for x=98,104 do for y=98,102 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,stepable=true,blocksSight=false,items={}} end end
    return p,Hunt.session(),w
end
local function tile(w,x,y) for _,t in ipairs(w.tiles) do if t.x==x and t.y==y then return t end end end
local function corpse(w,x,y,id)
    local c={x=x,y=y,z=7,id=18190,instance=id,targetName='Pirate Buccaneer',expires=600000}
    tile(w,x,y).items={{id=c.id,instance=id,container=true}};return c
end
local p,s,w=fixture()
check(Hunt.next(p,s,w,0).key=='RIGHT','route initially takes its shortest loaded path')
w.failedStep={x=100,y=100,z=7,key='RIGHT',sequence=1}
local firstRetry=Hunt.next(p,s,w,400);local secondRetry=Hunt.next(p,s,w,401)
check(firstRetry.kind=='step' and secondRetry.key~='RIGHT' and s.failedMoves['101:100:7'].untilTime==1900,'one unconfirmed input immediately avoids the failed destination while retaining a short retry window')
w.failedStep.sequence=2
local a=Hunt.next(p,s,w,850)
check(a.kind=='step' and a.key~='RIGHT' and s.failedMoves['101:100:7'].untilTime==4850,'two confirmed no-progress inputs extend the failed-destination quarantine')
check(tile(w,101,100).walkable and tile(w,101,100).stepable and s.terrain['101:100:7'].walkable,'temporary planning exclusions never corrupt live or remembered map flags')
Hunt.next(p,s,w,900)
check(s.failedMoves['101:100:7'].untilTime==4850,'reusing a snapshot never counts the same failure twice')
w.failedStep=nil
check(Hunt.next(p,s,w,4900).key=='RIGHT','temporary movement exclusion expires and allows a recovered passage')

p,s,w=fixture();w.failedStep={x=100,y=100,z=7,key='RIGHT',sequence=1};Hunt.next(p,s,w,0)
w.player.x=101;w.failedStep.sequence=2;Hunt.next(p,s,w,500)
check(s.failedMoves['101:100:7']==nil,'late movement acknowledgement clears a suspected blocked tile')
p,s,w=fixture();w.healingBlocksMovement=true;w.failedStep={x=100,y=100,z=7,key='RIGHT',sequence=1};Hunt.next(p,s,w,0)
check(next(s.failedMoves)==nil,'healing interruptions do not create movement obstacles')

p,s,w=fixture();w.player.walking=true;w.failedStep={x=100,y=100,z=7,key='RIGHT',sequence=1,timeout=true}
Hunt.next(p,s,w,0)
check(s.failedMoves['101:100:7']~=nil,'a native movement timeout quarantines the destination even if the client walking flag is stale')

p,s,w=fixture();local first=corpse(w,101,100,'first');local opened=corpse(w,100,101,'opened');s.queue={first,opened}
Hunt.result(p,s,{kind='loot',corpse=opened},'pending',0)
Hunt.result(p,s,{kind='loot',corpse=first},'busy',10)
check(not first.lootPending and opened.lootPending,'a busy transaction does not mark another corpse as already opened')
a=Hunt.next(p,s,w,400)
check(a.kind=='loot' and a.corpse==opened,'owned open corpse is resumed before an earlier queued adjacent corpse')
Hunt.result(p,s,a,'complete',410)
check(Hunt.next(p,s,w,600).corpse==first,'finishing an open container releases the next queued corpse')

p,s,w=fixture();local moved=corpse(w,100,100,'under-player');moved.movedByBot=0
opened=corpse(w,101,100,'open-before-drag');s.queue={moved,opened}
Hunt.result(p,s,{kind='loot',corpse=opened},'pending',0)
a=Hunt.next(p,s,w,200)
check(a.kind=='loot' and a.corpse==opened,'pending container transfer completes before stepping away to expose a different corpse')

p,s,w=fixture();p.lootBeforeRoute=true;p.route={{x=100,y=102,z=7}}
for y=98,102 do tile(w,101,y).walkable=false;tile(w,101,y).stepable=false;tile(w,101,y).blocksSight=true end
local unreachable=corpse(w,102,100,'other-room');s.queue={unreachable}
a=Hunt.next(p,s,w,0)
check(a.kind=='step' and #s.queue==1 and unreachable.routeDeferUntil==1500,'unreachable corpse in another room remains queued without freezing the strict-loot route')
tile(w,101,100).walkable=true;tile(w,101,100).stepable=true;tile(w,101,100).blocksSight=false
a=Hunt.next(p,s,w,1600)
check(a.kind=='step' and a.corpse==unreachable and a.key=='RIGHT','deferred corpse is approached when its room becomes reachable')

p,s,w=fixture()
local target={id=17,name='Minotaur Mage',kind='monster',healthPercent=100,removed=false,x=102,y=100,z=7}
w.creatures={target};w.targetId=17;Hunt.next(p,s,w,0)
a=Hunt.next(p,s,w,21001)
check(a.key=='COMMA' and s.wallTargets[17].noProgress,'no damage progress clears the stuck target and preserves the hunt')
check(Hunt.deferred(p,s,w,target,21002),'clear line of sight alone cannot immediately undo a no-progress cooldown')
w.targetId=0
a=Hunt.next(p,s,w,22000)
check(a.kind~='stop' and a.key~='SPACE','route can continue while a nonproductive target is deferred')
check(not Hunt.deferred(p,s,w,target,26002),'nonproductive target becomes eligible after bounded cooldown')
p,s,w=fixture();w.player.health=0
check(Hunt.next(p,s,w,0).kind=='stop','combat fallback does not weaken the emergency health stop')
p,s,w=fixture();Hunt.configure(p,{});w.player.health=0
check(Hunt.next(p,s,w,0).kind=='stop','configured LIVE profile still stops immediately after death')

-- Four eligible corpses exercise the spatial index; tied adjacent choices
-- must keep the existing queue order and route-detour policy.
for _,strict in ipairs({false,true}) do
    p,s,w=fixture();p.lootDistance=6;p.lootBeforeRoute=strict
    local bodies={corpse(w,102,99,'tie-first'),corpse(w,102,101,'tie-second'),corpse(w,104,99,'far-first'),corpse(w,104,101,'far-second')}
    s.queue=bodies;a=Hunt.next(p,s,w,0)
    check(a.kind=='step' and a.key=='RIGHT' and a.corpse==bodies[1],'larger loot queue selects the closest equal-cost corpse in queue order; strict='..tostring(strict))
    s=Hunt.session();s.queue={bodies[2],bodies[1],bodies[3],bodies[4]};a=Hunt.next(p,s,w,0)
    check(a.corpse==bodies[2],'changing queue order changes only the equal-cost pickup preference; strict='..tostring(strict))
end
p,s,w=fixture();p.lootDistance=6;p.lootBeforeRoute=true;p.route={{x=100,y=102,z=7}}
s.queue={corpse(w,102,99,'wall1'),corpse(w,102,101,'wall2'),corpse(w,104,99,'wall3'),corpse(w,104,101,'wall4')}
for y=98,102 do local t=tile(w,101,y);t.walkable=false;t.stepable=false;t.blocksSight=true end
a=Hunt.next(p,s,w,0)
check(a.kind=='step' and a.key=='DOWN' and #s.queue==4,'large unreachable loot queue releases the route without dropping any corpse')
for _,c in ipairs(s.queue) do check(c.routeDeferUntil==1500,'each unreachable corpse retains its bounded retry') end
