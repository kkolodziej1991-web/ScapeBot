local function check(ok,message) assert(ok,message);bot.log('PASS: '..message) end
local function cell(c) return c.x..':'..c.y..':'..c.z end
local function world()
 local w={player={x=100,y=100,z=7,health=245,maxHealth=245,mana=0,walking=false},targetId=0,creatures={},tiles={},_tileLookup={}}
 for y=94,106 do for x=94,106 do local t={x=x,y=y,z=7,walkable=true,blocksSight=false,items={}};w.tiles[#w.tiles+1]=t;w._tileLookup[cell(t)]=t end end
 return w
end
local function tile(w,x,y) for _,t in ipairs(w.tiles) do if t.x==x and t.y==y then return t end end end
local function corpse(w,s,x,y,name)
 local c={x=x,y=y,z=7,id=123,instance=name,expires=600000}
 local items=tile(w,x,y).items;items[#items+1]={id=123,instance=name,container=true,dragTop=true};s.queue[#s.queue+1]=c;return c
end
local function profile() return {lootBeforeRoute=true,lootDistance=6,loot={enabled=true,mode='rightClick'},skin={enabled=false},route={{x=104,y=100,z=7}}} end
local w,s,p,a
w=world();s=Hunt.session();p=profile()
local north=corpse(w,s,100,98,'north');local east=corpse(w,s,102,100,'east');local southeast=corpse(w,s,102,101,'southeast')
a=Hunt.lootStep(p,s,w,0,p.route[1])
check(a.key=='RIGHT' and a.lootGroup==2,'one shared approach is preferred over an equal-length single-corpse stop')
w.player.x=101
a=Hunt.next(p,s,w,100);check(a.kind=='loot' and a.corpse==east,'shared approach opens the first adjacent corpse')
Hunt.result(p,s,a,'complete',100)
a=Hunt.next(p,s,w,250);check(a.kind=='loot' and a.corpse==southeast,'second corpse is looted without another walking step')
Hunt.result(p,s,a,'complete',250)
check(#s.queue==1 and s.queue[1]==north,'grouped loot retains other corpses without claiming them collected')
w=world();s=Hunt.session();p=profile();p.lootBeforeRoute=false;p.route[1]={x=100,y=94,z=7}
corpse(w,s,100,98,'north');corpse(w,s,102,100,'east');corpse(w,s,102,101,'southeast')
a=Hunt.lootStep(p,s,w,0,p.route[1])
check(a.key=='UP','group reward cannot outweigh the shorter normal route detour')
w=world();s=Hunt.session();p=profile()
local lower=corpse(w,s,101,100,'lower');tile(w,101,100).items[1].dragTop=false
tile(w,101,100).items[2]={id=2853,instance='unknown-bag',container=true,dragTop=true}
Hunt.next(p,s,w,0)
check(lower.retryAt==30000 and lower.stackWatch~=nil,'blocked stack stores a change-sensitive retry with bounded timer fallback')
Hunt.next(p,s,w,1000)
check(lower.retryAt==30000 and not lower.looted,'unchanged stack does not repeatedly click or reset its deadline')
tile(w,101,100).items[2]=nil;tile(w,101,100).items[1].dragTop=true
a=Hunt.next(p,s,w,1250)
check(a.kind=='loot' and a.corpse==lower and not lower.routeDeferUntil,'exposed lower corpse wakes within a quarter second instead of waiting thirty seconds')
w=world();s=Hunt.session();p=profile()
lower=corpse(w,s,101,100,'lower');tile(w,101,100).items[1].dragTop=false
tile(w,101,100).items[2]={id=2853,instance='unknown-bag',container=true,dragTop=true}
Hunt.next(p,s,w,0);Hunt.next(p,s,w,30000)
check(lower.retryAt==60000 and not lower.looted,'unchanged ambiguous top gets only a bounded fallback recheck')
-- Loss of some other corpse with the same type must not confirm our drag.
w=world();s=Hunt.session();p=profile()
local upper=corpse(w,s,101,100,'upper');lower=corpse(w,s,101,100,'lower');tile(w,101,100).items[2].dragTop=false
a=Hunt.next(p,s,w,0);Hunt.result(p,s,a,'complete',0)
a=Hunt.next(p,s,w,1000);check(a.kind=='moveCorpse','completed top blocks a concrete lower task before separation is planned')
Hunt.result(p,s,a,true,1000)
tile(w,101,100).items[2]=nil;tile(w,100,100).items={{id=123,instance='unrelated',container=true}}
Hunt.next(p,s,w,1100)
check(s.stackMove~=nil and upper.x==101,'another same-type corpse disappearing cannot confirm a still-present source')
-- Kiting tie-breaker is independent of historical-learning enablement.
w=world();s=Hunt.session();p=profile();p.experimentalKiting=true;p.attackRange=6;p.kiteDistance=3;p.diagonalKiting=true
local dragon={id=17,name='Dragon',kind='monster',healthPercent=100,x=103,y=100,z=7,removed=false}
w.creatures={dragon};w.targetId=17
corpse(w,s,100,104,'south')
a=Hunt.kite(p,s,w,0,dragon)
check(a and a.key=='DOWN','equally safe diagonal kite positions favor pending loot without learned data')
w.creatures[2]={id=18,name='Dragon',kind='monster',healthPercent=100,x=100,y=102,z=7,removed=false}
a=Hunt.kite(p,s,w,0,dragon)
check(a and a.key=='UP','loot preference never pulls the character toward the closer second monster')
-- Consecutive points passed during combat are remembered with learning off.
w=world();s=Hunt.session();p=profile();p.attackRange=6
p.route={{x=100,y=100,z=7},{x=102,y=100,z=7},{x=106,y=100,z=7}}
w.creatures={{id=17,name='Dragon',kind='monster',healthPercent=100,x=101,y=103,z=7,removed=false}};w.targetId=17
Hunt.next(p,s,w,0);w.player.x=102;Hunt.next(p,s,w,100)
check(s.lootRoutePass and s.lootRoutePass.positions[1] and s.lootRoutePass.positions[2],'combat detour records consecutive actually passed ordinary waypoints')
w.player.x=104;w.targetId=0;w.creatures={};s.pending={};s.tracked={};s.active=nil;s.focus=nil
Hunt.next(p,s,w,5000);Hunt.next(p,s,w,5100)
check(s.index==3,'route consumes passed points instead of walking back after the detour')
w=world();s=Hunt.session();p=profile();p.attackRange=6
p.route={{x=100,y=100,z=7},{x=102,y=100,z=7,transition={key='F2',toZ=6}},{x=106,y=100,z=6}}
w.creatures={{id=17,name='Dragon',kind='monster',healthPercent=100,x=101,y=103,z=7,removed=false}};w.targetId=17
Hunt.next(p,s,w,0);w.player.x=102;Hunt.next(p,s,w,100)
check(s.lootRoutePass.positions[1] and not s.lootRoutePass.positions[2],'passed-route memory never bypasses a stair or teleport action')
Hunt.resume(p,s,w,150)
check(s.lootRoutePass and s.lootRoutePass.positions[1],'pause/resume retains observed route progress as well as corpse completion')
w=world();s=Hunt.session();p=profile();p.attackRange=6
p.route={{x=94,y=100,z=7},{x=100,y=100,z=7},{x=106,y=100,z=7}}
w.creatures={{id=17,name='Dragon',kind='monster',healthPercent=100,x=101,y=103,z=7,removed=false}};w.targetId=17
s.routeStartResolved=true -- this scenario tests an already-started route, not startup alignment
Hunt.next(p,s,w,0)
check(not s.lootRoutePass.positions[2],'nearby later waypoint cannot skip an unvisited predecessor')
