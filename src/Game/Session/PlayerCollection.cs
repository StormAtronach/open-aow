// Translated from AoWE.pas.
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Magic;

using Aow.Game.World.Map;
using Aow.Rtl;
using Aow.Rtl.Host;

namespace Aow.Game.Session;

// active, local, human, local human lists
public partial class PlayerCollection : ControlStyleNode, IChildList<Player>, IChildSlotLimit
{
    public int MaximumSlot => 12;

    // The child in slot index, read as the original reads the list, without a range check.
    // AcceptsChild admits only a Player, so the cast never fails.
    public Player this[int index] => GetChild<Player>(index);

    public Player this[PlayerId player] => this[player.Index];

    public IEnumerable<PlayerId> Ids
    {
        get
        {
            for (int playerNumber = 0; playerNumber < Count; playerNumber++)
            {
                yield return PlayerId.FromInt32(playerNumber);
            }
        }
    }

    public IEnumerable<PlayerId> GameIds
    {
        get
        {
            for (int playerNumber = 1; playerNumber < Count; playerNumber++)
            {
                yield return PlayerId.FromInt32(playerNumber);
            }
        }
    }

    protected sealed override bool AcceptsChild(EngineObject child) => child is Player;

    int IChildSink<Player>.AddChild(Player child) => AddChild(child);

    // Player.PAS:1414
    public PlayerCollection(CustomNode? owner) : base(owner)
    {
        SetControlStyle(ControlStyles.SaveLoad | ControlStyles.FixedChild | ControlStyles.ArrayMode);
        SetNumberOfPlayers(2);
        _localControlledPlayers = [];
        LocalHumanPlayers = [];
        ActivePlayers = [];
        HumanPlayers = [];
    }

    public List<byte> ActivePlayers { get; }

    private readonly List<byte> _localControlledPlayers;

    public List<byte> HumanPlayers { get; }
    public List<byte> LocalHumanPlayers { get; init; }

    // PlayerC.PAS reads LocalHumanPlayers[0] with no range test. An empty list returns 0 from
    // TByteList.Get, and 0 is the independent player. The port treats an empty list as no local
    // human. Under the switch the empty read returns the independent player (deviations.md section 31).
    public PlayerId? FirstLocalHuman() => LocalHumanPlayers.Count > 0
        ? PlayerId.FromOriginal((sbyte)LocalHumanPlayers[0])
        : GateSwitches.EmulateOriginalBugs ? PlayerId.Independent : null;

    public override void MainPersist(IPersister persister)
    {
        base.MainPersist(persister);
        if (persister.Loading)
        {
            for (int i = 0; i < Count; i++)
            {
                if (GetChild(i) is Player player)
                {
                    int playerIndex = PlayerIdExtensions.ToOriginal(player.PlayerIndex);
                    PersistNarrowing.RequireFit(persister, name: $"Children[{i}].PlayerIndex", value: playerIndex, fits: playerIndex == i, targetType: $"slot {i}");
                }
            }
        }
    }

    // Player.PAS:1543
    public override void Assign(EngineObject source, GameEngine? engine)
    {
        // Assign's source is EngineObject. This override copies a player collection, and the cast stays.
        PlayerCollection other = (PlayerCollection)source;
        SetNumberOfPlayers(other.NumberOfPlayers);
        for (int i = 0, last = Count - 1; i <= last; i++)
        {
            Player? sourcePlayer = other.GetPlayers(i);
            this[i].Assign(sourcePlayer, engine);
        }
    }

    // Player.PAS:1434
    public int GetDiplomaticRelationCount(PlayerId? player, DiplomaticRelations relations)
    {
        int result = 0;
        for (int otherPlayerNumber = 1, last = GetEngine().StrategicMap.Players.Count - 1; otherPlayerNumber <= last; otherPlayerNumber++)
        {
            if (otherPlayerNumber != PlayerIdExtensions.ToOriginal(player))
            {
                if (GetPlayers(otherPlayerNumber).Status == PlayerStatus.Playing)
                {
                    if (relations.Contains(GetDiplomaticRelation(player, otherPlayer: PlayerId.FromOriginal((sbyte)otherPlayerNumber)).ToFlag()))
                    {
                        result += 1;
                    }
                }
            }
        }

        return result;
    }

    // Player.PAS:1445
    public DiplomaticRelation GetDiplomaticRelation(PlayerId? player, PlayerId? otherPlayer) => this[PlayerIdExtensions.ToOriginal(player)].DiplomaticRelations.GetDiplomaticRelation(otherPlayer);

    // Player.PAS:1450
    public void SetDiplomaticRelation(PlayerId? player, PlayerId? otherPlayer, DiplomaticRelation relation)
    {
        if (this[PlayerIdExtensions.ToOriginal(player)].DiplomaticRelations.GetDiplomaticRelation(otherPlayer) != relation || this[PlayerIdExtensions.ToOriginal(otherPlayer)].DiplomaticRelations.GetDiplomaticRelation(player) != relation)
        {
            if (relation == DiplomaticRelation.Alliance)
            {
                for (int i = 1, last = Count - 1; i <= last; i++)
                {
                    if (GetPlayers(player).GetFirstDaySeen(PlayerId.FromOriginal((sbyte)i)) == -1 && GetPlayers(otherPlayer).GetFirstDaySeen(PlayerId.FromOriginal((sbyte)i)) != -1)
                    {
                        GetPlayers(player).PlayerSeen(PlayerId.FromOriginal((sbyte)i));
                    }

                    if (GetPlayers(otherPlayer).GetFirstDaySeen(PlayerId.FromOriginal((sbyte)i)) == -1 && GetPlayers(player).GetFirstDaySeen(PlayerId.FromOriginal((sbyte)i)) != -1)
                    {
                        GetPlayers(otherPlayer).PlayerSeen(PlayerId.FromOriginal((sbyte)i));
                    }
                }
            }

            this[PlayerIdExtensions.ToOriginal(player)].DiplomaticRelations.SetDiplomaticRelation(otherPlayer, value: relation);
            this[PlayerIdExtensions.ToOriginal(otherPlayer)].DiplomaticRelations.SetDiplomaticRelation(player, value: relation);
            if (relation == DiplomaticRelation.War)
            {
                this[PlayerIdExtensions.ToOriginal(player)].AIValidAttackPlayers[PlayerIdExtensions.ToOriginal(otherPlayer)] = true;
                this[PlayerIdExtensions.ToOriginal(otherPlayer)].AIValidAttackPlayers[PlayerIdExtensions.ToOriginal(player)] = true;
            }

            if (relation is DiplomaticRelation.Peace or DiplomaticRelation.Alliance)
            {
                this[PlayerIdExtensions.ToOriginal(player)].AIValidAttackPlayers[PlayerIdExtensions.ToOriginal(otherPlayer)] = false;
                this[PlayerIdExtensions.ToOriginal(otherPlayer)].AIValidAttackPlayers[PlayerIdExtensions.ToOriginal(player)] = false;
            }

            GetEngine().StrategicMap.OnDiplomaticRelationsChanged(this);
            for (int playerNumber = Count - 1; playerNumber >= 1; playerNumber--)
            {
                this[playerNumber].MagicControl.UpdateEnemyEnchantments();
            }

            GetEngine().StrategicMap.UpdateVisibility();
        }
    }

    // Player.PAS:1526
    public HeldLock BeginUpdate()
    {
        for (int i = 0; i < Count; i++)
        {
            GetPlayers(i)?.BeginUpdate().KeepRaised();
        }

        return new HeldLock("players update", release: EndUpdate);
    }

    // Player.PAS:1534. Every player gives its counts back, even when the reaction of an earlier player throws.
    public void EndUpdate()
    {
        TeardownSequence release = new();
        for (int i = 0, last = Count - 1; i <= last; i++)
        {
            release.Step("player", step: this[i].EndUpdate);
        }

        release.Step("players", step: Update);
        release.Finish();
    }

    // Player.PAS:1552
    // The rules ask for players the map has, so the readers read on. The original answers nil
    // outside the list, and so do these. A reader that asks whether the player exists asks FindPlayer.
    public Player GetPlayers(int index) => (index >= 0 && index < Count ? this[index] : null)!;

    public Player GetPlayers(PlayerId player) => GetPlayers(player.Index);

    public Player GetPlayers(PlayerId? player) => (player is PlayerId id ? GetPlayers(id) : null)!;

    /// <summary>The player, or null when the map has none under this index.</summary>
    public Player? FindPlayer(int index) => GetPlayers(index);

    /// <inheritdoc cref="FindPlayer(int)"/>
    public Player? FindPlayer(PlayerId? player) => GetPlayers(player);

    // Player.PAS:1559
    public bool GetActivePlayersAllied()
    {
        bool result = true;
        int index = ActivePlayers.Count;
        while (result && index != 0)
        {
            index -= 1;
            int otherIndex = ActivePlayers.Count;
            while (result && otherIndex != 0)
            {
                otherIndex -= 1;
                if (otherIndex != index)
                {
                    byte playerNumber = ActivePlayers[index];
                    result = GetDiplomaticRelation(PlayerId.FromOriginal((sbyte)ActivePlayers[otherIndex]), otherPlayer: PlayerId.FromOriginal((sbyte)playerNumber)) == DiplomaticRelation.Alliance;
                }
            }
        }

        return result;
    }

    // Player.PAS:1577
    public int GetAverageHeroLevel()
    {
        int count = 0;
        int result = 0;
        for (int playerNumber = 1, last = Count - 1; playerNumber <= last; playerNumber++)
        {
            Player player = GetChildInRange<Player>(playerNumber);
            for (int j = player.Heroes.Count - 1; j >= 0; j--)
            {
                result += player.Heroes.GetHero(j).GetLevel();
                count += 1;
            }
        }

        return count != 0 ? result / count : 0;
    }

    // Player.PAS:1597
    public int GetAverageHeroCount()
    {
        int result = 0;
        for (int playerNumber = 1, last = Count - 1; playerNumber <= last; playerNumber++)
        {
            result += GetChildInRange<Player>(playerNumber).Heroes.Count;
        }

        return result / (Count - 1);
    }

    // Player.PAS:1607
    public int GetMaxHeroCount()
    {
        int result = 0;
        for (int playerNumber = 1, last = Count - 1; playerNumber <= last; playerNumber++)
        {
            if (GetChildInRange<Player>(playerNumber).Heroes.Count > result)
            {
                result = GetChildInRange<Player>(playerNumber).Heroes.Count;
            }
        }

        return result;
    }

    // Player.PAS:1617
    public byte NumberOfPlayers => (byte)(Count - 1);

    // Player.PAS:1622
    // { Original uses <> Count and assumes at least the independent player exists. }
    public int RaceToPlayer(int raceIndex) => this.FindIndex(startIndex: 1, match: player => player.PlayerRace == raceIndex);

    // Player.PAS:1636
    public void SetNumberOfPlayers(byte playerCount)
    {
        if (playerCount < 2)
        {
            playerCount = 2;
        }

        if (playerCount > 12)
        {
            playerCount = 12;
        }

        while (Count <= playerCount)
        {
            Player player = new(null) { Holder = CreationHolder() };
            player.SetPlayerIndex(PlayerId.FromOriginal((sbyte)Count));
            if (Count == 0)
            {
                player.PlayerType = PlayerType.Independent;
            }

            player.PlayerRace = (sbyte)(Count - 1);
            player.SetArrayOwner(this, index: Count);
        }

        while (Count > playerCount + 1)
        {
            GetPlayers(Count - 1).Dispose();
            int count = Count;
            DeleteChildAt(count - 1);
        }
    }

    // Player.PAS:1657
    public void ValidateRaces(RaceList races)
    {
        List<int> available = [];
        List<int> invalid = [];
        int index = 0;
        int last = races.Count - 1;
        for (; index <= last; index += 1)
        {
            if (races.GetRace(index).Enabled)
            {
                available.Add(index);
            }
        }

        index = 1;
        int limit = Count - 1;
        for (; index <= limit; index += 1)
        {
            int availableIndex = available.IndexOf(this[index].PlayerRace);
            if (availableIndex == -1)
            {
                invalid.Add(index);
            }
            else
            {
                available.RemoveAt(availableIndex);
            }
        }

        int defaultRaceIndex = -1;
        GamePack gamePack = GetEngine().GamePack;
        foreach (CatalogSlot<RaceResource> raceRow in CatalogSequence.Forward<RaceResource>(gamePack.RaceResources))
        {
            if (raceRow.Entry is not null)
            {
                if (races is null || races.GetRace(raceRow.Slot).Enabled)
                {
                    defaultRaceIndex = raceRow.Slot;
                    break;
                }
            }
        }

        index = 0;
        int lastInvalid = invalid.Count - 1;
        for (; index <= lastInvalid; index += 1)
        {
            if (available.Count == 0)
            {
                this[invalid[index]].SetRace(defaultRaceIndex.TruncateToSByte());
            }
            else
            {
                int raceIndex = available[0];
                this[invalid[index]].SetRace(raceIndex.TruncateToSByte());
                available.RemoveAt(0);
            }
        }
    }

    // Player.PAS:1691
    public int VerifyRaces(RaceList races)
    {
        bool isValid = true;
        int playerNumber = 1;
        while (isValid && playerNumber < Count)
        {
            Player player = this[playerNumber];
            isValid = player.PlayerRace != -1 && races.GetRace(player.PlayerRace).Enabled;
            if (isValid)
            {
                int otherPlayerNumber = 1;
                while (isValid && otherPlayerNumber != Count)
                {
                    isValid = otherPlayerNumber == playerNumber || GetPlayers(otherPlayerNumber).PlayerRace != player.PlayerRace;
                    otherPlayerNumber += 1;
                }
            }

            if (isValid)
            {
                playerNumber += 1;
            }
        }

        return isValid ? 0 : playerNumber;
    }

    // Player.PAS:1737
    // { The search index is the function result. }
    public int IndexOfPlayerType(PlayerType playerType)
        => this.FindLastIndex(playerType, match: static (sought, player) => player.PlayerType == sought);

    // Player.PAS:1498
    public void Update()
    {
        if (GetEngine().StrategicMap.PlayerCommunicator.PlayerCommunicationControlOrNull is null)
        {
            return;
        }

        _localControlledPlayers.Clear();
        LocalHumanPlayers.Clear();
        HumanPlayers.Clear();
        ActivePlayers.Clear();
        for (int playerNumber = 0; playerNumber < Count; playerNumber++)
        {
            Player player = this[playerNumber];
            if (player.Status != PlayerStatus.Playing)
            {
                continue;
            }

            if (player.GameOverStatus != GameOverStatus.Lost && playerNumber != 0)
            {
                ActivePlayers.Add(playerNumber.TruncateToByte());
            }

            if (player.GetLocal())
            {
                _localControlledPlayers.Add(playerNumber.TruncateToByte());
                if (player.PlayerType == PlayerType.Human)
                {
                    LocalHumanPlayers.Add(playerNumber.TruncateToByte());
                }
            }
            if (player.PlayerType == PlayerType.Human)
            {
                HumanPlayers.Add(playerNumber.TruncateToByte());
            }
        }
    }
}
