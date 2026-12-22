#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
// Translated from CombatFire.pas.
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Draw.Images;
using Aow.Game.Host;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;

namespace Aow.Game.Draw;

public sealed class CombatFire(CustomNode owner) : SingleHexSprite(owner), ITurnCycle
{

    // CombatFire.pas:80
    public new const int ClassId = 2_229_578;

    private int _xShift;
    private int _yShift;
    private int _player;
    private bool _firstTurn;

    // CombatFire.pas:119
    public void StartCombatTurnAfterChildren()
    {
        if (!CombatMap.Current.Status.Contains(HexSpriteMapStatuses.Editting))
        {
            NewTurn();
        }
    }

    // CombatFire.pas:83
    public override int Level => 27;

    // CombatFire.pas:70
    public override bool Visible
    {
        set => base.Visible = value;
    }

    // CombatFire.pas:86
    public override int GetShowPriority() => 1_811_939_328;

    // CombatFire.pas:146
    public override void CanMoveOn(in HexSpriteMoveOnInfo info, ref HexSpriteMoveOnResult moveResult)
    {
        if (info.HexNumber == 0)
        {
            // A negative cost is impassable (docs/specs/deviations.md section 44). The penalty is not added to it.
            if (moveResult.Code < 0)
            {
                return;
            }

            int penalty = ((CombatMoveControl)info.Sender).UnitHexSprite.Unit.GetAbilityEnabled(AbilityId.FireImmunity)
                ? 0
                : ((CombatMoveControl)info.Sender).UnitHexSprite.Unit.GetAbilityEnabled(AbilityId.FireProtection) ? 10 : 20;

            if (moveResult.Code > 127 - penalty)
            {
                moveResult.Code = 127;
            }
            else
            {
                moveResult.Code += penalty;
            }
        }
    }

    // CombatFire.pas:89
    public override void Activate()
    {
        base.Activate();
        _xShift = PresentationRandom.Draw(10) + 11;
        _yShift = PresentationRandom.Draw(10) + 11;
        _player = CombatMap.Current.CurrentCombatPlayer;
        _firstTurn = true;
    }

    // CombatFire.pas:55
    public override void Deactivate() => base.Deactivate();

    // CombatFire.pas:75
    public override void MakeVisible(VisibilityList visibilityList) => base.MakeVisible(visibilityList);

    // CombatFire.pas:98
    public void NewTurn()
    {
        if (_firstTurn)
        {
            _firstTurn = false;
        }
        else
        {
            if (CombatMap.Current.CurrentCombatPlayer == _player)
            {
                int yhx = HexY;
                int xhx = HexX;
                CombatMap.Current.MapContainer.GetMapLevel(0).GetField(xhx, yhx).Visit<ICombatStrikeTarget>(static (target, visit) => target.TakeFireDamage(visit));
                int hexX = default;
                int hexY = default;
                for (int i = 1; i <= 6; i++)
                {
                    int hexY2 = HexY;
                    HexGeometry.CenterHexNumberToHex(HexX, hexY2, hexNumber: i, ref hexX, ref hexY);
                    if (hexX > 0 && hexY > 0)
                    {
                        EffectPaths.CreateFire(50, hexX, hexY, engine: GetEngine());
                    }
                }

                Dispose();
            }
        }
    }

    // CombatFire.pas:126
    public override void Show(int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
    {
        HexGeometry.HexToPixel(Owner.HexX, Owner.HexY, out int pixelX, out int pixelY);
        int difference = TacticalArithmetic.Subtract(pixelX, right: pixelXSurface, procedure: "TCombatFire.Show");
        pixelXSurface = difference;
        int difference2 = TacticalArithmetic.Subtract(pixelY, right: pixelYSurface, procedure: "TCombatFire.Show");
        pixelYSurface = difference2;
        ImageSequence sequence = GamePack.Current.ImageSequences.GetImageSequence(60);
        if (sequence is not null)
        {
            do
            {
                int imageIndex = sequence.GetFrameIndex(StrategicMap.Current.Frame, offset: FrameFixtureInputs.AnimationOffset(this));
                if (imageIndex != -1)
                {
                    int sum3 = TacticalArithmetic.Add(pixelYSurface, right: sequence.OffsetY, procedure: "TCombatFire.Show");
                    int sum4 = TacticalArithmetic.Add(sum3, right: _yShift, procedure: "TCombatFire.Show");
                    int sum = TacticalArithmetic.Add(pixelXSurface, right: sequence.OffsetX, procedure: "TCombatFire.Show");
                    int sum2 = TacticalArithmetic.Add(sum, right: _xShift, procedure: "TCombatFire.Show");
                    ImageDraw.Required(sequence.ImageLibrary, index: imageIndex).Show(sum2, sum4, lockedSurface);
                }

                sequence = sequence.Next;
            }
            while (sequence is not null);
        }
    }
}
