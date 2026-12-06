local function check(ok,message) assert(ok,message);bot.log('PASS: damage field approach '..message) end
local function makeWorld(withCleanDetour)
    local w={player={x=100,y=100,z=7,health=100,maxHealth=100,mana=100},targetId=7,creatures={},tiles={}}
    for x=99,105 do for y=98,102 do
        local walkable=true
        if not withCleanDetour and y~=100 then walkable=false end
        w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=walkable,stepable=walkable,blocksSight=false,items={}}
    end end
    local field
    for _,t in ipairs(w.tiles) do if t.x==101 and t.y==100 then t.walkable=false;t.stepable=true;field=t end end
    w.creatures[1]={id=7,name='Minotaur Mage',kind='monster',healthPercent=70,removed=false,x=104,y=100,z=7}
    return w,field,w.creatures[1]
end
local p={attackRange=1,route={{x=105,y=100,z=7}},loot={enabled=false},skin={enabled=false}}
local w,field,target=makeWorld(false)
check(not Hunt.reachableTarget(p,w,target,false),'ordinary firing graph rejects a damage-field-only approach')
check(Hunt.reachableTarget(p,w,target,true),'field-enabled combat graph reaches a ranged target through the field')
local action=Hunt.next(p,Hunt.session(),w,0)
check(action.kind=='step' and action.key=='RIGHT' and action.reason=='crossing damage field to reach target','combat steps over the field when it is the only firing route')

w,field,target=makeWorld(true);w.targetId=0;w.creatures={}
check(Hunt.path(w,{x=105,y=100,z=7},0)=='UP','ordinary route movement still prefers the clean detour over a damage field')

w,field,target=makeWorld(false);w.tiles[1].walkable=false
for _,t in ipairs(w.tiles) do if t.x==101 and t.y==100 then t.stepable=false end end
check(not Hunt.combatReachable(p,w,target),'non-stepable unknown terrain remains a hard barrier even in field mode')
