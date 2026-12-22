#nullable disable warnings
// Translated from AoWE.pas.
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;

using Aow.Game.Draw;

using Aow.Game.Draw.Images;

using Aow.Game.Units;

using Aow.Game.World.Map;

using Aow.Game.World.Terrain;

using Aow.Rtl;

namespace Aow.Game.World.Structures;

// selection Sfx, description, scanner icon. . other recovered resource fields below
public class StructureResource : FixedImageLibraryTerrainMapObjectResource
{
    public StructureResource(CustomNode? owner) : base(owner)
    {
        SetLevel(26);
        ConnectRoads = true;
        TerrainBound = true;
        Description = new DelphiStringList();
        Defenders = new UnitIndexListCollection();
        RazeDefenderBudget = 50;
        Razeable = false;
    }

    public new const int ClassId = 131_915;

    public bool TerrainBound { get; protected init; }
    public bool ConnectRoads { get; protected init; }
    public byte FlagType { get; private set; }

    public string SelectSfx { get; private set; } = "";

    private bool _selectSfxLooped;

    public DelphiStringCollection Description { get; }

    public int ScannerIcon { get; private set; }

    public bool Razeable { get; protected init; }
    public bool CastsShadow { get; protected init; }
    public int RebuildGold { get; protected init; }
    public int RebuildDays { get; protected init; }
    public UnitIndexListCollection Defenders { get; }
    public int RazeDefenderBudget { get; protected init; }

    // Structur.PAS:1904
    public override void Dispose()
    {
        Defenders?.Dispose();
        base.Dispose();
    }

    // Structur.PAS:1929
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        _selectSfxLooped = persister.Boolean("SelectSfxLooped", value: _selectSfxLooped);
        // The original leaves the sound out under text only, which the translate stream's mode holds.
        if (!persister.Translating())
        {
            SelectSfx = persister.String("SelectSfx", value: SelectSfx);
        }

        persister.Lines(name: "Description", lines: Description);
        ScannerIcon = persister.Int32("ScannerIcon", value: ScannerIcon);
        persister.UnitIndexListCollection(name: "Defenders", collection: Defenders);
        // The translate stream's mode holds read, so the original calculates the index there too.
        if (persister.Loading || persister.Translating())
        {
            CalculatePadIndex();
        }
    }

    // Structur.PAS:1917
    public override int ResourceUserClassId() => Structure.ClassId;

    // Structur.PAS:1940
    public virtual void Show(int X, int Y, in LockedSurface lockedSurface, Structure structure)
    {
        // An image index below 0 is in front of the list (docs/specs/deviations.md section 56).
        if (structure.ImageIndex < 0)
        {
            return;
        }

        if (structure.GetSelected() && (GetEngine().StrategicMap.Frame & 0b0110) == 0b0110)
        {
            int index = structure.ImageIndex;
            int offset = structure.Owner.HexX + (structure.Owner.HexY * 16);
            if (ImageSequenceList is not null)
            {
                ImageSequence? sequence = ImageSequenceList.List[index];
                while (sequence is not null)
                {
                    int frameIndex = sequence.GetFrameIndex(GetEngine().StrategicMap.Frame, offset);
                    if (frameIndex != -1)
                    {
                        LibraryImage frameImage = ImageDraw.Required(sequence.ImageLibrary, index: frameIndex);
                        if (frameImage.ShowInfo.ShowMode == ShowMode.Opaque)
                        {
                            frameImage.ShowTransparent(X + sequence.OffsetX, Y + sequence.OffsetY, lockedSurface);
                        }
                        else
                        {
                            frameImage.Show(X + sequence.OffsetX, Y + sequence.OffsetY, lockedSurface);
                        }
                    }

                    sequence = sequence.Next;
                }
            }
            else
            {
                ImageDraw.Required(ImageLibrary, index: index).ShowTransparent(X + ImageOffsetX, Y + ImageOffsetY, lockedSurface);
            }
        }
        else
        {
            if (ImageSequenceList is null)
            {
                ImageDraw.Required(ImageLibrary, index: structure.ImageIndex).Show(X, Y, lockedSurface);
            }
            else
            {
                ShowComplexImage(X, Y, lockedSurface, index: structure.ImageIndex, offset: (uint)(structure.Owner.HexX + (structure.Owner.HexY * 16)));
            }
        }
    }

    // Structur.PAS:1920
    public void CalculatePadIndex()
    {
        FlagType = 0;
        for (int i = 0, last = TerrainList.Count - 1; i <= last; i++)
        {
            if (TerrainList.Terrain[i].Value is not null)
            {
                FlagType = (byte)(FlagType + 1);
            }
        }
    }

    // Structur.PAS:1914
    public override string ResourceEditName() => "";

}
