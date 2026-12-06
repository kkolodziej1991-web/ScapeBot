-- DATEN only: stand beside a fresh corpse. Reads the nearby ground items; no inputs.
local w=World.state()
bot.log(w.player.name..' at '..w.player.x..','..w.player.y..','..w.player.z..' target='..w.targetId)
for _,c in ipairs(w.creatures) do
    bot.log(c.name..' '..c.kind..' hp='..c.healthPercent..' removed='..tostring(c.removed)..' at '..c.x..','..c.y..','..c.z)
end
for _,t in ipairs(w.tiles) do
    if math.abs(t.x-w.player.x)<=2 and math.abs(t.y-w.player.y)<=2 then
        for _,i in ipairs(t.items) do
            bot.log('Tile '..t.x..','..t.y..','..t.z..' item='..i.id..' instance='..i.instance..' corpse='..tostring(i.corpse)..' container='..tostring(i.container))
        end
    end
end
