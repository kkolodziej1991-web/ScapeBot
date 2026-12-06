-- Classification also runs on old report snapshots, which contain item IDs.
function TerrainSafety.prepare(w)
    for _,tile in ipairs(w.tiles) do
        local lava=tile.emergencyOnly
        if lava==nil then for _,item in ipairs(tile.items or {}) do
            if TerrainSafety.lavaIds[item.id] then lava=true;break end
        end end
        if lava then
            if tile.emergencyStepable==nil then tile.emergencyStepable=tile.stepable==true end
            tile.emergencyOnly=true;tile.walkable=false;tile.stepable=false
        end
    end
end
local offsets={UP={0,-1},RIGHT={1,0},DOWN={0,1},LEFT={-1,0},UP_LEFT={-1,-1},UP_RIGHT={1,-1},DOWN_LEFT={-1,1},DOWN_RIGHT={1,1}}
function TerrainSafety.guard(w,action)
    if action.kind~='step' or action.emergencyLava or action.key=='F2' then return action end
    local d=offsets[action.key];if not d then return action end
    local x,y,z=w.player.x+d[1],w.player.y+d[2],w.player.z
    if w._tileLookup then
        local t=w._tileLookup[x..':'..y..':'..z]
        if not t or not t.emergencyOnly then return action end
        return {kind='wait',ms=200,reason='lava avoided: emergency escape only',spell=action.spell}
    end
    for _,t in ipairs(w.tiles) do
        if t.z==w.player.z and t.x==w.player.x+d[1] and t.y==w.player.y+d[2] and t.emergencyOnly then
            return {kind='wait',ms=200,reason='lava avoided: emergency escape only',spell=action.spell}
        end
    end
    return action
end
