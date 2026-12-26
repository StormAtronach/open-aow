// Translated from ReflectingPool.pas.
using Aow.Engine.Nodes;
using Aow.Formats.Tree;

using Aow.Game.Magic.Abilities;
using Aow.Game.Session;

using Aow.Game.World.Map;

namespace Aow.Game.World.Structures;

// CenterFrame (-1 when inactive)
public partial class ReflectingPool(CustomNode? owner) : PlayerStructure(owner)
{

    // ReflectingPool.pas:58
    public new const int ClassId = 132_670;

    private int _centerFrame = -1;

    // ReflectingPool.pas:80
    public override void PersistFields(IPersister persister) => base.PersistFields(persister);

    public override bool? SeesFor(PlayerId? player, int radius, MapFieldVisit visit)
    {
        return base.Resource.TerrainList.GetTerrain(visit.HexNumber).Value is not null
            ? VisibilityRange() >= radius && PoolVisionPlayer(player.NormalizeOptional()) ? true : null
            : base.SeesFor(player, radius: radius, visit: visit);
    }

    public override void PlayerChanged(int radius, MapFieldVisit visit)
    {
        if (base.Resource.TerrainList.GetTerrain(visit.HexNumber).Value is not null)
        {
            if (VisibilityRange() >= radius)
            {
                NotifyPlayerChanged(visit.Field, distance: radius);
            }
        }
        else
        {
            base.PlayerChanged(radius, visit: visit);
        }
    }

    // ReflectingPool.pas:83
    public override void Activate()
    {
        base.Activate();
        if (Player is not null)
        {
            _ = GetEngine().StrategicMap.Players.GetPlayers(Player).KnownStructures.AddChild(this);
        }
    }

    // ReflectingPool.pas:89
    public override void Deactivate()
    {
        base.Deactivate();
        DeactivatePoolCentering();
        if (Player is not null)
        {
            _ = GetEngine().StrategicMap.Players.GetPlayers(Player).KnownStructures.RemoveChild(this);
        }
    }

    // ReflectingPool.pas:143
    public override void SetPlayer(PlayerId? player)
    {
        if (player != Player)
        {
            if (Player is not null)
            {
                _ = GetEngine().StrategicMap.Players.GetPlayers(Player).KnownStructures.RemoveChild(this);
            }

            base.SetPlayer(player);
            if (Player is not null)
            {
                _ = GetEngine().StrategicMap.Players.GetPlayers(Player).KnownStructures.AddChild(this);
            }

            UpdateReflectingPoolsExploration();
            if (Player is not null && Player == GetEngine().StrategicMap.SeatedPlayer && GetEngine().StrategicMap.Players.GetPlayers(Player).KnownStructures.Count == 1)
            {
                ActivatePoolCentering();
            }
        }
    }

    // ReflectingPool.pas:69
    public override int VisibilityRange()
    {
        int result = 8;
        return HexLevel != 0 || (PlayerIdExtensions.ToOriginal(Player) > 0 && (((byte)GetEngine().StrategicMap.Players.GetPlayers(Player).MagicControl.EnemyEnchantments) & 8) != 0)
            ? (result + 1) >>> 1
            : result;
    }

    // ReflectingPool.pas:185
    public override void UpdateUnfog()
    {
        if (Status.Contains(MapObjectStatuses.PlacedOnMap))
        {
            int range = Status.Contains(MapObjectStatuses.Activated) && GetEngine().StrategicMap.SeatedPlayer is not null ? PoolVisionPlayer(GetEngine().StrategicMap.SeatedPlayer) ? VisibilityRange() : 0
                : 0;

            if (range != UnfogRange)
            {
                int x = default;
                int y = default;
                if (UnfogRange != 0)
                {
                    for (int hexNumber = 0, last = base.Resource.TerrainList.Count - 1; hexNumber <= last; hexNumber++)
                    {
                        if (base.Resource.TerrainList.GetTerrain(hexNumber).Value is not null)
                        {
                            HexGeometry.CenterHexNumberToHex(StoredHexX, StoredHexY, hexNumber: hexNumber, ref x, ref y);
                            _ = GetEngine().StrategicMap.FogArea(x, y, Owner.HexLevel, range: UnfogRange);
                        }
                    }
                }

                UnfogRange = (byte)range;
                if (UnfogRange != 0)
                {
                    for (int hexNumber = 0, last = base.Resource.TerrainList.Count - 1; hexNumber <= last; hexNumber++)
                    {
                        if (base.Resource.TerrainList.GetTerrain(hexNumber).Value is not null)
                        {
                            HexGeometry.CenterHexNumberToHex(StoredHexX, StoredHexY, hexNumber: hexNumber, ref x, ref y);
                            _ = GetEngine().StrategicMap.UnFogArea(x, y, Owner.HexLevel, range: UnfogRange);
                        }
                    }
                }
            }
        }
    }

    // ReflectingPool.pas:157
    public override void UpdateExploration()
    {
        if (Status.Contains(MapObjectStatuses.PlacedOnMap))
        {
            int x = default;
            int y = default;
            for (int playerNumber = 1, last = GetEngine().StrategicMap.Players.Count - 1; playerNumber <= last; playerNumber++)
            {
                if (PoolVisionPlayer(PlayerId.FromOriginal((sbyte)playerNumber)))
                {
                    for (int hexNumber = 0, lastI = base.Resource.TerrainList.Count - 1; hexNumber <= lastI; hexNumber++)
                    {
                        if (base.Resource.TerrainList.GetTerrain(hexNumber).Value is not null)
                        {
                            HexGeometry.CenterHexNumberToHex(StoredHexX, StoredHexY, hexNumber: hexNumber, ref x, ref y);
                            int visibilityRange = VisibilityRange();
                            _ = GetEngine().StrategicMap.ExploreArea(x, y, Owner.HexLevel, player: PlayerId.FromOriginal((sbyte)playerNumber), range: visibilityRange);
                        }
                    }
                }
            }
        }
    }

    // ReflectingPool.pas:77
    public override int DefaultAITargetPriority => 1;

    // ReflectingPool.pas:61
    public void ListReflectingPools(PlayerStructureList list)
    {
        for (int playerNumber = GetEngine().StrategicMap.Players.Count - 1; playerNumber >= 0; playerNumber--)
        {
            for (int i = GetEngine().StrategicMap.Players.GetPlayers(playerNumber).KnownStructures.Count - 1; i >= 0; i--)
            {
                PlayerStructure structure = GetEngine().StrategicMap.Players.GetPlayers(playerNumber).KnownStructures.GetStructure(i);
                _ = list.AddChild(structure);
            }
        }
    }

    // ReflectingPool.pas:99
    public void NewFrame(object? sender, EventArgs e)
    {
        if (GetEngine().StrategicMap.SeatedPlayer == Player)
        {
            _centerFrame += 1;
            if (_centerFrame % 8 == 0)
            {
                PlayerStructureList list = new(null)
                {
                    Holder = CreationHolder()
                };
                ListReflectingPools(list);
                _ = list.RemoveChild(this);
                list.SortStable(ComparePools);
                int count = list.Count;
                if (_centerFrame / 8 < count)
                {
                    PlayerStructure pool = list.GetStructure(_centerFrame / 8);
                    int hexLevel = pool.HexLevel;
                    int hexY = pool.HexY;
                    int hexX = pool.HexX;
                    GetEngine().StrategicMap.CenterViewTo(hexX, hexY, hexLevel);
                }
                else
                {
                    int hexLevel = HexLevel;
                    int hexY = HexY;
                    int hexX = HexX;
                    GetEngine().StrategicMap.CenterViewTo(hexX, hexY, hexLevel);
                    DeactivatePoolCentering();
                }

                list.Dispose();
            }
        }
        else
        {
            DeactivatePoolCentering();
        }
    }

    // ReflectingPool.pas:127
    public void ActivatePoolCentering()
    {
        DeactivatePoolCentering();
        _centerFrame = 0;
        GetEngine().StrategicMap.FrameStarted += NewFrame;
    }

    // ReflectingPool.pas:134
    public void DeactivatePoolCentering()
    {
        if (_centerFrame != -1)
        {
            FindEngine()?.StrategicMapOrNull?.FrameStarted -= NewFrame;
            _centerFrame = -1;
        }
    }

    // ReflectingPool.pas:171
    public void UpdateReflectingPoolsExploration()
    {
        for (int playerNumber = GetEngine().StrategicMap.Players.Count - 1; playerNumber >= 0; playerNumber--)
        {
            Player? player = GetEngine().StrategicMap.Players.GetPlayers(playerNumber);
            for (int i = player.KnownStructures.Count - 1; i >= 0; i--)
            {
                player.KnownStructures.GetStructure(i).UpdateExploration();
                player.KnownStructures.GetStructure(i).UpdateUnfog();
            }
        }
    }

    // ReflectingPool.pas:217
    public bool PoolVisionPlayer(PlayerId? player)
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        bool result = strategicMap.Players.GetPlayers(player).KnownStructures.Count != 0;
        if (!result)
        {
            int playerNumber = strategicMap.Players.Count;
            while (playerNumber > 1 && !result)
            {
                playerNumber -= 1;
                result = strategicMap.Players.GetPlayers(playerNumber).KnownStructures.Count != 0 && strategicMap.Players.GetPlayers(playerNumber).DiplomaticRelations.GetDiplomaticRelation(player) == DiplomaticRelation.Alliance;
            }
        }

        return result;
    }

    // ReflectingPool.pas:233
    public void NotifyPlayerChanged(MapField mapField, int distance)
    {
        for (int playerNumber = 1, last = GetEngine().StrategicMap.Players.Count - 1; playerNumber <= last; playerNumber++)
        {
            if (PoolVisionPlayer(PlayerId.FromOriginal((sbyte)playerNumber)))
            {
                int trueVisionRange = TrueVisionRange();
                GetEngine().StrategicMap.UpdatePlayerSeen(PlayerId.FromOriginal(playerNumber), mapField.HexX, mapField.HexY, L: mapField.HexLevel, sightRadius: distance, radius: trueVisionRange);
            }
        }
    }

    // ReflectingPool.pas:97 compares heap pointers. Keeping 0 with SortStable preserves deterministic
    // list order (docs/specs/deviations.md section 81).
    internal static int ComparePools(object? leftPool, object? rightPool) => 0;

    public new class Resource : PlayerStructureResource
    {
        public Resource(CustomNode? owner) : base(owner)
        {
            TerrainBound = true;
            ConnectRoads = false;
            Claimed = false;
            Razeable = false;
        }

        // ReflectingPool.pas:266
        public new const int ClassId = 132_671;

        // ReflectingPool.pas:269
        public override int ResourceUserClassId() => ReflectingPool.ClassId;

        // ReflectingPool.pas:263
        public override string ResourceEditName() => AbilityRules.TranslateResourceString(GetEngine(), S: s_reflectingPoolText);

        private static readonly string s_reflectingPoolText = "Reflecting Pool";

    }
}
