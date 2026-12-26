// Translated from Dungeon.pas.
using System.Globalization;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;

using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Draw;

using Aow.Game.Events;
using Aow.Game.Magic.Abilities;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using static Aow.Rtl.DelphiFormat;

namespace Aow.Game.World.Structures;

// Prisoners, PrisonersMode
public partial class Dungeon : ExplorationSite
{
    public Dungeon(CustomNode? owner) : base(owner)
    {
        _prisonersMode = DungeonPrisonersMode.Normal;
        Prisoners = new PrisonersArmy(null) { Holder = CreationHolder() };
    }

    // Dungeon.pas:108
    public new const int ClassId = 131_882;

    public PrisonersArmy Prisoners { get; }

    private DungeonPrisonersMode _prisonersMode;

    // Dungeon.pas:102
    public override void Dispose()
    {
        base.Dispose();
        Prisoners.Dispose();
    }

    // Dungeon.pas:114
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        persister.Object("Prisoners", objectValue: Prisoners);
        _prisonersMode = persister.Enum("PrisonersMode", value: _prisonersMode);
    }

    // Dungeon.pas:249. The prisoners come after the site's own handling and its defenders.
    protected internal override void ForEachForward(EngineNotice notice, Action<EngineObject> visit, Action runAfterChildren)
    {
        base.ForEachForward(notice, visit: visit, runAfterChildren: runAfterChildren);
        visit(Prisoners);
    }

    // Dungeon.pas:237
    public override void Activate()
    {
        base.Activate();
        Prisoners.Activate();
        // The items of a loaded save, as at an item site.
        Prisoners.Items.RegisterItems();
    }

    // Dungeon.pas:243
    public override void Deactivate()
    {
        Prisoners.Deactivate();
        base.Deactivate();
    }

    // Dungeon.pas:255
    public override ExecuteResult ExecuteTokenEvent(StructureTokenEvent tokenEvent, TokenExecutor executor)
    {
        ExecuteResult result = base.ExecuteTokenEvent(tokenEvent, executor);
        if (tokenEvent.Action == 1)
        {
            LiberatePrisoners(PlayerId.FromOriginal((sbyte)tokenEvent.Param));
            return ExecuteResult.Done;
        }

        return result;
    }

    // Dungeon.pas:231
    public override void NewDay()
    {
        base.NewDay();
        if (GetEngine().StrategicMap.Day == 1)
        {
            GeneratePrisoners();
        }
    }

    // Dungeon.pas:111
    public override bool Explored => Prisoners.Units.Count == 0;

    // Dungeon.pas:121. The original hands the prisoners to the battle, and an item has no place among them.
    public override void SetupCombat(Battle combat, ArmyHexSprite army)
    {
        base.SetupCombat(combat, army);
        combat.Items = Prisoners.Items;
    }

    // The items of a won battle lie on the hex of the dungeon, as after a battle in the open
    // (deviations.md section 171). An item that finds no place stays here.
    private void PlaceItemsOnMap()
    {
        StrategicMap map = GetEngine().StrategicMap;
        for (int i = Prisoners.Items.Count - 1; i >= 0; i--)
        {
            _ = Prisoners.Items[i].PlaceOnMap(map, x: HexX, y: HexY, level: HexLevel);
        }
    }

    // A save from before that rule can hold items in a dungeon that nobody can search again.
    internal void ReleaseItemsOfExploredDungeon()
    {
        if (Explored)
        {
            PlaceItemsOnMap();
        }
    }

    // Dungeon.pas:127
    public override void ExecuteSearchDone(CombatType combatType, CombatResult combatResult)
    {
        if (combatResult is CombatResult.Victory or CombatResult.NoDefenders)
        {
            PlaceItemsOnMap();
            // The army that searched the site stands on it.
            ArmyHexSprite armyHexSprite = Owner.GetArmyHexSprite()!;
            PrisonersJoinEventLog log = RefCountedInitialization.Run(
                () => new PrisonersJoinEventLog(null, holder: CreationHolder()),
                initialize: built =>
                {
                    built.Location = new MapCoordinate(HexX, HexY, HexLevel);
                    built.Player = armyHexSprite.Army.Player;
                    built.Selection = 255;
                    built.Gold = 0;
                    built.JoinMode = JoinMode.Default;
                    built.FirstUnitId = Prisoners.Units.GetUnit(0).UnitId;
                });
            RefCountedInitialization.HandOffAndRelease(log, handOff: () =>
            {
                foreach (Troop? troop in Prisoners.Units)
                {
                    log.UnitIds.Add(troop.UnitId);
                }

                if (Prisoners.Units.Count == 1)
                {
                    string liberatePrisonerMessage = AbilityRules.TranslateResourceString(GetEngine(), S: s_liberatePrisonerMessageText);
                    log.JoinMessage.Text = liberatePrisonerMessage;
                }
                else
                {
                    string liberatePrisonersMessage = AbilityRules.TranslateResourceString(GetEngine(), S: s_liberatePrisonersMessageText);
                    log.JoinMessage.Text = liberatePrisonersMessage;
                }

                _ = log.Execute(false, trigger: ExecuteTrigger.Event, done: null);
            });
        }
    }

    // Dungeon.pas:156
    public void GeneratePrisoners()
    {
        GetEngine().Random.Seed = GetEngine().StrategicMap.DefendersSeed;
        if (_prisonersMode == DungeonPrisonersMode.Random)
        {
            _prisonersMode = (DungeonPrisonersMode)(GetEngine().Random.Next(3) + 1);
        }

        int collectionIndex = GetResource<Resource>().PrisonerCollections.GetRandomCollection(GetEngine().Random);
        if (collectionIndex != -1)
        {
            UnitIndexList list = new();
            UnitIndexListCollection collections = GetResource<Resource>().PrisonerCollections;
            for (int i = collections.GetCollectionCount(collectionIndex) - 1; i >= 0; i--)
            {
                list.Items.Add(collections.GetU(collectionIndex, index: i));
            }

            _ = RandomUnits.FillWithRandomUnits(list, Prisoners.Units, level: 4, value: (int)_prisonersMode * 50, types: UnitTypes.Humanoid | UnitTypes.Creature | UnitTypes.Machine);
        }
    }

    // Dungeon.pas:178
    public void LiberatePrisoners(PlayerId? player)
    {
        LocationTextEventLog locationLog = RefCountedInitialization.Run(
            () => new LocationTextEventLog(null, holder: CreationHolder()),
            initialize: built =>
            {
                built.Player = GetPlayer();
                string name = GetName();
                built.Text = Format(AbilityRules.TranslateResourceString(GetEngine(), S: s_exploredFormat), args: [name]);
                built.SetLocation(level: HexLevel, y: HexY, x: HexX);
            });
        RefCountedInitialization.HandOffAndRelease(locationLog, handOff: () => EventLog.DistributeLocationEventLog(y: HexY, level: HexLevel, log: locationLog, player: player, x: HexX, execute: false));
        ArmyInfoEventLog armyLog = new(null, holder: CreationHolder());
        RefCountedInitialization.HandOffAndRelease(armyLog, handOff: () =>
        {
            armyLog.ArmyView.Setup(Prisoners, selection: 255);
            int hexX = HexX;
            armyLog.ArmyView.Location = armyLog.ArmyView.Location with { X = (sbyte)hexX };
            int hexY3 = HexY;
            armyLog.ArmyView.Location = armyLog.ArmyView.Location with { Y = (sbyte)hexY3 };
            int hexLevel3 = HexLevel;
            armyLog.ArmyView.Location = armyLog.ArmyView.Location with { MapLevel = (sbyte)hexLevel3 };
            armyLog.Selection = 255;
            armyLog.Player = GetPlayer();
            armyLog.Title = AbilityRules.TranslateResourceString(GetEngine(), S: PrisonerLiberationText);
            armyLog.Description = "";
            Hero? hero = Prisoners.Hero(255, types: HeroTypes.Hero);
            if (hero is null)
            {
                if (Prisoners.Units.Count == 1)
                {
                    armyLog.Text = AbilityRules.TranslateResourceString(GetEngine(), S: s_onePrisonerLiberatedText);
                    string playerName = GetEngine().StrategicMap.Players.GetPlayers(player).GetName();
                    string format = Format(AbilityRules.TranslateResourceString(GetEngine(), S: s_afterLiberationOneUnitJoinedForcesFormat), args: [playerName]);
                    armyLog.Messages.Text = format;
                }
                else
                {
                    int count = Prisoners.Units.Count;
                    armyLog.Text = Format(AbilityRules.TranslateResourceString(GetEngine(), S: s_prisonersLiberatedFormat), args: [count.ToString(CultureInfo.InvariantCulture)]);
                    int prisonerCount = Prisoners.Units.Count;
                    string playerName = GetEngine().StrategicMap.Players.GetPlayers(player).GetName();
                    string format = Format(AbilityRules.TranslateResourceString(GetEngine(), S: s_afterLiberationUnitsJoinedForcesFormat), args: [prisonerCount, playerName]);
                    armyLog.Messages.Text = format;
                }
            }
            else
            {
                armyLog.Text = Format(AbilityRules.TranslateResourceString(GetEngine(), S: s_liberatedFormat), args: [hero.HeroName]);
                string playerName = GetEngine().StrategicMap.Players.GetPlayers(player).GetName();
                string format = Format(AbilityRules.TranslateResourceString(GetEngine(), S: s_afterLiberationJoinedForcesFormat), args: [hero.HeroName, playerName]);
                armyLog.Messages.Text = format;
            }
            EventLog.DistributeLocationEventLog(y: HexY, level: HexLevel, log: armyLog, player: null, x: HexX, execute: false);
        });
        ArmyHexSprite armyHexSprite = new(null) { Holder = CreationHolder() };
        try
        {
            using (armyHexSprite.Army.BeginUpdate())
            {
                armyHexSprite.Army.SetPlayer(player);
                _ = armyHexSprite.Army.AddUnits(Prisoners.Units);
                _ = armyHexSprite.Place(mapLevel: HexLevel, y: HexY, x: HexX, mode: ArmyPlaceModes.Safe | ArmyPlaceModes.ScanArea);
                armyHexSprite.Activate();
            }
        }
        catch when (armyHexSprite.OwnerOrNull is null && armyHexSprite.ArmyOrNull is not null)
        {
            armyHexSprite.GiveUnitsBack(Prisoners);
            throw;
        }
    }

    private static readonly string s_afterLiberationOneUnitJoinedForcesFormat = "After liberation 1 unit joined the forces of %s";
    private static readonly string s_afterLiberationJoinedForcesFormat = "After liberation %s joined the forces of %s";
    private static readonly string s_afterLiberationUnitsJoinedForcesFormat = "After liberation %d units joined the forces of %s";
    private static readonly string s_liberatePrisonerMessageText = "In gratitude for rescue, the captive offers to join you. Do you accept?";
    private static readonly string s_liberatePrisonersMessageText = "Grateful to be rescued, the captives offer to join you. Do you accept?";
    private static readonly string s_onePrisonerLiberatedText = "1 prisoner liberated";

    internal static string PrisonerLiberationText { get; } = "Prisoner Liberation";

    private static readonly string s_exploredFormat = "%s explored";
    private static readonly string s_liberatedFormat = "%s liberated";
    private static readonly string s_prisonersLiberatedFormat = "%s prisoners liberated";

    // PrisonerCollections
    public new class Resource(CustomNode? owner) : ExplorationSiteResource(owner)
    {

        // Dungeon.pas:280
        public new const int ClassId = 131_883;

        public UnitIndexListCollection PrisonerCollections { get; } = new UnitIndexListCollection();

        // Dungeon.pas:271
        public override void Dispose()
        {
            PrisonerCollections.Dispose();
            base.Dispose();
        }

        // Dungeon.pas:286
        public override void PersistFields(IPersister persister)
        {
            base.PersistFields(persister);
            persister.UnitIndexListCollection(name: "PrisonerCollections", collection: PrisonerCollections);
        }

        // Dungeon.pas:283
        public override int ResourceUserClassId() => Dungeon.ClassId;

        // Dungeon.pas:277
        public override string ResourceEditName() => AbilityRules.TranslateResourceString(GetEngine(), S: s_dungeonText);

        private static readonly string s_dungeonText = "Dungeon";

    }
}

public enum DungeonPrisonersMode : byte
{
    UserDefined = 0, Low = 1, Normal = 2, High = 3, Random = 4
}
