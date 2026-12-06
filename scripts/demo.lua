-- Testlauf: keine Spieleingaben. LIVE: Chat vorher schliessen.
-- SPACE muss im Client der gewuenschten Aktion zugewiesen sein.
bot.log("Lua-Prototyp gestartet")

for i = 1, 5 do
    bot.key("SPACE")
    bot.log("Durchlauf " .. i .. " / 5")
    bot.wait(800)
end

bot.log("Fertig")
