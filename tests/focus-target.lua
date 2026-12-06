local count=0
local function check(value,message) assert(value,message);count=count+1;bot.log('PASS: target focus '..message) end
local function fixture()
    local p={targetMode='all',experimentalKiting=true,focusTarget=true,attackRange=6,kiteDistance=2,route={{x=99,y=100,z=7}},skin={enabled=false},loot={enabled=false}}
    local dragon={id=17,name='Dragon',kind='monster',healthPercent=100,x=105,y=100,z=7}
    local closer={id=18,name='Dragon',kind='monster',healthPercent=100,x=100,y=103,z=7}
    local w={player={x=100,y=100,z=7,health=100,maxHealth=100},creatures={dragon,closer},targetId=17,tiles={}}
    for y=94,106 do for x=94,110 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,items={}} end end
    return p,Hunt.session(),w,dragon,closer
end
local p,s,w,dragon,closer=fixture()
dragon.healthPercent=10
p.focusTarget=false
check(Hunt.retarget(p,s,w,0,dragon).key=='SPACE','disabled mode retains nearest-monster switching')
p.focusTarget=true
check(Hunt.retarget(p,s,w,400,dragon)==nil and not s.retargeting,'enabled mode retains wounded dragon and clears an old switching attempt')
for n=1,6 do check(Hunt.next(p,s,w,n*400).key=='RIGHT' and s.active.id==17,'repeated combat decisions pursue the selected wounded dragon without switching') end
dragon.healthPercent=100
check(Hunt.retarget(p,s,w,3000,dragon)==nil,'focus also applies before the selected monster reaches red HP')
p,s,w,dragon,closer=fixture();dragon.x=107
check(Hunt.next(p,s,w,0).key=='SPACE' and s.focus.id==closer.id,'a fleeing dragon outside weapon range yields to an attackable nearby dragon')
p,s,w,dragon,closer=fixture();dragon.x=103
for _,t in ipairs(w.tiles) do if t.x==101 and t.y==100 then t.walkable=false;t.blocksSight=true end end
check(Hunt.next(p,s,w,0).key=='UP' and s.active.id==17,'a reachable corner retains focus when the alternative is no closer')
p,s,w,dragon,closer=fixture();dragon.x=103
for _,t in ipairs(w.tiles) do if t.x==101 then t.walkable=false;t.blocksSight=true end end
check(Hunt.next(p,s,w,0).key=='COMMA' and s.wallTargets[17],'a sealed-off dragon is still deferred instead of holding the route')
w.targetId=0
check(Hunt.next(p,s,w,600).key=='SPACE','another reachable monster can be selected after deferring the unreachable one')
p,s,w,dragon,closer=fixture();Hunt.next(p,s,w,0);dragon.healthPercent=0;w.targetId=0
check(Hunt.next(p,s,w,400).key=='SPACE','target death releases focus for normal target acquisition')
p,s,w,dragon,closer=fixture();Hunt.next(p,s,w,0);w.creatures={closer};w.targetId=0
check(Hunt.next(p,s,w,400).kind=='wait' and s.focus.id==17,'one missing snapshot does not discard focus')
check(Hunt.next(p,s,w,1400).key=='SPACE' and not s.focus,'a vanished and deselected monster releases focus after the bounded grace period')
p,s,w,dragon,closer=fixture();closer.x=101;closer.y=100
local action=Hunt.next(p,s,w,0)
check(action.kind=='step' and s.active.id==17,'close-enemy retreat still takes priority without cycling away from the focused dragon')
p,s,w,dragon,closer=fixture();w.healingBlocksMovement=true
check(Hunt.next(p,s,w,0).kind=='wait','rune-healing movement lock still takes priority over focused combat')
p,s,w,dragon,closer=fixture();Hunt.next(p,s,w,0)
check(Hunt.next(p,s,w,21001).key=='COMMA' and s.wallTargets[17],'a target taking no damage still uses bounded combat recovery')
check(not s.focus,'combat timeout explicitly releases the remembered focus')

p,s,w,dragon,closer=fixture();Hunt.next(p,s,w,0)
w.targetId=0; w.healingBlocksMovement=true
check(Hunt.next(p,s,w,100).kind=='wait' and s.focus.id==17,'healing may clear client selection without deleting remembered focus')
w.healingBlocksMovement=false
check(Hunt.next(p,s,w,300).key=='SPACE' and s.focus.id==17,'after healing the original creature ID is requested again')
w.targetId=18
check(Hunt.next(p,s,w,400).kind=='wait' and s.focus.id==17 and s.active.id==17,'wrong intermediate selection cannot replace remembered or active target')
check(Hunt.next(p,s,w,650).key=='SPACE','wrong selection is cycled again only after 350 ms')
w.targetId=17
check(Hunt.next(p,s,w,750).kind=='wait' and s.focus.id==17 and not s.focus.restoreAt,'readback confirms restoration and ends cycling')
check(s.combatAt==0 and s.damageAt==0,'successful restoration does not reset combat progress deadlines')
check(string.find(table.concat(s.diagnostics,' '),'Target focus restored',1,true)~=nil,'restoration is visible in the diagnostic log')
w.targetId=0
check(Hunt.next(p,s,w,800).key=='SPACE' and s.focus.id==17,'a later independent selection loss can restore the same target again')

p,s,w,dragon,closer=fixture();Hunt.next(p,s,w,0);w.targetId=0
Hunt.next(p,s,w,100)
for n=1,4 do Hunt.next(p,s,w,100+n*350) end
w.targetId=18
Hunt.next(p,s,w,1850)
check(not s.focus and string.find(table.concat(s.diagnostics,' '),'retry budget',1,true)~=nil,'failed cycling has a bounded fallback with a reason instead of a permanent lock')

p,s,w,dragon,closer=fixture();Hunt.next(p,s,w,0);w.targetId=0
Hunt.next(p,s,w,100);dragon.healthPercent=0
check(Hunt.next(p,s,w,200).kind~='stop' and not s.focus,'death during reselection releases focus immediately')
p,s,w,dragon,closer=fixture();Hunt.next(p,s,w,0);w.targetId=0;p.focusTarget=false
Hunt.next(p,s,w,100)
check(not s.focus,'turning focus off removes the saved lock')

p,s,w,dragon,closer=fixture();Hunt.next(p,s,w,0)
for _,t in ipairs(w.tiles) do if t.x==101 then t.walkable=false;t.blocksSight=true end end
check(Hunt.next(p,s,w,100).kind=='wait' and s.focus.id==17 and not s.wallTargets,'temporary blockage does not cancel attack immediately')
for _,t in ipairs(w.tiles) do if t.x==101 then t.walkable=true;t.blocksSight=false end end
check(Hunt.next(p,s,w,1000).kind=='wait' and s.focus.id==17 and not s.focus.blockedAt,'reopened path keeps focus and clears blockage grace')
for _,t in ipairs(w.tiles) do if t.x==101 then t.walkable=false;t.blocksSight=true end end
Hunt.next(p,s,w,1100)
check(Hunt.next(p,s,w,2600).key=='COMMA' and not s.focus and s.wallTargets[17],'persistent obstruction still releases focus and clears attack')

p,s,w,dragon,closer=fixture();Hunt.next(p,s,w,0);w.targetId=0
closer.x=101;closer.y=100
check(Hunt.next(p,s,w,100).key=='SPACE','focus restoration starts attack even before reaching the desired gap')
check(Hunt.next(p,s,w,200).kind=='step' and s.focus.id==17,'defensive retreat remains available between restoration attempts')

p,s,w,dragon,closer=fixture();Hunt.next(p,s,w,0);w.targetId=0
s.corpseHold={stage='skin',untilTime=800}
check(Hunt.next(p,s,w,100).kind=='wait','focus keys cannot interrupt an in-flight corpse gesture')
check(Hunt.next(p,s,w,800).key=='SPACE','expired corpse hold does not deadlock focus restoration')

p,s,w,dragon,closer=fixture();Hunt.next(p,s,w,0);w.targetId=18
Hunt.resume(p,s,w,500)
check(not s.focus,'manual pause and resume discard the old focus so a manual target can take over')
Hunt.next(p,s,w,600)
check(s.focus.id==18,'the current target after manual takeover becomes the new focus')
p,s,w,dragon,closer=fixture();p.experimentalKiting=false;Hunt.next(p,s,w,0);w.targetId=0
check(Hunt.next(p,s,w,100).key=='SPACE' and s.focus.id==17,'remembered focus also works without experimental kiting')
w.targetId=18;closer.kind='player'
check(Hunt.next(p,s,w,200).key=='COMMA','restoration clears a non-monster target without ending the hunt')
p,s,w,dragon,closer=fixture();Hunt.next(p,s,w,0);w.targetId=18
w.player.mana=100;p.attackSpells={{enabled=true,key='F',mana=25,cooldownMs=1000,range=6}}
check(Hunt.next(p,s,w,100).key=='SPACE','a ready attack spell is not spent on an intermediate wrong target')
local configured={};Hunt.configure(configured,{focusTarget=true});check(configured.focusTarget,'managed option reaches the running Lua profile')
Hunt.validate(p)
bot.log(count..' target focus tests passed')
