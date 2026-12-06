-- DATEN only. Measures read/planner latency without sending input.
local samples={}
local minWalkable,maxCreatures,walking=math.huge,0,0
for n=1,20 do
    local before=World.now()
    local w=World.state()
    samples[#samples+1]=World.now()-before
    local walkable=0
    for _,tile in ipairs(w.tiles) do if tile.walkable then walkable=walkable+1 end end
    minWalkable=math.min(minWalkable,walkable)
    maxCreatures=math.max(maxCreatures,#w.creatures)
    if w.player.walking then walking=walking+1 end
end
table.sort(samples)
bot.log('World reads: median='..samples[10]..' ms; p95='..samples[19]..' ms; max='..samples[20]..' ms')
bot.log('Read sample context: 20 snapshots; minimum walkable tiles='..minWalkable..'; maximum visible creatures='..maxCreatures..'; walking snapshots='..walking..'; no game input sent')
