local function check(v,message) assert(v,message);bot.log('PASS: wait diagnostics '..message) end
local s={index=1,diagnostics={}};local w={player={x=100,y=100,z=7}}
local a={kind='wait',ms=100,reason='loot-before-route: corpse blocked or retry timer'}
Hunt.waitStatus(s,w,a,0);Hunt.waitStatus(s,w,a,999)
check(#s.diagnostics==0,'short waits do not log')
Hunt.waitStatus(s,w,a,1000);Hunt.waitStatus(s,w,a,1200)
check(#s.diagnostics==1 and string.find(s.diagnostics[1],'1000 ms',1,true),'one-second continuous wait reports its actual reason')
Hunt.waitStatus(s,w,a,6000)
check(#s.diagnostics==2,'repeated wait messages are limited to once per five seconds')
Hunt.waitStatus(s,w,{kind='step'},6100);Hunt.waitStatus(s,w,a,6200)
check(s.waitStatus.since==6200,'a real action ends the previous wait episode')
w.player.x=101;Hunt.waitStatus(s,w,a,6400)
check(s.waitStatus.since==6400,'position progress ends the previous wait episode')
Hunt.waitStatus(s,w,{kind='wait',reason='configured round delay'},10000)
check(not s.waitStatus and #s.diagnostics==2,'expected round delays remain visible without log spam')
local pending={kind='loot',corpse={lootPending=true}};Hunt.waitStatus(s,w,pending,10100)
check(pending.reason=='selected-item container transaction','unfinished container operations are identified')
local p={route={{x=100,y=100,z=7}},loot={enabled=true}}
s=Hunt.session();s.pending={{target={id=17,x=101,y=100,z=7,name='Lost monster'},baseline={},untilTime=10000,waitUntil=2500,reported=true}}
w={player={x=100,y=100,z=7,health=100,maxHealth=100,mana=0},targetId=0,creatures={},tiles={{x=100,y=100,z=7,walkable=true,items={}}}}
w.tiles[2]={x=101,y=100,z=7,walkable=true,items={}}
a=Hunt.next(p,s,w,0)
check(a.kind=='wait' and a.reason=='corpse evidence before transition or route end','end-of-route corpse evidence wait is distinguishable from computation')
