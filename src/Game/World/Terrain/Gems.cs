// Translated from Gems.pas.
using System.Globalization;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.AI;
using Aow.Game.Audio;
using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.Events;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.World.Map;
using static Aow.Rtl.DelphiFormat;

namespace Aow.Game.World.Terrain;

// { ot=1 }
// Amount, GenerateMode
public class Gems(CustomNode? owner) : ImageLibraryTerrainMapObject(owner), IAITarget, IArmyPresenceObserver, ITurnCycle
{

    // Gems.pas:53
    public new const int ClassId = 132_014;

    private int _amount;
    private GemsGenerateMode _generateMode = GemsGenerateMode.Normal;

    // Gems.pas:56
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        _amount = persister.Int32("Amount", value: _amount);
        _generateMode = persister.Enum("GenerateMode", value: _generateMode);
    }

    // Gems.pas:93
    public virtual void StartDayAfterChildren()
    {
        if (GetEngine().StrategicMap.Day == 1)
        {
            GenerateGemsAmount();
        }
    }

    public virtual void ArmyPlaced(ArmyHexSprite sprite, MapFieldVisit visit) => ArmyEntered(sprite);

    public virtual bool? UpdateAITarget(AITargetQuery query, MapFieldVisit visit)
    {
        if (visit.HexNumber == 0)
        {
            AITargetInfo info = query.Info;
            AITargetData data = query.Data;
            int priority = data.Priority;
            priority = UpdateAITarget(in info, priority: priority);
            query.Info = info;
            data.Priority = priority;
            query.Data = data;
            if (query.Data.Priority < 0)
            {
                return true;
            }
        }

        return null;
    }

    // Gems.pas:87
    public override void UpdateMapField(in HexSpriteMapFieldInfo info)
    {
        if (info.HexNumber == 0)
        {
            info.MapField.FieldFlags = info.MapField.FieldFlags | MapField.AITargetFlag;
        }
    }

    // Gems.pas:63
    public void GenerateGemsAmount()
    {
        if (_generateMode == GemsGenerateMode.Random)
        {
            _generateMode = (GemsGenerateMode)(GetEngine().StrategicMap.Random(3) + 1);
        }

        switch (_generateMode)
        {
            case GemsGenerateMode.Low:
                _amount = GetEngine().StrategicMap.Random(25) + 25;
                break;
            case GemsGenerateMode.Normal:
                _amount = GetEngine().StrategicMap.Random(25) + 50;
                break;
            case GemsGenerateMode.High:
                _amount = GetEngine().StrategicMap.Random(50) + 100;
                break;
            case GemsGenerateMode.UserDefined:
            case GemsGenerateMode.Random:
            default:
                break;
        }
    }

    // Gems.pas:74
    public int UpdateAITarget(ref readonly AITargetInfo info, int priority)
    {
        switch (info.Mode)
        {
            case AITargetMode.Attack:
                if (info.Player != PlayerId.Independent)
                {
                    int value = (_amount / 5) + 15;
                    if (value > priority)
                    {
                        priority = value;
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
        return priority;
    }

    // Gems.pas:99
    public void ArmyEntered(ArmyHexSprite armyHexSprite)
    {
        if (armyHexSprite.Army.Player != PlayerId.Independent)
        {
            StrategicMap watchMap = GetEngine().StrategicMap;
            bool condition = watchMap.SeatedPlayer == armyHexSprite.Army.Player;
            if (!condition)
            {
                int hexLevel = HexLevel;
                int hexY = HexY;
                int hexX = HexX;
                condition = watchMap.Watching(hexX, hexY, L: hexLevel, radius: 0);
            }

            if (condition)
            {
                _ = AudioPlayback.PlaySample("SFX\\EVENTS\\GOLD.WAV");
            }

            Player? player = GetEngine().StrategicMap.Players.GetPlayers(armyHexSprite.Army.Player);
            player.SetGems(player.Gems + _amount);

            // The initialize step below sets both.
            EventLogbook eventValueControl = null!;
            StrategicMap eventLogMap = null!;
            LocationTextEventLog eventValue = RefCountedInitialization.Run(
                () => new LocationTextEventLog(null, holder: CreationHolder()),
                initialize: built =>
                {
                    eventLogMap = GetEngine().StrategicMap;
                    built.Player = armyHexSprite.Army.Player;
                    built.Text = Format(AbilityRules.TranslateResourceString(GetEngine(), S: s_goldFoundFormat), args: [_amount.ToString(CultureInfo.InvariantCulture)]);
                    built.SetLocation(level: HexLevel, y: HexY, x: HexX);
                    // The log reads the day and player of its creator engine, so it lands on that engine's map too.
                    eventValueControl = eventLogMap.Players.GetPlayers(armyHexSprite.Army.Player).EventLogbook;
                });
            RefCountedInitialization.HandOffAndRelease(eventValue, handOff: () => eventValueControl.AddEvent(eventValue));
            Dispose();
        }
    }

    private static readonly string s_goldFoundFormat = "%s gold pieces found";

    public new class Resource(CustomNode? owner) : ImageLibraryTerrainMapObjectResource(owner)
    {

        // Gems.pas:137
        public new const int ClassId = 132_015;

        // Gems.pas:140
        public override int ResourceUserClassId() => Gems.ClassId;

        // Gems.pas:134
        public override string ResourceEditName() => AbilityRules.TranslateResourceString(GetEngine(), S: s_goldText);

        private static readonly string s_goldText = "Gold";

    }
}

public enum GemsGenerateMode : byte
{
    UserDefined = 0, Low = 1, Normal = 2, High = 3, Random = 4
}
