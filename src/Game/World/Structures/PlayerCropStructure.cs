// Translated from Crops.pas.
using Aow.Engine.Nodes;
using Aow.Game.Draw;

using Aow.Game.Session;

using Aow.Game.World.Map;

using Aow.Game.World.Terrain;
using Aow.Rtl;

namespace Aow.Game.World.Structures;

// Income, ChangingCrops, IncomeSource
public class PlayerCropStructure : PlayerStructure
{

    public PlayerCropStructure(CustomNode? owner) : base(owner)
    {
        _changingCrops = false;
        _incomeSource = new PlayerStructureIncomeSource(null) { Holder = CreationHolder() };
        _incomeSource.Setup(this);
    }

    // Crops.pas:284
    public new const int ClassId = 131_918;

    public override PlayerCropStructureResource Resource => GetResource<PlayerCropStructureResource>();

    public int Income { get; private set; }

    private bool _changingCrops;
    private readonly PlayerStructureIncomeSource _incomeSource;

    // Crops.pas:278
    public override void Dispose()
    {
        base.Dispose();
        _incomeSource.Dispose();
    }

    // Crops.pas:528
    public override void NeighbourTerrainChanged(int hexNumber, in HexSpriteTerrainInfo info)
    {
        if (((HexSpriteMapStatuses.Editting | HexSpriteMapStatuses.Activated) & ~GetEngine().StrategicMap.Status) == HexSpriteMapStatuses.None && !_changingCrops)
        {
            UpdateCrops();
        }
    }

    // Crops.pas:534
    public override void Remove()
    {
        if (!EditMode)
        {
            SetCropCount(0);
        }

        base.Remove();
    }

    // Crops.pas:357
    public override void Activate()
    {
        base.Activate();
        sbyte playerNumber = (sbyte)PlayerIdExtensions.ToOriginal(Player);
        if (playerNumber != -1)
        {
            GetEngine().StrategicMap.Players.GetPlayers(playerNumber).RegisterIncomeSource(_incomeSource);
        }

        if (!EditMode)
        {
            LinkToCrops();
            UpdateCrops();
        }
    }

    // Crops.pas:372
    public override void Deactivate()
    {
        sbyte playerNumber = (sbyte)PlayerIdExtensions.ToOriginal(Player);
        if (playerNumber != -1)
        {
            GetEngine().StrategicMap.Players.GetPlayers(playerNumber).UnregisterIncomeSource(_incomeSource);
        }

        base.Deactivate();
    }

    // Crops.pas:560
    public override bool CanPlace(MapContainer mapContainer, int hexX, int hexY, int hexLevel)
    {
        bool result = base.CanPlace(mapContainer, hexX, hexY, hexLevel);
        if (result && !EditMode)
        {
            MapLevel mapLevel = mapContainer.GetMapLevel(hexLevel);
            int cropIndex = Resource.CropLocations.Count;
            int cropHexX = default;
            int cropHexY = default;
            while (result && cropIndex != 0)
            {
                cropIndex -= 1;
                HexGeometry.CenterHexNumberToHex(hexX, hexY, hexNumber: Resource.CropLocations[cropIndex], ref cropHexX, ref cropHexY);
                int neighbourHexX = cropHexX;
                int neighbourHexY = cropHexY;
                int hexNumber = 0;
                while (result && hexNumber != 7)
                {
                    if (neighbourHexX >= 0 && neighbourHexX < mapLevel.Width && neighbourHexY >= 0 && neighbourHexY < mapLevel.Height)
                    {
                        result = mapLevel.GetField(neighbourHexX, neighbourHexY).FindNoneTransparentHexSprite(typeof(PlayerCropStructure)) is null;
                    }

                    hexNumber += 1;
                    HexGeometry.CenterHexNumberToHex(cropHexX, cropHexY, hexNumber, ref neighbourHexX, ref neighbourHexY);
                }
            }
        }

        return result;
    }

    // Crops.pas:586
    public override bool PlaceHex(MapContainer mapContainer, int hexX, int hexY, int hexLevel)
    {
        bool result = base.PlaceHex(mapContainer, hexX, hexY, hexLevel);
        if (result)
        {
            if (!EditMode)
            {
                UpdateCrops();
            }
        }

        return result;
    }

    // Crops.pas:325
    public override void NewTurn(PlayerId player)
    {
        base.NewTurn(player);
        if (Player == player)
        {
            if (CropsEnabled())
            {
                RegrowCrops();
            }
        }
    }

    // Crops.pas:342
    public override void SetPlayer(PlayerId? player)
    {
        if (player != Player)
        {
            if (Player is not null)
            {
                GetEngine().StrategicMap.Players.GetPlayers(Player).UnregisterIncomeSource(_incomeSource);
            }

            base.SetPlayer(player);
            UpdateCrops();
            if (Player is not null)
            {
                GetEngine().StrategicMap.Players.GetPlayers(Player).RegisterIncomeSource(_incomeSource);
            }
        }
    }

    // Crops.pas:440
    public virtual bool CanPlaceCrop(MapField field)
    {
        bool result;
        if (!GetRazed())
        {
            ArmyHexSprite? armyHexSprite = field.GetArmyHexSprite();
            result = armyHexSprite is null || GetEngine().StrategicMap.Players.GetDiplomaticRelation(armyHexSprite.Army.Player, otherPlayer: Player) != DiplomaticRelation.War;
            if (result)
            {
                HexSprite? hexSprite = field.GetMaxLevelNoneTransparentHexSprite();
                result = hexSprite is null || hexSprite.Level < 26;
            }

            if (result)
            {
                // A field without a terrain yet takes no crop: the original reads -1 there while a map is torn
                // down (Crops.pas:440).
                return field.TryGetTerrain(out TerrainType terrain) && (terrain is (>= Map.TerrainType.Grass and <= Map.TerrainType.Steppe) or Map.TerrainType.Dirt || (terrain == Map.TerrainType.Wasteland && GetRace() == 11));
            }
        }
        else
        {
            return false;
        }

        return result;
    }

    // Crops.pas:320
    public virtual bool CropsEnabled() => !GetRazed() && !Building;

    // Crops.pas:314
    public virtual void RegrowCrops()
    {
        if (GetCropCount() < Resource.CropLocations.Count)
        {
            SetCropCount(GetCropCount() + 1);
        }
    }

    // Crops.pas:326
    public virtual void UpdateIncome()
    {
        if (!GetRazed() && !Building)
        {
            SetIncome(CountDomain.FitByte(checked(GetCropCount() * 2)));
        }
        else
        {
            SetIncome(0);
        }
    }

    // Crops.pas:401
    public virtual void UpdateCrops()
    {
        if (!EditMode && Status.Contains(MapObjectStatuses.Activated))
        {
            if (GetEngine().StrategicMap.Status.Contains(HexSpriteMapStatuses.Editting))
            {
                if (CropsEnabled())
                {
                    SetCropCount(Resource.CropLocations.Count);
                }
            }

            UpdateCropSettings();
            UpdateIncome();
        }
    }

    // Crops.pas:413
    public virtual int GetRace() => PlayerIdExtensions.ToOriginal(Player) > 0 ? GetEngine().StrategicMap.Players.GetPlayers(Player).PlayerRace : -1;

    // Crops.pas:339
    public virtual void CropsChanged() => UpdateIncome();

    // Crops.pas:290
    public virtual void CropTrampled(PlayerId? player)
    {
        if (player != Player && PlayerIdExtensions.ToOriginal(Player) > 0 && PlayerIdExtensions.ToOriginal(player) > 0)
        {
            StrategicMap strategicMap = GetEngine().StrategicMap;
            int raceIndex = strategicMap.Players.GetPlayers(Player).PlayerRace;
            int playerRelationValue = strategicMap.Races.GetRace(raceIndex).GetPlayerRelationValue(player);
            strategicMap.Races.GetRace(raceIndex).SetPlayerRelationValue(player, value: playerRelationValue - -5);
        }
    }

    // Crops.pas:302
    public void SetIncome(int income)
    {
        if (income != Income && Status.Contains(MapObjectStatuses.Activated))
        {
            Income = income;
            sbyte playerNumber = (sbyte)PlayerIdExtensions.ToOriginal(Player);
            if (playerNumber != -1)
            {
                GetEngine().StrategicMap.Players.GetPlayers(playerNumber).UpdateIncome();
            }
        }
    }

    // Crops.pas:382
    public void UpdateCropSettings()
    {
        int x = default;
        int y = default;
        MapLevel mapLevel = Owner.Owner;
        for (int i = Resource.CropLocations.Count - 1; i >= 0; i--)
        {
            HexGeometry.CenterHexNumberToHex(StoredHexX, StoredHexY, hexNumber: Resource.CropLocations[i], ref x, ref y);
            if (x >= 0 && mapLevel.Width > x && y >= 0 && mapLevel.Height > y)
            {
                Crop? crop = mapLevel.GetField(x, y).FindOwnedChild<Crop>(Crop.ClassId);
                crop?.UpdateSettings();
            }
        }
    }

    // Crops.pas:420
    public int GetCropCount()
    {
        if (Resource.CropLocationsOrNull is null)
        {
            return 0;
        }

        int x = default;
        int y = default;
        int result = 0;
        MapLevel mapLevel = Owner.Owner;
        for (int i = Resource.CropLocations.Count - 1; i >= 0; i--)
        {
            HexGeometry.CenterHexNumberToHex(StoredHexX, StoredHexY, hexNumber: Resource.CropLocations[i], ref x, ref y);
            if (x >= 0 && mapLevel.Width > x && y >= 0 && mapLevel.Height > y)
            {
                Crop? crop = mapLevel.GetField(x, y).FindChild<Crop>(Crop.ClassId);
                if (crop is not null)
                {
                    if (crop.CropOwner == this)
                    {
                        result += 1;
                    }
                }
            }
        }

        return result;
    }

    // Crops.pas:463
    public void SetCropCount(int cropCount)
    {
        if (Status.Contains(MapObjectStatuses.PlacedOnMap) && !_changingCrops)
        {
            _changingCrops = true;
            using HeldLock changingCrops = new("crop change", release: () => _changingCrops = false);
            MapLevel mapLevel = Owner.Owner;
            DelphiList<Crop> crops = [];
            List<ushort> locations = [];
            // A structure removed after its resource died has no crop locations
            // left to release. The resource clears the list in its disposal.
            if (Resource.CropLocationsOrNull is { } cropLocations)
            {
                // The copy takes the hex numbers. The word list default is 0 and this list is not stored.
                locations.AddRange(cropLocations);
            }
            int i = locations.Count - 1;
            int x = default;
            int y = default;
            Crop? crop;
            for (; i >= 0; i -= 1)
            {
                HexGeometry.CenterHexNumberToHex(StoredHexX, StoredHexY, hexNumber: locations[i], ref x, ref y);
                if (x >= 0 && x < mapLevel.Width && y >= 0 && y < mapLevel.Height)
                {
                    MapField field = mapLevel.GetField(x, y);
                    crop = field.FindOwnedChild<Crop>(Crop.ClassId);
                    if (crop is not null || !CanPlaceCrop(field))
                    {
                        if (crop is not null && crop.CropOwner == this)
                        {
                            _ = crops.Add(crop);
                        }

                        locations.RemoveAt(i);
                    }
                }
                else
                {
                    locations.RemoveAt(i);
                }
            }

            if (crops.Count < cropCount)
            {
                Crop.Resource? resource = Resource.Engine.GamePack.MapObjectResourceList.FindChild<Crop.Resource>(Crop.Resource.ClassId);
                if (resource is not null)
                {
                    while (crops.Count != cropCount && locations.Count != 0)
                    {
                        i = GetEngine().StrategicMap.Random(locations.Count);
                        HexGeometry.CenterHexNumberToHex(StoredHexX, StoredHexY, hexNumber: locations[i], ref x, ref y);
                        crop = resource.PlaceCrop(x.TruncateToSByte(), y.TruncateToSByte(), L: mapLevel.HexLevel.TruncateToSByte(), cropOwner: this);
                        if (crop is not null)
                        {
                            _ = crops.Add(crop);
                            crop.SetCropOwner(this);
                        }

                        locations.RemoveAt(i);
                    }
                }
            }
            else
            {
                if (crops.Count > cropCount)
                {
                    while (crops.Count != cropCount && crops.Count != 0)
                    {
                        i = GetEngine().StrategicMap.Random(crops.Count);
                        (crops[i] ?? throw new NullReferenceException()).Dispose();
                        crops.Delete(i);
                    }
                }
            }

            // The original clears the recursion guard only when the change works. Here a change that fails clears it
            // too, so the next one runs (deviations.md section 274).
            changingCrops.Dispose();
            CropsChanged();
        }
    }

    // Crops.pas:540
    public void LinkToCrops()
    {
        int x = default;
        int y = default;
        if (EditMode)
        {
            return;
        }

        MapLevel mapLevel = Owner.Owner;
        for (int i = Resource.CropLocations.Count - 1; i >= 0; i--)
        {
            HexGeometry.CenterHexNumberToHex(StoredHexX, StoredHexY, hexNumber: Resource.CropLocations[i], ref x, ref y);
            if (x >= 0 && mapLevel.Width > x && y >= 0 && mapLevel.Height > y)
            {
                Crop? crop = mapLevel.GetField(x, y).FindChild<Crop>(Crop.ClassId);
                crop?.SetCropOwner(this);
            }
        }
    }

    // Crops.pas:287
    public override int GetIncome() => Income;
}
