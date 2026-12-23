// Translated from House.pas.
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;

using Aow.Game.Host;
using Aow.Game.World.Map;
using Aow.Game.World.Structures;

namespace Aow.Game.World.Terrain;

public class House(CustomNode? owner) : CombatStructure(owner)
{
    public new const int ClassId = 2_229_522;

    private int _race;
    private int _flagId;

    // House.pas:45
    public override void Activate()
    {
        base.Activate();
        if (!GetEngine().CombatMap.Status.Contains(HexSpriteMapStatuses.Editting))
        {
            StrategicMap strategicMap = GetEngine().StrategicMap;
            PlayerStructure? structure = strategicMap.MapContainer.GetMapLevel(CombatPlacement.CombatLLocation).GetField(CombatPlacement.CombatXLocation, CombatPlacement.CombatYLocation).FindNoneTransparentHexSprite<PlayerStructure>();
            if (structure is not null)
            {
                _race = structure is City city ? city.Race : 0;

                _flagId = structure.Player is null ? -1 : strategicMap.Players.GetPlayers(structure.Player).PlayerRace;

                if (_flagId == -1)
                {
                    _flagId = 32;
                }
            }
        }
    }

    public override void Show(int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
    {
        HexGeometry.HexToPixel(Owner.HexX, Owner.HexY, out int pixelX, out int pixelY);
        int difference = TacticalArithmetic.Subtract(pixelX, right: pixelXSurface, procedure: "THouse.Show");
        pixelXSurface = difference;
        int difference2 = TacticalArithmetic.Subtract(pixelY, right: pixelYSurface, procedure: "THouse.Show");
        pixelYSurface = difference2;
        ImageSequence? sequence;
        int imageIndex;
        int terrainOffset;
        if (HitPoints == 0)
        {
            sequence = GetEngine().GamePack.ImageSequences.GetImageSequence(50);
            int hexY = HexY;
            int hexX = HexX;
            terrainOffset = GetEngine().CombatMap.MapContainer.GetMapLevel(0).GetField(hexX, hexY).TerrainNumber switch
            {
                3 => 1,
                5 or 7 or 12 => 2,
                _ => 0,
            };
            if (sequence is not null)
            {
                do
                {
                    int product = TacticalArithmetic.Multiply(terrainOffset, right: 3, procedure: "THouse.Show");
                    int sum = TacticalArithmetic.Add(FrameFixtureInputs.PhaseModulo(this, divisor: 3), right: product, procedure: "THouse.Show");
                    imageIndex = sequence.GetUnloopedFrameIndex(sum);
                    if (imageIndex != -1)
                    {
                        int sum4 = TacticalArithmetic.Add(pixelYSurface, right: sequence.OffsetY, procedure: "THouse.Show");
                        int sum5 = TacticalArithmetic.Add(sum4, right: 16, procedure: "THouse.Show");
                        int sum2 = TacticalArithmetic.Add(pixelXSurface, right: sequence.OffsetX, procedure: "THouse.Show");
                        int sum3 = TacticalArithmetic.Add(sum2, right: 16, procedure: "THouse.Show");
                        ImageDraw.Required(sequence.ImageLibrary, index: imageIndex).Show(sum3, sum5, lockedSurface);
                    }

                    sequence = sequence.Next;
                }
                while (sequence is not null);
            }
        }
        else
        {
            int hexY = HexY;
            int hexX = HexX;
            terrainOffset = GetEngine().CombatMap.MapContainer.GetMapLevel(0).GetField(hexX, hexY).TerrainNumber switch
            {
                3 => 20,
                5 or 7 or 12 => 40,
                _ => 0,
            };
            int sum6 = TacticalArithmetic.Add(terrainOffset, right: _race, procedure: "THouse.Show");
            // The house resources of the game set all have image sequences.
            sequence = ((MapObject)this).Resource.ImageSequenceList!.GetImageSequence(sum6);
            if (sequence is not null)
            {
                do
                {
                    switch (sequence.Layer)
                    {
                        case 7:
                            imageIndex = sequence.GetFrameIndex(GetEngine().CombatMap.Frame, offset: FrameFixtureInputs.AnimationOffset(this));
                            if (imageIndex != -1)
                            {
                                if (!GetEngine().CombatMap.Status.Contains(HexSpriteMapStatuses.Editting))
                                {
                                    int hexX2 = HexX;
                                    int hexY2 = HexY;
                                    int sum11 = TacticalArithmetic.Add(hexX2, right: GetEngine().StrategicMap.Frame, procedure: "THouse.Show");
                                    int sum12 = TacticalArithmetic.Add(sum11, right: hexY2 * 100, procedure: "THouse.Show");
                                    int sum9 = TacticalArithmetic.Add(pixelYSurface, right: sequence.OffsetY, procedure: "THouse.Show");
                                    int sum10 = TacticalArithmetic.Add(sum9, right: 16, procedure: "THouse.Show");
                                    int sum7 = TacticalArithmetic.Add(pixelXSurface, right: 21, procedure: "THouse.Show");
                                    int sum8 = TacticalArithmetic.Add(sum7, right: sequence.OffsetX, procedure: "THouse.Show");
                                    GetEngine().GamePack.FlagControl.ShowStructureFlag(sum8, sum10, frameOffset: sum12, flagId: (byte)_flagId, lockedSurface, showBase: false);
                                }
                            }

                            break;
                        default:
                            {
                                imageIndex = sequence.GetFrameIndex(GetEngine().CombatMap.Frame, offset: FrameFixtureInputs.AnimationOffset(this));
                                if (imageIndex != -1)
                                {
                                    int sum14 = TacticalArithmetic.Add(pixelYSurface, right: sequence.OffsetY, procedure: "THouse.Show");
                                    int sum13 = TacticalArithmetic.Add(pixelXSurface, right: sequence.OffsetX, procedure: "THouse.Show");
                                    ImageDraw.Required(sequence.ImageLibrary, index: imageIndex).Show(sum13, sum14, lockedSurface);
                                }
                            }

                            break;
                    }

                    sequence = sequence.Next;
                }
                while (sequence is not null);
            }
        }
    }

    public override void ShowShadow(int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
    {
        if (HitPoints > 0)
        {
            HexGeometry.HexToPixel(Owner.HexX, Owner.HexY, out int pixelX, out int pixelY);
            int difference3 = TacticalArithmetic.Subtract(pixelX, right: pixelXSurface, procedure: "THouse.ShowShadow");
            pixelXSurface = difference3;
            int difference4 = TacticalArithmetic.Subtract(pixelY, right: pixelYSurface, procedure: "THouse.ShowShadow");
            pixelYSurface = difference4;
            // The house resources of the game set all have image sequences.
            ImageSequence? sequence = ((MapObject)this).Resource.ImageSequenceList!.GetImageSequence(_race + 60);
            if (sequence is not null)
            {
                do
                {
                    int imageIndex = sequence.GetFrameIndex(GetEngine().CombatMap.Frame, offset: FrameFixtureInputs.AnimationOffset(this));
                    if (imageIndex != -1)
                    {
                        int sum16 = TacticalArithmetic.Add(pixelYSurface, right: sequence.OffsetY, procedure: "THouse.ShowShadow");
                        int sum15 = TacticalArithmetic.Add(pixelXSurface, right: sequence.OffsetX, procedure: "THouse.ShowShadow");
                        ImageDraw.Required(sequence.ImageLibrary, index: imageIndex).Show(sum15, sum16, lockedSurface);
                    }

                    sequence = sequence.Next;
                }
                while (sequence is not null);
            }
        }
    }

    public new class Resource(CustomNode? owner) : CombatStructureResource(owner)
    {

        // House.pas:145
        public new const int ClassId = 2_229_523;

        // House.pas:151
        public override int ResourceUserClassId() => House.ClassId;

        // House.pas:148
        public override string ResourceEditName() => "Combat House";

    }
}
