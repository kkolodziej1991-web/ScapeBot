-- UI/event doubles verify that loading/refreshing does not execute actions.
PanelFixture={widgets={},events={},calls=0,contents='',logs={},milliseconds=0}
local f=PanelFixture
os={time=function()return 1700000000 end}
AnchorLeft=1;AnchorTop=2;rootWidget={}
g_resources={readFileContents=function()return f.contents end}
g_clock={millis=function()return f.milliseconds end}
g_ui={createWidget=function(style,parent)
  local w={style=style,parent=parent,options={}}
  function w:setText(t)self.text=t end
  function w:setPosition(p)self.pos=p end
  function w:setSize(s)self.size=s end
  function w:addAnchor()end
  function w:setMarginLeft(x)self.left=x end
  function w:setMarginTop(y)self.top=y end
  function w:setTextWrap()end
  function w:setChecked(b)self.checked=b end
  function w:isChecked()return self.checked end
  function w:show()self.visible=true end
  function w:hide()self.visible=false end
  function w:raise()end
  function w:focus()end
  function w:destroy()self.destroyed=true end
  function w:clearOptions()self.options={};self.option=nil end
  function w:addOption(text)table.insert(self.options,{text=text});if not self.option then self.option=self.options[1];if self.onOptionChange then self:onOptionChange(text)end end end
  function w:getCurrentOption()return self.option end
  table.insert(f.widgets,w);return w
end}
function connect()end
function disconnect()end
function scheduleEvent(fn,delay)local e={fn=fn,delay=delay};table.insert(f.events,e);return e end
function removeEvent(e)e.removed=true end
print=function(s)table.insert(f.logs,s)end
f.player={getName=function()return 'Fixture'end,isDead=function()return false end,
  getPosition=function()return{x=100,y=100,z=7}end,isWalking=function()return false end}
local floor={isGround=function()return true end,isGroundBorder=function()return false end}
local tile={getTopUseThing=function()return nil end,getItems=function()return{floor}end,
  isWalkable=function()return true end,isPathable=function()return true end}
g_map={getTile=function()return tile end,getSpectators=function()return{}end}
g_game={getContainers=function()return{}end,getLocalPlayer=function()return f.player end,isOnline=function()return true end,
  getContainer=function()return nil end,autoWalk=function()f.calls=f.calls+1 end,stop=function()f.stops=(f.stops or 0)+1 end}
function f.button(text)for _,w in ipairs(f.widgets)do if w.text==text then return w end end;error('missing button '..text)end
function f.assert(ok,message)assert(ok,message);f.checks=(f.checks or 0)+1 end
function f.verify()
  init()
  f.assert(f.calls==0 and #f.events==0,'addon load is idle with no polling or game inputs')
  show()
  f.assert(f.calls==0 and #f.events==0,'opening and refreshing only reads')
  local walk=f.button('59: walk on plain floor')
  walk.onClick()
  f.assert(f.calls==0,'missing permission blocks client button')
  f.contents='native-test-v1\n'..string.rep('a',32)..'\nFixture\n'..(os.time()-1)..'\n'
  walk.onClick();f.assert(f.calls==0,'expired permission blocks client button')
  f.contents='native-test-v1\n'..string.rep('a',32)..'\nOther\n'..(os.time()+4)..'\n'
  walk.onClick();f.assert(f.calls==0,'another character is not authorized')
  f.contents='native-test-v1\n'..string.rep('a',32)..'\nFixture\n'..(os.time()+3600)..'\n'
  walk.onClick();f.assert(f.calls==0,'unbounded permission expiry rejected')
  f.contents='native-test-v1\n'..string.rep('a',32)..'\nFixture\n'..(os.time()+4)..'\n'
  walk.onClick();f.assert(f.calls==1 and #f.events==1,'one explicit button submits one action and schedules observation: '..table.concat(f.logs,'; '))
  walk.onClick();f.assert(f.calls==1,'second button during pending action does not send another')
  f.contents='';f.events[1].fn()
  f.assert(f.calls==1 and f.stops==1,'companion STOP expires permission and stops owned walking')
  f.assert(f.logs[#f.logs]:find('UNVERIFIED',1,true)~=nil,'cancelled action is not reported as success')
  terminate()
  f.assert(f.calls==1,'unload sends no new test action')
  for _,w in ipairs(f.widgets)do if w.style=='MainWindow'then f.assert(w.destroyed,'test window removed on unload')end end
  return f.checks
end
