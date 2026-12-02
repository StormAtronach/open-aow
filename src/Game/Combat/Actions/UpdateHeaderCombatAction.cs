// Translated from AoWE.pas.
using Aow.Engine.Nodes;
using Aow.Formats.Tree;

namespace Aow.Game.Combat.Actions;

public class UpdateHeaderCombatAction(CustomNode owner) : CombatAction(owner)
{
    // Combat2.pas:960
    public new const int ClassId = 131_766;

    public string Header { get; set; } = "";

    // Combat2.pas:963
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        Header = persister.String("Header", value: Header);
    }

    // Combat2.pas:969
    protected override void ExecuteCore(Battle combat) => combat.CombatData.Header = Header;

    // intf_P3_02.inc:38
    public override bool Play(CombatViewer viewer)
    {
        Execute(viewer.Combat);
        return false;
    }
}
