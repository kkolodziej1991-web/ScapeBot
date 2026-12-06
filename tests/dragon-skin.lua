local function check(v,message) assert(v,message);bot.log('PASS: dragon skin '..message) end
local function fixture()
    local p={skin={enabled=true,key='1',targets={'Minotaur','Minotaur Mage','Minotaur Guard','Minotaur Archer'}},loot={enabled=true},route={{x=102,y=100,z=7}},view={cx=400,cy=300,step=32,width=800,height=600}}
    local w={player={x=100,y=100,z=7,health=100,maxHealth=100},targetId=0,creatures={},tiles={}}
    for y=98,102 do for x=98,104 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,items={}} end end
    local corpse={x=101,y=100,z=7,id=123,instance='dragon',targetName='Dragon',expires=10000}
    for _,t in ipairs(w.tiles) do if t.x==101 and t.y==100 then t.items={{id=123,instance='dragon',corpse=true,container=true,dragTop=true}} end end
    local s=Hunt.session();s.queue={corpse};return p,s,w,corpse
end
local p,s,w,c=fixture();Hunt.configure(p,{skinEnabled=true})
check(p.skin.targets[5]=='Dragon','old four-name template gains Dragon even when an old editor restored the profile')
local a=Hunt.next(p,s,w,0);check(a.kind=='loot','right-click loot still precedes skin')
Hunt.result(p,s,a,true,0)
check(#s.queue==1 and not c.skinned,'looting retains the Dragon skin task')
check(Hunt.next(p,s,w,101).kind=='skin','Dragon skin follows the loot timer')
p,s,w,c=fixture();Hunt.configure(p,{skinTargets={'Minotaur'}})
a=Hunt.next(p,s,w,0);Hunt.result(p,s,a,true,0)
check(#s.queue==0,'an explicit managed list excluding Dragon is respected')
p,s,w,c=fixture();Hunt.configure(p,{skinTargets={'Dragon'},skinEnabled=false})
a=Hunt.next(p,s,w,0);Hunt.result(p,s,a,true,0)
check(#s.queue==0,'disabled skin does not attempt Dragon skin')
p,s,w,c=fixture();Hunt.configure(p,{skinTargets={'Dragon'}});s.queue={};p.loot.enabled=false
for _,t in ipairs(w.tiles) do for _,item in ipairs(t.items) do item.knownCorpse=true;item.corpseName='Dragon' end end
a=Hunt.next(p,s,w,0)
check(a.kind=='skin' and a.corpse.targetName=='Dragon','registered named ground corpse can be skinned without a witnessed death or enabled loot')
p,s,w,c=fixture();Hunt.configure(p,{skinTargets={'Dragon'}});s.queue={}
for _,t in ipairs(w.tiles) do for _,item in ipairs(t.items) do item.knownCorpse=true end end
a=Hunt.next(p,s,w,0);Hunt.result(p,s,a,true,0)
check(#s.queue==0,'unknown corpse species is not guessed skinnable')
bot.log('Dragon skin regression tests passed')
