// Translated from AoWE.pas.
using Aow.Engine;
using Aow.Engine.Collections;
using Aow.Engine.Nodes;

using Aow.Formats.Tree;

using Aow.Game.World.Map;

namespace Aow.Game.Session;

// player, relations, history
public sealed class PlayerDiplomaticRelations : EngineObject, IEngineAttachment
{
    // Player.PAS:78
    public PlayerDiplomaticRelations(CustomNode? owner) : base(owner)
    {
        _relations = [];
        _history = new OwningNode(null) { Holder = CreationHolder() };
    }

    // The player sets itself in the initializer.
    public Player Player { get; init; } = null!;

    private readonly List<byte> _relations;

    // The default of _relations: 0 from the constructor, the stored default during a load, and
    // Unknown after a load. A growing write fills the gap with it.
    private byte _relationsDefault;

    private readonly OwningNode _history;

    // Player.PAS:85
    public override void Dispose()
    {
        _history.Dispose();
        base.Dispose();
    }

    // Player.PAS:92
    // A load resets the default to Unknown after the list, as the original ReadWrite does.
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        _relationsDefault = persister.ByteList(name: "Relations", list: _relations, defaultValue: _relationsDefault);
        persister.Object("History", _history);
        // The translate stream's mode holds read, so the original ReadWrite resets it there too.
        if (persister.Loading || persister.Translating())
        {
            _relationsDefault = (byte)DiplomaticRelation.Unknown;
        }
    }

    // Player.PAS:127
    public void AttachToEngineAfterChildren(GameEngine engine)
    {
        ValidateHistory();
        if (Player.LegacyNewRelations.Count != 0)
        {
            // TByteList.Assign copied the items and the legacy default, which the load reset to Unknown.
            _relations.Clear();
            _relations.AddRange(Player.LegacyNewRelations);
            _relationsDefault = (byte)DiplomaticRelation.Unknown;
            Player.LegacyNewRelations.Clear();
        }

        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (strategicMap.Day == 0 && !strategicMap.Status.Contains(HexSpriteMapStatuses.Editting))
        {
            for (int playerNumber = 1, last = strategicMap.Players.Count - 1; playerNumber <= last; playerNumber++)
            {
                // { The loop index supplies the player. }
                DiplomaticRelation diplomaticRelation = GetDiplomaticRelation(PlayerId.FromOriginal((sbyte)playerNumber));
                GetHistory(PlayerId.FromOriginal((sbyte)playerNumber)).Add(diplomaticRelation, day: 0);
            }
        }
        else
        {
            if (Player.LegacyRelations.Count != 0)
            {
                for (int playerNumber = 1, last = strategicMap.Players.Count - 1; playerNumber <= last; playerNumber++)
                {
                    DiplomaticRelation diplomaticRelation = GetLegacyRelation(playerNumber);
                    GetHistory(PlayerId.FromOriginal((sbyte)playerNumber)).Add(diplomaticRelation, day: 0);
                }

                Player.LegacyRelations.Clear();
            }
        }
    }

    // Player.PAS:17, TDiplomaticRelationList.GetDiplomaticRelation on the legacy list. A player past
    // the legacy items is Unknown.
    private DiplomaticRelation GetLegacyRelation(int index) => index < Player.LegacyRelations.Count ? (DiplomaticRelation)Player.LegacyRelations[index] : DiplomaticRelation.Unknown;

    // Player.PAS:100
    public DiplomaticRelation GetDiplomaticRelation(PlayerId? player) => PlayerIdExtensions.ToOriginal(player) < _relations.Count ? (DiplomaticRelation)_relations[PlayerIdExtensions.ToOriginal(player)] : DiplomaticRelation.Unknown;

    // Player.PAS:107
    public void SetDiplomaticRelation(PlayerId? player, DiplomaticRelation value)
    {
        // The first relation set for a player grows the list, and the gap takes the list default, as TByteList.Put does.
        _relations.SetGrowing(PlayerIdExtensions.ToOriginal(player), value: (byte)value, fill: _relationsDefault);
        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (!strategicMap.Status.Contains(HexSpriteMapStatuses.Editting) && strategicMap.Day > 0)
        {
            GetHistory(player).Add(value, strategicMap.Day);
        }
    }

    // Player.PAS:114
    public DiplomaticRelationHistoryList GetHistory(PlayerId? player) => _history.GetChild<DiplomaticRelationHistoryList>(PlayerIdExtensions.ToOriginal(player) - 1);

    // Player.PAS:119
    public void ValidateHistory()
    {
        while (_history.Count + 1 < GetEngine().StrategicMap.Players.Count)
        {
            new DiplomaticRelationHistoryList(null) { Holder = CreationHolder() }.Owner = _history;
        }

        while (_history.Count + 1 > GetEngine().StrategicMap.Players.Count)
        {
            int count = _history.Count;
            _history.Children[count - 1]?.Dispose();
        }
    }
}
