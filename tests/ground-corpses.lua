local function check(ok,message) assert(ok,message); bot.log('PASS: '..message) end
local function fixture()
    local p={lootDistance=3,loot={enabled=true,mode='rightClick'},skin={enabled=false},route={{x=104,y=100,z=7}}}
    local w={player={x=100,y=100,z=7,health=245,maxHealth=245,mana=0},targetId=0,creatures={},tiles={}}
    for x=98,104 do for y=98,102 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,blocksSight=false,items={}} end end
    return p,Hunt.session(),w
end
local function tile(w,x,y)
    for _,t in ipairs(w.tiles) do if t.x==x and t.y==y and t.z==w.player.z then return t end end
end
local function body(instance,id) return {id=id or 18190,instance=instance,container=true,corpse=false,knownCorpse=true,dragTop=true} end
local p,s,w=fixture()
tile(w,101,100).items={body('missed')}
local action=Hunt.next(p,s,w,0)
check(#s.queue==1 and s.queue[1].discovery=='known ID' and action.kind=='loot','known visible corpse is queued and looted without observing any monster or death')
check(s.queue[1].targetName=='Pirate Buccaneer','verified built-in corpse type retains its monster name')
Hunt.result(p,s,action,true,10)
check(#s.queue==0,'gold-only click completes the newly discovered corpse task')
Hunt.next(p,s,w,300)
check(#s.queue==0,'same handled corpse is not requeued on the next scan')
local saved=tile(w,101,100).items;tile(w,101,100).items={};Hunt.next(p,s,w,600)
tile(w,101,100).items=saved;Hunt.resume(p,s,w,700);Hunt.next(p,s,w,800)
check(#s.queue==0,'revisit and pause/resume retain handled corpse identity')
tile(w,101,100).items={body('new-death')};Hunt.next(p,s,w,1100)
check(#s.queue==1 and s.queue[1].instance=='new-death','a different corpse instance of the same type is still discovered')

p,s,w=fixture();tile(w,101,100).items={{id=2854,instance='bag',container=true},{id=999,instance='unknown',corpse=true}, {id=18190,instance='not-container',knownCorpse=true}}
Hunt.next(p,s,w,0)
check(#s.queue==0,'unknown bags and types, and items without corpse/container flags, are excluded')
tile(w,101,100).items={body('disabled')};p.loot.enabled=false;Hunt.next(p,s,w,300)
check(#s.queue==0,'disabled looting does not collect unsolicited ground tasks')

p,s,w=fixture();tile(w,101,100).items={body('lower'),body('upper')};Hunt.next(p,s,w,0)
check(#s.queue==2,'all known corpse instances in a stack are discovered independently')
Hunt.next(p,s,w,300);check(#s.queue==2,'stack tasks are not duplicated by later scans')

p,s,w=fixture();tile(w,101,100).items={body('matched')}
s.pending={{target={id=17,name='Pirate Buccaneer',x=101,y=100,z=7},baseline={},waitUntil=0,untilTime=10000}}
Hunt.next(p,s,w,0)
check(#s.queue==1 and #s.pending==0,'ground scan and death evidence merge without duplicate tasks or false awaiting-evidence markers')

p,s,w=fixture();tile(w,101,100).items={body('old')}
s.pending={{target={id=17,name='Pirate Buccaneer',x=101,y=100,z=7},baseline={['old:18190']=true},waitUntil=0,untilTime=10000}}
Hunt.next(p,s,w,0)
check(#s.queue==1 and #s.pending==0,'known corpse resolves a position check without claiming a monster death')

p,s,w=fixture();tile(w,101,100).items={body('early')};w.healingBlocksMovement=true
Hunt.next(p,s,w,0)
check(#s.queue==1,'ground discovery still runs when healing temporarily blocks the action planner')
w.tiles[#w.tiles+1]={x=101,y=100,z=8,walkable=true,items={body('other-floor')}};Hunt.next(p,s,w,300)
check(#s.queue==1,'other floors in a supplied snapshot are excluded')
w.player.z=8;Hunt.next(p,s,w,310)
check(#s.queue==2,'changing floor triggers a scan immediately without waiting for the scan interval')

p,s,w=fixture();tile(w,101,100).items={body('unknown-name',555)};p.skin={enabled=true,key='1'}
action=Hunt.next(p,s,w,0);Hunt.result(p,s,action,true,10)
check(action.kind=='loot' and #s.queue==0,'registering an unnamed type enables loot without blindly applying the skin tool')

p,s,w=fixture();w.healingBlocksMovement=true
for i=1,256 do s.queue[i]={id=18190,instance='reserved'..i,x=104,y=100,z=7,expires=600000} end
tile(w,101,100).items={body('overflow')};Hunt.next(p,s,w,0)
check(#s.queue==256 and s.queue[1].instance=='reserved1' and not s.handled['overflow:18190'],'full queue preserves existing work and does not mark an unqueued corpse handled')
table.remove(s.queue,256);Hunt.next(p,s,w,300)
check(#s.queue==256 and s.queue[256].instance=='overflow','a capacity-rejected corpse is discovered again when space becomes available')

p,s,w=fixture()
local mob={id=17,name='Pirate Buccaneer',kind='monster',healthPercent=100,removed=false,x=101,y=100,z=7}
w.creatures={mob};w.targetId=17;Hunt.next(p,s,w,0)
w.targetId=0;Hunt.next(p,s,w,100)
check(#s.pending==0 and s.observedMonsters[17]~=nil,'deselected living monster remains observed without a corpse marker')
w.creatures={};Hunt.next(p,s,w,200)
check(#s.pending==1,'subsequent disappearance starts a last-position check')
Hunt.next(p,s,w,3000)
check(#s.pending==1,'delayed appearance still has a bounded background check after the route wait')
Hunt.next(p,s,w,10300)
check(#s.pending==0,'empty loaded last position expires instead of keeping a phantom corpse marker')
tile(w,101,100).items={body('much-later')};Hunt.next(p,s,w,10600)
check(#s.queue==1,'known ground scan still recovers a corpse after its position check expired')

p,s,w=fixture()
s.pending={{target=mob,baseline={},waitUntil=2500,untilTime=120000}}
w.creatures={mob};w.healingBlocksMovement=true;Hunt.next(p,s,w,0)
check(#s.pending==0,'living monster clears a stale position check even while healing preempts planning')

p,s,w=fixture()
local away={id=17,name='Pirate Buccaneer',x=120,y=100,z=7}
s.pending={{target=away,baseline={},waitUntil=2500,untilTime=120000}}
Hunt.next(p,s,w,3000)
check(#s.pending==1 and string.find(s.pending[1].status,'outside loaded map')~=nil,'out-of-view last position retains a truthful revisit marker')
w.tiles[#w.tiles+1]={x=120,y=100,z=7,walkable=true,items={body('revisited')}}
Hunt.next(p,s,w,6000)
check(#s.pending==0 and #s.queue==1,'revisiting known corpse resolves the position check without duplicate tasks')

p,s,w=fixture();tile(w,101,100).items={{id=1987,instance='old-bag',container=true}}
s.pending={{target=mob,baseline={['old-bag:1987']=true},waitUntil=0,untilTime=120000}}
Hunt.next(p,s,w,0)
check(#s.queue==0,'old unknown ground bag is never adopted as a corpse by the positional fallback')

p,s,w=fixture();p.loot.enabled=false;p.skin={enabled=true,key='1',targets={'Necromancer'}}
tile(w,101,100).items={{id=18174,instance='fresh-necromancer',container=true,corpse=false,knownCorpse=false,dragTop=true}}
action=Hunt.next(p,s,w,0)
check(action.kind=='skin' and action.corpse.targetName=='Necromancer' and action.corpse.id==18174,
    'fresh Necromancer corpse is named and skinned even when the client known-corpse flag is absent')

p,s,w=fixture();p.loot.enabled=false;p.skin={enabled=true,key='1',targets={'Necromancer'}}
tile(w,101,100).items={{id=18175,instance='aged-necromancer',container=true,corpse=true,knownCorpse=false,dragTop=true}}
action=Hunt.next(p,s,w,0)
check(action.kind=='skin','aged Necromancer stage alone does not prove prior skinning')
Hunt.result(p,s,action,true,10)
action=Hunt.next(p,s,w,1000)
check(action.kind~='skin','handled Necromancer keeps its recorded skin result instead of repeating the input')

p,s,w=fixture();mob={id=41,name='Larva',kind='monster',healthPercent=100,removed=false,x=101,y=100,z=7}
w.creatures={mob};w.targetId=41;tile(w,101,100).items={body('old-body')};Hunt.next(p,s,w,0)
w.creatures={};w.targetId=0
tile(w,101,100).items={{id=6023,instance='new-stacked-larva',container=true},body('old-body')}
Hunt.next(p,s,w,100)
local stackedLarva=false;local reassignedOld=false
for _,corpse in ipairs(s.queue) do
    if corpse.instance=='new-stacked-larva' and corpse.targetName=='Larva' then stackedLarva=true end
    if corpse.instance=='old-body' and corpse.targetName=='Larva' then reassignedOld=true end
end
check(stackedLarva and not reassignedOld,'fresh unknown corpse atop an existing corpse is retained without reassigning the old body')

p,s,w=fixture();mob={id=42,name='Larva',kind='monster',healthPercent=100,removed=false,x=101,y=100,z=7}
w.creatures={mob};w.targetId=42;Hunt.next(p,s,w,0)
w.creatures={};w.targetId=0;tile(w,102,100).items={{id=6023,instance='fast-larva',container=true}}
Hunt.next(p,s,w,100)
local nearbyLarva=false
for _,corpse in ipairs(s.queue) do if corpse.instance=='fast-larva' and corpse.x==102 then nearbyLarva=true end end
check(nearbyLarva,'one unique new corpse beside the final living position is queued')

p,s,w=fixture();mob={id=43,name='Larva',kind='monster',healthPercent=100,removed=false,x=101,y=100,z=7}
w.creatures={mob};w.targetId=43;Hunt.next(p,s,w,0)
w.creatures={};w.targetId=0;tile(w,102,100).items={{id=2853,instance='dropped-bag',container=true}}
Hunt.next(p,s,w,100)
check(#s.queue==0,'normal dropped bag beside a lost target is not guessed as a corpse')
