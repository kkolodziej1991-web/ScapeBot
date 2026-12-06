local count=0
local function check(ok,name) assert(ok,name);count=count+1;bot.log('PASS: floor recovery '..name) end
local function setup(z)
    local p={route={
        {x=100,y=100,z=7,transition={key='DOWN',toZ=8}},
        {x=103,y=100,z=8},
        {x=104,y=100,z=8,transition={key='UP',toZ=7}},
        {x=100,y=101,z=7}},rounds=3,returnToStart=true,skin={enabled=false}}
    local s=Hunt.session();s.round=2
    local w={player={x=100,y=100,z=z or 8,health=200,maxHealth=200,mana=500,walking=false},targetId=0,creatures={},tiles={}}
    for y=98,102 do for x=98,104 do w.tiles[#w.tiles+1]={x=x,y=y,z=w.player.z,walkable=true,stepable=true,items={}} end end
    return p,s,w
end
local p,s,w=setup()
local pending={x=101,y=100,z=7,id=4272,instance='pending',targetName='Minotaur',expires=1000000}
local completed={x=102,y=100,z=7,id=4273,instance='done',looted=true,skinned=true,rememberUntil=1000000}
s.queue={pending};s.completedCorpses={completed};s.handled['done:4273']=true
local a=Hunt.next(p,s,w,0)
check(a.kind=='log' and a.message:find('expected floor 7') and s.floorRecovery and s.index==1,'unexpected floor starts a diagnostic recovery instead of ending the hunt')
a=Hunt.next(p,s,w,50)
check(a.kind=='wait' and s.index==1,'a single new-floor observation cannot advance the route')
a=Hunt.next(p,s,w,100)
check(a.kind=='log' and s.index==2 and s.round==2 and not s.floorRecovery,'settled repeated floor observation rejoins the next connected route leg without adding a round')
check(#s.queue==1 and s.queue[1]==pending and s.completedCorpses[1]==completed and s.handled['done:4273'],'pending loot and completed loot/skin identities survive recovery')
check(Hunt.next(p,s,w,150).key=='RIGHT','normal guarded route movement resumes after rejoining')
p,s,w=setup();w.player.walking=true
Hunt.next(p,s,w,0);a=Hunt.next(p,s,w,10000)
check(a.kind=='wait' and s.index==1,'movement must settle even after a long recovery wait')
w.player.walking=false;a=Hunt.next(p,s,w,10025)
check(a.kind=='log' and s.index==2,'recovery resumes as soon as the floor settles')
p,s,w=setup();Hunt.next(p,s,w,0);w.player.z=7
for _,t in ipairs(w.tiles) do t.z=7 end
a=Hunt.next(p,s,w,50)
check(a.kind=='log' and not s.floorRecovery and s.index==1,'a transient floor read returning to the expected floor preserves the original waypoint')
p,s,w=setup(9);Hunt.next(p,s,w,0)
for _,now in ipairs({100,200,5000,15000,60000,600000}) do
    a=Hunt.next(p,s,w,now)
    check((a.kind=='wait' or a.kind=='log') and s.index==1 and s.round==2,'unrecorded floor remains active without invented movement at '..now..' ms')
end
w.player.z=8;for _,t in ipairs(w.tiles) do t.z=8 end
Hunt.next(p,s,w,600025);Hunt.next(p,s,w,600125)
check(s.index==2 and not s.floorRecovery,'a later known floor releases recovery even after a long wait')
p,s,w=setup();s.index=3;w.player.z=7;for _,t in ipairs(w.tiles) do t.z=7 end
Hunt.next(p,s,w,0);Hunt.next(p,s,w,100)
check(s.index==4,'repeated floors prefer the next connected route segment over wrapping to its earlier visit')
p,s,w=setup(7);s.index=2
for _,t in ipairs(w.tiles) do t.z=7 end
a=Hunt.next(p,s,w,0)
check(a.kind=='log' and s.floorRecovery and s.index==2,'return to a just-completed stair source first enters confirmed recovery')
a=Hunt.next(p,s,w,100)
check(a.kind=='log' and s.index==1 and a.message:find('previous stair source'),'stair rebound re-arms its transition instead of walking back to an earlier waypoint')
a=Hunt.next(p,s,w,150)
check(a.kind=='step' and a.key=='DOWN' and a.stairs and s.transition,'re-armed stair uses the recorded transition through normal guarded input')
p,s,w=setup();p.route[3].x=99
for _,t in ipairs(w.tiles) do if t.x==101 then t.walkable=false;t.stepable=false end end
Hunt.next(p,s,w,0);Hunt.next(p,s,w,100)
check(s.index==3,'a disconnected room is not chosen merely because its waypoint has the same floor')
a=Hunt.next(p,s,w,150)
check(a.kind=='step' and a.key=='LEFT' and not a.stairs,'recovery walks to the recorded stair approach before using its direction')
w.player.x=99;a=Hunt.next(p,s,w,200)
check(a.kind=='step' and a.key=='UP' and a.stairs,'only the recorded stair key is used after observing the exact approach tile')
p,s,w=setup();p.route[2].x=120;p.route[3].x=121
Hunt.next(p,s,w,0);Hunt.next(p,s,w,100)
check(s.index==2,'a distant recorded waypoint can rejoin through a known approach')
check(Hunt.next(p,s,w,150).key=='RIGHT','the distant approach still sends only a step on loaded terrain')
p,s,w=setup();w.tiles={}
Hunt.next(p,s,w,0);a=Hunt.next(p,s,w,100)
check(a.kind=='wait' and s.floorRecovery and s.index==1,'an empty map never invents an approach')
p,s,w=setup();w.targetId=17;w.creatures={{id=17,kind='monster',name='Minotaur',x=101,y=100,z=8,healthPercent=100}}
p.attackSpells={{enabled=true,key='F',range=6,mana=10,cooldownMs=1000}};p.attackRange=6
Hunt.next(p,s,w,0);a=Hunt.next(p,s,w,100)
check(a.kind=='key' and a.key=='COMMA' and not a.spell,'stale attack/chase is cancelled without casting during floor synchronization')
w.targetId=0;Hunt.next(p,s,w,125)
check(s.index==2 and not s.floorRecovery,'a temporary creature obstruction does not prevent route rejoin and normal combat')
p,s,w=setup();Hunt.next(p,s,w,0);p.escapePortalMonsters=true
w.creatures={{id=99,kind='monster',name='Nightmare Portal',x=102,y=100,z=8,healthPercent=100}}
a=Hunt.next(p,s,w,100)
check(s.escape and not s.floorRecovery and not a.spell,'portal retreat overrides ordinary floor recovery')
p,s,w=setup();Hunt.next(p,s,w,0);w.healingBlocksMovement=true
a=Hunt.next(p,s,w,100)
check(a.kind=='wait' and a.reason=='healing recovery' and s.floorRecovery,'healing retains priority throughout recovery')
w.healingBlocksMovement=false;w.player.health=0
check(Hunt.next(p,s,w,200).kind=='stop','death still prevents further input')
p,s,w=setup();s.queue={pending};s.lootOwner=pending;w.lootOwner='101:100:7:4272:pending'
a=Hunt.next(p,s,w,0)
check(a.kind=='cancelLoot' and a.corpse==pending and s.index==1,'an old-floor container is cancelled before any rejoin or movement')
Hunt.result(p,s,{kind='loot',corpse=pending},'deferred',10,w);w.lootOwner=''
Hunt.next(p,s,w,25);Hunt.next(p,s,w,125)
check(s.index==2 and #s.queue==1 and not pending.looted,'cleanup retains unfinished old-floor loot for a later visit')
p,s,w=setup();s.round=2;s.queue={pending};s.restUntil=10000;s.returning=true;s.visitedRoute={};s.passedWaypoint={};s.localPickup={corpse=pending,started=0}
a=Hunt.resume(p,s,w,0)
check(a.kind=='log' and s.floorRecovery,'resume on another floor starts recovery')
Hunt.next(p,s,w,100)
check(s.index==2 and s.round==2 and #s.queue==1 and not s.restUntil and not s.returning and not s.passedWaypoint and not s.visitedRoute and not s.localPickup,'rejoin clears stale navigation state without forgetting corpses or advancing the round')
p,s,w=setup();s.transition={from=p.route[1],toZ=8,deadline=50};w.player.walking=true
a=Hunt.next(p,s,w,100)
check(a.kind=='log' and s.transition,'a slow stair animation reports settlement rather than stopping')
check(Hunt.next(p,s,w,150).kind=='wait','slow stair settlement never repeats the stair key')
w.player.walking=false;Hunt.next(p,s,w,200)
check(s.index==2 and not s.transition,'late stair settlement completes the original transition')
p,s,w=setup();s.transition={from=p.route[1],toZ=8,deadline=1000};w.player.x=120
for _,t in ipairs(w.tiles) do t.x=t.x+20 end
a=Hunt.next(p,s,w,0)
check(a.kind=='log' and s.floorRecovery and not s.transition and s.index==1,'unexpected displacement discards the stale stair and requests recovery without claiming arrival')
p,s,w=setup(9);s.transition={from=p.route[1],toZ=8,deadline=1000}
a=Hunt.next(p,s,w,0)
check(a.kind=='log' and s.floorRecovery and not s.transition and s.index==1,'an unexpected stair floor enters recovery without replaying the old direction')
bot.log('Floor recovery tests passed: '..count..'; fixture maps, no gameplay inputs.')
