#nullable disable warnings
// Translated from BehaviorAG.pas.
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;

namespace Aow.Game.AI.Groups;

public class ExpanderAIGroupControl(CustomNode owner) : BehaviorAIGroupControl(owner)
{

    // BehaviorAG.pas:511
    public override void ProcessStates()
    {
        switch (State)
        {
            case 0:
                AIGroupDefenseControl defense = RefCountedInitialization.Run(
                    () => new AIGroupDefenseControl(null)
                    {
                        DefendMode = AIGroupDefenseControl.GroupDefendMode.Split
                    },
                    initialize: built => built.Holder = CreationHolder());
                RefCountedInitialization.HandOffAndRelease(defense, handOff: () => ActivatePlugin(defense));
                State += 1;
                break;
            case 1:
                Targets.Clear();
                AIGroupTargetFinder finder = RefCountedInitialization.Run(
                    () => new AIGroupTargetFinder(null),
                    initialize: built => built.Holder = CreationHolder());
                RefCountedInitialization.HandOffAndRelease(finder, handOff: () =>
                {
                    _ = finder.Setup(this);
                    if (Group.Transporter is null)
                    {
                        Troop? availableTransporter = FindAvailableTransporter();
                        finder.Selector.SetTransporter(availableTransporter);
                    }
                    else
                    {
                        finder.Selector.SetTransporter(Group.Transporter);
                    }

                    ActivatePlugin(finder);
                });
                State += 1;
                break;
            case 2:
                if (Targets.Count != 0)
                {
                    AIRecruitmentGroupFinder recruitment = RefCountedInitialization.Run(
                        () => new AIRecruitmentGroupFinder(null),
                        initialize: built => built.Holder = CreationHolder());
                    RefCountedInitialization.HandOffAndRelease(recruitment, handOff: () =>
                    {
                        _ = recruitment.Setup(this);
                        ActivatePlugin(recruitment);
                    });
                    State += 1;
                }
                else
                {
                    State = 10;
                }

                break;
            case 3:
                if (Targets.Count != 0)
                {
                    ProductionLocations.Clear();
                    AIProductionLocationFinder production = RefCountedInitialization.Run(
                        () => new AIProductionLocationFinder(null),
                        initialize: built => built.Holder = CreationHolder());
                    RefCountedInitialization.HandOffAndRelease(production, handOff: () =>
                    {
                        _ = production.Setup(this);
                        ActivatePlugin(production);
                    });
                    State += 1;
                }
                else
                {
                    State = 10;
                }

                break;
            case 4:
                if (Targets.Count != 0)
                {
                    _ = TargetSelector.Setup(this);
                    TargetSelector.MoveDayFactor = (float)0.05;
                    TargetSelector.Priorities.SetupBonus = 25;
                    TargetSelector.Priorities.ExecuteBonus = 25;
                    TargetSelector.Priorities.MoveDayPenalty = -10;
                    TargetSelector.Priorities.ImmediateBonus = 10;
                    TargetSelector.Priorities.TransportPenalty = -25;
                    ActivatePlugin(TargetSelector);
                    State += 1;
                }
                else
                {
                    State += 1;
                }

                break;
            case 5:
                if (TargetSelector.TargetStatus == AIGroupTargetingStatus.TargetConquered)
                {
                    AIGroupRazeControl raze = RefCountedInitialization.Run(
                        () => new AIGroupRazeControl(null),
                        initialize: built => built.Holder = CreationHolder());
                    RefCountedInitialization.HandOffAndRelease(raze, handOff: () =>
                    {
                        _ = raze.Setup(this);
                        ActivatePlugin(raze);
                    });
                    State = 6;
                }
                else
                {
                    if (TargetSelector.TargetStatus == AIGroupTargetingStatus.NoTargetsFound)
                    {
                        State = 10;
                    }
                    else
                    {
                        Done();
                    }
                }

                break;
            case 6:
                Player? player = GetEngine().StrategicMap.Players.GetPlayers(Group.Player);
                if (player.PlayerType is PlayerType.Cpu3 or PlayerType.Cpu4 or PlayerType.Cpu5)
                {
                    State = 0;
                }
                else
                {
                    Done();
                }

                break;
            case 10:
                AIGroupWanderControl wander = RefCountedInitialization.Run(
                    () => new AIGroupWanderControl(null),
                    initialize: built => built.Holder = CreationHolder());
                RefCountedInitialization.HandOffAndRelease(wander, handOff: () =>
                {
                    _ = wander.Setup(this);
                    wander.MovePointsMax = 100;
                    ActivatePlugin(wander);
                });
                State += 1;
                break;
            case 11:
                if (Group.Transporter is not null)
                {
                    _ = Group.DeleteUnit(Group.Transporter);
                }

                CombineIdleGroups();
                Done();
                break;
            default:
                break;
        }
    }
}
