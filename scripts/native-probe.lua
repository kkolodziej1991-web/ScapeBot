-- Endlicher Funktionstest mit echten Client-Daten, ohne Spieleingaben.
local client = Rifbot.getClientInfo()
bot.log("Client PID: " .. client.pid)
bot.log("Gelesener Prozess-Header: " .. Rifbot.MemoryRead(client.base, "char[2]"))
for i = 1, 3 do
    local s = Self.State()
    bot.log(string.format("%s | HP %.0f/%.0f | Mana %.0f/%.0f | Pos %d,%d,%d",
        s.name, s.health, s.maxHealth, s.mana, s.maxMana,
        s.position.x, s.position.y, s.position.z))
    bot.wait(500)
end
