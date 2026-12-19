using Robust.Shared.Prototypes;
using Content.Shared.NPC.Prototypes;


namespace Content.Shared.Nyanotrasen.NPC.Components.Faction
{
    [RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
    /// <summary>
    /// Allows clothing to add a faction to you when you wear it.
    /// </summary>
    public sealed partial class ClothingAddFactionComponent : Component
    {
        [AutoNetworkedField]
        public bool IsActive = false;

        /// <summary>
        /// Faction added
        /// </summary>
        [ViewVariables(VVAccess.ReadWrite),
         DataField("faction", required: true),
         AutoNetworkedField]
        public ProtoId<NpcFactionPrototype> Faction = "";
    }
}
