// Translated from AoWE.pas.
using System.Collections.Immutable;
using System.Globalization;
using Aow.Engine;
using Aow.Engine.Collections;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Audio;
using Aow.Game.Combat;
using Aow.Game.Combat.Actions;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.Magic;
using Aow.Game.Session;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Rtl;
using static Aow.Rtl.DelphiStrings;

namespace Aow.Game.Magic.Abilities;

// name, ID, description, cost, Sfx library, image sequences, selection types. Procedure
// return-ABI adapters preserve unmarked overrides in other packages
public class Ability(AbilityId abilityId, CustomNode? owner) : EngineObject(owner), IStableOrdered<CatalogKey>
{
    // Ability.PAS:1238
    public Ability(CustomNode? owner, EngineObject holder, AbilityId abilityId) : this(abilityId, owner)
    {
        Holder = holder;
        Description = [];
        SfxLibrary = new SfxLibrary(null) { Holder = CreationHolder(), ListName = AbilityId.ToName(AbilityId.Value) ?? AbilityId.Value.ToString(CultureInfo.InvariantCulture) };
        // An ability is built for one engine and takes the image library manager of that engine's pack.
        // Construction needs a holder or an owner that reaches an engine, and no global pack stands in.
        GameEngine engine = FindEngine() ?? throw new InvalidOperationException($"{GetType().Name} is built with no holder or owner that reaches an engine.");
        ImageSequences = new ImageSequenceList(engine.GamePack.ImageLibraryManager, imageLibrary: null);
    }

    public string AbilityName { get; init; } = "";
    public AbilityId AbilityId { get; } = abilityId;

    /// <summary>The catalog key. The mod half is <see cref="CatalogKey.BaseModId"/> until milestone 10.5. The name half is the member name.</summary>
    public CatalogKey StableKey
    {
        get
        {
            string name = AbilityId.ToName(AbilityId.Value)
                ?? throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, handler: $"Ability {AbilityId.Value} has no catalog name."));

            return new(CatalogKey.BaseModId, Name: name);
        }
    }

    /// <summary>Equal when the catalog names match.</summary>
    public override bool Equals(object? obj) => obj is Ability other && StableKey.Equals(other.StableKey);

    /// <summary>The catalog name key.</summary>
    public override int GetHashCode() => StableKey.GetHashCode();

    // The holder constructor sets the three objects, and every ability class goes through it.
    public DelphiStringList Description { get; } = null!;

    public int SkillPointCost { get; protected set; }

    public SfxLibrary SfxLibrary { get; } = null!;
    public ImageSequenceList ImageSequences { get; init; } = null!;

    public AbilitySelectionTypes SelectionTypes { get; set; }

    /// <summary>Tactical battle target classes reached when this ability triggers an area strike.</summary>
    public virtual StrikeTargets StrikeReach => StrikeTargets.None;

    /// <summary>Creates the damage combat action applied to a tactical battle unit hit by this ability strike.</summary>
    public virtual DamageCombatAction? CreateStrikeCombatAction(CombatObject attacker, CombatUnit target) => null;

    // Ability.PAS:1245
    public override void Dispose()
    {
        SfxLibrary.Dispose();
        ImageSequences.Dispose();
        base.Dispose();
    }

    // Ability.PAS:1654
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        persister.Lines(name: "Description", lines: Description);
        SkillPointCost = persister.Int32("SkillPointCost", value: SkillPointCost);
        persister.Object("SfxLibrary", objectValue: SfxLibrary);
        persister.ImageSequences(name: "ImageSequences", list: ImageSequences);
        SelectionTypes = persister.Set("SelectionTypes", value: SelectionTypes);
    }

    // Ability.PAS:1579
    public virtual void Execute()
    {
    }

    // Ability.PAS:1477
    public virtual bool Hidden => false;

    // Ability.PAS:1563
    public virtual AbilityType GetAbilityType() => 0;

    // Ability.PAS:1449
    public virtual string GetName(AbilityOwner? owner) => AbilityName;

    // Ability.PAS:1453
    public virtual int GetAttack(AbilityOwner? owner) => 0;

    // Ability.PAS:1457
    public virtual int GetDefense(AbilityOwner? owner) => 0;

    // Ability.PAS:1462
    public virtual int GetResistance(AbilityOwner? owner) => 0;

    // Ability.PAS:1467
    public virtual int GetDamage(AbilityOwner? owner) => 0;

    // Ability.PAS:1472
    public virtual MoveTypes GetMoveTypes(AbilityOwner owner) => s_emptyMoveTypes;

    // Ability.PAS:1482
    public virtual int GetLevel(AbilityOwner? owner) => 0;

    // Ability.PAS:1550
    public virtual DamageTypes GetImmunityTypes(AbilityOwner owner) => s_emptyDamageTypes;

    // Ability.PAS:1555
    public virtual DamageTypes GetProtectionTypes(AbilityOwner owner) => s_emptyDamageTypes;

    // Ability.PAS:1268
    public virtual CombatMode GetCombatMode(AbilityOwner? owner) => 0;

    // Ability.PAS:1341
    public virtual WallCombatFeatures GetWallCombatFeatures(AbilityOwner owner) => s_emptyWallFeatures;

    // Ability.PAS:1256
    public virtual string GetSourceName(AbilityOwner owner) => owner.GetOwnerName();

    // Ability.PAS:1420
    public virtual int GetInherentLevel(AbilityOwner? owner) => 0;

    // Ability.PAS:1264
    public virtual AbilityControlTypes GetControlType(AbilityOwner owner) => s_emptyControlType;

    // Ability.PAS:1298
    public virtual bool FastBattleValidRoundDistance(CombatObject source, CombatObject target)
    {
        int distance = source.Combat.RoundDistance;
        if (source.Moves >= 32)
        {
            distance += 2;
        }

        bool value = distance >= target.FastBattleRoundDistance();
        if (value && source is CombatUnit sourceUnit && sourceUnit.Troop is Hero)
        {
            value = value && ((((byte)source.Status) & 16) != 0 || source.FastBattleRoundDistance() <= source.Combat.RoundDistance + 2);
        }

        return value;
    }

    // Ability.PAS:1571
    public virtual void FastBattlePrefetchCombatCommands(FastBattleCommandList commands)
    {
    }

    /// <summary>
    /// Whether the command can take hit points, end a unit or change its side. A quick battle in which no such
    /// command is left ends (deviations.md section 143).
    /// </summary>
    public virtual bool FastBattleCanDecide(FastBattleCommand command) => true;

    // Ability.PAS:1574. The one caller, FastBattleUnit.FastBattleExecute, passes that unit.
    public virtual bool FastBattleExecuteCombatCommand(FastBattleUnit source, FastBattleCommand command) => false;

    // The ranged event asks every ability it does not name. Healing, dispel and the ranged attack
    // family override this. The event's ability id names a ranged attack otherwise, and the type
    // system does not carry that, so this cast stays. Another ability fails it, the same failure the
    // old ranged attack lookup made.
    public virtual CombatAction CreateRangedCombatAction(CombatUnit source, CombatUnit target)
        => ((RangedAttackAbility)this).CreateRangedAttackCombatAction(source, target: target, attackPenalty: 0);

    // A touch ability builds its action here and draws its random value where the touch event drew it.
    // Any other ability does nothing.
    public virtual CombatAction? CreateTouchMoveCombatAction(CombatUnit source, CombatUnit target) => null;

    // Ability.PAS:1582
    public virtual void NewDay(AbilityOwner owner)
    {
    }

    // Ability.PAS:1585
    public virtual void NewTurn(AbilityOwner owner, PlayerId player)
    {
    }

    // Ability.PAS:1594
    public virtual bool CanActivate(AbilityOwner owner, ref string reason)
    {
        reason = "";
        return GetControlType(owner).Contains(AbilityControlTypes.Action);
    }

    // Ability.PAS:1606
    public virtual bool Activate(AbilityOwner owner, ref string reason)
    {
        // { The original reports successful activation after releasing the notification. }
        if (CanActivate(owner, ref reason))
        {
            AbilityActivation info = RefCountedInitialization.Run(
                () => new AbilityActivation(null),
                initialize: built =>
                {
                    built.Holder = CreationHolder();
                    built.AbilityId = AbilityId;
                    built.UnitId = owner is Troop troop ? troop.UnitId : 0;
                });
            RefCountedInitialization.HandOffAndRelease(info, handOff: () => GetEngine().StrategicMap.OnAbilityActivated(info));
            return true;
        }
        else
        {
            return false;
        }
    }

    // Ability.PAS:1624
    public virtual bool CanActivateCombat(AbilityOwner owner, out string reason)
    {
        reason = "";
        return GetControlType(owner).Contains(AbilityControlTypes.CombatAction);
    }

    // Ability.PAS:1637
    public virtual bool ActivateCombat(AbilityOwner owner, out string reason)
    {
        if (CanActivateCombat(owner, out reason))
        {
            AbilityActivation info = RefCountedInitialization.Run(
                () => new AbilityActivation(null),
                initialize: built =>
                {
                    built.Holder = CreationHolder();
                    built.AbilityId = AbilityId;
                    built.UnitId = owner is Troop troop ? troop.UnitId : 0;
                });
            // A combat activation comes from the battle map.
            RefCountedInitialization.HandOffAndRelease(info, handOff: () => GetEngine().StrategicMap.CombatMap!.OnAbilityActivated(info));
            return true;
        }
        else
        {
            return false;
        }
    }

    // Ability.PAS:1560
    public virtual void ListSpells()
    {
    }

    // Ability.PAS:1374
    public virtual string ExpandName(AbilityOwner owner) => AbilityName;

    // Ability.PAS:1382
    public virtual bool Expand(AbilityOwner owner)
    {
        owner.SetAbilitySet(AbilityId, value: 1);
        return true;
    }

    // Ability.PAS:1272
    public virtual int GetDamageValue(Troop attacker, Troop defender) => 0;

    // Ability.PAS:1276
    public virtual void GetDamageValues(Troop attacker, Troop defender, WallSituation wallSituation, ref AbilityDamageValues damageValues)
    {
        damageValues.SourceDamage = 0;
        damageValues.SourceCost = 0;
        damageValues.TargetDamage = 0;
        damageValues.TargetCost = 0;
    }

    // Ability.PAS:1487
    public virtual void GetOffensiveStrength(AbilityOwner? owner, ref int strength, ref DamageTypes types)
    {
        strength = 0;
        types = s_emptyDamageTypes;
    }

    // Ability.PAS:1287
    // { Original leaves the value at offset 16 untouched. }
    public virtual void FastBattleGetDamageValues(CombatObject attacker, CombatObject defender, WallSituation wallSituation, ref AbilityDamageValues damageValues)
    {
        damageValues.SourceDamage = 0;
        damageValues.SourceCost = 0;
        damageValues.TargetDamage = 0;
        damageValues.TargetCost = 0;
    }

    // Ability.PAS:1313
    public virtual int FastBattleGetDamageValue(CombatObject source, CombatObject target, bool defensive)
    {
        AbilityDamageValues values = default;
        FastBattleGetDamageValues(source, defender: target, wallSituation: (WallSituation)(defensive ? 1 : 0), damageValues: ref values);
        return values.SourceDamage;
    }

    // Ability.PAS:1320
    public virtual void TacticalBattleGetDamageValues(CombatObject attacker, CombatObject defender, ref AbilityDamageValues damageValues) => FastBattleGetDamageValues(attacker, defender, wallSituation: WallSituation.None, ref damageValues);

    // Ability.PAS:1324
    public virtual int TacticalBattleGetDamageValue(CombatObject source, CombatObject target)
    {
        AbilityDamageValues values = default;
        TacticalBattleGetDamageValues(source, defender: target, damageValues: ref values);
        return values.SourceDamage;
    }

    // Ability.PAS:1568
    public virtual void CombatObjectDestroyed(CombatObject combatObject)
    {
    }

    // Ability.PAS:1588
    public virtual void NewCombatTurn(CombatObject combatObject, PlayerId player)
    {
    }

    // Ability.PAS:1591
    public virtual void CombatDone(CombatObject combatObject)
    {
    }

    // Ability.PAS:1492
    public virtual void ListInfo(DelphiStringCollection text, AbilityInfoModes mode)
    {
        _ = text.Add($"Name: {GetName(null)}");
        _ = text.Add("-------------------------------------------------");
        if (mode.Contains(AbilityInfoModes.Id))
        {
            _ = text.Add($"ID: {AbilityId.Value.ToString(CultureInfo.InvariantCulture)}");
        }

        AbilityType abilityType = GetAbilityType();
        _ = text.Add($"Type: {AbilityRules.TranslateResourceString(GetEngine(), S: GameTables.AbilityTypeTexts[(int)abilityType])}");
        if (GetAttack(null) != 0)
        {
            _ = text.Add($"Attack modifier: {GetAttack(null).ToString(CultureInfo.InvariantCulture)}");
        }

        if (GetDefense(null) != 0)
        {
            _ = text.Add($"Defense modifier: {GetDefense(null).ToString(CultureInfo.InvariantCulture)}");
        }

        if (GetDamage(null) != 0)
        {
            _ = text.Add($"Damage modifier: {GetDamage(null).ToString(CultureInfo.InvariantCulture)}");
        }

        if (GetResistance(null) != 0)
        {
            _ = text.Add($"Resistance modifier: {GetResistance(null).ToString(CultureInfo.InvariantCulture)}");
        }

        if (mode.Contains(AbilityInfoModes.Description))
        {
            _ = text.Add("Description: ");
            text.AddStrings(Description);
        }

        if (GetCombatMode(null) != CombatMode.None)
        {
            CombatMode combatMode = GetCombatMode(null);
            _ = text.Add($"Combat mode: {AbilityRules.TranslateResourceString(GetEngine(), S: s_combatModeTexts[(int)combatMode])}");
        }

        if (mode.Contains(AbilityInfoModes.Statistics))
        {
            AbilityCombatInfo info = default;
            GetCombatInfo(null, ref info);
            if (info.Attack != -1)
            {
                _ = text.Add($"Attack: {((int)info.Attack).ToString(CultureInfo.InvariantCulture)}");
            }

            if (info.Damage != -1)
            {
                _ = text.Add($"Damage: {((int)info.Damage).ToString(CultureInfo.InvariantCulture)}");
            }

            if (info.RepeatCount != -1)
            {
                _ = text.Add($"Repeat: {((int)info.RepeatCount).ToString(CultureInfo.InvariantCulture)}");
            }

            if (info.DamageTypes != DamageTypes.None)
            {
                string damageNames = "";
                for (int damageTypeOrdinal = (int)DamageType.Fire; damageTypeOrdinal <= (int)DamageType.NonSpecific; damageTypeOrdinal++)
                {
                    DamageType damageType = (DamageType)damageTypeOrdinal;
                    if (info.DamageTypes.Contains(damageType.ToFlag()))
                    {
                        if (!IsEmpty(damageNames))
                        {
                            damageNames += ",";
                        }

                        damageNames += AbilityRules.TranslateResourceString(GetEngine(), S: s_damageTypeTexts[(int)damageType]);
                    }
                }

                _ = text.Add($"Damage Types: {damageNames}");
            }
        }

        if (mode.Contains(AbilityInfoModes.Strength))
        {
            DamageTypes types = default;
            int strength = default;
            GetOffensiveStrength(null, ref strength, ref types);
            if (strength != 0)
            {
                _ = text.Add($"Strength: {strength.ToString(CultureInfo.InvariantCulture)}");
            }
        }
    }

    // Ability.PAS:1331
    public virtual void GetCombatInfo(AbilityOwner? owner, ref AbilityCombatInfo info)
    {
        ref AbilityCombatInfo abilityCombatInfo = ref info;
        abilityCombatInfo.Attack = -1;
        abilityCombatInfo.Damage = -1;
        abilityCombatInfo.DamageTypes = DamageTypes.None;
        abilityCombatInfo.RepeatCount = -1;
    }

    // Ability.PAS:1252
    // class receiver
    public void ShowInfo(AbilityOwner owner, ImageLibraryFont font, int X, int Y, in LockedSurface surface) => font.SetText(X, Y, text: GetName(owner), lockedSurface: surface);

    // Ability.PAS:1260
    public void SetAbility(AbilityOwner owner, AbilityId index, byte value) => owner.SetAbilitySet(index, value);

    // Ability.PAS:1445
    public virtual EngineClass? AbilityDataClass() => default;

    public virtual bool CanExpand(AbilityOwner owner) => !owner.GetAbilitySetAt(AbilityId) && (owner.GetAbilitySelectionTypes() & SelectionTypes) != default;
    public virtual int ExpandCost(AbilityOwner owner) => SkillPointCost;

    public virtual bool Remove(AbilityOwner owner)
    {
        if (!owner.GetAbilitySetAt(AbilityId))
        {
            return false;
        }

        owner.SetAbilitySet(AbilityId, value: 0);
        return true;
    }

    public virtual bool GetInherent(AbilityOwner owner) => owner.GetAbilitySetAt(AbilityId);
    public virtual int GetSkillPoints(AbilityOwner owner) => owner.GetAbilitySetAt(AbilityId) ? SkillPointCost : 0;
    public virtual bool GetEnabled(AbilityOwner owner) => owner.GetAbilitySetAt(AbilityId);

    // The original fills this table from resource strings in its package initialization (AoWEPACK.dpl InitResStrings table, slots 558E8100 to 558E8114).
    private static readonly ImmutableArray<string> s_combatModeTexts = [GameText.NoneText, "Melee", "Touch", "Short Range", "Medium Range", "Long Range"];
    // The original fills this table from resource strings in its package initialization (AoWEPACK.dpl InitResStrings table, slots 558E8094 to 558E80B8).
    private static readonly ImmutableArray<string> s_damageTypeTexts = [GameTables.FireText, GameText.ColdText, GameText.LightningText, GameText.MagicText, GameText.PoisonText, GameTables.DeathText, GameText.HolyText, GameText.PhysicalText, GameText.WallText, GameText.NoneText];
    private static readonly MoveTypes s_emptyMoveTypes = MoveTypes.None;
    private static readonly DamageTypes s_emptyDamageTypes = DamageTypes.None;
    private static readonly WallCombatFeatures s_emptyWallFeatures = WallCombatFeatures.None;
    private static readonly AbilityControlTypes s_emptyControlType = AbilityControlTypes.None;
}
