local count=0
local function check(ok,message) assert(ok,message);count=count+1;bot.log('PASS: lava '..message) end
local function fixture()
    local w={player={x=100,y=100,z=7,health=245,maxHealth=245,mana=200},targetId=0,creatures={},tiles={}}
    for y=98,102 do for x=98,104 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,stepable=true,items={}} end end
    local function tile(x,y) for _,t in ipairs(w.tiles) do if t.x==x and t.y==y then return t end end end
    tile(99,100).items={{id=22675}}
    return w,tile
end
local w,tile=fixture();TerrainSafety.prepare(w)
check(not tile(99,100).walkable and not tile(99,100).stepable and tile(99,100).emergencyStepable,'walkable lava gets an independent emergency-only classification')
check(Hunt.path(w,{x=98,y=100,z=7},0)~='LEFT','ordinary route takes a clean detour')
check(Hunt.path(w,{x=98,y=100,z=7},0,nil,false,true)~='LEFT','ordinary field permission does not permit lava')
check(TerrainSafety.guard(w,{kind='step',key='LEFT',stairs=true}).kind=='wait','recorded stair or forced step cannot override lava policy')
check(TerrainSafety.guard(w,{kind='step',key='LEFT',emergencyLava=true}).kind=='step','explicit emergency escape can pass the final guard')
for id in pairs(TerrainSafety.lavaIds) do
    local edge={player=w.player,tiles={{x=101,y=100,z=7,walkable=true,stepable=true,items={{id=9855},{id=id}}}}}
    TerrainSafety.prepare(edge);check(edge.tiles[1].emergencyOnly,'observed core/edge ID '..id..' is protected')
end
local normal={tiles={{walkable=true,stepable=true,items={{id=9855}}},{walkable=false,stepable=true,items={{id=2123}}}}}
TerrainSafety.prepare(normal)
check(normal.tiles[1].walkable and normal.tiles[2].stepable and not normal.tiles[2].emergencyOnly,'ordinary stone and fire retain their previous policy')
local p={route={{x=98,y=100,z=7},{x=104,y=100,z=7}},escapePortalMonsters=true,attackRange=3}
local function portal(world) world.creatures={{id=51,name='Nightmare Portal',kind='monster',healthPercent=100,x=103,y=100,z=7}} end
w,tile=fixture();portal(w)
local a=Hunt.next(p,Hunt.session(),w,0)
check(a.kind=='step' and a.key~='LEFT' and not a.emergencyLava,'even portal escape uses a longer clean route first')
w,tile=fixture();portal(w)
for _,t in ipairs(w.tiles) do if t.y~=100 then t.walkable=false;t.stepable=false end end
local s=Hunt.session();a=Hunt.next(p,s,w,0)
check(a.kind=='step' and a.key=='LEFT' and a.emergencyLava,'portal escape permits lava when the safe corridor is blocked')
check(s.terrain['99:100:7'].emergencyStepable and not s.terrain['99:100:7'].stepable,'remembered terrain preserves the emergency-only distinction')
w,tile=fixture();portal(w)
for _,t in ipairs(w.tiles) do if t.y~=100 then t.walkable=false;t.stepable=false end end
tile(99,100).walkable=false;tile(99,100).stepable=false
a=Hunt.next(p,Hunt.session(),w,0)
check(not a.emergencyLava,'emergency mode cannot make physically blocked lava walkable')
bot.log(count..' lava safety tests passed')
