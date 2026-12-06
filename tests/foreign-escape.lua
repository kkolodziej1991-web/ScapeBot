local count=0
local function check(ok,name) assert(ok,name);count=count+1;bot.log('PASS: '..name) end
local function world()
    local w={player={x=100,y=100,z=7,health=245,maxHealth=245},targetId=0,creatures={},tiles={}}
    for y=98,102 do for x=98,104 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,stepable=true,items={}} end end
    return w
end
local function monster(id,name) return {id=id,name=name,kind='monster',healthPercent=100,x=102,y=100,z=7,removed=false} end
local function tile(w,x,y) for _,t in ipairs(w.tiles) do if t.x==x and t.y==y then return t end end end
local p={route={{x=98,y=100,z=7},{x=104,y=100,z=7}},escapeForeignMonsters=true,safeMonsterNames={'Troll'},attackRange=6}
Hunt.validate(p)
check(Hunt.safeMonsterName(p,'Troll') and Hunt.safeMonsterName(p,'Ancient Troll') and not Hunt.safeMonsterName(p,'Demon') and not Hunt.safeMonsterName({safeMonsterNames={'Rat'}},'Pirate Buccaneer'),'foreign-monster family matching uses complete name parts')
local w=world();local s=Hunt.session();local ancient=monster(41,'Ancient Troll');w.creatures={ancient}
check(Hunt.next(p,s,w,0).key=='SPACE' and not s.escape,'allowed monster variant remains normal combat')
local portalProfile={route={{x=98,y=100,z=7},{x=104,y=100,z=7}},escapePortalMonsters=true,escapeForeignMonsters=false,attackRange=6}
w=world();s=Hunt.session();w.creatures={monster(50,'Rotworm')}
check(Hunt.next(portalProfile,s,w,0).key=='SPACE' and not s.escape,'portal-only guard leaves ordinary hunt monsters unchanged')
w=world();s=Hunt.session();w.creatures={monster(51,'Fiery Nightmare Portal')}
local portalAction=Hunt.next(portalProfile,s,w,0)
check(portalAction.kind=='step' and portalAction.key=='LEFT' and s.escape and s.escape.cause=='portal' and portalAction.reason:find('Portal%-Rueckzug'),'a visible Nightmare Portal immediately overrides attack and starts retreat')
w.targetId=51;s=Hunt.session();portalAction=Hunt.next(portalProfile,s,w,10)
check(portalAction.kind=='key' and portalAction.key=='COMMA' and s.escape.cause=='portal','portal retreat stops an already selected attack before walking')
w=world();s=Hunt.session();tile(w,102,100).items={{id=24021,instance='spawned-field'}}
portalAction=Hunt.next(portalProfile,s,w,20)
check(portalAction.kind=='step' and portalAction.key=='LEFT' and s.escape and s.escape.name:find('24021'),'the confirmed portal field item triggers retreat even when no portal creature exists')
check(s.portalCooldownUntil==1200020,'portal retreat records a twenty-minute safety deadline from first detection')
w=world();w.player.x=98;s=Hunt.session();s.escape={name='Nightmare Portal field (item 24021)',id=24021,cause='portal',started=0,progressAt=0,clearAttempts=3};s.portalCooldownUntil=1200000
local portalWait=Hunt.next(portalProfile,s,w,600000)
check(portalWait.kind=='log' and s.escape.patrol and s.index==2,'portal cooldown starts an active escape patrol instead of waiting on the dangerous floor')
s.routeStartResolved=true;Hunt.resume(portalProfile,s,w,600001)
check(s.portalCooldownUntil==1200000 and s.escape,'pause/resume preserves the portal safety deadline and active escape')
s.escape.patrol=nil;s.index=1;s.escape.clearSince=0;portalWait=Hunt.next(portalProfile,s,w,1200000)
check(portalWait.kind=='log' and not s.escape,'portal safety wait ends only after the full twenty minutes and the normal clear check')
w=world();s=Hunt.session();tile(w,102,100).items={{id=24022,instance='unrelated-field'}}
check(Hunt.next(portalProfile,s,w,30).kind~='step' or not s.escape,'an unrelated world object does not trigger the portal guard')
w=world();s=Hunt.session();local demon=monster(42,'Demon');w.creatures={demon}
local action=Hunt.next(p,s,w,0)
check(action.kind=='step' and action.key=='LEFT' and s.escape and action.reason:find('Fremdmonster'),'foreign monster immediately starts retreat toward the first waypoint without attacking')
w.targetId=42;s=Hunt.session();action=Hunt.next(p,s,w,0)
check(action.kind=='key' and action.key=='COMMA' and s.escape,'foreign-monster retreat clears an already selected target first')
w=world();s=Hunt.session();demon=monster(42,'Demon');w.creatures={demon};w.healingBlocksMovement=true
check(Hunt.next(p,s,w,0).kind=='wait' and not s.escape,'healing retains priority over starting foreign-monster retreat')
w.healingBlocksMovement=false
check(Hunt.next(p,s,w,25).kind=='step' and s.escape,'foreign-monster retreat starts immediately after healing releases movement')
w=world();s=Hunt.session();demon=monster(42,'Demon');w.creatures={demon}
local corpse={x=101,y=100,z=7,id=123,instance='owned',expires=10000};s.queue={corpse};s.lootOwner=corpse;w.lootOwner='101:100:7:123:owned';tile(w,101,100).items={{id=123,instance='owned',corpse=true}}
check(Hunt.next(p,s,w,0).kind=='cancelLoot' and s.escape,'foreign-monster retreat safely cancels an active loot transaction before moving')
w=world();s=Hunt.session();demon=monster(42,'Demon');w.creatures={demon};tile(w,99,100).walkable=false
check(Hunt.next(p,s,w,0).key=='LEFT','emergency retreat crosses a physically passable damage or object field when it shortens escape')
tile(w,99,100).stepable=false;s=Hunt.session()
check(Hunt.next(p,s,w,0).key=='UP','emergency retreat still routes around a solid obstacle')
w=world();s=Hunt.session();s.escape={name='Demon',id=42,started=0,progressAt=0,clearAttempts=3};w.player.x=98
check(Hunt.next(p,s,w,0).kind=='wait' and s.escape,'retreat waits at the first waypoint for a clear observation window')
check(Hunt.next(p,s,w,3001).kind=='log' and not s.escape and s.index==1,'retreat restarts the route at waypoint one after three clear seconds')
w=world();s=Hunt.session();s.escape={name='Demon',id=42,started=0,progressAt=0,clearAttempts=3};w.player.x=98;demon=monster(42,'Demon');w.creatures={demon}
action=Hunt.next(p,s,w,0)
check(action.kind=='log' and s.escape.patrol and s.index==2,'foreign monster still visible at waypoint one advances the escape to waypoint two')
action=Hunt.next(p,s,w,10)
check(action.kind=='step','escape patrol moves toward the next waypoint instead of waiting at waypoint one')
w.player.x=104;w.creatures={}
check(Hunt.next(p,s,w,100).kind=='wait' and s.escape,'escape patrol checks the reached waypoint after the foreign monster disappears')
check(Hunt.next(p,s,w,3101).kind=='log' and not s.escape and s.index==2,'normal route resumes from the clear waypoint reached by the escape patrol')
w=world();s=Hunt.session();s.escape={name='Nightmare Portal',id=50,cause='portal',started=0,progressAt=0,clearAttempts=3,patrol=true};s.index=2
local patrolMonster=monster(52,'Rotworm');w.creatures={patrolMonster};w.targetId=0
action=Hunt.next(portalProfile,s,w,0)
check(action.kind=='key' and action.key=='SPACE' and action.reason:find('erlaubtes Monster'),'escape patrol still acquires a permitted nearby monster instead of walking past it')
w.targetId=52;action=Hunt.next(portalProfile,s,w,300)
check(action.kind=='step' and s.escape,'selected monster keeps autoattack while escape movement continues instead of repeatedly pressing SPACE')

w=world();s=Hunt.session();local portal=monster(60,'Enraging Nightmare Portal');portal.x=103;patrolMonster=monster(61,'Rotworm');w.creatures={portal,patrolMonster}
action=Hunt.next(portalProfile,s,w,0)
check(action.kind=='key' and action.key=='SPACE' and s.escape and not s.escape.patrol,'initial portal retreat can select an ordinary pursuer for autoattack')
w.targetId=61;action=Hunt.next(portalProfile,s,w,300)
check(action.kind=='step' and action.key=='LEFT','initial retreat keeps moving after selecting a pursuer')

local portalFloors={route={{x=98,y=100,z=7},{x=100,y=100,z=7,transition={key='DOWN',toZ=8}},{x=100,y=100,z=8,transition={key='UP',toZ=7}}},escapePortalMonsters=true,attackRange=6}
w=world();w.player.x=98;s=Hunt.session();s.escape={name='Nightmare Portal',id=60,cause='portal',started=0,progressAt=0,clearAttempts=3,originZ=7};s.portalCooldownUntil=1200000
action=Hunt.next(portalFloors,s,w,100)
check(action.kind=='log' and s.escape.patrol and s.index==2,'portal escape heads toward the next recorded route point after reaching waypoint one')
w.player.x=100;action=Hunt.next(portalFloors,s,w,200)
check(action.kind=='step' and action.stairs and action.key=='DOWN','portal escape uses the recorded transition even after the portal leaves view')
w=world();w.player.x=100;w.player.z=8;for _,t in ipairs(w.tiles) do t.z=8 end
s=Hunt.session();s.escape={name='Nightmare Portal',id=60,cause='portal',started=0,progressAt=0,clearAttempts=3,patrol=true,originZ=7};s.portalCooldownUntil=1200000;s.index=3
action=Hunt.next(portalFloors,s,w,300)
check(action.kind=='wait' and action.reason:find('andere Etage erreicht'),'portal escape may hold only after a recorded floor change with no visible follower')
w.creatures={{id=70,name='Dread Spawn',kind='monster',healthPercent=100,x=102,y=100,z=8,removed=false}}
portalFloors.targetMode='listed';portalFloors.targets={'Wyvern'}
action=Hunt.next(portalFloors,s,w,400)
check(action.kind=='key' and action.key=='SPACE','portal emergency defends against an unmatched non-portal summon instead of treating the new floor as clear')
w.targetId=70;action=Hunt.next(portalFloors,s,w,700)
check(action.kind=='wait' and not action.stairs and action.reason:find('nicht zum Portal zurueckwechseln'),'active escape never follows the recorded return stair back to the portal floor')
w=world();s=Hunt.session();s.index=2;demon=monster(42,'Demon');w.creatures={demon}
local floors={route={{x=100,y=100,z=7},{x=100,y=100,z=7,transition={key='DOWN',toZ=8}},{x=100,y=100,z=8,transition={key='UP',toZ=7}}},escapeForeignMonsters=true,safeMonsterNames={'Troll'}}
w.player.z=8;for _,t in ipairs(w.tiles) do t.z=8 end
action=Hunt.next(floors,s,w,0)
check(action.kind=='step' and action.key=='UP' and action.stairs,'retreat on another floor uses the recorded route transition instead of guessing stairs')
bot.log('Foreign-monster retreat tests passed: '..count..'; fixture maps, no gameplay inputs.')
