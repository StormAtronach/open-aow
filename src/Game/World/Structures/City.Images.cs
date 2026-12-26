using Aow.Game.Draw.Images;
using Aow.Game.Host;
using Aow.Game.Session;
using Aow.Game.World.Map;

namespace Aow.Game.World.Structures;

public partial class City
{
    public override void Activate()
    {
        RegisterEnchantments();
        base.Activate();
        UpdateVisibleForSeatedPlayer();
        Production.Activate();
        StrategicMap? map = GetEngine().StrategicMap;
        if (Player is not null)
        {
            _ = map.Players.GetPlayers(Player).ProductionControls.Add(Production);
            if (HeadlessHooks.LoadProbe is { } activateProbe)
            {
                activateProbe($"city-activate day={map.Day} city={HexX},{HexY},{HexLevel} player={PlayerIdExtensions.ToOriginal(Player)}");
            }
        }

        if (map.Status.Contains(HexSpriteMapStatuses.Editting) && map.Day == 0)
        {
            SetUpgradeLevel(UpgradeLevel);
        }

        UpdateImages();
    }

    // City.pas:1944 reads FWallType again through PChar(Self)[$4C].
    public void UpdateImages()
    {
        MapField? field = Owner;
        int terrainNumber = field.TerrainNumber;
        int offset = terrainNumber switch { 3 => 20, 5 or (>= 7 and <= 9) or 12 or 13 => 40, _ => 0 };
        // The image file of a city holds sequences.
        CustomImageLibrary? imageLibrary = Resource.ImageSequenceList!.ImageSequences[0].ImageLibraryOrNull;
        if (!GetRazed())
        {
            if (Race >= 0)
            {
                RaceResource? raceResource = GetEngine().GamePack.RaceResources.GetRaceResource(Race);
                int citySize = GetResource<Resource>().Size;
                if (raceResource is not null)
                {
                    CityImage = raceResource.GetCityImage(citySize, terrainNumber, mapLevel: field.HexLevel);
                }

                // City.pas:1895 probes the preferred slot and draws slot 0 only when that probe is empty.
                CityImage ??= imageLibrary?.GetSafe(offset);
                CityImage ??= ImageDraw.Optional(imageLibrary, index: 0);
            }
            else
            {
                int index = offset + 1;
                CityImage = imageLibrary?.GetSafe(index);
                CityImage ??= ImageDraw.Optional(imageLibrary, index: 1);
            }
            if (WallType is not 0 and not 3)
            {
                int index = (WallType << 1) + offset;
                if (imageLibrary?.GetSafe(index) is null)
                {
                    index = WallType << 1;
                }

                WallFrontImage = ImageDraw.Optional(imageLibrary, index: index);
                WallBackImage = ImageDraw.Optional(imageLibrary, index: index + 1);
            }
            else
            {
                WallBackImage = null;
                WallFrontImage = null;
            }
        }
        else
        {
            CityImage = null;
            WallBackImage = null;
            WallFrontImage = null;
        }
        UpdateFlagId();
    }
}
