-- Read-only local map diagnostic; DATEN sends no inputs.
local w=World.state()
bot.log('Position '..w.player.x..','..w.player.y..','..w.player.z)
local tiles={}
for _,t in ipairs(w.tiles) do tiles[t.x..':'..t.y]=t end
for y=w.player.y-5,w.player.y+5 do
    local row=''
    for x=w.player.x-7,w.player.x+7 do
        local t=tiles[x..':'..y]
        row=row..(x==w.player.x and y==w.player.y and '@' or t and t.walkable and '.' or '#')
    end
    bot.log(y..' '..row)
end
bot.log('Columns '..(w.player.x-7)..'..'..(w.player.x+7)..'; @ self, . walkable, # blocked/unknown')
for _,goal in ipairs({{x=63114,y=32483,z=8},{x=63105,y=32498,z=8},{x=63133,y=32481,z=8},{x=63196,y=32453,z=8}}) do
    local key,arrived=Hunt.path(w,goal,0)
    bot.log('Goal '..goal.x..','..goal.y..','..goal.z..': next='..tostring(key)..' arrived='..tostring(arrived))
end
