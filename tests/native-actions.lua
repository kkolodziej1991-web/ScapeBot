-- Deterministic client doubles. No process access, networking, or game inputs.
local checks=0
local function check(ok,message) assert(ok,message);checks=checks+1 end
local function rejects(fn,fragment)
  local ok,err=pcall(fn)
  check(not ok and tostring(err):find(fragment,1,true),'Expected rejection '..fragment..'; got '..tostring(err))
end
local function item(id,n,container)
  return {id=id,n=n or 1,getId=function(s)return s.id end,getCount=function(s)return s.n end,
    isItem=function()return true end,isContainer=function()return container or false end,
    isGround=function()return false end,isGroundBorder=function()return false end}
end
local function bag(id,items)
  return {id=id,items=items or {},root=item(2854,1,true),capacity=20,
    getId=function(s)return s.id end,getItems=function(s)return s.items end,getItem=function(s,n)return s.items[n+1]end,
    getItemsCount=function(s)return #s.items end,getCapacity=function(s)return s.capacity end,
    getContainerItem=function(s)return s.root end,getName=function()return 'fixture bag'end,
    hasPages=function(s)return s.pages or false end,getFirstIndex=function(s)return s.first or 0 end,
    hasParent=function()return true end,isClosed=function(s)return s.closed or false end,
    getSlotPosition=function(s,n)return {x=65535,y=64+s.id,z=n}end}
end
local function world()
  local w={time=0,token='test-token',calls={},logs={},containers={},creatures={}}
  w.player={name='Fixture',hp=50,max=100,pos={x=100,y=100,z=7},walking=false,
    getName=function(s)return s.name end,isDead=function()return false end,
    getPosition=function(s)return s.pos end,isWalking=function(s)return s.walking end,
    getHealth=function(s)return s.hp end,getMaxHealth=function(s)return s.max end}
  local floor=item(100);floor.isGround=function()return true end
  w.tile={items={floor},walkable=true,pathable=true,
    isWalkable=function(s)return s.walkable end,isPathable=function(s)return s.pathable end,
    getItems=function(s)return s.items end,getTopUseThing=function(s)return s.top end}
  w.game={getLocalPlayer=function()return w.player end,isOnline=function()return true end,
    getContainer=function(id)return w.containers[id]end,getContainers=function()return w.containers end,
    getAttackingCreature=function()return w.target end}
  for _,action in ipairs({'move','attack','useWith','autoWalk','open','openParent','close','stop'})do
    local name=action
    w.game[name]=function(...)
      local args={...};table.insert(w.calls,{name=name,args=args})
      if w.throw then error('protected action')end
      if name=='open'then return 3 end
    end
  end
  w.map={getTile=function()return w.tile end,getCreatureById=function(id)return w.creatures[id]end}
  w.api={game=w.game,map=w.map,lease=function()return w.token,'Fixture'end,now=function()return w.time end,log=function(s)table.insert(w.logs,s)end}
  w.engine=NativeActionTests.create(w.api)
  w.source=bag(3,{item(3071,3)});w.dest=bag(5,{})
  w.containers[3]=w.source;w.containers[5]=w.dest
  return w
end
local w=world()
check(#w.calls==0 and not w.engine.pending,'factory stays idle')
w.engine:move(w.source,0,w.source.items[1],w.dest)
check(#w.calls==1 and w.calls[1].name=='move' and w.calls[1].args[3]==1,'one explicit transfer, one item')
check(w.calls[1].args[2].x==65535 and w.calls[1].args[2].y==69,'destination is a container, never world coordinates')
check(w.engine:poll(),'send alone is not success')
w.source.items[1].n=2
check(w.engine:poll(),'source loss alone is not success')
w.dest.items={item(3071)}
check(not w.engine:poll() and w.logs[#w.logs]:find('VERIFIED:',1,true)==1,'two-sided transfer confirmed')

w=world();local old=w.source.items[1];w.source.items[1]=item(3071,3)
rejects(function()w.engine:move(w.source,0,old,w.dest)end,'changed slots')
check(#w.calls==0,'same-ID replacement sends no action')
w=world();w.containers[5]=bag(5,{})
rejects(function()w.engine:move(w.source,0,w.source.items[1],w.dest)end,'changed or closed')
w=world();w.dest.capacity=0
rejects(function()w.engine:move(w.source,0,w.source.items[1],w.dest)end,'full')
w=world();w.dest.pages=true
rejects(function()w.engine:move(w.source,0,w.source.items[1],w.dest)end,'Paged')
w=world();w.dest.getSlotPosition=function()return{x=100,y=100,z=7}end
rejects(function()w.engine:move(w.source,0,w.source.items[1],w.dest)end,'not a container position')
check(#w.calls==0,'ground-drop destination blocked before send')
w=world()
rejects(function()w.engine:move(w.source,0,w.source.items[1],w.source)end,'must differ')
w.token=nil
rejects(function()w.engine:walk(0,1)end,'Enable Client-Tests')
check(#w.calls==0,'disabled mode cannot execute')
w.token='token';w.player.name='Another'
rejects(function()w.engine:walk(0,1)end,'Wrong character')
w=world();w.game.move=nil
rejects(function()w.engine:move(w.source,0,w.source.items[1],w.dest)end,'API unavailable')
w=world();w.throw=true
rejects(function()w.engine:move(w.source,0,w.source.items[1],w.dest)end,'Client rejected')
check(#w.calls==1 and not w.engine.pending,'client protection rejection is not bypassed or retried')

local function monster(w)
  local m={getId=function()return 42 end,getName=function()return 'Wyvern'end,
    isMonster=function()return true end,isRemoved=function()return false end,getHealthPercent=function()return 50 end,
    getPosition=function()return{x=102,y=100,z=7}end}
  w.creatures[42]=m;return m
end
w=world();local m=monster(w);w.target=m;w.engine:attack(m)
check(#w.calls==0 and not w.engine.pending,'same target does not toggle attack off')
w.target=nil;w.engine:attack(m)
check(w.calls[1].args[1]==m and w.engine:poll(),'exact target object sent; waits for selection')
w.target=m;check(not w.engine:poll(),'target selection acknowledged')
w=world();m=monster(w);m.isMonster=function()return false end
rejects(function()w.engine:attack(m)end,'living monster')
w=world();m=monster(w);w.creatures[42]={}
rejects(function()w.engine:attack(m)end,'identity changed')
w=world();m=monster(w);m.getPosition=function()return{x=120,y=100,z=7}end
rejects(function()w.engine:attack(m)end,'outside')

w=world()
rejects(function()w.engine:heal(w.source,0,w.source.items[1],false)end,'Confirm')
w.engine:heal(w.source,0,w.source.items[1],true)
check(w.calls[1].name=='useWith' and w.calls[1].args[2]==w.player,'healing uses selected item on SELF; no move API')
w.player.hp=80;check(w.engine:poll(),'HP regeneration alone does not verify rune use')
w.source.items[1].n=2;check(not w.engine:poll(),'HP gain plus supply decrease observed')
w=world();w.player.hp=100
rejects(function()w.engine:heal(w.source,0,w.source.items[1],true)end,'full health')

w=world();w.engine:walk(1,2)
check(#w.calls[1].args[1]==2 and w.calls[1].args[1][1]==1,'short native path sent once')
rejects(function()w.engine:walk(1,1)end,'already awaiting')
w.player.pos={x=102,y=100,z=7};w.player.walking=true
check(w.engine:poll(),'walking must settle at destination')
w.player.walking=false;check(not w.engine:poll(),'settled short path verified')
w=world();w.tile.walkable=false
rejects(function()w.engine:walk(1,1)end,'blocked tile')
w=world();w.map.getTile=function()return nil end
rejects(function()w.engine:walk(1,1)end,'blocked tile')
w=world();w.tile.items={item(4286,1,true)}
rejects(function()w.engine:walk(1,1)end,'plain, empty floor')
w=world();rejects(function()w.engine:walk(1,4)end,'1 to 3')
w.engine:walk(0,1);w.token=nil;check(not w.engine:poll() and w.calls[#w.calls].name=='stop','expired permission stops test-owned walking')
w=world();w.engine:walk(0,1);w.time=3000
check(not w.engine:poll() and w.calls[#w.calls].name=='stop','walking timeout stops without retry')
w=world();w.engine:walk(0,1);w.player.pos.z=6
check(not w.engine:poll() and w.calls[#w.calls].name=='stop','unexpected floor change stops')
w=world();w.engine:move(w.source,0,w.source.items[1],w.dest);w.token='new-session'
check(not w.engine:poll() and #w.calls==1,'rearming cancels old test without extra input')

w=world();local corpse=item(4286,1,true);w.tile.top=corpse
w.engine:openGround(corpse,{x=101,y=100,z=7})
check(w.engine:poll(),'preexisting container not accepted as newly opened')
local opened=bag(3,{item(2853,1,true)});opened.root=corpse;w.containers[3]=opened
check(not w.engine:poll() and w.engine.owned.container==opened,'new expected corpse container owned')
local child=opened.items[1];w.engine:openChild(opened,0,child)
local inner=bag(3,{});inner.root=child;w.containers[3]=inner
check(not w.engine:poll() and #w.engine.owned.parents==1,'inner bag replaces only owned window')
w.engine:parent();w.containers[3]=opened
check(not w.engine:poll() and #w.engine.owned.parents==0,'parent type verified')
w.engine:close();w.containers[3]=nil
check(not w.engine:poll() and not w.engine.owned,'only owned container close verified')
w=world();rejects(function()w.engine:close()end,'No container owned')
rejects(function()w.engine:openChild(w.source,0,w.source.items[1])end,'Only open children')
w.tile.top=corpse
rejects(function()w.engine:openGround(corpse,{x=102,y=100,z=7})end,'adjacent')
w.tile.top=item(2853,1,true)
rejects(function()w.engine:openGround(corpse,{x=101,y=100,z=7})end,'top usable')
w=world();w.engine.owned={container=w.source,parents={},player=w.player};w.containers[3]=bag(3,{})
rejects(function()w.engine:close()end,'changed or closed')
check(#w.calls==0,'reused window ID never closes a replacement')

return checks
