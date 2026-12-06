local function check(ok,message) assert(ok,message);bot.log('PASS: cooperative actions '..message) end
local function setup()
 local w={player={x=100,y=100,z=7,health=200,maxHealth=200,mana=500,walking=false},targetId=17,tiles={},
  creatures={{id=17,name='Wyvern',kind='monster',healthPercent=80,x=104,y=100,z=7,removed=false}}}
 for y=95,105 do for x=93,107 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,blocksSight=false,items={}} end end
 local p={route={{x=106,y=100,z=7}},attackRange=6,loot={enabled=true},skin={enabled=false},
  attackSpells={{enabled=true,key='F',mana=25,cooldownMs=1000,range=6}}}
 local s=Hunt.session()
 local c={x=101,y=100,z=7,id=6301,instance='body',targetName='Wyvern',expires=60000}
 s.queue={c}
 for _,t in ipairs(w.tiles) do if t.x==101 and t.y==100 then t.items={{id=6301,instance='body',container=true,dragTop=true}} end end
 Hunt.result(p,s,{kind='loot',corpse=c},'pending',0)
 w.lootOwner='101:100:7:6301:body';w.lootPhase='AwaitingTransfer';w.lootAgeMs=100
 return p,s,w,c
end
local p,s,w,c=setup()
local a=Hunt.next(p,s,w,100)
check(a.kind=='loot' and a.corpse==c and a.spell and a.spell.key=='F' and a.spell.targetId==17,
 'due attack spell shares an owned container turn without replacing its loot work')
Hunt.spellResult(p,s,a.spell,100)
a=Hunt.next(p,s,w,125)
check(a.kind=='loot' and not a.spell,'shared spell cooldown keeps the loot transaction progressing')
w.player.walking=true;a=Hunt.next(p,s,w,1100)
check(a.kind=='wait' and a.spell and a.spell.key=='F','spell is available during walking while ground input still waits for settlement')
w.player.walking=false;w.healingBlocksSpells=true;a=Hunt.next(p,s,w,1200)
check(a.kind=='loot' and not a.spell,'healing wins over a due parallel attack spell')
w.healingBlocksMovement=true;a=Hunt.next(p,s,w,1250)
check(a.kind=='wait' and not a.spell and s.lootOwner==c,'rune healing blocks mouse work without losing corpse ownership')
p,s,w,c=setup();w.corpseInputReadyInMs=80
a=Hunt.next(p,s,w,50)
check(a.kind=='wait' and a.spell and s.lootOwner==c,'post-click minimum permits a spell while container input remains gated')
p,s,w,c=setup();p.attackSpells[1].minTargets=2
a=Hunt.next(p,s,w,100)
check(a.kind=='loot' and not a.spell,'minimum monster count also applies while looting')
p,s,w,c=setup()
for _,t in ipairs(w.tiles) do if t.x==102 and t.y==100 then t.blocksSight=true end end
a=Hunt.next(p,s,w,100)
check(not a.spell,'container processing cannot cast through a wall')
p,s,w,c=setup();w.lootPhase='AwaitingCancelClose'
a=Hunt.next(p,s,w,100)
check(a.kind=='cancelLoot' and not a.spell,'an interrupted transaction finishes cleanup instead of returning to loot or spell input')
p,s,w,c=setup();p.escapePortalMonsters=true
w.creatures[#w.creatures+1]={id=99,name='Nightmare Portal',kind='monster',healthPercent=100,x=102,y=101,z=7,removed=false}
a=Hunt.next(p,s,w,100)
check(a.kind=='cancelLoot' and s.escape and not a.spell,'emergency retreat does not add offensive work')

p,s,w,c=setup();s.lootOwner=nil;s.corpseHold=nil;c.lootPending=nil;w.lootOwner='';w.lootPhase='Idle'
a=Hunt.next(p,s,w,100)
check(a.kind=='loot' and a.corpse==c and a.spell and a.spell.key=='F',
 'a due spell shares the first nearby corpse action instead of postponing its opening')
p,s,w,c=setup();s.lootOwner=nil;s.corpseHold=nil;c.lootPending=nil;w.lootOwner='';w.lootPhase='Idle'
p.experimentalKiting=true;p.kiteDistance=3;w.creatures[1].x=101;w.creatures[1].y=101;p.attackSpells[1].range=1
a=Hunt.next(p,s,w,100)
check(a.kind=='step' and a.spell and a.spell.targetId==17,
 'a due spell shares a retreat decision instead of consuming the movement turn')
Hunt.spellResult(p,s,a.spell,100)
a=Hunt.next(p,s,w,125)
check(a.kind=='step' and not a.spell,'shared retreat spell retains its configured cooldown')
p,s,w,c=setup();s.lootOwner=nil;s.corpseHold=nil;c.lootPending=nil;w.lootOwner='';w.lootPhase='Idle'
p.focusTarget=true;p.experimentalKiting=true;p.kiteDistance=3;p.focusPursuitMaxNearby=0
w.creatures[1].healthPercent=20
a=Hunt.next(p,s,w,100)
check(a.kind=='step' and a.reason=='following focused target' and a.spell,
 'focused pursuit advances in the same decision as its due attack spell: '..tostring(a.kind)..'/'..tostring(a.reason)..'/'..tostring(a.spell~=nil))
