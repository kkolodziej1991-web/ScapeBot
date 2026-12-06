-- One evidence ledger belongs to the individual corpse record, never its type
-- or tile. Existing queue/reconciliation code keeps that record across moves.
CorpseLifecycle={}
function CorpseLifecycle.get(c)
    if not c.lifecycle then
        c.lifecycle={loot=c.lootVerified and 'verified' or c.looted and 'opened' or 'pending',
            skin=c.skinned and 'unverified' or 'pending',skinAttempts=0}
    end
    return c.lifecycle
end
function CorpseLifecycle.loot(c,state,now)
    local l=CorpseLifecycle.get(c);l.loot=state;l.updatedAt=now
end
function CorpseLifecycle.skinSent(c,now)
    local l=CorpseLifecycle.get(c)
    l.skin='awaiting';l.skinAttempts=l.skinAttempts+1;l.updatedAt=now
end
function CorpseLifecycle.skinSettled(c,state,now,reason)
    local l=CorpseLifecycle.get(c);l.skin=state;l.updatedAt=now;l.reason=reason
    if state=='retry' then
        c.skinned=nil;c.skinRetryOnPass=true;c.retryAt=now+5000;c.routeDeferUntil=now+5000
    else c.skinned=true;c.retryAt=now;c.routeDeferUntil=nil end
end
function CorpseLifecycle.skinDone(c)
    local l=c.lifecycle
    return c.skinned and (not l or l.skin~='awaiting')
end
function CorpseLifecycle.status(c)
    local l=CorpseLifecycle.get(c)
    return 'Loot: '..l.loot..'; Skin: '..l.skin..(l.reason and ' ('..l.reason..')' or '')
end
