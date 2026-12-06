local function check(ok,message) assert(ok,message); bot.log('PASS: '..message) end
local function tile(w,x,y) for _,t in ipairs(w.tiles) do if t.x==x and t.y==y then return t end end end
local p={lootBeforeRoute=true,lootDistance=6,loot={enabled=true,mode='rightClick'},skin={enabled=false},route={{x=104,y=100,z=7}}}
local function fixture(bag)
 local w={player={x=100,y=100,z=7,health=245,maxHealth=245,mana=0,walking=false},targetId=0,creatures={},tiles={}}
 for y=98,102 do for x=98,104 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,blocksSight=false,items={}} end end
 local s=Hunt.session()
 local upper={x=101,y=100,z=7,id=123,instance='upper',targetName='Pirate Marauder',expires=600000}
 local lower={x=101,y=100,z=7,id=124,instance='lower',targetName='Pirate Skeleton',expires=600000}
 s.queue=bag and {upper} or {lower,upper}
 tile(w,101,100).items={{id=123,instance='upper',container=true,dragTop=true},bag and {id=1987,instance='bag',container=true} or {id=124,instance='lower',container=true}}
 return w,s,upper,lower
end
local function processed()
 local w,s,upper,lower=fixture()
 local a=Hunt.next(p,s,w,0)
 check(a.kind=='loot' and a.corpse==upper,'upper corpse opens first even when lower task was queued first')
 Hunt.result(p,s,a,true,0)
 return w,s,upper,lower
end
local w,s,upper,lower=fixture(true)
local a=Hunt.next(p,s,w,0)
check(a.kind=='loot' and a.corpse==upper,'corpse over a bag opens directly without dragging')
Hunt.result(p,s,a,true,0)
check(#s.queue==0 and Hunt.next(p,s,w,100).kind=='step','bag underneath creates no extra corpse work')

w,s,upper,lower=processed()
a=Hunt.next(p,s,w,1100)
check(a.kind=='moveCorpse' and a.corpse==upper and a.driver==lower,'only processed upper corpse covering unfinished lower corpse is moved')
Hunt.result(p,s,a,true,1100)
check(Hunt.next(p,s,w,1200).kind=='wait' and upper.x==101,'drag waits for actual map confirmation')
tile(w,101,100).items={{id=124,instance='lower',container=true,dragTop=true}}
tile(w,100,100).items={{id=123,instance='new-pointer',container=true,dragTop=true}}
a=Hunt.next(p,s,w,1300)
check(upper.x==100 and upper.instance=='new-pointer' and upper.looted and #s.queue==1,'confirmed separation preserves completed status even with recreated pointer')
check(a.kind=='loot' and a.corpse==lower,'lower corpse opens immediately without stepping away to reloot the upper corpse')
Hunt.result(p,s,a,true,1300)
check(#s.queue==0 and Hunt.next(p,s,w,1400).kind=='step','both stacked corpses finish and route continues')

w,s,upper,lower=processed();a=Hunt.next(p,s,w,1100);Hunt.result(p,s,a,true,1100)
tile(w,100,100).items={{id=123,instance='unrelated',container=true}}
Hunt.next(p,s,w,1200)
check(upper.x==101 and s.stackMove~=nil,'matching destination without source loss cannot confirm separation')

w,s,upper,lower=processed();a=Hunt.next(p,s,w,1100);Hunt.result(p,s,a,true,1100)
Hunt.next(p,s,w,2700);a=Hunt.next(p,s,w,3000)
check(a.kind=='moveCorpse','unconfirmed separation gets one bounded retry')
Hunt.result(p,s,a,true,3000);a=Hunt.next(p,s,w,4600)
check(a.kind=='step' and lower.routeDeferUntil>4600 and #s.queue==1 and not lower.looted,'failed separation retains lower task and releases route')

w,s,upper,lower=fixture(true)
tile(w,101,100).items[1].dragTop=false;tile(w,101,100).items[2].dragTop=true
a=Hunt.next(p,s,w,0)
check(a.kind~='loot' and a.kind~='lootStack' and a.kind~='moveCorpse' and upper.routeDeferUntil>0,'unknown bag on top receives neither blind loot nor drag')

w,s,upper,lower=processed();tile(w,100,100).items={{id=1987,instance='under-player',container=true}}
a=Hunt.next(p,s,w,1100)
check(a.kind=='step' and a.lootDetour and not lower.looted,'occupied destination uses one safe adjacent standing tile instead of creating another stack')
for _,t in ipairs(w.tiles) do if t.x~=100 or t.y~=100 then t.walkable=false end end
a=Hunt.next(p,s,w,1400)
check(a.kind~='moveCorpse' and lower.routeDeferUntil>1400,'no safe empty standing tile defers separation without dropping onto another container')

w,s,upper,lower=processed()
local bottom={x=101,y=100,z=7,id=125,instance='bottom',targetName='Pirate',expires=600000}
s.queue[#s.queue+1]=bottom;tile(w,101,100).items[3]={id=125,instance='bottom',container=true}
a=Hunt.next(p,s,w,1100);Hunt.result(p,s,a,true,1100)
tile(w,100,100).items={{id=123,instance='upper',container=true,dragTop=true}}
tile(w,101,100).items={{id=124,instance='lower',container=true,dragTop=true},{id=125,instance='bottom',container=true}}
a=Hunt.next(p,s,w,1200);check(a.kind=='loot' and a.corpse==lower,'three-layer stack exposes and opens its middle corpse after the first confirmed move')
Hunt.result(p,s,a,'complete',1200)
a=Hunt.next(p,s,w,1500);check(a.kind=='step' and a.lootDetour,'three-layer stack makes one safe step when its first moved corpse occupies the drop tile')
if a.key=='UP' then w.player.y=w.player.y-1 elseif a.key=='DOWN' then w.player.y=w.player.y+1 elseif a.key=='RIGHT' then w.player.x=w.player.x+1 else w.player.x=w.player.x-1 end
a=Hunt.next(p,s,w,1800);check(a.kind=='moveCorpse' and a.corpse==lower,'middle corpse moves only after it was looted and the new drop tile is free')
Hunt.result(p,s,a,true,1800)
tile(w,w.player.x,w.player.y).items={{id=124,instance='lower',container=true,dragTop=true}}
tile(w,101,100).items={{id=125,instance='bottom',container=true,dragTop=true}}
a=Hunt.next(p,s,w,1900);check(a.kind=='loot' and a.corpse==bottom,'original source tile is clicked again for the exposed bottom corpse')
Hunt.result(p,s,a,'complete',1900)
check(#s.queue==0 and upper.looted and lower.looted and bottom.looted,'three-layer stack completes without re-opening its processed corpses')

w,s,upper,lower=processed();a=Hunt.next(p,s,w,1100);Hunt.result(p,s,a,true,1100)
Hunt.resume(p,s,w,1200)
check(s.stackMove~=nil and upper.looted and Hunt.next(p,s,w,1300).kind=='wait','pause/resume preserves completed upper corpse and pending separation')

w,s,upper,lower=fixture()
a=Hunt.next(p,s,w,0);Hunt.result(p,s,a,'pending',0)
a=Hunt.next(p,s,w,150)
check(a.kind=='loot' and a.corpse==upper and not s.stackMove,'open-container transaction finishes before any stack separation')
Hunt.result(p,s,a,'complete',150)
a=Hunt.next(p,s,w,1100)
check(a.kind=='moveCorpse' and upper.lootVerified,'verified selective loot also precedes separation')

w,s,upper,lower=fixture();p.skin={enabled=true,key='1'}
a=Hunt.next(p,s,w,0);Hunt.result(p,s,a,true,0)
a=Hunt.next(p,s,w,1400)
check(a.kind=='skin' and a.corpse==upper,'skin eligible upper corpse before moving it')
Hunt.result(p,s,a,true,1400)
a=Hunt.next(p,s,w,2000)
check(a.kind~='moveCorpse' and upper.lifecycle.skin=='awaiting','upper is not moved before skin observation settles')
tile(w,101,100).items[1]={id=125,instance='changed-upper',container=true,dragTop=true}
a=Hunt.next(p,s,w,2100)
check(a.kind=='moveCorpse' and upper.lifecycle.skin=='unverified','unique changed upper can be separated without claiming skin success')
p.skin.enabled=false

w,s,upper,lower=fixture()
a=Hunt.next(p,s,w,0);Hunt.result(p,s,a,'deferred',0)
a=Hunt.next(p,s,w,100)
if a.kind=='log' then a=Hunt.next(p,s,w,150) end
check(a.kind=='step' and lower.routeDeferUntil==upper.routeDeferUntil and not lower.looted,'deferred upper transaction also releases route waiting on its buried lower task')
