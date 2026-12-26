// Translated from FleeLoc.pas.
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.Magic.Abilities;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Rtl.Host;
namespace Aow.Game.World;

public class FleeLocation(CustomNode? owner) : MapObject(owner)
{

    // FleeLoc.pas:76
    public new const int ClassId = 2_229_544;

    private bool _highlighted;
    private int _alpha;
    private int _alphaStep;

    // FleeLoc.pas:82
    public override int GetShowPriority() => 1_744_830_464 + (HexY << 13) + HexX;

    // FleeLoc.pas:151
    public override void Show(int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
    {
        if (_alpha > 0)
        {
            HexGeometry.HexToPixel(Owner.HexX, Owner.HexY, out int x, out int y);
            int surfaceY = TacticalArithmetic.Subtract(y, right: pixelYSurface, procedure: "TFleeLocation.Show");
            int surfaceX = TacticalArithmetic.Subtract(x, right: pixelXSurface, procedure: "TFleeLocation.Show");
            int imageX = TacticalArithmetic.Subtract(surfaceX, right: 8, procedure: "TFleeLocation.Show");
            ImageDraw.Required(base.Resource.ImageLibrary, index: 0).ShowBlended(imageX, surfaceY, lockedSurface, table: GraphicsState.AlphaBlendTable.LookupTables[_alpha]);
        }
    }

    // The original asks for the player at the move and at the highlight, and for the side at the move cost. An ally of
    // the defender left the battle there (deviations.md section 224).
    internal static bool IsExitOf(TacticalBattleUnit unit) => GateSwitches.EmulateOriginalBugs
        ? unit.CombatPlayer != unit.GetEngine().CombatMap.Combat.CombatData.DefenderPlayer
        : unit.Side == CombatSideIndex.Attacker;

    // FleeLoc.pas:120
    public override void CanMoveOn(in HexSpriteMoveOnInfo info, ref HexSpriteMoveOnResult moveResult)
    {
        if (info.HexNumber == 0)
        {
            moveResult.Code = ((CombatMoveControl)info.Sender).UnitHexSprite.Unit.Side == CombatSideIndex.Attacker
                ? 25
                : ((MoveControl)info.Sender).MovePointTable.CostOf(info.MapField.TerrainNumber, overlayIndex: info.MapField.OverlayType.ToOriginal() - MovementTables.FirstOverlay);

            moveResult.Done = true;
        }
    }

    // FleeLoc.pas:111
    public override void Activate()
    {
        base.Activate();
        CombatMap combatMap = GetEngine().CombatMap;
        combatMap.FrameStarted += NewFrame;
        _highlighted = combatMap.Status.Contains(HexSpriteMapStatuses.Editting);
        _alpha = _highlighted ? 50 : 0;

        combatMap.FleeLocations.Add(this);
    }

    // FleeLoc.pas:65
    public override void Deactivate()
    {
        FindEngine()?.CombatMapOrNull?.FrameStarted -= NewFrame;
        base.Deactivate();
    }

    // FleeLoc.pas:90
    public override bool CanSelect(int pixelX, int pixelY) => true;

    // FleeLoc.pas:79
    public override MapObjectResourceList GetResourceList(GameEngine engine) => engine.GamePack.CombatResources;

    // FleeLoc.pas:87
    public override bool CanPlace(MapContainer mapContainer, int hexX, int hexY, int hexLevel) => true;

    // FleeLoc.pas:93
    public override bool PlaceHex(MapContainer mapContainer, int hexX, int hexY, int hexLevel)
    {
        if (!EditMode)
        {
            MapField mapField = mapContainer.GetField(hexX, hexY, hexLevel);
            EngineObject? oldHex = mapField.FindOwnedChild(Hexes.BorderHex.ClassId);
            if (oldHex is not null)
            {
                oldHex.Dispose();
                _ = GetEngine().GamePack.CombatHexes.Place(GetEngine().CombatMap.MapContainer, hexX, hexY, L: 0, terrainType: 1);
            }
        }

        return base.PlaceHex(mapContainer, hexX, hexY, hexLevel);
    }

    // FleeLoc.pas:132
    public void NewFrame(object? sender, EventArgs e)
    {
        bool isHighlighted = false;
        CombatMap combatMap = GetEngine().CombatMap;
        if (combatMap.Status.Contains(HexSpriteMapStatuses.Editting))
        {
            isHighlighted = true;
        }
        else
        {
            if (combatMap.UnitSelection.TacticalBattleUnitHexSprite is not null && combatMap.UnitSelection.TacticalBattleUnitHexSprite.Unit.CombatPlayer == combatMap.SeatedCombatPlayer && IsExitOf(combatMap.UnitSelection.TacticalBattleUnitHexSprite.Unit))
            {
                isHighlighted = true;
            }
        }

        if (isHighlighted != _highlighted)
        {
            _highlighted = isHighlighted;
            _alphaStep = _highlighted ? 5 : -5;
        }
        else
        {
            if ((_alpha > 0 && _alphaStep < 0) || (_alpha < 50 && _alphaStep > 0))
            {
                TacticalArithmetic.AddTo(ref _alpha, amount: _alphaStep, procedure: "TFleeLocation.NewFrame");
            }
        }
    }

    public new class Resource(CustomNode? owner) : MapObjectResource(owner)
    {

        // FleeLoc.pas:163
        public new const int ClassId = 2_229_545;

        // FleeLoc.pas:169
        public override int ResourceUserClassId() => FleeLocation.ClassId;

        // FleeLoc.pas:166
        public override string ResourceEditName() => "Combat Flee Location";

    }
}
