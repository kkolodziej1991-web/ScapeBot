-- Client-Daten-Skript laden, gewuenschten Client waehlen, DATEN druecken.
-- Echte Werte aus dem Client-Speicher; kein Spiel-Fokus erforderlich.
-- STOPP / F8 beendet die Abfrage.

local client = Rifbot.getClientInfo()
bot.log("Verbunden mit PID " .. client.pid)

while true do
    local me = Self.State()
    local p = me.position
    bot.log(string.format(
        "%s | HP %.0f/%.0f | Mana %.0f/%.0f | Pos %d, %d, %d",
        me.name, me.health, me.maxHealth, me.mana, me.maxMana,
        p.x, p.y, p.z))
    bot.wait(1000)
end
