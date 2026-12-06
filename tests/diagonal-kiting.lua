local count=0
local function check(ok,name) assert(ok,name); count=count+1; bot.log('PASS: '..name) end
local p={targetMode='listed',targets={'Minotaur'},route={{x=103,y=100,z=7}},rounds=1,skin={enabled=false}}
local function world()
    local w={player={x=100,y=100,z=7,health=245,maxHealth=245},targetId=0,creatures={},tiles={}}
    for y=98,102 do for x=98,104 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,items={}} end end
    return w
end
local function monster(id,hp) return {id=id,name='Minotaur',kind='monster',healthPercent=hp or 100,x=101,y=100,z=7,removed=false} end
local function tile(w,x,y) for _,t in ipairs(w.tiles) do if t.x==x and t.y==y then return t end end end
do
    local diagonalProfile={experimentalKiting=true,diagonalKiting=true,attackRange=6,kiteDistance=3,route=p.route,skin={enabled=false}}
    local dw=world(); local dragon=monster(17); dragon.x=103; dragon.name='Dragon'; dw.creatures={dragon}; dw.targetId=17
    local a=Hunt.kite(diagonalProfile,Hunt.session(),dw,0,dragon)
    check(a and (a.key=='UP' or a.key=='DOWN'),'diagonal preference sidesteps at an already sufficient gap')
    check(Hunt.kite({experimentalKiting=true,attackRange=6,kiteDistance=3},Hunt.session(),dw,0,dragon)==nil,'disabled diagonal preference preserves standing at the requested gap')
    check(Hunt.kite({diagonalKiting=true,attackRange=6},Hunt.session(),dw,0,dragon)==nil,'diagonal kiting requires experimental kiting')
    check(Hunt.kite({experimentalKiting=true,diagonalWalking=true,attackRange=6,kiteDistance=3},Hunt.session(),dw,0,dragon)==nil,'diagonal walking never enables combat sidesteps')
    dw.player.y=97
    check(Hunt.kite(diagonalProfile,Hunt.session(),dw,0,dragon)==nil,'already diagonal position stays stationary')
    dw.player.y=100; dw.player.walking=true
    check(Hunt.kite(diagonalProfile,Hunt.session(),dw,0,dragon).kind=='wait','diagonal repositioning respects an unfinished step')
    dw.player.walking=false
    local north=monster(18); north.x=100; north.y=98; dw.creatures[2]=north
    check(Hunt.kite(diagonalProfile,Hunt.session(),dw,0,dragon).key=='DOWN','diagonal preference retreats away from the closer second monster')
    dw.creatures[2]=nil
    for _,t in ipairs(dw.tiles) do if t.y~=100 then t.walkable=false end end
    local ds=Hunt.session()
    check(Hunt.kite(diagonalProfile,ds,dw,0,dragon)==nil and not ds.kiting.pressured,'blocked side paths leave attack active without declaring distance pressure')
    dragon.x=107
    check(Hunt.kite(diagonalProfile,Hunt.session(),dw,0,dragon)==nil,'diagonal positioning does not chase an out-of-range target')
    dragon.x=103; tile(dw,101,100).blocksSight=true
    check(Hunt.kite(diagonalProfile,Hunt.session(),dw,0,dragon)==nil,'diagonal positioning yields to ordinary wall handling')
    local configured={}; Hunt.configure(configured,{diagonalWalking=false,diagonalKiting=true})
    check(not configured.diagonalWalking and configured.diagonalKiting,'both diagonal options reach the running profile independently')
end

do
    local dp={experimentalKiting=true,diagonalKiting=true,attackRange=6,kiteDistance=3,loot={enabled=true},skin={enabled=false},lootDistance=6,route={{x=98,y=100,z=7}}}
    local dw=world(); dw.tiles={}
    for y=94,106 do for x=94,106 do dw.tiles[#dw.tiles+1]={x=x,y=y,z=7,walkable=true,items={}} end end
    local dragon=monster(17); dragon.x=103; dragon.y=103; dw.creatures={dragon}; dw.targetId=17
    local corpse={x=98,y=100,z=7,id=18190,instance='diagonal-loot',expires=10000,targetName='Pirate Buccaneer'}
    tile(dw,98,100).items={{id=corpse.id,instance=corpse.instance,container=true,dragTop=true}}
    local ds=Hunt.session(); ds.queue={corpse}
    check(Hunt.lootStep(dp,ds,dw,0,dp.route[1],dragon)==nil and #ds.queue==1,'combat loot detour cannot pull the character back off a diagonal; corpse stays queued')
    check(Hunt.lootStep(dp,ds,dw,0,dp.route[1],nil).kind=='step','queued loot can be approached after combat')
    corpse.x=99; tile(dw,98,100).items={}; tile(dw,99,100).items={{id=corpse.id,instance=corpse.instance,container=true,dragTop=true}}
    check(Hunt.next(dp,ds,dw,0).kind=='loot','already adjacent loot remains available from a diagonal firing position')
    -- Follow the returned steps rather than only checking a single decision.
    dw=world(); dw.tiles={}; dragon.x=103; dragon.y=100; dw.creatures={dragon}; dw.targetId=17
    for y=94,106 do for x=94,106 do dw.tiles[#dw.tiles+1]={x=x,y=y,z=7,walkable=true,items={}} end end
    ds=Hunt.session(); local steps=0
    for n=1,8 do
        local a=Hunt.kite(dp,ds,dw,n*200,dragon)
        if not a then break end
        check(a.kind=='step' and (a.key=='UP' or a.key=='DOWN'),'diagonal approach keeps the requested gap and selected target')
        dw.player.y=dw.player.y+(a.key=='UP' and -1 or 1); steps=steps+1
    end
    check(steps==3 and math.abs(dw.player.y-dragon.y)==3,'diagonal approach settles after three side steps without oscillation')
end

do
    local kw=world();local threat=monster(17);threat.x=101;threat.y=101;kw.creatures={threat};kw.targetId=17
    local base={experimentalKiting=true,attackRange=6,kiteDistance=3,route={{x=97,y=100,z=7}},skin={enabled=false}}
    local ordinary=Hunt.session();ordinary.checkpoint={x=97,y=100,z=7}
    check(Hunt.kite(base,ordinary,kw,0,threat).key=='UP','ordinary kiting keeps its native equally safe direction')
    base.kiteTowardLastWaypoint=true
    local guided=Hunt.session();guided.checkpoint={x=97,y=100,z=7}
    check(Hunt.kite(base,guided,kw,0,threat).key=='LEFT','route-directed kiting prefers the last reached waypoint among equally safe retreats')
    local blocker=monster(18);blocker.x=99;blocker.y=100;kw.creatures[2]=blocker
    guided=Hunt.session();guided.checkpoint={x=97,y=100,z=7}
    check(Hunt.kite(base,guided,kw,0,threat).key=='UP','route preference never enters an occupied or more dangerous retreat')
    kw.creatures[2]=nil;guided=Hunt.session();guided.checkpoint={x=97,y=100,z=6}
    check(Hunt.kite(base,guided,kw,0,threat).key=='UP','checkpoint on another floor cannot influence kiting')
    local configured={};Hunt.configure(configured,{kiteTowardLastWaypoint=true})
    check(configured.kiteTowardLastWaypoint==true,'route-directed kiting reaches the running profile')
end

bot.log(tostring(count)..' diagonal kiting tests passed')
