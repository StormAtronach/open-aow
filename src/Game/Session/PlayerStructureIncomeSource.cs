// Translated from AoWE.pas.
using Aow.Engine.Nodes;
using Aow.Game.World.Map;
using Aow.Game.World.Structures;

namespace Aow.Game.Session;

public sealed class PlayerStructureIncomeSource(CustomNode? owner) : IncomeSource(owner)
{
    // The structure that creates the source calls Setup at once.
    private PlayerStructure _structure = null!;

    // Structur.PAS:2486
    public override string Name() => _structure.GetName();

    // Structur.PAS:2491
    public override int Income() => _structure.GetIncome();

    // Structur.PAS:2496
    public override MapCoordinate Location => new(
        _structure.HexX,
        _structure.HexY,
        _structure.HexLevel);

    // Structur.PAS:2481
    // (Structure)
    public void Setup(PlayerStructure structure) => _structure = structure;
}
