-- Per-spell target choice. Selection uses the existing attack key and is
-- confirmed by a later world snapshot; no spell is sent to an assumed target.
SpellTargets={}
local function distance(a,b) return math.max(math.abs(a.x-b.x),math.abs(a.y-b.y)) end
local function eligible(p,s,w,c,range,now,spell)
    return c.z==w.player.z and Hunt.matches(p,c) and not Hunt.spellBlocked(p,c,spell) and distance(w.player,c)<=range and
        not Hunt.deferred(p,s,w,c,now) and Hunt.clearShot(w,w.player,c)
end
function SpellTargets.enabled(p)
    for _,v in ipairs(p.attackSpells or {}) do if v.enabled and v.highestHealth then return true end end
    return false
end
function SpellTargets.choose(p,s,w,now,v,index)
    local range=v.range or p.attackRange or 1
    if s.pressureDefenseId then
        for _,c in ipairs(w.creatures) do if c.id==s.pressureDefenseId and eligible(p,s,w,c,range,now,v) then return c end end
        return nil
    end
    local pending=s.spellTarget
    -- Pin the choice for this one attempt. An autoattack tick after selection
    -- must not start an endless chase between otherwise equally healthy mobs.
    if pending and pending.index==index then
        for _,c in ipairs(w.creatures) do if c.id==pending.id and eligible(p,s,w,c,range,now,v) then return c end end
        return nil
    end
    local best
    for _,c in ipairs(w.creatures) do if eligible(p,s,w,c,range,now,v) then
        if not best or c.healthPercent>best.healthPercent or c.healthPercent==best.healthPercent and
            (c.id==w.targetId or best.id~=w.targetId and
                (distance(w.player,c)<distance(w.player,best) or distance(w.player,c)==distance(w.player,best) and c.id<best.id)) then best=c end
    end end
    return best
end
function SpellTargets.cancel(s,now,reason)
    local pending=s.spellTarget;if not pending then return end
    s.spellTargetRetry=s.spellTargetRetry or {};s.spellTargetRetry[pending.index]=now+3000
    s.spellTarget=nil
    s.diagnostics=s.diagnostics or {}
    s.diagnostics[#s.diagnostics+1]='Spell target deferred: '..pending.name..' - '..reason..'; normal hunt continues'
end
function SpellTargets.plan(p,s,w,now,target,offer)
    if not s.spellTarget and not SpellTargets.enabled(p) then return nil end
    local pending=s.spellTarget
    if pending and (w.healingBlocksSpells or w.reserveRune or w.player.z~=pending.z) then
        SpellTargets.cancel(s,now,'healing or floor change');return nil
    end
    if not pending and (p.focusTarget or s.spellFocusId) and s.focus and w.targetId~=s.focus.id then return nil end
    local request=offer(p,s,w,now,target,true)
    if pending then
        if now>=pending.deadline or pending.attempts>=pending.limit and now>=pending.nextAt then
            -- A confirmed selection on the final attempt still gets its cast.
            if not (request and request.index==pending.index and request.targetId==w.targetId and now<pending.deadline) then
                SpellTargets.cancel(s,now,'selection was not confirmed within retry budget');return nil
            end
        end
        if not request or not request.highestHealth or request.index~=pending.index or request.targetId~=pending.id then
            SpellTargets.cancel(s,now,'target left range, changed, or spell is no longer ready');return nil
        end
    elseif not request or not request.highestHealth then return nil end
    if request.targetId==w.targetId then return request end
    -- No target cycling while a ground gesture/owned container is settling.
    if s.lootOwner and not w.preciseTargeting or s.stackMove or s.corpseHold and not w.preciseTargeting and (now<s.corpseHold.untilTime or w.player.walking) then
        if pending then SpellTargets.cancel(s,now,'corpse interaction has priority') end
        return nil
    end
    if not pending then
        if w.player.walking then return nil end
        local chosen
        for _,c in ipairs(w.creatures) do if c.id==request.targetId then chosen=c;break end end
        if not chosen then return nil end
        pending={id=chosen.id,name=chosen.name,z=chosen.z,index=request.index,deadline=now+2500,
            nextAt=now,attempts=0,limit=math.min(12,math.max(3,#w.creatures+1))}
        s.spellTarget=pending
        s.diagnostics[#s.diagnostics+1]='Spell target: '..request.key..' -> '..chosen.name..' ('..chosen.healthPercent..'% HP); awaiting selection'
    end
    if not w.player.walking and now>=pending.nextAt and now-s.lastAttack>=250 then
        pending.attempts=pending.attempts+1;pending.nextAt=now+350;s.lastAttack=now
        return {kind='key',key=p.attackKey or 'SPACE',ms=25,reason='selecting highest-health spell target'}
    end
    local retreat=Hunt.kite(p,s,w,now,target)
    return retreat or {kind='wait',ms=25,reason='waiting for spell target selection'}
end
