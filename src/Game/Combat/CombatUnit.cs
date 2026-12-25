// Translated from AoWE.pas.
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Terrain;
using Aow.Rtl;
using Aow.Rtl.Host;
namespace Aow.Game.Combat;

// Troop. Party. Disabled. WallCombatFeaturesValue. UnitGraphicsResourceIndex. Inherited: FID.
// FPosition. FStatus. FControlMode
public class CombatUnit : CombatObject
{
    // Combat.pas:1084
    public new const int ClassId = 131_745;

    // Combat.pas:1071
    public CombatUnit(CustomNode? owner) : base(owner)
    {
        ControlMode = CombatObjectControlModes.ConquerObject;
        _unitGraphicsResourceIndex = -1;
    }

    // The troop the unit fights for. Null before SetUnit and after Dispose, for which a reader asks
    // TroopOrNull.
    [AllowNull]
    public Troop Troop { get => field!; private set; }
    public Troop? TroopOrNull => Troop;

    private bool _holdsBattlePin;

    private CombatParty? _party;

    public bool Disabled { get; set; }

    public WallCombatFeatures WallCombatFeaturesValue { get; private set; }

    private int _unitGraphicsResourceIndex;

    // Combat.pas:1078
    public override void Dispose()
    {
        SetUnit(null);
        base.Dispose();
    }

    // Combat.pas:1382
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        // Deliberate deviation (docs/specs/deviations.md, issue 439): under the binary mask 0x41 at
        // AoWEPACK.dpl 0x5572527C (Combat.pas:1386), TTranslateStorageStream enters the load
        // branch with the uninitialized local U declared at Combat.pas:1383 and replaces FUnit
        // with whatever it visited. The port keeps the in-place visit on TranslatePersister as a
        // fix of that original bug.
        if (persister.Loading)
        {
            Troop? troop = default;
            troop = persister.Created("Troop", objectValue: troop);
            SetUnit(troop);
            _ = (troop?.Release());
        }
        else
        {
            Troop? persisted = persister.Created("Troop", objectValue: Troop);
            if (!ReferenceEquals(persisted, Troop))
            {
                SetUnit(persisted);
            }
        }

        Disabled = persister.Boolean("Disabled", value: Disabled);
    }

    // Combat.pas:1408
    public override void GetTargetCombatValueDamageValue(CombatObject target, out int combatValue, out int damageValue)
    {
        if (!Status.Contains(CombatObjectStatuses.Destroyed))
        {
            Troop troop = Troop;
            combatValue = 0;
            damageValue = 0;
            AbilityTypeList abilities = GetEngine().GamePack.AbilityControl.AbilitiesByType[(int)AbilityType.Combat];
            AbilityDamageValues values = default;
            int abilityValue;
            Ability? ability;
            for (int i = abilities.Count - 1; i >= 0; i--)
            {
                ability = abilities.GetAbility(i);
                if (troop.GetAbilityEnabled(ability.AbilityId))
                {
                    ability.TacticalBattleGetDamageValues(this, defender: target, damageValues: ref values);
                    if (values.SourceDamage > 0)
                    {
                        abilityValue = values.SourceDamage * values.SourceDamage / (values.TargetDamage + values.SourceDamage);
                        if (abilityValue <= 0)
                        {
                            abilityValue = 1;
                        }

                        if (abilityValue > combatValue)
                        {
                            combatValue = abilityValue;
                        }

                        if (values.SourceDamage > damageValue)
                        {
                            damageValue = values.SourceDamage;
                        }
                    }
                }
            }

            if (troop.GetAbilityEnabled(AbilityId.SpellCasting))
            {
                ability = GetEngine().GamePack.AbilityControl[AbilityId.SpellCasting];
                ability.TacticalBattleGetDamageValues(this, defender: target, damageValues: ref values);
                if (values.SourceDamage > 0)
                {
                    abilityValue = values.SourceDamage * values.SourceDamage / (values.TargetDamage + values.SourceDamage);
                    if (abilityValue <= 0)
                    {
                        abilityValue = 1;
                    }

                    if (abilityValue > combatValue)
                    {
                        combatValue = abilityValue;
                    }

                    if (values.SourceDamage > damageValue)
                    {
                        damageValue = values.SourceDamage;
                    }
                }
            }
        }
        else
        {
            combatValue = 0;
            damageValue = 0;
        }
    }

    // Combat.pas:1450
    public override int GetTargetWallCombatValue(CombatObject target)
    {
        // A possessed unit leaves an entry without a unit. The original fails on it (deviations.md section 234).
        bool hasNoUnit = TroopOrNull is null && !GateSwitches.EmulateOriginalBugs;
        return !hasNoUnit && target is CombatUnit targetUnit && !target.Status.Contains(CombatObjectStatuses.Destroyed)
            ? Combat.CombatData.Players.GetPlayers(CombatPlayer).SideIndex == 1
                ? Troop.GetCombatValue(targetUnit.Troop, mode: 1)
                : Troop.GetCombatValue(targetUnit.Troop, mode: 2)
            : 0;
    }

    // Combat.pas:1554
    public override int GetTargetPriority()
    {
        if (TargetPriorityInvalid)
        {
            _ = base.GetTargetPriority();
            int commandingTargetPriority = CommandingTargetPriority();
            TargetPriority += commandingTargetPriority;
            return TargetPriority;
        }

        return TargetPriority;
    }

    // Combat.pas:1566
    public override int GetTargetStrength()
    {
        if (TargetStrengthInvalid)
        {
            _ = base.GetTargetStrength();
            int commandingTargetStrength = CommandingTargetStrength();
            TargetStrength += commandingTargetStrength;
            return TargetStrength;
        }

        return TargetStrength;
    }

    // Combat.pas:1136
    public override bool GetEnabled() => TroopOrNull is { IsRetired: false } && ((CombatObjectStatuses.Destroyed | CombatObjectStatuses.Fled) & Status) == CombatObjectStatuses.None && !Disabled;

    // Narrow gate for a summon retired by DispelMagicCombatAction before its lethal damage runs:
    // checks Troop is non-null and retired while not Destroyed, Fled, or Disabled, leaving GetEnabled false.
    internal bool IsDamageableDispelledSummon()
        => TroopOrNull is { IsRetired: true } && ((CombatObjectStatuses.Destroyed | CombatObjectStatuses.Fled) & Status) == CombatObjectStatuses.None && !Disabled;

    internal virtual int ExecuteDispelledSummonDamageCore(int damage) => ExecuteDamage(damage);

    // Combat.pas:1142
    public override bool GetLocked() => Troop.GetAbilityEnabled(AbilityId.Frozen) || Troop.GetAbilityEnabled(AbilityId.Webbed) || Troop.GetAbilityEnabled(AbilityId.Stunned) || Troop.GetAbilityEnabled(AbilityId.Entangled) || Troop.GetAbilityEnabled(AbilityId.TurnedUndead);

    // Combat.pas:1459
    public override int GetAttack() => Troop.GetAttack();

    // Combat.pas:1462
    public override int GetDefense() => Troop.GetDefense();

    // Combat.pas:1465
    public override int GetResistance() => Troop.GetResistance();

    // Combat.pas:1468
    public override int GetDamage() => Troop.GetDamage();

    // Combat.pas:1471
    public override DamageTypes GetImmunityTypes() => Troop.GetImmunityTypes() | Combat.CombatData.ImmunityTypes;

    // Combat.pas:1474
    public override DamageTypes GetProtectionTypes() => Troop.GetProtectionTypes();

    // Combat.pas:1282
    public override int GetHits() => TroopOrNull is not null ? Troop.GetHits() : 0;// { Direct field test retains the receiver. }// { No cast temporary. }

    // Combat.pas:1289
    public override int HitPoints => TroopOrNull is not null ? Troop.GetHitPoints() : 0;// { Direct field test retains the receiver. }// { No cast temporary. }

    // Combat.pas:1296
    public override void SetHitPoints(int hitPoints)
        // { Direct nil guard. }
        // { No cast temporary. }
        => TroopOrNull?.SetHitPoints((sbyte)hitPoints);

    // Combat.pas:1260
    public override Alignment GetAlignment() => Troop.GetAlignment();

    // Combat.pas:1257
    public override int Moves => Troop.Moves;

    // Combat.pas:1477
    public override int Experience => Troop.GetExperience();

    // Combat.pas:1480
    public override void SetExperience(int experience)
    {
        if (TroopOrNull is { IsRetired: false })
        {
            Troop.SetExperience(experience);
        }
    }

    // Combat.pas:1483
    public override int Level => CountDomain.WholeOrByte(Troop.UnitLevel);

    // Combat.pas:1095
    public override int GetVisibilityRange()
    {
        Troop? troop = TroopOrNull;
        int result;
        if (troop is not null)
        {
            int level = troop.GetAbilityLevel(AbilityId.Vision);
            result = level != 0 ? (level * 2) + 4 : 4;

            if (Combat.ExplorationSite == 1 && !Troop.GetAbilityEnabled(AbilityId.NightVision))
            {
                return (result + 1) / 2;
            }
        }
        else
        {
            return 0;
        }

        return result;
    }

    // Combat.pas:1266
    public override bool GetAbilityEnabled(AbilityId abilityId) => TroopOrNull is not null && Troop.GetAbilityEnabled(abilityId);

    // Combat.pas:1271
    public override void SetAbilityEnabled(AbilityId abilityId, bool enabled) => Troop.SetAbilitySet(abilityId, value: enabled ? 1 : 0);

    // Combat.pas:1274
    public override int GetAbilityLevel(AbilityId abilityId) => Troop.GetAbilityLevel(abilityId);

    // Combat.pas:1277
    public override int GetAbilityCount() => TroopOrNull is not null ? Troop.GetAbilityCount() : 0;

    // Combat.pas:1263
    public override AbilityOwner? AbilityOwner => Troop;

    // Combat.pas:1178
    public override void Activate(Battle combat)
    {
        base.Activate(combat);
        UpdateParty();
        UpdateWallCombatFeatures();
        UpdateUnitGraphicsResource();
    }

    // Combat.pas:1186
    public override void Deactivate()
    {
        base.Deactivate();
        try
        {
            UpdateParty();
        }
        finally
        {
            ReleaseUnitGraphicsResource();
        }
    }

    // Combat.pas:1396
    public override void ObjectDestroyed(CombatObject combatObject)
    {
        base.ObjectDestroyed(combatObject);
        if (Disabled && combatObject is CombatUnit combatUnit)
        {
            Troop? troop = combatUnit.TroopOrNull;
            if (troop is not null && troop.GetTransporter() && combatUnit.Position >>> 4 == Position >>> 4)
            {
                DestroyObject();
            }
        }
    }

    // Combat.pas:1193
    public override void Initialize(Battle combat)
    {
        base.Initialize(combat);
        if (Troop is Leader)
        {
            combat.CombatData.InvolvedLeaders.Add(CombatPlayer.TruncateToByte());
        }
    }

    // Combat.pas:1200
    public override void Finalize(FinalizeMode mode)
    {
        if (!Status.Contains(CombatObjectStatuses.Destroyed) && TroopOrNull is { IsRetired: false } && !Troop.GetAbilityEnabled(AbilityId.CombatResurrected) && !Troop.GetAbilityEnabled(AbilityId.Decay))
        {
            CombatParty? party;
            if (mode != FinalizeMode.All)
            {
                if ((Position & 0xF) <= 7)
                {
                    party = Combat.CombatData.Parties.GetParty((byte)(Position >>> 4));
                    if (party is not null && (sbyte)party.PlayerIndex == CombatPlayer)
                    {
                        sbyte playerNumber = (sbyte)PlayerIdExtensions.ToOriginal(GetPlayer());
                        ArmyHexSprite? placed;
                        if (GetEngine().StrategicMap.Players.GetPlayers(playerNumber).GameOverStatus == GameOverStatus.Lost)
                        {
                            placed = Troop.Place(party.Location.X, party.Location.Y, L: party.Location.MapLevel, player: PlayerId.Independent, mode: UnitPlaceModes.NeglectEmptyPlayerLocation);
                        }
                        else
                        {
                            sbyte placedPlayerNumber = (sbyte)PlayerIdExtensions.ToOriginal(GetPlayer());
                            placed = Troop.Place(party.Location.X, party.Location.Y, L: party.Location.MapLevel, player: PlayerId.FromOriginal(placedPlayerNumber), mode: UnitPlaceModes.NeglectEmptyPlayerLocation);
                        }

                        if (placed is not null)
                        {
                            Dispose();
                        }
                    }
                }
            }
            else
            {
                party = (Position & 0xF) <= 7 ? Combat.CombatData.Parties.GetParty((byte)(Position >>> 4)) : null;

                if (party is null || party.Location.X != -1)
                {
                    sbyte playerNumber = (sbyte)PlayerIdExtensions.ToOriginal(GetPlayer());
                    ArmyHexSprite? placed;
                    if (GetEngine().StrategicMap.Players.GetPlayers(playerNumber).GameOverStatus == GameOverStatus.Lost)
                    {
                        placed = Troop.Place(Combat.CombatData.Location.X, Combat.CombatData.Location.Y, L: Combat.CombatData.Location.MapLevel, player: PlayerId.Independent, mode: UnitPlaceModes.ScanArea);
                    }
                    else
                    {
                        sbyte placedPlayerNumber = (sbyte)PlayerIdExtensions.ToOriginal(GetPlayer());
                        placed = Troop.Place(Combat.CombatData.Location.X, Combat.CombatData.Location.Y, L: Combat.CombatData.Location.MapLevel, player: PlayerId.FromOriginal(placedPlayerNumber), mode: UnitPlaceModes.ScanArea);
                    }

                    // The original ends a unit that finds no place. The battle returns it then (deviations.md section 260).
                    if (placed is not null || GateSwitches.EmulateOriginalBugs)
                    {
                        Dispose();
                    }
                }
                else
                {
                    if (party is not null && (sbyte)party.PlayerIndex != CombatPlayer)
                    {
                        sbyte playerNumber = (sbyte)PlayerIdExtensions.ToOriginal(GetPlayer());
                        _ = Troop.Place(Combat.CombatData.Location.X, Combat.CombatData.Location.Y, L: Combat.CombatData.Location.MapLevel, player: PlayerId.FromOriginal(playerNumber), mode: UnitPlaceModes.ScanArea);
                    }
                }
            }
        }
        else
        {
            Dispose();
        }
    }

    // Combat.pas:1494
    public override bool SupportCombatMode(CombatModes modes)
    {
        Troop? troop = TroopOrNull;
        bool result;
        if (troop is not null && troop.GetHitPoints() > 0)
        {
            result = false;
            int abilityIndex = Troop.GetAbilityCount();
            while (abilityIndex != 0 && !result)
            {
                abilityIndex -= 1;
                result = Troop.GetAbilityEnabled(AbilityId.FromInt32(abilityIndex)) && modes.Contains(GetEngine().GamePack.AbilityControl[AbilityId.FromInt32(abilityIndex)].GetCombatMode(Troop).ToFlag());
            }
        }
        else
        {
            return false;
        }

        return result;
    }

    // Combat.pas:1151
    public override WallCombatFeatures WallCombatFeatures() => WallCombatFeaturesValue;

    // Combat.pas:1247
    public override void PlaySfx(int sound)
    {
        switch (sound)
        {
            case 0:
                int unitGraphicsResourceIndex = Troop.UnitGraphicsResourceIndex;
                UnitGraphicsResource? unitGraphicsResource = GetEngine().GamePack.UnitGraphicsResources.GetUnitGraphicsResource(unitGraphicsResourceIndex);
                _ = unitGraphicsResource.SfxLibraries[2].Play(0);
                break;
            case 1:
                int resourceIndex = Troop.UnitGraphicsResourceIndex;
                UnitGraphicsResource? fUnitGraphicsResourcesUnitGraphicsResource = GetEngine().GamePack.UnitGraphicsResources.GetUnitGraphicsResource(resourceIndex);
                _ = fUnitGraphicsResourcesUnitGraphicsResource.SfxLibraries[2].Play(1);
                break;
            case 2:
                int unitGraphicsResourceIndex2 = Troop.UnitGraphicsResourceIndex;
                UnitGraphicsResource? unitGraphicsResource2 = GetEngine().GamePack.UnitGraphicsResources.GetUnitGraphicsResource(unitGraphicsResourceIndex2);
                _ = unitGraphicsResource2.SfxLibraries[3].Play(0);
                break;
            case 3:
                int unitGraphicsResourceIndex3 = Troop.UnitGraphicsResourceIndex;
                UnitGraphicsResource? unitGraphicsResource3 = GetEngine().GamePack.UnitGraphicsResources.GetUnitGraphicsResource(unitGraphicsResourceIndex3);
                _ = unitGraphicsResource3.SfxLibraries[4].Play(0);
                break;
            default:
                break;
        }
    }

    // Combat.pas:1115
    public override void NewTurn(byte combatPlayerIndex)
    {
        base.NewTurn(combatPlayerIndex);
        Troop? troop = TroopOrNull;
        if (troop is { IsRetired: false })
        {
            troop.TriggerNewCombatTurn(this, player: PlayerId.FromInt32((sbyte)combatPlayerIndex));
        }
    }

    // Combat.pas:1124
    public override void NewRound() => base.NewRound();

    // Combat.pas:1127
    public override void CombatDone()
    {
        base.CombatDone();
        Troop? troop = TroopOrNull;
        if (troop is { IsRetired: false })
        {
            troop.TriggerCombatDone(this);
        }
    }

    // Combat.pas:1604
    public override void Show(int frame, int direction, int x, int y, in LockedSurface surface)
    {
        UnitShowInfo info = default;
        Troop? troop = TroopOrNull;
        if (troop is not null)
        {
            info.Direction = (byte)direction;
            info.Overlays = UnitOverlayModes.HitPoints | UnitOverlayModes.Rank | UnitOverlayModes.Combat;
            info.Animation = UnitAnimation.StandStill;
            if (((CombatObjectStatuses.Destroyed | CombatObjectStatuses.Fled) & Status) != CombatObjectStatuses.None)
            {
                info.Frame = 0;
                info.Looped = false;
            }
            else
            {
                info.Frame = frame;
                info.Looped = true;
            }

            _ = troop.Show(x, y, lockedSurface: surface, info);
            if (Status.Contains(CombatObjectStatuses.Fled))
            {
                ImageDraw.Required(GetEngine().GamePack.CombatImages, index: 7).Show(x + 18, y + 10, lockedSurface: surface);
            }
        }
    }

    // Combat.pas:1628
    public override int ShowAttackAnimation(int frame, int direction, int x, int y, in LockedSurface surface)
    {
        UnitShowInfo info = default;
        // { Direct field receiver. }
        if (TroopOrNull is not null)
        {
            info.Direction = (byte)direction;
            info.Overlays = UnitOverlayModes.HitPoints | UnitOverlayModes.Rank | UnitOverlayModes.Combat;
            info.Animation = UnitAnimation.Attack;
            info.Frame = frame;
            info.Looped = false;
            return Troop.Show(x, y, lockedSurface: surface, info);
        }
        else
        {
            return -1;
        }
    }

    // Combat.pas:1644
    public override int ShowHitAnimation(int frame, int direction, int x, int y, in LockedSurface surface)
    {
        UnitShowInfo info = default;
        // { Direct field receiver. }
        if (TroopOrNull is not null)
        {
            info.Direction = (byte)direction;
            info.Overlays = UnitOverlayModes.HitPoints | UnitOverlayModes.Rank | UnitOverlayModes.Combat;
            info.Animation = UnitAnimation.Hit;
            info.Frame = frame;
            info.Looped = false;
            return Troop.Show(x, y, lockedSurface: surface, info);
        }
        else
        {
            return -1;
        }
    }

    // Combat.pas:1159
    public override DamageTypes ExecuteDamageEffectsRole(DamageTypes damageTypes) => Troop.ExecuteDamageEffectsRole(damageTypes);

    // Combat.pas:1544
    public override void Surrender()
    {
        if (HitPoints != 0)
        {
            SetHitPoints(0);
        }

        Status |= CombatObjectStatuses.Destroyed;
        ResetTargets();
        if (Troop is Leader)
        {
            Combat.CombatData.DefeatedLeaders.Add(CombatPlayer.TruncateToByte());
        }

        Combat.ObjectDestroyed(this);
        if (TroopOrNull is not null)
        {
            KillUnit();
        }
    }

    // Combat.pas:1525
    public override void DestroyObject()
    {
        if (HitPoints != 0)
        {
            SetHitPoints(0);
        }

        Status |= CombatObjectStatuses.Destroyed;
        Troop? troop = TroopOrNull;
        if (troop is not null && !GateSwitches.EmulateOriginalBugs && troop.GetAbilityEnabled(AbilityId.Possessed))
        {
            // Only the body dies. The original asks the abilities from the last to the first, and which of them it
            // still asks after the spirit is back depends on their numbers (deviations.md section 233).
            GetEngine().GamePack.AbilityControl[AbilityId.Possessed].CombatObjectDestroyed(this);
        }
        else if (troop is not null)
        {
            for (int abilityIndex = troop.GetAbilityCount() - 1; abilityIndex >= 0; abilityIndex--)
            {
                if (Troop.GetAbilityEnabled(AbilityId.FromInt32(abilityIndex)))
                {
                    GetEngine().GamePack.AbilityControl[AbilityId.FromInt32(abilityIndex)].CombatObjectDestroyed(this);
                }
            }
        }

        if (Status.Contains(CombatObjectStatuses.Destroyed))
        {
            ResetTargets();
            if (Troop is Leader)
            {
                Combat.CombatData.DefeatedLeaders.Add(CombatPlayer.TruncateToByte());
            }

            Combat.ObjectDestroyed(this);
            if (TroopOrNull is not null)
            {
                KillUnit();
            }
        }
    }

    // Combat.pas:1154
    public override DamageTypes ExecuteDamageEffects(DamageTypes damageTypes)
        => TroopOrNull is { IsRetired: false } ? Troop.ExecuteCombatDamageEffects(Combat, damageTypes) : DamageTypes.None;

    // Combat.pas:1486
    public override string IdString()
    {
        string result = Combat.CombatData.Players.GetPlayers(CombatPlayer).SideIndex == 0 ? "A" : "D";
        if (TroopOrNull is not null)
        {
            string name = Troop.GetName();
            return $"{result}({((int)Position).ToString(CultureInfo.InvariantCulture)})={name}";
        }
        else
        {
            return $"{result}({((int)Position).ToString(CultureInfo.InvariantCulture)})";
        }
    }

    // Combat.pas:1358
    // A departing troop leaves play here when it can retire and has no owner once the party lets
    // go: a troop killed in the battle, one the battle created or decayed, or a logbook or viewer
    // copy. RetireForLeavePlay retires it while this unit still holds its battle pin, so the pin
    // release disposes it once, or a later operation pin does. A second battle unit still naming
    // the troop keeps it. A predictor that still names the troop does not keep it. A transfer holds
    // SuspendLeavePlay so the troop stays in play. A survivor back on a map army has an owner and
    // stays.
    public virtual void SetUnit(Troop? troop)
    {
        Troop? previousTroop = TroopOrNull;
        if (previousTroop != troop)
        {
            if (previousTroop is not null)
            {
                CombatParty? party = _party;
                if (party is not null && !previousTroop.IsDisposed && previousTroop.Owner == party.Army)
                {
                    previousTroop.SetOwner(null);
                }

                if (previousTroop is { IsDisposed: false, Owner: null })
                {
                    previousTroop.RetireForLeavePlay(heldBattlePin: true);
                }

                bool holdsPin = _holdsBattlePin;
                _holdsBattlePin = false;
                Troop = null;
                bool isDisposed;
                try
                {
                    isDisposed = previousTroop.ReleaseBattlePin(holdsPin);
                }
                catch
                {
                    // A battle count underflow throws after the holder pin is back. The count
                    // goes back too, so this unit keeps nothing of a troop it let go.
                    if (!previousTroop.IsDisposed)
                    {
                        _ = previousTroop.Release();
                    }

                    throw;
                }

                if (!isDisposed)
                {
                    _ = previousTroop.Release();
                }
            }

            if (troop is not null)
            {
                InstallTroop(troop);
            }
        }

        if (Status.Contains(CombatObjectStatuses.Activated))
        {
            UpdateUnitGraphicsResource();
        }
    }

    // The install half of SetUnit. The battle pin comes right after the count and before the party
    // army add, so a retirement while the troop joins the party army waits for this unit. A throw
    // gives the battle pin back before the count.
    private void InstallTroop(Troop troop)
    {
        _ = troop.AddRef();
        Troop = troop;
        bool isPinned = false;
        try
        {
            _holdsBattlePin = troop.AddBattlePin();
            isPinned = true;
            CombatParty? party = _party;
            if (party is not null && !Status.Contains(CombatObjectStatuses.Destroyed) && !troop.IsRetired)
            {
                _ = party.Army.AddUnit(troop);
            }
        }
        catch
        {
            bool holdsPin = _holdsBattlePin;
            _holdsBattlePin = false;
            Troop = null;
            bool isDisposed = isPinned ? troop.ReleaseBattlePin(holdsPin) : troop.IsDisposed;
            if (!isDisposed)
            {
                _ = troop.Release();
            }

            throw;
        }
    }

    // Combat.pas:1522
    public virtual void KillUnit() => Troop.Killed();

    // Combat.pas:1087
    public void Setup(byte id, int side, Troop? troop, byte position, byte combatPlayerIndex)
    {
        Id = id;
        Position = position;
        SetCombatPlayer(combatPlayerIndex);
        SetUnit(troop);
    }

    // Combat.pas:1164
    public void UpdateWallCombatFeatures()
    {
        Troop? troop = TroopOrNull;
        if (troop is not null && !Status.Contains(CombatObjectStatuses.Destroyed))
        {
            WallCombatFeaturesValue = troop.GetWallCombatFeatures();
            // Issue 409 (docs/specs/deviations.md section 8): wall passing in a battle is the wall's own rule
            // on the battle location's terrain, which the fast battle's siege registration and wall checks
            // read here. The original takes abilities 1, 165, 36 and 66 on any terrain (Unit.PAS:181-184),
            // and the gate's emulation keeps that.
            if (!GateSwitches.EmulateOriginalBugs && CombatOrNull is not null)
            {
                WallCombatFeaturesValue &= ~Game.Combat.WallCombatFeatures.WallPassing;
                if (CityWall.CanCross(troop, terrainNumber: Combat.CombatData.TerrainAndOverlayTypes[0]))
                {
                    WallCombatFeaturesValue |= Game.Combat.WallCombatFeatures.WallPassing | Game.Combat.WallCombatFeatures.Participate;
                }
            }

            if (Troop.GetAbilityEnabled(AbilityId.SpellCasting) && GetEngine().GamePack.AbilityControl.GetAbility<SpellCastingAbility>(AbilityId.SpellCasting).CanCastBreachWallSpell(Troop))
            {
                WallCombatFeaturesValue |= Game.Combat.WallCombatFeatures.WallBreaching;
            }
        }
        else
        {
            WallCombatFeaturesValue = Game.Combat.WallCombatFeatures.None;
        }
    }

    // Combat.pas:1303
    public void SetParty(CombatParty? party)
    {
        if (party != _party)
        {
            if (_party is not null && TroopOrNull is { IsDisposed: false })
            {
                Troop.SetOwner(null);
            }

            _party = party;
            CombatParty? currentParty = _party;
            if (currentParty is not null && TroopOrNull is { IsDisposed: false, IsRetired: false })
            {
                Troop.SetOwner(currentParty.Army);
                // The owner change above keeps the party.
                _party!.Army.UpdateFormation();
            }
        }
    }

    // Combat.pas:1319
    public void UpdateParty()
    {
        CombatParty? party;
        if (Status.Contains(CombatObjectStatuses.Activated))
        {
            // As in the original the party of an active unit is read without a test.
            party = Combat.CombatData.Parties.GetParty((byte)(Position >>> 4));
            if ((byte)CombatPlayer != party!.PlayerIndex || Status.Contains(CombatObjectStatuses.Destroyed) || TroopOrNull is { IsRetired: true })
            {
                party = null;
            }
        }
        else
        {
            party = null;
        }

        SetParty(party);
    }

    // Combat.pas:1331
    public void UpdateUnitGraphicsResource()
    {
        Troop? troop = TroopOrNull;
        int index = troop is not null ? troop.UnitGraphicsResourceIndex : -1;

        if (index != _unitGraphicsResourceIndex)
        {
            ReleaseUnitGraphicsResource();
            if (index != -1)
            {
                _ = GetEngine().GamePack.UnitGraphicsResources.GetUnitGraphicsResource(index).AddRef();
                _unitGraphicsResourceIndex = index;
            }
        }
    }

    // Combat.pas:1347
    public void ReleaseUnitGraphicsResource()
    {
        int index = _unitGraphicsResourceIndex;
        if (index != -1)
        {
            _ = GetEngine().GamePack.UnitGraphicsResources.GetUnitGraphicsResource(index).Release();
            _unitGraphicsResourceIndex = -1;
        }
    }

    // Combat.pas:1512
    public void SetStatus(CombatObjectStatuses status)
    {
        if (status.Contains(CombatObjectStatuses.Fled) && !Status.Contains(CombatObjectStatuses.Fled))
        {
            Status = status;
            Combat.CheckTerminate();
        }
        else
        {
            Status = status;
        }
    }

    // Combat.pas:1578
    public int CommandingTargetPriority()
    {
        int result = 0;
        for (int i = 0; i <= 2; i++)
        {
            if (GetAbilityEnabled(CombatAbilityTables.CommandingPriorityAbilityIds[i]))
            {
                CommandAbilityData? data = GetEngine().GamePack.AbilityControl.GetAbility<CommandAbility>(CombatAbilityTables.CommandingPriorityAbilityIds[i]).GetData(Troop);
                if (data is not null)
                {
                    result += data.CommandingTargetPriority(Combat);
                }
            }
        }

        return result;
    }

    // Combat.pas:1591
    public int CommandingTargetStrength()
    {
        int result = 0;
        for (int i = 0; i <= 2; i++)
        {
            if (GetAbilityEnabled(CombatAbilityTables.CommandingStrengthAbilityIds[i]))
            {
                CommandAbilityData? data = GetEngine().GamePack.AbilityControl.GetAbility<CommandAbility>(CombatAbilityTables.CommandingStrengthAbilityIds[i]).GetData(Troop);
                if (data is not null)
                {
                    result += data.CommandingTargetStrength(Combat);
                }
            }
        }

        return result;
    }
}
