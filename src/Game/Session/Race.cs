#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
// Translated from AoWE.pas.
using System.Collections.Immutable;
using Aow.Engine;
using Aow.Engine.Collections;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Magic;
using Aow.Game.World.Map;
using Aow.Rtl;

namespace Aow.Game.Session;

// { Interface declaration run owned by P1. }
// race, defaults, player relations, enabled
public sealed class Race(CustomNode owner) : EngineObject(owner), IOwned<RaceList>, IOwnedSink<RaceList>, ITurnCycle
{

    // The race list the race belongs to. AcceptsOwner admits only a RaceList, so the cast never fails.
    public new RaceList Owner => GetOwner<RaceList>();

    protected sealed override bool AcceptsOwner(CustomNode owner) => owner is RaceList;

    void IOwnedSink<RaceList>.SetOwner(RaceList owner) => SetOwner(owner);

    public new const int ClassId = 131_586;

    public int RaceIndex { get; set; } = -1;

    public List<byte> DefaultRelations { get; } = [];

    /// <summary>
    /// The stored default of <see cref="DefaultRelations"/>, 0 from the constructor. A read past
    /// the end returns it, and a growing write fills the gap with it.
    /// </summary>
    public byte DefaultRelationsDefault { get; private set; }

    // TStatus values
    private readonly List<int> _playerRelations = [];

    // The stored default of _playerRelations, 0 from the constructor. A load keeps a different one.
    private int _playerRelationsDefault;

    public bool Enabled { get; set; }

    // Ability.PAS:221
    public override void Dispose()
    {
        SetEnabled(false);
        base.Dispose();
    }

    // Ability.PAS:343
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        RaceIndex = persister.UnsignedByte(name: "RaceIndex", value: RaceIndex.TruncateToSByte());
        _playerRelationsDefault = persister.Int32List(name: "PlayerRelations", list: _playerRelations, defaultValue: _playerRelationsDefault);
        if (persister.Loading)
        {
            // { Original leaves this local uninitialized if property 4 is absent. }
            bool enabled = default;
            enabled = persister.Boolean("Enabled", value: enabled);
            SetEnabled(enabled);
        }
        else
        {
            Enabled = persister.Boolean("Enabled", value: Enabled);
        }

        DefaultRelationsDefault = persister.ByteList(name: "DefaultRelations", list: DefaultRelations, defaultValue: DefaultRelationsDefault);
        // The translate stream's mode holds read, so the original ReadWrite resets the default
        // relations there too.
        if ((persister.Loading || persister.Translating()) && DefaultRelations.Count == 0)
        {
            ResetDefaultRaceRelations();
        }
    }

    // Ability.PAS:361
    public void StartDayAfterChildren() => NewDay();

    // Ability.PAS:229
    public int GetRelationValue(int race)
    {
        int player = GetEngine().StrategicMap.Players.RaceToPlayer(race);
        // A player without a stored relation reads the stored default, as TIntegerList.Get does.
        // A race outside the relation row (no row when the race index is outside 0 to 11) reads the stored default, as TByteList.Get does.
        int result = player == -1 ? StatusToStatusValue((Status)DefaultRelations.ItemOrDefault(race, defaultValue: DefaultRelationsDefault)) : _playerRelations.ItemOrDefault(player - 1, defaultValue: _playerRelationsDefault);

        return result + Owner.RelationOffset;
    }

    // Ability.PAS:239
    public Status GetRelation(int race)
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        int player = strategicMap.Players.RaceToPlayer(race);
        // A player without a stored relation reads the stored default, as TIntegerList.Get does.
        // A race outside the relation row (no row when the race index is outside 0 to 11) reads the stored default, as TByteList.Get does.
        return player == -1
            ? StatusValueToStatus(StatusToStatusValue((Status)DefaultRelations.ItemOrDefault(race, defaultValue: DefaultRelationsDefault)) + strategicMap.Races.RelationOffset)
            : StatusValueToStatus(_playerRelations.ItemOrDefault(player - 1, defaultValue: _playerRelationsDefault) + strategicMap.Races.RelationOffset);
    }

    // Ability.PAS:249
    public void SetPlayerRelationValue(PlayerId? player, int value)
    {
        if (PlayerIdExtensions.ToOriginal(player) > 0)
        {
            // { Original dereferences AoWHSMap before its nil check, so the check never skips. }
            StrategicMap strategicMap = GetEngine().StrategicMap;
            // The first relation set for a player grows the list, and the gap takes the stored default.
            _playerRelations.SetGrowing(PlayerIdExtensions.ToOriginal(player) - 1, value: value - strategicMap.Races.RelationOffset, fill: _playerRelationsDefault);
            strategicMap.TriggerRelationsChanged();
        }
    }

    // Ability.PAS:259. A player without a stored relation reads the stored default, as TIntegerList.Get does.
    public int GetPlayerRelationValue(PlayerId? player) => PlayerIdExtensions.ToOriginal(player) > 0 ? _playerRelations.ItemOrDefault(PlayerIdExtensions.ToOriginal(player) - 1, defaultValue: _playerRelationsDefault) + GetEngine().StrategicMap.Races.RelationOffset : 50;

    // Ability.PAS:265. A player without a stored relation reads the stored default, as TIntegerList.Get does.
    public Status GetPlayerRelation(PlayerId? player) => PlayerIdExtensions.ToOriginal(player) > 0 ? StatusValueToStatus(_playerRelations.ItemOrDefault(PlayerIdExtensions.ToOriginal(player) - 1, defaultValue: _playerRelationsDefault) + GetEngine().StrategicMap.Races.RelationOffset) : Status.Neutral;

    // Ability.PAS:271
    public void NewDay()
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (strategicMap.Day != 1)
        {
            if ((strategicMap.GlobalMagicControl.ActiveEnchantments & (GlobalEnchantmentTypes.Hatred | GlobalEnchantmentTypes.Harmony)) == GlobalEnchantmentTypes.None)
            {
                for (int i = 0, last = _playerRelations.Count - 1; i <= last; i++)
                {
                    Player players = strategicMap.Players.GetPlayers(i + 1);
                    // A player race outside the relation row (a race of -1, or no row) reads the stored default, as TByteList.Get does.
                    int defaultValue = StatusToStatusValue((Status)DefaultRelations.ItemOrDefault(players.PlayerRace, defaultValue: DefaultRelationsDefault));
                    if (_playerRelations[i] > defaultValue)
                    {
                        int item = _playerRelations[i];
                        _playerRelations[i] = item - 1;
                        if (_playerRelations[i] < defaultValue)
                        {
                            _playerRelations[i] = defaultValue;
                        }
                    }

                    if (_playerRelations[i] < defaultValue)
                    {
                        int item = _playerRelations[i];
                        _playerRelations[i] = item + 1;
                        if (_playerRelations[i] > defaultValue)
                        {
                            _playerRelations[i] = defaultValue;
                        }
                    }
                }
            }
        }
        else
        {
            ResetPlayerRelations();
        }
    }

    // Ability.PAS:298
    public Status GetDefaultRaceRelation(int race) => race >= 0 && race < DefaultRelations.Count ? (Status)DefaultRelations[race] : Status.Neutral;

    // Ability.PAS:308
    public void ResetDefaultRaceRelations()
    {
        DefaultRelations.Clear();
        if (RaceIndex is >= 0 and <= 11)
        {
            for (int i = 0; i <= 11; i++)
            {
                DefaultRelations.Add(((int)s_defaultRaceRelations[RaceIndex][i]).TruncateToByte());
            }
        }
    }

    // Ability.PAS:317
    public void ResetPlayerRelations()
    {
        _playerRelations.Clear();
        StrategicMap strategicMap = GetEngine().StrategicMap;
        for (int i = 1, last = strategicMap.Players.GetCount() - 1; i <= last; i++)
        {
            Player players = strategicMap.Players.GetPlayers(i);
            // A player race outside the relation row (a race of -1, or no row) reads the stored default, as TByteList.Get does.
            int statusToStatusValue = StatusToStatusValue((Status)DefaultRelations.ItemOrDefault(players.PlayerRace, defaultValue: DefaultRelationsDefault));
            _playerRelations.Add(statusToStatusValue);
        }
    }

    // Ability.PAS:326
    public void SetRace(int value)
    {
        RaceIndex = value;
        ResetDefaultRaceRelations();
    }

    // Ability.PAS:332
    public void SetEnabled(bool value)
    {
        if (value != Enabled)
        {
            GamePack gamePack = GetEngine().GamePack;
            if (gamePack.RaceResources.GetRaceResource(RaceIndex) is not null)
            {
                _ = value
                    ? gamePack.RaceResources.GetRaceResource(RaceIndex).AddRef()
                    : GetEngine().GamePack.RaceResources.GetRaceResource(RaceIndex).Release();

                Enabled = value;
            }
        }
    }

    private static readonly ImmutableArray<ImmutableArray<Status>> s_defaultRaceRelations = [[Status.Friendly, Status.Polite, Status.Polite, Status.Polite, Status.Neutral, Status.Neutral, Status.Neutral, Status.Polite, Status.Neutral, Status.Neutral, Status.Neutral, Status.Wary], [Status.Polite, Status.Friendly, Status.Polite, Status.Neutral, Status.Neutral, Status.Neutral, Status.Neutral, Status.Wary, Status.Neutral, Status.Neutral, Status.Neutral, Status.Wary], [Status.Polite, Status.Polite, Status.Friendly, Status.Polite, Status.Neutral, Status.Neutral, Status.Neutral, Status.Wary, Status.Neutral, Status.Neutral, Status.Neutral, Status.Wary], [Status.Polite, Status.Neutral, Status.Polite, Status.Friendly, Status.Neutral, Status.Neutral, Status.Neutral, Status.Wary, Status.Neutral, Status.Neutral, Status.Neutral, Status.Wary], [Status.Neutral, Status.Neutral, Status.Neutral, Status.Neutral, Status.Friendly, Status.Friendly, Status.Polite, Status.Friendly, Status.Hostile, Status.Hostile, Status.Hostile, Status.Hostile], [Status.Neutral, Status.Neutral, Status.Neutral, Status.Neutral, Status.Friendly, Status.Friendly, Status.Friendly, Status.Polite, Status.Hostile, Status.Hostile, Status.Hostile, Status.Hostile], [Status.Neutral, Status.Neutral, Status.Neutral, Status.Neutral, Status.Polite, Status.Friendly, Status.Friendly, Status.Friendly, Status.Hostile, Status.Hostile, Status.Hostile, Status.Hostile], [Status.Polite, Status.Wary, Status.Wary, Status.Wary, Status.Friendly, Status.Polite, Status.Friendly, Status.Friendly, Status.Hostile, Status.Hostile, Status.Hostile, Status.Hostile], [Status.Neutral, Status.Neutral, Status.Neutral, Status.Neutral, Status.Hostile, Status.Hostile, Status.Hostile, Status.Hostile, Status.Friendly, Status.Friendly, Status.Polite, Status.Polite], [Status.Neutral, Status.Neutral, Status.Neutral, Status.Neutral, Status.Hostile, Status.Hostile, Status.Hostile, Status.Hostile, Status.Friendly, Status.Friendly, Status.Friendly, Status.Polite], [Status.Neutral, Status.Neutral, Status.Neutral, Status.Neutral, Status.Hostile, Status.Hostile, Status.Hostile, Status.Hostile, Status.Polite, Status.Friendly, Status.Friendly, Status.Polite], [Status.Wary, Status.Wary, Status.Wary, Status.Wary, Status.Hostile, Status.Hostile, Status.Hostile, Status.Hostile, Status.Polite, Status.Polite, Status.Polite, Status.Friendly]];

    private static int StatusToStatusValue(Status status)
    {
        switch ((int)status)
        {
            case 0:
                return 10;
            case 1:
                return 30;
            case 2:
                return 50;
            case 3:
                return 70;
            case 4:
                return 90;
            default:
                _ = new ArgumentException("Invalid TStatus Value");
                break;
        }
        return 50;
    }

    internal static Status StatusValueToStatus(int value)
    {
        if (value <= 20)
        {
            return Status.Hostile;
        }
        else if (value > 80)
        {
            return Status.Friendly;
        }
        else
        {
            switch (value)
            {
                case 21:
                case 22:
                case 23:
                case 24:
                case 25:
                case 26:
                case 27:
                case 28:
                case 29:
                case 30:
                case 31:
                case 32:
                case 33:
                case 34:
                case 35:
                case 36:
                case 37:
                case 38:
                case 39:
                case 40:
                    return Status.Wary;
                case 41:
                case 42:
                case 43:
                case 44:
                case 45:
                case 46:
                case 47:
                case 48:
                case 49:
                case 50:
                case 51:
                case 52:
                case 53:
                case 54:
                case 55:
                case 56:
                case 57:
                case 58:
                case 59:
                case 60:
                    return Status.Neutral;
                case 61:
                case 62:
                case 63:
                case 64:
                case 65:
                case 66:
                case 67:
                case 68:
                case 69:
                case 70:
                case 71:
                case 72:
                case 73:
                case 74:
                case 75:
                case 76:
                case 77:
                case 78:
                case 79:
                case 80:
                    return Status.Polite;
                default:
                    _ = new ArgumentException("Invalid StatusValue");
                    break;
            }
        }
        return Status.Neutral;
    }
}
