-- No memory patching, packet construction, automatic retries, or mouse input.
-- Actions execute only from an explicit UI callback on the client's Lua thread.
NativeActionTests = {}

function NativeActionTests.create(api)
  local self = { pending = nil, owned = nil }
  local game, map = api.game, api.map
  local function need(ok, message) if not ok then error(message, 0) end end
  local function same(a,b) return a and b and a.x == b.x and a.y == b.y and a.z == b.z end
  local function count(c, id)
    local n = 0
    for _, item in ipairs(c:getItems()) do if item:getId() == id then n = n + math.max(1,item:getCount()) end end
    return n
  end
  local function live(c)
    need(c and game.getContainer(c:getId()) == c and not c:isClosed(), 'Container changed or closed. Refresh selections.')
    need(not c:hasPages() and c:getFirstIndex() == 0, 'Paged containers are excluded from these first tests.')
    return c
  end
  local function itemAt(c, slot, item)
    live(c)
    need(item and c:getItem(slot) == item, 'Selected item changed slots. Refresh selections.')
    return item
  end
  local function lease()
    local token, character = api.lease()
    need(token and token ~= '', 'Enable Client-Tests in the companion for this character; its permission expired or is missing.')
    local p = game.getLocalPlayer()
    need(game.isOnline() and p and p:getName() == character, 'Wrong character or not logged in.')
    need(not p:isDead(), 'Player is dead.')
    return token, p
  end
  local function ready(name)
    need(not self.pending, 'A test is already awaiting confirmation.')
    need(type(game[name]) == 'function', 'Client API unavailable: g_game.' .. name)
    return lease()
  end
  local function begin(token, player, label, check, send, walking)
    -- Install the observation before sending; an exception may follow a sent action.
    self.pending = {token=token, player=player, label=label, check=check, started=api.now(), walking=walking}
    local ok, err = pcall(send)
    if not ok then self:stop(); error('Client rejected ' .. label .. ': ' .. tostring(err), 0) end
    api.log(label .. ': sent; awaiting client confirmation (not yet success).')
  end
  function self:stop()
    local p = self.pending
    self.pending = nil
    if p and p.walking and game.getLocalPlayer() == p.player then
      local ok, err=pcall(game.stop)
      if not ok then api.log('Client rejected walking stop: '..tostring(err)) end
    end
  end
  function self:reset()
    self:stop()
    self.owned = nil
  end
  function self:refreshOwnership()
    if self.owned and (self.owned.player ~= game.getLocalPlayer() or game.getContainer(self.owned.container:getId()) ~= self.owned.container) then
      self.owned = nil
      api.log('Previous test window changed or closed; ownership released. It will not be closed by the test.')
    end
  end
  function self:poll()
    local p = self.pending
    if not p then return false end
    local ok, result = pcall(function()
      local token, player = lease()
      need(token == p.token and player == p.player, 'Test mode or character changed; test cancelled.')
      return p.check()
    end)
    if not ok then self:stop(); api.log('UNVERIFIED: ' .. tostring(result)); return false end
    if result then self.pending = nil; api.log('VERIFIED: ' .. p.label .. ' - ' .. result); return false end
    if api.now() - p.started >= 3000 then
      self:stop(); api.log('UNVERIFIED: ' .. p.label .. ' timed out. Inspect client message; no automatic retry.')
      return false
    end
    return true
  end
  function self:move(source, slot, item, destination)
    local token, player = ready('move')
    itemAt(source,slot,item); live(destination)
    need(source ~= destination, 'Source and destination must differ.')
    need(destination:getItemsCount() < destination:getCapacity(), 'Destination is full; choose a backpack with an empty slot.')
    local target = destination:getSlotPosition(destination:getItemsCount())
    need(target and target.x == 65535 and target.y == 64 + destination:getId(), 'Destination is not a container position; transfer blocked.')
    local id = item:getId()
    local beforeSource, beforeDestination = count(source,id), count(destination,id)
    begin(token,player,'56: transfer ONE item',function()
      live(source); live(destination)
      if count(source,id) == beforeSource - 1 and count(destination,id) == beforeDestination + 1 then
        return 'source decreased and destination increased by one'
      end
    end,function() game.move(item,target,1) end)
  end
  function self:attack(creature)
    local token, player = ready('attack')
    need(creature and creature:isMonster() and not creature:isRemoved() and creature:getHealthPercent() > 0, 'Refresh and select a living monster.')
    local pos, origin = creature:getPosition(), player:getPosition()
    need(pos.z == origin.z and math.abs(pos.x-origin.x) <= 8 and math.abs(pos.y-origin.y) <= 6, 'Target is outside the visible test area.')
    need(map.getCreatureById(creature:getId()) == creature, 'Target identity changed.')
    -- OTClient attack(sameCreature) can toggle attack OFF.
    if game.getAttackingCreature() == creature then api.log('57: already attacking this exact target; no action sent.'); return end
    begin(token,player,'57: select ' .. creature:getName(),function()
      if game.getAttackingCreature() == creature then return 'exact target selected; damage/range not proven' end
    end,function() game.attack(creature) end)
  end
  function self:heal(source,slot,item,confirmed)
    local token, player = ready('useWith')
    need(confirmed == true, 'Confirm that the selected source item is your healing rune.')
    itemAt(source,slot,item)
    need(not item:isContainer(), 'A container is not a healing rune.')
    local hp, before = player:getHealth(), count(source,item:getId())
    need(hp < player:getMaxHealth(), 'Already at full health; test healing only when needed.')
    begin(token,player,'58: selected rune on SELF',function()
      live(source)
      if count(source,item:getId()) < before and player:getHealth() > hp then
        return 'rune count decreased and HP increased (observational evidence)'
      end
    end,function() game.useWith(item,player) end)
  end
  function self:walk(direction, steps)
    local token, player = ready('autoWalk')
    need(type(game.stop) == 'function', 'Client API unavailable: g_game.stop')
    need(not player:isWalking(), 'Wait until the character stands still.')
    need(steps == math.floor(steps) and steps >= 1 and steps <= 3, 'Only 1 to 3 steps are allowed.')
    local deltas = {[0]={0,-1},[1]={1,0},[2]={0,1},[3]={-1,0}}
    local d = deltas[direction]; need(d, 'Choose a cardinal direction.')
    local current = player:getPosition()
    local origin = {x=current.x,y=current.y,z=current.z}
    local finish = {x=origin.x,y=origin.y,z=origin.z}
    local dirs = {}
    for i=1,steps do
      finish = {x=finish.x+d[1],y=finish.y+d[2],z=finish.z}
      local tile = map.getTile(finish)
      need(tile and tile:isWalkable() and tile:isPathable(), 'Path contains an unknown, occupied, or blocked tile.')
      for _, item in ipairs(tile:getItems()) do
        need(type(item.isGround) == 'function' and type(item.isGroundBorder) == 'function', 'Terrain inspection API unavailable.')
        -- These tests deliberately use plain floor: no fields, stairs, corpses or objects.
        need(item:isGround() or item:isGroundBorder(), 'Use plain, empty floor for the walking test.')
      end
      dirs[i] = direction
    end
    begin(token,player,'59: walk ' .. steps .. ' tile(s)',function()
      if same(player:getPosition(),finish) and not player:isWalking() then return 'destination reached and movement settled' end
      need(player:getPosition().z == origin.z, 'Unexpected floor change; walking stop requested.')
    end,function() game.autoWalk(dirs,origin) end,true)
  end
  function self:openGround(item, position)
    local token, player = ready('open')
    need(not self.owned, 'Close the test-owned container first.')
    local p = player:getPosition()
    need(position and p.z == position.z and math.max(math.abs(p.x-position.x),math.abs(p.y-position.y)) <= 1, 'Ground container must be adjacent.')
    local tile = map.getTile(position)
    need(tile and tile:getTopUseThing() == item and item:isContainer(), 'Selected ground container is no longer the top usable item.')
    local previous = {}; for id,c in pairs(game.getContainers()) do previous[id] = c end
    local openedId
    begin(token,player,'60: open ground container',function()
      need(type(openedId) == 'number' and openedId >= 0, 'Client did not return a container ID.')
      local c = game.getContainer(openedId)
      if c and c ~= previous[openedId] then
        need(c:getContainerItem():getId() == item:getId(), 'Opened a different container type.')
        self.owned = {container=c, parents={}, player=player}
        return c:getName() .. ' in window ' .. openedId
      end
    end,function() openedId = game.open(item) end)
  end
  function self:openChild(source,slot,item)
    local token, player = ready('open')
    need(self.owned and self.owned.player == player and self.owned.container == source, 'Only open children of a container opened by this test.')
    itemAt(source,slot,item); need(item:isContainer(), 'Select a bag inside the test container.')
    need(#self.owned.parents < 4, 'Maximum test nesting depth reached.')
    local id, root = source:getId(), source:getContainerItem()
    begin(token,player,'60: open inner bag',function()
      local c = game.getContainer(id)
      if c and c ~= source then
        need(c:getContainerItem():getId() == item:getId(), 'Unexpected inner container.')
        table.insert(self.owned.parents,root:getId()); self.owned.container=c
        return c:getName()
      end
    end,function() game.open(item,source) end)
  end
  function self:parent()
    local token, player = ready('openParent')
    need(self.owned and self.owned.player == player and #self.owned.parents > 0, 'No test-owned parent to return to.')
    local c = live(self.owned.container)
    need(c:hasParent(), 'Client reports no parent container.')
    local expected = self.owned.parents[#self.owned.parents]
    begin(token,player,'60: return to parent',function()
      local current = game.getContainer(c:getId())
      if current and current ~= c then
        need(current:getContainerItem():getId() == expected, 'Unexpected parent type.')
        table.remove(self.owned.parents); self.owned.container=current
        return current:getName()
      end
    end,function() game.openParent(c) end)
  end
  function self:close()
    local token, player = ready('close')
    need(self.owned and self.owned.player == player, 'No container owned by this test.')
    local c = live(self.owned.container)
    begin(token,player,'60: close test container',function()
      local current = game.getContainer(c:getId())
      if not current then self.owned=nil; return 'test window closed' end
      need(current == c, 'Window was replaced; replacement will not be closed.')
    end,function() game.close(c) end)
  end
  return self
end
