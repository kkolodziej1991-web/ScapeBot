for _,pendingCount in ipairs({0,32,128}) do
 local w={player={x=100,y=100,z=7,health=245,maxHealth=245,mana=0},targetId=0,tiles={},creatures={}}
 for y=95,105 do for x=93,107 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,blocksSight=false,items={{id=231,instance=x..':'..y}}} end end
 local p={loot={enabled=true},route={{x=107,y=105,z=7}}};local samples={}
 for sample=1,40 do
  local s=Hunt.session()
  for i=1,pendingCount do local t=w.tiles[i];s.pending[i]={target={id=500+i,name='Old target',x=t.x,y=t.y,z=t.z},baseline={},waitUntil=0,untilTime=120000,reported=true} end
  local started=World.now();local a=Hunt.next(p,s,w,1000);samples[sample]=World.now()-started;assert(a.kind=='step')
 end
 table.sort(samples);bot.log('Pending corpse checks '..pendingCount..': median='..samples[20]..' ms; p95='..samples[38]..' ms')
end
do
 local w={player={x=100,y=100,z=7,health=245,maxHealth=245,mana=0},targetId=17,tiles={},creatures={}}
 for y=95,105 do for x=93,107 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,blocksSight=false,items={}} end end
 w.creatures={{id=17,name='Dragon',kind='monster',healthPercent=10,x=105,y=100,z=7}}
 local p={focusTarget=true,experimentalKiting=true,diagonalWalking=true,diagonalKiting=true,kiteDistance=3,attackRange=6,
  route={{x=107,y=105,z=7}},loot={enabled=false},skin={enabled=false}}
 local s=Hunt.session();local samples={}
 for sample=1,40 do
  local started=World.now();local a=Hunt.next(p,s,w,sample*100);samples[sample]=World.now()-started
  assert(a.kind=='step' and a.key=='RIGHT')
 end
 table.sort(samples);bot.log('Focused fleeing target / 165 tiles: median='..samples[20]..' ms; p95='..samples[38]..' ms')
end
do
 local w={player={x=100,y=100,z=7,health=245,maxHealth=245,mana=0},targetId=0,tiles={},creatures={}}
 for y=95,105 do for x=93,107 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,blocksSight=false,items={{id=231,instance='g'..x..':'..y},{id=24022,instance='a'..x..':'..y},{id=24023,instance='b'..x..':'..y}}} end end
 local p={escapePortalMonsters=true,route={{x=107,y=105,z=7}},loot={enabled=false},skin={enabled=false}}
 local samples={}
 for sample=1,40 do
  local started=World.now();local a=Hunt.next(p,Hunt.session(),w,1000);samples[sample]=World.now()-started;assert(a.kind=='step')
 end
 table.sort(samples);bot.log('Portal guard / 165 tiles / 495 items: median='..samples[20]..' ms; p95='..samples[38]..' ms')
end
