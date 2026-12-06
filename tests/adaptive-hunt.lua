local function check(v,message) assert(v,message);bot.log('PASS: adaptive '..message) end
local function fixture()
 local p={experimentalAdaptive=true,experimentalKiting=true,kiteDistance=3,attackRange=6,route={{x=100,y=100,z=7},{x=102,y=100,z=7},{x=104,y=100,z=7},{x=106,y=100,z=7}}}
 local s=Hunt.session()
 local w={player={x=100,y=100,z=7,health=100,maxHealth=100,mana=0},targetId=1,creatures={{id=1,name='Test',kind='monster',healthPercent=100,x=102,y=100,z=7}},tiles={},_tileLookup={}}
 for y=95,105 do for x=93,107 do local t={x=x,y=y,z=7,walkable=true,blocksSight=false,items={}};w.tiles[#w.tiles+1]=t;w._tileLookup[x..':'..y..':7']=t end end
 return p,s,w
end
local p,s,w=fixture()
AdaptiveHunt.observeRoute(p,s,w);w.player.x=102;AdaptiveHunt.observeRoute(p,s,w);w.player.x=104;AdaptiveHunt.observeRoute(p,s,w)
check(s.visitedRoute.last==3,'remembers consecutive visited waypoints during combat')
for i=1,3 do s.index=i;check(AdaptiveHunt.passed(p,s)~=nil,'passed waypoint '..i..' remains consumable') end
s.index=1;w.targetId=0;w.creatures={}
s.routeStartResolved=true -- the route has already been observed; test adaptive progress only
for i=1,3 do local action=Hunt.next(p,s,w,10000+i);check(s.index==i+1 and action.kind=='log','planner consumes visited waypoint '..i..' without a return step') end
s.index=4;check(AdaptiveHunt.passed(p,s)==nil,'final waypoint requires normal arrival')
p,s,w=fixture();w.player.x=104;AdaptiveHunt.observeRoute(p,s,w)
check(s.visitedRoute.last==0,'does not jump over unvisited route segments')
w.player.x=100;AdaptiveHunt.observeRoute(p,s,w);p.route[2].transition={key='F2',toZ=6};w.player.x=102;AdaptiveHunt.observeRoute(p,s,w)
check(s.visitedRoute.last==1,'transition is an uncrossable look-ahead boundary')
p,s,w=fixture();w._tileLookup['100:100:7'].walkable=false;AdaptiveHunt.observeRoute(p,s,w)
check(s.visitedRoute.last==0,'blocked waypoint cannot be credited through a wall')
p,s,w=fixture();s.returning=true;AdaptiveHunt.observeRoute(p,s,w)
check(s.visitedRoute==nil,'return-to-start and lap delay use normal route logic')
s.returning=nil;AdaptiveHunt.observeRoute(p,s,w);s.learning={};local memory=s.learning;Hunt.resume(p,s,w,0)
check(s.learning==memory and not s.visitedRoute and not s.learnLast,'resume preserves learning but clears manual traversal and HP attribution')
p,s,w=fixture();p.experimentalAdaptive=false;AdaptiveHunt.observe(p,s,w,0);AdaptiveHunt.observeRoute(p,s,w)
check(not s.learning and not s.visitedRoute,'disabled option does not collect observations or route shortcuts')
p,s,w=fixture()
for visit=1,3 do
 w.player.x=100
 for sample=0,3 do AdaptiveHunt.observe(p,s,w,(visit-1)*3000+sample*500) end
 w.player.x=99;AdaptiveHunt.observe(p,s,w,(visit-1)*3000+2000)
end
local key='100:100:7|'..AdaptiveHunt.threatContext(p,w,w.creatures)
local r=s.learning[key]
check(r and r.n==9 and r.visits==3 and r.shots==1,'repeated stationary encounters accumulate distinct visits and firing opportunities')
local pref=AdaptiveHunt.preference(p,s,w,10000,w.creatures)
check(pref({x=100,y=100,z=7})>0,'sufficient observations affect equal-score preferences')
r.visits=2;check(pref({x=100,y=100,z=7})==0,'insufficient independent visits have no learned influence')
r.visits=3;r.loss=10;check(pref({x=100,y=100,z=7})<0,'observed HP drops lower preference')
p.kiteDistance=2;pref=AdaptiveHunt.preference(p,s,w,10000,w.creatures)
check(pref({x=100,y=100,z=7})==0,'changed distance does not reuse unlike combat observations')
local base=AdaptiveHunt.context(p,'One');check(base~=AdaptiveHunt.context(p,'Two'),'character scopes are independent')
p.route[2].x=103;check(base~=AdaptiveHunt.context(p,'One'),'route edits create a separate learning scope')
p,s,w=fixture();AdaptiveHunt.observe(p,s,w,0);w.player.x=99;w.player.health=80;AdaptiveHunt.observe(p,s,w,500)
check(next(s.learning)==nil,'movement interval damage is not falsely assigned to one tile')
w.player.health=70;AdaptiveHunt.observe(p,s,w,1000);r=s.learning['99:100:7|'..AdaptiveHunt.threatContext(p,w,w.creatures)]
check(r and r.loss==20,'stationary net HP drop is normalized per second')
w.player.health=10;AdaptiveHunt.observe(p,s,w,5000)
check(r.n==1,'long read gaps do not add damage samples')
p,s,w=fixture();s.learning={}
for i=1,512 do s.learning['old'..i]={x=i,y=99,z=7,n=i,visits=1,loss=0,shots=0,context='old'} end
AdaptiveHunt.observe(p,s,w,0);AdaptiveHunt.observe(p,s,w,500)
local count=0;for _ in pairs(s.learning) do count=count+1 end
check(count==512 and not s.learning.old1,'learning memory stays bounded and evicts the least-sampled entry')

-- The same-score hook must never choose a lower native score, even with extreme learning values.
p,s,w=fixture();local native=Hunt.kite(p,s,w,0,w.creatures[1]);local original=AdaptiveHunt.preference
AdaptiveHunt.preference=function() return function(pos) return pos.x*1000000 end end
local influenced=Hunt.kite(p,Hunt.session(),w,0,w.creatures[1]);AdaptiveHunt.preference=original
check(native and influenced and native.key==influenced.key and native.key=='LEFT','learning cannot pull retreat toward the attacking monster')

-- Symmetric retreat: a pending, visible corpse breaks the tie toward a pickup.
p,s,w=fixture();w.creatures[1].x=100;w.creatures[1].y=101
-- Block straight retreat so left/right remain symmetric safe choices.
w._tileLookup['100:99:7'].walkable=false
local plain=Hunt.kite(p,s,w,0,w.creatures[1]);check(plain~=nil,'symmetric retreat fixture has an escape')
local x=plain.key=='LEFT' and 103 or 97
local c={x=x,y=98,z=7,id=18190,instance='loot',expires=100000}
w._tileLookup[x..':98:7'].items={{id=18190,instance='loot',container=true}};s=Hunt.session();s.queue={c};p.loot={enabled=true};p.lootDistance=6
local chosen=Hunt.kite(p,s,w,0,w.creatures[1])
check(chosen and chosen.key~=plain.key,'visible pending loot selects the opposite equally scored retreat')
c.looted=true;s=Hunt.session();s.queue={c};chosen=Hunt.kite(p,s,w,0,w.creatures[1])
check(chosen.key==plain.key,'completed corpse does not attract kiting')
bot.log('Adaptive policy tests complete; no gameplay inputs')
