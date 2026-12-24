// Translated from AoWE.pas.
using Aow.Engine.Collections;
using Aow.Engine.Nodes;
using Aow.Game.AI;
using Aow.Game.Combat;
using Aow.Game.Combat.Actions;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Magic.Abilities;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Rtl;

namespace Aow.Game.Magic.Spells;

// (multiple targets, range, dispel resistance, AI value)
public class UnitSpell : Spell
{

    // Spells.PAS:1210
    public UnitSpell(CustomNode? owner, EngineObject holder, SpellId spellId) : base(owner, holder: holder, spellId: spellId)
    {
        AIValue = -1;
        SpellType = SpellType.Unit;
        AllowMultipleTargets = true;
        TargetRange = 0;
    }

    public bool AllowMultipleTargets { get; protected init; }
    public int TargetRange { get; protected init; }
    public int UnitDispelResistance { get; protected init; }
    public int AIValue { get; protected init; }

    // Spells.PAS:1444
    public override void AIPrefetchCastSpellActions(Troop source, AICastSpellActionList actions)
    {
        if (AIValue != -1 && source.Owner is Army)
        {
            bool canCast = AIRequestCastSpellExpense(source, budget: GetCastingManaWithOriginalSlip(), mana: ManaUpkeep, upkeep: 0);
            canCast = canCast && source.Owner is Army;
            string reason = "";
            canCast = canCast && source.CanCastSpell(SpellId, ref reason);
            int priority = default;
            Troop? target = default;
            if (canCast && AIRetrieveOptimalTargetUnit(source, targets: source.OwnerUnits, ref target, ref priority))
            {
                AICastSpellAction action = CreateCastSpellAction();
                SetupCastSpellAction(source, action);
                action.Priority = priority;
                action.SetOwner(actions);
            }
        }
    }

    // Spells.PAS:1466
    public override bool AIExecuteCastSpellAction(Troop source)
    {
        string reason = "";
        if (source.CanCastSpell(SpellId, ref reason))
        {
            _ = AICastSpellExpenseMade(source, budget: GetCastingManaWithOriginalSlip(), mana: ManaUpkeep, upkeep: 0);
            if (source.CanCastSpellInstantly(SpellId, mana: GetCastingManaWithOriginalSlip(), ref reason))
            {
                int priority = default;
                Troop? target = default;
                if (source.Owner is IHeroHolder)
                {
                    return false;
                }
                else if (AIRetrieveOptimalTargetUnit(source, targets: source.OwnerUnits, ref target, ref priority))
                {
                    // The initialize step below sets it.
                    TokenControl tokenControl = null!;
                    UnitSpellTokenEvent tokenEvent = RefCountedInitialization.Run(
                        () => new UnitSpellTokenEvent(null),
                        initialize: built =>
                        {
                            built.Holder = CreationHolder();
                            built.Initialize(SpellId, source, targets: null, mana: GetCastingManaWithOriginalSlip());
                            built.TargetPlayer = PlayerId.FromOriginal((byte)PlayerIdExtensions.ToOriginal(source.Player));
                            // The search above returned true, so it set the target.
                            built.TargetUnitIds.Add(target!.UnitId);
                            tokenControl = GetEngine().StrategicMap.TokenManager.GetTokenControl(source.Player);
                        });
                    RefCountedInitialization.HandOffAndRelease(tokenEvent, handOff: () => tokenControl.AddEvent(tokenEvent));
                    return true;
                }
                else
                {
                    return false;
                }
            }
            else
            {
                if (source.GetCastingSpellId() != SpellId)
                {
                    _ = source.ExecuteStartCasting(SpellId);
                    return true;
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
    }

    // Spells.PAS:1355
    public override bool Activate(Troop source)
    {
        string reason = "";
        _ = base.Activate(source);
        if (CanActivate(source, messageText: ref reason))
        {
            if (TargetRange == 0)
            {
                UnitSpellCaster caster = RefCountedInitialization.Run(
                    () => new UnitSpellCaster(null),
                    initialize: built =>
                    {
                        built.Holder = CreationHolder();
                        if (source.Owner is IHeroHolder)
                        {
                            using UnitUserList empty = new(null) { Holder = CreationHolder() };
                            SetupUnitSelectionControl(built, source, targets: empty.Units);
                        }
                        else
                        {
                            SetupUnitSelectionControl(built, source, targets: source.OwnerUnits);
                        }
                    });
                GetEngine().LocalInput.ChooseSpellTargets(caster);
            }
            else
            {
                SetupTargetSelection(source, control: GetEngine().StrategicMap.TargetSelection);
                GetEngine().StrategicMap.TargetSelection.Activate();
            }

            return true;
        }
        else
        {
            return false;
        }
    }

    // Spells.PAS:1379
    public override bool CanActivateCombat(Troop source, ref string reason) => SpellControlTypes.Contains(SpellControlTypes.Combat) && base.CanActivateCombat(source, ref reason);

    // Spells.PAS:1385
    public override CombatAction? CreateCombatAction(CombatObject source, CombatObject target, bool chargeMana)
    {
        if (SpellControlTypes.Contains(SpellControlTypes.Combat))
        {
            UnitSpellCombatAction action = new(null);
            return RefCountedInitialization.Run(action, initialize: () =>
            {
                action.Holder = CreationHolder();
                action.SpellId = SpellId;
                action.SourceId = source.Id;
                action.TargetId = target.Id;
                if (chargeMana)
                {
                    action.Mana = GetCastingManaWithOriginalSlip();
                }
            });
        }
        else
        {
            return null;
        }
    }

    // Spells.PAS:1218
    public override void GetCombatInfo(Troop? source, ref SpellCombatInfo info)
    {
        base.GetCombatInfo(source, ref info);
        info.TargetTypes = CombatTargetTypes.Friend;
        info.Range = -1;
    }

    // Spells.PAS:1226
    public virtual bool ValidTargetUnit(Troop source, Troop target) => true;

    // Spells.PAS:1228
    public virtual int ValidateUnitSelection(Troop? source, UnitUserList targets, int selection)
    {
        int count = targets.GetCount();
        selection &= SelectionMasks[count];
        for (int i = 0, last = targets.GetCount() - 1; i <= last; i++)
        {
            if ((selection & (1 << i)) != 0)
            {
                // A missing caster is passed on. The target check reads it as before.
                if (!ValidTargetUnit(source!, target: targets.GetUnit(i)))
                {
                    selection &= ~(1 << i);
                }
            }
        }
        return selection;
    }

    // Spells.PAS:1238
    public virtual void SetupUnitSelectionControl(UnitSpellCaster caster, Troop source, UnitCollection targets)
    {
        caster.CasterSourceId = source.UnitId;
        caster.CasterSpellId = SpellId;
        for (int i = 0, last = targets.Count - 1; i <= last; i++)
        {
            // Concealment lives on an army. Another holder keeps no such record, so none of its
            // troops is concealed.
            if (targets.Holder is not Army holder || !holder.GetUnitConcealedForPlayer(i, source.Player))
            {
                Troop? troop = targets.GetUnit(i);
                _ = caster.TargetUnits.AddUnit(troop);
            }
        }

        caster.TargetUnits.SortUnits();
        caster.AllowMultipleTargets = AllowMultipleTargets;
        caster.ValidSelection = 0;
        for (int i = caster.TargetUnits.GetCount() - 1; i >= 0; i--)
        {
            if (ValidTargetUnit(source, target: caster.TargetUnits.GetUnit(i)))
            {
                caster.ValidSelection = (caster.ValidSelection | (1 << i)).TruncateToByte();
            }
        }
    }

    // Spells.PAS:1254
    public virtual bool CastSpell(Troop source, UnitUserList targets)
    {
        ResetTargetSelection();
        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (!strategicMap.Players.GetPlayers(source.Player).GetBusy())
        {
            // The initialize step below sets it.
            TokenControl tokenControl = null!;
            UnitSpellTokenEvent tokenEvent = RefCountedInitialization.Run(
                () => new UnitSpellTokenEvent(null),
                initialize: built =>
                {
                    built.Holder = CreationHolder();
                    built.Initialize(mana: source.CastingMana(this), spellId: SpellId, source: source, targets: targets);
                    tokenControl = strategicMap.TokenManager.GetTokenControl(source.Player);
                });
            RefCountedInitialization.HandOffAndRelease(tokenEvent, handOff: () => tokenControl.AddEvent(tokenEvent));
            return true;
        }
        else
        {
            return false;
        }
    }

    // Spells.PAS:1344
    public virtual bool ValidTargetParty(Troop source, ArmyHexSprite party) => !party.Army.Status.Contains(ArmyStatuses.FullyConcealed);

    // Spells.PAS:1346
    public virtual void TargetPartySelected(Troop source, ArmyHexSprite party)
    {
        IPlayerInput input = GetEngine().LocalInput;
        UnitSpellCaster caster = RefCountedInitialization.Run(
            () => new UnitSpellCaster(null),
            initialize: built =>
            {
                built.Holder = CreationHolder();
                SetupUnitSelectionControl(built, source, targets: party.Army.Units);
            });
        input.ChooseSpellTargets(caster);
    }

    // Spells.PAS:1224
    public virtual bool ExecuteSpell(Troop source, Troop target, int mana, Span<int> data) => false;

    // Spells.PAS:1400
    public virtual UnitSpellCombatAction? CreateCombatAction(CombatObject source, CombatObject target, int mana)
    {
        if (!SpellControlTypes.Contains(SpellControlTypes.Combat))
        {
            return null;
        }

        UnitSpellCombatAction action = new(null);
        return RefCountedInitialization.Run(action, initialize: () =>
        {
            action.Holder = CreationHolder();
            action.SpellId = SpellId;
            action.SourceId = source.Id;
            action.TargetId = target.Id;
        });
    }

    // Spells.PAS:1411
    public virtual void ExecuteCombatAction(Battle combat, UnitSpellCombatAction action)
    {
        CombatObject? source = combat.CombatData.FindId(action.SourceId);
        CombatObject? target = combat.CombatData.FindId(action.TargetId);
        if (source is CombatUnit sourceUnit && target is CombatUnit targetUnit)
        {
            if (ExecuteSpell(sourceUnit.Troop, target: targetUnit.Troop, action.Mana, data: action.SpellData))
            {
                if (action.Mana != 0 && (((byte)combat.Status) & 1) != 0)
                {
                    GetEngine().GamePack.SpellControl[SpellId].CombatCastingDone(source, action.Mana);
                }
            }
        }
    }

    // Source-side mana charge when the target retired before UnitSpellCombatAction executed.
    internal void ExecuteCombatCastingDone(Battle combat, UnitSpellCombatAction action)
    {
        CombatObject? source = combat.CombatData.FindId(action.SourceId);
        if (source is CombatUnit && action.Mana != 0 && (((byte)combat.Status) & 1) != 0)
        {
            GetEngine().GamePack.SpellControl[SpellId].CombatCastingDone(source, mana: action.Mana);
        }
    }

    // Equals and GetHashCode throw so a hash of this value cannot take an identity hash on the game thread (issue 417).
    private readonly record struct SpellTarget(Troop Troop, int Priority)
    {
        public bool Equals(SpellTarget other)
            => throw new NotSupportedException("SpellTarget does not support value equality or identity hashing (issue 417).");

        public override int GetHashCode()
            => throw new NotSupportedException("SpellTarget does not support identity hashing on the game thread (issue 417).");
    }

    // Spells.PAS:1422
    public virtual bool AIRetrieveOptimalTargetUnit(Troop source, UnitCollection targets, ref Troop? target, ref int priority)
    {
        List<SpellTarget> list = [];
        for (int i = 0, last = targets.Count - 1; i <= last; i++)
        {
            if (ValidTargetUnit(source, target: targets.GetUnit(i)) && targets.GetUnit(i).GetUnitType() != UnitType.Machine)
            {
                int targetPriority = targets.GetUnit(i).UnitLevel + AIValue;
                list.Add(new SpellTarget(targets.GetUnit(i), Priority: targetPriority));
            }
        }

        bool result;
        if (list.Count != 0)
        {
            list.SortDelphiDescending(key: spellTarget => spellTarget.Priority);
            target = list[0].Troop;
            priority = list[0].Priority;
            result = true;
        }
        else
        {
            result = false;
        }
        return result;
    }

    // Spells.PAS:1269
    public void OnValidateTarget(TargetSelectionControl control, sbyte x, sbyte y, sbyte mapLevel, ref bool isValid)
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        Troop? source = strategicMap.UnitControl.FindUnitInPlay(control.SourceUnitId);
        if (source is not null)
        {
            if (strategicMap.Visible(x, y, L: mapLevel, radius: 0))
            {
                ArmyHexSprite? party = strategicMap.MapContainer.GetField(x, y, mapLevel).GetArmyHexSprite();
                isValid = party is not null && (party.Army.Player == source.Player || !strategicMap.MapContainer.GetField(x, y, mapLevel).GetMagicShieldActive()) && ValidTargetParty(source, party);
            }
            else
            {
                isValid = false;
            }
        }
        else
        {
            ResetTargetSelection();
        }
    }

    // Spells.PAS:1289
    public void TargetSelection_Changed(object? sender, TargetSelectionChangedEventArgs e)
    {
        TargetSelectionControl control = (TargetSelectionControl)sender!;
        Troop? source = GetEngine().StrategicMap.UnitControl.FindUnitInPlay(control.SourceUnitId);
        if (source is not null)
        {
            switch (e.Change)
            {
                case TargetSelectionChange.Deactivated:
                    ResetTargetSelection();
                    break;
                case TargetSelectionChange.Selected:
                    if (control.Target.X != -1)
                    {
                        ArmyHexSprite? party = GetEngine().StrategicMap.MapContainer.GetField(control.Target.X, control.Target.Y, control.Target.MapLevel).GetArmyHexSprite();
                        if (party is not null && ValidTargetParty(source, party))
                        {
                            TargetPartySelected(source, party);
                        }
                    }

                    break;
                case TargetSelectionChange.None:
                case TargetSelectionChange.Activated:
                default:
                    break;
            }
        }
        else
        {
            ResetTargetSelection();
        }
    }

    // Spells.PAS:1310
    public void ResetTargetSelection()
    {
        TargetSelectionControl targetSelectionControl = GetEngine().StrategicMap.TargetSelection;
        targetSelectionControl.Changed -= TargetSelection_Changed;
        targetSelectionControl.Deactivate();
    }

    // Spells.PAS:1318
    public void SetupTargetSelection(Troop source, TargetSelectionControl control)
    {
        control.Initialize(source);
        control.TargetMode |= TargetSelectionModes.ExternalFloater;
        if (TargetRange != -1)
        {
            control.TargetMode |= TargetSelectionModes.ValidateDistance;
            control.Range = TargetRange;
        }
        else
        {
            control.Range = 0;
        }

        MapCoordinate location = source.GetLocation();
        int x = location.X;
        int y = location.Y;
        int mapLevel = location.MapLevel;
        control.SourceLocation = new MapCoordinate((sbyte)x, (sbyte)y, (sbyte)mapLevel);
        control.Changed += TargetSelection_Changed;
        control.SetValidateTargetHandler(OnValidateTarget);
        string format = AbilityRules.Format(AbilityRules.TranslateResourceString(GetEngine(), S: s_selectTargetPartyFormat), arguments: [SpellName]);
        control.Text.Text = format;
        control.Title = SpellName;
        control.CancelText = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.CancelText);
        control.SourceUnitId = source.UnitId;
        GamePack gamePack = GetEngine().GamePack;
        control.SourceImage = gamePack.SpellControl[SpellId].CastImages.GetImageSequence(20)!.GetPreviewImage();
        control.ValidTargetImage = gamePack.SpellControl[SpellId].CastImages.GetImageSequence(21)!.GetPreviewImage();
        control.InvalidTargetImage = gamePack.SpellControl[SpellId].CastImages.GetImageSequence(22)!.GetPreviewImage();
    }

    private static ReadOnlySpan<byte> SelectionMasks => [0, 1, 3, 7, 15, 31, 63, 127, 255];

    private static readonly string s_selectTargetPartyFormat = "Select target party for %s on map";
}
