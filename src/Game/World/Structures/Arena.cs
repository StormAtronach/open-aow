// Translated from Arena.pas.
using System.Globalization;
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Events;
using Aow.Game.Magic.Abilities;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Rtl;
using static Aow.Rtl.DelphiFormat;

namespace Aow.Game.World.Structures;

public partial class Arena(CustomNode? owner) : Structure(owner)
{

    // Arena.pas:95
    public new const int ClassId = 133_276;

    // Arena.pas:212
    public override ArenaTokenEvent CreateTokenEvent()
        => RefCountedInitialization.Run(
            () => new ArenaTokenEvent(null),
            initialize: built => built.Holder = CreationHolder());

    // Arena.pas:135
    public override ExecuteResult ExecuteTokenEvent(StructureTokenEvent tokenEvent, TokenExecutor executor)
    {
        ExecuteResult result = base.ExecuteTokenEvent(tokenEvent, executor);
        if (tokenEvent.Action == 1)
        {
            // Arena.CreateTokenEvent constructs ArenaTokenEvent for Arena actions.
            ArenaTokenEvent arenaTokenEvent = (ArenaTokenEvent)tokenEvent;
            string errorText = "";
            if (CanTrainUnits(PlayerId.FromOriginal((sbyte)tokenEvent.Param), unitIds: arenaTokenEvent.UnitIds, ref errorText))
            {
                for (int i = 0, last = arenaTokenEvent.UnitIds.Count - 1; i <= last; i++)
                {
                    int unitId = arenaTokenEvent.UnitIds[i];
                    StrategicMap strategicMap = GetEngine().StrategicMap;
                    Troop? troop = strategicMap.UnitControl.FindUnitInPlay(unitId);
                    if (troop is not null)
                    {
                        Player? player = strategicMap.Players.GetPlayers(tokenEvent.Param);
                        int unitTrainCost = UnitTrainCost(troop);
                        strategicMap.Players.GetPlayers(tokenEvent.Param).SetGems(player.Gems - unitTrainCost);
                        ExecuteTrainUnit(troop);
                    }
                }

                if (PlayerIdExtensions.ToOriginal(GetEngine().StrategicMap.SeatedPlayer) == tokenEvent.Param)
                {
                    if (arenaTokenEvent.UnitIds.Count == 1)
                    {
                        string oneUnitTrained = AbilityRules.TranslateResourceString(GetEngine(), S: s_oneUnitTrainedText);
                        GetEngine().StrategicMap.ShowMessage(oneUnitTrained);
                    }
                    else
                    {
                        string format = Format(AbilityRules.TranslateResourceString(GetEngine(), S: s_unitsTrainedFormat), args: [arenaTokenEvent.UnitIds.Count.ToString(CultureInfo.InvariantCulture)]);
                        GetEngine().StrategicMap.ShowMessage(format);
                    }
                }
            }
        }

        return result;
    }

    // Arena.pas:98
    public override bool CanDoubleClick() => CanEnter(GetEngine().StrategicMap.SeatedPlayer);

    // Arena.pas:101
    public int UnitTrainCost(Troop? troop)
    {
        if (troop is Hero)
        {
            // { The original rejects heroes, although ExecuteTrainUnit supports them. }
            return -1;
        }

        return troop is Unit unitLocal && unitLocal.GetRank() != Unit.Rank.Gold ? (unitLocal.GetNextLevelExperience() - troop.GetExperience()) * 5 : -1;
    }

    // Arena.pas:116
    public void ExecuteTrainUnit(Troop troop)
    {
        if (troop is Hero)
        {
            Troop hero = troop;
            hero.SetExperience(hero.GetNextLevelExperience());
            hero.Changed();

            return;
        }

        if (troop is Unit)
        {
            Troop troopLocal = troop;
            troopLocal.SetExperience(troopLocal.GetNextLevelExperience());
            troopLocal.Changed();
        }
    }

    // Arena.pas:159
    public bool CanTrainUnits(PlayerId? player, List<int> unitIds, ref string errorText)
    {
        bool result;
        if (unitIds.Count != 0)
        {
            int totalCost = 0;
            int index = unitIds.Count;
            result = true;
            while (result && index != 0)
            {
                index -= 1;
                int unitId = unitIds[index];
                Troop? troop = GetEngine().StrategicMap.UnitControl.FindUnitInPlay(unitId);
                if (troop is not null)
                {
                    int cost = UnitTrainCost(troop);
                    if (cost != -1)
                    {
                        totalCost += cost;
                    }
                    else
                    {
                        result = false;
                    }
                }
                else
                {
                    result = false;
                }
            }

            if (result)
            {
                if (GetEngine().StrategicMap.Players.GetPlayers(player).Gems >= totalCost)
                {
                    return true;
                }
                else
                {
                    result = false;
                    errorText = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.NotEnoughGoldText);
                }
            }
        }
        else
        {
            result = false;
            errorText = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.NoUnitSelectedText);
        }

        return result;
    }

    // Arena.pas:194
    public bool TrainUnits(PlayerId? player, List<int> units, out string errorText)
    {
        errorText = "";
        if (CanTrainUnits(player, unitIds: units, ref errorText) && !GetEngine().StrategicMap.Players.GetPlayers(player).GetBusy())
        {
            // The initialization below sets it.
            TokenControl? eventControl = null;
            ArenaTokenEvent tokenEvent = RefCountedInitialization.Run(
                CreateTokenEvent,
                initialize: built =>
                {
                    SetupTokenEvent(built);
                    built.UnitIds.Clear();
                    built.UnitIds.AddRange(units);
                    built.Param = PlayerIdExtensions.ToOriginal(player);
                    built.Action = 1;
                    eventControl = GetEngine().StrategicMap.TokenManager.GetTokenControl(player);
                });
            RefCountedInitialization.HandOffAndRelease(tokenEvent, handOff: () => eventControl!.AddEvent(tokenEvent));
            return true;
        }
        else
        {
            return false;
        }
    }

    // Arena.pas:215
    public bool CanEnter(PlayerId? player)
    {
        ArmyHexSprite? armyHexSprite = Owner.GetArmyHexSprite();
        return armyHexSprite is not null && armyHexSprite.Army.Player == player;
    }

    // Arena.pas:223
    public bool Enter()
    {
        if (CanEnter(GetEngine().StrategicMap.SeatedPlayer))
        {
            EnterArenaEventLog log = RefCountedInitialization.Run(
                () => new EnterArenaEventLog(null, holder: CreationHolder()),
                initialize: built =>
                {
                    built.Arena = this;
                });
            RefCountedInitialization.HandOffAndRelease(log, handOff: () =>
            {
                // CanEnter has found the army.
                ArmyHexSprite armyHexSprite = Owner.GetArmyHexSprite()!;
                for (int i = 0, last = armyHexSprite.Army.Units.Count - 1; i <= last; i++)
                {
                    Troop? troop = armyHexSprite.Army.Units.GetUnit(i);
                    log.UnitIds.Add(troop.UnitId);
                    if (UnitTrainCost(armyHexSprite.Army.Units.GetUnit(i)) != -1)
                    {
                        log.Trainable = (log.Trainable | (1 << i)).TruncateToByte();
                    }
                }

                _ = log.Execute(true, trigger: ExecuteTrigger.User, done: null);
            });
            return true;
        }
        else
        {
            return false;
        }
    }

    private static readonly string s_oneUnitTrainedText = "1 unit trained";
    private static readonly string s_unitsTrainedFormat = "%s units trained";

    public new class Resource : StructureResource
    {
        public Resource(CustomNode? owner) : base(owner) => CastsShadow = true;

        // Arena.pas:253
        public new const int ClassId = 133_277;

        // Arena.pas:256
        public override int ResourceUserClassId() => Arena.ClassId;

        // Arena.pas:250
        public override string ResourceEditName() => AbilityRules.TranslateResourceString(GetEngine(), S: s_arenaText);

        private static readonly string s_arenaText = "Arena";

    }
}
