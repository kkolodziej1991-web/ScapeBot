local function check(ok,message) assert(ok,message);bot.log('PASS: cover detour '..message) end
local function fixture()
    local p={defensivePositioning=true,attackRange=1,minHealthPercent=40,targetMode='all',route={{x=110,y=100,z=7}},view={width=800,height=600,cx=400,cy=300,step=32}}
    local w={player={x=100,y=100,z=7,health=100,maxHealth=100,mana=100},targetId=1,preciseTargeting=true,tiles={},creatures={}}
    for y=94,106 do for x=94,106 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=x~=97,blocksSight=x==97,items={}} end end
    w.creatures={{id=1,name='Rat',kind='monster',healthPercent=100,x=101,y=100,z=7},{id=2,name='Rat',kind='monster',healthPercent=100,x=102,y=101,z=7}}
    return p,Hunt.session(),w,w.creatures[1]
end
local p,s,w,target=fixture()
local a=Hunt.next(p,s,w,1000)
check(a.kind=='step' and a.key=='LEFT' and s.cover.goal.x==98,'chooses wall outside melee range without changing the route')
check(s.index==1 and p.route[1].x==110,'route waypoint and index remain intact')
w.player.x=99
a=Hunt.next(p,s,w,1100)
check(a.kind=='wait' and a.reason=='cover: continuing committed detour','precise combat approach cannot reverse an active detour')
a=Hunt.next(p,s,w,1400)
check(a.kind=='step' and a.key=='LEFT','continues toward the same destination on the next ready observation')
w.player.x=98
a=Hunt.next(p,s,w,1800)
check(a.kind=='wait' and a.reason=='cover: waiting at chokepoint for monsters','holds cover instead of immediately chasing the selected monster')
target.x=99
a=Hunt.next(p,s,w,2200)
check(a.kind~='step' and s.cover~=nil,'fights an approaching monster from cover')
target.x=101
a=Hunt.next(p,s,w,5900)
check(s.cover==nil and s.index==1,'bounded approach wait releases cover and keeps the original route')

for _,reason in ipairs({'off','blocked','hazard','expired','one-monster','floor'}) do
    p,s,w,target=fixture();Hunt.defensiveStep(p,s,w,1000,target);w.player.x=99
    if reason=='off' then p.defensivePositioning=false end
    if reason=='blocked' then w.creatures[#w.creatures+1]={id=3,kind='player',healthPercent=100,x=98,y=100,z=7} end
    if reason=='hazard' then for _,t in ipairs(w.tiles) do if t.x==98 and t.y==100 then t.walkable=false;t.stepable=true end end end
    if reason=='one-monster' then w.creatures[2]=nil end
    if reason=='floor' then w.player.z=8 end
    a=Hunt.defensiveStep(p,s,w,reason=='expired' and 11000 or 1500,target)
    check(not a and s.cover==nil,'releases committed cover when '..reason)
end
p,s,w,target=fixture()
p.route[1]={x=98,y=100,z=7,transition={key='UP',toZ=6}}
Hunt.defensiveStep(p,s,w,1000,target)
check(not s.cover or s.cover.goal.x~=98 or s.cover.goal.y~=100,'never chooses a recorded floor-transition tile as cover')
p,s,w,target=fixture();Hunt.defensiveStep(p,s,w,1000,target)
check(math.abs(s.cover.goal.x-s.coverOrigin.x)+math.abs(s.cover.goal.y-s.coverOrigin.y)<=4,'detour stays within four cardinal steps of its episode origin')
w.player.x=98;w.creatures={};w.targetId=0
Hunt.next(p,s,w,2000)
check(s.cover==nil and s.coverOrigin==nil and s.index==1,'ends cover after combat so the original route can resume')

p,s,w,target=fixture()
Hunt.next(p,s,w,1000);w.player.x=98;Hunt.next(p,s,w,1800)
w.creatures[2].x=99;w.creatures[2].y=100
s.focus={id=target.id,name=target.name,z=target.z}
a=Hunt.next(p,s,w,2200)
check(a.combatSelection and a.selectTarget.id==2 and a.kind~='step','selects a monster that reached cover instead of pursuing the distant focus')

p,s,w,target=fixture();Hunt.defensiveStep(p,s,w,1000,target)
w.player.x=99;s.corpseHold={}
check(not Hunt.defensiveStep(p,s,w,1500,target),'does not interrupt a pending corpse gesture to continue the detour')
s.corpseHold=nil;w.healingBlocksMovement=true
check(not Hunt.defensiveStep(p,s,w,1900,target),'healing movement hold keeps priority during an active detour')
