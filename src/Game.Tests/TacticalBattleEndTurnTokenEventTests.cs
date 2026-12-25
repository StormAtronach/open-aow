using Aow.Engine;
using Aow.Formats.Tree;
using Aow.Game.Audio;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Magic.Abilities;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

// A loaded combat whose turn order is empty keeps the stored default. Ending the turn wraps to
// index 0 and reads that default, as TByteList.Get did, and NewTurn receives it (issue 456).
[Collection("Engine")]
[EngineState]
public sealed class TacticalBattleEndTurnTokenEventTests
{
    [Fact]
    public void EmptyLoadedTurnOrderReachesNewTurnOnTheStoredDefault()
    {
        IDisposable mapScope = EngineFixture.UseMap(EngineFixture.Engine.StrategicMapOrNull);
        IDisposable combatScope = EngineFixture.UseCombatMap(EngineFixture.Engine.CombatMapOrNull);
        SoundSystem? previousSystem = AudioHost.SoundSystem;
        StrategicMap? strategicMap = null;
        CombatMap? combatMap = null;
        TacticalBattle? battle = null;
        bool isSynchronized = false;
        try
        {
            AudioHost.SoundSystem = null;
            strategicMap = new StrategicMap(null, holder: EngineFixture.Engine);
            EngineFixture.SetMap(strategicMap);
            Player? independentPlayer = strategicMap.Players.GetPlayers(0);
            Assert.NotNull(independentPlayer);
            independentPlayer.PlayerType = PlayerType.Cpu1;
            TokenManager manager = strategicMap.TokenManager ?? throw new InvalidOperationException("The map has no token manager.");
            manager.TokenExecutor.AddTokenControl(manager.CreateTokenControl(PlayerId.FromOriginal(0)));
            strategicMap.SynchronizeBegin();
            isSynchronized = true;

            combatMap = new CombatMap(null, holder: EngineFixture.Engine)
            {
                ExplorationEnabled = false,
            };
            battle = new TacticalBattle(null) { Holder = EngineFixture.Engine };
            combatMap.SetCombat(battle);
            CombatUnit createdUnit = new(battle.CombatData.CombatObjects);
            createdUnit.SetCombatPlayer(2);

            EnginePersistableFactory factory = new(EngineFixture.Engine);
            ObjectNode node = TreeWriter.Write(battle.CombatData, factory: factory);
            TreeReader.Read(WithStoredTurnOrder(node, storedDefault: 2), objectValue: battle.CombatData, factory: factory);

            Assert.Empty(battle.CombatData.TurnOrder);
            Assert.Equal((byte)2, actual: battle.CombatData.TurnOrderDefault);
            CombatUnit loadedUnit = Assert.IsType<CombatUnit>(battle.CombatData.GetObjects(0));
            Assert.Equal((sbyte)2, actual: loadedUnit.CombatPlayer);
            // The loaded unit has no troop, so it is not enabled. A live troop makes the end-turn
            // search stop on combat player 2, which is the stored default.
            Troop troop = new(null) { Holder = EngineFixture.Engine };
            loadedUnit.SetUnit(troop);
            Assert.True(loadedUnit.GetEnabled());
            // NewTurn reads each combat player as TacticalBattlePlayer, including index 2.
            _ = new TacticalBattlePlayer(battle.CombatData.Players);
            _ = new TacticalBattlePlayer(battle.CombatData.Players);
            _ = new TacticalBattlePlayer(battle.CombatData.Players);

            sbyte? startedPlayerIndex = null;
            combatMap.TurnChanged += (_, args) => startedPlayerIndex = args.PlayerIndex;
            using TacticalBattleEndTurnTokenEvent tokenEvent = new(null) { Holder = EngineFixture.Engine };
            Assert.Equal(ExecuteResult.Done, actual: tokenEvent.Execute(manager.TokenExecutor));
            Assert.Equal((sbyte)2, actual: combatMap.CurrentCombatPlayer);
            Assert.Equal((sbyte?)2, actual: startedPlayerIndex);
        }
        finally
        {
            if (isSynchronized)
            {
                strategicMap?.SynchronizeEnd();
            }
            AudioHost.SoundSystem = previousSystem;
            combatMap?.Dispose();
            battle?.Dispose();
            strategicMap?.Dispose();
            combatScope.Dispose();
            mapScope.Dispose();
        }
    }

    private static ObjectNode WithStoredTurnOrder(ObjectNode sourceNode, byte storedDefault)
    {
        ObjectNode rewrittenNode = new(sourceNode.ClassName, slot: sourceNode.Slot);
        bool isReplaced = false;
        foreach ((string name, TreeValue value) in sourceNode.Members)
        {
            if (name == "TurnOrder")
            {
                rewrittenNode.Add(name, value: new DefaultListNode(1, defaultValue: storedDefault, items: []));
                isReplaced = true;
            }
            else
            {
                rewrittenNode.Add(name, value: value);
            }
        }

        Assert.True(isReplaced);
        return rewrittenNode;
    }
}
