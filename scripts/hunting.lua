-- Cavebot / Route: Minimap, Spieler-Kreuz, leere Battleliste und Wegpunkte aufnehmen.
-- Im Spiel: Chat zu, Battleliste nur Monster, Follow aus / Standkampf.
-- Gleiche Etage, gleicher Minimap-Zoom. F8 stoppt.

local rounds = 3
local waypoints = bot.routeSize()

if waypoints == 0 then
    bot.log("Bitte zuerst unter Cavebot / Route Wegpunkte aufnehmen.")
    bot.stop()
end

for round = 1, rounds do
    bot.log("Hunting-Runde " .. round .. " / " .. rounds)
    for waypoint = 1, waypoints do
        -- Wiedererkennen, hinlaufen, bei Gegnern anhalten und kaempfen.
        -- Kehrt erst nach optisch bestaetigter Ankunft und freier Battleliste zurueck.
        bot.walkTo(waypoint)
        bot.wait(150)
    end
end

bot.log("Route abgeschlossen")
