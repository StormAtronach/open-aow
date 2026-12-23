// Translated from AGCPlugins.pas.
using Aow.Engine.Collections;
using Aow.Engine.Nodes;
using Aow.Game.Combat;

using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Rtl.Host;
using static Aow.Rtl.DelphiRounding;

namespace Aow.Game.AI.Groups;

// mode, move limit, move settings, control
public class AIGroupWanderControl : AIGroupTask
{
    // Equals and GetHashCode throw so a hash of this value cannot take an identity hash on the game thread (issue 417).
    private readonly record struct WanderField(MapField Field, int MovePoints)
    {
        public bool Equals(WanderField other)
            => throw new NotSupportedException("WanderField does not support value equality or identity hashing (issue 417).");

        public override int GetHashCode()
            => throw new NotSupportedException("WanderField does not support identity hashing on the game thread (issue 417).");
    }

    public int MovePointsMax { get; set; }

    private readonly MoveControlSettings _moveSettings;
    // Activate sets it before the task runs.
    private AIGroupControl _control = null!;

    // AGCPlugins.pas:303
    public override void Dispose()
    {
        _ = _moveSettings.Release();
        base.Dispose();
    }

    // AGCPlugins.pas:297
    public AIGroupWanderControl(CustomNode? owner) : base(owner)
    {
        try
        {
            _moveSettings = RefCountedInitialization.Run(
                () => new MoveControlSettings(null),
                initialize: built => built.Holder = CreationHolder());
        }
        catch
        {
            RefCountedInitialization.ReleaseOnFailure(this);
            throw;
        }
    }

    // AGCPlugins.pas:319
    public override bool Activate(AIGroupControl control)
    {
        _control = control;
        State = 0;
        return true;
    }

    // AGCPlugins.pas:329
    public override bool Process()
    {
        switch (State)
        {
            case 0:
                AIGroupControl control = _control;
                _moveSettings.Reset();
                {
                    _moveSettings.Player = control.Group.Player;
                    _moveSettings.Mode |= MoveModes.AI;
                    _moveSettings.SetSourcePosition(control.Location);
                }

                {
                    MoveControlSettings moveControlSettings = _moveSettings;
                    moveControlSettings.MovePointsMax = MovePointsMax;
                    moveControlSettings.ArmyHexSprite = control.ArmyHexSprite;
                    moveControlSettings.Selection = control.Selection;
                    moveControlSettings.MovePointTable = control.MovePointTable;
                    moveControlSettings.Mode |= MoveModes.LogProcessedMapFields;
                    GetEngine().StrategicMap.MoveControl.ProcessMove(_moveSettings);
                }

                {
                    AIGroup group = control.Group;
                    // { Original reloads the current control. }
                    MapCoordinate aimed = _control.Group.TargetLocation ?? MapCoordinate.None;
                    State = group.TargetMode == 1 && WanderTargetColumnIsValid(aimed) && _moveSettings.GetMovePoints(aimed.X, aimed.Y, aimed.MapLevel) != 16777215 && _control.Group.TargetLocation != control.Location
                        ? 2
                        : 1;
                }

                return false;
            case 1:
                MoveControlSettings settings = _moveSettings;
                List<WanderField> fields = [];
                MapField? field;
                int index;
                if (settings.ProcessedMapFields.Count > 40)
                {
                    index = settings.ProcessedMapFields.Count - 1;
                    for (; index >= 0; index -= 1)
                    {
                        if ((index & 0b0011) == 0b0011)
                        {
                            // The index is below the count, and the move control lists only fields.
                            field = settings.ProcessedMapFields[index]!;
                            if (_moveSettings.GetMovePoints(field.HexX, field.HexY, field.HexLevel) != 16777215)
                            {
                                fields.Add(new WanderField(field, MovePoints: _moveSettings.GetMovePoints(field.HexX, field.HexY, field.HexLevel)));
                            }
                        }
                    }
                }
                else
                {
                    index = settings.ProcessedMapFields.Count - 1;
                    for (; index >= 0; index -= 1)
                    {
                        // The index is below the count, and the move control lists only fields.
                        field = settings.ProcessedMapFields[index]!;
                        if (_moveSettings.GetMovePoints(field.HexX, field.HexY, field.HexLevel) != 16777215)
                        {
                            fields.Add(new WanderField(field, MovePoints: _moveSettings.GetMovePoints(field.HexX, field.HexY, field.HexLevel)));
                        }
                    }
                }

                if (fields.Count > 0)
                {
                    fields.SortDelphiDescending(key: wanderField => wanderField.MovePoints);
                    field = null;
                    index = 0;
                    while (fields.Count != 0 && field is null)
                    {
                        index = GetEngine().StrategicMap.Random(Round(fields.Count * 0.1) + 1);
                        field = fields[index].Field;
                        if (field.GetPlayer() is not null)
                        {
                            fields.RemoveAt(index);
                            field = null;
                        }
                    }

                    if (field is not null)
                    {
                        // { Original reads the list item before GetXYL. }
                        int targetWeight = fields[index].MovePoints;
                        MapCoordinate location = field.MapCoordinate;
                        _ = _control.Group.SetupTarget(location, movePoints: targetWeight, targetType: AIGroupTargetStatus.Execute, mode: 1, transporterId: -1, gold: 0, mana: 0);
                        State += 1;
                    }
                    else
                    {
                        Done();
                    }
                }
                else
                {
                    // { Original leaks Fields when no reachable field was collected. }
                    Done();
                }

                return false;
            case 2:
                {
                    AIGroupControl aiGroupControl = _control;
                    aiGroupControl.SetupME();
                    MapCoordinate aimed = aiGroupControl.Group.TargetLocation ?? MapCoordinate.None;
                    aiGroupControl.ExecuteME(aimed.X, aimed.Y, mapLevel: aimed.MapLevel);
                }

                State += 1;
                return false;
            case 3:
                Done();
                return false;
            default:
                return false;
        }
    }

    // AGCPlugins.pas:309
    public void Reset()
    {
        MovePointsMax = 75;
        _moveSettings.Reset();
    }

    // AGCPlugins.pas:316
    public bool Setup(AIGroupControl control)
    {
        Reset();
        return true;
    }

    private static bool WanderTargetColumnIsValid(MapCoordinate target)
        => GateSwitches.EmulateOriginalBugs ? target.X > 0 : target.X >= 0;

    public enum ModeElement : byte
    {
        TransportersAllowed = 0
    }
}
