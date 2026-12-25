// Translated from CombatILTer.pas.
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.World.Map;

namespace Aow.Game.World.Terrain;

public class CombatImageLibraryTerrain(CustomNode? owner) : ImageLibraryTerrainMapObject(owner)
{

    // CombatILTer.pas:105
    public new const int ClassId = 2_228_534;

    private CombatImageLibraryTerrainShadow? _shadow;

    // CombatILTer.pas:99
    public override void Dispose()
    {
        TeardownSequence teardown = new();
        teardown.Step("shadow", step: DestroyShadow);
        teardown.Step("terrain", step: base.Dispose);
        teardown.Finish();
    }

    // CombatILTer.pas:151
    public override void Activate()
    {
        base.Activate();
        CreateShadow();
    }

    // CombatILTer.pas:157
    public override void Deactivate()
    {
        DestroyShadow();
        base.Deactivate();
    }

    // CombatILTer.pas:141
    public override void MakeVisible(VisibilityList visibilityList)
    {
        if (!Status.Contains(MapObjectStatuses.Visible))
        {
            base.MakeVisible(visibilityList);
            if (_shadow is not null)
            {
                _ = visibilityList.AddSortChild(sortValue: _shadow.GetShowPriority(), child: _shadow);
            }
        }
    }

    // CombatILTer.pas:163
    public override MapObjectResourceList GetResourceList(GameEngine engine) => engine.GamePack.CombatResources;

    // CombatILTer.pas:93
    public override bool CanPlaceOnHexSprite(HexSprite hexSprite) => base.CanPlaceOnHexSprite(hexSprite) || hexSprite is AbstractRoad;

    // CombatILTer.pas:108
    public virtual void ShowShadow(int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
    {
        HexGeometry.HexToPixel(StoredHexX, StoredHexY, out int pixelX, out int pixelY);
        int surfaceX = TacticalArithmetic.Subtract(pixelX, right: pixelXSurface, procedure: "TCombatILTerrain.ShowShadow");
        pixelXSurface = surfaceX;
        int surfaceY = TacticalArithmetic.Subtract(pixelY, right: pixelYSurface, procedure: "TCombatILTerrain.ShowShadow");
        pixelYSurface = surfaceY;
        Resource.ShowComplexImage(pixelXSurface, pixelYSurface, lockedSurface, index: 40, offset: (uint)(Owner.HexX + (Owner.HexY << 4)));
    }

    // CombatILTer.pas:87
    public int GetDefense() => GetResource<CombatImageLibraryTerrainResource>().Defense;

    // CombatILTer.pas:90
    public int BurnValue => GetResource<CombatImageLibraryTerrainResource>().BurnValue;

    // CombatILTer.pas:118
    public void DestroyShadow()
    {
        if (_shadow is not null)
        {
            try
            {
                if (Visible)
                {
                    // A visible terrain stands on the map that the engine runs.
                    _ = Resource.Engine.HexSpriteMap!.DynamicVisibleHexSprite.RemoveChild(_shadow);
                }

                _shadow.Dispose();
            }
            finally
            {
                _shadow = null;
            }
        }
    }

    // CombatILTer.pas:128
    public void CreateShadow()
    {
        // The combat terrain resources of the game set all have image sequences.
        if (Resource.ImageSequenceList!.GetImageSequence(40) is not null)
        {
            if (_shadow is not null)
            {
                DestroyShadow();
            }

            StrategicMap? strategicMap = FindEngine()?.StrategicMapOrNull;
            if (strategicMap is null || strategicMap.ShowUnitShadows)
            {
                _shadow = new CombatImageLibraryTerrainShadow(null)
                {
                    Holder = CreationHolder(),
                    Terrain = this
                };
            }
        }
    }
}
