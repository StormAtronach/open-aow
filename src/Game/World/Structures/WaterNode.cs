// Translated from WaterNode.pas.
using Aow.Engine.Nodes;

using Aow.Game.Magic;
using Aow.Game.Magic.Abilities;

namespace Aow.Game.World.Structures;

public partial class WaterNode(CustomNode? owner) : ProductionPlace(owner)
{

    // WaterNode.pas:37
    public new const int ClassId = 132_275;

    // WaterNode.pas:40
    public override MagicSphere GetMagicSphere() => MagicSphere.Water;

    public new class Resource : ProductionPlaceResource
    {
        public Resource(CustomNode? owner) : base(owner)
        {
            RazeDefenderBudget = 200;
            TerrainBound = false;
            RebuildGold = 50;
            RebuildDays = 2;
        }

        // WaterNode.pas:55
        public new const int ClassId = 132_276;

        // WaterNode.pas:58
        public override int ResourceUserClassId() => WaterNode.ClassId;

        // WaterNode.pas:52
        public override string ResourceEditName() => AbilityRules.TranslateResourceString(GetEngine(), S: s_waterNodeText);

        private static readonly string s_waterNodeText = "Water Node";

    }
}
