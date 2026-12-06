-- Compare the same combat workload at the old and corrected snapshot sizes.
local all=World.state()
for _,t in ipairs(all.tiles) do t.walkable=true;t.blocksSight=false;t.items={} end
for _,expanded in ipairs({false,true}) do
    local w={player=all.player,targetId=71,tiles={},creatures={}}
    w.player.mana=1000
    for _,t in ipairs(all.tiles) do
        if expanded or math.abs(t.x-w.player.x)<=7 and math.abs(t.y-w.player.y)<=5 then w.tiles[#w.tiles+1]=t end
    end
    for i=1,12 do w.creatures[i]={id=70+i,name='Minotaur',kind='monster',healthPercent=80,removed=false,
        x=w.player.x+3+(i-1)%3,y=w.player.y-2+math.floor((i-1)/3),z=w.player.z} end
    local p={route={{x=w.player.x+6,y=w.player.y+4,z=w.player.z}},attackRange=6,
        experimentalKiting=true,kiteDistance=3,focusTarget=true,loot={enabled=false},skin={enabled=false}}
    local samples={}
    for n=1,40 do
        local start=World.now();local a=Hunt.next(p,Hunt.session(),w,start);samples[n]=World.now()-start
        assert(a.kind=='step' or a.kind=='wait')
    end
    table.sort(samples)
    bot.log('12-monster combat / '..#w.tiles..' tiles: median='..samples[20]..' ms; p95='..samples[38]..' ms; max='..samples[40]..' ms')
end
