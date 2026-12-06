for _,combat in ipairs({false,true}) do
 local w={player={x=100,y=100,z=7,health=245,maxHealth=245,mana=800},targetId=combat and 17 or 0,tiles={},creatures={}}
 for y=95,105 do for x=93,107 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,blocksSight=false,items={}} end end
 if combat then for i=1,12 do w.creatures[i]={id=16+i,name='Monster',kind='monster',healthPercent=100,x=102+(i-1)%3,y=98+math.floor((i-1)/3),z=7} end end
 local p={experimentalKiting=true,kiteDistance=3,attackRange=6,route={{x=106,y=104,z=7}}}
 for _,enabled in ipairs({false,true}) do
  p.experimentalAdaptive=enabled
  local samples={}
  for i=1,100 do
   local s=Hunt.session();s.learning={}
   if enabled then for j=1,512 do s.learning['record'..j]={x=200+j,y=200,z=7,n=12,visits=3,loss=1,shots=1,context='6/3/12/Monster'} end end
   local start=World.now();local a=Hunt.next(p,s,w,i*500);samples[i]=World.now()-start
   assert(a.kind=='step' or a.kind=='key' or a.kind=='wait')
  end
  table.sort(samples)
  bot.log('Adaptive benchmark combat='..tostring(combat)..' enabled='..tostring(enabled)..' (512 records): median='..samples[50]..' ms; p95='..samples[95]..' ms')
 end
end
