local function check(ok,message) assert(ok,message);bot.log('PASS: '..message) end
local p={targetMode='listed',targets={'Rat'},rounds=1,skin={enabled=false},attackSpells={},route={{x=100,y=100,z=7,transition={key='ROPE',itemId=777,toZ=6}},{x=100,y=100,z=6}}}
local w={player={x=100,y=100,z=7,health=100,maxHealth=100},targetId=0,creatures={},tiles={}}
for y=95,105 do for x=95,105 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,items={}} end end
Hunt.validate(p)
local s=Hunt.session()
local action=Hunt.next(p,s,w,0)
check(action.kind=='ropeUp' and action.itemId==777 and action.stairs,'planner selects the configured rope item instead of F2')
action=Hunt.next(p,s,w,100)
check(action.kind=='wait' and s.index==1,'rope waits for actual floor-change evidence without repeating clicks')
w.player.z=6
for _,tile in ipairs(w.tiles) do tile.z=6 end
action=Hunt.next(p,s,w,200)
check(not s.transition and s.index==2,'rope advances only after the destination floor is observed')
