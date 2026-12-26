// Translated from AoWTC.pas.
using System.Diagnostics.CodeAnalysis;
using Aow.Engine.Nodes;

using Aow.Game.Combat;
using Aow.Game.Combat.Actions;

using Aow.Game.Draw.Images;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Units;

using Aow.Game.World.Map;
using Aow.Rtl;

using static Aow.Rtl.DelphiRounding;

namespace Aow.Game.Draw;

// Unit. UnitGraphics. Frame. OffsetX. OffsetY. SequenceIndex. SequenceFrame
public sealed class TacticalBattleCorpseHexSprite(CustomNode? owner) : SingleHexSprite(owner)
{
    public new const int ClassId = 2_228_488;

    // The unit that dies sets both before it places the corpse. A corpse on a map from a file has no unit, and
    // its spells ask UnitOrNull.
    [AllowNull]
    public TacticalBattleUnit Unit { get; set; }

    public TacticalBattleUnit? UnitOrNull => Unit;

    public UnitGraphicsResource UnitGraphics { get; init; } = null!;
    public int Frame { get; set; }
    public int OffsetX { get; set; }
    public int OffsetY { get; set; }
    public int SequenceIndex { get; set; }

    private int _sequenceFrame;

    // AoWTC.pas:4007
    public override int Level => 26;

    // AoWTC.pas:4012
    public override int GetShowPriority()
    {
        int rowPriority = TacticalArithmetic.Add(OffsetY << 13, right: 1_744_830_464, procedure: "TCCorpseHS.GetShowPriority");
        int priority = TacticalArithmetic.Add(rowPriority, right: OffsetX, procedure: "TCCorpseHS.GetShowPriority");
        return priority;
    }

    // AoWTC.pas:3985
    public override void Show(int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
    {
        HexGeometry.HexToPixel(Owner.HexX, Owner.HexY, out int x, out int y);
        int surfaceX = TacticalArithmetic.Subtract(x, right: pixelXSurface, procedure: "TCCorpseHS.Show");
        int originX = TacticalArithmetic.Subtract(surfaceX, right: 15, procedure: "TCCorpseHS.Show");
        pixelXSurface = originX;
        int surfaceY = TacticalArithmetic.Subtract(y, right: pixelYSurface, procedure: "TCCorpseHS.Show");
        int originY = TacticalArithmetic.Subtract(surfaceY, right: 25, procedure: "TCCorpseHS.Show");
        pixelYSurface = originY;
        int frame;
        ImageSequence? sequence;
        if (SequenceIndex > -1)
        {
            sequence = GetEngine().GamePack.ImageSequences.GetImageSequence(SequenceIndex);
            while (sequence is not null)
            {
                frame = sequence.GetUnloopedFrameIndex(_sequenceFrame);
                if (frame != -1)
                {
                    int shiftedY = TacticalArithmetic.Add(pixelYSurface, right: OffsetY, procedure: "TCCorpseHS.Show");
                    int imageY = TacticalArithmetic.Add(shiftedY, right: 10, procedure: "TCCorpseHS.Show");
                    int shiftedX = TacticalArithmetic.Add(pixelXSurface, right: OffsetX, procedure: "TCCorpseHS.Show");
                    int imageX = TacticalArithmetic.Subtract(shiftedX, right: 5, procedure: "TCCorpseHS.Show");
                    ImageDraw.Required(sequence.ImageLibrary, index: frame).Show(imageX, imageY, lockedSurface);
                }

                sequence = sequence.Next;
            }
        }

        sequence = UnitGraphics.Sequences.GetImageSequence(30);
        while (sequence is not null)
        {
            frame = sequence.GetUnloopedFrameIndex(Frame);
            if (frame != -1)
            {
                int imageY = TacticalArithmetic.Add(pixelYSurface, right: OffsetY, procedure: "TCCorpseHS.Show");
                int imageX = TacticalArithmetic.Add(pixelXSurface, right: OffsetX, procedure: "TCCorpseHS.Show");
                ImageDraw.Required(sequence.ImageLibrary, index: frame).Show(imageX, imageY, lockedSurface);
            }

            sequence = sequence.Next;
        }
    }

    // AoWTC.pas:4025
    public void BeginResurrection(SpellId? spellId, MapFieldVisit visit)
    {
        if (visit.HexNumber != 0 || UnitOrNull is null)
        {
            return;
        }

        int hexY = HexY;
        int hexX = HexX;
        GameEngine engine = GetEngine();
        CombatMap combatMap = engine.CombatMap;
        if (combatMap.MapContainer.MapLevels[0].Field[hexX, hexY].FindOwnedChild(TacticalBattleUnitHexSprite.ClassId) is null)
        {
            int hexY2 = HexY;
            int hexX2 = HexX;
            combatMap.MakeVisible(hexX2, hexY2, 0, radius: 5);
            int hexY3 = HexY;
            HexGeometry.HexToPixel(HexX, hexY3, out int x, out int y);
            for (int ring = 1; ring <= 3; ring++)
            {
                int angleOffset = PresentationRandom.Draw(5);
                int deltaX = PresentationRandom.Draw(20) + (ring * 30);
                int deltaY = PresentationRandom.Draw(20) + (ring * 30);
                for (int particle = 0; particle <= 17; particle++)
                {
                    BattleEffectSprite effect = engine.CombatMap.AddEffect(BattleEffectType.GeyserWater);
                    effect.AbilityIndex = AbilityId.SpellCasting;
                    effect.SpellIndex = SpellIdExtensions.ToOriginal(spellId);
                    deltaX = -deltaX;
                    if (particle is 1 or 3 or 5 or 7 or 9 or 11 or 13 or 15 or 17)
                    {
                        deltaY = -deltaY;
                    }

                    double pi = Math.PI;
                    double sin = Math.Sin((double)(((particle * 5) + angleOffset) * pi) / 180);
                    double mathPI = Math.PI;
                    Point3DList path = effect.Path;
                    EffectPaths.MakeLinePath(Round((double)Math.Cos((double)(((particle * 5) + angleOffset) * mathPI) / 180) * deltaX) + x + 16, (Round((double)sin * deltaY) / 2) + y + 16, x + 16, y + 16, steps: 100, list: path);
                    effect.Path = path;
                }
            }
        }
    }

    // AoWTC.pas:4025
    public void EndResurrection(CombatUnit caster, SpellId? spellId, MapFieldVisit visit)
    {
        if (visit.HexNumber != 0 || UnitOrNull is null)
        {
            return;
        }

        int hexY = HexY;
        int hexX = HexX;
        GameEngine engine = GetEngine();
        if (engine.CombatMap.MapContainer.MapLevels[0].Field[hexX, hexY].FindOwnedChild(TacticalBattleUnitHexSprite.ClassId) is null)
        {
            int hexY2 = HexY;
            HexGeometry.HexToPixel(HexX, hexY2, out int x, out int y);
            // Spawn count and vertical speed set the arc point count. MakeArcPath stops on height.
            int particleCount = engine.Random.Next(6) + 25;
            for (int particle = 1; particle <= particleCount - 1; particle++)
            {
                BattleEffectSprite effect = engine.CombatMap.AddEffect(BattleEffectType.GeyserWater);
                effect.AbilityIndex = AbilityId.SpellCasting;
                effect.SpellIndex = SpellIdExtensions.ToOriginal(spellId);
                // AoWTC.pas:4064,4066. AoWTCPCK.dpl 0x0042414C holds 0.1 for both horizontal and vertical speed.
                float speed = (float)((PresentationRandom.Draw(10) + 10) * 0.1);
                float gravity = (float)0.5;
                float verticalSpeed = (float)((engine.Random.Next(50) + 50) * 0.1);
                float height = 0;
                Point3DList path = effect.Path;
                EffectPaths.MakeArcPath(x + 16, y + 16, angle: particle * 360 / particleCount, z: ref height, speed, vz: ref verticalSpeed, gravity, list: path);
                effect.Path = path;
            }

            if (spellId == SpellId.AnimateDead)
            {
                engine.Random.Seed = engine.StrategicMap.Random(16_777_215);
                // Animate Dead has an action for every corpse.
                CombatAction animateAction = engine.GamePack.SpellControl[SpellId.AnimateDead].CreateCombatAction(caster, target: Unit, chargeMana: false)!;
                RefCountedInitialization.HandOffAndRelease(animateAction, handOff: () => GetEngine().CombatMap.Combat.ExecuteCombatAction(animateAction));
            }
            else if (spellId == SpellId.RecallSpirits)
            {
                engine.Random.Seed = engine.StrategicMap.Random(16_777_215);
                // Recall Spirits has an action for every corpse.
                CombatAction raiseAction = engine.GamePack.SpellControl[SpellId.RecallSpirits].CreateCombatAction(caster, target: Unit, chargeMana: false)!;
                RefCountedInitialization.HandOffAndRelease(raiseAction, handOff: () => GetEngine().CombatMap.Combat.ExecuteCombatAction(raiseAction));
            }

            if (Unit.GetEnabled())
            {
                TacticalBattleUnitHexSprite unitHexSprite = new(null) { Holder = CreationHolder() };
                unitHexSprite.Initialize(Unit);
                unitHexSprite.SetDirection((PresentationRandom.Draw(6) + 1).TruncateToByte());
                int hexY3 = HexY;
                int hexX2 = HexX;
                _ = engine.CombatMap.PlaceHex(unitHexSprite, hexX2, hexY3, L: 0);
            }

            Dispose();
        }
    }

    // AoWTC.pas:4017
    public override void Activate()
    {
        base.Activate();
        if (SequenceIndex > -1)
        {
            GetEngine().CombatMap.FrameStarted += NewFrame;
        }

        _ = UnitGraphics.AddRef();
        _sequenceFrame = -1;
    }

    // AoWTC.pas:3966
    public override void Deactivate()
    {
        // The battle can be over before the corpse goes. Then nothing calls the corpse any more.
        FindEngine()?.CombatMapOrNull?.FrameStarted -= NewFrame;
        // Activate took the reference, and a second disposal has none to give back.
        if (Activated())
        {
            _ = UnitGraphics.Release();
        }

        base.Deactivate();
    }

    // AoWTC.pas:3978
    public void NewFrame(object? sender, EventArgs e)
    {
        ImageSequence sequence = GetEngine().GamePack.ImageSequences.ImageSequences[SequenceIndex];
        int totalSequenceFrames = sequence.TotalSequenceFrames;
        if (_sequenceFrame + 1 < totalSequenceFrames)
        {
            _sequenceFrame += 1;
        }
    }
}
