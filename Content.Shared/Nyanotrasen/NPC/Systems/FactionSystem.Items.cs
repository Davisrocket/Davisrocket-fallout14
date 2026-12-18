using System.Diagnostics.CodeAnalysis;
using Content.Shared.Clothing.Components;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.NPC.Components;
using Content.Shared.Nyanotrasen.NPC.Components.Faction;
using Content.Shared.PDA;
using Content.Shared.Store;
using Robust.Shared.Containers;


namespace Content.Shared.NPC.Systems;

public sealed partial class NpcFactionSystem
{
    [Dependency] private InventorySystem _inventorySystem = default!;
    public void InitializeItems()
    {
        SubscribeLocalEvent<NpcFactionMemberComponent, StoreBuyFinishedEvent>(OnStoreBuyFinished);

        SubscribeLocalEvent<ClothingAddFactionComponent, GotEquippedEvent>(OnClothingEquipped);
        SubscribeLocalEvent<ClothingAddFactionComponent, GotUnequippedEvent>(OnClothingUnequipped);
        SubscribeLocalEvent<ClothingAddFactionComponent, EntGotInsertedIntoContainerMessage>(OnInsert, after: new[] {typeof(SharedPdaSystem)});
        SubscribeLocalEvent<ClothingAddFactionComponent, EntRemovedFromContainerMessage>(OnEject, after: new[] {typeof(SharedPdaSystem)});
    }

    private void OnEject(Entity<ClothingAddFactionComponent> ent, ref EntRemovedFromContainerMessage ev)
    {

        if (!HasComp<PdaComponent>(ev.Container.Owner) ||
            !TryComp<ClothingAddFactionComponent>(ev.Container.Owner, out var clothingComp) ||
            !clothingComp.IsActive)
            return;
        // basically comp.IsActive means this assert is true
        DebugTools.Assert(PdaInIdSlot(ev.Container.Owner, out _));

        RemoveFaction(ent.Owner,clothingComp.Faction);
        clothingComp.IsActive = false;
        clothingComp.Faction = string.Empty;
    }

    private void OnInsert(Entity<ClothingAddFactionComponent> ent, ref EntGotInsertedIntoContainerMessage ev)
    {
        if (!CardInValidPda(ev.Container.Owner,ent))
            return;

        var factionAddComp = EnsureComp<ClothingAddFactionComponent>(ev.Container.Owner);
        factionAddComp.Faction = ent.Comp.Faction;

        if (!PdaInIdSlot(ev.Container.Owner, out var pdaWearer))
            return;

        // so we have verified at this point that this id is inside a pda that is inside the correct slot
        // ofc OnEquip events wont trigger for inserted slot so we do faction add here
        factionAddComp.IsActive = true;
        AddFaction(pdaWearer.Value, ent.Comp.Faction);

    }
    /// <summary>
    /// If we bought something we probably don't want it to start biting us after it's automatically placed in our hands.
    /// If you do, consider finding a better solution to grenade penguin CBT.
    /// </summary>
    // TODO: check if this is the right uid?? we might be cooked.
    private void OnStoreBuyFinished(
        Entity<NpcFactionMemberComponent> entity,
        ref StoreBuyFinishedEvent args
    ) =>
        entity.Comp.ExceptionalFriendlies.Add(args.Buyer);

    private void OnClothingEquipped(EntityUid uid, ClothingAddFactionComponent component, GotEquippedEvent args)
    {
        if (!TryComp<ClothingComponent>(uid, out var clothing))
            return;

        if (!clothing.Slots.HasFlag(args.SlotFlags))
            return;

        if (!TryComp<NpcFactionMemberComponent>(args.Equipee, out var factionComponent))
            return;

        if (factionComponent.Factions.Contains(component.Faction))
            return;

        component.IsActive = true;
        AddFaction(args.Equipee, component.Faction);
    }

    private void OnClothingUnequipped(EntityUid uid, ClothingAddFactionComponent component, GotUnequippedEvent args)
    {
        if (!component.IsActive)
            return;

        component.IsActive = false;
        RemoveFaction(args.Equipee, component.Faction);
    }

    private bool CardInValidPda(EntityUid pda, EntityUid card)
    {
        if (!TryComp<PdaComponent>(pda, out var pdaComp)
            || pdaComp.ContainedId is null
            || pdaComp.ContainedId.Value != card)
        {
            DebugTools.Assert(pdaComp?.ContainedId is null);
            return false;
        }
        return true;
    }
    private bool PdaInIdSlot(EntityUid pda,[NotNullWhen(true)] out EntityUid? pdaWearer )
    {
        if (!_inventorySystem.TryGetContainingEntity(pda, out pdaWearer) ||
            !_inventorySystem.TryGetSlotContainer(pdaWearer.Value, "id", out var slot, out _) ||
            !slot.Contains(pda))
        {
            DebugTools.Assert(pdaWearer is null ||
                // can't just check if slot is null for some reason
                !_inventorySystem.TryGetSlotContainer(pdaWearer.Value, "id", out _, out _));
            return false;
        }
        return true;
    }
}
