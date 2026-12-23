// Translated from AoWE.pas.
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Combat;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Rtl;

namespace Aow.Game.Commands;

// (target IDs, target users, target player, spell data)
public class UnitSpellTokenEvent : SpellTokenEvent
{
    public new const int ClassId = 135_944;

    public List<int> TargetUnitIds { get; }

    /// <summary>The stored default of <see cref="TargetUnitIds"/>, 0 from the constructor. A load keeps a different one.</summary>
    public int TargetUnitIdsDefault { get; private set; }

    private readonly UnitUserList _targetUnits;

    public PlayerId? TargetPlayer { get; set; } = PlayerId.Independent;

    public int[] SpellData { get; } = new int[2];

    // Spells.PAS:1126
    public override void Dispose()
    {
        // Null when the constructor failed before it was created.
        _targetUnits?.Dispose();
        base.Dispose();
    }

    // Spells.PAS:1136
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        TargetUnitIdsDefault = persister.Int32List(name: "TargetUnitIds", list: TargetUnitIds, defaultValue: TargetUnitIdsDefault);
        persister.Int32Array(name: "SpellData", values: SpellData);
        TargetPlayer = persister.OptionalPlayer("TargetPlayer", TargetPlayer, width: IdWidth.Byte, fallback: 0);
    }

    // Spells.PAS:1120
    public UnitSpellTokenEvent(CustomNode? owner) : base(owner)
    {
        try
        {
            TargetUnitIds = [];
            _targetUnits = new UnitUserList(null) { Holder = CreationHolder() };
        }
        catch
        {
            RefCountedInitialization.ReleaseOnFailure(this);
            throw;
        }
    }

    // Spells.PAS:1159
    public override bool Validate(Hero source)
    {
        bool result = base.Validate(source);
        MapCoordinate sourceLocation = source.GetLocation();
        int x = sourceLocation.X;
        int y = sourceLocation.Y;
        _ = sourceLocation.MapLevel;
        int index = TargetUnitIds.Count;
        while (result && index != 0)
        {
            index -= 1;
            int unitId = TargetUnitIds[index];
            Troop? target = GetEngine().StrategicMap.UnitControl.FindUnit(unitId);
            if (target is not null)
            {
                MapCoordinate targetLocation = target.GetLocation();
                int targetX = targetLocation.X;
                int targetY = targetLocation.Y;
                _ = targetLocation.MapLevel;
                result = target.GetHitPoints() != 0 && (byte)PlayerIdExtensions.ToOriginal(target.Player) == (byte)PlayerIdExtensions.ToOriginal(TargetPlayer);
                if (result)
                {
                    GamePack gamePack = GetEngine().GamePack;
                    if (gamePack.SpellControl.GetSpell<UnitSpell>(SpellId.FromInt32(SpellIdExtensions.ToOriginal(EventSpellId))).TargetRange != -1)
                    {
                        result = HexGeometry.DeltaHexToRadius(x, y, targetX, targetY) <= gamePack.SpellControl.GetSpell<UnitSpell>(SpellId.FromInt32(SpellIdExtensions.ToOriginal(EventSpellId))).TargetRange;
                    }
                }

                _ = _targetUnits.AddUnit(target);
            }
            else
            {
                result = false;
            }
        }

        return result;
    }

    // Spells.PAS:1185
    public override bool Process(Troop source, int executeCount)
    {
        _ = base.Process(source, executeCount);
        if (_targetUnits.GetCount() != 0)
        {
            MapCoordinate location = _targetUnits.GetUnit(0).GetLocation();
            int x = location.X;
            int y = location.Y;
            int mapLevel = location.MapLevel;
            GetEngine().GamePack.SpellControl[SpellId.FromInt32(SpellIdExtensions.ToOriginal(EventSpellId))].PlayDefaultCastEffects(source.Player, x, y, layer: mapLevel.TruncateToSByte());
            for (int i = 0, last = _targetUnits.GetCount() - 1; i <= last; i++)
            {
                Troop? target = _targetUnits.GetUnit(i);
                using Troop.OperationPin pin = target.PinOperation();
                _ = target.AddRef();
                if (GetEngine().GamePack.SpellControl.GetSpell<UnitSpell>(SpellId.FromInt32(SpellIdExtensions.ToOriginal(EventSpellId))).ExecuteSpell(source, target, mana: EventMana, data: SpellData))
                {
                    GetEngine().GamePack.SpellControl[SpellId.FromInt32(SpellIdExtensions.ToOriginal(EventSpellId))].CastingDone(source, mana: EventMana);
                    target.Changed();
                }

                _ = target.Release();
            }
        }

        return false;
    }

    // Spells.PAS:1143
    public void Initialize(SpellId spellId, Troop source, UnitUserList? targets, int mana)
    {
        EventSpellId = spellId;
        EventPlayerIndex = PlayerId.FromOriginal((byte)PlayerIdExtensions.ToOriginal(source.Player));
        EventSourceId = source.UnitId;
        EventMana = mana;
        if (targets is not null && targets.GetCount() != 0)
        {
            TargetPlayer = PlayerId.FromOriginal((byte)PlayerIdExtensions.ToOriginal(targets.GetUnit(0).Player));
            for (int i = 0, last = targets.GetCount() - 1; i <= last; i++)
            {
                Troop? troop = targets.GetUnit(i);
                TargetUnitIds.Add(troop.UnitId);
            }
        }
        else
        {
            TargetPlayer = null;
        }
    }
}
