// Translated from PoisonP.pas.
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

public class PoisonPlantSpell : GlobalTargetSpell
{
    public PoisonPlantSpell(CustomNode? owner, EngineObject holder) : base(owner, holder: holder, spellId: SpellId.PoisonPlants)
    {
        SpellName = AbilityRules.TranslateResourceString(GetEngine(), S: s_poisonPlantsText);
        BaseManaCost = 5;
        SpellLevel = 2;
        MagicSphere = MagicSphere.Earth;
        AboveGroundOnly = false;
    }

    // PoisonP.pas:405
    public override void SetupTargetSelection(Troop source, TargetSelectionControl targetSelection)
    {
        base.SetupTargetSelection(source, targetSelection);
        targetSelection.HexNumbers.Clear();
        for (int i = 0, last = HexGeometry.RadiusToHexNumber(2) - 1; i <= last; i++)
        {
            targetSelection.HexNumbers.Add(0);
        }
    }

    // PoisonP.pas:414
    public override bool TargetSelected(Troop source, int x, int y, int mapLevel)
    {
        // The initialize step below sets it.
        TokenControl tokenControl = null!;
        PoisonPlantSpellTokenEvent tokenEvent = RefCountedInitialization.Run(
            () => new PoisonPlantSpellTokenEvent(null),
            initialize: built =>
            {
                built.Holder = CreationHolder();
                built.Initialize(SpellId, playerIndex: PlayerId.FromOriginal((byte)PlayerIdExtensions.ToOriginal(source.Player)), sourceId: source.UnitId, mana: GetCastingManaWithOriginalSlip());
                built.SetLocation(x.TruncateToSByte(), y.TruncateToSByte(), layer: mapLevel.TruncateToSByte());
                tokenControl = GetEngine().StrategicMap.TokenManager.GetTokenControl(source.Player);
            });
        RefCountedInitialization.HandOffAndRelease(tokenEvent, handOff: () => tokenControl.AddEvent(tokenEvent));
        return true;
    }

    // PoisonP.pas:390
    public override bool ValidTargetSelectionMapField(MapField field)
    {
        bool result = base.ValidTargetSelectionMapField(field) && field.TerrainNumber is (>= (sbyte)TerrainType.Grass and <= (sbyte)TerrainType.Wasteland) or (sbyte)TerrainType.Dirt;
        // { Original precedence also accepts these overlays without the terrain test. }
        result = (result && field.OverlayType is null) || field.OverlayType is (>= OverlayType.DenseVegetation and <= OverlayType.Road) or OverlayType.LightVegetation;
        result = result && field.FindNoneTransparentHexSprite(typeof(Structure)) is null && field.GetArmyHexSprite() is null;
        if (result)
        {
            ArmyHexSprite? armyHexSprite = field.GetArmyHexSprite();
            if (armyHexSprite is not null)
            {
                return !armyHexSprite.VisibleForSeatedPlayer();
            }
        }

        return result;
    }

    // PoisonP.pas:382
    public override bool ValidTargetMapField(MapField field)
    {
        bool result = base.ValidTargetMapField(field) && field.TerrainNumber is (>= (sbyte)TerrainType.Grass and <= (sbyte)TerrainType.Wasteland) or (sbyte)TerrainType.Dirt;
        // { Original precedence also accepts these overlays without the terrain test. }
        result = (result && field.OverlayType is null) || field.OverlayType is (>= OverlayType.DenseVegetation and <= OverlayType.Road) or OverlayType.LightVegetation;
        return result && field.FindNoneTransparentHexSprite(typeof(Structure)) is null && field.GetArmyHexSprite() is null;
    }

    private static readonly string s_poisonPlantsText = "Poison Plants";
}
