local count=0
local function check(ok,name) assert(ok,name);count=count+1;bot.log('PASS: '..name) end
local function tile(w,x,y)
    for _,t in ipairs(w.tiles) do if t.x==x and t.y==y then return t end end
end
local function world()
    local w={player={x=100,y=100,z=7,health=245,maxHealth=245,mana=800},targetId=0,creatures={},tiles={}}
    for y=97,103 do for x=97,103 do
        w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,blocksSight=false,items={}}
    end end
    return w
end

local w=world()
local p={targetMode='listed',targets={'Minotaur'},diagonalWalking=true,route={{x=102,y=102,z=7}},skin={enabled=false},loot={enabled=false}}
check(Hunt.path(w,p.route[1],0,nil,false,nil,true)=='DOWN_RIGHT','open route uses one diagonal step')
local a=Hunt.next(p,Hunt.session(),w,0)
check(a.kind=='step' and a.key=='DOWN_RIGHT','world hunt emits a diagonal movement action')

w=world()
check(Hunt.path(w,{x=102,y=100,z=7},0,nil,false,nil,true)=='RIGHT','straight route does not invent a pointless diagonal')
check(Hunt.path(w,{x=102,y=101,z=7},0,nil,false,nil,true)=='DOWN_RIGHT','diagonal step is used when it reduces the complete path from three to two steps')
p.diagonalWalking=false;p.route={{x=102,y=102,z=7}}
local cardinal=Hunt.next(p,Hunt.session(),w,0).key
check(cardinal=='RIGHT' or cardinal=='DOWN','walking diagonal can be disabled without changing combat kiting')
p.diagonalWalking=true

w=world();tile(w,101,100).walkable=false
check(Hunt.path(w,p.route[1],0,nil,false,nil,true)=='DOWN','blocked corner falls back to a safe cardinal route')

w=world();w.creatures={{id=5,name='Minotaur',kind='monster',healthPercent=100,removed=false,x=101,y=100,z=7}}
check(Hunt.path(w,p.route[1],0,nil,false,nil,true)=='DOWN','occupied corner is never cut by a diagonal')

w=world();tile(w,101,100).walkable=false;tile(w,100,101).walkable=false
local fallback=Hunt.path(w,p.route[1],0,nil,false,nil,true)
check(fallback=='UP' or fallback=='LEFT','diagonal movement does not cross two blocked corners')

local expected={UP_LEFT={99,99},UP_RIGHT={101,99},DOWN_LEFT={99,101},DOWN_RIGHT={101,101}}
for key,to in pairs(expected) do
    w=world();p={targetMode='all',route={{x=100,y=100,z=7,step=key},{x=103,y=103,z=7}},skin={enabled=false},loot={enabled=false}}
    Hunt.validate(p);local s=Hunt.session();local a=Hunt.next(p,s,w,0)
    check(a.kind=='step' and a.key==key and a.explicitRouteDiagonal==true and s.forcedStep~=nil,'recorded '..key..' emits its exact opt-in diagonal chord')
    w.player.x=to[1];w.player.y=to[2]
    a=Hunt.next(p,s,w,100)
    check(a.kind=='log' and s.index==2 and s.forcedStep==nil,'recorded '..key..' advances only after coordinate confirmation')
end

w=world();p={targetMode='all',route={{x=100,y=100,z=7,step='UP_LEFT'},{x=103,y=103,z=7}},skin={enabled=false},loot={enabled=false}}
local s=Hunt.session();local a=Hunt.next(p,s,w,0)
a=Hunt.next(p,s,w,100)
check(a.kind=='wait' and s.index==1,'unconfirmed recorded diagonal does not advance the route')
a=Hunt.next(p,s,w,800)
check(a.kind=='step' and a.key=='UP_LEFT' and a.explicitRouteDiagonal==true and s.index==1,'blocked recorded diagonal retries the same direction')

bot.log(tostring(count)..' diagonal route tests passed')
