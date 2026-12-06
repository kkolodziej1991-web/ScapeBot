local window, launcher, engine, event
local sources, destinations, sourceItems, targets, grounds = {},{},{},{},{}
local sourceBox, destinationBox, itemBox, targetBox, groundBox, runeCheck, directionBox, stepsBox, status
local history = {}

local function log(message)
  local text = '[LuaActionsNativeTest] ' .. message
  print(text)
  table.insert(history,message)
  while #history > 8 do table.remove(history,1) end
  if status then status:setText(table.concat(history,'\n')) end
end
local function permission()
  local ok, contents = pcall(g_resources.readFileContents,'/lua-action-prototype/native-test-gate.txt')
  if not ok or type(contents) ~= 'string' or #contents > 512 then return end
  local version,token,character,expiry = contents:match('^([^\n]+)\n([^\n]+)\n([^\n]+)\n(%d+)\n$')
  local now = os.time()
  if version ~= 'native-test-v1' or not token:match('^%x+$') or #token ~= 32 or not tonumber(expiry) then return end
  if tonumber(expiry) < now or tonumber(expiry) > now+6 then return end
  return token,character
end
local function watch()
  event=nil
  if engine and engine:poll() then event=scheduleEvent(watch,100) end
end
local function act(fn)
  local ok,err=pcall(fn)
  if not ok then log('BLOCKED: ' .. tostring(err)) end
  if engine and engine.pending and not event then event=scheduleEvent(watch,100) end
end
local function selected(box,records)
  local option=box:getCurrentOption()
  return option and records[option.text]
end
local function fill(box,records,entries)
  box:clearOptions()
  for _,entry in ipairs(entries) do records[entry.label]=entry.value;box:addOption(entry.label) end
end
local function itemName(item)
  local ok,name=pcall(function() return item:getName() end)
  return (ok and type(name)=='string' and name~='' and name or ('item ' .. item:getId())) .. ' x' .. math.max(1,item:getCount())
end
local function updateItems()
  sourceItems={};itemBox:clearOptions();runeCheck:setChecked(false)
  local c=selected(sourceBox,sources)
  if not c then return end
  local entries={}
  for index,item in ipairs(c:getItems()) do
    table.insert(entries,{label=(index .. ': ' .. itemName(item)),value={container=c,slot=index-1,item=item}})
  end
  fill(itemBox,sourceItems,entries)
end
function refresh()
  if engine.pending then log('Wait for the active test or press STOP.');return end
  act(function()
    engine:refreshOwnership()
    sources={};destinations={};targets={};grounds={}
    local containers={}
    for _,c in pairs(g_game.getContainers()) do table.insert(containers,c) end
    table.sort(containers,function(a,b) return a:getId()<b:getId() end)
    local entries={}
    for _,c in ipairs(containers) do table.insert(entries,{label=c:getId() .. ': ' .. c:getName() .. ' (' .. c:getItemsCount() .. '/' .. c:getCapacity() .. ')',value=c}) end
    fill(sourceBox,sources,entries);fill(destinationBox,destinations,entries);updateItems()
    local player=g_game.getLocalPlayer()
    if not player then log('Not logged in.');return end
    local pos=player:getPosition()
    entries={}
    for _,c in pairs(g_map.getSpectators(pos,false)) do
      if c:isMonster() and not c:isRemoved() and c:getHealthPercent()>0 then
        table.insert(entries,{label=c:getName() .. ' #' .. c:getId(),value=c})
      end
    end
    fill(targetBox,targets,entries)
    entries={}
    for y=-1,1 do for x=-1,1 do
      local p={x=pos.x+x,y=pos.y+y,z=pos.z}
      local tile=g_map.getTile(p)
      local item=tile and tile:getTopUseThing()
      if item and item:isItem() and item:isContainer() then
        table.insert(entries,{label=p.x .. ',' .. p.y .. ',' .. p.z .. ': ' .. itemName(item),value={item=item,position=p}})
      end
    end end
    fill(groundBox,grounds,entries)
    log('Read ' .. #containers .. ' open containers for ' .. player:getName() .. '. Select exact source, item and destination.')
  end)
end
local function chosenItem()
  local choice=selected(itemBox,sourceItems)
  if not choice then error('Refresh and select a source item.',0) end
  return choice.container,choice.slot,choice.item
end
local function widget(style,x,y,w,h,text)
  local c=g_ui.createWidget(style,window)
  c:addAnchor(AnchorLeft,'parent',AnchorLeft);c:addAnchor(AnchorTop,'parent',AnchorTop)
  c:setMarginLeft(x);c:setMarginTop(y);c:setSize({width=w,height=h})
  if text then c:setText(text) end
  return c
end
local function button(x,y,w,text,fn)
  local b=widget('Button',x,y,w,26,text)
  b.onClick=function() act(fn) end
  return b
end
function stop()
  if event then removeEvent(event);event=nil end
  if engine then engine:stop() end
  log('STOP: no further test actions. An already sent action cannot be undone.')
end
local function logout()
  if event then removeEvent(event);event=nil end
  if engine then engine:reset() end
  if window then window:hide() end
end
function show()
  if not window then return end
  window:show();window:raise();window:focus()
  refresh()
end
function init()
  engine=NativeActionTests.create({game=g_game,map=g_map,lease=permission,now=function()return g_clock.millis()end,log=log})
  window=g_ui.createWidget('MainWindow',rootWidget)
  window:setText('Native actions - OPTIONAL TESTS 56-60')
  window:setSize({width=650,height=620});window:setPosition({x=100,y=60})
  window.onEscape=function() stop();window:hide() end
  window.onClose=function() stop();window:hide() end
  widget('Label',12,12,610,35,'Enable Client-Tests in Lua Actions first. Hunting must stay stopped.\nEach button sends ONE real test action; there are no automatic retries.')
  button(12,52,200,'Refresh (read only)',refresh)
  button(222,52,190,'STOP current test',stop)
  button(422,52,190,'Hide / stop tests',function()stop();window:hide()end)
  widget('Label',12,86,290,20,'Source container')
  widget('Label',322,86,290,20,'Destination backpack (56)')
  sourceBox=widget('ComboBox',12,108,290,24)
  destinationBox=widget('ComboBox',322,108,290,24)
  widget('Label',12,140,600,20,'Source item (56 transfer / 58 rune / 60 inner bag)')
  itemBox=widget('ComboBox',12,162,600,24)
  sourceBox.onOptionChange=function()act(updateItems)end
  itemBox.onOptionChange=function()runeCheck:setChecked(false)end
  button(12,196,290,'56: transfer ONE to destination',function()local c,s,i=chosenItem();engine:move(c,s,i,selected(destinationBox,destinations))end)
  runeCheck=widget('CheckBox',322,196,290,24,'Selected item is my healing rune')
  button(322,228,290,'58: use selected rune on SELF',function()local c,s,i=chosenItem();engine:heal(c,s,i,runeCheck:isChecked())end)
  widget('Label',12,266,600,20,'Living monster (57) - selecting does not guarantee a hit')
  targetBox=widget('ComboBox',12,288,390,24)
  button(412,288,200,'57: attack exact target',function()engine:attack(selected(targetBox,targets))end)
  directionBox=widget('ComboBox',12,326,140,24)
  for _,name in ipairs({'North','East','South','West'})do directionBox:addOption(name)end
  stepsBox=widget('ComboBox',162,326,110,24)
  for _,n in ipairs({'1','2','3'})do stepsBox:addOption(n)end
  button(282,326,330,'59: walk on plain floor',function()
    local dirs={North=0,East=1,South=2,West=3}
    engine:walk(dirs[directionBox:getCurrentOption().text],tonumber(stepsBox:getCurrentOption().text))
  end)
  widget('Label',12,362,600,20,'Adjacent top container / corpse (60)')
  groundBox=widget('ComboBox',12,384,390,24)
  button(412,384,200,'60: open selected',function()local g=selected(groundBox,grounds);if not g then error('Select an adjacent container.',0)end;engine:openGround(g.item,g.position)end)
  button(12,420,200,'60: open selected inner bag',function()local c,s,i=chosenItem();engine:openChild(c,s,i)end)
  button(222,420,190,'60: return to parent',function()engine:parent()end)
  button(422,420,190,'60: close test container',function()engine:close()end)
  status=widget('Label',12,458,600,124,'No actions sent.')
  status:setTextWrap(true)
  launcher=g_ui.createWidget('Button',rootWidget)
  launcher:setText('Native tests');launcher:setSize({width=110,height=24});launcher:setPosition({x=12,y=42})
  launcher.onClick=show
  connect(g_game,{onGameEnd=logout})
  window:hide()
  local present={}
  for _,name in ipairs({'move','attack','useWith','autoWalk','open','openParent','close'})do
    table.insert(present,name .. '=' .. type(g_game[name]))
  end
  log('LOADED; idle. API names only (not action validation): ' .. table.concat(present,', '))
end
function terminate()
  if event then removeEvent(event);event=nil end
  if engine then engine:reset() end
  disconnect(g_game,{onGameEnd=logout})
  if window then window:destroy();window=nil end
  if launcher then launcher:destroy();launcher=nil end
  engine=nil;status=nil
end
