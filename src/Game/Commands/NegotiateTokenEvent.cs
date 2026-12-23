// Translated from AoWE.pas.
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.Events;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;

namespace Aow.Game.Commands;

// Gold, Offer, X/Y/L, ArmyId, Player, OwnerPlayer, ArmyHexSprite, Object, MovePoints, Selection, Mode,
// Result, EventLogID
public class NegotiateTokenEvent(CustomNode? owner) : TokenEvent(owner)
{

    // Diplomacy.pas:133
    public new const int ClassId = 135_431;

    public int Gold { get; set; }
    public NegotiateOffer Offer { get; set; }
    public MapCoordinate Location { get; set; }
    public ArmyId? ArmyId { get; set; }
    public PlayerId? Player { get; set; } = PlayerId.Independent;

    private PlayerId? _ownerPlayer = PlayerId.Independent;

    public ArmyHexSprite? ArmyHexSprite { get; private set; }

    public NegotiateObject Object { get; set; }
    public int MovePoints { get; set; }

    private int _selection;
    private MoveArmyTokenEvent? _acceptMove;
    private MoveArmyTokenEvent? _rejectMove;

    public NegotiateModes Mode { get; set; } = NegotiateModes.AttackOnReject | NegotiateModes.MoveOnAccept;
    public NegotiateResult Result { get; set; }
    public int EventLogId { get; set; } = -1;

    // Diplomacy.pas:124
    public override void Dispose()
    {
        ReleasePreparedMoves();
        ArmyId? id = ArmyId;
        id?.Dispose();

        base.Dispose();
    }

    // Diplomacy.pas:138
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        Gold = persister.Int32("Gold", value: Gold);
        Offer = persister.Enum("Offer", value: Offer);
        Location = persister.Coordinate(name: "Location", value: Location, width: CoordinateWidth.Byte);
        Player = persister.OptionalPlayer(name: "Player", value: Player, width: IdWidth.UnsignedByte, fallback: 0);
        _ownerPlayer = persister.OptionalPlayer("OwnerPlayer", value: _ownerPlayer, width: IdWidth.Byte, fallback: 0);
        Object = persister.Enum("Object", value: Object);
        MovePoints = persister.Int32("MovePoints", value: MovePoints);
        // Delphi TNegotiateTE.FData1 and FData2 (ids 39 and 40) are always 0 (omitted) and never read.
        persister.Skip("Data1");
        persister.Skip("Data2");
        Mode = persister.Set("Mode", value: Mode);
        Result = persister.Enum("Result", value: Result);
        ArmyId = persister.Created("ArmyId", objectValue: ArmyId);
        EventLogId = persister.Int32("EventLogId", value: EventLogId, fallback: -1);
    }

    // Diplomacy.pas:247
    public override ExecuteResult Execute(TokenExecutor executor)
    {
        try
        {
            bool isValid = Validate();
            if (isValid)
            {
                isValid = PrepareAnswer();
            }

            executor.ReportValidated(this, isValid: isValid);
            if (isValid)
            {
                _ = GetEngine().StrategicMap.MapContainer.GetField(Location.X, Location.Y, Location.MapLevel)
                    .Ask<INegotiationParty, bool>((party, visit) => party.IncomingNegotiateOffer(this, visit: visit));
            }

            return ExecuteResult.Done;
        }
        finally
        {
            ReleasePreparedMoves();
        }
    }

    private bool PrepareAnswer()
    {
        ReleasePreparedMoves();
        if (Result == NegotiateResult.Accept && !CanPay())
        {
            return false;
        }

        if (Result == NegotiateResult.Accept && ArmyHexSprite is not null && Mode.Contains(NegotiateModes.MoveOnAccept))
        {
            _acceptMove = CreateMove(MoveAction.Combine);
            return _acceptMove is not null;
        }

        if (Result == NegotiateResult.Reject && Offer == NegotiateOffer.ForceOffer && ArmyHexSprite is not null && Mode.Contains(NegotiateModes.AttackOnReject))
        {
            _rejectMove = CreateMove(MoveAction.Attack);
            return _rejectMove is not null;
        }

        return true;
    }

    private bool CanPay() => GetEngine().StrategicMap.Players.GetPlayers(Player).Gems >= Gold;

    private MoveArmyTokenEvent? CreateMove(MoveAction action)
    {
        using MovePath path = [];
        _ = path.AddMapCoordinate(Location.X, Location.Y, Location.MapLevel);
        // PrepareAnswer calls this only after it has tested the sprite.
        _ = path.AddMapCoordinate(y: ArmyHexSprite!.HexY, x: ArmyHexSprite!.HexX, mapLevel: ArmyHexSprite!.HexLevel);
        path.List[0] = path.List[0] with { MoveCost = (sbyte)MovePoints };
        // Execute refuses an impossible answer before any target effect (deviations.md section 110).
        return ArmyHexSprite.CreateArmyMoveTokenEvent(ArmyHexSprite!, _selection, path, action, mode: ArmyMoveModes.SelectEndLocation);
    }

    // Diplomacy.pas:158
    public override bool Validate()
    {
        ArmyId? id = ArmyId;
        bool result;
        if (id is not null)
        {
            ArmyHexSprite? armyHexSprite = ArmyHexSprite;
            result = id.RetrieveArmy(ref armyHexSprite, ref _selection);
            ArmyHexSprite = armyHexSprite;
        }
        else
        {
            result = true;
        }

        return result && Location.X != -1 && (byte)PlayerIdExtensions.ToOriginal(GetEngine().StrategicMap.MapContainer.GetField(Location.X, Location.Y, Location.MapLevel).GetPlayer()) == (byte)PlayerIdExtensions.ToOriginal(_ownerPlayer);
    }

    // Diplomacy.pas:192
    public virtual void Accept()
    {
        try
        {
            if (!CanPay())
            {
                return;
            }

            if (ArmyHexSprite is not null && Mode.Contains(NegotiateModes.MoveOnAccept) && _acceptMove is null)
            {
                _acceptMove = CreateMove(MoveAction.Combine);
                if (_acceptMove is null)
                {
                    return;
                }
            }

            StrategicMap strategicMap = GetEngine().StrategicMap;
            Player? player = strategicMap.Players.GetPlayers(Player);
            strategicMap.Players.GetPlayers(Player).SetGems(player.Gems - Gold);
            if (EventLogId != -1)
            {
                StrategicMap engineStrategicMap = GetEngine().StrategicMap;
                EventLog? log = engineStrategicMap.Players.GetPlayers(Player).EventLogbook.FindId(EventLogId);
                if (log is not null)
                {
                    engineStrategicMap.Players.GetPlayers(Player).EventLogbook.RemoveEvent(log);
                }
            }

            HandOffPreparedMove(ref _acceptMove);
        }
        finally
        {
            ReleasePreparedMoves();
        }
    }

    // Diplomacy.pas:226
    public virtual void Reject()
    {
        try
        {
            if (Offer == NegotiateOffer.ForceOffer && ArmyHexSprite is not null && Mode.Contains(NegotiateModes.AttackOnReject))
            {
                ReleaseMove(ref _acceptMove);
                if (_rejectMove is null)
                {
                    _rejectMove = CreateMove(MoveAction.Attack);
                    if (_rejectMove is null)
                    {
                        return;
                    }
                }

                HandOffPreparedMove(ref _rejectMove);
            }
        }
        finally
        {
            ReleasePreparedMoves();
        }
    }

    private void HandOffPreparedMove(ref MoveArmyTokenEvent? prepared)
    {
        MoveArmyTokenEvent? move = prepared;
        if (move is null)
        {
            return;
        }

        prepared = null;
        RefCountedInitialization.HandOffAndRelease(move, handOff: () => _ = GetEngine().StrategicMap.TokenManager.TokenExecutor.InsertExecuteEvent(move));
    }

    private void ReleasePreparedMoves()
    {
        try
        {
            ReleaseMove(ref _acceptMove);
        }
        finally
        {
            ReleaseMove(ref _rejectMove);
        }
    }

    private static void ReleaseMove(ref MoveArmyTokenEvent? prepared)
    {
        MoveArmyTokenEvent? move = prepared;
        prepared = null;
        if (move is not null)
        {
            _ = move.Release();
        }
    }

    public enum NegotiateOffer : byte
    {
        OfferBribe = 0, ForceOffer = 1
    }

    public enum NegotiateResult : byte
    {
        Unknown = 0, Accept = 1, Reject = 2
    }
}
