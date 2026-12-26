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
            MapCoordinate battleLocation = GetEngine().BattleLocation;
            PlayerStructure? structure = strategicMap.MapContainer.GetMapLevel(battleLocation.MapLevel).GetField(battleLocation.X, battleLocation.Y).FindNoneTransparentHexSprite<PlayerStructure>();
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
        int surfaceX = TacticalArithmetic.Subtract(pixelX, right: pixelXSurface, procedure: "THouse.Show");
        pixelXSurface = surfaceX;
        int surfaceY = TacticalArithmetic.Subtract(pixelY, right: pixelYSurface, procedure: "THouse.Show");
        pixelYSurface = surfaceY;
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
                        int sequenceY = TacticalArithmetic.Add(pixelYSurface, right: sequence.OffsetY, procedure: "THouse.Show");
                        int imageY = TacticalArithmetic.Add(sequenceY, right: 16, procedure: "THouse.Show");
                        int sequenceX = TacticalArithmetic.Add(pixelXSurface, right: sequence.OffsetX, procedure: "THouse.Show");
                        int imageX = TacticalArithmetic.Add(sequenceX, right: 16, procedure: "THouse.Show");
                        ImageDraw.Required(sequence.ImageLibrary, index: imageIndex).Show(imageX, imageY, lockedSurface);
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
            int sequenceIndex = TacticalArithmetic.Add(terrainOffset, right: _race, procedure: "THouse.Show");
            // The house resources of the game set all have image sequences.
            sequence = ((MapObject)this).Resource.ImageSequenceList!.GetImageSequence(sequenceIndex);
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
                                    int shiftedFrame = TacticalArithmetic.Add(hexX2, right: GetEngine().StrategicMap.Frame, procedure: "THouse.Show");
                                    int frameOffset = TacticalArithmetic.Add(shiftedFrame, right: hexY2 * 100, procedure: "THouse.Show");
                                    int sequenceY = TacticalArithmetic.Add(pixelYSurface, right: sequence.OffsetY, procedure: "THouse.Show");
                                    int flagY = TacticalArithmetic.Add(sequenceY, right: 16, procedure: "THouse.Show");
                                    int shiftedX = TacticalArithmetic.Add(pixelXSurface, right: 21, procedure: "THouse.Show");
                                    int flagX = TacticalArithmetic.Add(shiftedX, right: sequence.OffsetX, procedure: "THouse.Show");
                                    GetEngine().GamePack.FlagControl.ShowStructureFlag(flagX, flagY, frameOffset: frameOffset, flagId: (byte)_flagId, lockedSurface, showBase: false);
                                }
                            }

                            break;
                        default:
                            {
                                imageIndex = sequence.GetFrameIndex(GetEngine().CombatMap.Frame, offset: FrameFixtureInputs.AnimationOffset(this));
                                if (imageIndex != -1)
                                {
                                    int imageY = TacticalArithmetic.Add(pixelYSurface, right: sequence.OffsetY, procedure: "THouse.Show");
                                    int imageX = TacticalArithmetic.Add(pixelXSurface, right: sequence.OffsetX, procedure: "THouse.Show");
                                    ImageDraw.Required(sequence.ImageLibrary, index: imageIndex).Show(imageX, imageY, lockedSurface);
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
            int surfaceX = TacticalArithmetic.Subtract(pixelX, right: pixelXSurface, procedure: "THouse.ShowShadow");
            pixelXSurface = surfaceX;
            int surfaceY = TacticalArithmetic.Subtract(pixelY, right: pixelYSurface, procedure: "THouse.ShowShadow");
            pixelYSurface = surfaceY;
            // The house resources of the game set all have image sequences.
            ImageSequence? sequence = ((MapObject)this).Resource.ImageSequenceList!.GetImageSequence(_race + 60);
            if (sequence is not null)
            {
                do
                {
                    int imageIndex = sequence.GetFrameIndex(GetEngine().CombatMap.Frame, offset: FrameFixtureInputs.AnimationOffset(this));
                    if (imageIndex != -1)
                    {
                        int imageY = TacticalArithmetic.Add(pixelYSurface, right: sequence.OffsetY, procedure: "THouse.ShowShadow");
                        int imageX = TacticalArithmetic.Add(pixelXSurface, right: sequence.OffsetX, procedure: "THouse.ShowShadow");
                        ImageDraw.Required(sequence.ImageLibrary, index: imageIndex).Show(imageX, imageY, lockedSurface);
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
