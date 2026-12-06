local count=0
local function check(ok,message) assert(ok,message);count=count+1;bot.log('PASS: nearest waypoint '..message) end
local p={route={{x=100,y=100,z=7},{x=104,y=100,z=7},{x=108,y=100,z=7}},rounds=1}
local w={player={x=107,y=100,z=7,health=245,maxHealth=245},targetId=0,creatures={},tiles={}}
for y=98,102 do for x=98,110 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,items={}} end end
Hunt.validate(p)
local s=Hunt.session();local a=Hunt.next(p,s,w,0)
check(s.index==3 and a.kind=='step' and a.key=='RIGHT','fresh hunt starts at the nearest waypoint on the current floor')
check(s.routeStartResolved and s.checkpoint.x==107,'initial waypoint resolution is one-time and records the current checkpoint')
local previous=s.index
w.player.x=106
Hunt.next(p,s,w,100)
check(s.index==previous,'a later snapshot does not reselect the nearest waypoint')
bot.log(count..' nearest waypoint tests passed')
