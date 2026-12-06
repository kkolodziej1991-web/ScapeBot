-- Choose the intended character, then record or add a route.
-- For map clicks: arm Calibrate view on Home, hover the centre of the tile
-- directly to the character's right and press this window's F6 shortcut.
local profile = {
    name = 'New route',
    targetMode = 'all',
    targets = {},
    attackKey = 'SPACE',
    attackRange = 1,
    minHealthPercent = 40,
    rounds = 1,
    loot = {enabled = false, mode = 'rightClick'},
    skin = {enabled = false, key = '1', targets = {}, corpseIds = {}},
    view = nil, -- VIEW
    route = {
        -- ROUTE END
    }
}
-- HUNT OPTIONS BEGIN
Hunt.configure(profile, {
    attackRange = 1, rounds = 1, returnToStart = false,
    skinEnabled = false,
    healing = {enabled=false, mode='key', key='2', belowPercent=70, cooldownMs=1250},
    lightSpell = {enabled=false, key='^', mana=10, intervalMs=60000},
    attackSpells = {}
})
-- HUNT OPTIONS END
Hunt.run(profile)
