// Translated from PowerNode.pas.
using System.Globalization;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.AI;
using Aow.Game.Combat;

using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using static Aow.Rtl.DelphiFormat;

namespace Aow.Game.World.Structures;

// State, PowerSource
public partial class PowerNode : PlayerStructure
{
    public PowerNode(CustomNode? owner) : base(owner)
    {
        _powerSource = new PlayerStructurePowerSource(null) { Holder = CreationHolder() };
        _powerSource.Setup(this);
    }

    // PowerNode.pas:64
    public new const int ClassId = 131_482;

    public States State { get; set; }

    private readonly PlayerStructurePowerSource _powerSource;

    // PowerNode.pas:58
    public override void Dispose()
    {
        base.Dispose();
        _powerSource.Dispose();
    }

    // PowerNode.pas:87
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        State = persister.Set("State", value: State);
    }

    // PowerNode.pas:131
    public override void Activate()
    {
        base.Activate();
        if (Player is not null)
        {
            _ = GetEngine().StrategicMap.Players.GetPlayers(Player).MagicControl.RegisterPowerSource(_powerSource);
        }
    }

    // PowerNode.pas:138
    public override void Deactivate()
    {
        if (Player is not null)
        {
            _ = GetEngine().StrategicMap.Players.GetPlayers(Player).MagicControl.UnregisterPowerSource(_powerSource);
        }

        base.Deactivate();
    }

    // PowerNode.pas:76
    public override void SetRazed(bool value)
    {
        if (value)
        {
            SetPlayer(null);
            State |= States.Razed;
        }
        else
        {
            State &= ~States.Razed;
        }

        ApplyStoredTerrainImage();
    }

    // PowerNode.pas:73
    public override bool GetRazed() => State.Contains(States.Razed);

    // PowerNode.pas:93
    public override string GetCurrentActivityText()
    {
        int power = GetPower();
        return Format(AbilityRules.TranslateResourceString(GetEngine(), S: s_generatingPowerFormat), args: [power.ToString(CultureInfo.InvariantCulture)]);
    }

    // PowerNode.pas:96
    public override void UpdateAITarget(in AITargetInfo info, ref AITargetData data)
    {
        switch (info.Mode)
        {
            case AITargetMode.Attack:
                if (info.Player != Player && !GetRazed())
                {
                    int priority = data.Priority;
                    if (Player == PlayerId.Independent)
                    {
                        priority = 50;
                    }
                    else
                    {
                        if (AbilityRules.ValidAttackRelation(info.Player, info.IndependentRelation, targetPlayer: Player, targetRace: 0, engine: GetEngine()))
                        {
                            priority = 50 - (GetEngine().StrategicMap.Players.GetPlayers(info.Player).Income / 2);
                            if (priority < 25)
                            {
                                priority = 25;
                            }

                            if (priority > 75)
                            {
                                priority = 75;
                            }
                        }
                    }

                    if (data.Priority < priority)
                    {
                        data.Priority = priority;
                    }
                }

                break;
            case AITargetMode.Raid:
            case AITargetMode.Recruit:
            case AITargetMode.Produce:
            case AITargetMode.Hunt:
            case AITargetMode.Fortify:
            case AITargetMode.Defend:
            case AITargetMode.GuardArea:
            case AITargetMode.AttackArmies:
            default:
                break;
        }
    }

    // PowerNode.pas:117
    public override void SetPlayer(PlayerId? player)
    {
        if (player != Player)
        {
            if (Status.Contains(MapObjectStatuses.Activated))
            {
                if (Player is not null)
                {
                    _ = GetEngine().StrategicMap.Players.GetPlayers(Player).MagicControl.UnregisterPowerSource(_powerSource);
                }

                base.SetPlayer(player);
                if (Player is not null)
                {
                    _ = GetEngine().StrategicMap.Players.GetPlayers(Player).MagicControl.RegisterPowerSource(_powerSource);
                }
            }
            else
            {
                base.SetPlayer(player);
            }
        }
    }

    // PowerNode.pas:67
    public override int GetPower() => !GetRazed() && !Building ? 10 : 0;

    // PowerNode.pas:145
    public override string GetCombatEventText(Battle combat)
    {
        return combat.CombatResult is CombatResult.Victory or CombatResult.NoDefenders
            ? AbilityRules.TranslateResourceString(GetEngine(), S: s_powerNodeBattleWonText)
            : "";
    }

    private static readonly string s_generatingPowerFormat = "Generating %s power";
    private static readonly string s_powerNodeBattleWonText = "Power Node captured";

    [Flags]
    public enum States : byte
    {
        None = 0,
        Razed = 1 << 0,
    }

    public new class Resource : PlayerStructureResource
    {
        public Resource(CustomNode? owner) : base(owner)
        {
            TerrainBound = false;
            Claimed = false;
            RazeDefenderBudget = 200;
            Razeable = true;
            RebuildGold = 50;
            RebuildDays = 2;
        }

        // PowerNode.pas:166
        public new const int ClassId = 131_483;

        // PowerNode.pas:169
        public override int ResourceUserClassId() => PowerNode.ClassId;

        // PowerNode.pas:163
        public override string ResourceEditName() => AbilityRules.TranslateResourceString(GetEngine(), S: s_powerNodeText);

        private static readonly string s_powerNodeText = "Power Node";

    }
}
