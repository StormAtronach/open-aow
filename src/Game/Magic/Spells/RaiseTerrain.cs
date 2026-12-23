// Translated from Mountain.pas.
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Magic.Abilities;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.World.Map;
using Aow.Game.World.Structures;
using Aow.Rtl;

namespace Aow.Game.Magic.Spells;

public class RaiseTerrain : GlobalTargetSpell
{
    public RaiseTerrain(CustomNode? owner, EngineObject holder) : base(owner, holder: holder, spellId: SpellId.RaiseTerrain)
    {
        SpellName = AbilityRules.TranslateResourceString(GetEngine(), S: s_raiseTerrainText);
        BaseManaCost = 5;
        SpellLevel = 4;
        MagicSphere = MagicSphere.Earth;
        AboveGroundOnly = true;
    }

    // Mountain.pas:364
    public override void SetupTargetSelection(Troop source, TargetSelectionControl targetSelection)
    {
        base.SetupTargetSelection(source, targetSelection);
        targetSelection.HexNumbers.Clear();
        for (int i = 0, last = HexGeometry.RadiusToHexNumber(2) - 1; i <= last; i++)
        {
            targetSelection.HexNumbers.Add(0);
        }
    }

    // Mountain.pas:373
    public override bool TargetSelected(Troop source, int X, int Y, int L)
    {
        // The initialize step below sets it.
        TokenControl eventValueControl = null!;
        RaiseTerrainTokenEvent eventValue = RefCountedInitialization.Run(
            () => new RaiseTerrainTokenEvent(null),
            initialize: built =>
            {
                built.Holder = CreationHolder();
                built.Initialize(SpellId, playerIndex: PlayerId.FromOriginal((byte)PlayerIdExtensions.ToOriginal(source.Player)), sourceId: source.UnitId, mana: BaseManaCost);
                built.SetLocation(X.TruncateToSByte(), Y.TruncateToSByte(), layer: L.TruncateToSByte());
                eventValueControl = GetEngine().StrategicMap.TokenManager.GetTokenControl(source.Player);
            });
        RefCountedInitialization.HandOffAndRelease(eventValue, handOff: () => eventValueControl.AddEvent(eventValue));
        return true;
    }

    // Mountain.pas:347
    public override bool ValidTargetSelectionMapField(MapField field)
    {
        bool valid = base.ValidTargetSelectionMapField(field) && field.TerrainNumber is not ((sbyte)TerrainType.Water or (sbyte)TerrainType.Ice or (sbyte)TerrainType.UndergroundWater or (sbyte)TerrainType.UndergroundIce) && field.OverlayType != OverlayType.Mountain && field.FindNoneTransparentHexSprite(typeof(Structure)) is null;
        if (valid)
        {
            ArmyHexSprite? army = field.GetArmyHexSprite();
            if (army is not null)
            {
                valid = !army.VisibleForSeatedPlayer();
            }
        }

        return valid;
    }

    // Mountain.pas:338
    public override bool ValidTargetMapField(MapField field) => base.ValidTargetMapField(field) && field.TerrainNumber is not ((sbyte)TerrainType.Water or (sbyte)TerrainType.Ice or (sbyte)TerrainType.UndergroundWater or (sbyte)TerrainType.UndergroundIce) && field.OverlayType != OverlayType.Mountain && field.FindNoneTransparentHexSprite(typeof(Structure)) is null && field.GetArmyHexSprite() is null;

    private static readonly string s_raiseTerrainText = "Raise Terrain";
}
