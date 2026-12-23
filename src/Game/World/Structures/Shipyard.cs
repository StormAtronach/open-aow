// Translated from Shipyard.pas.
using Aow.Engine.Nodes;
using Aow.Game.AI;
using Aow.Game.Magic.Abilities;

namespace Aow.Game.World.Structures;

public partial class Shipyard(CustomNode? owner) : ProductionPlace(owner)
{

    // Shipyard.pas:49
    public new const int ClassId = 132_286;

    // Shipyard.pas:55
    public override void UpdateAITarget(in AITargetInfo info, ref AITargetData data) => base.UpdateAITarget(info, ref data);

    // Shipyard.pas:52
    public override int BaseIncome => 0;

    public new class Resource : ProductionPlaceResource
    {
        public Resource(CustomNode? owner) : base(owner)
        {
            TerrainBound = false;
            RazeDefenderBudget = 150;
            RebuildGold = 25;
            RebuildDays = 2;
        }

        // Shipyard.pas:72
        public new const int ClassId = 132_287;

        // Shipyard.pas:75
        public override int ResourceUserClassId() => Shipyard.ClassId;

        // Shipyard.pas:69
        public override string ResourceEditName() => AbilityRules.TranslateResourceString(GetEngine(), S: GameText.ShipyardText);

    }
}
