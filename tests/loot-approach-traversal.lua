-- A small deterministic walking/server model compares route policy only.
-- Walking snapshots acknowledge an existing step without executing another
-- requested key. Successful interaction observations remove that corpse.
local directions={UP={0,-1},RIGHT={1,0},DOWN={0,1},LEFT={-1,0}}
local function tile(w,x,y)
    for _,t in ipairs(w.tiles) do if t.x==x and t.y==y then return t end end
end
local p={targetMode='listed',targets={'Troll'},attackRange=3,experimentalKiting=true,kiteDistance=3,
    diagonalWalking=false,lootBeforeRoute=true,lootDistance=8,loot={enabled=true,mode='rightClick'},
    skin={enabled=true,key='1',corpseIds={123}},route={{x=110,y=90,z=7}}}
local w={player={x=100,y=100,z=7,health=100,maxHealth=100,mana=0,walking=false},targetId=0,creatures={},tiles={}}
for y=89,106 do for x=98,112 do
    w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,stepable=true,blocksSight=false,items={}}
end end
local s=Hunt.session();s.routeStartResolved=true
for index,point in ipairs({{100,104},{101,104},{104,104}}) do
    local c={x=point[1],y=point[2],z=7,id=123,instance='batch-'..index,targetName='Troll',looted=true,expires=600000}
    s.queue[#s.queue+1]=c;tile(w,c.x,c.y).items={{id=c.id,instance=c.instance,corpse=true,container=true}}
end
local delayed={};local steps,interactions,reversals=0,0,0;local lastKey=false;local completed=false
for tick=0,300 do
    w.creatures={}
    if not w.player.walking then for _,c in ipairs(s.queue) do
        if not delayed[c] and math.max(math.abs(c.x-w.player.x),math.abs(c.y-w.player.y))==1 then
            delayed[c]=true
            w.creatures={{id=900,name='Bat',kind='monster',healthPercent=100,x=w.player.x+1,y=w.player.y-1,z=7}}
            break
        end
    end end
    local a=Hunt.next(p,s,w,tick*100)
    if w.player.walking then
        assert(a.kind~='skin','the model never applies a skin gesture during walking')
        w.player.walking=false
    elseif a.kind=='step' then
        local delta=directions[a.key];assert(delta,'the fixture uses cardinal walking')
        if lastKey then local previous=directions[lastKey];if delta[1]==-previous[1] and delta[2]==-previous[2] then reversals=reversals+1 end end
        lastKey=a.key;w.player.x=w.player.x+delta[1];w.player.y=w.player.y+delta[2];w.player.walking=true;steps=steps+1
    elseif a.kind=='skin' then
        interactions=interactions+1;a.corpse.skinned=true;tile(w,a.corpse.x,a.corpse.y).items={}
        for index,c in ipairs(s.queue) do if c==a.corpse then table.remove(s.queue,index);break end end
    elseif a.kind=='done' then completed=true;break end
end
if not APPROACH_COMPARISON_ONLY then
    assert(completed and interactions==3,'all three corpse interactions complete before the actual route endpoint')
    assert(steps==26,'the stable batch approach reaches the endpoint in 26 actual walking steps without repeated corpse detours')
end
bot.log('Approach traversal: steps='..steps..'; direction reversals='..reversals..'; interactions='..interactions..'; completed='..tostring(completed))
