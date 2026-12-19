using Content.Shared.NPC.Components;


namespace Content.Shared.NPC.Systems;

/// <summary>
/// Used by NPC system for detecting things like hostiles. Seems very WIP
/// </summary>
public sealed partial class NpcFactionSystem
{
        public IEnumerable<EntityUid> GetNearbyHostiles(Entity<NpcFactionMemberComponent?> ent, float range)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return Array.Empty<EntityUid>();

        return GetNearbyHostiles(ent,ent.Comp, range);
    }

    public IEnumerable<EntityUid> GetNearbyFriends(Entity<NpcFactionMemberComponent?> ent, float range)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return Array.Empty<EntityUid>();

        return GetNearbyFriends(ent, ent.Comp, range);
    }


    private IEnumerable<EntityUid> GetNearbyFriends(EntityUid entity, NpcFactionMemberComponent comp , float range)
    {
        var xform = Transform(entity);
        // #Cythisiax Changed - only look where living mobs and players can be. Skips things with no solid body
        // (lights, markers) and stops opening every locker and backpack in range, which was a big part of the AI cost.
        // This means mobs no longer spot players hiding inside lockers and crates.
        const LookupFlags mobFlags = LookupFlags.Dynamic | LookupFlags.Static;
        foreach (var ent in _lookup.GetEntitiesInRange<NpcFactionMemberComponent>(_xform.GetMapCoordinates((entity, xform)), range, mobFlags))
        {
            if (ent.Owner == entity)
                continue;

            // #Misfits Add - deeply cloaked stealth boy users don't show up on NPC
            // senses, unless a recent attack has given them away.
            if (_stealth.GetVisibility(ent.Owner) <= NpcDetectionVisibility ||
                !IsEntityFriendly(comp,ent))
                continue;

            yield return ent.Owner;
        }
    }
    private IEnumerable<EntityUid> GetNearbyHostiles(EntityUid entity, NpcFactionMemberComponent comp , float range)
    {
        var xform = Transform(entity);

        const LookupFlags mobFlags = LookupFlags.Dynamic | LookupFlags.Static;
        foreach (var ent in _lookup.GetEntitiesInRange<NpcFactionMemberComponent>(_xform.GetMapCoordinates((entity, xform)), range, mobFlags))
        {
            if (ent.Owner == entity)
                continue;

            if (_stealth.GetVisibility(ent.Owner) <= NpcDetectionVisibility ||
                !IsEntityHostile(comp,ent))
                continue;

            yield return ent.Owner;
        }
    }
}
