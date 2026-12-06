-- DATEN: actual client values; no key or mouse inputs.
local w=World.state()
bot.log(w.player.name..' at '..w.player.x..','..w.player.y..','..w.player.z..' target='..w.targetId)
bot.log('Walking: '..tostring(w.player.walking))
for _,c in ipairs(w.creatures) do
    bot.log(c.kind..' '..c.name..' id='..c.id..' hp='..c.healthPercent..' removed='..tostring(c.removed)..' at '..c.x..','..c.y..','..c.z)
end
local walkable,corpses=0,0
for _,t in ipairs(w.tiles) do
    if t.walkable then walkable=walkable+1 end
    for _,i in ipairs(t.items) do
        if i.corpse then corpses=corpses+1; bot.log('Corpse item '..i.id..' at '..t.x..','..t.y..','..t.z) end
    end
end
bot.log(#w.tiles..' tiles, '..walkable..' walkable, '..corpses..' corpse items')
