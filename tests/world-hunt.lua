local count=0
local function check(ok,name) assert(ok,name); count=count+1; bot.log('PASS: '..name) end
local p={targetMode='listed',targets={'Minotaur'},route={{x=103,y=100,z=7}},rounds=1,skin={enabled=false}}
local function world()
    local w={player={x=100,y=100,z=7,health=245,maxHealth=245},targetId=0,creatures={},tiles={}}
    for y=98,102 do for x=98,104 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,items={}} end end
    return w
end
local function monster(id,hp) return {id=id,name='Minotaur',kind='monster',healthPercent=hp or 100,x=101,y=100,z=7,removed=false} end
local function tile(w,x,y) for _,t in ipairs(w.tiles) do if t.x==x and t.y==y then return t end end end
Hunt.validate(p)
local w=world()
check(Hunt.path(w,p.route[1],0)=='RIGHT','world-coordinate route chooses the direct step')
tile(w,101,100).walkable=false
check(Hunt.path(w,p.route[1],0)=='UP','route goes around a blocked tile')
w=world(); w.creatures={monster(17)}
check(Hunt.path(w,p.route[1],0)=='UP','live creatures block path tiles')
w.tiles={}
check(Hunt.path(w,p.route[1],0)==nil,'unknown terrain is never treated as walkable')
w=world(); w.player.health=50
check(Hunt.next(p,Hunt.session(),w,0).kind=='stop','low HP stops before movement or attack')
w=world(); local c=monster(17); c.kind='player'; w.creatures={c}; w.targetId=17
check(Hunt.next(p,Hunt.session(),w,0).key=='COMMA','selected player is cleared without ending the hunt')
c.kind='npc'; w.targetId=0
check(not Hunt.matches(p,c),'NPC is excluded even with a matching name')
c.kind='monster'; c.removed=true
check(not Hunt.matches(p,c),'removed cached monster is excluded')
c.removed=false; c.name='Dragon'
check(not Hunt.matches(p,c),'other monster species excluded')
w=world(); w.creatures={monster(17)}
local s=Hunt.session()
check(Hunt.next(p,s,w,0).key=='SPACE','matching monster requests attack hotkey')
check(Hunt.next(p,s,w,100).kind=='wait','target acquisition respects cooldown')
for i=1,4 do Hunt.next(p,s,w,i*1000) end
check(Hunt.next(p,s,w,5000).kind=='log','failed target acquisition uses bounded batches without ending the hunt')
s=Hunt.session(); w.targetId=17
check(Hunt.next(p,s,w,0).kind=='wait' and s.index==1,'combat pauses the route without losing its waypoint')
check(Hunt.next(p,s,w,21001).key=='COMMA','no damage progress defers the target instead of ending the hunt')
w.creatures[1].x=103; s=Hunt.session()
check(Hunt.next(p,s,w,0).key=='RIGHT','melee hunt approaches a selected distant monster')
w.creatures[1].x=101
s=Hunt.session(); Hunt.next(p,s,w,0); w.targetId=0; w.creatures={}
Hunt.next(p,s,w,1000); Hunt.next(p,s,w,4000)
check(#s.queue==0,'target disappearance alone never creates a corpse task')
w=world(); w.targetId=17; w.creatures={monster(17)}
s=Hunt.session(); Hunt.next(p,s,w,0)
w.targetId=0; w.creatures={}
tile(w,101,100).items={{id=123,instance='corpse-A',corpse=true}}
Hunt.next(p,s,w,500)
check(#s.queue==1,'new corpse at previous target position is queued')
Hunt.next(p,s,w,1000)
check(#s.queue==1,'the same corpse is queued only once')
w=world(); w.targetId=17; w.creatures={monster(17)}
tile(w,101,100).items={{id=123,instance='old-corpse',corpse=true}}
s=Hunt.session(); Hunt.next(p,s,w,0); w.targetId=0; w.creatures={}; Hunt.next(p,s,w,500)
check(#s.queue==1 and #s.pending==0,'native corpse at last target position is opened even if already visible before target loss')
w=world(); s=Hunt.session()
local skinProfile={targets=p.targets,route=p.route,skin={enabled=true}}
s.queue={{x=101,y=100,z=7,id=123,instance='fresh',expires=10000}}
tile(w,101,100).items={{id=123,instance='fresh',corpse=true}}
local action=Hunt.next(skinProfile,s,w,1000)
check(action.kind=='skin' and #s.queue==1,'adjacent corpse stays queued until input completion')
Hunt.result(skinProfile,s,action,true,1000)
check(#s.queue==1 and Hunt.next(skinProfile,s,w,2000).kind=='step','pending skin verification retains work without pausing route movement')
check(Hunt.next(skinProfile,s,w,4000).kind~='skin' and #s.checks==0 and s.queue[1].lifecycle.skin=='retry','unchanged corpse retries later without immediate repeated skin inputs')
w=world(); s=Hunt.session()
s.queue={{x=103,y=100,z=7,id=123,instance='far',expires=10000}}
tile(w,103,100).items={{id=123,instance='far',corpse=true}}
check(Hunt.next(skinProfile,s,w,1000).key=='RIGHT','route continues while corpse outside use range remains pending')
w.creatures={monster(17)}
check(Hunt.next(skinProfile,s,w,2000).key=='SPACE','new combat takes priority over corpse approach')
w=world(); s=Hunt.session(); s.queue={{x=101,y=100,z=7,id=123,instance='gone',expires=10000}}
check(Hunt.next(skinProfile,s,w,1000).kind~='skin' and #s.queue==1,'missing corpse is retained without sending skin input')
Hunt.next(skinProfile,s,w,1500)
check(Hunt.next(skinProfile,s,w,2100).kind=='log' and #s.queue==0,'repeated missing identity is eventually discarded')
w=world(); s=Hunt.session(); w.targetId=17; w.creatures={monster(17)}
Hunt.next(skinProfile,s,w,0)
w.targetId=0; w.creatures={monster(18)}; w.creatures[1].x=102
tile(w,101,100).items={{id=123,instance='kill-17',corpse=true}}
action=Hunt.next(skinProfile,s,w,200)
check(action.key=='SPACE' and #s.pending==0 and #s.queue==1,'next monster is acquired before skinning the previous kill')
w.targetId=18
check(Hunt.next(skinProfile,s,w,250).kind=='step','melee approaches the target before processing a nearby corpse')
w.creatures[1].x=101; w.creatures[1].y=101
action=Hunt.next(skinProfile,s,w,300)
check(action.kind=='skin','adjacent corpse is skinned with the next monster already under attack')
Hunt.result(skinProfile,s,action,true,350)
check(Hunt.next(skinProfile,s,w,400).kind=='wait' and w.targetId==18,'autoattack remains selected while skin verification runs')
w=world(); s=Hunt.session(); w.targetId=17; w.creatures={monster(17)}
Hunt.next(skinProfile,s,w,0)
w.creatures[1].x=100; w.creatures[1].y=101; w.creatures[1].healthPercent=0; w.targetId=0
tile(w,100,101).items={{id=123,instance='final-position',corpse=true}}
check(Hunt.next(skinProfile,s,w,200).kind=='skin','kill uses final observed monster position when it moved before death')
w=world(); s=Hunt.session(); w.targetId=17; w.creatures={monster(17)}
Hunt.next(p,s,w,0); w.targetId=18; w.creatures={monster(18)}; w.creatures[1].x=102
Hunt.next(p,s,w,100); w.targetId=0; w.creatures={}; Hunt.next(p,s,w,200)
check(#s.pending==2,'rapid target deaths retain independent corpse searches')
tile(w,101,100).items={{id=123,instance='delayed-17',corpse=true}}
tile(w,102,100).items={{id=123,instance='delayed-18',corpse=true}}
Hunt.next(p,s,w,300)
check(#s.queue==2 and #s.pending==0,'delayed corpses for both targets are retained without a death delay')
w=world(); s=Hunt.session(); w.targetId=17
check(Hunt.next(p,s,w,0).kind=='wait','temporarily missing selected creature waits for a consistent snapshot')
w.creatures={monster(17)}
check(Hunt.next(p,s,w,100).kind=='wait' and s.active.id==17,'selected creature arriving on next update resumes combat')
w=world(); s=Hunt.session(); w.targetId=17; Hunt.next(p,s,w,0)
check(Hunt.next(p,s,w,5000).key=='COMMA','persistently missing selected creature is cleared without ending the hunt')
local lootProfile={targets=p.targets,route=p.route,skin={enabled=true},loot={enabled=true,mode='rightClick'}}
w=world(); s=Hunt.session(); local corpse={x=101,y=100,z=7,id=123,instance='loot-skin',expires=10000}
s.queue={corpse}; tile(w,101,100).items={{id=123,instance=corpse.instance,corpse=true}}
w.targetId=18; w.creatures={monster(18)}; w.creatures[1].y=101
action=Hunt.next(lootProfile,s,w,0)
check(action.kind=='loot','adjacent corpse right-click precedes skinning during active combat')
Hunt.result(lootProfile,s,action,false,10)
check(#s.queue==1 and not corpse.looted,'deferred input does not discard an unprocessed corpse')
check(Hunt.next(lootProfile,s,w,50).kind=='wait','deferred corpse input leaves active autoattack running')
action=Hunt.next(lootProfile,s,w,350); Hunt.result(lootProfile,s,action,true,400)
check(corpse.looted and not corpse.skinned and #s.queue==1,'loot input retains the skin task')
check(Hunt.next(lootProfile,s,w,450).kind=='wait','short loot settling delay allows ongoing combat')
action=Hunt.next(lootProfile,s,w,700)
check(action.kind=='skin','skin follows one successful loot click')
Hunt.result(lootProfile,s,action,true,800)
check(#s.queue==1 and #s.checks==1 and corpse.lifecycle.skin=='awaiting','skin gesture waits for evidence without issuing another input')
w=world(); s=Hunt.session(); s.queue={{x=101,y=100,z=7,id=123,instance='covered',expires=10000}}
tile(w,101,100).items={{id=123,instance='covered',corpse=true}}; w.creatures={monster(17)}; w.targetId=17
check(Hunt.next(lootProfile,s,w,0).kind=='wait','living creature covering a corpse prevents ambiguous clicks')
w=world(); s=Hunt.session(); local failed={x=101,y=100,z=7,id=123,instance='retry',expires=10000}
s.queue={failed}; action={kind='skin',corpse=failed}
for i=1,3 do Hunt.result(skinProfile,s,action,false,i*400) end
check(#s.queue==0 and failed.lifecycle.skin=='unverified','three rejected skin inputs stop retrying and retain an unverified record')
w=world(); s=Hunt.session(); s.queue={{x=100,y=100,z=7,id=123,instance='under-self',expires=10000}}
tile(w,100,100).items={{id=123,instance='under-self',corpse=true}}
check(Hunt.next(skinProfile,s,w,0).kind=='step','player follows route off a corpse without a detour')
local lootOnly={targets=p.targets,route=p.route,loot={enabled=true,mode='rightClick'},skin={enabled=true,corpseIds={999}}}
w=world(); s=Hunt.session(); w.targetId=17; w.creatures={monster(17)}
Hunt.next(lootOnly,s,w,0); w.targetId=0; w.creatures={}; tile(w,101,100).items={{id=123,instance='no-skin',corpse=true}}
action=Hunt.next(lootOnly,s,w,100)
check(action.kind=='loot','skin item filter does not suppress looting other confirmed corpses')
Hunt.result(lootOnly,s,action,true,150)
check(#s.queue==0,'filtered corpse completes after looting without a skin attempt')
w=world(); s=Hunt.session(); w.player.x=103; w.targetId=17; w.creatures={monster(17)}
Hunt.next(skinProfile,s,w,0); w.targetId=0; w.creatures={}
check(Hunt.next(skinProfile,s,w,100).kind=='wait','final waypoint keeps a short pending corpse search alive before finishing')
check(Hunt.next(skinProfile,s,w,2700).kind=='done','unconfirmed kill does not prevent route completion indefinitely')
w=world(); s=Hunt.session(); w.tiles={}
Hunt.next(p,s,w,0)
action=Hunt.next(p,s,w,5001)
check(action.kind~='stop' and s.index==1 and s.routeRetryAt>5001,'blocked route retries without stopping')
w=world(); w.tiles={}; s=Hunt.session(); s.recovery={x=99,y=100,z=7};s.recoveryTried=true
Hunt.next(p,s,w,0);action=Hunt.next(p,s,w,5001)
check(action.kind~='stop' and s.recovery==nil and s.index==1,'blocked checkpoint returns to route retry')
w=world(); s.routeRetryAt=0
check(Hunt.next(p,s,w,6002).key=='RIGHT','retained route resumes on known path')
w=world(); w.player.x=103
check(Hunt.next(p,Hunt.session(),w,0).kind=='done','route completes only after observing waypoint coordinates')
local live=World.state()
local stairs={targets={'Minotaur'},route={
    {x=100,y=100,z=7,transition={key='DOWN',to={x=100,y=101,z=8}}},
    {x=103,y=101,z=8}
}}
Hunt.validate(stairs)
w=world(); s=Hunt.session()
check(Hunt.next(stairs,s,w,0).key=='DOWN' and s.index==1,'stairs send the configured step only at the approach waypoint')
check(Hunt.next(stairs,s,w,200).kind=='wait' and s.index==1,'stairs wait for real landing coordinates without repeating the key')
check(Hunt.next(stairs,s,w,3001).key=='DOWN','unconfirmed stair retries from verified approach tile')
check(Hunt.next(stairs,s,w,3100).kind=='wait','stair retry waits for confirmation instead of spamming input')
w.player.y=99
check(Hunt.next(stairs,s,w,6100).key=='DOWN' and not Hunt.next(stairs,s,w,6101).stairs,'failed stair returns to approach with ordinary movement')
w.player.y=100
Hunt.next(stairs,s,w,6200); Hunt.next(stairs,s,w,9300); Hunt.next(stairs,s,w,12400)
check(Hunt.next(stairs,s,w,15500).kind=='log' and s.index==1,'exhausted stair batch retains route with cooldown')
check(Hunt.next(stairs,s,w,20000).kind=='wait','stair cooldown does not send more inputs')
w.player.z=8; w.player.y=101
check(Hunt.next(stairs,s,w,20100).kind=='log' and s.index==2,'late stair landing during cooldown advances without replay')
w=world()
s=Hunt.session(); Hunt.next(stairs,s,w,0)
w.player.z=8; w.player.y=101
check(Hunt.next(stairs,s,w,400).kind=='log' and s.index==2 and s.transition==nil,'confirmed stair landing advances the route to the next floor')
for _,t in ipairs(w.tiles) do t.z=8 end
check(Hunt.next(stairs,s,w,500).key=='RIGHT','normal pathfinding resumes on the destination floor')
w=world(); s=Hunt.session(); w.player.x=99
check(Hunt.next(stairs,s,w,0).key=='RIGHT' and s.transition==nil,'hunt routes to the stair approach before using its transition key')
w=world(); s=Hunt.session(); Hunt.next(stairs,s,w,0); w.player.health=10
check(Hunt.next(stairs,s,w,100).kind=='stop','HP stop remains active while awaiting stairs')
local finalStairs={targets=stairs.targets,route={stairs.route[1]}}
Hunt.validate(finalStairs)
w=world(); s=Hunt.session(); Hunt.next(finalStairs,s,w,0); w.player.z=8; w.player.y=101
check(Hunt.next(finalStairs,s,w,500).kind=='done','last stair waypoint completes only after its landing is confirmed')
local floorStairs={targets={'Minotaur'},route={{x=100,y=100,z=7,transition={key='RIGHT',toZ=8}},{x=103,y=101,z=8}}}
Hunt.validate(floorStairs)
w=world(); s=Hunt.session(); Hunt.next(floorStairs,s,w,0); w.player.x=102; w.player.z=8
check(Hunt.next(floorStairs,s,w,300).kind=='log' and s.index==2,'UI stair accepts the intended nearby floor without exact landing calibration')
w=world(); s=Hunt.session(); Hunt.next(stairs,s,w,0); w.player.x=102; w.player.z=8
check(Hunt.next(stairs,s,w,300).kind=='log' and s.afterStair~=nil and s.index==1,'old stair destination becomes a walk goal after confirming the floor')
for _,t in ipairs(w.tiles) do t.z=8 end
check(Hunt.next(stairs,s,w,400).kind=='step','old stair endpoint is approached using normal movement')
check(Hunt.path(w,{x=115,y=100,z=8},0)=='RIGHT','distant waypoint advances through known tiles toward the next visible section')
check(live.player.name=='Fixture' and live.targetId==17 and live.creatures[1].healthPercent==80,'Lua receives typed world data through the adapter')
check(#live.tiles==221 and live.tiles[1].items[1].instance=='ABCD','map snapshot exposes items and string identities without pointer precision loss')
check(World.tile(99,100,7).walkable==false,'single tile query returns fresh map data')
local mixed={targets={'Minotaur','Wasp'},route=p.route,loot={enabled=true,mode='rightClick'},skin={enabled=true,targets={'Minotaur'}}}
w=world(); s=Hunt.session(); w.targetId=17; w.creatures={monster(17)}; w.creatures[1].name='Wasp'
check(Hunt.next(mixed,s,w,0).kind=='wait','configured Wasp is fought without aborting the hunt')
w.targetId=0; w.creatures={}; tile(w,101,100).items={{id=123,instance='wasp-body',corpse=false,container=true}}
action=Hunt.next(mixed,s,w,100)
check(action.kind=='loot','fresh container body without lying-corpse flag is queued after combat')
Hunt.result(mixed,s,action,true,200)
check(#s.queue==0 and #s.checks==0,'Wasp body is looted but never sent the Minotaur skin tool')
w=world(); s=Hunt.session(); w.targetId=17; w.creatures={monster(17)}
Hunt.next(mixed,s,w,0); w.targetId=0; w.creatures={}; tile(w,101,100).items={{id=4272,instance='mino-body',corpse=false,container=true}}
action=Hunt.next(mixed,s,w,100); Hunt.result(mixed,s,action,true,150)
check(Hunt.next(mixed,s,w,450).kind=='skin','Minotaur body without lying-corpse flag is skinned after looting')
w=world(); s=Hunt.session(); w.targetId=17; w.creatures={monster(17)}
tile(w,101,100).items={{id=2853,instance='old-bag',corpse=false,container=true}}
Hunt.next(mixed,s,w,0); w.targetId=0; w.creatures={}; Hunt.next(mixed,s,w,100)
check(#s.queue==0,'pre-existing container at kill position is never treated as a fresh body')
tile(w,102,100).items={{id=2854,instance='elsewhere',corpse=false,container=true}}
Hunt.next(mixed,s,w,200)
check(#s.queue==0,'new container away from defeated target is ignored')
Hunt.next(mixed,s,w,2700)
check(#s.diagnostics==1 and string.find(s.diagnostics[1],'Last target position checked')~=nil,'missing corpse position check is logged instead of silently skipped')
local all={targetMode='all',targets={'Minotaur'},route=p.route,skin={enabled=false}}
Hunt.validate(all)
for _,name in ipairs({'Wasp','Orc','Dragon','Unknown Monster'}) do
    w=world(); s=Hunt.session(); local other=monster(20); other.name=name; w.creatures={other}
    check(Hunt.next(all,s,w,0).key=='SPACE','all-monster mode acquires '..name..' without a name whitelist')
    w.targetId=20
    check(Hunt.next(all,s,w,50).kind=='wait','all-monster mode keeps attacking '..name)
end
w=world(); s=Hunt.session(); local other=monster(20); other.name='Wasp'; w.creatures={other}
check(Hunt.next({targets={'Minotaur'},route=p.route},s,w,0).key=='SPACE','existing profiles default to all monsters without editing their old target list')
for _,kind in ipairs({'player','npc','self'}) do
    other.kind=kind; w.targetId=20
    check(not Hunt.matches(all,other) and Hunt.next(all,Hunt.session(),w,0).key=='COMMA','all-monster mode clears '..kind..' without ending the hunt')
end
w=world(); s=Hunt.session(); local body={x=101,y=100,z=7,id=123,instance='target-lost',expires=10000}
tile(w,101,100).items={{id=123,instance=body.instance,corpse=true}}; s.queue={body}
w.creatures={monster(18)}; w.creatures[1].y=101; w.targetId=18
action=Hunt.next(lootProfile,s,w,0); Hunt.result(lootProfile,s,action,true,20)
w.targetId=0
check(Hunt.next(lootProfile,s,w,30).key=='SPACE','attack lost during loot is reacquired before the pending skin action')
w.targetId=18
check(Hunt.next(lootProfile,s,w,130).kind=='skin','skin resumes once combat is selected again')
local function skinFlight()
    local state=world(); local session=Hunt.session()
    local body={x=101,y=100,z=7,id=123,instance='in-flight',expires=10000}
    tile(state,101,100).items={{id=123,instance=body.instance,corpse=true}}
    session.queue={body}
    local request=Hunt.next(skinProfile,session,state,0)
    Hunt.result(skinProfile,session,request,true,0)
    return state,session,body
end
w,s=skinFlight()
check(Hunt.next(skinProfile,s,w,20).kind=='wait','movement waits while a just-sent skin click is still unconfirmed')
check(Hunt.next(skinProfile,s,w,399).kind=='wait','skin movement hold lasts up to its configured deadline')
check(Hunt.next(skinProfile,s,w,400).kind=='step' and s.corpseHold==nil,'unchanged corpse releases movement after 400 ms without another skin attempt')
w,s=skinFlight(); tile(w,101,100).items[1].id=124
Hunt.next(skinProfile,s,w,60)
check(s.corpseHold==nil and Hunt.next(skinProfile,s,w,61).kind=='step','observed corpse change releases movement early')
w,s=skinFlight(); w.creatures={monster(19)}; w.creatures[1].x=103
check(Hunt.next(skinProfile,s,w,20).key=='SPACE','new monster can be selected during skin confirmation')
w.targetId=19
check(Hunt.next(skinProfile,s,w,50).kind=='wait' and s.active.id==19,'selected combat remains active without chasing away from an in-flight skin click')
check(Hunt.next(skinProfile,s,w,401).kind=='step','combat approach resumes when the short skin hold ends')
w,s=skinFlight(); w.player.health=1
check(Hunt.next(skinProfile,s,w,10).kind=='stop','low HP still stops immediately during skin confirmation')
w=world(); s=Hunt.session(); local busy={x=101,y=100,z=7,id=123,instance='loot-flight',expires=10000}
s.queue={busy}; tile(w,101,100).items={{id=123,instance=busy.instance,corpse=true}}
action=Hunt.next(lootProfile,s,w,0); Hunt.result(lootProfile,s,action,true,0)
w.creatures={monster(19)}; w.creatures[1].x=103
check(Hunt.next(lootProfile,s,w,10).key=='SPACE','target acquisition is allowed between loot and skin')
w.targetId=19
check(Hunt.next(lootProfile,s,w,50).kind=='wait','loot-to-skin settling does not let combat chase abandon the corpse')
action=Hunt.next(lootProfile,s,w,100)
check(action.kind=='skin','the started corpse interaction finishes before chasing a distant target')
Hunt.result(lootProfile,s,action,false,110)
Hunt.result(lootProfile,s,action,false,410)
Hunt.result(lootProfile,s,action,false,710)
check(s.corpseHold==nil and #s.queue==0 and action.corpse.lifecycle.skin=='unverified','repeated rejected skin inputs release movement and retain review status')
w,s=skinFlight(); w.player.x=103
Hunt.next(skinProfile,s,w,20)
check(s.corpseHold==nil,'external movement out of corpse range releases the hold')
w,s=skinFlight(); tile(w,101,100).items={}
Hunt.next(skinProfile,s,w,20)
check(s.corpseHold==nil,'removed corpse cannot keep movement locked')
local magic={route=p.route,attackSpells={{enabled=true,key='F',mana=25,cooldownMs=1000,range=1}},lightSpell={enabled=true,key='^',mana=10,intervalMs=60000}}
Hunt.validate(magic)
w=world(); s=Hunt.session(); w.player.mana=9
check(Hunt.next(magic,s,w,0).kind=='step','light does not cast below its 10 mana threshold')
w.player.mana=10; action=Hunt.next(magic,s,w,10)
check(action.kind=='spell' and action.key=='^' and action.light,'light casts when its mana threshold is met')
Hunt.spellResult(magic,s,action,10)
w.player.x=101
check(Hunt.next(magic,s,w,59000).kind=='step','light interval does not repeatedly block route movement')
check(Hunt.next(magic,s,w,60010).key=='^','light becomes due again after 60 seconds')
w=world(); s=Hunt.session(); w.player.mana=24; w.creatures={monster(17)}; w.targetId=17; s.lightAt=100000
check(Hunt.next(magic,s,w,0).kind=='wait','attack spell needs at least 25 mana')
w.player.mana=25; action=Hunt.next(magic,s,w,0)
check(action.kind=='spell' and action.key=='F' and action.index==1,'attack spell casts with a live selected target and enough mana')
Hunt.spellResult(magic,s,action,0)
check(Hunt.next(magic,s,w,999).kind=='wait','attack spell respects its one-second cooldown')
check(Hunt.next(magic,s,w,1000).key=='F','attack spell becomes eligible after its cooldown')
w.creatures[1].x=103
check(Hunt.next(magic,s,w,1000).kind=='step','out-of-range attack spell approaches instead of wasting mana')
w.targetId=0; w.creatures={}
check(Hunt.next(magic,Hunt.session(),w,0).light,'no target allows light but never an attack spell')
w,s=skinFlight(); w.player.mana=100; w.targetId=17; w.creatures={monster(17)}; w.creatures[1].y=101
check(Hunt.next(magic,s,w,10).kind=='spell','spell hotkeys run during skin confirmation after its complete key/click gesture')
local loops={route={{x=100,y=100,z=7},{x=103,y=100,z=7}},rounds=2,returnToStart=true,roundDelayMs=1000}
Hunt.validate(loops)
w=world(); s=Hunt.session(); Hunt.next(loops,s,w,0); w.player.x=103
Hunt.next(loops,s,w,10)
check(s.returning and s.round==1 and not s.restUntil,'last waypoint starts a return trip without starting the round delay')
check(Hunt.next(loops,s,w,20).kind=='step','return trip paths toward the first waypoint')
w.player.x=100; Hunt.next(loops,s,w,30)
check(s.restUntil==1030 and s.round==1,'delay starts only after observed arrival at the first waypoint')
check(Hunt.next(loops,s,w,1029).kind=='wait','next round cannot start before the configured delay')
Hunt.next(loops,s,w,1030)
check(s.round==2 and not s.restUntil,'exactly one round starts after the delay')
Hunt.next(loops,s,w,1031); w.player.x=103; Hunt.next(loops,s,w,1040); w.player.x=100
check(Hunt.next(loops,s,w,1050).kind=='done' and s.round==2,'final round finishes at the start without an extra round or final delay')
w=world(); s=Hunt.session(); s.restUntil=1000; w.creatures={monster(18)}
check(Hunt.next(loops,s,w,100).key=='SPACE','monsters are still attacked during the round delay')
w.player.health=1
check(Hunt.next(loops,s,w,101).kind=='stop','low HP stop remains active during the round delay')
w=world(); s=Hunt.session(); s.restUntil=1000; w.player.mana=10
local resting={route=loops.route,rounds=2,returnToStart=true,roundDelayMs=1000,lightSpell=magic.lightSpell}
check(Hunt.next(resting,s,w,100).key=='^','light maintenance continues during the round delay')
w=world(); s=Hunt.session(); s.restUntil=1000; w.player.x=102
check(Hunt.next(loops,s,w,500).kind=='step' and s.returning and not s.restUntil,'leaving the start during a delay requires returning before the next round')
local multi={route=p.route,attackSpells={
 {enabled=true,key='F',mana=30,cooldownMs=2000,range=1},
 {enabled=true,key='G',mana=25,cooldownMs=1000,range=1}}}
w=world(); s=Hunt.session(); w.player.mana=100; w.targetId=17; w.creatures={monster(17)}
action=Hunt.next(multi,s,w,0); Hunt.spellResult(multi,s,action,0)
check(Hunt.next(multi,s,w,100).kind=='wait','spell inputs have a shared minimum separation')
action=Hunt.next(multi,s,w,250)
check(action.key=='G','second attack spell can cast while the first is cooling down')
Hunt.spellResult(multi,s,action,250)
check(s.spellTimes[1]==2000 and s.spellTimes[2]==1250,'attack spells retain independent cooldowns')
w=world(); s=Hunt.session(); w.player.mana=100; w.targetId=17; w.creatures={monster(17)}; w.healingBlocksSpells=true
check(Hunt.next(multi,s,w,0).kind~='spell','healing takes priority over a ready attack spell')
w=world(); s=Hunt.session(); w.player.mana=100; w.healingBlocksSpells=true
check(Hunt.next(magic,s,w,0).kind~='spell','healing takes priority over the light timer')
w=world(); s=Hunt.session()
local timed={route=p.route,lightSpell={enabled=true,key='^',mana=10,intervalMs=60000}}
check(Hunt.next(timed,s,w,0).kind=='step','navigation starts its progress timer')
w.player.mana=10
action=Hunt.next(timed,s,w,100); Hunt.spellResult(timed,s,action,100)
check(action.kind=='spell' and Hunt.next(timed,s,w,6100).kind=='step','time spent on a non-navigation action cannot trigger a false route stall')
action=Hunt.next(timed,s,w,11101)
check(action.kind~='stop' and s.routeRetryAt>11101,'real stall retries after an intentional pause')
w=world(); s=Hunt.session(); tile(w,103,100).walkable=false
Hunt.next(p,s,w,0); action=Hunt.next(p,s,w,5001)
check(action.kind=='log' and string.find(action.message,'waypoint 1',1,true) and string.find(action.message,'103:100:7',1,true) and string.find(action.message,'100:100:7',1,true) and string.find(action.message,'destination tile is blocked',1,true),'blocked-route recovery identifies waypoint, destination, current position and obstacle type')
w=world(); s=Hunt.session(); Hunt.next(p,s,w,0)
s.queue={{x=104,y=100,z=7,id=123,instance='new-goal',expires=30000}}
tile(w,104,100).items={{id=123,instance='new-goal',corpse=true}}
check(Hunt.next(skinProfile,s,w,6000).kind~='stop' and #s.queue==1 and s.routeRetryAt>6000,'distant corpse does not reset a stalled route deadline or end route recovery')
local resumeProfile={route={{x=100,y=100,z=7},{x=103,y=100,z=7}},rounds=3,returnToStart=true}
w=world(); w.player.x=102; s=Hunt.session(); s.index=2; s.round=2
s.active=monster(17); s.pending={{}}; s.queue={{}}; s.checks={{}}; s.corpseHold={}; s.progressAt=-10000
action=Hunt.resume(resumeProfile,s,w,100)
check(action.kind=='log' and s.index==2 and s.round==2,'resume retains current waypoint and round after manual movement')
check(not s.active and #s.pending==0 and #s.queue==0 and #s.checks==0 and not s.corpseHold,'resume discards stale combat gestures and invalid corpse records')
check(Hunt.next(resumeProfile,s,w,101).key=='RIGHT','resumed hunt replans from fresh manual position without a stale timeout')
s=Hunt.session(); s.round=2; s.restUntil=5000; w=world()
Hunt.resume(resumeProfile,s,w,100)
check(s.restUntil==5000 and s.round==2,'resume retains the remaining round-delay deadline on the paused clock')
w.player.z=8
check(Hunt.resume(resumeProfile,s,w,200).kind=='log' and s.floorRecovery,'resume on a different floor starts recovery before any walking')
s=Hunt.session(); s.transition={from=stairs.route[1],toZ=8}; w.player.z=8
check(Hunt.resume(stairs,s,w,300).kind=='log' and s.index==2,'resume recognizes an in-flight stair completed during manual control')
w=world(); s=Hunt.session(); w.player.health=80; w.healingRecoveryPending=true
check(Hunt.next(lootProfile,s,w,0).kind=='wait','critical HP recovery defers hunting instead of stopping immediately')
w.healingRecoveryPending=false
check(Hunt.next(lootProfile,s,w,1500).kind=='stop','expired healing recovery still stops at critical HP')
w=world(); s=Hunt.session(); w.player.health=80; w.healingRecoveryPending=true
Hunt.next(p,s,w,0); w.player.health=150; w.healingRecoveryPending=false
check(Hunt.next(p,s,w,500).kind=='step','observed healing resumes the saved route')
local ranged={route=p.route,attackRange=4,loot={enabled=true,mode='rightClick'},skin={enabled=true}}
w=world(); s=Hunt.session(); w.targetId=17; w.creatures={monster(17)}; w.creatures[1].x=104
check(Hunt.next(ranged,s,w,0).kind=='wait','ranged combat holds position with a monster four tiles away')
w.creatures[1].x=105
w.tiles[#w.tiles+1]={x=105,y=100,z=7,walkable=true,blocksSight=false,items={}}
check(Hunt.next(ranged,s,w,100).kind=='step','ranged combat approaches only when the target exceeds weapon range')
w.creatures[1].x=104
s.queue={{x=101,y=100,z=7,id=123,instance='ranged-body',expires=10000}}
tile(w,101,100).items={{id=123,instance='ranged-body',corpse=true}}
action=Hunt.next(ranged,s,w,200)
check(action.kind=='loot' and s.active.id==17,'adjacent corpse is looted while the distant monster remains selected')
Hunt.result(ranged,s,action,true,200)
check(Hunt.next(ranged,s,w,300).kind=='skin','ranged autoattack allows skinning after looting without approaching the monster')
w=world(); s=Hunt.session(); w.targetId=17; w.creatures={monster(17)}; w.creatures[1].x=104
s.queue={{x=102,y=100,z=7,id=123,instance='distant-body',expires=10000}}
tile(w,102,100).items={{id=123,instance='distant-body',corpse=true}}
check(Hunt.next(ranged,s,w,0).key=='RIGHT' and s.active.id==17,'bounded ranged pickup retains selected target and firing range')
s.queue={{x=98,y=100,z=7,id=123,instance='outside-range-body',expires=10000}}
tile(w,98,100).items={{id=123,instance='outside-range-body',corpse=true}}
check(Hunt.next(ranged,s,w,100).kind=='wait','corpse approach is deferred if it would take the target outside weapon range')
ranged.attackRange=6; w=world(); s=Hunt.session(); w.targetId=17; w.creatures={monster(17)}; w.creatures[1].x=106
for x=105,106 do w.tiles[#w.tiles+1]={x=x,y=100,z=7,walkable=true,blocksSight=false,items={}} end
check(Hunt.next(ranged,s,w,0).kind=='wait','configured six-tile ranged combat does not approach a target already in range')
ranged.loot.enabled=false; ranged.skin.enabled=false
s.queue={{x=102,y=100,z=7,id=123,instance='disabled-body',expires=10000}}
tile(w,102,100).items={{id=123,instance='disabled-body',corpse=true}}
check(Hunt.next(ranged,s,w,100).kind=='wait','disabling corpse handling also disables corpse approach during ranged combat')
w=world(); s=Hunt.session(); w.healingBlocksMovement=true
check(Hunt.next(p,s,w,0).kind=='wait','rune targeting and its short confirmation hold defer navigation')
Hunt.validate({route=p.route,healing={enabled=true,mode='rune',belowPercent=50,cooldownMs=1250,rune={runeX=700,runeY=150,selfX=400,selfY=300,width=800,height=600}}})
check(true,'rune profile validates without a healing hotkey')
w=world(); s=Hunt.session()
local blocked={x=101,y=100,z=7,id=123,instance='blocked-body',expires=120000}
local free={x=100,y=101,z=7,id=123,instance='free-body',expires=120000}
s.queue={blocked,free}
tile(w,101,100).items={{id=123,instance=blocked.instance,corpse=true}}
tile(w,100,101).items={{id=123,instance=free.instance,corpse=true}}
w.creatures={monster(17)}; w.targetId=17
action=Hunt.next(lootProfile,s,w,0)
check(action.kind=='loot' and action.corpse==free,'covered corpse does not block another adjacent corpse')
w.creatures[1].x=100; w.creatures[1].y=99
-- Keep the combat progress watchdog independent of the corpse test.
s.damageAt=31000; s.combatAt=31000
action=Hunt.next(lootProfile,s,w,31001)
check(action.kind=='loot' and action.corpse==blocked,'covered corpse is revisited after thirty seconds when the monster moves away')
w=world(); s=Hunt.session(); blocked.retryAt=2000; s.queue={blocked}
tile(w,101,100).items={{id=123,instance=blocked.instance,corpse=true}}
check(Hunt.next(skinProfile,s,w,1000).kind=='step' and #s.queue==1,'backoff lets the route continue without forgetting the corpse')
check(Hunt.next(skinProfile,s,w,2000).kind=='skin','deferred corpse becomes eligible again after backoff')
Hunt.next(skinProfile,s,w,120001)
check(#s.queue==0,'retained corpse tasks still expire at their bounded deadline')
w=world(); s=Hunt.session()
local settling={x=101,y=100,z=7,id=123,instance='settling',expires=10000}
s.queue={settling}; tile(w,101,100).items={{id=123,instance=settling.instance,corpse=true}}
w.player.walking=true
check(Hunt.next(skinProfile,s,w,0).kind=='wait' and not settling.retryAt,'arrival during animation does not put corpse into backoff')
check(Hunt.next(skinProfile,s,w,100).kind=='wait' and not settling.retryAt,'settling keeps corpse destination instead of reversing toward route')
w.player.walking=false
check(Hunt.next(skinProfile,s,w,150).kind=='skin','settled arrival skins immediately without another approach')
w,s=skinFlight(); w.player.walking=true
check(Hunt.next(skinProfile,s,w,20).kind=='wait','client movement after skin input is not opposed by route steps')
check(Hunt.next(skinProfile,s,w,450).kind=='wait','client movement retains interaction beyond normal skin hold')
w.player.walking=false
check(Hunt.next(skinProfile,s,w,500).kind=='step','route resumes when client movement finishes')
w,s=skinFlight(); w.player.walking=true
Hunt.next(skinProfile,s,w,10)
check(Hunt.next(skinProfile,s,w,2010).kind=='log','persistent client movement releases the route')
local recoveryProfile={route={{x=100,y=100,z=7},{x=103,y=100,z=7}},healing={enabled=false}}
w=world(); s=Hunt.session()
Hunt.next(recoveryProfile,s,w,0)
check(s.index==2 and s.checkpoint.x==100,'reached waypoint records a checkpoint without changing the next destination')
w.player.x=101; tile(w,103,100).walkable=false
Hunt.next(recoveryProfile,s,w,1)
action=Hunt.next(recoveryProfile,s,w,5102)
check(action.kind=='log' and s.recovery and s.index==2,'stalled route starts checkpoint recovery and retains waypoint index')
check(Hunt.next(recoveryProfile,s,w,5200).key=='LEFT','recovery plans back to the reached checkpoint')
w.player.x=100
check(Hunt.next(recoveryProfile,s,w,5300).kind=='log' and not s.recovery and s.recoveryTried and s.index==2,'checkpoint arrival retries the original waypoint only once')
Hunt.next(recoveryProfile,s,w,5301)
action=Hunt.next(recoveryProfile,s,w,10402)
check(action.kind~='stop' and not s.recovery and s.recoveryTried and s.routeRetryAt>10402,'failed retry does not bounce checkpoints')
w=world(); s=Hunt.session(); s.index=2; s.checkpoint={x=100,y=100,z=6}; w.player.x=101
tile(w,103,100).walkable=false
Hunt.next(recoveryProfile,s,w,0)
action=Hunt.next(recoveryProfile,s,w,5100)
check(action.kind~='stop' and not s.recovery and s.routeRetryAt>5100,'different-floor checkpoint is ignored')
w=world(); s=Hunt.session(); s.index=2; s.checkpoint={x=100,y=100,z=7}; w.player.x=101
tile(w,103,100).walkable=false; tile(w,100,100).walkable=false
Hunt.next(recoveryProfile,s,w,0); Hunt.next(recoveryProfile,s,w,5100); Hunt.next(recoveryProfile,s,w,5200)
action=Hunt.next(recoveryProfile,s,w,10301)
check(action.kind~='stop' and not s.recovery and s.index==2 and s.routeRetryAt>10301,'unreachable checkpoint retries route')
w=world(); s=Hunt.session(); s.index=2; s.checkpoint={x=100,y=100,z=7}; w.player.x=101
tile(w,103,100).walkable=false
Hunt.next(recoveryProfile,s,w,0); Hunt.next(recoveryProfile,s,w,5100)
w.player.x=100; Hunt.next(recoveryProfile,s,w,5200)
tile(w,103,100).walkable=true
check(Hunt.next(recoveryProfile,s,w,5300).key=='RIGHT','recovered route resumes toward its original destination when the path clears')
w.player.x=103
check(Hunt.next(recoveryProfile,s,w,5400).kind=='done' and not s.recoveryTried,'successful recovery completes the waypoint and resets its retry budget')
w=world(); s=Hunt.session(); w.targetId=1073909559
check(Hunt.next(p,s,w,0).kind=='wait' and Hunt.next(p,s,w,800).kind=='wait','missing target data no longer stops the hunt after 750 ms')
check(Hunt.next(p,s,w,1500).key=='ESC','persistent missing selection is cleared before reacquiring a known target')
check(Hunt.next(p,s,w,1600).kind=='wait','clear-target retries are rate limited')
w.targetId=0
check(Hunt.next(p,s,w,1700).kind=='step' and not s.missingTarget,'cleared target with no monsters resumes the route')
w=world(); s=Hunt.session(); w.targetId=99
Hunt.next(p,s,w,0); w.targetId=100
check(Hunt.next(p,s,w,1500).key=='ESC','changing missing IDs does not reset the recovery deadline')
check(Hunt.next(p,s,w,2500).key=='ESC' and Hunt.next(p,s,w,3500).key=='ESC','missing selection receives three bounded clear attempts')
check(Hunt.next(p,s,w,5000).key=='COMMA','persistent invalid target data is cleared without ending the hunt')
w=world(); s=Hunt.session(); w.targetId=99
Hunt.next(p,s,w,0); Hunt.next(p,s,w,1500)
w.targetId=0; w.creatures={monster(17)}
check(Hunt.next(p,s,w,1600).key=='SPACE','recovered selection reacquires a visible permitted monster')
w.targetId=17
check(Hunt.next(p,s,w,1700).kind=='wait' and not s.missingTarget,'visible target resumes normal combat')
local kiteProfile={experimentalKiting=true,attackRange=6,route=p.route}
w=world(); s=Hunt.session(); w.creatures={monster(17)}; w.targetId=17
check(Hunt.kite(kiteProfile,s,w,0,w.creatures[1]).key=='LEFT','experimental kiting retreats from adjacent monster to distance two')
check(Hunt.kite({attackRange=6},Hunt.session(),w,0,w.creatures[1])==nil,'disabled kiting has no action or state effect')
w.creatures[1].x=102
check(Hunt.kite(kiteProfile,s,w,300,w.creatures[1]).key=='LEFT','kiting retreats early at two tiles to build a three-tile gap')
w.creatures[1].x=106
check(Hunt.kite(kiteProfile,s,w,300,w.creatures[1])==nil,'six-tile monsters do not trigger kiting')
w.creatures[1].x=101; tile(w,99,100).walkable=false
check(Hunt.kite(kiteProfile,Hunt.session(),w,0,w.creatures[1]).key~='LEFT','kiting looks for a side escape instead of retreating through blocked terrain')
tile(w,99,100).walkable=true; local other=monster(18); other.x=98; w.creatures[2]=other
check(Hunt.kite(kiteProfile,Hunt.session(),w,0,w.creatures[1]).key~='LEFT','retreat favors a side escape over moving toward another monster')
w.creatures[2]=nil; w.player.walking=true
check(Hunt.kite(kiteProfile,Hunt.session(),w,0,w.creatures[1]).kind=='wait','kiting waits for movement settlement')
w.player.walking=false; s=Hunt.session(); w.healingBlocksMovement=true
check(Hunt.next(kiteProfile,s,w,0).kind=='wait' and not s.kiting,'healing movement lock takes priority over kiting')
w=world(); s=Hunt.session(); local cornerTarget=monster(17); cornerTarget.x=103
w.creatures={cornerTarget}; w.targetId=17
tile(w,101,100).walkable=false; tile(w,101,100).blocksSight=true
check(not Hunt.clearShot(w,w.player,cornerTarget),'wall blocks a shot despite target being within weapon range')
local cornerProfile={attackRange=6,route=p.route}
action=Hunt.next(cornerProfile,s,w,0)
check(action.kind=='step' and action.key=='UP' and s.active.id==17,'ranged hunter walks around a corner while retaining selected target')
w.player.y=99
check(Hunt.next(cornerProfile,s,w,100).kind=='step','hunter keeps approaching a firing position while the corner still blocks sight')
w.player.x=102
check(Hunt.clearShot(w,w.player,cornerTarget) and Hunt.next(cornerProfile,s,w,200).kind=='wait','hunter stops approaching once target is shootable within range')
w=world(); cornerTarget.x=102; tile(w,101,100).walkable=false; tile(w,101,100).blocksSight=false
check(Hunt.clearShot(w,w.player,cornerTarget),'nonwalkable but transparent items do not block sight')
tile(w,101,100).walkable=true; tile(w,101,100).blocksSight=true
check(not Hunt.clearShot(w,w.player,cornerTarget),'walkable but opaque tiles still block sight')
w.tiles={}
check(not Hunt.clearShot(w,w.player,cornerTarget) and Hunt.firingStep(w,cornerTarget,6)==nil,'unknown map cells never provide an assumed firing position')
local f2profile={route={{x=100,y=100,z=7,transition={key='F2',toZ=6,timeoutMs=3000}},{x=100,y=100,z=6}}}
Hunt.validate(f2profile)
w=world(); s=Hunt.session(); w.player.x=99
check(Hunt.next(f2profile,s,w,0).key=='RIGHT' and not s.transition,'F2 route first walks to the activation tile')
w.player.x=100; w.player.walking=true
check(Hunt.next(f2profile,s,w,100).kind=='wait' and not s.transition,'F2 waits for settled arrival on its exact tile')
w.player.walking=false
check(Hunt.next(f2profile,s,w,200).key=='F2' and s.transition,'F2 activation creates a pending floor confirmation')
check(Hunt.next(f2profile,s,w,300).kind=='wait','pending teleport does not repeatedly press F2')
w.player.z=6
check(Hunt.next(f2profile,s,w,400).kind=='log' and s.index==2,'F2 landing advances to the next route point on the upper floor')
local rightClickUp={route={{x=100,y=100,z=7,transition={key='RIGHT_CLICK_UP',toZ=6,timeoutMs=3000}},{x=100,y=100,z=6}}}
Hunt.validate(rightClickUp)
w=world(); s=Hunt.session(); w.player.x=100; w.player.walking=false
check(Hunt.next(rightClickUp,s,w,0).kind=='rightClickPlayer' and s.transition,'right-click-up transition emits a dedicated player-position action')
gp={greetPlayers=true,route=p.route};w=world();g=monster(77);g.kind='player';g.name='A';w.creatures={g};s=Hunt.session();Hunt.next(gp,s,w,0);Hunt.next(gp,s,w,1000)
check(Hunt.next(gp,s,w,3001).kind=='greet','')
configuredSkin={skin={enabled=true,key='1',targets={'Minotaur'}},route=p.route}
Hunt.configure(configuredSkin,{skinEnabled=false})
check(not configuredSkin.skin.enabled and configuredSkin.skin.targets[1]=='Minotaur','skin toggle preserves tool and target restrictions')
local corridor={player={x=100,y=100,z=7,health=245,maxHealth=245},targetId=0,creatures={},tiles={}}
for y=98,102 do for x=98,102 do corridor.tiles[#corridor.tiles+1]={x=x,y=y,z=7,walkable=x==100 and y>=100,items={}} end end
local remote={x=110,y=100,z=7}
check(Hunt.path(corridor,remote,0)==nil,'old local-distance planning cannot advance through a corridor initially leading away')
check(Hunt.path(corridor,remote,0,nil,true)=='DOWN','route exploration follows a reachable corridor edge even without immediate distance reduction')
local corridorProfile={targetMode='all',route={remote}}
s=Hunt.session(); corridor.creatures={monster(21)}; corridor.creatures[1].x=100; corridor.creatures[1].y=101
check(Hunt.next(corridorProfile,s,corridor,0).key=='SPACE','monster blocking an explored corridor is attacked before further route movement')
corridor.creatures={}
check(Hunt.next(corridorProfile,s,corridor,100).key=='DOWN','route continues through the corridor after the blocking monster is gone')
corridor.tiles={{x=100,y=102,z=7,walkable=false,items={}}}
Hunt.next(corridorProfile,s,corridor,200)
check(s.terrain['100:100:7'] and not s.terrain['100:102:7'].walkable,'terrain memory retains previous cells but refreshes changed visible obstacles')
corridor.player.z=8; corridor.tiles={}
Hunt.next(corridorProfile,s,corridor,300)
check(s.terrainCount==0 and not s.terrain['100:100:7'],'changing floors clears remembered terrain')
w=world(); s=Hunt.session(); local far=monster(17); far.x=104
local close=monster(18); close.x=102; w.creatures={far,close}; w.targetId=17
check(Hunt.retarget(kiteProfile,s,w,0,far).key=='SPACE','experimental selection cycles toward the nearest shootable monster')
check(Hunt.retarget(kiteProfile,s,w,100,far)==nil,'experimental target switching is rate limited')
w.targetId=18
check(Hunt.retarget(kiteProfile,s,w,400,close)==nil and not s.retargeting,'correct nearest target is retained without toggling attack')
w=world(); s=Hunt.session(); far=monster(17); far.x=103
close=monster(18); close.x=100; close.y=102; w.creatures={far,close}; w.targetId=17
tile(w,101,100).blocksSight=true; tile(w,101,100).walkable=false
check(Hunt.retarget(kiteProfile,s,w,0,far).key=='COMMA','comma is used to stop an obstructed selection when a shootable monster is available')
check(Hunt.retarget(kiteProfile,s,w,400,far).key=='SPACE','Space selects again after the stop-attack input')
check(Hunt.retarget({attackRange=6},Hunt.session(),w,0,far)==nil,'normal mode never cycles targets experimentally')
w=world(); s=Hunt.session(); local threat=monster(17); threat.x=102; w.creatures={threat}; w.targetId=17
check(Hunt.next(kiteProfile,s,w,0).key=='LEFT','experimental combat retreats at distance two before starting other actions')
w.player.x=99
check(Hunt.next(kiteProfile,s,w,100).kind=='wait','retreat stops at distance three and retains autoattack')
w=world(); s=Hunt.session(); local distanceTarget=monster(17); distanceTarget.x=103; w.creatures={distanceTarget}
check(Hunt.kite({experimentalKiting=true,attackRange=6,kiteDistance=3},s,w,0,distanceTarget)==nil,'configured distance three holds position at three tiles')
check(Hunt.kite({experimentalKiting=true,attackRange=6,kiteDistance=4},s,w,100,distanceTarget).key=='LEFT','raising desired distance causes retreat on the next decision')
distanceTarget.x=102
check(Hunt.kite({experimentalKiting=true,attackRange=6,kiteDistance=2},s,w,200,distanceTarget)==nil,'lowering desired distance to two holds at two tiles')
distanceTarget.x=103
check(Hunt.kite({experimentalKiting=true,attackRange=3,kiteDistance=6},s,w,300,distanceTarget)==nil,'desired distance is capped to actual weapon range')
w=world(); s=Hunt.session(); local sealedTarget=monster(17); sealedTarget.x=103; w.creatures={sealedTarget}; w.targetId=17
for _,t in ipairs(w.tiles) do if t.x==101 then t.walkable=false; t.blocksSight=true end end
local wallProfile={attackRange=6,route={{x=99,y=100,z=7}}}
check(Hunt.next(wallProfile,s,w,0).key=='COMMA' and s.wallTargets[17],'unreachable selected monster is cleared and temporarily deferred')
w.targetId=0
check(Hunt.next(wallProfile,s,w,100).key=='LEFT','deferred wall monster does not keep interrupting the route')
check(Hunt.deferred(wallProfile,s,w,sealedTarget,4999),'unchanged inaccessible target remains deferred during its retry interval')
check(not Hunt.deferred(wallProfile,s,w,sealedTarget,5000),'deferred monster is reconsidered after its retry interval')
w.targetId=17; Hunt.next(wallProfile,s,w,5100); w.targetId=0
for _,t in ipairs(w.tiles) do t.blocksSight=false end
check(Hunt.next(wallProfile,s,w,5200).key=='SPACE','new clear shot immediately makes deferred monster eligible again')
w=world(); s=Hunt.session()
local revisit={x=101,y=100,z=7,id=123,instance='revisit',expires=120000}
s.queue={revisit}; tile(w,101,100).items={{id=123,instance=revisit.instance,corpse=true}}
w.player.walking=true
check(Hunt.next(skinProfile,s,w,0).kind=='wait' and revisit.settlingAt==0,'corpse settlement starts its own wait episode')
w.creatures={monster(17)}
check(Hunt.next(skinProfile,s,w,100).key=='SPACE' and revisit.settlingAt==nil,'combat interrupt clears the corpse settlement timer')
w.creatures={}
check(Hunt.next(skinProfile,s,w,6000).kind=='wait' and revisit.settlingAt==6000,'returning to corpse after combat starts a fresh timeout instead of stopping immediately')
w.player.walking=false
check(Hunt.next(skinProfile,s,w,6100).kind=='skin' and revisit.settlingAt==nil,'settled skin action clears its previous movement wait')
w.player.walking=true
Hunt.next(skinProfile,s,w,7000)
check(Hunt.next(skinProfile,s,w,9000).kind=='log' and revisit.retryAt==12000,'stalled corpse is retained')
w=world(); s=Hunt.session(); w.creatures={monster(17),monster(18)}; w.targetId=17
Hunt.next(p,s,w,0); w.targetId=18
Hunt.next(p,s,w,100)
check(#s.pending==0 and #s.queue==0,'switching away from a living monster creates no phantom corpse check')
w=world(); s=Hunt.session()
local isolated=monster(17); isolated.x=98
w.creatures={isolated}
for i=1,4 do local mob=monster(17+i); mob.x=i==4 and 104 or 103; mob.y=99+(i-1)%3; w.creatures[#w.creatures+1]=mob end
w.targetId=17
action=Hunt.kite(kiteProfile,s,w,0,isolated)
check(action and action.kind=='step' and action.key~='RIGHT' and action.key~='LEFT','pack-aware retreat exits sideways instead of moving toward the group or nearer isolated enemy')
for _,t in ipairs(w.tiles) do t.walkable=t.x==100 and t.y==100 or t.x==101 and t.y==100; t.blocksSight=false end
s=Hunt.session()
check(Hunt.kite(kiteProfile,s,w,0,isolated)==nil and s.kiting.pressured,'retreat rejects the only open step when it increases group pressure')
check(Hunt.next(kiteProfile,s,w,100).kind=='wait','failed group retreat cannot fall through into an approach toward enemies')
w=world(); s=Hunt.session(); local front=monster(17); front.x=102
local front2=monster(18); front2.x=102; front2.y=101; w.creatures={front,front2}; w.targetId=17
for _,t in ipairs(w.tiles) do t.walkable=t.y==100 and t.x<=100; t.blocksSight=t.x==99 end
action=Hunt.kite(kiteProfile,s,w,0,front)
check(action and action.key=='LEFT','group emergency retreat may break sight when no safer shooting position is available')
w.player.x=99
check(not Hunt.safeApproach(kiteProfile,s,w,'RIGHT',100),'firing-position approach cannot immediately undo an escape into the minimum-distance zone')
check(Hunt.safeApproach({attackRange=6},s,w,'RIGHT',100),'normal mode retains existing approach behavior')
w=world(); s=Hunt.session(); local approaching=monster(17); approaching.x=102; w.creatures={approaching}; w.targetId=0
check(Hunt.next(kiteProfile,s,w,0).key=='SPACE','close threat is attacked before desired kiting distance is reached')
check(Hunt.next(kiteProfile,s,w,100).key=='LEFT','retreat continues between target acquisition attempts')
w=world(); s=Hunt.session(); local oldTarget=monster(17); oldTarget.x=104
local newThreat=monster(18); newThreat.x=102; w.creatures={oldTarget,newThreat}; w.targetId=17
check(Hunt.next(kiteProfile,s,w,0).key=='LEFT','immediate retreat has priority over retargeting to a closer monster')
w=world(); s=Hunt.session(); approaching=monster(17); approaching.x=102; w.creatures={approaching}; w.targetId=17
local pendingSkin={x=100,y=101,z=7,id=123,instance='loot-urgent',looted=true,expires=10000}
tile(w,100,101).items={{id=123,instance=pendingSkin.instance,corpse=true}}
s.queue={pendingSkin}; s.corpseHold={corpse=pendingSkin,stage='loot',untilTime=1200}
check(Hunt.next(kiteProfile,s,w,10).key=='LEFT' and not s.corpseHold and #s.queue==1,'new close monster releases completed-loot hold while preserving pending skin work')
w,s=skinFlight(); w.creatures={monster(17)}; w.creatures[1].x=102; w.targetId=17
check(Hunt.next(kiteProfile,s,w,20).kind=='wait' and s.corpseHold,'already-sent skin click still gets its bounded confirmation hold')
w=world(); s=Hunt.session(); local freshTarget=monster(17); freshTarget.x=103; w.creatures={freshTarget}; w.targetId=17
local freshnessProfile={attackRange=6,route=p.route}
check(Hunt.next(freshnessProfile,s,w,0).kind=='wait' and not w._tileLookup and not w._shotChecks,'decision lookup caches are discarded after planning')
tile(w,101,100).walkable=false; tile(w,101,100).blocksSight=true
check(Hunt.next(freshnessProfile,s,w,100).kind=='step','new obstacle invalidates previously clear sight on the next decision')
local remembered=s.terrain['101:100:7']; local terrainCount=s.terrainCount
tile(w,101,100).walkable=true; tile(w,101,100).blocksSight=false
check(Hunt.next(freshnessProfile,s,w,200).kind=='wait' and s.terrain['101:100:7']==remembered and remembered.walkable and s.terrainCount==terrainCount,'terrain entries update in place without duplicate cache growth or stale flags')
w=world(); s=Hunt.session(); sealedTarget=monster(17); sealedTarget.x=103; w.creatures={sealedTarget}
for _,t in ipairs(w.tiles) do if t.x==101 then t.walkable=false; t.blocksSight=true end end
check(Hunt.next(wallProfile,s,w,0).key=='LEFT','unselected monster in disconnected room does not interrupt route acquisition')
s=Hunt.session(); s.wallTargets={[17]={position='103:100:7',player={x=100,y=100,z=7},untilTime=5000}}
check(Hunt.next(wallProfile,s,w,6000).key=='LEFT','expired wall retry cannot reacquire a still unreachable monster')
tile(w,101,99).walkable=true; tile(w,101,99).blocksSight=false
check(Hunt.next(wallProfile,s,w,6100).key=='SPACE','new doorway makes reachable firing position eligible on fresh snapshot')
tile(w,101,99).walkable=false; tile(w,101,99).blocksSight=true
for _,t in ipairs(w.tiles) do if t.x==101 then t.blocksSight=false end end
check(Hunt.reachableTarget(wallProfile,w,sealedTarget),'clear in-range shot across nonwalkable terrain remains attackable')
w=world(); sealedTarget=monster(17); sealedTarget.x=104
for _,t in ipairs(w.tiles) do t.walkable=t.y==100; t.blocksSight=false end
local blocker=monster(18); blocker.x=101; w.creatures={sealedTarget,blocker}
check(not Hunt.reachableTarget({attackRange=1},w,sealedTarget),'occupied narrow corridor blocks access to a firing tile')
w.creatures={sealedTarget}
check(Hunt.reachableTarget({attackRange=1},w,sealedTarget),'removing corridor blocker restores access')
w=world(); for _,t in ipairs(w.tiles) do t.stepable=true end
tile(w,101,100).walkable=false
local shortcutRoute={route={{x=103,y=100,z=7}},passableShortcuts=true}
check(Hunt.next(shortcutRoute,Hunt.session(),w,0).key=='RIGHT','shorter route uses a physically passable object tile')
shortcutRoute.passableShortcuts=false
check(Hunt.next(shortcutRoute,Hunt.session(),w,0).key=='UP','disabled object shortcuts retain the longer clean route')
tile(w,101,100).stepable=false; shortcutRoute.passableShortcuts=true
check(Hunt.next(shortcutRoute,Hunt.session(),w,0).key=='UP','solid not-walkable object remains blocked even when shortcuts are enabled')
w=world(); s=Hunt.session()
for _,t in ipairs(w.tiles) do t.walkable=t.y==100; t.stepable=t.walkable end
tile(w,101,100).walkable=false
local fieldRoute={route={{x=103,y=100,z=7}}}
check(Hunt.next(fieldRoute,s,w,0).key=='RIGHT','route fallback crosses physically passable field in narrow corridor')
tile(w,101,100).stepable=false
check(Hunt.path(w,fieldRoute.route[1],0,nil,false,true)==nil,'field fallback never permits a solid obstacle')
tile(w,101,100).stepable=true; w.creatures={monster(18)}
check(Hunt.path(w,fieldRoute.route[1],0,nil,false,true)==nil,'field fallback still rejects occupied tile')
w=world(); s=Hunt.session(); w.creatures={monster(17)}
for i=0,4 do check(Hunt.next(p,s,w,i*300).key=='SPACE','target acquisition retries with observed snapshots') end
check(Hunt.next(p,s,w,1500).kind=='log','exhausted acquisition batch backs off without ending hunt')
check(Hunt.next(p,s,w,1600).kind=='step','route continues during unsuccessful acquisition cooldown')
check(Hunt.next(p,s,w,3500).key=='SPACE','acquisition retries after cooldown')
w.targetId=17
check(Hunt.next(p,s,w,3600).kind~='stop','successful target selection resumes combat')
w=world(); s=Hunt.session(); w.creatures={monster(17)}; w.targetId=17
Hunt.next(lootProfile,s,w,0)
w.creatures={}; w.targetId=0
Hunt.next(lootProfile,s,w,100)
Hunt.next(lootProfile,s,w,4000)
check(#s.pending==1,'missing corpse tracking survives the old 2.5 second timeout')
tile(w,101,100).items={{id=123,instance='late-body',corpse=true}}
action=Hunt.next(lootProfile,s,w,4100)
check(#s.queue==1 and action.kind=='loot','late visible corpse is queued and looted')
w=world(); s=Hunt.session(); local firstMob=monster(17); local secondMob=monster(18); secondMob.x=102
w.creatures={firstMob,secondMob}; w.targetId=17; Hunt.next(lootProfile,s,w,0)
w.targetId=18; Hunt.next(lootProfile,s,w,100)
w.creatures={secondMob}; tile(w,101,100).items={{id=123,instance='switched-body',corpse=true}}
Hunt.next(lootProfile,s,w,200)
check(#s.queue==1 and s.queue[1].instance=='switched-body','previously attacked monster death is detected while another target is selected')
w=world(); s=Hunt.session(); s.queue={{x=101,y=100,z=7,id=123,instance='buried',expires=120000}}
tile(w,101,100).items={{id=123,instance='buried',corpse=true},{id=123,instance='upper',corpse=true}}
action=Hunt.next(lootProfile,s,w,0)
check(action.kind~='lootStack' and not s.queue[1].looted,'ambiguous stack does not receive a blind top-item click')
check(#s.queue==1 and s.queue[1].routeDeferUntil==30000,'ambiguous stack retains individual tasks and releases route priority')
tile(w,101,100).items={{id=123,instance='upper',corpse=true}}
tile(w,100,101).items={{id=123,instance='buried',corpse=true}}
action=Hunt.next(lootProfile,s,w,30100)
check(action.kind=='loot' and action.corpse.y==101,'separated known corpse is relocated by identity and looted')
w=world(); s=Hunt.session(); s.queue={{x=101,y=100,z=7,id=123,instance='other-floor',expires=120000}}
s.transition={from=stairs.route[1],toZ=8,deadline=3000}; w.player.z=8
Hunt.next(stairs,s,w,100)
check(#s.queue==1,'confirmed stair transition preserves queued corpses on previous floor')
w=world(); s=Hunt.session()
local passBy={route={{x=103,y=100,z=7}},loot={enabled=true,mode='rightClick'},skin={enabled=false}}
local rememberedBody={x=98,y=100,z=7,id=123,instance='behind-route',expires=600000}
s.queue={rememberedBody}; tile(w,98,100).items={{id=123,instance=rememberedBody.instance,corpse=true}}
check(Hunt.next(passBy,s,w,0).key=='LEFT' and #s.queue==1,'one-step pickup behind player is allowed within the total detour budget')
w.player.x=99
action=Hunt.next(passBy,s,w,180000)
check(action.kind=='loot' and action.corpse==rememberedBody,'later adjacent pass loots remembered corpse without an approach')
Hunt.result(passBy,s,action,true,180000)
check(#s.queue==0,'completed opportunistic loot is removed from pending map')
w=world(); s=Hunt.session(); s.queue={{x=90,y=100,z=7,id=123,instance='unloaded-behind',expires=600000}}
check(Hunt.next(passBy,s,w,0).key=='RIGHT' and #s.queue==1,'unloaded remembered corpse does not pull route back into old terrain')
w=world(); s=Hunt.session()
local sideBody={x=101,y=102,z=7,id=123,instance='near-route',expires=600000}
s.queue={sideBody}; tile(w,101,102).items={{id=123,instance=sideBody.instance,corpse=true}}
check(Hunt.next(passBy,s,w,0).key=='DOWN','nearby off-route corpse gets one bounded lateral pickup step')
w.player.y=101
check(Hunt.next(passBy,s,w,100).kind=='loot','short pickup reaches use range without chasing the corpse tile')
w.player.y=100; s=Hunt.session(); s.queue={sideBody}
Hunt.next(passBy,s,w,0)
check(Hunt.next(passBy,s,w,3100).key=='RIGHT' and sideBody.retryAt==8100,'failed local pickup backs off and resumes route')
w=world(); s=Hunt.session(); sideBody.retryAt=nil; s.queue={sideBody}; tile(w,101,102).items={{id=123,instance=sideBody.instance,corpse=true}}
for _,t in ipairs(w.tiles) do if t.y==101 then t.walkable=false end end
check(Hunt.lootStep(passBy,s,w,0,passBy.route[1])==nil,'local pickup requires a complete short walkable path')
w=world(); s=Hunt.session(); s.queue={sideBody}; sideBody.retryAt=nil
tile(w,101,102).items={{id=123,instance=sideBody.instance,corpse=true}}
passBy.lootDistance=1
check(Hunt.lootStep(passBy,s,w,0,passBy.route[1])==nil,'loot distance one disables all corpse approaches')
passBy.lootDistance=2
check(Hunt.lootStep(passBy,s,w,0,passBy.route[1]).key=='DOWN','loot distance two permits the nearby pickup')
w=world(); s=Hunt.session()
for x=105,107 do w.tiles[#w.tiles+1]={x=x,y=100,z=7,walkable=true,blocksSight=false,items={}} end
local farBody={x=106,y=100,z=7,id=123,instance='six-away',expires=600000}
s.queue={farBody}; tile(w,106,100).items={{id=123,instance=farBody.instance,corpse=true}}
local wideLoot={lootDistance=6,route={{x=107,y=100,z=7}},loot={enabled=true,mode='rightClick'}}
check(Hunt.lootStep(wideLoot,s,w,0,wideLoot.route[1]).key=='RIGHT','six-tile loot radius permits a five-step approach')
wideLoot.lootDistance=3; s=Hunt.session(); s.queue={farBody}
check(Hunt.lootStep(wideLoot,s,w,0,wideLoot.route[1])==nil,'smaller loot radius excludes the same distant corpse')
wideLoot.lootDistance=10; wideLoot.route={{x=98,y=100,z=7}}
check(Hunt.lootStep(wideLoot,s,w,0,wideLoot.route[1])==nil,'extended radius still rejects movement away from waypoint')
w=world(); s=Hunt.session()
local watcher={attackRange=6,route=p.route,loot={enabled=true,mode='rightClick'}}
local unselected=monster(31); local fighting=monster(32); fighting.x=103
w.creatures={unselected,fighting}; w.targetId=32
Hunt.next(watcher,s,w,0)
w.creatures={fighting}; tile(w,101,100).items={{id=123,instance='unselected-death',corpse=true}}
Hunt.next(watcher,s,w,100)
check(#s.queue==1 and s.queue[1].instance=='unselected-death','visible monster death is tracked even if it was never selected')
w=world(); s=Hunt.session()
local passing={attackRange=6,route={{x=101,y=100,z=7},{x=104,y=100,z=7}}}
w.creatures={monster(17)}; w.targetId=17
Hunt.next(passing,s,w,0)
check(s.passedWaypoint and s.index==1,'combat records ordinary waypoint passed within one clear tile without interrupting attack')
w.player.x=103; w.targetId=0; w.creatures={}
check(Hunt.next(passing,s,w,100).kind=='log' and s.index==2,'after combat passed waypoint advances without walking back')
w=world(); s=Hunt.session(); w.creatures={monster(17)}; w.targetId=17
local exactStair={attackRange=6,route={{x=101,y=100,z=7,transition={key='DOWN',toZ=8}},{x=104,y=100,z=8}}}
Hunt.next(exactStair,s,w,0)
check(not s.passedWaypoint,'stair waypoint never receives proximity completion')
w=world(); s=Hunt.session(); w.targetId=17; local atGap=monster(17); atGap.x=103; w.creatures={atGap}
local gapLoot={experimentalKiting=true,kiteDistance=3,attackRange=6,route=p.route,loot={enabled=true,mode='rightClick'}}
s.queue={{x=100,y=101,z=7,id=123,instance='at-gap',expires=10000}}
tile(w,100,101).items={{id=123,instance='at-gap',corpse=true}}
check(Hunt.next(gapLoot,s,w,0).kind=='loot','desired kiting gap permits adjacent loot while retaining attack')
w=world(); s=Hunt.session()
for x=96,97 do w.tiles[#w.tiles+1]={x=x,y=100,z=7,walkable=true,blocksSight=false,items={}} end
s.queue={{x=96,y=100,z=7,id=123,instance='costly',expires=10000}}
tile(w,96,100).items={{id=123,instance='costly',corpse=true}}
check(Hunt.lootStep({lootDistance=6},s,w,0,{x=104,y=100,z=7})==nil,'pickup exceeding four extra walking steps remains pending')
w=world(); s=Hunt.session(); w.targetId=17; w.creatures={monster(17)}
Hunt.next(watcher,s,w,0)
local dead=monster(17); dead.healthPercent=0; dead.x=102; w.creatures={dead}
tile(w,102,100).items={{id=123,instance='final-position',corpse=true}}
Hunt.next(watcher,s,w,100)
check(#s.queue==1 and s.queue[1].x==102,'dead snapshot final position overrides last living position for corpse detection')
w=world(); s=Hunt.session(); local beyondWall=monster(17); beyondWall.x=103
local observedDuringClear=monster(18); observedDuringClear.x=99
w.creatures={beyondWall,observedDuringClear}; w.targetId=17
for _,t in ipairs(w.tiles) do if t.x==101 then t.walkable=false; t.blocksSight=true end end
check(Hunt.next(watcher,s,w,0).key=='COMMA','unreachable selection enters clearing while other monsters are observed')
w.creatures={beyondWall}; w.targetId=0
tile(w,99,100).items={{id=123,instance='during-clear',corpse=true}}
Hunt.next(watcher,s,w,100)
check(#s.queue==1 and s.queue[1].instance=='during-clear','monster seen only during target clearing still produces a corpse task')
w=world(); s=Hunt.session(); s.queue={{x=90,y=100,z=7,id=123,instance='explain',expires=600000}}
Hunt.next(passBy,s,w,0)
check(#s.diagnostics==1 and string.find(s.diagnostics[1],'tile outside loaded map',1,true),'pending loot diagnostic identifies unloaded corpse')
Hunt.next(passBy,s,w,100)
check(#s.diagnostics==0,'pending loot diagnostics are rate limited')
w=world(); s=Hunt.session()
local pausedBody={x=101,y=100,z=7,id=18190,instance='pirate-pause',expires=600000,retryAt=9000,settlingAt=0}
s.queue={pausedBody}; s.localPickup={corpse=pausedBody,started=0}; s.corpseHold={corpse=pausedBody,stage='loot',untilTime=1200}
tile(w,101,100).items={{id=18190,instance=pausedBody.instance,container=true}}
Hunt.resume(lootProfile,s,w,100)
check(#s.queue==1 and not s.localPickup and not s.corpseHold and not pausedBody.settlingAt,'resume retains confirmed corpse but clears stale approach and interaction state')
check(Hunt.next(lootProfile,s,w,200).kind=='loot','retained pirate corpse is revalidated and looted after resume')
Hunt.resume(lootProfile,s,w,300); tile(w,101,100).items={}
check(Hunt.next(lootProfile,s,w,400).kind~='loot' and #s.queue==1,'disappeared paused corpse is retained for recheck without clicking')
Hunt.next(lootProfile,s,w,900)
check(Hunt.next(lootProfile,s,w,1500).kind=='log' and #s.queue==0,'paused corpse absent across repeated reads is discarded')
w=world(); s=Hunt.session()
s.queue={{x=101,y=100,z=7,id=18202,instance='brief-miss',expires=10000}}
check(Hunt.next(lootProfile,s,w,0).kind~='loot' and #s.queue==1,'single missing Marauder snapshot cannot remove loot task')
tile(w,101,100).items={{id=18202,instance='brief-miss',container=true}}
check(Hunt.next(lootProfile,s,w,100).kind=='loot' and not s.queue[1].missingSince,'reappearing Marauder is looted and clears missing timer')
bot.log(count..' world-hunt assertions passed')
