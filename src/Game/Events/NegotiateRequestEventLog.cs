#nullable disable warnings
// Translated from AoWE.pas.
using Aow.Engine.Nodes;
using Aow.Formats.Tree;

using Aow.Game.Combat;
using Aow.Game.Commands;

using Aow.Game.Session;

using Aow.Game.Units;

using Aow.Game.World.Map;

namespace Aow.Game.Events;

// Hex, MovePoints, ArmyId, Object. inherited join fields
public partial class NegotiateRequestEventLog(CustomNode? owner, EngineObject holder) : JoinEventLog(owner, holder: holder)
{

    // Diplomacy.pas:279
    public new const int ClassId = 131_814;

    // JoinEventLog already stores a packed Location, so this hex is Hex.
    public MapCoordinate Hex { get; set; }

    public int MovePoints { get; set; }

    public ArmyId? ArmyId { get; set; }
    public NegotiateObject Object { get; set; }

    // Diplomacy.pas:270
    public override void Dispose()
    {
        ArmyId? id = ArmyId;
        id?.Dispose();

        base.Dispose();
    }

    // Diplomacy.pas:284
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        Hex = persister.Coordinate(name: "Hex", value: Hex, width: CoordinateWidth.Byte);
        Object = persister.Enum("Object", value: Object);
        // Delphi TNegotiateRequestEventLog.FData1 and FData2 (ids 44 and 45) are always 0 (omitted) and never read.
        persister.Skip("Data1");
        persister.Skip("Data2");
        ArmyId = persister.Created("ArmyId", objectValue: ArmyId);
    }

    // Diplomacy.pas:320
    public override bool Accept(ref string errorText)
    {
        bool result = base.Accept(ref errorText);
        if (result)
        {
            StrategicMap strategicMap = GetEngine().StrategicMap;
            if (strategicMap.Players.GetPlayers(Player).PlayerType == PlayerType.Human && strategicMap.Players.GetPlayers(Player).GetBusy())
            {
                return result;
            }

            NegotiateTokenEvent tokenEvent = CreateNegotiateTokenEvent();
            RefCountedInitialization.HandOffAndRelease(tokenEvent, handOff: () =>
            {
                tokenEvent.Gold = Gold;
                tokenEvent.Offer = NegotiateTokenEvent.NegotiateOffer.OfferBribe;
                tokenEvent.Result = NegotiateTokenEvent.NegotiateResult.Accept;
                GetEngine().StrategicMap.TokenManager.TokenControls[Player].AddEvent(tokenEvent);
            });
            return true;
        }

        return result;
    }

    // Diplomacy.pas:359
    public override bool Cancel() => true;

    // Diplomacy.pas:339
    public override bool Reject(ref string errorText)
    {
        bool result = base.Reject(ref errorText);
        if (result)
        {
            StrategicMap strategicMap = GetEngine().StrategicMap;
            if (strategicMap.Players.GetPlayers(Player).PlayerType == PlayerType.Human && strategicMap.Players.GetPlayers(Player).GetBusy())
            {
                return result;
            }

            NegotiateTokenEvent tokenEvent = CreateNegotiateTokenEvent();
            RefCountedInitialization.HandOffAndRelease(tokenEvent, handOff: () =>
            {
                tokenEvent.Gold = 0;
                tokenEvent.Offer = NegotiateTokenEvent.NegotiateOffer.ForceOffer;
                tokenEvent.Result = NegotiateTokenEvent.NegotiateResult.Reject;
                GetEngine().StrategicMap.TokenManager.TokenControls[Player].AddEvent(tokenEvent);
            });
            return true;
        }

        return result;
    }

    // Diplomacy.pas:296
    public virtual NegotiateTokenEvent CreateNegotiateTokenEvent()
    {
        return RefCountedInitialization.Run(
            () => new NegotiateTokenEvent(null),
            initialize: built =>
            {
                built.Holder = CreationHolder();
                built.Player = Player;
                built.Object = Object;
                built.Location = new MapCoordinate(unchecked((sbyte)(byte)Hex.X), unchecked((sbyte)(byte)Hex.Y), unchecked((sbyte)(byte)Hex.MapLevel));
                ArmyId? id = ArmyId;
                if (id is not null)
                {
                    built.ArmyId = id.Copy<ArmyId>(GetEngine());
                    built.MovePoints = MovePoints;
                }
                else
                {
                    built.ArmyId = null;
                }
            });
    }

    public override bool Execute(bool immediate, ExecuteTrigger trigger, ExecuteDoneEvent? done) => trigger == 0 && GetEngine().StrategicMap.SeatedPlayer == Player && base.Execute(immediate, trigger, done);
}
