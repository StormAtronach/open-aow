// Translated from AoWE.pas.
using Aow.Engine.Nodes;
using Aow.Game.AI;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Magic.Abilities;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;

namespace Aow.Game.Events;

// { Interface declaration run owned by P2. }
public partial class HeroJoinEventLog(CustomNode? owner, EngineObject holder) : JoinEventLog(owner, holder: holder)
{
    public new const int ClassId = 131_828;

    // Hero.PAS:116
    public override bool Execute(bool immediate, ExecuteTrigger trigger, ExecuteDoneEvent? done)
    {
        UnitControl? unitControl = GetEngine().StrategicMap.UnitControl;
        Hero? hero = unitControl.FindUnit<Hero>(FirstUnitId);
        if (hero is not null && hero.Player == PlayerId.Independent && hero.OfferToJoin(Player))
        {
            bool executeNow = trigger == ExecuteTrigger.User;
            executeNow = executeNow || (GetEngine().StrategicMap.PlayMode == PlayMode.Turn && GetEngine().Registry.GetClassicWindowPopupEvents().Contains(WindowPopupEvents.HeroJoin));
            executeNow = executeNow || (GetEngine().StrategicMap.PlayMode == PlayMode.Simultaneous && GetEngine().Registry.GetSimultaneousWindowPopupEvents().Contains(WindowPopupEvents.HeroJoin));
            return executeNow && base.Execute(immediate, trigger, done);
        }
        else
        {
            return false;
        }
    }

    // Hero.PAS:148
    public override bool Accept(ref string errorText)
    {
        bool result = base.Accept(ref errorText);
        if (result && !GetEngine().StrategicMap.Players.GetPlayers(Player).GetBusy())
        {
            StrategicMap strategicMap = GetEngine().StrategicMap;
            // The dialog and ExecuteAI look up the hero before they accept.
            Troop troop = strategicMap.UnitControl.FindUnit(FirstUnitId)!;
            MapCoordinate unitLocation = troop.GetLocation();
            int locationX = unitLocation.X;
            int locationY = unitLocation.Y;
            int locationMapLevel = unitLocation.MapLevel;
            MapCoordinate location = new((sbyte)locationX, (sbyte)locationY, (sbyte)locationMapLevel);
            // The initialize step below sets it.
            TokenControl tokenEventControl = null!;
            NegotiateTokenEvent tokenEvent = RefCountedInitialization.Run(
                () => new NegotiateTokenEvent(null),
                initialize: built =>
                {
                    built.Holder = CreationHolder();
                    built.Player = Player;
                    built.Object = NegotiateObject.Army;
                    built.Gold = Gold;
                    built.Offer = NegotiateTokenEvent.NegotiateOffer.OfferBribe;
                    built.Location = new MapCoordinate(unchecked((sbyte)(byte)location.X), unchecked((sbyte)(byte)location.Y), unchecked((sbyte)(byte)location.MapLevel));
                    built.Mode = NegotiateModes.None;
                    built.Result = NegotiateTokenEvent.NegotiateResult.Accept;
                    built.EventLogId = JoinIndex;
                    tokenEventControl = strategicMap.TokenManager.GetTokenControl(Player);
                });
            RefCountedInitialization.HandOffAndRelease(tokenEvent, handOff: () => tokenEventControl.AddEvent(tokenEvent));
        }

        return result;
    }

    // Hero.PAS:132
    // The AI reaches this through THeroEmergeEventLog.ExecuteAI(), not through the virtual
    // ExecuteAI(sbyte) of 9.6-3, which this class leaves as the no-op (AI.pas:1626 never
    // dispatched on it).
    public bool ExecuteAI()
    {
        Hero? hero = GetEngine().StrategicMap.UnitControl.FindUnit<Hero>(FirstUnitId);
        if (hero is not null && hero.Player == PlayerId.Independent && hero.OfferToJoin(Player))
        {
            StrategicMap strategicMap = GetEngine().StrategicMap;
            Player? ownPlayer = strategicMap.Players.GetPlayers(Player);
            if (strategicMap.Players.GetPlayers(Player).AIBudget.RequestBudgetExpense(Gold, mana: 0, budget: ownPlayer.AIBudget.DefaultBudget, usePool: true))
            {
                string errorText = "";
                if (Accept(ref errorText))
                {
                    StrategicMap engineStrategicMap = GetEngine().StrategicMap;
                    Player? ownPlayerForExpense = engineStrategicMap.Players.GetPlayers(Player);
                    _ = engineStrategicMap.Players.GetPlayers(Player).AIBudget.BudgetExpenseMade(Gold, mana: 0, budget: ownPlayerForExpense.AIBudget.DefaultBudget, mode: AIBudgetManager.ExpenseMode.BudgetThenPool);
                }

                return true;
            }
        }

        return false;
    }
}
