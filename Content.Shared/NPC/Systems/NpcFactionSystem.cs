using Content.Shared.NPC.Components;
using Content.Shared.NPC.Events;
using Content.Shared.NPC.Prototypes;
using Content.Shared.Stealth;
using System.Collections.Frozen;
using System.Runtime.CompilerServices;
using Content.Shared.Inventory;


namespace Content.Shared.NPC.Systems;

/// <summary>
///     Outlines faction relationships with each other.
///     part of psionics rework was making this a partial class. Should've already been handled upstream, based on the linter.
/// </summary>
public sealed partial class NpcFactionSystem : EntitySystem
{
    [Robust.Shared.IoC.Dependency] private EntityLookupSystem _lookup = default!;
    [Robust.Shared.IoC.Dependency] private IPrototypeManager _proto = default!;
    [Robust.Shared.IoC.Dependency] private SharedStealthSystem _stealth = default!;
    [Robust.Shared.IoC.Dependency] private SharedTransformSystem _xform = default!;


    // #Misfits Add - stealth boy users below this visibility are invisible to NPC targeting.
    // Nightkin deep cloak sits at -1 still / 0.1 walking, the normal 0.3 shimmer stays detectable.
    private const float NpcDetectionVisibility = 0.15f;

    /// <summary>
    /// To avoid prototype mutability we store an intermediary data class that gets used instead.
    /// </summary>
    private FrozenDictionary<string, FactionData> _factions = FrozenDictionary<string, FactionData>.Empty;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<NpcFactionMemberComponent, ComponentStartup>(OnFactionStartup);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnProtoReload);

        InitializeException();
        InitializeCore();
        InitializeItems();
        RefreshFactions();
    }

    private void OnProtoReload(PrototypesReloadedEventArgs obj)
    {
        if (obj.WasModified<NpcFactionPrototype>())
            RefreshFactions();
    }

    private void OnFactionStartup(Entity<NpcFactionMemberComponent> ent, ref ComponentStartup args)
    {
        RefreshFactions(ent);
    }

    /// <summary>
    /// Refreshes the cached factions for this component.
    /// </summary>
    private void RefreshFactions(Entity<NpcFactionMemberComponent> ent)
    {
        ent.Comp.FriendlyFactions.Clear();
        ent.Comp.HostileFactions.Clear();

        // we do not refresh "baseFactions". It is meant to be a fallback if an ent has no faction
        // Might be shitty tbh
        if (!ent.Comp.Factions.IsSubsetOf(ent.Comp.BaseFactions))
            ent.Comp.Factions.ExceptWith(ent.Comp.BaseFactions);
        foreach (var faction in ent.Comp.Factions)
        {
            // YAML Linter already yells about this, don't need to log an error here
            if (!_factions.TryGetValue(faction, out var factionData))
                continue;

            ent.Comp.FriendlyFactions.UnionWith(factionData.Friendly);
            ent.Comp.HostileFactions.UnionWith(factionData.Hostile);

        }

    }

    /// <summary>
    /// Returns whether an entity is a member of a faction.
    /// </summary>
    public bool IsMember(Entity<NpcFactionMemberComponent?> ent, string faction)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return false;

        return ent.Comp.Factions.Contains(faction);
    }

    /// <summary>
    /// Returns whether an entity is a member of any listed faction.
    /// If the list is empty this returns false.
    /// </summary>
    public bool IsMemberOfAny(Entity<NpcFactionMemberComponent?> ent, IEnumerable<ProtoId<NpcFactionPrototype>> factions)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return false;

        foreach (var faction in factions)
        {
            if (ent.Comp.Factions.Contains(faction))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Adds this entity to the particular faction.
    /// </summary>
    public void AddFaction(Entity<NpcFactionMemberComponent?> ent, string faction, bool dirty = true)
    {
        if (faction == string.Empty)
            return;
        if (!_proto.HasIndex<NpcFactionPrototype>(faction))
        {
            Log.Error($"Unable to find faction {faction}");
            return;
        }

        ent.Comp ??= EnsureComp<NpcFactionMemberComponent>(ent);
        if (!ent.Comp.Factions.Add(faction))
            return;

        RaiseLocalEvent(ent.Owner, new NpcFactionAddedEvent(faction));

        if (dirty)
            RefreshFactions((ent, ent.Comp));
    }

    /// <summary>
    /// Adds this entity to the particular factions.
    /// </summary>
    public void AddFactions(Entity<NpcFactionMemberComponent?> ent, HashSet<ProtoId<NpcFactionPrototype>> factions, bool dirty = true)
    {
        ent.Comp ??= EnsureComp<NpcFactionMemberComponent>(ent);

        foreach (var faction in factions)
        {
            if (!_proto.HasIndex(faction))
            {
                Log.Error($"Unable to find faction {faction}");
                continue;
            }

            RaiseLocalEvent(ent.Owner, new NpcFactionAddedEvent(faction));

            ent.Comp.Factions.Add(faction);
        }

        if (dirty)
            RefreshFactions((ent, ent.Comp));
    }

    /// <summary>
    /// Removes this entity from the particular faction.
    /// </summary>
    public void RemoveFaction(Entity<NpcFactionMemberComponent?> ent, string faction, bool dirty = true)
    {
        if (faction == string.Empty)
            return;
        if (!_proto.HasIndex<NpcFactionPrototype>(faction))
        {
            Log.Error($"Unable to find faction {faction}");
            return;
        }

        if (!Resolve(ent, ref ent.Comp, false))
            return;

        if (!ent.Comp.Factions.Remove(faction))
            return;

        RaiseLocalEvent(ent.Owner, new NpcFactionRemovedEvent(faction));
        if(ent.Comp.Factions.Count == 0)
            ent.Comp.Factions.UnionWith(ent.Comp.BaseFactions);

        if (dirty)
            RefreshFactions((ent, ent.Comp));
    }


    /// <summary>
    /// Remove this entity from all factions.
    /// </summary>
    public void ClearFactions(Entity<NpcFactionMemberComponent?> ent, bool dirty = true)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return;

        ent.Comp.Factions.Clear();

        if (dirty)
            RefreshFactions((ent, ent.Comp));
    }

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
    /// <remarks>
    /// 1-way and purely faction based, ignores faction exception.
    /// </remarks>
    public bool IsEntityFriendly(Entity<NpcFactionMemberComponent?> source, Entity<NpcFactionMemberComponent?> target)
    {
        if (!Resolve(source, ref source.Comp, false) || !Resolve(target, ref target.Comp, false))
            return false;

        return source.Comp.FriendlyFactions.Overlaps(target.Comp.Factions) ||
            source.Comp.ExceptionalFriendlies.Contains(target.Owner);
    }

    public bool IsEntityHostile(Entity<NpcFactionMemberComponent?> source, Entity<NpcFactionMemberComponent?> target)
    {
        if (!Resolve(source, ref source.Comp, false) || !Resolve(target, ref target.Comp, false) )
            return false;

        return source.Comp.HostileFactions.Overlaps(target.Comp.Factions) ||
            source.Comp.ExceptionalHostiles.Contains(target.Owner);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsEntityHostile(NpcFactionMemberComponent source, Entity<NpcFactionMemberComponent> target)
    {
        return source.HostileFactions.Overlaps(target.Comp.Factions) && !source.ExceptionalFriendlies.Contains(target.Owner);
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsEntityFriendly(NpcFactionMemberComponent source, Entity<NpcFactionMemberComponent> target)
    {
        return source.FriendlyFactions.Overlaps(target.Comp.Factions) || source.ExceptionalFriendlies.Contains(target.Owner);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsFactionFriendlyGlobal(string target, string with)
    {
        return _factions[with].Friendly.Contains(target);
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsFactionHostileGlobal(string target, string with)
    {
        return _factions[with].Hostile.Contains(target);
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsFactionNeutralGlobal(string target, string with)
    {
        return !IsFactionFriendlyGlobal(target, with) && !IsFactionHostileGlobal(target, with);
    }
    public bool IsFactionFriendlyGlobal(string target, Entity<NpcFactionMemberComponent?> with)
    {
        if (!Resolve(with, ref with.Comp, false))
            return false;

        return with.Comp.Factions.All(x => IsFactionFriendlyGlobal(target, x));
    }

    public bool IsFactionHostileGlobal(string target, Entity<NpcFactionMemberComponent?> with)
    {
        if (!Resolve(with, ref with.Comp, false))
            return false;

        return with.Comp.Factions.All(x => IsFactionHostileGlobal(target, x));
    }


    /// <summary>
    /// Makes the source faction friendly to the target faction, 1-way.
    /// </summary>
    public void MakeFriendly(string source, string target)
    {
        if (!_factions.TryGetValue(source, out var sourceFaction))
        {
            Log.Error($"Unable to find faction {source}");
            return;
        }

        if (!_factions.ContainsKey(target))
        {
            Log.Error($"Unable to find faction {target}");
            return;
        }

        sourceFaction.Friendly.Add(target);
        sourceFaction.Hostile.Remove(target);
        RefreshFactions();
    }

    /// <summary>
    /// Makes the source faction hostile to the target faction, 1-way.
    /// </summary>
    public void MakeHostile(string source, string target)
    {
        if (!_factions.TryGetValue(source, out var sourceFaction))
        {
            Log.Error($"Unable to find faction {source}");
            return;
        }

        if (!_factions.ContainsKey(target))
        {
            Log.Error($"Unable to find faction {target}");
            return;
        }

        sourceFaction.Friendly.Remove(target);
        sourceFaction.Hostile.Add(target);
        RefreshFactions();
    }

    private void RefreshFactions()
    {

        _factions = _proto.EnumeratePrototypes<NpcFactionPrototype>().ToFrozenDictionary(
            faction => faction.ID,
            faction => new FactionData
            {
                BaseFactions = faction.BaseFactions.ToHashSet(),
                Friendly = faction.Friendly.ToHashSet(),
                Hostile = faction.Hostile.ToHashSet()
            });

        var query = AllEntityQuery<NpcFactionMemberComponent>();
        while (query.MoveNext(out var uid, out var comp))
            RefreshFactions((uid, comp));

    }
}
