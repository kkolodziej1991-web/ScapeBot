-- F7 in the selected game: add the current world position to this route.
-- Record points within 7 tiles horizontally / 5 vertically; closer at corners.
-- F6 on player tile center, then F6 on the tile center immediately to its right:
-- calibrate skin clicks without screenshots. Stay still between both points.
local profile = {
    name = 'Minotaur',
    targetMode = 'all', -- Attack every live monster in the hunt; players and NPCs are excluded.
    targets = {'Minotaur', 'Wasp'}, -- Used only when targetMode = 'listed'.
    attackKey = 'SPACE',
    attackRange = 6, -- Weapon range; stay in stand mode in the client.
    minHealthPercent = 40,
    rounds = 1,
    loot = {enabled = true, mode = 'rightClick'}, -- Uses the client's corpse right-click action; no item dragging.
    skin = {enabled = true, key = '1', targets = {'Minotaur', 'Minotaur Mage', 'Minotaur Guard', 'Minotaur Archer'}, corpseIds = {}},
    view = {cx=947, cy=423, step=73, width=1920, height=1009}, -- VIEW
    route = {
        {x=63217, y=32270, z=5, transition={key="RIGHT", toZ=6, timeoutMs=3000}},
        {x=63220, y=32270, z=6, transition={key="RIGHT", toZ=7, timeoutMs=3000}},
        {x=63223, y=32267, z=7, transition={key="RIGHT", toZ=8, timeoutMs=3000}},
        {x=63220, y=32266, z=8, transition={key="UP", toZ=9, timeoutMs=3000}},
        {x=63218, y=32243, z=9},
        {x=63221, y=32265, z=9, transition={key="LEFT", toZ=8, timeoutMs=3000}},
        {x=63221, y=32270, z=8},
        {x=63224, y=32268, z=8, transition={key="UP", toZ=7, timeoutMs=3000}},
        {x=63222, y=32280, z=7, transition={key="LEFT", toZ=6, timeoutMs=3000}},
        {x=63218, y=32271, z=6, transition={key="UP", toZ=5, timeoutMs=3000}},
        -- ROUTE END
    }
}
-- HUNT OPTIONS BEGIN
Hunt.configure(profile, {
    attackRange = 6,
    rounds = 5, roundDelayMs = 70000, returnToStart = true,
    attackSpells = {
        {enabled=true, key='F', mana=600, cooldownMs=1000, range=1},
    },
    lightSpell = {enabled=true, key='^', mana=10, intervalMs=60000},
    healing = {enabled=true, mode='hybrid', key='2', belowPercent=65, cooldownMs=1250, manaAbove=200, rune={runeX=1609, runeY=548, selfX=948, selfY=424, width=1920, height=1009}}
})
-- HUNT OPTIONS END
Hunt.run(profile)
