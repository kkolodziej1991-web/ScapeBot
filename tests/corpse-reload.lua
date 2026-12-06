local function check(ok,message) assert(ok,message); bot.log('PASS: '..message) end
local function tile(w,x,y) for _,t in ipairs(w.tiles) do if t.x==x and t.y==y then return t end end end
local function body(key,id,top) return {id=id or 18190,instance=key,container=true,knownCorpse=true,dragTop=top~=false} end
local function ground(key) return {id=231,instance=key} end
local function fixture()
 local p={lootDistance=6,lootBeforeRoute=true,loot={enabled=true},skin={enabled=false},route={{x=105,y=100,z=7}}}
 local w={player={x=100,y=100,z=7,health=245,maxHealth=245,mana=0,walking=false},targetId=0,creatures={},tiles={}}
 for y=98,102 do for x=98,105 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,items={}} end end
 tile(w,101,100).items={ground('g0'),body('old')}
 return p,Hunt.session(),w
end
local function complete(p,s,w)
 local a=Hunt.next(p,s,w,0); check(a.kind=='loot','fixture opens initial corpse')
 Hunt.result(p,s,a,true,0);return a.corpse
end

local p,s,w=fixture();local c=complete(p,s,w)
Hunt.resume(p,s,w,100)
tile(w,101,100).items={ground('g0'),body('resume-same-ground')}
Hunt.next(p,s,w,200)
check(#s.queue==0 and c.instance=='resume-same-ground' and c.looted,'resume rebinds completed corpse even when the ground address stays unchanged')

p,s,w=fixture();c=complete(p,s,w)
Hunt.resume(p,s,w,100)
tile(w,101,100).items={ground('g0'),body('new-after-pause'),body('old-after-pause',nil,false)}
Hunt.next(p,s,w,200)
check(#s.queue==1 and s.queue[1].instance=='new-after-pause' and c.instance=='old-after-pause','resume keeps a new top corpse pending while preserving the completed lower corpse')

p,s,w=fixture();c=complete(p,s,w)
tile(w,101,100).items={ground('g1'),body('recreated')}
Hunt.next(p,s,w,300)
check(#s.queue==0 and c.instance=='recreated' and c.looted,'visible tile recreation preserves completed corpse instead of reopening it')
local visible=w.tiles;w.tiles={tile(w,100,100)};Hunt.next(p,s,w,600)
w.tiles=visible;tile(w,101,100).items={ground('g2'),body('revisit')};Hunt.next(p,s,w,900)
check(#s.queue==0 and c.instance=='revisit','revisit with different addresses retains loot completion')
Hunt.resume(p,s,w,1000);tile(w,101,100).items={ground('g3'),body('resume')};Hunt.next(p,s,w,1100)
check(#s.queue==0 and c.instance=='resume','pause/resume preserves physical tile history for pointer rebinding')

p,s,w=fixture();c=complete(p,s,w)
tile(w,101,100).items={ground('g1'),body('new-kill'),body('old-reloaded',nil,false)}
local a=Hunt.next(p,s,w,300)
check(#s.queue==1 and a.kind=='loot' and a.corpse.instance=='new-kill' and c.instance=='old-reloaded','new top corpse remains unlooted when an old same-type corpse reloads underneath')

p,s,w=fixture();c=complete(p,s,w)
tile(w,101,100).items={ground('g0'),body('new-visible-kill')};Hunt.next(p,s,w,300)
check(#s.queue==0 and c.instance=='new-visible-kill' and c.looted,'recent same-layout pointer refresh without death evidence retains completed state')

p,s,w=fixture();c=complete(p,s,w)
local observed={id=17,name='Pirate Buccaneer',kind='monster',healthPercent=100,removed=false,x=101,y=100,z=7}
w.creatures={observed};w.targetId=17;Hunt.next(p,s,w,100)
w.creatures={};w.targetId=0;tile(w,101,100).items={ground('g0'),body('observed-new-kill')}
a=Hunt.next(p,s,w,300)
check(#s.queue==1 and a.kind=='loot' and a.corpse.instance=='observed-new-kill','observed monster death prevents a real new corpse inheriting recent completion')

p,s,w=fixture();c=complete(p,s,w)
tile(w,101,100).items={ground('g0')}
Hunt.next(p,s,w,300);Hunt.next(p,s,w,900);Hunt.next(p,s,w,1400)
tile(w,101,100).items={ground('g0'),body('old')};Hunt.next(p,s,w,1700)
check(#s.queue==1,'confirmed loaded absence permits a new corpse reusing the old address')

p,s,w=fixture();c=complete(p,s,w)
tile(w,101,100).items={};tile(w,100,101).items={ground('other'),body('old')};Hunt.next(p,s,w,300)
check(#s.queue==1 and s.queue[1].y==101,'old completion at a different coordinate cannot suppress reused address')

p,s,w=fixture();c=complete(p,s,w)
visible=w.tiles;w.tiles={tile(w,100,100)};Hunt.next(p,s,w,700000)
w.tiles=visible;tile(w,101,100).items={ground('late-ground'),body('late-revisit')};Hunt.next(p,s,w,700300)
check(#s.queue==0 and c.instance=='late-revisit','completed corpse memory survives revisits beyond task ten-minute expiry')

p,s,w=fixture()
tile(w,101,100).items={ground('g0'),body('upper'),body('lower',nil,false)}
a=Hunt.next(p,s,w,0);local upper=a.corpse;Hunt.result(p,s,a,true,0)
tile(w,101,100).items={ground('g1'),body('upper-new'),body('lower-new',nil,false)}
a=Hunt.next(p,s,w,300)
check(a.kind=='moveCorpse' and a.corpse==upper and a.sourceCount==2,'same-type stack retains processed upper and unfinished lower after reload')
Hunt.result(p,s,a,true,300)
tile(w,101,100).items={ground('g2'),body('remaining-lower')}
tile(w,100,100).items={ground('destination'),body('moved-upper')}
a=Hunt.next(p,s,w,500)
check(not s.stackMove and upper.looted and upper.x==100 and upper.instance=='moved-upper','source count reduction and unique destination confirm drag across pointer recreation')
check(a.kind=='loot' and a.corpse.x==101 and a.corpse.instance=='remaining-lower','drag immediately continues with freshly rebound lower corpse on the original tile')
Hunt.result(p,s,a,true,500)
visible=w.tiles;w.tiles={tile(w,102,100)};Hunt.next(p,s,w,800)
w.tiles=visible;tile(w,101,100).items={ground('g3'),body('lower-return')};tile(w,100,100).items={ground('d2'),body('upper-return')}
Hunt.next(p,s,w,1100)
check(#s.queue==0,'both moved and remaining processed corpses stay completed on later visit')

p,s,w=fixture()
tile(w,101,100).items={ground('g0'),body('upper'),body('lower',nil,false)}
a=Hunt.next(p,s,w,0);Hunt.result(p,s,a,true,0);a=Hunt.next(p,s,w,300);Hunt.result(p,s,a,true,300)
tile(w,101,100).items={ground('g1'),body('upper-recreated'),body('lower-recreated',nil,false)}
tile(w,100,100).items={ground('destination'),body('unrelated')};Hunt.next(p,s,w,500)
check(s.stackMove~=nil,'unrelated destination item without source count reduction cannot confirm drag')

p,s,w=fixture()
tile(w,101,100).items={ground('g0'),body('pirate'),{id=2854,instance='bag1',container=true},{id=2854,instance='bag2',container=true}}
s.pending={{target={id=17,name='Pirate Buccaneer',x=101,y=100,z=7},baseline={},waitUntil=0,untilTime=10000}}
Hunt.next(p,s,w,0)
check(#s.queue==1 and s.queue[1].id==18190,'known pirate corpse prevents nearby ground bags becoming phantom corpse tasks')

p,s,w=fixture();tile(w,101,100).items={ground('g0'),{id=777,instance='old-container',container=true}}
local mob={id=17,name='Unknown',kind='monster',x=101,y=100,z=7,healthPercent=100,removed=false}
w.targetId=17;w.creatures={mob};Hunt.next(p,s,w,0)
w.targetId=0;w.creatures={};tile(w,101,100).items={ground('g1'),{id=777,instance='new-pointer',container=true}};Hunt.next(p,s,w,300)
check(#s.queue==0,'container pointer recreation alone is not evidence of a newly dropped corpse')

p,s,w=fixture();w.player.y=99
tile(w,101,100).items={ground('g0'),body('upper'),body('lower',nil,false)}
a=Hunt.next(p,s,w,0);Hunt.result(p,s,a,true,0);a=Hunt.next(p,s,w,300);Hunt.result(p,s,a,true,300)
Hunt.next(p,s,w,1800);a=Hunt.next(p,s,w,2100)
check(a.kind=='step' and (a.key=='RIGHT' or a.key=='DOWN'),'unconfirmed diagonal drag gets one safe cardinal approach for its retry')
w.player.x=w.player.x+(a.key=='RIGHT' and 1 or 0);w.player.y=w.player.y+(a.key=='DOWN' and 1 or 0)
a=Hunt.next(p,s,w,2300)
check(a.kind=='moveCorpse' and a.to.x==w.player.x and a.to.y==w.player.y,'retry drops onto the updated player tile after bounded sidestep')
