// Translated from AoWE.pas.
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Aow.Engine;
using Aow.Engine.Collections;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.AI.Groups;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.Events;
using Aow.Game.Magic.Spells;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Graphics;
using Aow.Rtl;
using Aow.Rtl.Host;
using static Aow.Rtl.DelphiAssert;
using static Aow.Rtl.DelphiStrings;

namespace Aow.Game.Magic.Abilities;

// UpgradePending. HeroResource. HeroResourceIndex. Experience. _usedSkillPoints. DeathDay.
// DeathPlayer. Level. HeroStatus. HeroName. Nickname. Race. Gender. unit statistics.
// CastSpellInstantly. MovePoints. HitPoints. PowerSource. CastingPoints. CastingManaValue.
// CastingProgress. LibraryId. LibraryName. Registered
public partial class Hero : Troop, IPlayerListObserver, IEditorDropTarget
{
    public new const int ClassId = 131_632;

    public int FaceIndex { get; private set; }

    // SetHeroResourceIndex or the load sets it before the hero is read. A reader that runs for a
    // hero without one asks HeroResourceOrNull.
    [AllowNull]
    public HeroResource HeroResource { get; set; }
    public HeroResource? HeroResourceOrNull => HeroResource;

    public int HeroResourceIndex { get; set; }
    public int Experience { get; set; }
    public int Level { get; private set; }

    private int _usedSkillPoints;

    public bool UpgradePending { get; set; }
    public HeroStatuses HeroStatus { get; private set; }

    private int _deathDay;
    private PlayerId? _deathPlayer = PlayerId.Independent;

    public HeroModes Mode { get; set; }

    public string HeroName { get; set; } = "";
    public string Nickname { get; private set; } = "";
    public int Race { get; private set; }

    private UnitGender _gender;

    public int UnitAttack { get; set; }
    public int UnitDefense { get; private set; }
    public int UnitDamage { get; private set; }
    public int UnitHits { get; private set; }
    public int UnitMoves { get; private set; }
    public int UnitResistance { get; private set; }

    public HeroItems HeroItems { get; }
    public HeroInventory Inventory { get; }

    private bool _castSpellInstantly;
    private int _movePoints;

    public int HitPoints { get; set; }

    public HeroPowerSource PowerSource { get; }

    public int CastingPoints { get; private set; }
    public SpellId? CastingSpellId { get; private set; } = null;

    public override SpellId? GetCastingSpellId() => CastingSpellId;

    public int CastingManaValue { get; private set; }
    public int CastingProgress { get; private set; }
    public int LibraryId { get; set; }
    public string LibraryName { get; set; } = "";

    public bool Registered { get; set; }

    // Hero.PAS:631
    public override void Dispose()
    {
        if (IsDisposed)
        {
            return;
        }

        _ = AddRef();
        _ = AddRef();
        _ = AddRef();
        // { Original repeats the reference increment four times. }
        _ = AddRef();
        if (Registered && FindEngine()?.StrategicMapOrNull is not null)
        {
            GetEngine().StrategicMap.HeroControl.UnregisterHero(this);
        }

        base.Dispose();
        HeroItems.Dispose();
        Inventory.Dispose();
        PowerSource.Dispose();
    }

    // Hero.PAS:683
    public override void SetOwner(CustomNode? owner)
    {
        ThrowIfDisposed();
        if (owner is not null)
        {
            ThrowIfRetired();
        }

        using (PinOperation())
        {
            _ = AddRef();
            base.SetOwner(owner);
            if (UnitStatus.Contains(UnitStatuses.Activated))
            {
                Changed();
            }

            _ = Release();
        }
    }

    // Hero.PAS:1625
    public override void PersistFields(IPersister persister)
    {
        ThrowIfDisposed();
        int oldExperience = default;
        sbyte player = (sbyte)PlayerIdExtensions.ToOriginal(Player);
        HeroResourceIndex = persister.Int32("HeroResourceIndex", value: HeroResourceIndex);
        if (persister.Loading)
        {
            LinkToResource();
        }

        base.PersistFields(persister);
        if (persister.Loading && Mode.Contains(HeroModes.UpdatingFromLibrary))
        {
            Player = PlayerId.FromOriginal(player);
        }

        FaceIndex = persister.Int32("FaceIndex", value: FaceIndex);
        oldExperience = persister.Loading ? persister.Int32("OldExperience", value: oldExperience) : 0;

        HeroName = persister.String("HeroName", value: HeroName);
        Nickname = persister.String("Nickname", value: Nickname);
        Race = persister.UnsignedByte(name: "Race", value: Race);
        CastingPoints = persister.UnsignedByte(name: "CastingPoints", value: CastingPoints);
        CastingSpellId = persister.OptionalId("CastingSpellId", value: CastingSpellId, width: IdWidth.Int32, fallback: 0);
        _gender = persister.Enum("Gender", value: _gender);
        UnitAttack = persister.UnsignedByte(name: "UnitAttack", value: UnitAttack);
        UnitDefense = persister.UnsignedByte(name: "UnitDefense", value: UnitDefense);
        UnitDamage = persister.UnsignedByte(name: "UnitDamage", value: UnitDamage);
        UnitHits = persister.UnsignedByte(name: "UnitHits", value: UnitHits);
        UnitMoves = persister.UnsignedByte(name: "UnitMoves", value: UnitMoves);
        UnitResistance = persister.UnsignedByte(name: "UnitResistance", value: UnitResistance);
        // Hero.PAS:624 sets the level to 1. An absent member reads as 0, which is outside 1 to 30,
        // so a live hero the file does not store keeps the level it already holds.
        int storedLevel = persister.Byte("Level", value: Level.TruncateToByte());
        Level = CountDomain.RequireLoaded(
            persister,
            field: "Level",
            value: CountDomain.PresentOrCurrent(persister, field: "Level", stored: storedLevel, current: Level),
            minimum: CountDomain.HeroLevelMinimum,
            maximum: CountDomain.HeroLevelMaximum,
            objectName: HeroName.Length > 0 ? HeroName : "Hero");
        UpgradePending = persister.Boolean("UpgradePending", value: UpgradePending);
        Experience = persister.Int32("Experience", value: Experience);
        HeroStatus = persister.Set("HeroStatus", value: HeroStatus);
        _deathDay = persister.Int32("DeathDay", value: _deathDay);
        _deathPlayer = persister.OptionalPlayer(name: "DeathPlayer", value: _deathPlayer, width: IdWidth.UnsignedByte, fallback: 0);
        if (persister.Loading && Experience == 0)
        {
            Experience = LevelToExperience((oldExperience >>> 5) + 1);
        }

        _movePoints = persister.UnsignedByte(name: "MovePoints", value: _movePoints);
        HitPoints = persister.UnsignedByte(name: "HitPoints", value: HitPoints);
        CastingManaValue = persister.Int32("CastingManaValue", value: CastingManaValue);
        _castSpellInstantly = persister.Boolean("CastSpellInstantly", value: _castSpellInstantly);
        CastingProgress = persister.Int32("CastingProgress", value: CastingProgress);
        LibraryId = persister.Int32("LibraryId", value: LibraryId, fallback: -1);
        if (!Mode.Contains(HeroModes.UpdatingFromLibrary))
        {
            persister.Object("Inventory", objectValue: Inventory);
            persister.Object("HeroItems", objectValue: HeroItems);
        }
        else
        {
            // The original ReadWrite leaves the stored items unread while the hero updates from its library.
            persister.Skip("Inventory");
            persister.Skip("HeroItems");
        }

        // The original leaves the library name out under the text-only mode of the translate stream.
        if (!persister.Translating())
        {
            LibraryName = persister.String("LibraryName", value: LibraryName);
        }
        _usedSkillPoints = persister.Int32("UsedSkillPoints", value: _usedSkillPoints);
        if (persister.Loading)
        {
            Loaded();
        }
    }

    // Hero.PAS:1694. A hero whose player the new player list no longer has, and that nothing
    // owns, loses its player.
    public virtual void PlayersChangedAfterChildren()
    {
        if (GetEngine().StrategicMap.Players.GetCount() <= PlayerIdExtensions.ToOriginal(Player) && Owner is null)
        {
            SetPlayer(null);
        }
    }

    // Hero.PAS:1705
    public virtual void EditDropAfterChildren(EditorDrop drop) => EditDrop(drop);

    // Hero.PAS:1674
    public virtual void EditDrop(EditorDrop drop)
    {
        MapContainer map = drop.Map;
        int l = drop.Level;
        HexGeometry.PixelToHex(drop.PixelX, vertical: drop.PixelY, out int x, out int y);
        bool placed;
        if (x >= 0 && y >= 0 && x < map.Width && y < map.Height)
        {
            int player;
            StrategicMap strategicMap = GetEngine().StrategicMap;
            if (strategicMap.Status.Contains(HexSpriteMapStatuses.Editting))
            {
                player = PlayerIdExtensions.ToOriginal(strategicMap.MapContainer.GetField(x, y, l).GetPlayer());
                if (player == -1)
                {
                    player = PlayerIdExtensions.ToOriginal(GetEngine().StrategicMap.EditorPlayer);
                }
            }
            else
            {
                player = -1;
            }

            placed = Place(x, y, l, player: PlayerId.FromOriginal((sbyte)player), mode: UnitPlaceModes.None) is not null;
        }
        else
        {
            placed = false;
        }

        drop.IsPlaced = placed;
    }

    // Hero.PAS:1347
    public override bool GetAbilitySetAt(AbilityId index) => base.GetAbilitySetAt(index);

    // Hero.PAS:1344
    public override void SetAbilitySet(AbilityId index, int value) => base.SetAbilitySet(index, value);

    // Hero.PAS:697
    public override AbilitySelectionTypes GetAbilitySelectionTypes() => AbilitySelectionTypes.Editor;

    // Hero.PAS:716
    public override void Changed()
    {
        base.Changed();
        StrategicMap? strategicMap = FindEngine()?.StrategicMapOrNull;
        if (strategicMap is not null && !strategicMap.Status.Contains(HexSpriteMapStatuses.Destroying))
        {
            strategicMap.HeroControl.NotifyHeroChanged(this);
        }
    }

    // Hero.PAS:930
    public override int GetUpkeep() => CountDomain.FitByte(checked((GetLevel() * 2) + 5));

    // Hero.PAS:680
    public override int UnitLevel => Level;

    // Hero.PAS:818
    public override int GetRace() => HeroResource.Race;

    // Hero.PAS:1426
    public override int GetInherentAttack() => (HeroResource.Attack + UnitAttack).TruncateToSByte();

    // Hero.PAS:1445
    public override int GetInherentDefense() => (HeroResource.Defense + UnitDefense).TruncateToSByte();

    // Hero.PAS:1464
    public override int GetInherentDamage() => (HeroResource.Damage + UnitDamage).TruncateToSByte();

    // Hero.PAS:1483
    public override int InherentResistance => (HeroResource.Resistance + UnitResistance).TruncateToSByte();

    // Hero.PAS:1429
    public override int GetAttack()
    {
        int count = GetAbilityCount();
        int result = 0;
        // { Original includes the ability-count index in the scan. }
        for (int i = 0; i <= count; i++)
        {
            AbilityOwner? owner = GetSuperlativeEnabledAbilityOwner(AbilityId.FromInt32(i));
            if (owner is not null)
            {
                result = (result + owner.GetAbilityAttack(AbilityId.FromInt32(i))).TruncateToSByte();
            }
        }

        result = (HeroItems.GetAttack() + UnitAttack + result + HeroResource.Attack).TruncateToSByte();
        if (result < 1)
        {
            result = 1;
        }

        return result > 10 ? 10 : result;
    }

    // Hero.PAS:1448
    public override int GetDefense()
    {
        int count = GetAbilityCount();
        int result = 0;
        // { Original includes the ability-count index in the scan. }
        for (int i = 0; i <= count; i++)
        {
            AbilityOwner? owner = GetSuperlativeEnabledAbilityOwner(AbilityId.FromInt32(i));
            if (owner is not null)
            {
                result = (result + owner.GetAbilityDefense(AbilityId.FromInt32(i))).TruncateToSByte();
            }
        }

        int defense = HeroItems.GetDefense();
        Morale morale = GetMorale();
        result = (defense + UnitDefense + result + HeroResource.Defense + MoraleDefense[(int)morale]).TruncateToSByte();
        if (result < 1)
        {
            result = 1;
        }

        return result > 10 ? 10 : result;
    }

    // Hero.PAS:1467
    public override int GetDamage()
    {
        int count = GetAbilityCount();
        int result = 0;
        // { Original includes the ability-count index in the scan. }
        for (int i = 0; i <= count; i++)
        {
            AbilityOwner? owner = GetSuperlativeEnabledAbilityOwner(AbilityId.FromInt32(i));
            if (owner is not null)
            {
                result = (result + owner.GetAbilityDamage(AbilityId.FromInt32(i))).TruncateToSByte();
            }
        }

        result = (HeroItems.GetDamage() + UnitDamage + result + HeroResource.Damage).TruncateToSByte();
        if (result < 1)
        {
            result = 1;
        }

        return result > 10 ? 10 : result;
    }

    // Hero.PAS:1486
    public override int GetResistance()
    {
        int count = GetAbilityCount();
        int result = 0;
        // { Original includes the ability-count index in the scan. }
        for (int i = 0; i <= count; i++)
        {
            AbilityOwner? owner = GetSuperlativeEnabledAbilityOwner(AbilityId.FromInt32(i));
            if (owner is not null)
            {
                result = (result + owner.GetAbilityResistance(AbilityId.FromInt32(i))).TruncateToSByte();
            }
        }

        int resistance = HeroItems.GetResistance();
        Morale morale = GetMorale();
        result = (resistance + UnitResistance + result + HeroResource.Resistance + MoraleResistance[(int)morale]).TruncateToSByte();
        if (result < 1)
        {
            result = 1;
        }

        return result > 10 ? 10 : result;
    }

    // Hero.PAS:1502
    public override int GetHits()
    {
        int result = (HeroResource.Hits + UnitHits).TruncateToSByte();
        if (result < 1)
        {
            result = 1;
        }

        return result > 30 ? 30 : result;
    }

    // Hero.PAS:1509
    public override int Moves
    {
        get
        {
            int result = (HeroResource.Moves + UnitMoves).TruncateToSByte();
            if (result < 1)
            {
                result = 1;
            }

            return result > 50 ? 50 : result;
        }
    }

    // Hero.PAS:842
    public override int GetMovePoints() => _movePoints;

    // Hero.PAS:845
    public override void SetMovePoints(int value)
    {
        if (Moves < value)
        {
            value = Moves;
        }

        _movePoints = value;
    }

    // Hero.PAS:851
    public override int GetHitPoints() => HitPoints;

    // Hero.PAS:854
    public override void SetHitPoints(sbyte value)
    {
        if (GetHits() < value)
        {
            value = (sbyte)GetHits();
        }

        if (value < 0)
        {
            value = 0;
        }

        HitPoints = value;
        UpdateDefensiveStrength();
    }

    // Hero.PAS:824
    public override MoveTypes GetMoveTypes()
    {
        MoveTypes result = base.GetMoveTypes();
        return result | HeroItems.GetMoveTypes();
    }

    // Hero.PAS:830
    public override DamageTypes GetImmunityTypes()
    {
        DamageTypes result = base.GetImmunityTypes();
        return result | HeroItems.GetImmunityTypes();
    }

    // Hero.PAS:836
    public override DamageTypes GetProtectionTypes()
    {
        DamageTypes result = base.GetProtectionTypes();
        return result | HeroItems.GetProtectionTypes();
    }

    // Hero.PAS:1596
    public override LibraryImage? GetFace()
    {
        if (!GetAbilityEnabled(AbilityId.CosmagicSurgery))
        {
            FaceResource? resource = GetEngine().GamePack.FaceResources.GetFaceResource(FaceIndex);
            return resource?.GetCellImage();
        }
        else
        {
            int index = ((CosmagicSurgeryEnchantment)GetAbilityData<UnitEnchantmentAbilityData>(AbilityId.CosmagicSurgery).Enchantment).FaceIndex;
            return GetEngine().GamePack.FaceResources.GetFaceResource(index)?.GetCellImage();
        }
    }

    // Hero.PAS:821
    public override string GetName() => HeroName;

    // Hero.PAS:862
    public override Alignment GetAlignment()
    {
        if (GetAbilityEnabled(AbilityId.Possessed))
        {
            return Alignment.PureEvil;
        }
        else
        {
            int race = Race;
            GamePack gamePack = GetEngine().GamePack;
            return gamePack.RaceResources.FindRaceResource(race) is not null
                ? gamePack.RaceResources.GetRaceResource(race).Alignment
                : HeroResource.Alignment;
        }
    }

    // Hero.PAS:1538
    public override LibraryImage? GetPreviewImage() => HeroResourceOrNull?.GetPreviewImage();

    // Hero.PAS:732
    public override UnitGender Gender => _gender;

    // Hero.PAS:735
    public override UnitType GetUnitType() => UnitType.Humanoid;

    // Hero.PAS:1003
    public override int UnitGraphicsResourceIndex => HeroResource.UnitGraphicsResourceIndex;

    // Hero.PAS:644
    public override int GetCampaignTransferPoints()
    {
        int result = base.GetCampaignTransferPoints();
        return result / 2;
    }

    // Hero.PAS:1522
    public override int GetCastingPointsMax() => GetAbilityEnabled(AbilityId.SpellCasting) ? (GetAbilityLevel(AbilityId.SpellCasting) * 10).TruncateToSByte() : 0;

    // Hero.PAS:1528
    public override int GetCastingPoints() => CastingPoints;

    // Hero.PAS:1531
    public override void SetCastingPoints(int value)
    {
        if (value > GetCastingPointsMax())
        {
            value = GetCastingPointsMax();
        }

        CastingPoints = value;
        Changed();
    }

    // Hero.PAS:1516
    public override int GetPowerGeneration() => GetAbilityEnabled(AbilityId.SpellCasting) ? GetAbilityLevel(AbilityId.SpellCasting) * 5 : 0;

    // Hero.PAS:738
    public override void NewDay()
    {
        base.NewDay();
        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (strategicMap.Day == 1)
        {
            if ((GetEngine().Campaign is null || strategicMap.Players.FindPlayer(Player) is null || strategicMap.Players.GetPlayers(Player).PlayerType != PlayerType.Human) && (!strategicMap.LeadersFixed || this is not Leader))
            {
                _usedSkillPoints = GetSkillPoints();
            }

            UpdateSettings();
        }
    }

    // Hero.PAS:1311
    public override void NewTurn(PlayerId player)
    {
        base.NewTurn(player);
        if (player == Player)
        {
            ValidateHeroUpgrade();
            sbyte castingPoints = (sbyte)GetCastingPointsMax();
            CastingPoints = castingPoints;
            if (CastingSpellId is not null && CastingManaValue < CastingProgress)
            {
                CastingManaValue += castingPoints;
                CastingPoints = 0;
                if (CastingManaValue > CastingProgress)
                {
                    CastingPoints = (CastingManaValue - CastingProgress).TruncateToSByte();
                    CastingManaValue = CastingProgress;
                }

                if (CastingManaValue == CastingProgress)
                {
                    // The initializer below sets it.
                    EventLogbook logControl = null!;
                    SpellCastEventLog log = RefCountedInitialization.Run(
                        () => new SpellCastEventLog(null, holder: CreationHolder()),
                        initialize: built =>
                        {
                            built.Player = Player;
                            built.UnitId = UnitId;
                            built.SpellId = CastingSpellId;
                            logControl = GetEngine().StrategicMap.Players.GetPlayers(Player).EventLogbook;
                        });
                    RefCountedInitialization.HandOffAndRelease(log, handOff: () =>
                    {
                        logControl.AddEvent(log);
                        StrategicMap strategicMap = GetEngine().StrategicMap;
                        if (strategicMap.SeatedPlayer == Player && strategicMap.Players.GetPlayers(Player).PlayerType == PlayerType.Human)
                        {
                            _ = log.Execute(false, trigger: ExecuteTrigger.Event, done: null);
                        }
                    });
                }
            }
        }
    }

    // Hero.PAS:1418
    public override int GetAbilityLevel(AbilityId abilityId)
    {
        AbilityOwner owner = GetSuperlativeAbilityOwner(abilityId) ?? this;
        return GetEngine().GamePack.AbilityControl[abilityId].GetLevel(owner);
    }

    // Hero.PAS:1396
    public override bool GetAbilityEnabled(AbilityId abilityId) => base.GetAbilityEnabled(abilityId) || HeroItems.GetAbilityEnabled(abilityId) || Inventory.GetAbilityEnabled(abilityId);

    // Hero.PAS:1403
    public override bool GetAbilitySet(AbilityId abilityId) => base.GetAbilitySet(abilityId) || HeroItems.GetAbilitySet(abilityId) || Inventory.GetAbilitySet(abilityId);

    // Hero.PAS:1410
    public override string GetAbilityName(AbilityId abilityId)
    {
        AbilityOwner owner = GetSuperlativeAbilityOwner(abilityId) ?? this;
        return GetEngine().GamePack.AbilityControl[abilityId].GetName(owner);
    }

    // Hero.PAS:1393
    public override AbilityOwner? GetAbilityOwner(AbilityId abilityId) => GetSuperlativeAbilityOwner(abilityId);

    // Hero.PAS:1353
    public override int GetAbilityCount()
    {
        int result = OwnAbilityCount;
        int count = HeroItems.GetAbilityCount();
        if (count > result)
        {
            result = count;
        }

        count = Inventory.GetAbilityCount();
        return count > result ? count : result;
    }

    // Hero.PAS:1028
    public override int GetExperience() => Experience;

    // Hero.PAS:1031
    public override void SetExperience(int value)
    {
        Experience = value;
        int maximum = LevelToExperience(LevelMax);
        if (maximum < Experience)
        {
            Experience = maximum;
        }

        Changed();
    }

    // Hero.PAS:1063
    public override int GetNextLevelExperience()
    {
        int level = GetLevel();
        int maximum = LevelMax;
        return level < maximum ? LevelToExperience(level + 1) : LevelToExperience(level);
    }

    // Hero.PAS:729
    public override DelphiStringCollection? Description => null;

    // Hero.PAS:933
    public override void SetPlayer(PlayerId? player)
    {
        ThrowIfDisposed();
        if (player != Player)
        {
            bool condition = Player is not null;
            if (condition)
            {
                int count = GetEngine().StrategicMap.Players.Count;
                condition = PlayerIdExtensions.ToOriginal(Player) < count;
            }

            if (condition)
            {
                _ = GetEngine().StrategicMap.Players.GetPlayers(Player).MagicControl.UnregisterPowerSource(PowerSource);
                _ = GetEngine().StrategicMap.Players.GetPlayers(Player).Heroes.RemoveChild(this);
            }

            base.SetPlayer(player);
            if (Player is not null)
            {
                _ = GetEngine().StrategicMap.Players.GetPlayers(Player).Heroes.AddChild(this);
                _ = GetEngine().StrategicMap.Players.GetPlayers(Player).MagicControl.RegisterPowerSource(PowerSource);
                GetEngine().StrategicMap.Players.GetPlayers(Player).ResetBaseHeroJoinDay();
            }
        }
    }

    // Hero.PAS:726
    public override int GetObtainValue() => (GetLevel() * 50) + 75;

    // Hero.PAS:914
    public override bool CanActivate()
    {
        bool result = base.CanActivate();
        if (result && !Registered && UnitId != -1)
        {
            Hero? hero = GetEngine().StrategicMap.HeroControl.FindId(UnitId);
            return hero is null || hero == this || (hero.Owner is null && CompatibleHero(hero));
        }

        return result;
    }

    // Hero.PAS:964
    public override void Activate()
    {
        ThrowIfDisposed();
        ThrowIfRetired();
        if (UnitId != -1)
        {
            Hero? hero = GetEngine().StrategicMap.HeroControl.FindId(UnitId);
            if (hero is not null && hero != this && hero.Owner is null && CompatibleHero(hero))
            {
                GetEngine().StrategicMap.HeroControl.UnregisterHero(hero);
            }
        }

        if (GetEngine().StrategicMap.Status.Contains(HexSpriteMapStatuses.Editting))
        {
            Level = GetLevel();
        }

        if (HeroResourceIndex == -1)
        {
            SetHeroResourceIndex(0);
        }

        if (PlayerIdExtensions.ToOriginal(Player) > 0 && GetEngine().StrategicMap.Players.FindPlayer(Player) is null && Owner is null)
        {
            Player = null;
        }

        // The original clears a detached hero's group before activation. A load keeps the id when that group is already in the manager.
        if (Owner is null && GroupId != 0 && ClearsDetachedGroupId())
        {
            GroupId = 0;
        }

        base.Activate();
        StrategicMap? strategicMap = FindEngine()?.StrategicMapOrNull;
        if (strategicMap is not null)
        {
            if (!Mode.Contains(HeroModes.SkipLibraryUpdate) && (strategicMap.Status.Contains(HexSpriteMapStatuses.Editting) || strategicMap.Day == 0))
            {
                UpdateFromLibrary();
            }

            if (!Registered)
            {
                _ = GetEngine().StrategicMap.HeroControl.RegisterHero(this);
            }

            if (Player is not null && Owner is not null)
            {
                _ = GetEngine().StrategicMap.Players.GetPlayers(Player).MagicControl.RegisterPowerSource(PowerSource);
                _ = GetEngine().StrategicMap.Players.GetPlayers(Player).Heroes.AddChild(this);
            }

            Inventory.Items.RegisterItems();
            HeroItems.Items.RegisterItems();
        }
    }

    // Play still clears. A load clears when the group is missing, and the emulation switch always clears.
    private bool ClearsDetachedGroupId()
    {
        if (GateSwitches.EmulateOriginalBugs)
        {
            return true;
        }

        GameEngine? engine = FindEngine();
        if (engine is null || (engine.Status & HexSpriteEngineStatuses.LoadingHsm) == HexSpriteEngineStatuses.None)
        {
            return true;
        }

        AIGroupManager? manager = engine.StrategicMapOrNull?.AIGroupManagerOrNull;
        return manager is null || manager.Groups.FindId(GroupId) is null;
    }

    // Hero.PAS:993
    public override void Deactivate()
    {
        ThrowIfDisposed();
        bool condition = Player is not null;
        if (condition)
        {
            int count = GetEngine().StrategicMap.Players.Count;
            condition = PlayerIdExtensions.ToOriginal(Player) < count;
        }

        if (condition)
        {
            _ = GetEngine().StrategicMap.Players.GetPlayers(Player).MagicControl.UnregisterPowerSource(PowerSource);
            _ = GetEngine().StrategicMap.Players.GetPlayers(Player).Heroes.RemoveChild(this);
        }

        base.Deactivate();
    }

    // Hero.PAS:765
    public override bool CanJoin(PlayerId? player)
    {
        bool result;
        if (Race != -1)
        {
            StrategicMap strategicMap = GetEngine().StrategicMap;
            Player playerLocal = strategicMap.Players.GetPlayers(player);
            Status playerRelation = strategicMap.Races.GetRace(Race).GetPlayerRelation(player);
            result = playerRelation is Status.Polite or Status.Friendly;
            if (result)
            {
                bool condition = Group is null || Group.GroupClass.Behavior != GroupBehavior.Refuge;
                if (condition)
                {
                    bool test = !GetAbilityEnabled(AbilityId.Resurrected) || player != _deathPlayer;
                    if (!test)
                    {
                        Player players = strategicMap.Players.GetPlayers(player);
                        test = _deathDay + 2 < players.Day;
                    }

                    condition = test;
                }

                if (condition)
                {
                    return result && playerLocal.Heroes.Count < playerLocal.HeroCountMax && GetLevel() <= playerLocal.GetHeroJoinLevelMax();
                }
            }
        }
        else
        {
            return false;
        }

        return result;
    }

    // Hero.PAS:794
    public override bool OfferToJoin(PlayerId? player)
    {
        bool result;
        if (CanJoin(player))
        {
            Player playerLocal = GetEngine().StrategicMap.Players.GetPlayers(player);
            if (EmergedToPlayer() is null)
            {
                if ((!GetAbilityEnabled(AbilityId.Resurrected) || player != _deathPlayer) && (Group is null || Group.GroupClass.Behavior != GroupBehavior.Refuge))
                {
                    int chance = playerLocal.GetHeroJoinChance(GetLevel());
                    int seed = GetEngine().Random.Seed;
                    StrategicMap strategicMap = GetEngine().StrategicMap;
                    GetEngine().Random.Seed = (strategicMap.InitialRandomSeed + strategicMap.Day + (UnitId * 16)) & 0b1111_1111_1000;
                    result = GetEngine().Random.Next(100) < chance;
                    GetEngine().Random.Seed = seed;
                }
                else
                {
                    return true;
                }
            }
            else
            {
                return player == EmergedToPlayer();
            }
        }
        else
        {
            return false;
        }

        return result;
    }

    // Hero.PAS:706
    public override int Show(int X, int Y, in LockedSurface lockedSurface, in UnitShowInfo info)
    {
        int result = base.Show(X, Y, lockedSurface, info);
        if (info.Overlays.Contains(UnitOverlayModes.Rank))
        {
            GetEngine().CombatFont.Color = Color.White;
            int level = GetLevel();
            GetEngine().CombatFont.SetTextCentered(X + 43, Y + 12, text: level.ToString(CultureInfo.InvariantCulture), lockedSurface);
        }

        return result;
    }

    // Hero.PAS:885
    public override void Killed()
    {
        ThrowIfDisposed();
        using (PinOperation())
        {
            // IsHeldByBattle is true only while some CombatUnit.Troop points at this hero.
            // Out-of-battle kills never enter SetUnit, so the count stays 0.
            bool retireUnregistered = Owner is not null && CanRetire && !IsHeldByBattle;
            for (int i = Inventory.Items.Count - 1; i >= 0; i--)
            {
                if (Inventory.Items.GetItem(i) is not null)
                {
                    // Tested above, and nothing changed the slot in between.
                    DropAtDeath(Inventory.Items.GetItem(i)!);
                }
            }

            for (int positionOrdinal = (int)HeroItemPosition.AttackSlot; positionOrdinal <= (int)HeroItemPosition.RightRingSlot; positionOrdinal++)
            {
                HeroItemPosition position = (HeroItemPosition)positionOrdinal;
                if (HeroItems.GetPositionItem(position) is not null)
                {
                    // Tested above, and nothing changed the slot in between.
                    DropAtDeath(HeroItems.GetPositionItem(position)!);
                }
            }

            // A death that failed runs again (deviations.md section 260), and the hero can have lost its player by then.
            if (Player is not null || GateSwitches.EmulateOriginalBugs)
            {
                _deathDay = GetEngine().StrategicMap.Players.GetPlayers(Player).Day;
                _deathPlayer = Player;
            }

            // Retire before Troop.Killed when no battle unit holds this hero.
            // Its virtual SetPlayer detaches a Leader through SetOwner.
            // RetireForLeavePlay also drops the AI group before the retire.
            if (retireUnregistered)
            {
                RetireForLeavePlay();
            }

            base.Killed();
            HeroStatus |= HeroStatuses.Died;
            SetPlayer(null);
            SetOwner(null);
        }
    }

    // A hero that dies in a battle without a place on a map kept its items, and they were gone: a hero that
    // Decay ends after the battle, or one below deck on a ship that sinks. The items go where the items of the
    // battlefield go (deviations.md section 221).
    private void DropAtDeath(Item item)
    {
        EngineObject? holder = item.Owner;
        _ = ExecutePlaceItem(item.ItemId, position: HeroItemPosition.Ground);
        if (item.Owner == holder && !GateSwitches.EmulateOriginalBugs && GetEngine().StrategicMap.Combat is { } battle && battle.Holds(this))
        {
            battle.LeaveItem(item);
        }
    }

    // Hero.PAS:902
    public override void Resurrect()
    {
        base.Resurrect();
        HeroStatus &= ~HeroStatuses.Died;
    }

    // Hero.PAS:908
    public override void Animate()
    {
        base.Animate();
        HeroStatus &= ~HeroStatuses.Died;
    }

    // Hero.PAS:691
    public virtual string GetNickname() => Nickname;

    // Hero.PAS:694
    public virtual void SetNickname(string value) => Nickname = value;

    // Hero.PAS:1615
    public virtual void SetHeroResourceIndex(int value)
    {
        GamePack gamePack = GetEngine().GamePack;
        if (gamePack.HeroResources.GetHeroResource(value) is not null && value != HeroResourceIndex)
        {
            HeroResourceIndex = value;
            HeroResource = gamePack.HeroResources.GetHeroResource(value);
            ResetResourceSettings();
        }
    }

    // Hero.PAS:650
    public string GetLibraryName()
    {
        string result = LibraryName;
        return IsEmpty(result) ? AbilityRules.TranslateResourceString(GetEngine(), S: GameText.SystemText) : result;
    }

    // Hero.PAS:656
    public void UpdateFromLibraryBegin() => Mode |= HeroModes.UpdatingFromLibrary;

    // Hero.PAS:659
    public void UpdateFromLibraryEnd() => Mode &= ~HeroModes.UpdatingFromLibrary;

    // Hero.PAS:662
    public void UpdateFromLibrary()
    {
        if (LibraryId != -1)
        {
            Hero? hero = GetEngine().GamePack.HeroLibraries.FindHero(LibraryName, LibraryId);
            if (hero is not null)
            {
                int id = UnitId;
                UpdateFromLibraryBegin();
                try
                {
                    Assign(hero, engine: GetEngine());
                }
                finally
                {
                    UpdateFromLibraryEnd();
                }

                UnitId = id;
                Changed();
            }
        }
    }

    // Hero.PAS:703
    public bool LibraryHero => LibraryId != -1;

    // Hero.PAS:751
    public int UsedSkillPoints()
    {
        int result = (UnitAttack * 5) + (UnitDefense * 5) + (UnitDamage * 10) + (UnitResistance * 5) + (UnitHits * 5) + (UnitMoves * 2);
        for (int i = OwnAbilityCount - 1; i >= 0; i--)
        {
            if (GetAbilitySetAt(AbilityId.FromInt32(i)))
            {
                GamePack gamePack = GetEngine().GamePack;
                result += gamePack.AbilityControl[AbilityId.FromInt32(i)].GetSkillPoints(this);
                if (HeroResource.Abilities.GetAbilitySetAt(AbilityId.FromInt32(i)))
                {
                    result -= gamePack.AbilityControl[AbilityId.FromInt32(i)].GetSkillPoints(HeroResource.Abilities);
                }
            }
        }

        return result;
    }

    // Hero.PAS:782
    public PlayerId? EmergedToPlayer()
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        int i = strategicMap.Players.Count;
        sbyte result = -1;
        while (i != 1 && result == -1)
        {
            i -= 1;
            if (strategicMap.Players.GetPlayers(i).EmergingHeroId == UnitId)
            {
                result = (sbyte)i;
            }
        }

        return PlayerId.FromOriginal(result);
    }

    // Hero.PAS:875
    public void DropItemsOnMap(StrategicMap map, int X, int Y, int L)
    {
        for (int i = Inventory.Items.Count - 1; i >= 0; i--)
        {
            _ = (Inventory.Items.GetItem(i)?.PlaceOnMap(map, (sbyte)X, (sbyte)Y, (sbyte)L));
        }

        for (int positionOrdinal = (int)HeroItemPosition.AttackSlot; positionOrdinal <= (int)HeroItemPosition.RightRingSlot; positionOrdinal++)
        {
            HeroItemPosition position = (HeroItemPosition)positionOrdinal;
            _ = (HeroItems.GetPositionItem(position)?.PlaceOnMap(map, (sbyte)X, (sbyte)Y, (sbyte)L));
        }
    }

    // Hero.PAS:952
    public bool CompatibleHero(Hero hero)
    {
        int groupId = GroupId;
        int otherGroupId = hero.GroupId;
        hero.GroupId = 0;
        GroupId = 0;
        try
        {
            return hero.Compare(this, engine: GetEngine());
        }
        finally
        {
            hero.GroupId = otherGroupId;
            GroupId = groupId;
        }
    }

    // Hero.PAS:1006
    public int GetSkillPoints()
    {
        StrategicMap? strategicMap = FindEngine()?.StrategicMapOrNull;
        if (strategicMap is not null && !strategicMap.Status.Contains(HexSpriteMapStatuses.Editting))
        {
            int usedSkillPoints = UsedSkillPoints();
            return (Level * 10) + 15 - usedSkillPoints - _usedSkillPoints;
        }
        else
        {
            int usedSkillPoints = UsedSkillPoints();
            return (Level * 10) + 15 - usedSkillPoints;
        }
    }

    // Hero.PAS:1013
    public int SkillPointsMax => (Level * 10) + 15 - _usedSkillPoints;

    // Hero.PAS:1016
    public int LevelMax
    {
        get
        {
            int result = 30;
            StrategicMap? strategicMap = FindEngine()?.StrategicMapOrNull;
            if (strategicMap is not null && strategicMap.CampaignSettings is not null && strategicMap.CampaignSettings.HeroLevelMax > 0)
            {
                int maximum = strategicMap.CampaignSettings.HeroLevelMax;
                if (maximum < result)
                {
                    return maximum;
                }
            }

            return result;
        }
    }

    // Hero.PAS:1040
    public int LevelToExperience(int level)
    {
        int total = 0;
        for (int i = 1; i <= level - 1; i++)
        {
            int quotient = i / 5;
            if (quotient <= 5)
            {
                total += s_heroExperienceTable[quotient].Experience;
            }
        }

        return total;
    }

    // Hero.PAS:1049
    public int ExperienceToLevel(int experience)
    {
        int level = 1;
        int total = 0;
        int maximum = LevelMax;
        do
        {
            total += s_heroExperienceTable[level / 5].Experience;
            if (experience < total)
            {
                break;
            }

            level += 1;
        }
        while (!(level >= maximum));
        return level;
    }

    // Hero.PAS:1071
    public int GetLevel() => ExperienceToLevel(Experience);

    // Hero.PAS:1076
    public void SetLevel(int value)
    {
        int maximum = LevelMax;
        if (value < 1)
        {
            value = 1;
        }

        if (maximum < value)
        {
            value = maximum;
        }

        int level = GetLevel();
        if (level > value)
        {
            int points = GetSkillPoints();
            while (points >= 10 && level != value)
            {
                level -= 1;
                points -= 10;
            }

            value = level;
        }

        Experience = LevelToExperience(value);
        Level = value;
    }

    // Hero.PAS:1097
    public HeroType HeroType => HeroResource.HeroType;

    // Hero.PAS:1100
    public void SetUnitAttack(int value)
    {
        if (value < 0)
        {
            value = 0;
        }

        if (value + HeroResource.Attack > 10)
        {
            value = (10 - HeroResource.Attack).TruncateToSByte();
        }

        if (value > UnitAttack)
        {
            int points = GetSkillPoints();
            while (points >= 5 && value != UnitAttack)
            {
                UnitAttack = (UnitAttack + 1).TruncateToSByte();
                points -= 5;
            }
        }
        else
        {
            UnitAttack = value;
        }
    }

    // Hero.PAS:1117
    public void SetUnitDefense(int value)
    {
        if (value < 0)
        {
            value = 0;
        }

        if (value + HeroResource.Defense > 10)
        {
            value = (10 - HeroResource.Defense).TruncateToSByte();
        }

        if (value > UnitDefense)
        {
            int points = GetSkillPoints();
            while (points >= 5 && value != UnitDefense)
            {
                UnitDefense = (UnitDefense + 1).TruncateToSByte();
                points -= 5;
            }
        }
        else
        {
            UnitDefense = value;
        }
    }

    // Hero.PAS:1134
    public void SetUnitDamage(int value)
    {
        if (value < 0)
        {
            value = 0;
        }

        if (value + HeroResource.Damage > 10)
        {
            value = (10 - HeroResource.Damage).TruncateToSByte();
        }

        if (value > UnitDamage)
        {
            int points = GetSkillPoints();
            while (points >= 10 && value != UnitDamage)
            {
                UnitDamage = (UnitDamage + 1).TruncateToSByte();
                points -= 10;
            }
        }
        else
        {
            UnitDamage = value;
        }
    }

    // Hero.PAS:1151
    public void SetUnitHits(int value)
    {
        if (value < 0)
        {
            value = 0;
        }

        if (value + HeroResource.Hits > 30)
        {
            value = (30 - HeroResource.Hits).TruncateToSByte();
        }

        if (value > UnitHits)
        {
            int points = GetSkillPoints();
            while (points >= 5 && value != UnitHits)
            {
                UnitHits = (UnitHits + 1).TruncateToSByte();
                points -= 5;
            }
        }
        else
        {
            UnitHits = value;
        }
    }

    // Hero.PAS:1168
    public void SetUnitMoves(int value)
    {
        if (value < 0)
        {
            value = 0;
        }

        if (value + HeroResource.Moves > 50)
        {
            value = (50 - HeroResource.Moves).TruncateToSByte();
        }

        if (value > UnitMoves)
        {
            int points = GetSkillPoints();
            while (points >= 2 && value != UnitMoves)
            {
                UnitMoves = (UnitMoves + 1).TruncateToSByte();
                points -= 2;
            }
        }
        else
        {
            UnitMoves = value;
        }
    }

    // Hero.PAS:1185
    public void SetUnitResistance(int value)
    {
        if (value < 0)
        {
            value = 0;
        }

        if (value + HeroResource.Resistance > 10)
        {
            value = (10 - HeroResource.Resistance).TruncateToSByte();
        }

        if (value > UnitResistance)
        {
            int points = GetSkillPoints();
            while (points >= 5 && value != UnitResistance)
            {
                UnitResistance = (UnitResistance + 1).TruncateToSByte();
                points -= 5;
            }
        }
        else
        {
            UnitResistance = value;
        }
    }

    // Hero.PAS:1202
    public void LinkToResource() => HeroResource = GetEngine().GamePack.HeroResources.GetHeroResource(HeroResourceIndex);

    // Hero.PAS:1207
    public void Loaded()
    {
        if (HeroResourceOrNull is not null)
        {
            UpdateDefaultAbilities(HeroResource.Abilities);
            SetUnitAttack(UnitAttack);
            SetUnitDefense(UnitDefense);
            SetUnitResistance(UnitResistance);
            SetUnitDamage(UnitDamage);
            SetUnitHits(UnitHits);
            SetUnitMoves(UnitMoves);
        }
    }

    // Hero.PAS:1221
    public void ListSpells(SpellList list) => GetEngine().StrategicMap.Players.GetPlayers(Player).MagicControl.ListSpells(list, spellTypes: SpellTypes.Combat | SpellTypes.Unit | SpellTypes.Global);

    private enum HeroUpgradeKind
    {
        Attack = 0,
        Defense = 1,
        Resistance = 2,
        Damage = 3,
        Hits = 4,
        Leadership = 5,
        Archery = 6,
        SpellCasting = 7,
    }

    private readonly record struct UpgradeOption(HeroUpgradeKind Kind, int Weight);

    // Hero.PAS:1226
    public void ExecuteUpgradeHeroAI()
    {
        List<UpgradeOption> choices = [];
        while (true)
        {
            choices.Clear();
            int points = GetSkillPoints();
            if (points >= 5 && UnitAttack + HeroResource.Attack < 10)
            {
                choices.Add(new UpgradeOption(HeroUpgradeKind.Attack, Weight: 10));
            }

            if (points >= 5 && UnitDefense + HeroResource.Defense < 10)
            {
                choices.Add(new UpgradeOption(HeroUpgradeKind.Defense, Weight: 25));
            }

            if (points >= 5 && UnitResistance + HeroResource.Resistance < 10)
            {
                choices.Add(new UpgradeOption(HeroUpgradeKind.Resistance, Weight: 10));
            }

            if (points >= 10 && UnitDamage + HeroResource.Damage < 10)
            {
                choices.Add(new UpgradeOption(HeroUpgradeKind.Damage, Weight: 10));
            }

            if (points >= 5 && UnitHits + HeroResource.Hits < 30)
            {
                choices.Add(new UpgradeOption(HeroUpgradeKind.Hits, Weight: 10));
            }

            GamePack gamePack = GetEngine().GamePack;
            if (gamePack.AbilityControl[AbilityId.Leadership].CanExpand(this) && points >= gamePack.AbilityControl[AbilityId.Leadership].ExpandCost(this))
            {
                choices.Add(new UpgradeOption(HeroUpgradeKind.Leadership, Weight: 10));
            }

            if (gamePack.AbilityControl[AbilityId.Archery].CanExpand(this) && points >= gamePack.AbilityControl[AbilityId.Archery].ExpandCost(this))
            {
                choices.Add(new UpgradeOption(HeroUpgradeKind.Archery, Weight: 10));
            }

            if (gamePack.AbilityControl[AbilityId.SpellCasting].CanExpand(this))
            {
                int spellWeight = points >= gamePack.AbilityControl[AbilityId.SpellCasting].ExpandCost(this) ? 9_999 : 100;
                choices.Add(new UpgradeOption(HeroUpgradeKind.SpellCasting, Weight: spellWeight));
            }

            if (choices.Count != 0)
            {
                GetEngine().Random.Seed = GetEngine().StrategicMap.Random(16777215);
                int index = choices.PickWeightedIndex(weight: option => option.Weight, bonus: 0, generator: GetEngine().Random);
                UpgradeOption choice = choices[index];
                switch (choice.Kind)
                {
                    case HeroUpgradeKind.Attack:
                        SetUnitAttack((UnitAttack + 1).TruncateToSByte());
                        break;
                    case HeroUpgradeKind.Defense:
                        SetUnitDefense((UnitDefense + 1).TruncateToSByte());
                        break;
                    case HeroUpgradeKind.Resistance:
                        SetUnitResistance((UnitResistance + 1).TruncateToSByte());
                        break;
                    case HeroUpgradeKind.Damage:
                        SetUnitDamage((UnitDamage + 1).TruncateToSByte());
                        break;
                    case HeroUpgradeKind.Hits:
                        SetUnitHits((UnitHits + 1).TruncateToSByte());
                        break;
                    case HeroUpgradeKind.Leadership:
                        _ = ExpandAbility(AbilityId.Leadership);
                        break;
                    case HeroUpgradeKind.Archery:
                        _ = ExpandAbility(AbilityId.Archery);
                        break;
                    case HeroUpgradeKind.SpellCasting:
                        if (points >= GetEngine().GamePack.AbilityControl[AbilityId.SpellCasting].ExpandCost(this))
                        {
                            _ = ExpandAbility(AbilityId.SpellCasting);
                        }
                        else
                        {
                            points = 0;
                        }

                        break;
                    default:
                        break;
                }
            }

            if (choices.Count == 0 || GetSkillPoints() == 0 || points == 0)
            {
                break;
            }
        }
    }

    // Hero.PAS:1269
    public void ValidateHeroUpgrade()
    {
        MapCoordinate coordinate42 = GetLocation();
        int x = coordinate42.X;
        int y = coordinate42.Y;
        int l = coordinate42.MapLevel;
        if (Player != PlayerId.Independent && x != -1)
        {
            UpgradePending = false;
            int level = GetLevel();
            if (level < LevelMax)
            {
                if (PlayerIdExtensions.ToOriginal(Player) > 0 && GetEngine().StrategicMap.Players.GetPlayers(Player).PlayerType == PlayerType.Cpu2)
                {
                    SetExperience(GetExperience() + s_heroExperienceTable[level / 5].DailyExperience + 1);
                }
                else
                {
                    if (PlayerIdExtensions.ToOriginal(Player) > 0 && GetEngine().StrategicMap.Players.GetPlayers(Player).PlayerType == PlayerType.Cpu3)
                    {
                        SetExperience(GetExperience() + s_heroExperienceTable[level / 5].DailyExperience + 2);
                    }
                    else
                    {
                        if (PlayerIdExtensions.ToOriginal(Player) > 0 && GetEngine().StrategicMap.Players.GetPlayers(Player).PlayerType == PlayerType.Cpu4)
                        {
                            SetExperience(GetExperience() + s_heroExperienceTable[level / 5].DailyExperience + 3);
                        }
                        else
                        {
                            if (PlayerIdExtensions.ToOriginal(Player) > 0 && GetEngine().StrategicMap.Players.GetPlayers(Player).PlayerType == PlayerType.Cpu5)
                            {
                                SetExperience(GetExperience() + s_heroExperienceTable[level / 5].DailyExperience + 4);
                            }
                            else
                            {
                                SetExperience(GetExperience() + s_heroExperienceTable[level / 5].DailyExperience);
                            }
                        }
                    }
                }

                level = GetLevel();
            }

            if (Level < level)
            {
                UpgradePending = true;
                int oldLevel = Level;
                Level = level;
                HeroUpgradeEventLog log = RefCountedInitialization.Run(
                    () => new HeroUpgradeEventLog(null, holder: CreationHolder()),
                    initialize: built =>
                    {
                        built.OldLevel = oldLevel.TruncateToByte();
                        built.NewLevel = Level.TruncateToByte();
                        built.UpgradeDay = GetEngine().StrategicMap.Players.GetPlayers(Player).Day;
                        built.Player = Player;
                        built.UnitId = UnitId;
                    });
                RefCountedInitialization.HandOffAndRelease(log, handOff: () => EventLog.DistributeLocationEventLog(log, Player, x, y, (sbyte)l, execute: true));
                if (GetEngine().StrategicMap.Players.GetPlayers(Player).PlayerType != PlayerType.Human)
                {
                    ExecuteUpgradeHeroAI();
                }
            }
        }
    }

    // Hero.PAS:1350
    public bool GetUnitAbilityEnabled(AbilityId abilityId) => base.GetAbilityEnabled(abilityId);

    // Hero.PAS:1363
    public AbilityOwner? GetSuperlativeEnabledAbilityOwner(AbilityId abilityId)
    {
        AbilityOwner? best = GetOwnAbilityEnabled(abilityId) ? this : (AbilityOwner?)null;
        AbilityOwner? candidate = HeroItems.GetSuperlativeEnabledAbilityOwner(abilityId);
        if (candidate is not null)
        {
            if (best is null || candidate.GetOwnAbilityLevel(abilityId) > best.GetOwnAbilityLevel(abilityId))
            {
                best = candidate;
            }
        }

        candidate = Inventory.GetSuperlativeEnabledAbilityOwner(abilityId);
        if (candidate is not null)
        {
            if (best is null || candidate.GetOwnAbilityLevel(abilityId) > best.GetOwnAbilityLevel(abilityId))
            {
                best = candidate;
            }
        }

        return best;
    }

    // Hero.PAS:1378
    public AbilityOwner? GetSuperlativeAbilityOwner(AbilityId abilityId)
    {
        AbilityOwner? best = GetAbilitySetAt(abilityId) ? this : (AbilityOwner?)null;
        AbilityOwner? candidate = HeroItems.GetSuperlativeAbilityOwner(abilityId);
        if (candidate is not null)
        {
            if (best is null || candidate.GetOwnAbilityLevel(abilityId) > best.GetOwnAbilityLevel(abilityId))
            {
                best = candidate;
            }
        }

        candidate = Inventory.GetSuperlativeAbilityOwner(abilityId);
        if (candidate is not null)
        {
            if (best is null || candidate.GetOwnAbilityLevel(abilityId) > best.GetOwnAbilityLevel(abilityId))
            {
                best = candidate;
            }
        }

        return best;
    }

    // Hero.PAS:1544
    public void ResetSkillPoints()
    {
        AssignAbility(HeroResource.Abilities);
        UnitAttack = 0;
        UnitDefense = 0;
        UnitDamage = 0;
        UnitHits = 0;
        UnitMoves = 0;
        UnitResistance = 0;
    }

    // Hero.PAS:1555
    public void ResetResourceSettings()
    {
        AssignAbility(HeroResource.Abilities);
        UnitAttack = 0;
        UnitDefense = 0;
        UnitDamage = 0;
        UnitHits = 0;
        UnitMoves = 0;
        UnitResistance = 0;
        Experience = 0;
        Race = HeroResource.Race;
        StrategicMap? strategicMap = FindEngine()?.StrategicMapOrNull;
        if (strategicMap is not null && strategicMap.Status.Contains(HexSpriteMapStatuses.Editting))
        {
            FaceIndex = HeroResource.FaceIndex;
        }

        Changed();
    }

    // Hero.PAS:1570
    public void UpdateSettings()
    {
        _movePoints = Moves;
        HitPoints = GetHits();
        CastingPoints = GetCastingPointsMax();
        Level = ExperienceToLevel(Experience);
        Changed();
    }

    // Hero.PAS:1579
    public void SetRace(int value)
    {
        if (Race != value)
        {
            int index = GetEngine().GamePack.HeroResources.FindLastIndex<HeroResource>(resource => resource is not null && resource.Race == value && HeroType == resource.HeroType);
            if (index >= 0)
            {
                SetHeroResourceIndex(index);
            }
        }
    }

    // Hero.PAS:1612
    public void SetFaceIndex(int value) => FaceIndex = value;

    // Hero.PAS:1708
    public HeroUpdateTokenEvent CreateHeroUpdateTokenEvent()
    {
        return new(null)
        {
            Holder = CreationHolder(),
            UnitId = UnitId
        };
    }

    // Hero.PAS:1714
    public ItemList? GetItemsOnGround()
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        CombatMap? map = strategicMap.CombatMap;
        return map is not null ? map.GetHeroItemsOnGround(this) : strategicMap.GetHeroItemsOnGround(this);
    }

    // Hero.PAS:1722
    public bool CanUseItem(int itemId, ref string reason)
    {
        Item? item = GetEngine().StrategicMap.ItemControl.FindItem(itemId);
        if (item is not null)
        {
            return item.CanUse(this, ref reason);
        }
        else
        {
            reason = "";
        }

        return false;
    }

    // Hero.PAS:1734
    public bool UseItem(int itemId)
    {
        Item? item = GetEngine().StrategicMap.ItemControl.FindItem(itemId);
        return item is not null && item.Use(this);
    }

    // Hero.PAS:1742
    public bool CanPlaceItem(int itemId, HeroItemPosition position)
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        Item? item = strategicMap.ItemControl.FindItem(itemId);
        if (item is not null)
        {
            MapCoordinate coordinate43 = GetLocation();
            int x = coordinate43.X;
            int y = coordinate43.Y;
            int l = coordinate43.MapLevel;
            MapCoordinate coordinate44 = item.GetLocation();
            int ix = coordinate44.X;
            int iy = coordinate44.Y;
            int imageLibrary = coordinate44.MapLevel;
            if (strategicMap.CombatMap is not null || (x == ix && y == iy && l == imageLibrary))
            {
                return position is >= HeroItemPosition.AttackSlot and <= HeroItemPosition.RightRingSlot
                    ? HeroItems.CanPlaceItem(item, position)
                    : position is not (>= HeroItemPosition.InventorySlot1 and <= HeroItemPosition.InventorySlot8) || Inventory.GetSlot(position) is null;
            }
        }

        return false;
    }

    // Hero.PAS:1758
    public bool CanSwapItem(int itemId1, int itemId2)
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        Item? item1 = strategicMap.ItemControl.FindItem(itemId1);
        Item? item2 = strategicMap.ItemControl.FindItem(itemId2);
        if (item1 is not null && item2 is not null && item1 != item2)
        {
            if (HeroItems == item1.Owner || HeroItems == item2.Owner)
            {
                return item1.ItemType == item2.ItemType;
            }
        }
        else
        {
            return false;
        }

        return true;
    }

    // Hero.PAS:1772
    public bool SwapItem(int itemId1, int itemId2)
    {
        if (CanSwapItem(itemId1, itemId2) && !GetEngine().StrategicMap.Players.GetPlayers(Player).GetBusy())
        {
            HeroUpdateTokenEvent tokenEvent = CreateHeroUpdateTokenEvent();
            RefCountedInitialization.HandOffAndRelease(tokenEvent, handOff: () =>
            {
                tokenEvent.Mode = HeroUpdateTokenEventMode.SwapItem;
                tokenEvent.ItemId = itemId1;
                tokenEvent.Parameter = itemId2;
                GetEngine().StrategicMap.TokenManager.GetTokenControl(Player).AddEvent(tokenEvent);
            });
            return true;
        }
        else
        {
            return false;
        }
    }

    // Hero.PAS:1788
    public bool PlaceItem(int itemId, HeroItemPosition position)
    {
        if (CanPlaceItem(itemId, position) && !GetEngine().StrategicMap.Players.GetPlayers(Player).GetBusy())
        {
            HeroUpdateTokenEvent tokenEvent = CreateHeroUpdateTokenEvent();
            RefCountedInitialization.HandOffAndRelease(tokenEvent, handOff: () =>
            {
                tokenEvent.Mode = HeroUpdateTokenEventMode.PlaceItem;
                tokenEvent.ItemId = itemId;
                tokenEvent.Parameter = (int)position;
                GetEngine().StrategicMap.TokenManager.GetTokenControl(Player).AddEvent(tokenEvent);
            });
            return true;
        }
        else
        {
            return false;
        }
    }

    // Hero.PAS:1804
    public bool ExecuteSwapItem(int itemId1, int itemId2)
    {
        if (CanSwapItem(itemId1, itemId2))
        {
            StrategicMap strategicMap = GetEngine().StrategicMap;
            // CanSwapItem found both items and an owner of each.
            Item item1 = strategicMap.ItemControl.FindItem(itemId1)!;
            Item item2 = strategicMap.ItemControl.FindItem(itemId2)!;
            // An item admits only an item owner. Another owner fails in Of. Null stays null and
            // BeginUpdate fails on it.
            ItemOwner owner1 = ItemOwner.Of(item1.Owner);
            ItemOwner owner2 = ItemOwner.Of(item2.Owner);
            using (owner1.Observable.BeginUpdate())
            using (owner2.Observable.BeginUpdate())
            {
                int index1 = item1.Owner!.FindChildIndex(item1);
                int index2 = item2.Owner!.FindChildIndex(item2);
                item1.SetOwner(null);
                item2.SetOwner(null);
                if (owner1.Observable.GetControlStyle().Contains(ControlStyles.ArrayMode))
                {
                    item2.SetArrayOwner(owner1.Observable, index: index1);
                }
                else
                {
                    item2.SetOwner(owner1.Observable);
                }

                if (owner2.Observable.GetControlStyle().Contains(ControlStyles.ArrayMode))
                {
                    item1.SetArrayOwner(owner2.Observable, index: index2);
                }
                else
                {
                    item1.SetOwner(owner2.Observable);
                }
            }
            Changed();
            return true;
        }
        else
        {
            return false;
        }
    }

    // Hero.PAS:1831
    public bool AutoPlaceItem(Item item)
    {
        HeroItemPosition position = HeroItems.GetItemTypePosition(item.ItemType);
        if (HeroItems.CanPlaceItem(item, position))
        {
            _ = HeroItems.PlaceItem(item, position);
            return true;
        }
        else
        {
            int slot = Inventory.GetFreeSlot();
            if (slot != -1)
            {
                item.SetArrayOwner(Inventory, index: slot);
                return true;
            }
        }

        return false;
    }

    // Hero.PAS:1852
    public bool ExecutePlaceItem(int itemId, HeroItemPosition position)
    {
        if (CanPlaceItem(itemId, position))
        {
            StrategicMap strategicMap = GetEngine().StrategicMap;
            // CanPlaceItem found the item.
            Item item = strategicMap.ItemControl.FindItem(itemId)!;
            switch (position)
            {
                case HeroItemPosition.Ground:
                    CombatMap? map = strategicMap.CombatMap;
                    if (map is not null)
                    {
                        map.DropHeroItem(this, item);
                    }
                    else
                    {
                        GetEngine().StrategicMap.DropHeroItem(this, item);
                    }

                    Changed();
                    break;
                case HeroItemPosition.AttackSlot:
                case HeroItemPosition.HeadSlot:
                case HeroItemPosition.DefenseSlot:
                case HeroItemPosition.LeftRingSlot:
                case HeroItemPosition.TorsoSlot:
                case HeroItemPosition.RightRingSlot:
                    _ = HeroItems.PlaceItem(item, position);
                    Changed();
                    break;
                case HeroItemPosition.InventorySlot1:
                case HeroItemPosition.InventorySlot2:
                case HeroItemPosition.InventorySlot3:
                case HeroItemPosition.InventorySlot4:
                case HeroItemPosition.InventorySlot5:
                case HeroItemPosition.InventorySlot6:
                case HeroItemPosition.InventorySlot7:
                case HeroItemPosition.InventorySlot8:
                    item.SetArrayOwner(Inventory, index: (int)position - 6);
                    Changed();
                    break;
                case HeroItemPosition.None:
                default:
                    break;
            }

            return true;
        }
        else
        {
            return false;
        }
    }

    // Hero.PAS:1876
    public override bool ExecuteStartCasting(SpellId spellId)
    {
        if (CastingSpellId is not null)
        {
            _ = ExecuteCancelCasting();
        }

        Spell spell = GetEngine().GamePack.SpellControl[spellId];
        StrategicMap strategicMap = GetEngine().StrategicMap;
        Player players = strategicMap.Players.GetPlayers(Player);
        int castingMana = CastingMana(spell);
        if (players.MagicControl.Mana >= castingMana && CastingMana(spell) > CastingPoints)
        {
            CastingProgress = CastingMana(spell);
            Player fPlayersPlayers = strategicMap.Players.GetPlayers(Player);
            strategicMap.Players.GetPlayers(Player).MagicControl.SetMana(fPlayersPlayers.MagicControl.Mana - CastingProgress);
            CastingManaValue = CastingPoints;
            CastingPoints = 0;
            if (GetEngine().StrategicMap.SeatedPlayer == Player)
            {
                string format = AbilityRules.Format(AbilityRules.TranslateResourceString(GetEngine(), S: s_castingInProgressFormat), arguments: [spell.SpellName]);
                GetEngine().StrategicMap.ShowMessage(format);
            }

            CastingSpellId = spellId;
            Changed();
            return true;
        }
        else
        {
            return false;
        }
    }

    // Hero.PAS:1898
    public void RemoveCastingReadyEventLog()
    {
        EventLogbook logbook = GetEngine().StrategicMap.Players.GetPlayers(Player).EventLogbook;
        for (int i = logbook.GetCount() - 1; i >= 0; i--)
        {
            if (logbook[i] is SpellCastEventLog spellCast && spellCast.UnitId == UnitId)
            {
                spellCast.SetOwner(null);
            }
        }
    }

    // Hero.PAS:1907
    public bool ExecuteCancelCasting()
    {
        if (CastingSpellId is not null)
        {
            RemoveCastingReadyEventLog();
            CastingPoints = GetCastingPointsMax() < CastingPoints + CastingManaValue
                ? GetCastingPointsMax()
                : (CastingPoints + CastingManaValue).TruncateToSByte();

            StrategicMap strategicMap = GetEngine().StrategicMap;
            Player players = strategicMap.Players.GetPlayers(Player);
            strategicMap.Players.GetPlayers(Player).MagicControl.SetMana(players.MagicControl.Mana + CastingProgress);
            CastingSpellId = null;
            CastingManaValue = 0;
            CastingProgress = 0;
            Changed();
            return true;
        }
        else
        {
            return false;
        }
    }

    // Hero.PAS:1925
    public void CastingDone(SpellId spellId, int mana)
    {
        if (spellId == CastingSpellId)
        {
            Assert(CastingReady(), message: "", file: "Hero.PAS", line: 2080);
            CastingManaValue = 0;
            CastingProgress = 0;
            CastingSpellId = null;
            RemoveCastingReadyEventLog();
        }
        else
        {
            if (CastingSpellId is not null)
            {
                _ = ExecuteCancelCasting();
            }

            StrategicMap strategicMap = GetEngine().StrategicMap;
            if (!strategicMap.Players.GetPlayers(Player).MagicControl.GetCheatEnabled())
            {
                Player players = strategicMap.Players.GetPlayers(Player);
                strategicMap.Players.GetPlayers(Player).MagicControl.SetMana(players.MagicControl.Mana - mana);
                CastingPoints = (CastingPoints - mana).TruncateToSByte();
            }
        }
    }

    // Hero.PAS:2104
    public int CastingTurns(Spell spell)
    {
        // The spell book entry asks for this count. A ready prepared spell is cast
        // on this turn, so that entry reads instant.
        if (spell.SpellId == CastingSpellId && CastingReady())
        {
            return 0;
        }

        int mana = CastingMana(spell);
        int points = CastingPoints + CastingManaValue;
        if (GetCastingPointsMax() < points)
        {
            points = GetCastingPointsMax();
        }

        int result;
        if (points < mana)
        {
            result = (mana - points) / GetCastingPointsMax();
            if ((mana - points) % GetCastingPointsMax() != 0)
            {
                result += 1;
            }
        }
        else
        {
            return 0;
        }

        return result;
    }

    // Hero.PAS:2118
    public bool Casting() => CastingSpellId is not null;

    // Hero.PAS:2121
    public bool CastingReady() => CastingSpellId is not null && CastingManaValue == CastingProgress;

    // Hero.PAS:2124
    public int CastingTurnsLeft()
    {
        int result;
        if (CastingSpellId is not null && GetCastingPointsMax() != 0)
        {
            if (CastingManaValue < CastingProgress)
            {
                int castingPointsMax = GetCastingPointsMax();
                result = (CastingProgress - CastingManaValue) / castingPointsMax;
                int castingPointsMax2 = GetCastingPointsMax();
                if ((CastingProgress - CastingManaValue) % castingPointsMax2 != 0)
                {
                    result += 1;
                }
            }
            else
            {
                return 0;
            }
        }
        else
        {
            return -1;
        }

        return result;
    }

    // Hero.PAS:2136
    public override bool CanCastSpellInstantly(SpellId spellId, int mana, ref string reason)
    {
        if (!GetEngine().StrategicMap.Players.GetPlayers(Player).MagicControl.GetCheatEnabled())
        {
            if (mana <= CastingPoints || (spellId == CastingSpellId && Casting() && CastingReady()))
            {
                return CanCastSpell(spellId, ref reason);
            }
            else
            {
                reason = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.NotEnoughChannelingPointsText);
            }
        }
        else
        {
            return true;
        }

        return false;
    }

    // Hero.PAS:2149
    public override bool CanCastSpell(SpellId spellId, ref string reason)
    {
        bool result;
        if (CastingSpellId is null)
        {
            Spell spell = GetEngine().GamePack.SpellControl[spellId];
            StrategicMap strategicMap = GetEngine().StrategicMap;
            Player players = strategicMap.Players.GetPlayers(Player);
            int castingMana = CastingMana(spell);
            if (players.MagicControl.Mana >= castingMana || strategicMap.Players.GetPlayers(Player).MagicControl.GetCheatEnabled())
            {
                return spell.CanActivate(this, messageText: ref reason);
            }
            else
            {
                result = false;
                reason = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.NotEnoughManaText);
            }
        }
        else
        {
            result = spellId == CastingSpellId;
            if (result && GetEngine().GamePack.SpellControl[spellId].SpellType == SpellType.Global && GetEngine().StrategicMap.CombatMap is not null)
            {
                reason = AbilityRules.TranslateResourceString(GetEngine(), S: s_cannotCastSpellInCombatText);
                return false;
            }
        }

        return result;
    }

    // Hero.PAS:2176
    public bool CastSpell(SpellId spellId, ref string reason)
    {
        if (CanCastSpell(spellId, ref reason))
        {
            Spell spell;
            if (CastingSpellId is null)
            {
                spell = GetEngine().GamePack.SpellControl[spellId];
                if (CastingMana(spell) <= CastingPoints || GetEngine().StrategicMap.Players.GetPlayers(Player).MagicControl.GetCheatEnabled())
                {
                    return spell.CanActivate(this, messageText: ref reason) && spell.Activate(this);
                }
                else
                {
                    StrategicMap strategicMap = GetEngine().StrategicMap;
                    if (!strategicMap.Players.GetPlayers(Player).GetBusy())
                    {
                        Player players = strategicMap.Players.GetPlayers(Player);
                        int castingMana = CastingMana(spell);
                        if (players.MagicControl.Mana >= castingMana)
                        {
                            HeroUpdateTokenEvent tokenEvent = CreateHeroUpdateTokenEvent();
                            RefCountedInitialization.HandOffAndRelease(tokenEvent, handOff: () =>
                            {
                                tokenEvent.Mode = HeroUpdateTokenEventMode.StartCasting;
                                tokenEvent.ItemId = spellId.Value;
                                strategicMap.TokenManager.GetTokenControl(Player).AddEvent(tokenEvent);
                            });
                            return true;
                        }
                        else
                        {
                            reason = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.NotEnoughManaText);
                        }
                    }
                    else
                    {
                        return false;
                    }
                }
            }
            else
            {
                if (CastingReady())
                {
                    spell = GetEngine().GamePack.SpellControl[spellId];
                    return spell.CanActivate(this, messageText: ref reason) && spell.Activate(this);
                }
                else
                {
                    return true;
                }
            }
        }
        else
        {
            return false;
        }

        return false;
    }

    // Hero.PAS:2220
    public bool CanCastCombatSpell(SpellId spellId, ref string reason)
    {
        bool result;
        Spell spell;
        if (CastingSpellId is null)
        {
            spell = GetEngine().GamePack.SpellControl[spellId];
            if (CastingMana(spell) <= CastingPoints || GetEngine().StrategicMap.Players.GetPlayers(Player).MagicControl.GetCheatEnabled())
            {
                StrategicMap strategicMap = GetEngine().StrategicMap;
                Player players = strategicMap.Players.GetPlayers(Player);
                int castingMana = CastingMana(spell);
                if (players.MagicControl.Mana >= castingMana || strategicMap.Players.GetPlayers(Player).MagicControl.GetCheatEnabled())
                {
                    return spell.CanActivateCombat(this, ref reason);
                }
                else
                {
                    result = false;
                    reason = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.NotEnoughManaText);
                }
            }
            else
            {
                result = false;
                reason = AbilityRules.TranslateResourceString(GetEngine(), S: s_notEnoughChannelingPointsText);
            }
        }
        else
        {
            spell = GetEngine().GamePack.SpellControl[spellId];
            return spell.SpellType is SpellType.Combat or SpellType.Unit && CanCastSpellInstantly(spellId, mana: CastingMana(spell), ref reason);
        }

        return result;
    }

    // Hero.PAS:2252
    public bool CastCombatSpell(SpellId spellId, ref string reason)
    {
        Spell spell = GetEngine().GamePack.SpellControl[spellId];
        return CanCastCombatSpell(spellId, ref reason) && spell.CanActivateCombat(this, ref reason) && spell.ActivateCombat(this);
    }

    // Hero.PAS:2264
    public bool CancelCasting()
    {
        // The original compares with -1, but its idle spell id is 0, so an idle hero queues a cancel too
        // (deviations.md section 122).
        if ((CastingSpellId is not null || GateSwitches.EmulateOriginalBugs) && !GetEngine().StrategicMap.Players.GetPlayers(Player).GetBusy())
        {
            HeroUpdateTokenEvent tokenEvent = CreateHeroUpdateTokenEvent();
            RefCountedInitialization.HandOffAndRelease(tokenEvent, handOff: () =>
            {
                tokenEvent.Mode = HeroUpdateTokenEventMode.CancelCasting;
                GetEngine().StrategicMap.TokenManager.GetTokenControl(Player).AddEvent(tokenEvent);
            });
            return true;
        }
        else
        {
            return false;
        }
    }

    private static readonly string s_castingInProgressFormat = "Casting %s...";
    private static readonly string s_cannotCastSpellInCombatText = "Cannot cast spell in combat";
    private static readonly string s_notEnoughChannelingPointsText = "Not enough channeling points";
    private static readonly ImmutableArray<HeroLevel> s_heroExperienceTable = [new HeroLevel(DailyExperience: 1, Experience: 15), new HeroLevel(DailyExperience: 1, Experience: 15), new HeroLevel(DailyExperience: 1, Experience: 20), new HeroLevel(DailyExperience: 1, Experience: 20), new HeroLevel(DailyExperience: 1, Experience: 25), new HeroLevel(DailyExperience: 1, Experience: 25)];

    internal static ReadOnlySpan<sbyte> MoraleResistance => [-2, -1, 0, 0, 0];
    internal static ReadOnlySpan<sbyte> MoraleDefense => [-2, -1, 0, 0, 0];

}
