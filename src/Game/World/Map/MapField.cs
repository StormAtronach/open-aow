// Translated from HSEngine.pas and AoWE.pas.

using System.Diagnostics;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.Magic;
using Aow.Game.Session;
using Aow.Game.World.Hexes;
using Aow.Game.World.Movement;
using Aow.Game.World.Structures;
using Aow.Game.World.Terrain;
using Aow.Rtl;

namespace Aow.Game.World.Map;

// _hexSpriteList, _capacity, _count, _staticCount, _status, _location, FReserved, _terrainType,
// FOverlayType. A hexagon field of a map level. The original pooled all fields of a level in
// one block and freed it with the level. The port allocates each field through the base
// allocator. The sprites are sorted by their show priority. The first FStaticCount (priority
// shr 26 <= 15) are the static ones
public partial class MapField : CustomNode, IOwned<MapLevel>, IOwnedSink<MapLevel>
{
    // AoWHSMap.PAS (TAoWMapField). HSEngine.pas:1933 gives the engine field 65793.
    public new const int ClassId = 131_090;

    public MapField(CustomNode? owner) : base(owner)
    {
        TerrainType = null;
        OverlayType = null;
        Status = MapFieldStatuses.None;
        Resize(3);
    }

    // The slots below StoredCount hold sprites. A walk whose visit removes sprites reads them, and its
    // visit fails on an empty one.
    private HexSprite[] _hexSpriteList = [];

    internal int StoredCount { get; set; }

    // HSEngine.pas:1907
    public override void Dispose()
    {
        Array.Resize(ref _hexSpriteList, newSize: 0);
        StoredCount = 0;
    }

    // HSEngine.pas:1928
    public override ControlStyles GetControlStyle() => EngineServices.Stored | EngineServices.Shared;

    // HSEngine.pas:1923
    public override void SetOwner(CustomNode? owner) => SetOwnerWithoutNotify(owner);

    // The level the field belongs to. AcceptsOwner admits only a level, so the cast never fails.
    public new MapLevel Owner => GetOwner<MapLevel>();

    protected sealed override bool AcceptsOwner(CustomNode owner) => owner is MapLevel;

    void IOwnedSink<MapLevel>.SetOwner(MapLevel owner) => SetOwner(owner);

    // HSEngine.pas:2075
    // The fields only, with no Clear and no children, as the original main visit.
    public override void MainPersist(IPersister persister) => PersistFields(persister);

    // HSEngine.pas:2029, then AoWHSMap.PAS:63 stores the low word of the flags. The stored sprites
    // are a created sequence at ids 50 and on. A load creates each sprite with this field as owner
    // and then places it, as rwCreateEObject does. The translate stream visits the stored sprites,
    // as the original's text branch visits the children.
    public override void PersistFields(IPersister persister)
    {
        persister.CreatedSequence("HexSpriteList", items: new StoredHexSprites(this));
        int fieldFlags = FieldFlags;
        int stored = persister.UInt16("FieldFlags", persister.Loading ? fieldFlags : fieldFlags.TruncateToUInt16());
        FieldFlags = (fieldFlags & ~0xFFFF) | (persister.Loading ? persister.Narrow<ushort>("FieldFlags", stored) : stored);
    }

    // The stored list is already in show order. An own-format load appends it. A live add and an
    // original-format load still insert before an equal priority (deviations.md section 86).
    private void PlaceStoredSprite(int slot, EngineObject child)
    {
        child.SetOwnerWithoutNotify(null);
        if (GetControlStyle().Contains(EngineServices.KeepIndex))
        {
            child.SetArrayOwner(this, index: slot);
            return;
        }

        GameEngine? engine = FindEngine();
        if (engine is not null && engine.RestoringOwnSpriteOrder)
        {
            MapFieldStatuses status = Status;
            Status = status | MapFieldStatuses.Comparing;
            try
            {
                child.SetOwner(this);
            }
            finally
            {
                Status = status;
            }
        }
        else
        {
            child.SetOwner(this);
        }
    }

    private sealed class StoredHexSprites(MapField mapField) : IChildCollection
    {
        public int Count => mapField.GetCount();

        public IPersistable? Get(int index) => mapField.GetChild(index);

        public bool IsStored(int index)
        {
            EngineObject? child = mapField.GetChild(index);
            return child is not null && child.Owner == mapField
                && !child.GetControlStyle().Contains(EngineServices.Shared)
                && child.GetControlStyle().Contains(EngineServices.Stored);
        }

        public int Slot(int index) => index;

        public bool KeepIndex => mapField.GetControlStyle().Contains(EngineServices.KeepIndex);

        public void Attach(IPersistable child) => ((EngineObject)child).SetOwnerWithoutNotify(mapField);

        public void Place(int slot, IPersistable child) => mapField.PlaceStoredSprite(slot, child: (EngineObject)child);
    }

    // HSEngine.pas:1943
    public override EngineObject? GetChild(int index) => index >= StoredCount
        ? throw new IndexOutOfRangeException("Index out of bounds")
        : (EngineObject)_hexSpriteList[index];

    // HSEngine.pas:1949
    public override void SetChild(int index, EngineObject? child)
    {
        if (index >= StoredCount)
        {
            throw new IndexOutOfRangeException("Index out of bounds");
        }

        // The list stores hex sprites, so the override's EngineObject child always is one.
        // No caller clears a slot: a sprite leaves the list through RemoveHexSprite.
        _hexSpriteList[index] = (HexSprite)child!;
    }

    // HSEngine.pas:1972
    public override int GetCount() => StoredCount;

    // HSEngine.pas:2226
    // The list stores hex sprites, so the override's EngineObject child always is one.
    public override int RemoveChild(EngineObject? child) => RemoveHexSprite((HexSprite?)child);

    // HSEngine.pas:2221
    // The list stores hex sprites, so the override's EngineObject child always is one.
    public override int AddChild(EngineObject? child) => AddHexSprite((HexSprite?)child, hexNumber: 0);

    // HSEngine.pas:2154
    public override EngineObject? FindChild(int classId)
    {
        int index = 0;
        while (index < StoredCount && _hexSpriteList[index].EngineClass.ClassId != classId)
        {
            index += 1;
        }

        return index < StoredCount ? _hexSpriteList[index] : (EngineObject?)null;
    }

    // HSEngine.pas:2211
    public override EngineObject? FindOwnedChild(int classId)
    {
        int index = 0;
        while (index < StoredCount && !(_hexSpriteList[index].EngineClass.ClassId == classId && _hexSpriteList[index].Owner == this))
        {
            index += 1;
        }

        return index < StoredCount ? _hexSpriteList[index] : (EngineObject?)null;
    }

    // HSEngine.pas:1938
    public MapCoordinate MapCoordinate => Location;

    // HSEngine.pas:1955
    public int HexSpriteListDataSize() => (Capacity << 2) + ((Capacity + 3) & 0b1111_1100);

    // HSEngine.pas:2163
    public HexSprite? FindHexSprite(Type spriteClass)
    {
        int index = 0;
        while (index < StoredCount && !spriteClass.IsInstanceOfType(_hexSpriteList[index]))
        {
            index += 1;
        }

        return index < StoredCount ? _hexSpriteList[index] : null;
    }

    // The kind selects the sprite. A sprite of another kind throws, the same way the call site did.
    public T? FindHexSprite<T>() where T : HexSprite => (T?)FindHexSprite(typeof(T));

    // The kind selects the sprite. A sprite of another kind throws, the same way the call site did.
    public T? FindOwnedHexSprite<T>() where T : HexSprite => (T?)FindOwnedHexSprite(typeof(T));

    // The runtime class selects the sprite. A sprite of another class throws, the same way the call site did.
    public T? FindOwnedHexSprite<T>(Type spriteClass) where T : HexSprite => (T?)FindOwnedHexSprite(spriteClass);

    // HSEngine.pas:2172
    public HexSprite? FindOwnedHexSprite(Type spriteClass)
    {
        int index = 0;
        HexSprite? result = null;
        while (index < StoredCount && result is null)
        {
            HexSprite hexSprite = _hexSpriteList[index];
            if (spriteClass.IsInstanceOfType(hexSprite) && hexSprite.Owner == this)
            {
                result = hexSprite;
            }

            index += 1;
        }

        return result;
    }

    // HSEngine.pas:2300
    public void CopyDynamicVisibleHexSprite(VisibilityList list)
    {
        int last = StaticCount;
        for (int i = StoredCount - 1; i >= last; i--)
        {
            _hexSpriteList[i].MakeVisible(list);
        }
    }

    // HSEngine.pas:2308
    public void CopyStaticVisibleHexSprite(VisibilityList list)
    {
        for (int i = StaticCount - 1; i >= 0; i--)
        {
            _hexSpriteList[i].MakeVisible(list);
        }
    }

    // HSEngine.pas:2316
    public void ResetDynamicVisibleHexSprite()
    {
        int last = StaticCount;
        for (int i = StoredCount - 1; i >= last; i--)
        {
            _hexSpriteList[i].Visible = false;
        }
    }

    // HSEngine.pas:2324
    public void ResetStaticVisibleHexSprite()
    {
        for (int i = StaticCount - 1; i >= 0; i--)
        {
            _hexSpriteList[i].Visible = false;
        }
    }

    // HSEngine.pas:2335
    // { The sprites with a level from MinLevel to MaxLevel that a map field owns are destroyed; the list
    //   is sorted, so the walk stops at the first sprite below MinLevel. The HP position is computed and
    //   never used. }
    public void DestroyLevelHexSprite(int minLevel, int maxLevel)
    {
        HexGeometry.HexToPixel(Location.X, Location.Y, out _, out _);
        int index = StoredCount - 1;
        // { Preserve the original stack slot. }
        bool done = false;
        while (!done && index >= 0)
        {
            int level = _hexSpriteList[index].Level;
            if (level <= maxLevel)
            {
                if (level >= minLevel)
                {
                    if (_hexSpriteList[index].OwnerOrNull is not null)
                    {
                        _hexSpriteList[index].Dispose();
                    }
                }
                else
                {
                    done = true;
                }
            }

            index -= 1;
            if (index >= StoredCount)
            {
                index = StoredCount - 1;
            }
        }
    }

    // HSEngine.pas:2360
    public void DestroyHexSprite()
    {
        for (int i = StoredCount - 1; i >= 0; i--)
        {
            if (i <= StoredCount - 1)
            {
                if (_hexSpriteList[i].Owner == this)
                {
                    _hexSpriteList[i].Dispose();
                }
            }
        }
    }

    // HSEngine.pas:2369
    public void Activate()
    {
        for (int i = StoredCount - 1; i >= 0; i--)
        {
            if (_hexSpriteList[i].Owner == this)
            {
                _hexSpriteList[i].Activate();
            }
        }
    }

    // HSEngine.pas:2581
    public int GetDecorationType() => Ask<TerrainMapObject, sbyte>(static (terrain, visit) => terrain.GetDecorationType(visit)) ?? -1;

    // HSEngine.pas:2591
    public void UpdateNeighbourTerrain()
    {
        HexSpriteTerrainInfo info = default;
        info.MapField = this;
        info.TerrainType = TerrainType;
        info.OverlayType = OverlayType;
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, Location.X, Location.Y, radius: 0);
        for (int i = 1; i <= 6; i++)
        {
            HexNumberWalkData.WalkToNextHexNumber(ref walk);
            if (walk.X >= 0 && walk.X < Owner.Width && walk.Y >= 0 && Owner.Height > walk.Y)
            {
                info.HexNumber = (sbyte)OppositeHexDirectionTable[i - 1];
                Owner.GetField(walk.X, walk.Y).NeighbourTerrainChanged(in info);
            }
        }
    }

    public HexSprite[] HexSpriteList { get => _hexSpriteList; internal set => _hexSpriteList = value; }
    public int Capacity { get; private set; }
    public int StaticCount { get; private set; }
    public MapFieldStatuses Status { get; private set; }
    public int HexX { get => Location.X; set => Location = Location with { X = (sbyte)value }; }
    public int HexY { get => Location.Y; set => Location = Location with { Y = (sbyte)value }; }
    public int HexLevel { get => Location.MapLevel; set => Location = Location with { MapLevel = (sbyte)value }; }
    public MapCoordinate Location { get; private set; }
    // The terrain of the field. Reading it before a sprite gives the field a terrain throws.
    public TerrainType Terrain => TerrainType ?? throw new InvalidOperationException("The field has no terrain yet.");

    // The terrain of the field, or false while no sprite gives the field a terrain yet.
    public bool TryGetTerrain(out TerrainType terrain)
    {
        terrain = TerrainType.GetValueOrDefault();
        return TerrainType is not null;
    }

    // The original terrain number, -1 while the field has no terrain yet, as the original reads it.
    public sbyte TerrainNumber => TerrainType.ToOriginal();

    // Sets the terrain, or clears it with null as the original -1.
    internal void SetTerrain(TerrainType? terrain) => TerrainType = terrain;

    // The terrain storage: null while no sprite of the field gives a terrain yet, the original -1
    // (HSEngine.pas:1901 sets it at creation, 2468 clears it before the re-read, 2477 floors the read at
    // -1). Only the field reads it. Game code that requires a terrain reads Terrain. Code that can see a
    // field with no terrain reads TryGetTerrain or TerrainNumber, and a numeric compare reads TerrainNumber.
    private TerrainType? TerrainType { get; set; }
    public OverlayType? OverlayType { get; set; }

    // HSEngine.pas:2260. The children of a walk are the field's sprites from the last down. An
    // owned walk visits a snapshot of the list taken before the first sprite.
    protected internal override void ForEachBelow(EngineNotice notice, Action<EngineObject> visit)
    {
        if (!notice.OwnedOnly)
        {
            for (int i = Count - 1; i >= 0; i--)
            {
                HexSprite sprite = _hexSpriteList[i];
                visit(sprite);
            }
        }
        else
        {
            // A nested owned field walk reads the outer walk's snapshot in the original and the
            // base (the shared SendMsgList, HSEngine.pas:1893) and a snapshot of its own here. A
            // probe over the oracle and scenarios layers found none (#349 Engine pass), so a
            // debug build asserts that none happens.
            s_ownedWalkDepth++;
            try
            {
                Debug.Assert(
                    s_ownedWalkDepth == 1 || s_nestedOwnedWalksAllowed != 0,
                    message: $"Nested owned field walk of {notice}: the original's shared snapshot and this walk differ here.");
                int count = StoredCount;
                HexSprite[] snapshot = new HexSprite[count];
                for (int i = 0; i < count; i++)
                {
                    snapshot[i] = _hexSpriteList[i];
                }

                for (int i = count - 1; i >= 0; i--)
                {
                    HexSprite sprite = snapshot[i];
                    if (sprite.Owner == this)
                    {
                        visit(sprite);
                    }
                }
            }
            finally
            {
                s_ownedWalkDepth--;
            }
        }
    }

    [ThreadStatic]
    private static int s_ownedWalkDepth;

    [ThreadStatic]
    private static int s_nestedOwnedWalksAllowed;

    /// <summary>Lets a test nest owned field walks on this thread while the scope lives.</summary>
    internal static NestedOwnedWalkScope AllowNestedOwnedWalks() => new();

    internal sealed class NestedOwnedWalkScope : IDisposable
    {
        public NestedOwnedWalkScope() => s_nestedOwnedWalksAllowed++;

        public void Dispose() => s_nestedOwnedWalksAllowed--;
    }

    private static ReadOnlySpan<byte> OppositeHexDirectionTable => [4, 5, 6, 1, 2, 3];

    private static readonly HexSprite[] s_loadedList = new HexSprite[256];

    // TAoWMapField.FFieldFlags (intf_P1_03.inc:353). Bits 0 to 11 mark the field explored by
    // players 1 to 12, bits 12 to 15 and 24 to 27 tell which map field messages a sprite on the
    // field answers (UpdateMapField sets them), and byte 2 is the fog count. Only the low word is
    // stored (id 4).
    public int FieldFlags { get; set; }

    // The explored bits of players 1 to 12. The border hexagon clears them on the first day
    // (AoWHex.pas:264, $FFFFF000).
    public const int ExploredFlags = 0x0000_0FFF;

    // A sprite answers the sight queries: $110A, visible for a player within a range
    // (AoWHSMap.PAS:2420 and 2457), and $110B, true sight (Army.PAS:1285).
    public const int ViewerFlag = 0x0000_1000;

    // A sprite answers CanMoveOver, the move over a field (MoveT.PAS:391).
    public const int MoveOverFlag = 0x0000_2000;

    // A sprite answers CanMoveOn, the move onto a field (MoveT.PAS:304).
    public const int MoveOnFlag = 0x0000_4000;

    // A sprite answers MoveExclusive, which the bridge, the cave and the teleport handle
    // (MoveT.PAS:427).
    public const int MoveExclusiveFlag = 0x0000_8000;

    // The three move bits, cleared by UpdateMapField before the sprites set them again
    // (AoWHSMap.PAS:87, $FFFF1FFF).
    public const int MoveFlags = MoveOverFlag | MoveOnFlag | MoveExclusiveFlag;

    // A sprite answers $110D, the notice that a player changed nearby (AoWHSMap.PAS:2348).
    public const int PlayerChangeListenerFlag = 0x0100_0000;

    // A sprite answers $1100, the owning player (AoWHSMap.PAS:94), and $1130, a player seen
    // (AoWHSMap.PAS:2376).
    public const int OwnerFlag = 0x0200_0000;

    // A sprite answers $1108, the battle field strengths (AoWHSMap.PAS:3012, MainAG.pas:310,
    // PlayerC.PAS:2672).
    public const int BattleFieldInfoFlag = 0x0400_0000;

    // A sprite answers $1200, the AI target query (AIGroup.pas:6564 and 6643).
    public const int AITargetFlag = 0x0800_0000;

    // The explored bit of a player, as SetExplored shifts it (AoWHSMap.PAS:46).
    public static int ExploredFlag(PlayerId? player) => 1 << ((PlayerIdExtensions.ToOriginal(player) - 1) & 0b0001_1111);

    // Byte 2 of the flags: how many unfogged areas cover the field. FogArea counts it down and
    // UnFogArea up, and zero is fogged (AoWHSMap.PAS:247 and 265, WordRec(LongRec(FFieldFlags).Hi).Lo).
    public int FogCount
    {
        get => (FieldFlags >> 16).TruncateToByte();
        private set => FieldFlags = (FieldFlags & ~0xFF_00_00) | (value << 16);
    }

    // AoWHSMap.PAS:68
    public void FogChanged() => Visit<Structure>(static (structure, visit) => structure.FogChanged(visit));

    // AoWHSMap.PAS:75
    public void SetFogCount(int fogCount)
    {
        if ((fogCount == 0 && FogCount != 0) || (fogCount != 0 && FogCount == 0))
        {
            FogCount = fogCount;
            FogChanged();
        }
        else
        {
            FogCount = fogCount;
        }
    }

    // AoWHSMap.PAS:90
    public PlayerId? GetPlayer() => HasOwner ? Ask<IFieldOwner, PlayerId>(static (owner, visit) => owner.GetFieldPlayer(visit)) : null;

    /// <summary>Whether the field's answer-flags cache records a sprite that can answer owner queries.</summary>
    public bool HasOwner => (FieldFlags & OwnerFlag) != 0;

    /// <summary>Whether the field's answer-flags cache records a sprite that contributes battle field strength.</summary>
    public bool HasBattleFieldInfo => (FieldFlags & BattleFieldInfoFlag) != 0;

    /// <summary>Whether the field's answer-flags cache records a sprite that can answer AI target queries.</summary>
    public bool HasAITarget => (FieldFlags & AITargetFlag) != 0;

    /// <summary>Returns true when a viewer on this field sees <paramref name="player"/> within <paramref name="radius"/>.</summary>
    public bool SeesFor(PlayerId? player, int radius)
    {
        if ((FieldFlags & ViewerFlag) == 0)
        {
            return false;
        }

        PlayerId? normalizedPlayer = player.NormalizeOptional();
        return Ask<IFieldViewer, bool>((viewer, visit) => viewer.SeesFor(normalizedPlayer, radius: radius, visit: visit)) is true;
    }

    /// <summary>Returns true when a viewer on this field has true sight for <paramref name="player"/> within <paramref name="radius"/>.</summary>
    public bool TrueSightFor(PlayerId? player, int radius)
    {
        if ((FieldFlags & ViewerFlag) == 0)
        {
            return false;
        }

        PlayerId? normalizedPlayer = player.NormalizeOptional();
        return Ask<IFieldViewer, bool>((viewer, visit) => viewer.TrueSightFor(normalizedPlayer, radius: radius, visit: visit)) is true;
    }

    /// <summary>Notifies viewers on this field that a player changed at distance <paramref name="radius"/>.</summary>
    public void NotifyPlayerChanged(int radius)
    {
        if ((FieldFlags & PlayerChangeListenerFlag) != 0)
        {
            Visit<IFieldViewer>((viewer, visit) => viewer.PlayerChanged(radius, visit: visit));
        }
    }

    /// <summary>Sums friendly and enemy battle field strength across sprites on this field.</summary>
    public BattleFieldStrength GetBattleFieldStrength(in BattleFieldInfo info)
    {
        if ((FieldFlags & BattleFieldInfoFlag) == 0)
        {
            return default;
        }

        BattleFieldInfo battleFieldInfo = info;
        return Fold<IBattleFieldInfoSource, BattleFieldStrength>(
            default,
            fold: (total, source, visit) => total + source.GetBattleFieldStrength(in battleFieldInfo, visit: visit));
    }

    // AoWHSMap.PAS:103
    public int GetScannerIcon()
    {
        ScannerIconQuery query = new();
        Visit<IScannerIconSource>((source, visit) => source.AddScannerIcon(query, visit: visit));
        return query.Value;
    }

    // AoWHSMap.PAS:113
    public int GetCombatTerrainTag() => Ask<ICombatTerrainSource, int>(static (source, visit) => source.GetCombatTerrainTag(visit)) ?? 0;

    // AoWHSMap.PAS:122
    public bool GetConcealmentActive() => Fold<SmokeCloud, bool>(false, fold: static (isActive, cloud, visit) => cloud.IsConcealing(visit) || isActive);

    // AoWHSMap.PAS:132
    public bool GetMagicShieldActive() => Fold<Structure, bool>(false, fold: static (isActive, structure, visit) => structure.IsMagicShieldActive(visit) || isActive);

    // AoWHSMap.PAS:142
    public ProductionControl? GetProductionControl() => AskReference<PlayerStructure, ProductionControl>(static (structure, visit) => structure.GetProductionControl(visit));

    // AoWHSMap.PAS:165
    public MoveAction GetMoveAction(PlayerId? player)
    {
        PlayerId? normalizedPlayer = player.NormalizeOptional();
        return Fold<IFieldOwner, MoveAction>(
            MoveAction.Normal,
            fold: (action, owner, visit) => owner.GetMoveAction(normalizedPlayer, currentAction: action, visit: visit));
    }

    // AoWHSMap.PAS:175
    public int GetIndependentRelation()
    {
        sbyte relation = Ask<INegotiationParty, sbyte>(static (party, visit) => party.GetIndependentRelation(visit)) ?? -1;
        return ((int)relation).TruncateToByte();
    }

    // AoWHSMap.PAS:184
    public int GetDefensePriority()
    {
        DefensePriority priority = Ask<Structure, DefensePriority>(static (structure, visit) => structure.GetDefensePriority(visit)) ?? DefensePriority.None;
        return ((int)priority).TruncateToByte();
    }

    // AoWHSMap.PAS:204
    public WallType GetWallType() => (WallType)(Ask<PlayerStructure, int>((structure, visit) => structure.GetWallType(this, visit: visit)) ?? 0);

    // AoWHSMap.PAS:214
    // Only ArmyHexSprite registers 131607, and the game has no subclass of it. A field with no army has none.
    public ArmyHexSprite? GetArmyHexSprite() => FindOwnedChild<ArmyHexSprite>(ArmyHexSprite.ClassId);

    // AoWHSMap.PAS:218
    public void RestoreTerrain() => Visit<ImageLibraryTerrainMapObject>(static (terrain, visit) => terrain.RestoreTerrain(visit));

    public bool GetExplored(PlayerId? player)
    {
        int count = PlayerIdExtensions.ToOriginal(player) & 31;
        return count == 0 || ((uint)FieldFlags & (1u << (count - 1))) != 0;
    }

    public void SetExplored(PlayerId? player, bool value) => SetExploredRaw(player, exploredValue: value ? 1 : 0);

    // The original tests ECX, including the bits above the Boolean byte.
    public void SetExploredRaw(PlayerId? player, int exploredValue)
    {
        int mask = ExploredFlag(player);
        if (exploredValue != 0)
        {
            FieldFlags |= mask;
        }
        else
        {
            FieldFlags &= ~mask;
        }
    }

    internal static int IgnitionChance(MapField mapField)
    {
        int result;
        if (mapField.TerrainType is (>= Map.TerrainType.Grass and <= Map.TerrainType.Wasteland) or Map.TerrainType.Dirt && mapField.FindOwnedChild(Fire.ClassId) is null && !mapField.GetMagicShieldActive())
        {
            result = mapField.OverlayType == Map.OverlayType.DenseVegetation
                ? mapField.TerrainType == Map.TerrainType.Snow ? 40 : mapField.TerrainType == Map.TerrainType.Desert ? 80 : 60
                : mapField.OverlayType == Map.OverlayType.Vegetation
                    ? mapField.TerrainType == Map.TerrainType.Snow ? 10 : mapField.TerrainType == Map.TerrainType.Desert ? 30 : 20
                    : mapField.TerrainType == Map.TerrainType.Snow ? 1 : 5;

            if (mapField.FindNoneTransparentHexSprite(typeof(Structure)) is not null)
            {
                result += 5;
                StrategicMap? strategicMap = mapField.FindEngine()?.StrategicMapOrNull;
                if (strategicMap is not null && strategicMap.GlobalMagicControl.ActiveEnchantments.Contains(GlobalEnchantmentTypes.FireMastery))
                {
                    result += 5;
                }
            }

            if (result < 0)
            {
                return 0;
            }
        }
        else
        {
            return 0;
        }

        return result;
    }
}
