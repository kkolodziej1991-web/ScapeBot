local function check(ok,message) assert(ok,message);bot.log('PASS: special corpse identity '..message) end
local function fixture()
 local p={loot={enabled=true},skin={enabled=false},attackAllMonsters=true,attackRange=4,lootDistance=6,route={{x=105,y=100,z=7}}}
 local w={player={x=100,y=100,z=7,health=100,maxHealth=100},targetId=0,creatures={},tiles={}}
 for x=97,106 do for y=97,103 do w.tiles[#w.tiles+1]={x=x,y=y,z=7,walkable=true,stepable=true,items={}} end end
 local function tile(x,y) for _,t in ipairs(w.tiles) do if t.x==x and t.y==y then return t end end end
 local mob={id=71,name='Savage Minotaur',kind='monster',healthPercent=10,x=101,y=100,z=7,lootPriority=true}
 local body={id=4272,instance='fresh-special',container=true,knownCorpse=true,corpseName='minotaur'}
 return p,Hunt.session(),w,tile,mob,body
end
local p,s,w,tile,mob,body=fixture()
local listed={targetMode='listed',targets={'Minotaur'},loot={enabled=true},skin={enabled=false}}
check(Hunt.matches(listed,{id=99,name='Plagued Minotaur Archer',kind='monster',healthPercent=100,novelMonster=true}),
 'listed hunts accept a generated special prefix before the configured base monster')
w.creatures={mob};w.targetId=mob.id;Hunt.next(p,s,w,0)
w.creatures={};w.targetId=0;tile(101,100).items={body};Hunt.next(p,s,w,300)
check(#s.queue==1 and s.queue[1].targetName=='Savage Minotaur' and s.queue[1].lootPriority,
 'known shared corpse ID retains Savage Minotaur name and priority after a witnessed death')
Hunt.next(p,s,w,600)
check(#s.queue==1 and s.queue[1].targetName=='Savage Minotaur','later ground scans keep the exact identity without duplicate tasks')

p,s,w,tile,mob,body=fixture()
tile(101,100).items={{id=4272,instance='older-normal',container=true,knownCorpse=true,corpseName='minotaur'}}
w.creatures={mob};Hunt.next(p,s,w,0)
w.creatures={};table.insert(tile(101,100).items,body);Hunt.next(p,s,w,300)
check(#s.queue==2 and s.queue[1].instance==body.instance and s.queue[1].lootPriority and not s.queue[2].lootPriority,
 'only the newly added upper corpse inherits the special identity and priority')

p,s,w,tile,mob,body=fixture()
w.creatures={mob};Hunt.next(p,s,w,0)
w.creatures={};tile(102,100).items={body};Hunt.next(p,s,w,300)
check(#s.queue==1 and s.queue[1].targetName=='Savage Minotaur',
 'one-tile movement before death still binds a corpse already reserved by the ground scan')

p,s,w,tile,mob,body=fixture()
w.creatures={mob};Hunt.next(p,s,w,0)
local fighter={id=72,name='Minotaur',kind='monster',healthPercent=100,x=102,y=100,z=7}
w.creatures={fighter};w.targetId=fighter.id;w.healingBlocksMovement=true
tile(101,100).items={body};Hunt.next(p,s,w,300)
check(s.queue[1].targetName=='Savage Minotaur' and s.queue[1].lootPriority,
 'identity is associated even when healing or continued combat defers corpse actions')

p,s,w,tile,mob,body=fixture()
tile(101,100).items={{id=4272,instance='old-address',container=true,knownCorpse=true,corpseName='minotaur'}}
w.creatures={mob};Hunt.next(p,s,w,0)
w.creatures={};tile(101,100).items={body};Hunt.next(p,s,w,300)
local special=false;for _,c in ipairs(s.queue) do if c.lootPriority then special=true end end
check(not special,'a pointer reload without an added corpse does not make an old body special')

p,s,w,tile,mob,body=fixture()
local other={id=72,name='Minotaur',kind='monster',healthPercent=10,x=102,y=100,z=7}
w.creatures={mob,other};Hunt.next(p,s,w,0)
w.creatures={};tile(101,100).items={body};Hunt.next(p,s,w,300)
check(not s.queue[1].lootPriority,'two possible deaths cannot claim the same body as confirmed special loot')

p,s,w,tile,mob,body=fixture()
w.creatures={mob};Hunt.next(p,s,w,0)
w.creatures={};tile(101,100).items={body,{id=4272,instance='second-new',container=true,knownCorpse=true,corpseName='minotaur'}}
Hunt.next(p,s,w,300)
check(not s.queue[1].lootPriority and not s.queue[2].lootPriority,'multiple new bodies are not assigned a guessed special identity')

p,s,w,tile,mob,body=fixture()
tile(101,100).items={body};Hunt.next(p,s,w,0)
check(#s.queue==1 and not s.queue[1].lootPriority and s.queue[1].targetName=='minotaur',
 'an ordinary corpse without a witnessed special monster keeps normal loot rules')

p,s,w,tile,mob,body=fixture()
w.creatures={mob};Hunt.next(p,s,w,0)
tile(102,100).items={body};Hunt.next(p,s,w,300)
check(#s.queue==1 and not s.queue[1].lootPriority,'a still-living special monster does not mark nearby corpses as its own')

-- A generated modifier which is not yet known to the profile/catalog is not
-- marked special by the early classifier. The normal death association must
-- nevertheless replace the generic ground-ID name with the witnessed name so
-- the opened corpse title can provide the safe base-name fallback.
p,s,w,tile,mob,body=fixture()
mob.name='Astral Pirate Marauder';mob.lootPriority=nil;mob.novelMonster=nil
body.id=18203;body.corpseName='pirate marauder';body.instance='fresh-unknown-prefix'
w.creatures={mob};w.targetId=mob.id;Hunt.next(p,s,w,0)
w.creatures={};w.targetId=0;tile(101,100).items={body};Hunt.next(p,s,w,300)
check(#s.queue==1 and s.queue[1].targetName=='Astral Pirate Marauder' and s.queue[1].sourceMonsterId==mob.id,
 'fresh known corpse keeps the witnessed name even before the prefix is classified')
