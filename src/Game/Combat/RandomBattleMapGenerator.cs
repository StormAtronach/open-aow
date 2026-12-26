// Translated from AoWTC.pas.

using Aow.Engine.Nodes;
using Aow.Formats;
using Aow.Game.Draw;
using Aow.Game.Magic;
using Aow.Game.Saves;
using Aow.Game.UI.Dialogs;
using Aow.Game.Units;
using Aow.Game.World;
using Aow.Game.World.Hexes;
using Aow.Game.World.Map;
using Aow.Game.World.Structures;
using Aow.Rtl;

namespace Aow.Game.Combat;

// FItems. FRandomTerrain. neighbor weights. terrain weights. terrain-tag weights. terrain
// samples. tag samples. resource lists. FHomePosition
public sealed class RandomBattleMapGenerator : IDisposable
{
    public ItemList? Items { get; private set; }

    // calls GetItem
    private bool _randomTerrain;
    private readonly int[] _neighborWeights = new int[20];
    private readonly int[] _terrainWeights = new int[305];
    private readonly int[] _tagWeights = new int[308];
    private readonly sbyte[] _terrain = new sbyte[7];
    private readonly sbyte[] _tags = new sbyte[7];
    private readonly List<MapObjectResource>[] _resources = new List<MapObjectResource>[286];
    // original allocates one extra list
    private int _homePosition;

    // AoWTC.pas:4149
    public void Dispose()
    {
        for (int i = 0; i <= 285; i++)
        {
            _resources[i].Clear();
        }
    }

    // AoWTC.pas:4137
    public RandomBattleMapGenerator(EngineObject creator)
    {
        Creator = creator;
        for (int i = 0; i <= 285; i++)
        {
            List<MapObjectResource> list = [];
            _resources[i] = list;
        }

        GamePack gamePack = Creator.GetEngine().GamePack;
        foreach (CatalogSlot<MapObjectResource> resourceRow in CatalogSequence.Forward<MapObjectResource>(gamePack.CombatResources))
        {
            if (resourceRow.Entry is CombatTerrain.Resource combatTerrain)
            {
                _resources[((sbyte)combatTerrain.TerrainType * 19) + combatTerrain.DecorationType].Add(combatTerrain);
            }
        }

        InitializeTables();
    }

    // The node that created this generator. It and the nodes it creates reach the engine through it.
    public EngineObject Creator { get; }

    // The city screen, the production screen and the presentation test build the preview here.
    public CombatMap? BuildGuardedPreview(int hexX, int hexY, int hexLevel)
    {
        CombatMap? preview = null;
        PresentationSeedGuard.ProtectGameSeed(Creator.FindEngine(), picture: () => preview = RandomMap(null, x: hexX, y: hexY, mapLevel: hexLevel));
        return preview;
    }

    // AoWTC.pas:4156
    public CombatMap? RandomMap(TacticalBattle? combat, int x, int y, int mapLevel)
    {
        byte[]? terrainBuffer = [];
        int j = default;
        int k = default;
        byte[] shapeBuffer = [];
        Span<int> weights = stackalloc int[20];
        bool Blocked(int x, int y, int first, int last)
        {
            int hexX = default;
            int hexY = default;
            bool result = false;
            for (int checkIndex = first; checkIndex <= last; checkIndex++)
            {
                HexGeometry.CenterHexNumberToHex(x, y, hexNumber: ClusterCheckBox[checkIndex], ref hexX, ref hexY);
                int kind = terrainBuffer[(hexY * 65) + hexX];
                result = result || kind is 1 or 2 or 3 or 5 or 6 or 7 or 11 or 14 or 15 or 16 or 17 or 18 or 252 or 253 or 254;
            }

            return result;
        }

        Items = null;
        bool isSiteCombat = combat is not null && combat.ExplorationSite == 1;

        bool isTerrainRandom = combat is null || !(isSiteCombat || combat.ExplorationSite == 2);

        _randomTerrain = isTerrainRandom;
        CombatPlacement.CombatXLocation = x;
        CombatPlacement.CombatYLocation = y;
        CombatPlacement.CombatLLocation = mapLevel;
        int rowSeed = TacticalArithmetic.Multiply(y, right: 128, procedure: "TRndTacHsm.RandomMap");
        int mapSeed = TacticalArithmetic.Add(rowSeed, right: x, procedure: "TRndTacHsm.RandomMap");
        int levelSeed = TacticalArithmetic.Multiply(mapLevel, right: 16_384, procedure: "TRndTacHsm.RandomMap");
        int positionSeed = TacticalArithmetic.Add(mapSeed, right: levelSeed, procedure: "TRndTacHsm.RandomMap");
        int seed = TacticalArithmetic.Add(positionSeed, right: Creator.GetEngine().StrategicMap.InitialRandomSeed, procedure: "TRndTacHsm.RandomMap");
        DelphiRandomGenerator generator = Creator.GetEngine().Random;
        generator.Seed = seed;
        int i = 0;
        for (; i <= 6; i += 1)
        {
            HexGeometry.CenterHexNumberToHex(x, y, hexNumber: i, ref j, ref k);
            StrategicMap strategicMap = Creator.GetEngine().StrategicMap;
            MapField mapField = strategicMap.MapContainer.MapLevels[mapLevel].Field[j, k];
            _terrain[i] = mapField.TerrainNumber;
            int combatTerrainTag = strategicMap.MapContainer.MapLevels[mapLevel].Field[j, k].GetCombatTerrainTag();
            _tags[i] = (sbyte)combatTerrainTag;
        }

        if (_terrain[0] is 0 or 9 or 10)
        {
            i = 1;
            for (; i <= 6; i += 1)
            {
                _terrain[i] = _terrain[0];
            }
        }
        else
        {
            i = 1;
            for (; i <= 6; i += 1)
            {
                // Issue 548 (docs/specs/deviations.md section 46): a neighbour with no terrain takes the
                // battle field's terrain before the weights and the resources are read.
                if (_terrain[i] is -1 or 0 or 15 or 10 or 9)
                {
                    _terrain[i] = _terrain[0];
                }
            }
        }

        string fileName = "TCMaps\\";
        StrategicMap engineStrategicMap = Creator.GetEngine().StrategicMap;
        Structure? structure = engineStrategicMap.MapContainer.MapLevels[mapLevel].Field[x, y].FindNoneTransparentHexSprite<Structure>();
        HexBridge? bridge = null;
        if (structure is null)
        {
            bridge = engineStrategicMap.MapContainer.MapLevels[mapLevel].Field[x, y].FindNoneTransparentHexSprite<HexBridge>();
        }

        if (structure is not null)
        {
            // The kind names the map (Structure.Views.cs) and reports what the map takes from the combat.
            CombatMapSite site = new(isSiteCombat, randomTerrain: isTerrainRandom, (direction, kind) =>
            {
                HexGeometry.CenterHexNumberToHex(x, y, hexNumber: direction, ref j, ref k);
                return Creator.GetEngine().StrategicMap.MapContainer.MapLevels[mapLevel].Field[j, k].FindNoneTransparentHexSprite(kind) is not null;
            });
            fileName += structure.CombatMapName(site);
            isTerrainRandom = site.RandomTerrain;
            // Only an exploration site has combat items. The previews without a battle show cities and production places.
            if (site.TakesCombatItems)
            {
                Items = combat!.Items;
            }

            for (int direction = 1; direction <= 6; direction++)
            {
                if ((site.FixedTags & (1 << direction)) != 0)
                {
                    _tags[direction] = 127;
                }
            }

            _tags[0] = 127;
        }
        else if (bridge is not null)
        {
            isTerrainRandom = false;
            _randomTerrain = false;
            fileName += "Br";
            fileName += _terrain[0] switch
            {
                10 => "UW",
                6 => "Ic",
                9 => "La",
                13 => "UI",
                _ => "Wa",
            };
            fileName += bridge.Direction switch
            {
                1 => "A000",
                2 => "B000",
                _ => "C000",
            };
            _tags[0] = 127;
        }

        if (_tags[0] != 127)
        {
            fileName += "Blank000";
        }

        fileName += ".HSM";
        FileLogRecord? previousFailure = FileBoundary.LastFailure;
        string fullName = FileBoundary.ReadName(Creator.GetEngine().StartupDirectory + fileName);
        if (combat is null)
        {
            if (Creator.GetEngine().LoadHsmMap(fullName, edit: false, progress: null, profile: GameProfile.TacticalMap) is null)
            {
                FileDialogWindow.PresentRecordedFailure(fullName, previousFailure: previousFailure);
                return null;
            }
        }
        else if (!Creator.GetEngine().StrategicMap.InitializeCombatMap(combat, fileName))
        {
            return null;
        }

        CombatMap combatMap = Creator.GetEngine().CombatMap;
        combatMap.SetCombat(combat);
        combatMap.SetExplorationEnabled(isSiteCombat);
        Creator.GetEngine().CombatMap.SetFogEnabled(false);
        if (combat is not null)
        {
            PlaceCombatUnits();
        }

        using HeldLock? mapChangedLock = isTerrainRandom ? Creator.GetEngine().CombatMap.LockMapChangedEvent() : null;
        if (isTerrainRandom)
        {
            shapeBuffer = new byte[3_770];
            terrainBuffer = new byte[3_770];
            int hexX = default;
            byte shape;
            for (int row = 6; row <= 52; row++)
            {
                for (int column = 6; column <= 58; column++)
                {
                    int shapeIndex = TacticalArithmetic.Add(row * 65, right: column, procedure: "TRndTacHsm.RandomMap");
                    shape = MapShape[shapeIndex];
                    switch (shape)
                    {
                        case 14:
                            shape = generator.Next(100) < 50 ? (byte)1 : (byte)2;

                            break;
                        case 15:
                            shape = generator.Next(100) < 50 ? (byte)1 : (byte)3;

                            break;
                        case 16:
                            shape = generator.Next(100) < 50 ? (byte)1 : (byte)4;

                            break;
                        case 17:
                            shape = generator.Next(100) < 50 ? (byte)1 : (byte)5;

                            break;
                        case 18:
                            shape = generator.Next(100) < 50 ? (byte)1 : (byte)6;

                            break;
                        case 19:
                            shape = generator.Next(100) < 50 ? (byte)1 : (byte)7;

                            break;
                        case 11:
                            shape = generator.Next(100) < 50 ? (byte)2 : (byte)3;

                            break;
                        case 9:
                            shape = generator.Next(100) < 50 ? (byte)3 : (byte)4;

                            break;
                        case 13:
                            shape = generator.Next(100) < 50 ? (byte)5 : (byte)4;

                            break;
                        case 12:
                            shape = generator.Next(100) < 50 ? (byte)5 : (byte)6;

                            break;
                        case 8:
                            shape = generator.Next(100) < 50 ? (byte)7 : (byte)6;

                            break;
                        case 10:
                            shape = generator.Next(100) < 50 ? (byte)2 : (byte)7;

                            break;
                        default:
                            break;
                    }

                    if (Creator.GetEngine().CombatMap.MapContainer.MapLevels[0].Field[column, row].GetDecorationType() == 9)
                    {
                        j = shape switch
                        {
                            1 => 0,
                            2 => 1,
                            3 => 2,
                            4 => 3,
                            5 => 4,
                            6 => 5,
                            7 => 6,
                            _ => -1,
                        };
                        if (j > -1)
                        {
                            HexGeometry.CenterHexNumberToHex(x, y, hexNumber: j, ref k, ref hexX);
                            if (Creator.GetEngine().StrategicMap.MapContainer.MapLevels[mapLevel].Field[k, hexX].FindOwnedChild(World.Terrain.Crop.ClassId) is null)
                            {
                                Creator.GetEngine().CombatMap.ClearTerrain(column, row, L: 0, radius: 0, terrainType: -1);
                            }
                        }
                    }

                    int cellIndex = TacticalArithmetic.Add(row * 65, right: column, procedure: "TRndTacHsm.RandomMap");
                    shapeBuffer[cellIndex] = shape;
                }
            }

            StrategicMap mapContainerStrategicMap = Creator.GetEngine().StrategicMap;
            if (mapContainerStrategicMap.MapContainer.MapLevels[mapLevel].Field[x, y].OverlayType == OverlayType.Road)
            {
                i = 0;
                for (; i <= 6; i += 1)
                {
                    HexGeometry.CenterHexNumberToHex(x, y, hexNumber: i, ref j, ref k);
                    MapField roadField = mapContainerStrategicMap.MapContainer.MapLevels[mapLevel].Field[j, k];
                    weights[i] = roadField.OverlayType.ToOriginal();
                }

                for (int row = 6; row <= 52; row++)
                {
                    for (int column = 6; column <= 58; column++)
                    {
                        int roadIndex = TacticalArithmetic.Add(row * 65, right: column, procedure: "TRndTacHsm.RandomMap");
                        shape = MapRoads[roadIndex];
                        switch (shape)
                        {
                            case 21:
                                shape = generator.Next(100) < 50 ? (byte)0 : (byte)2;

                                break;
                            case 22:
                                shape = generator.Next(100) < 50 ? (byte)0 : (byte)3;

                                break;
                            case 23:
                                shape = generator.Next(100) < 50 ? (byte)0 : (byte)4;

                                break;
                            case 24:
                                shape = generator.Next(100) < 50 ? (byte)0 : (byte)5;

                                break;
                            case 25:
                                shape = generator.Next(100) < 50 ? (byte)0 : (byte)6;

                                break;
                            case 26:
                                shape = generator.Next(100) < 50 ? (byte)0 : (byte)7;

                                break;
                            default:
                                break;
                        }

                        if (shape is >= 1 and <= 7)
                        {
                            int tagIndex = TacticalArithmetic.Subtract(shape, right: 1, procedure: "TRndTacHsm.RandomMap");
                            int weightIndex = TacticalArithmetic.Subtract(shape, right: 1, procedure: "TRndTacHsm.RandomMap");
                            if (_tags[tagIndex] != 127 && weights[weightIndex] == 4)
                            {
                                _ = Creator.GetEngine().GamePack.CombatRoads.Place(Creator.GetEngine().CombatMap.MapContainer, column.TruncateToSByte(), row.TruncateToSByte(), L: 0, terrainType: 1);
                                int cellIndex = TacticalArithmetic.Add(row * 65, right: column, procedure: "TRndTacHsm.RandomMap");
                                terrainBuffer[cellIndex] = 251;
                            }
                        }
                    }
                }
            }

            for (int row = 6; row <= 52; row++)
            {
                int terrainType;
                int tag;
                bool hasUnit;
                for (int column = 3; column <= 29; column++)
                {
                    int cellIndex = TacticalArithmetic.Add(row * 65, right: column * 2, procedure: "TRndTacHsm.RandomMap");
                    i = shapeBuffer[cellIndex];
                    if (i > 0)
                    {
                        int neighborIndex = TacticalArithmetic.Subtract(i, right: 1, procedure: "TRndTacHsm.RandomMap");
                        int roadCellIndex = TacticalArithmetic.Add(row * 65, right: column * 2, procedure: "TRndTacHsm.RandomMap");
                        if (_tags[neighborIndex] == 127 || terrainBuffer[roadCellIndex] == 251)
                        {
                            i = 0;
                        }
                    }

                    // A sample that is still below 0 is a battle field with no terrain. Skip the weight read.
                    if (i > 0)
                    {
                        int terrainIndex = TacticalArithmetic.Subtract(i, right: 1, procedure: "TRndTacHsm.RandomMap");
                        terrainType = _terrain[terrainIndex];
                        int tagIndex = TacticalArithmetic.Subtract(i, right: 1, procedure: "TRndTacHsm.RandomMap");
                        tag = _tags[tagIndex];
                        if (terrainType < 0)
                        {
                            continue;
                        }

                        i = 0;
                        for (; i <= 18; i += 1)
                        {
                            int terrainRow = TacticalArithmetic.Multiply(terrainType, right: 19, procedure: "TRndTacHsm.RandomMap");
                            int terrainWeightIndex = TacticalArithmetic.Add(terrainRow, right: i, procedure: "TRndTacHsm.RandomMap");
                            weights[i] = _terrainWeights[terrainWeightIndex];
                            if (tag < 14)
                            {
                                int tagRow = TacticalArithmetic.Multiply(tag, right: 19, procedure: "TRndTacHsm.RandomMap");
                                int tagWeightIndex = TacticalArithmetic.Add(tagRow, right: i, procedure: "TRndTacHsm.RandomMap");
                                TacticalArithmetic.AddTo(ref weights[i], amount: _tagWeights[tagWeightIndex], procedure: "TRndTacHsm.RandomMap");
                            }
                        }

                        i = 0;
                        for (; i <= 2; i += 1)
                        {
                            HexGeometry.CenterHexNumberToHex(column * 2, row, hexNumber: ClusterCheckBox[i], ref j, ref k);
                            int neighborCellIndex = TacticalArithmetic.Add(k * 65, right: j, procedure: "TRndTacHsm.RandomMap");
                            tag = terrainBuffer[neighborCellIndex];
                            if (tag <= 19)
                            {
                                TacticalArithmetic.AddTo(ref weights[tag], amount: _neighborWeights[tag], procedure: "TRndTacHsm.RandomMap");
                            }

                            switch (tag)
                            {
                                case >= 1 and <= 3:
                                    TacticalArithmetic.AddTo(ref weights[5], amount: 10, procedure: "TRndTacHsm.RandomMap");
                                    TacticalArithmetic.AddTo(ref weights[10], amount: 10, procedure: "TRndTacHsm.RandomMap");
                                    TacticalArithmetic.AddTo(ref weights[4], amount: 10, procedure: "TRndTacHsm.RandomMap");
                                    break;
                                case 14:
                                case 16:
                                    TacticalArithmetic.AddTo(ref weights[11], amount: _neighborWeights[11], procedure: "TRndTacHsm.RandomMap");
                                    break;
                                default:
                                    break;
                            }
                        }

                        hasUnit = Creator.GetEngine().CombatMap.MapContainer.MapLevels[0].Field[column * 2, row].FindChild(TacticalBattleUnitHexSprite.ClassId) is not null;
                        if (hasUnit || Blocked(column * 2, row, first: 0, last: 2))
                        {
                            if ((hasUnit || Blocked(column * 2, row, first: 4, last: 8)) && (hasUnit || Blocked(column * 2, row, first: 9, last: 17)))
                            {
                                weights[1] = 0;
                                weights[2] = 0;
                                weights[3] = 0;
                                weights[5] = 0;
                                weights[6] = 0;
                                weights[7] = 0;
                                weights[11] = 0;
                                weights[14] = 0;
                                weights[15] = 0;
                                weights[16] = 0;
                                weights[17] = 0;
                                weights[18] = 0;
                            }
                        }
                        else
                        {
                            if ((hasUnit || Blocked(column * 2, row, first: 4, last: 8)) && (hasUnit || Blocked(column * 2, row, first: 9, last: 17)))
                            {
                                weights[14] = 0;
                                weights[15] = 0;
                                weights[16] = 0;
                            }
                        }

                        j = 0;
                        i = 0;
                        for (; i <= 18; i += 1)
                        {
                            TacticalArithmetic.AddTo(ref j, amount: weights[i], procedure: "TRndTacHsm.RandomMap");
                        }

                        int roll = TacticalArithmetic.Subtract(generator.Next(j), right: weights[0], procedure: "TRndTacHsm.RandomMap");
                        tag = roll;
                        j = 0;
                        while (tag > 0 && j < 18)
                        {
                            TacticalArithmetic.AddTo(ref j, amount: 1, procedure: "TRndTacHsm.RandomMap");
                            TacticalArithmetic.SubtractFrom(ref tag, amount: weights[j], procedure: "TRndTacHsm.RandomMap");
                        }

                        if (terrainType == 8)
                        {
                            j = 17;
                        }

                        switch (j)
                        {
                            case 14:
                                HexGeometry.CenterHexNumberToHex(column * 2, row, hexNumber: 6, ref k, ref hexX);
                                int sum13 = TacticalArithmetic.Add(hexX * 65, right: k, procedure: "TRndTacHsm.RandomMap");
                                terrainBuffer[sum13] = 252;
                                break;
                            case 15:
                                HexGeometry.CenterHexNumberToHex(column * 2, row, hexNumber: 6, ref k, ref hexX);
                                int sum14 = TacticalArithmetic.Add(hexX * 65, right: k, procedure: "TRndTacHsm.RandomMap");
                                terrainBuffer[sum14] = 253;
                                break;
                            case 16:
                                HexGeometry.CenterHexNumberToHex(column * 2, row, hexNumber: 1, ref k, ref hexX);
                                int sum15 = TacticalArithmetic.Add(hexX * 65, right: k, procedure: "TRndTacHsm.RandomMap");
                                terrainBuffer[sum15] = 254;
                                HexGeometry.CenterHexNumberToHex(column * 2, row, hexNumber: 2, ref k, ref hexX);
                                int sum16 = TacticalArithmetic.Add(hexX * 65, right: k, procedure: "TRndTacHsm.RandomMap");
                                terrainBuffer[sum16] = 254;
                                HexGeometry.CenterHexNumberToHex(column * 2, row, hexNumber: 6, ref k, ref hexX);
                                int sum17 = TacticalArithmetic.Add(hexX * 65, right: k, procedure: "TRndTacHsm.RandomMap");
                                terrainBuffer[sum17] = 254;
                                break;
                            default:
                                break;
                        }

                        int placedCellIndex = TacticalArithmetic.Add(row * 65, right: column * 2, procedure: "TRndTacHsm.RandomMap");
                        terrainBuffer[placedCellIndex] = (byte)j;
                    }
                }

                for (int column = 3; column <= 29; column++)
                {
                    int cellIndex = TacticalArithmetic.Add(row * 65, right: column * 2, procedure: "TRndTacHsm.RandomMap");
                    i = shapeBuffer[cellIndex + 1];
                    if (i > 0)
                    {
                        int neighborIndex = TacticalArithmetic.Subtract(i, right: 1, procedure: "TRndTacHsm.RandomMap");
                        int roadCellIndex = TacticalArithmetic.Add(row * 65, right: column * 2, procedure: "TRndTacHsm.RandomMap");
                        if (_tags[neighborIndex] == 127 || terrainBuffer[roadCellIndex + 1] == 251)
                        {
                            i = 0;
                        }
                    }

                    // A sample that is still below 0 is a battle field with no terrain. Skip the weight read.
                    if (i > 0)
                    {
                        int terrainIndex = TacticalArithmetic.Subtract(i, right: 1, procedure: "TRndTacHsm.RandomMap");
                        terrainType = _terrain[terrainIndex];
                        int tagIndex = TacticalArithmetic.Subtract(i, right: 1, procedure: "TRndTacHsm.RandomMap");
                        tag = _tags[tagIndex];
                        if (terrainType < 0)
                        {
                            continue;
                        }

                        i = 0;
                        for (; i <= 18; i += 1)
                        {
                            int terrainRow = TacticalArithmetic.Multiply(terrainType, right: 19, procedure: "TRndTacHsm.RandomMap");
                            int terrainWeightIndex = TacticalArithmetic.Add(terrainRow, right: i, procedure: "TRndTacHsm.RandomMap");
                            weights[i] = _terrainWeights[terrainWeightIndex];
                            if (tag < 14)
                            {
                                int tagRow = TacticalArithmetic.Multiply(tag, right: 19, procedure: "TRndTacHsm.RandomMap");
                                int tagWeightIndex = TacticalArithmetic.Add(tagRow, right: i, procedure: "TRndTacHsm.RandomMap");
                                TacticalArithmetic.AddTo(ref weights[i], amount: _tagWeights[tagWeightIndex], procedure: "TRndTacHsm.RandomMap");
                            }
                        }

                        i = 0;
                        for (; i <= 2; i += 1)
                        {
                            int hexXForCluster = TacticalArithmetic.Add(column * 2, right: 1, procedure: "TRndTacHsm.RandomMap");
                            HexGeometry.CenterHexNumberToHex(hexXForCluster, row, hexNumber: ClusterCheckBox[i], ref j, ref k);
                            int neighborCellIndex = TacticalArithmetic.Add(k * 65, right: j, procedure: "TRndTacHsm.RandomMap");
                            tag = terrainBuffer[neighborCellIndex];
                            if (tag <= 19)
                            {
                                TacticalArithmetic.AddTo(ref weights[tag], amount: _neighborWeights[tag], procedure: "TRndTacHsm.RandomMap");
                            }

                            switch (tag)
                            {
                                case >= 1 and <= 3:
                                    TacticalArithmetic.AddTo(ref weights[5], amount: 10, procedure: "TRndTacHsm.RandomMap");
                                    TacticalArithmetic.AddTo(ref weights[10], amount: 10, procedure: "TRndTacHsm.RandomMap");
                                    TacticalArithmetic.AddTo(ref weights[4], amount: 10, procedure: "TRndTacHsm.RandomMap");
                                    break;
                                case 14:
                                case 16:
                                    TacticalArithmetic.AddTo(ref weights[11], amount: _neighborWeights[11], procedure: "TRndTacHsm.RandomMap");
                                    break;
                                default:
                                    break;
                            }
                        }

                        int hexXForUnit = TacticalArithmetic.Add(column * 2, right: 1, procedure: "TRndTacHsm.RandomMap");
                        hasUnit = Creator.GetEngine().CombatMap.MapContainer.MapLevels[0].Field[hexXForUnit, row].FindChild(TacticalBattleUnitHexSprite.ClassId) is not null;
                        int hexXForBlocked = TacticalArithmetic.Add(column * 2, right: 1, procedure: "TRndTacHsm.RandomMap");
                        if (hasUnit || Blocked(hexXForBlocked, row, first: 0, last: 2))
                        {
                            int sum27 = TacticalArithmetic.Add(column * 2, right: 1, procedure: "TRndTacHsm.RandomMap");
                            int sum28 = TacticalArithmetic.Add(column * 2, right: 1, procedure: "TRndTacHsm.RandomMap");
                            if ((hasUnit || Blocked(sum27, row, first: 4, last: 8)) && (hasUnit || Blocked(sum28, row, first: 9, last: 17)))
                            {
                                weights[1] = 0;
                                weights[2] = 0;
                                weights[3] = 0;
                                weights[5] = 0;
                                weights[6] = 0;
                                weights[7] = 0;
                                weights[11] = 0;
                                weights[14] = 0;
                                weights[15] = 0;
                                weights[16] = 0;
                                weights[17] = 0;
                                weights[18] = 0;
                            }
                        }
                        else
                        {
                            int sum29 = TacticalArithmetic.Add(column * 2, right: 1, procedure: "TRndTacHsm.RandomMap");
                            int sum30 = TacticalArithmetic.Add(column * 2, right: 1, procedure: "TRndTacHsm.RandomMap");
                            if ((hasUnit || Blocked(sum29, row, first: 4, last: 8)) && (hasUnit || Blocked(sum30, row, first: 9, last: 17)))
                            {
                                weights[14] = 0;
                                weights[15] = 0;
                                weights[16] = 0;
                            }
                        }

                        j = 0;
                        i = 0;
                        for (; i <= 18; i += 1)
                        {
                            TacticalArithmetic.AddTo(ref j, amount: weights[i], procedure: "TRndTacHsm.RandomMap");
                        }

                        int roll = TacticalArithmetic.Subtract(generator.Next(j), right: weights[0], procedure: "TRndTacHsm.RandomMap");
                        tag = roll;
                        j = 0;
                        while (tag > 0 && j < 18)
                        {
                            TacticalArithmetic.AddTo(ref j, amount: 1, procedure: "TRndTacHsm.RandomMap");
                            TacticalArithmetic.SubtractFrom(ref tag, amount: weights[j], procedure: "TRndTacHsm.RandomMap");
                        }

                        if (terrainType == 8)
                        {
                            j = 17;
                        }

                        switch (j)
                        {
                            case 14:
                                int sum31 = TacticalArithmetic.Add(column * 2, right: 1, procedure: "TRndTacHsm.RandomMap");
                                HexGeometry.CenterHexNumberToHex(sum31, row, hexNumber: 6, ref k, ref hexX);
                                int sum32 = TacticalArithmetic.Add(hexX * 65, right: k, procedure: "TRndTacHsm.RandomMap");
                                terrainBuffer[sum32] = 252;
                                break;
                            case 15:
                                int sum33 = TacticalArithmetic.Add(column * 2, right: 1, procedure: "TRndTacHsm.RandomMap");
                                HexGeometry.CenterHexNumberToHex(sum33, row, hexNumber: 6, ref k, ref hexX);
                                int sum34 = TacticalArithmetic.Add(hexX * 65, right: k, procedure: "TRndTacHsm.RandomMap");
                                terrainBuffer[sum34] = 253;
                                break;
                            case 16:
                                int sum35 = TacticalArithmetic.Add(column * 2, right: 1, procedure: "TRndTacHsm.RandomMap");
                                HexGeometry.CenterHexNumberToHex(sum35, row, hexNumber: 1, ref k, ref hexX);
                                int sum36 = TacticalArithmetic.Add(hexX * 65, right: k, procedure: "TRndTacHsm.RandomMap");
                                terrainBuffer[sum36] = 254;
                                int sum37 = TacticalArithmetic.Add(column * 2, right: 1, procedure: "TRndTacHsm.RandomMap");
                                HexGeometry.CenterHexNumberToHex(sum37, row, hexNumber: 2, ref k, ref hexX);
                                int sum38 = TacticalArithmetic.Add(hexX * 65, right: k, procedure: "TRndTacHsm.RandomMap");
                                terrainBuffer[sum38] = 254;
                                int sum39 = TacticalArithmetic.Add(column * 2, right: 1, procedure: "TRndTacHsm.RandomMap");
                                HexGeometry.CenterHexNumberToHex(sum39, row, hexNumber: 6, ref k, ref hexX);
                                int sum40 = TacticalArithmetic.Add(hexX * 65, right: k, procedure: "TRndTacHsm.RandomMap");
                                terrainBuffer[sum40] = 254;
                                break;
                            default:
                                break;
                        }

                        int placedCellIndex = TacticalArithmetic.Add(row * 65, right: column * 2, procedure: "TRndTacHsm.RandomMap");
                        terrainBuffer[placedCellIndex + 1] = (byte)j;
                    }
                }
            }

            for (int row = 6; row <= 52; row++)
            {
                for (int column = 6; column <= 58; column++)
                {
                    int shapeIndex = TacticalArithmetic.Add(row * 65, right: column, procedure: "TRndTacHsm.RandomMap");
                    i = shapeBuffer[shapeIndex];
                    // A sample that is still below 0 leaves the loaded map terrain in place.
                    if (i > 0)
                    {
                        int cellIndex = TacticalArithmetic.Add(row * 65, right: column, procedure: "TRndTacHsm.RandomMap");
                        j = terrainBuffer[cellIndex];
                        if (j == 17)
                        {
                            Creator.GetEngine().CombatMap.MapContainer.MapLevels[0].Field[column, row].SetTerrain(TerrainType.Earth);
                        }
                        else
                        {
                            int terrainIndex = TacticalArithmetic.Subtract(i, right: 1, procedure: "TRndTacHsm.RandomMap");
                            sbyte terrainSample = _terrain[terrainIndex];
                            if (terrainSample < 0)
                            {
                                continue;
                            }

                            Creator.GetEngine().CombatMap.MapContainer.MapLevels[0].Field[column, row].SetTerrain(TerrainType.FromOriginal(terrainSample));
                            if (j is > 0 and < 19)
                            {
                                int difference12 = TacticalArithmetic.Subtract(i, right: 1, procedure: "TRndTacHsm.RandomMap");
                                int resourceIndex = TacticalArithmetic.Add(_terrain[difference12] * 19, right: j, procedure: "TRndTacHsm.RandomMap");
                                if (_resources[resourceIndex].Count > 0)
                                {
                                    int difference13 = TacticalArithmetic.Subtract(i, right: 1, procedure: "TRndTacHsm.RandomMap");
                                    int sum45 = TacticalArithmetic.Add(_terrain[difference13] * 19, right: j, procedure: "TRndTacHsm.RandomMap");
                                    int random = generator.Next(_resources[sum45].Count);
                                    int difference14 = TacticalArithmetic.Subtract(i, right: 1, procedure: "TRndTacHsm.RandomMap");
                                    int sum46 = TacticalArithmetic.Add(_terrain[difference14] * 19, right: j, procedure: "TRndTacHsm.RandomMap");
                                    _ = _resources[sum46][random].PlaceResourceUser(Creator.GetEngine().CombatMap, column.TruncateToSByte(), row.TruncateToSByte(), 0);
                                }
                            }
                        }
                    }
                }
            }

            for (int row = 6; row <= 52; row++)
            {
                for (int column = 6; column <= 58; column++)
                {
                    Creator.GetEngine().CombatMap.MapContainer.MapLevels[0].Field[column, row].TerrainChanged();
                }
            }

            terrainBuffer = default;
        }

        return Creator.GetEngine().CombatMap;
    }

    // AoWTC.pas:4519
    public void PlaceCombatUnits()
    {
        int j = default;
        int temporary = default;
        Span<bool> used = stackalloc bool[8];
        int direction = 32;
        _homePosition = -1;
        DelphiList<TacticalBattleUnit> units = [];
        int position = 0;
        int i;
        for (; position <= 7; position += 1)
        {
            units.Clear();
            i = 0;
            CombatMap combatMap = Creator.GetEngine().CombatMap;
            int last = combatMap.Combat.CombatData.GetCount() - 1;
            TacticalBattleUnit? unit;
            for (; i <= last; i += 1)
            {
                if (combatMap.Combat.CombatData.GetObjects(i) is CombatUnit)
                {
                    if (combatMap.Combat.CombatData.GetObjects(i).GetEnabled())
                    {
                        if (combatMap.Combat.CombatData.GetObjects(i).Position >>> 4 == position)
                        {
                            _ = units.Add(combatMap.Combat.CombatData.GetObjects<TacticalBattleUnit>(i));
                            // The line above added the unit.
                            unit = units[^1]!;
                            unit.PositionIndex = (byte)(unit.Position & 0xF);
                            unit.PositionGroup = (byte)(unit.Position >>> 4);
                            if (unit.PositionGroup == 7)
                            {
                                unit.PositionGroup = 1;
                            }

                            if (unit.PositionGroup == 0)
                            {
                                _homePosition = 0;
                            }

                            if (_homePosition == -1)
                            {
                                if (unit.Side == CombatSideIndex.Defender)
                                {
                                    if (Creator.GetEngine().StrategicMap.MapContainer.MapLevels[combatMap.Combat.CombatData.Location.MapLevel].Field[combatMap.Combat.CombatData.Location.X, combatMap.Combat.CombatData.Location.Y].FindNoneTransparentHexSprite(typeof(City)) is not null)
                                    {
                                    }
                                }
                            }

                            if (_homePosition > 0 && unit.PositionGroup == _homePosition)
                            {
                                unit.PositionGroup = 0;
                            }

                            CombatSideIndex side = unit.Side;
                            combatMap.PositionStatus[unit.PositionGroup] = (byte)side;
                        }
                    }
                }
            }

            i = 0;
            int limit = units.Count - 1;
            for (; i <= limit; i += 1)
            {
                // The loop above filled the list with units of the battle.
                unit = units[i]!;
                j = i + 1;
                int lastUnitIndex = units.Count - 1;
                for (; j <= lastUnitIndex; j += 1)
                {
                    TacticalBattleUnit otherUnit = units[j]!;
                    if (unit.GetPositionValue() < otherUnit.GetPositionValue())
                    {
                        temporary = unit.PositionIndex;
                        unit.PositionIndex = otherUnit.PositionIndex;
                        otherUnit.PositionIndex = (byte)temporary;
                    }
                }
            }
        }

        CombatMap engineCombatMap = Creator.GetEngine().CombatMap;
        if (engineCombatMap.PositionStatus[0] != 1)
        {
            StrategicMap strategicMap = Creator.GetEngine().StrategicMap;
            if (strategicMap.MapContainer.MapLevels[engineCombatMap.Combat.CombatData.Location.MapLevel].Field[engineCombatMap.Combat.CombatData.Location.X, engineCombatMap.Combat.CombatData.Location.Y].FindNoneTransparentHexSprite(typeof(City)) is not null && engineCombatMap.Combat.CombatData.WallType != 0)
            {
                position = 1;
                while (position < 7)
                {
                    if (engineCombatMap.PositionStatus[position] == 1)
                    {
                        HexGeometry.CenterHexNumberToHex(engineCombatMap.Combat.CombatData.Location.X, engineCombatMap.Combat.CombatData.Location.Y, hexNumber: position, ref j, ref temporary);
                        if (strategicMap.MapContainer.MapLevels[engineCombatMap.Combat.CombatData.Location.MapLevel].Field[j, temporary].FindNoneTransparentHexSprite(typeof(City)) is not null)
                        {
                            _homePosition = position;
                            engineCombatMap.PositionStatus[position] = (int)CombatSideIndex.Neutral;
                            engineCombatMap.PositionStatus[0] = 1;
                            position = 7;
                        }
                    }

                    position += 1;
                }
            }
        }

        position = 0;
        int lastAttackerIndex = engineCombatMap.Combat.Sides[(int)CombatSideIndex.Attacker].GetCount() - 1;
        for (; position <= lastAttackerIndex; position += 1)
        {
            if (Creator.GetEngine().CombatMap.Combat.Sides[(int)CombatSideIndex.Attacker].GetObjects(position).GetEnabled())
            {
                direction = SetupUnit(CombatSideIndex.Attacker, index: position, direction);
            }
        }

        position = 0;
        int lastDefenderIndex = Creator.GetEngine().CombatMap.Combat.Sides[(int)CombatSideIndex.Defender].GetCount() - 1;
        for (; position <= lastDefenderIndex; position += 1)
        {
            CombatMap getObjectsCombatMap = Creator.GetEngine().CombatMap;
            if (getObjectsCombatMap.Combat.Sides[(int)CombatSideIndex.Defender].GetObjects(position) is CombatUnit)
            {
                if (getObjectsCombatMap.Combat.Sides[(int)CombatSideIndex.Defender].GetObjects(position).GetEnabled())
                {
                    direction = SetupUnit(CombatSideIndex.Defender, index: position, direction);
                }
            }
        }
        if (Items is not null)
        {
            // The third group of eight positions is for items. One of the two dungeon maps has none, and
            // there the items lie at the places of the defenders (deviations.md section 171).
            int itemPositionGroup = 2;
            int itemPlaceCount = Math.Min(Creator.GetEngine().CombatMap.UnitPositions.Positions.Count - 16, 8);
            if (itemPlaceCount <= 0)
            {
                itemPositionGroup = 1;
                itemPlaceCount = 8;
            }

            position = 0;
            for (; position <= 7; position += 1)
            {
                used[position] = false;
            }

            position = 0;
            while (position < Items.GetCount())
            {
                i = Creator.GetEngine().Random.Next(itemPlaceCount);
                j = i - 1;
                if (j < 0)
                {
                    j = itemPlaceCount - 1;
                }

                while (used[i] && i != j)
                {
                    i += 1;
                    if (i > itemPlaceCount - 1)
                    {
                        i = 0;
                    }
                }

                used[i] = true;
                CombatMap getUnitPositionCombatMap = Creator.GetEngine().CombatMap;
                j = getUnitPositionCombatMap.UnitPositions.GetUnitPosition(itemPositionGroup, index: i).Location.X;
                temporary = getUnitPositionCombatMap.UnitPositions.GetUnitPosition(itemPositionGroup, index: i).Location.Y;
                // More items than places share a hex. A second sprite there replaces the first one, which hands
                // its items back to the list that this loop empties.
                ItemHexSprite? itemHexSprite = getUnitPositionCombatMap.MapContainer.GetField(j, temporary, level: 0).FindOwnedChild<ItemHexSprite>(ItemHexSprite.ClassId);
                bool isPlaced = itemHexSprite is not null;
                if (itemHexSprite is null)
                {
                    itemHexSprite = new TacticalBattleItemHexSprite(null) { Holder = Creator.CreationHolder() };
                    isPlaced = getUnitPositionCombatMap.PlaceHex(itemHexSprite, j, temporary, L: 0);
                }

                if (isPlaced)
                {
                    // The items that a site hands to the battle have no empty slot.
                    Items.GetItem(position)!.SetOwner(itemHexSprite.Items);
                }
                else
                {
                    position += 1;
                }
            }
        }
    }

    // AoWTC.pas:4610
    public int SetupUnit(CombatSideIndex side, int index, int direction)
    {
        int hexX = default;
        int hexY = default;
        TacticalBattleUnitHexSprite unitHexSprite = new(null) { Holder = Creator.CreationHolder() };
        CombatMap combatMap = Creator.GetEngine().CombatMap;
        unitHexSprite.Initialize(combatMap.Combat.Sides[(int)side].GetObjects<TacticalBattleUnit>(index));
        if (unitHexSprite.Unit.PositionGroup == _homePosition)
        {
            unitHexSprite.Unit.PositionGroup = 0;
        }

        int position = unitHexSprite.Unit.PositionGroup;
        int slot = unitHexSprite.Unit.PositionIndex;
        int x = combatMap.UnitPositions.GetUnitPosition(position, index: slot).Location.X;
        int y = combatMap.UnitPositions.GetUnitPosition(position, index: slot).Location.Y;
        if (side == CombatSideIndex.Defender && _randomTerrain)
        {
            switch (position)
            {
                case 0:
                    if (direction > 0)
                    {
                        x = DefenderPositionX[((direction - 1) * 8) + slot];
                        y = DefenderPositionY[((direction - 1) * 8) + slot];
                        unitHexSprite.SetDirection(direction.TruncateToByte());
                    }
                    else
                    {
                        switch (slot)
                        {
                            case 0:
                                unitHexSprite.SetDirection(1);
                                break;
                            case 1:
                                unitHexSprite.SetDirection(4);
                                break;
                            case 2:
                            case 6:
                                unitHexSprite.SetDirection(5);
                                break;
                            case 3:
                            case 7:
                                unitHexSprite.SetDirection(2);
                                break;
                            case 4:
                                unitHexSprite.SetDirection(3);
                                break;
                            case 5:
                                unitHexSprite.SetDirection(6);
                                break;
                            default:
                                break;
                        }
                    }

                    break;
                case 1:
                    y += 2;
                    break;
                case 2:
                    x -= 2;
                    y += 1;
                    break;
                case 3:
                    x -= 2;
                    y -= 1;
                    break;
                case 4:
                    y -= 2;
                    break;
                case 5:
                    x += 2;
                    y -= 1;
                    break;
                case 6:
                    x += 2;
                    y += 1;
                    break;
                default:
                    break;
            }
        }
        else
        {
            if (direction != position)
            {
                direction = direction == 32 ? position : 0;
            }
        }

        if (!_randomTerrain)
        {
            unitHexSprite.SetDirection(combatMap.UnitPositions.GetUnitPosition(position, index: slot).Facing);
        }
        else
        {
            switch (position)
            {
                case 1:
                    unitHexSprite.SetDirection(4);
                    break;
                case 2:
                    unitHexSprite.SetDirection(5);
                    break;
                case 3:
                    unitHexSprite.SetDirection(6);
                    break;
                case 4:
                    unitHexSprite.SetDirection(1);
                    break;
                case 5:
                    unitHexSprite.SetDirection(2);
                    break;
                case 6:
                    unitHexSprite.SetDirection(3);
                    break;
                default:
                    break;
            }
        }

        int hexNumber = 0;
        TacticalBattleUnitHexSprite? targetHexSprite;
        do
        {
            HexGeometry.CenterHexNumberToHex(x, y, hexNumber, ref hexX, ref hexY);
            slot = combatMap.MapContainer.MapLevels[0].Field[hexX, hexY].OverlayType.ToOriginal();
            targetHexSprite = combatMap.MapContainer.MapLevels[0].Field[hexX, hexY].FindOwnedChild<TacticalBattleUnitHexSprite>(TacticalBattleUnitHexSprite.ClassId);
            TacticalArithmetic.AddTo(ref hexNumber, amount: 1, procedure: "TRndTacHsm.SetupUnit");
        }
        while (!(slot != 8 && targetHexSprite is null));
        _ = combatMap.PlaceHex(unitHexSprite, hexX, hexY, L: 0);
        CombatMap engineCombatMap = Creator.GetEngine().CombatMap;
        if (HexGeometry.DeltaHexToHexNumber(engineCombatMap.Combat.CombatData.Location.X, engineCombatMap.Combat.CombatData.Location.Y, engineCombatMap.Combat.CombatData.AttackerLocation.X, engineCombatMap.Combat.CombatData.AttackerLocation.Y) == position && engineCombatMap.Players.GetPlayers(unitHexSprite.Unit.CombatPlayer).LastX == 0)
        {
            int unitHexX = unitHexSprite.HexX;
            engineCombatMap.Players.GetPlayers(unitHexSprite.Unit.CombatPlayer).LastX = unitHexX;
            int unitHexY = unitHexSprite.HexY;
            engineCombatMap.Players.GetPlayers(unitHexSprite.Unit.CombatPlayer).LastY = unitHexY;
        }
        return direction;
    }

    // AoWTC.pas:4667
    public void InitializeTables()
    {
        _neighborWeights[1] = 500;
        _neighborWeights[2] = 500;
        _neighborWeights[4] = 1_500;
        _neighborWeights[5] = 200;
        _neighborWeights[10] = 1_500;
        _neighborWeights[11] = 500;
        _neighborWeights[17] = 2_000;
        _neighborWeights[18] = 1_500;
        _terrainWeights[19] = 2_500;
        _terrainWeights[20] = 0;
        _terrainWeights[21] = 35;
        _terrainWeights[22] = 0;
        _terrainWeights[23] = 6;
        _terrainWeights[24] = 2;
        _terrainWeights[25] = 1;
        _terrainWeights[26] = 2;
        _terrainWeights[27] = 5;
        _terrainWeights[29] = 90;
        _terrainWeights[30] = 60;
        _terrainWeights[31] = 2;
        _terrainWeights[32] = 30;
        _terrainWeights[33] = 10;
        _terrainWeights[34] = 0;
        _terrainWeights[35] = 3;
        _terrainWeights[38] = 2_500;
        _terrainWeights[39] = 5;
        _terrainWeights[40] = 0;
        _terrainWeights[41] = 0;
        _terrainWeights[42] = 6;
        _terrainWeights[43] = 0;
        _terrainWeights[44] = 5;
        _terrainWeights[45] = 5;
        _terrainWeights[46] = 2;
        _terrainWeights[48] = 35;
        _terrainWeights[49] = 20;
        _terrainWeights[50] = 5;
        _terrainWeights[51] = 30;
        _terrainWeights[52] = 5;
        _terrainWeights[53] = 2;
        _terrainWeights[54] = 1;
        _terrainWeights[57] = 2_500;
        _terrainWeights[58] = 8;
        _terrainWeights[59] = 0;
        _terrainWeights[60] = 0;
        _terrainWeights[61] = 6;
        _terrainWeights[62] = 0;
        _terrainWeights[63] = 2;
        _terrainWeights[64] = 2;
        _terrainWeights[65] = 1;
        _terrainWeights[67] = 15;
        _terrainWeights[68] = 20;
        _terrainWeights[69] = 2;
        _terrainWeights[70] = 30;
        _terrainWeights[71] = 5;
        _terrainWeights[72] = 1;
        _terrainWeights[73] = 1;
        _terrainWeights[76] = 2_500;
        _terrainWeights[77] = 8;
        _terrainWeights[78] = 0;
        _terrainWeights[79] = 0;
        _terrainWeights[80] = 6;
        _terrainWeights[81] = 0;
        _terrainWeights[82] = 2;
        _terrainWeights[83] = 2;
        _terrainWeights[84] = 1;
        _terrainWeights[86] = 15;
        _terrainWeights[87] = 20;
        _terrainWeights[88] = 2;
        _terrainWeights[89] = 20;
        _terrainWeights[90] = 5;
        _terrainWeights[91] = 1;
        _terrainWeights[92] = 1;
        _terrainWeights[95] = 2_500;
        _terrainWeights[96] = 5;
        _terrainWeights[97] = 0;
        _terrainWeights[98] = 1;
        _terrainWeights[99] = 3;
        _terrainWeights[100] = 0;
        _terrainWeights[101] = 5;
        _terrainWeights[102] = 5;
        _terrainWeights[103] = 4;
        _terrainWeights[105] = 10;
        _terrainWeights[106] = 45;
        _terrainWeights[107] = 5;
        _terrainWeights[108] = 12;
        _terrainWeights[109] = 10;
        _terrainWeights[110] = 4;
        _terrainWeights[111] = 3;
        _terrainWeights[114] = 2_500;
        _terrainWeights[115] = 0;
        _terrainWeights[116] = 0;
        _terrainWeights[117] = 0;
        _terrainWeights[118] = 0;
        _terrainWeights[119] = 0;
        _terrainWeights[120] = 0;
        _terrainWeights[121] = 0;
        _terrainWeights[122] = 0;
        _terrainWeights[124] = 0;
        _terrainWeights[125] = 0;
        _terrainWeights[126] = 0;
        _terrainWeights[127] = 0;
        _terrainWeights[128] = 0;
        _terrainWeights[129] = 0;
        _terrainWeights[130] = 0;
        _terrainWeights[228] = 2_500;
        _terrainWeights[229] = 0;
        _terrainWeights[230] = 0;
        _terrainWeights[231] = 0;
        _terrainWeights[232] = 0;
        _terrainWeights[233] = 10;
        _terrainWeights[234] = 0;
        _terrainWeights[235] = 0;
        _terrainWeights[236] = 0;
        _terrainWeights[238] = 30;
        _terrainWeights[239] = 70;
        _terrainWeights[240] = 4;
        _terrainWeights[241] = 0;
        _terrainWeights[242] = 50;
        _terrainWeights[243] = 4;
        _terrainWeights[244] = 10;
        _terrainWeights[245] = 80;
        _tagWeights[20] = 800;
        _tagWeights[21] = 100;
        _tagWeights[29] = 300;
        _tagWeights[25] = 20;
        _tagWeights[26] = 40;
        _tagWeights[27] = 10;
        _tagWeights[40] = 900;
        _tagWeights[48] = 400;
        _tagWeights[44] = 20;
        _tagWeights[45] = 40;
        _tagWeights[46] = 10;
        _tagWeights[60] = 250;
        _tagWeights[61] = 200;
        _tagWeights[86] = 300;
        _tagWeights[80] = 500;
        _tagWeights[100] = 500;
        _tagWeights[105] = 200;
        _tagWeights[99] = 100;
        _tagWeights[120] = 250;
        _tagWeights[121] = 250;
        _tagWeights[122] = 100;
        _tagWeights[144] = 600;
        _tagWeights[147] = 250;
        _tagWeights[149] = 150;
        _tagWeights[164] = 250;
        _tagWeights[167] = 100;
        _tagWeights[163] = 200;
        _tagWeights[162] = 200;
        _tagWeights[181] = 500;
        _tagWeights[191] = 450;
        _tagWeights[200] = 150;
        _tagWeights[196] = 40;
        _tagWeights[197] = 20;
        _tagWeights[198] = 10;
        _tagWeights[211] = 450;
        _tagWeights[219] = 150;
        _tagWeights[215] = 20;
        _tagWeights[216] = 20;
        _tagWeights[217] = 40;
        _tagWeights[241] = 500;
        _tagWeights[239] = 200;
        _tagWeights[242] = 50;
        _tagWeights[244] = 20;
        _tagWeights[258] = 600;
        _tagWeights[261] = 350;
        _tagWeights[263] = 300;
        _tagWeights[181] = 600;
    }

    private static ReadOnlySpan<int> DefenderPositionX => [32, 30, 34, 32, 28, 36, 30, 34, 34, 36, 32, 38, 30, 36, 32, 34, 36, 34, 38, 32, 36, 30, 34, 32, 32, 34, 30, 32, 36, 28, 34, 30, 30, 28, 32, 26, 34, 28, 32, 30, 28, 30, 26, 32, 28, 34, 30, 32];
    private static ReadOnlySpan<int> DefenderPositionY => [26, 27, 27, 28, 28, 28, 29, 29, 27, 28, 26, 29, 27, 30, 28, 29, 30, 31, 29, 32, 28, 31, 29, 30, 32, 31, 31, 30, 30, 30, 29, 29, 31, 30, 32, 29, 31, 28, 30, 29, 28, 27, 29, 26, 30, 27, 29, 28];

    private static ReadOnlySpan<byte> MapShape => [
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 2, 2, 2, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 2, 2, 2, 2, 2, 2,
        2, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 2, 2, 2,
        2, 2, 2, 2, 2, 2, 2, 2, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        2, 2, 2, 2, 2, 2, 2, 2, 2, 2,
        2, 2, 2, 2, 2, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 2, 2, 2, 2, 2, 2, 2,
        2, 2, 2, 2, 2, 2, 2, 2, 2, 2,
        2, 2, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 10, 2, 2, 2,
        2, 2, 2, 2, 2, 2, 2, 2, 2, 2,
        2, 2, 2, 2, 2, 2, 2, 2, 11, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 7,
        7, 7, 10, 2, 2, 2, 2, 2, 2, 2,
        2, 2, 2, 2, 2, 2, 2, 2, 2, 2,
        2, 2, 11, 3, 3, 3, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 7, 7, 7, 7, 7, 10, 10, 2,
        2, 2, 2, 2, 2, 2, 2, 2, 2, 2,
        2, 2, 2, 2, 2, 2, 11, 11, 3, 3,
        3, 3, 3, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 7, 7, 7, 7, 7,
        7, 7, 7, 10, 2, 2, 2, 2, 2, 2,
        2, 2, 2, 2, 2, 2, 2, 2, 2, 2,
        2, 11, 3, 3, 3, 3, 3, 3, 3, 3,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 7, 7,
        7, 7, 7, 7, 7, 7, 7, 7, 7, 10,
        2, 2, 2, 2, 2, 2, 2, 2, 2, 2,
        2, 2, 2, 2, 2, 11, 3, 3, 3, 3,
        3, 3, 3, 3, 3, 3, 3, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 7, 7, 7, 7, 7, 7, 7, 7, 7,
        7, 7, 7, 7, 10, 10, 2, 2, 2, 2,
        2, 2, 2, 2, 2, 2, 2, 2, 2, 11,
        11, 3, 3, 3, 3, 3, 3, 3, 3, 3,
        3, 3, 3, 3, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 7, 7, 7, 7, 7, 7,
        7, 7, 7, 7, 7, 7, 7, 7, 7, 7,
        10, 2, 2, 2, 2, 2, 2, 2, 2, 2,
        2, 2, 2, 2, 11, 3, 3, 3, 3, 3,
        3, 3, 3, 3, 3, 3, 3, 3, 3, 3,
        3, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 7, 7,
        7, 7, 7, 7, 7, 7, 7, 7, 7, 7,
        7, 7, 7, 7, 7, 7, 10, 2, 2, 2,
        2, 2, 2, 2, 2, 2, 2, 2, 11, 3,
        3, 3, 3, 3, 3, 3, 3, 3, 3, 3,
        3, 3, 3, 3, 3, 3, 3, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 7, 7, 7, 7, 7, 7, 7,
        7, 7, 7, 7, 7, 7, 7, 7, 7, 7,
        7, 10, 10, 2, 14, 2, 14, 2, 14, 2,
        14, 2, 11, 11, 3, 3, 3, 3, 3, 3,
        3, 3, 3, 3, 3, 3, 3, 3, 3, 3,
        3, 3, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 7, 7,
        7, 7, 7, 7, 7, 7, 7, 7, 7, 7,
        7, 7, 7, 7, 7, 7, 7, 19, 14, 1,
        14, 1, 14, 1, 14, 1, 14, 15, 3, 3,
        3, 3, 3, 3, 3, 3, 3, 3, 3, 3,
        3, 3, 3, 3, 3, 3, 3, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 7, 7, 7, 7, 7, 7, 7,
        7, 7, 7, 7, 7, 7, 7, 7, 7, 7,
        19, 19, 1, 1, 1, 1, 1, 1, 1, 1,
        1, 1, 1, 15, 15, 3, 3, 3, 3, 3,
        3, 3, 3, 3, 3, 3, 3, 3, 3, 3,
        3, 3, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 7, 7,
        7, 7, 7, 7, 7, 7, 7, 7, 7, 7,
        7, 7, 7, 19, 19, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
        15, 15, 3, 3, 3, 3, 3, 3, 3, 3,
        3, 3, 3, 3, 3, 3, 3, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 7, 7, 7, 7, 7, 7, 7,
        7, 7, 7, 7, 7, 7, 19, 19, 1, 1,
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 1, 1, 1, 15, 15, 3,
        3, 3, 3, 3, 3, 3, 3, 3, 3, 3,
        3, 3, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 7, 7,
        7, 7, 7, 7, 7, 7, 7, 7, 7, 19,
        19, 1, 1, 1, 1, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 15, 15, 3, 3, 3, 3,
        3, 3, 3, 3, 3, 3, 3, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 7, 7, 7, 7, 7, 7, 7,
        7, 7, 19, 19, 1, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
        1, 15, 15, 3, 3, 3, 3, 3, 3, 3,
        3, 3, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 7, 7,
        7, 7, 7, 7, 7, 19, 19, 1, 1, 1,
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 1, 1, 1, 1, 15, 15,
        3, 3, 3, 3, 3, 3, 3, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 7, 7, 7, 7, 7, 7, 19,
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 1, 15, 3, 3, 3, 3,
        3, 3, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 7, 7,
        7, 7, 7, 7, 19, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
        15, 3, 3, 3, 3, 3, 3, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 8, 8, 8, 8, 8, 8, 19,
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 1, 15, 9, 9, 9, 9,
        9, 9, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 6, 6,
        6, 6, 6, 6, 18, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
        16, 4, 4, 4, 4, 4, 4, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 6, 6, 6, 6, 6, 6, 18,
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 1, 16, 4, 4, 4, 4,
        4, 4, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 6, 6,
        6, 6, 6, 6, 18, 18, 1, 1, 1, 1,
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 1, 1, 1, 1, 1, 16,
        16, 4, 4, 4, 4, 4, 4, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 6, 6, 6, 6, 6, 6, 6,
        6, 18, 18, 1, 1, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
        1, 1, 16, 16, 4, 4, 4, 4, 4, 4,
        4, 4, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 6, 6,
        6, 6, 6, 6, 6, 6, 6, 6, 18, 18,
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 1, 16, 16, 4, 4, 4,
        4, 4, 4, 4, 4, 4, 4, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 6, 6, 6, 6, 6, 6, 6,
        6, 6, 6, 6, 6, 18, 18, 1, 1, 1,
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 1, 1, 1, 1, 16, 16,
        4, 4, 4, 4, 4, 4, 4, 4, 4, 4,
        4, 4, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 6, 6,
        6, 6, 6, 6, 6, 6, 6, 6, 6, 6,
        6, 6, 18, 18, 1, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
        1, 16, 16, 4, 4, 4, 4, 4, 4, 4,
        4, 4, 4, 4, 4, 4, 4, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 6, 6, 6, 6, 6, 6, 6,
        6, 6, 6, 6, 6, 6, 6, 6, 6, 18,
        18, 1, 1, 1, 1, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 16, 16, 4, 4, 4, 4,
        4, 4, 4, 4, 4, 4, 4, 4, 4, 4,
        4, 4, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 6, 6,
        6, 6, 6, 6, 6, 6, 6, 6, 6, 6,
        6, 6, 6, 6, 6, 6, 18, 17, 1, 1,
        1, 1, 1, 1, 1, 1, 1, 17, 16, 4,
        4, 4, 4, 4, 4, 4, 4, 4, 4, 4,
        4, 4, 4, 4, 4, 4, 4, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 6, 6, 6, 6, 6, 6, 6,
        6, 6, 6, 6, 6, 6, 6, 6, 6, 6,
        6, 12, 5, 17, 17, 17, 17, 17, 17, 17,
        17, 17, 5, 13, 4, 4, 4, 4, 4, 4,
        4, 4, 4, 4, 4, 4, 4, 4, 4, 4,
        4, 4, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 6, 6,
        6, 6, 6, 6, 6, 6, 6, 6, 6, 6,
        6, 6, 6, 6, 6, 12, 12, 5, 5, 5,
        5, 5, 5, 5, 5, 5, 5, 5, 13, 13,
        4, 4, 4, 4, 4, 4, 4, 4, 4, 4,
        4, 4, 4, 4, 4, 4, 4, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 6, 6, 6, 6, 6,
        6, 6, 6, 6, 6, 6, 6, 6, 6, 6,
        12, 5, 5, 5, 5, 5, 5, 5, 5, 5,
        5, 5, 5, 5, 13, 4, 4, 4, 4, 4,
        4, 4, 4, 4, 4, 4, 4, 4, 4, 4,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 6, 6, 6, 6, 6, 6, 6, 6,
        6, 6, 6, 6, 12, 5, 5, 5, 5, 5,
        5, 5, 5, 5, 5, 5, 5, 5, 5, 5,
        13, 4, 4, 4, 4, 4, 4, 4, 4, 4,
        4, 4, 4, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 6,
        6, 6, 6, 6, 6, 6, 6, 6, 12, 12,
        5, 5, 5, 5, 5, 5, 5, 5, 5, 5,
        5, 5, 5, 5, 5, 13, 13, 4, 4, 4,
        4, 4, 4, 4, 4, 4, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 6, 6, 6, 6,
        6, 6, 6, 12, 5, 5, 5, 5, 5, 5,
        5, 5, 5, 5, 5, 5, 5, 5, 5, 5,
        5, 13, 4, 4, 4, 4, 4, 4, 4, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 6, 6, 6, 6, 12, 5, 5,
        5, 5, 5, 5, 5, 5, 5, 5, 5, 5,
        5, 5, 5, 5, 5, 5, 5, 13, 4, 4,
        4, 4, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        6, 12, 12, 5, 5, 5, 5, 5, 5, 5,
        5, 5, 5, 5, 5, 5, 5, 5, 5, 5,
        5, 5, 13, 13, 4, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 5, 5, 5,
        5, 5, 5, 5, 5, 5, 5, 5, 5, 5,
        5, 5, 5, 5, 5, 5, 5, 5, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 5, 5, 5, 5, 5, 5,
        5, 5, 5, 5, 5, 5, 5, 5, 5, 5,
        5, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 5, 5, 5, 5, 5, 5, 5, 5, 5,
        5, 5, 5, 5, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 5, 5,
        5, 5, 5, 5, 5, 5, 5, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 5, 5, 5, 5, 5,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 5, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0
    ];

    private static ReadOnlySpan<byte> MapRoads => [
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 2, 2, 2, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 21, 2, 2, 2, 21,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        21, 2, 2, 2, 21, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 21, 2, 2, 2, 21,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        21, 2, 2, 2, 21, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 21, 2, 2, 2, 21,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        21, 2, 2, 2, 21, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 21, 2, 2, 2, 21,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        21, 2, 2, 2, 21, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 21, 2, 2, 2, 21,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 26, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        21, 2, 2, 2, 21, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 22, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 7, 7, 7, 26, 26, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 21, 2, 2, 2, 21,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 22, 22, 3, 3,
        3, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 7, 7,
        7, 7, 7, 7, 26, 26, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        21, 2, 2, 2, 21, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 22,
        22, 3, 3, 3, 3, 3, 3, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 26, 26, 7, 7, 7, 7, 7,
        7, 26, 26, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 21, 2, 2, 2, 21,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 22, 22, 3, 3, 3, 3, 3, 3,
        22, 22, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        26, 26, 7, 7, 7, 7, 7, 7, 26, 26,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        21, 2, 2, 2, 21, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 22, 22, 3, 3, 3,
        3, 3, 3, 22, 22, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 26, 26, 7,
        7, 7, 7, 7, 7, 26, 26, 0, 0, 0,
        0, 0, 0, 0, 0, 21, 2, 2, 2, 21,
        0, 0, 0, 0, 0, 0, 0, 0, 22, 22,
        3, 3, 3, 3, 3, 3, 22, 22, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 26, 26, 7, 7, 7, 7,
        7, 7, 26, 26, 0, 0, 0, 0, 0, 0,
        21, 2, 2, 2, 21, 0, 0, 0, 0, 0,
        0, 22, 22, 3, 3, 3, 3, 3, 3, 22,
        22, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 26, 26, 7, 7, 7, 7, 7, 7, 26,
        26, 0, 0, 0, 0, 21, 2, 2, 2, 21,
        0, 0, 0, 0, 22, 22, 3, 3, 3, 3,
        3, 3, 22, 22, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 26, 26,
        7, 7, 7, 7, 7, 7, 26, 26, 0, 0,
        21, 2, 2, 2, 21, 0, 0, 22, 22, 3,
        3, 3, 3, 3, 3, 22, 22, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 26, 26, 7, 7, 7,
        7, 7, 7, 26, 26, 21, 2, 2, 2, 21,
        22, 22, 3, 3, 3, 3, 3, 3, 22, 22,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 26, 26, 7, 7, 7, 7, 7, 7,
        21, 2, 2, 2, 21, 3, 3, 3, 3, 3,
        3, 22, 22, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 26,
        26, 7, 7, 7, 7, 7, 1, 1, 1, 3,
        3, 3, 3, 3, 22, 22, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 26, 26, 7, 7,
        1, 1, 1, 1, 1, 3, 3, 22, 22, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 25, 25, 6, 1, 1, 1, 1, 1,
        4, 23, 23, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 25, 25, 6, 6, 6,
        1, 1, 1, 1, 1, 4, 4, 4, 23, 23,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 25, 25,
        6, 6, 6, 6, 6, 6, 5, 1, 5, 4,
        4, 4, 4, 4, 4, 23, 23, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 25, 25, 6, 6, 6, 6, 6, 6, 25,
        24, 5, 5, 5, 24, 23, 4, 4, 4, 4,
        4, 4, 23, 23, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 25, 25, 6, 6, 6, 6,
        6, 6, 25, 25, 0, 24, 5, 5, 5, 24,
        0, 23, 23, 4, 4, 4, 4, 4, 4, 23,
        23, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 25, 25, 6,
        6, 6, 6, 6, 6, 25, 25, 0, 0, 0,
        24, 5, 5, 5, 24, 0, 0, 0, 23, 23,
        4, 4, 4, 4, 4, 4, 23, 23, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        25, 25, 6, 6, 6, 6, 6, 6, 25, 25,
        0, 0, 0, 0, 0, 24, 5, 5, 5, 24,
        0, 0, 0, 0, 0, 23, 23, 4, 4, 4,
        4, 4, 4, 23, 23, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 25, 25, 6, 6, 6, 6, 6,
        6, 25, 25, 0, 0, 0, 0, 0, 0, 0,
        24, 5, 5, 5, 24, 0, 0, 0, 0, 0,
        0, 0, 23, 23, 4, 4, 4, 4, 4, 4,
        23, 23, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 25, 25, 6, 6,
        6, 6, 6, 6, 25, 25, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 24, 5, 5, 5, 24,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 23,
        23, 4, 4, 4, 4, 4, 4, 23, 23, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 25,
        25, 6, 6, 6, 6, 6, 6, 25, 25, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        24, 5, 5, 5, 24, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 23, 23, 4, 4,
        4, 4, 4, 4, 23, 23, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 25, 6, 6, 6, 6, 6, 6,
        25, 25, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 24, 5, 5, 5, 24,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 23, 23, 4, 4, 4, 4, 4,
        4, 23, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 6, 6,
        6, 6, 6, 25, 25, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        24, 5, 5, 5, 24, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        23, 23, 4, 4, 4, 4, 4, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 6, 25, 25, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 24, 5, 5, 5, 24,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 23, 23, 4,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        24, 5, 5, 5, 24, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 24, 5, 5, 5, 24,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        24, 5, 5, 5, 24, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 24, 5, 5, 5, 24,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        24, 5, 5, 5, 24, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 24, 5, 5, 5, 24,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        24, 5, 5, 5, 24, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 24, 5, 5, 5, 24,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        24, 5, 5, 5, 24, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 24, 5, 5, 5, 24,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 5, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0
    ];

    private static ReadOnlySpan<int> ClusterCheckBox => [1, 2, 6, 16, 7, 8, 9, 17, 18, 19, 20, 21, 22, 23, 33, 34, 35, 36];

}
