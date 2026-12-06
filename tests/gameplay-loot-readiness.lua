local ticks,checks,clicks,cancels,warnings=0,0,0,0,0
local w={player={x=100,y=100,z=7,health=200,maxHealth=200,walking=false},targetId=0,creatures={},tiles={{x=101,y=100,z=7,items={{id=18174,instance='ready-body',knownCorpse=true}}}}}
local originalLog=bot.log
bot.log=function(text) if text:find('After-combat looter Waiting: Close assigned',1,true) then warnings=warnings+1 end;originalLog(text) end
World.checkpoint=function() return false end
World.now=function() return ticks*200 end
World.gameplayLootReady=function() checks=checks+1;if ticks<6 then return 'Close assigned corpse window 3 (dead necromancer).' end;return '' end
World.loot=function() assert(ticks>=6,'no corpse click while setup is blocked');clicks=clicks+1;return 'pending' end
World.cancelLoot=function() cancels=cancels+1;return true end
bot.wait=function() end
World.state=function()
 ticks=ticks+1
 if ticks==8 then w.creatures={{id=9,kind='monster',healthPercent=100,x=101,y=101,z=7}} end
 if ticks==10 then
  assert(checks>=4 and checks<=6 and warnings==1 and clicks==1 and cancels==1,'readiness waits without spam, resumes after correction and still cancels for new threats')
  bot.log('PASS: gameplay looter blocks setup clicks, reports once, resumes after correction and protects owned transactions')
  bot.stop()
 end
 return w
end
GameplayLoot.run({view={}},7,0)
