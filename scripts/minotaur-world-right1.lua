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
        {x=63305, y=32284, z=5, transition={key="RIGHT", toZ=6, timeoutMs=3000}},
        {x=63308, y=32284, z=6, transition={key="RIGHT", toZ=7, timeoutMs=3000}},
        {x=63301, y=32288, z=7},
        {x=63311, y=32281, z=7, transition={key="RIGHT", toZ=8, timeoutMs=3000}},
        {x=63301, y=32290, z=8, transition={key="LEFT", toZ=9, timeoutMs=3000}},
        {x=63314, y=32283, z=9, transition={key="RIGHT", toZ=10, timeoutMs=3000}},
        {x=63314, y=32291, z=10, transition={key="RIGHT", toZ=11, timeoutMs=3000}},
        {x=63313, y=32287, z=11, transition={key="RIGHT", toZ=12, timeoutMs=3000}},
        {x=63316, y=32246, z=12, transition={key="UP", toZ=11, timeoutMs=3000}},
        {x=63315, y=32245, z=11, transition={key="RIGHT", toZ=12, timeoutMs=3000}},
        {x=63332, y=32266, z=12, transition={key="DOWN", toZ=11, timeoutMs=3000}},
        {x=63317, y=32256, z=11, transition={key="UP", toZ=10, timeoutMs=3000}},
        {x=63304, y=32254, z=10, transition={key="UP", toZ=9, timeoutMs=3000}},
        {x=63303, y=32253, z=9, transition={key="RIGHT", toZ=10, timeoutMs=3000}},
        {x=63299, y=32280, z=10, transition={key="UP", toZ=9, timeoutMs=3000}},
        {x=63301, y=32290, z=9, transition={key="LEFT", toZ=8, timeoutMs=3000}},
        {x=63312, y=32282, z=8, transition={key="UP", toZ=7, timeoutMs=3000}},
        {x=63310, y=32284, z=7, transition={key="LEFT", toZ=6, timeoutMs=3000}},
        {x=63307, y=32284, z=6, transition={key="LEFT", toZ=5, timeoutMs=3000}},
        -- ROUTE END
    }
}
-- HUNT OPTIONS BEGIN
Hunt.configure(profile, {
    experimentalKiting = false,
    preferDiagonal = false,
    focusTarget = true,
    experimentalAdaptive = false,
    skinEnabled = true,
    skinTargets = {'Minotaur', 'Minotaur Mage', 'Minotaur Guard', 'Minotaur Archer', 'Dragon'},
    kiteDistance = 2,
    lootDistance = 7,
    lootBeforeRoute = true,
    attackRange = 6,
    rounds = 50, roundDelayMs = 30000, returnToStart = true,
    attackSpells = {
        {enabled=true, key='F', mana=700, cooldownMs=1000, range=1},
    },
    lightSpell = {enabled=true, key='^', mana=10, intervalMs=60000},
    healing = {enabled=true, mode='hybrid', key='2', belowPercent=60, cooldownMs=1250, manaAbove=200, rune={runeX=1609, runeY=548, selfX=948, selfY=424, width=1920, height=1009}}
})
-- HUNT OPTIONS END
Hunt.run(profile)
