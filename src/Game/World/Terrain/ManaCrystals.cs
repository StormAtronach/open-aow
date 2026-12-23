// Translated from ManaCrystals.pas.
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
using Aow.Rtl;
using static Aow.Rtl.DelphiFormat;

namespace Aow.Game.World.Terrain;

// Amount, Size
public class ManaCrystals(CustomNode? owner) : ImageLibraryTerrainMapObject(owner), IAITarget, IArmyPresenceObserver, ITurnCycle
{

    // ManaCrystals.pas:80
    public new const int ClassId = 132_030;

    private int _amount;
    private int _size = 2;

    // ManaCrystals.pas:83
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        _amount = persister.Int32("Amount", value: _amount);
        _size = persister.RawByte("Size", value: _size.TruncateToByte());
    }

    // ManaCrystals.pas:118
    public virtual void StartDayAfterChildren()
    {
        if (GetEngine().StrategicMap.Day == 1)
        {
            GenerateManaCrystalsAmount();
        }
    }

    public virtual void ArmyPlaced(ArmyHexSprite sprite, MapFieldVisit visit) => ArmyEntered(sprite);

    public virtual bool? UpdateAITarget(AITargetQuery query, MapFieldVisit visit)
    {
        if (base.Resource.TerrainList.Terrain[visit.HexNumber].Value is not null)
        {
            CrystalAIInfo info = new() { Player = query.Info.Player.GetValueOrDefault(), OtherPlayer = query.Info.IndependentRelation, Kind = (byte)query.Info.Mode };
            AITargetData data = query.Data;
            int priority = data.Priority;
            priority = UpdateAITarget(info, priority: priority);
            data.Priority = priority;
            query.Data = data;
            AITargetInfo updatedInfo = query.Info;
            updatedInfo.Player = info.Player;
            query.Info = updatedInfo;
            // { Original marks the message only when the resulting priority is negative. }
            if (query.Data.Priority < 0)
            {
                return true;
            }
        }

        return null;
    }

    // ManaCrystals.pas:111
    public override void UpdateMapField(in HexSpriteMapFieldInfo info)
    {
        if (info.HexNumber == 0)
        {
            info.MapField.FieldFlags = info.MapField.FieldFlags | MapField.AITargetFlag;
        }
    }

    // ManaCrystals.pas:90
    public void GenerateManaCrystalsAmount()
    {
        if (_size == 4)
        {
            _size = (GetEngine().StrategicMap.Random(3) + 1).TruncateToByte();
        }

        switch (_size)
        {
            case 1:
                _amount = GetEngine().StrategicMap.Random(25) + 25;
                break;
            case 2:
                _amount = GetEngine().StrategicMap.Random(25) + 50;
                break;
            case 3:
                _amount = GetEngine().StrategicMap.Random(50) + 100;
                break;
            default:
                break;
        }
    }

    // ManaCrystals.pas:100
    public int UpdateAITarget(in CrystalAIInfo info, int priority)
    {
        switch (info.Kind)
        {
            case 0:
                if (info.Player != PlayerId.Independent)
                {
                    int amountPriority = (_amount / 5) + 15;
                    if (priority < amountPriority)
                    {
                        priority = amountPriority;
                    }
                }

                break;
            default:
                break;
        }
        return priority;
    }

    // ManaCrystals.pas:125
    public void ArmyEntered(ArmyHexSprite armyHexSprite)
    {
        if ((byte)PlayerIdExtensions.ToOriginal(armyHexSprite.Army.Player) == 0)
        {
            return;
        }

        StrategicMap watchMap = GetEngine().StrategicMap;
        bool isWatched = (byte)PlayerIdExtensions.ToOriginal(watchMap.SeatedPlayer) == (byte)PlayerIdExtensions.ToOriginal(armyHexSprite.Army.Player);
        if (!isWatched)
        {
            int hexLevel = HexLevel;
            int hexY = HexY;
            int hexX = HexX;
            isWatched = watchMap.Watching(hexX, hexY, L: hexLevel, radius: 0);
        }

        if (isWatched)
        {
            _ = AudioPlayback.PlaySample("SFX\\EVENTS\\MANA.WAV");
        }

        Player? player = GetEngine().StrategicMap.Players.GetPlayers(armyHexSprite.Army.Player);
        player.MagicControl.SetMana(player.MagicControl.Mana + _amount);

        // The initialize step below sets both.
        EventLogbook logbook = null!;
        StrategicMap eventLogMap = null!;
        LocationTextEventLog log = RefCountedInitialization.Run(
            () => new LocationTextEventLog(null, holder: CreationHolder()),
            initialize: built =>
            {
                eventLogMap = GetEngine().StrategicMap;
                built.Player = PlayerId.FromOriginal((sbyte)(byte)PlayerIdExtensions.ToOriginal(armyHexSprite.Army.Player));
                built.Text = Format(AbilityRules.TranslateResourceString(GetEngine(), S: s_manaCrystalsFoundFormat), args: [_amount.ToString(CultureInfo.InvariantCulture)]);
                built.SetLocation(level: HexLevel, y: HexY, x: HexX);
                // The built reads the day and player of its creator engine, so it lands on that engine's map too.
                logbook = eventLogMap.Players.GetPlayers(armyHexSprite.Army.Player).EventLogbook;
            });
        RefCountedInitialization.HandOffAndRelease(log, handOff: () => logbook.AddEvent(log));
        Dispose();
    }

    private static readonly string s_manaCrystalsFoundFormat = "%s mana crystals found";

    // { ManaCrystals of AoWEPACK.dpl: recovered bodies and original instance layouts.
    //   Remaining inherited declaration constraints are documented at local ABI adapters. }
    public readonly struct CrystalAIInfo
    {
        public PlayerId Player { get; init; }
        public sbyte OtherPlayer { get; init; }
        public byte Kind { get; init; }
    }

    public new class Resource(CustomNode? owner) : ImageLibraryTerrainMapObjectResource(owner)
    {

        // ManaCrystals.pas:168
        public new const int ClassId = 132_031;

        // ManaCrystals.pas:171
        public override int ResourceUserClassId() => ManaCrystals.ClassId;

        // ManaCrystals.pas:165
        public override string ResourceEditName() => AbilityRules.TranslateResourceString(GetEngine(), S: s_manaCrystalsText);

        private static readonly string s_manaCrystalsText = "Mana Crystals";

    }
}
