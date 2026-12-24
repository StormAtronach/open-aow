// Translated from AoWE.pas.
using System.Globalization;
using Aow.Engine;
using Aow.Engine.Collections;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.AI;
using Aow.Game.Audio;
using Aow.Game.Combat;
using Aow.Game.Combat.Actions;
using Aow.Game.Commands;
using Aow.Game.Draw.Animations;
using Aow.Game.Draw.Images;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.World.Map;
using Aow.Rtl;
using Aow.Rtl.Host;
using static Aow.Rtl.DelphiRounding;

namespace Aow.Game.Magic.Spells;

// (name, control types, spell ID, base mana cost, sphere, level, type, text, sounds, images.
// remain unresolved Integers)
public class Spell(SpellId spellId, CustomNode? owner) : EngineObject(owner), IStableOrdered<CatalogKey>
{
    // Spells.PAS:10
    public Spell(CustomNode? owner, EngineObject holder, SpellId spellId) : this(spellId, owner)
    {
        Holder = holder;
        SpellText = [];
        CastSounds = new SfxLibrary(null) { Holder = CreationHolder(), ListName = SpellId.ToName(SpellId.Value) ?? SpellId.Value.ToString(CultureInfo.InvariantCulture) };
        // An spell is built for one engine and takes the image library manager of that engine's pack.
        // Construction needs a holder or an owner that reaches an engine, and no global pack stands in.
        GameEngine engine = FindEngine() ?? throw new InvalidOperationException($"{GetType().Name} is built with no holder or owner that reaches an engine.");
        CastImages = new ImageSequenceList(engine.GamePack.ImageLibraryManager, imageLibrary: null);
        ResearchCost = 1;
        SpellControlTypes = SpellControlTypes.Global;
    }

    public string SpellName { get; protected init; } = "";
    public SpellControlTypes SpellControlTypes { get; protected init; }
    public SpellId SpellId { get; } = spellId;

    /// <summary>The catalog key. The mod half is <see cref="CatalogKey.BaseModId"/> until milestone 10.5. The name half is the member name.</summary>
    public CatalogKey StableKey
    {
        get
        {
            string name = SpellId.ToName(SpellId.Value)
                ?? throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, handler: $"Spell {SpellId.Value} has no catalog name."));

            return new(CatalogKey.BaseModId, Name: name);
        }
    }

    /// <summary>Equal when the catalog names match.</summary>
    public override bool Equals(object? obj) => obj is Spell other && StableKey.Equals(other.StableKey);

    /// <summary>The catalog name key.</summary>
    public override int GetHashCode() => StableKey.GetHashCode();

    public int BaseManaCost { get; protected set; }
    public int ResearchCost { get; private set; }
    public int ManaUpkeep { get; protected set; }
    public MagicSphere MagicSphere { get; protected set; }
    public int SpellLevel { get; protected set; }

    public override string ToString() => Describe(() => string.Create(CultureInfo.InvariantCulture, handler: $"{(string.IsNullOrEmpty(SpellName) ? "<no name>" : SpellName)} id={SpellId} {MagicSphere} L{SpellLevel}"));

    public SpellType SpellType { get; protected init; }
    // stGlobal guard
    // The constructor with the holder, the only caller of the primary one, sets the next three.
    public DelphiStringList SpellText { get; } = null!;
    public SfxLibrary CastSounds { get; } = null!;
    public ImageSequenceList CastImages { get; internal set; } = null!;
    public int CastDuration { get; protected init; }

    /// <summary>Tactical battle target classes reached when this spell triggers an area strike.</summary>
    public virtual StrikeTargets StrikeReach => StrikeTargets.None;

    // Spells.PAS:20
    public override void Dispose()
    {
        CastSounds.Dispose();
        CastImages.Dispose();
        base.Dispose();
    }

    // Spells.PAS:31
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        persister.Lines(name: "SpellText", lines: SpellText);
        persister.Object("CastSounds", objectValue: CastSounds);
        persister.ImageSequences(name: "CastImages", list: CastImages);
        BaseManaCost = persister.Int32("BaseManaCost", value: BaseManaCost);
        ManaUpkeep = persister.Int32("ManaUpkeep", value: ManaUpkeep);
        ResearchCost = persister.Int32("ResearchCost", value: ResearchCost);
        MagicSphere = persister.Enum("MagicSphere", value: MagicSphere);
        SpellLevel = persister.Byte("SpellLevel", value: SpellLevel.TruncateToByte());
        // Spells.PAS:41 stores the byte with no range check. A value outside 1 to 4 is refused here.
        if (persister.Loading)
        {
            LevelCap.Require(field: "SpellLevel", value: SpellLevel, objectName: SpellName.Length > 0 ? SpellName : GetType().Name);
        }
    }

    // Spells.PAS:224
    public virtual void PlayDefaultCastEffects(PlayerId? player, int X, int Y, int layer)
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (strategicMap.Visible(X, Y, L: layer, radius: 0))
        {
            _ = strategicMap.ValidateObservation(player, X, Y, layer, radius: 0);
            GamePack gamePack = GetEngine().GamePack;
            if (gamePack.SpellControl[SpellId].CastImages.GetImageSequence(0) is not null)
            {
                ImageSequenceAnimation animation = new(null) { Holder = CreationHolder() };
                animation.SetImageSequence(gamePack.SpellControl[SpellId].CastImages.GetImageSequence(0));
                _ = GetEngine().StrategicMap.PlaceHex(animation, X, Y, L: layer);
            }

            StrategicMap engineStrategicMap = GetEngine().StrategicMap;
            if (engineStrategicMap.SeatedPlayer == player || engineStrategicMap.Watching(X, Y, L: layer, radius: 0))
            {
                _ = GetEngine().GamePack.SpellControl[SpellId].CastSounds.Play(0);
            }
        }
    }

    // Spells.PAS:312
    public virtual bool ExecuteTokenEvent(SpellTokenEvent eventValue, Troop source, int executeCount) => false;

    // Spells.PAS:413
    public virtual void AIPrefetchCastSpellActions(Troop source, AICastSpellActionList actions)
    {
    }

    // Spells.PAS:415
    public virtual bool AIExecuteCastSpellAction(Troop source) => false;

    // Spells.PAS:27
    public virtual bool Enabled => true;

    // Spells.PAS:43
    public virtual bool CanActivate(Troop source, ref string messageText)
    {
        if (SpellType == SpellType.Global)
        {
            if (GetEngine().StrategicMap.GlobalMagicControl.ActiveEnchantments.Contains(GlobalEnchantmentTypes.SpellWard))
            {
                messageText = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.CannotCastGlobalEnchantmentWhenSpellWardIsActiveText);
                return false;
            }
            else
            {
                return true;
            }
        }
        else
        {
            return true;
        }
    }

    public bool CanActivateStatic(Troop source, ref string messageText)
    {
        if (SpellType == SpellType.Global)
        {
            if (GetEngine().StrategicMap.GlobalMagicControl.ActiveEnchantments.Contains(GlobalEnchantmentTypes.SpellWard))
            {
                messageText = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.CannotCastGlobalEnchantmentWhenSpellWardIsActiveText);
                return false;
            }
            else
            {
                return true;
            }
        }
        else
        {
            return true;
        }
    }

    // Spells.PAS:54
    public virtual bool Activate(Troop source)
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (strategicMap.SeatedPlayer == source.Player)
        {
            MapCoordinate coordinate77 = source.GetLocation();
            int x = coordinate77.X;
            int y = coordinate77.Y;
            int l = coordinate77.MapLevel;
            if (x != -1)
            {
                strategicMap.MakeVisible(x, y, l, radius: 3);
            }
        }

        // { Original returns False after optionally centering the view. }
        return false;
    }

    public bool ActivateStatic(Troop source)
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (strategicMap.SeatedPlayer == source.Player)
        {
            MapCoordinate coordinate78 = source.GetLocation();
            int x = coordinate78.X;
            int y = coordinate78.Y;
            int l = coordinate78.MapLevel;
            if (x != -1)
            {
                strategicMap.MakeVisible(x, y, l, radius: 3);
            }
        }

        // { Original returns False after optionally centering the view. }
        return false;
    }

    // Spells.PAS:90
    public virtual bool ActivateCombat(Troop source)
    {
        string reason = "";
        if (CanActivateCombat(source, ref reason))
        {
            IPlayerInput input = GetEngine().LocalInput;
            CombatSpellCaster caster = RefCountedInitialization.Run(
                () => new CombatSpellCaster(null),
                initialize: built =>
                {
                    built.Holder = CreationHolder();
                    built.CombatCasterSpellId = SpellId;
                    built.CombatCasterSourceId = source.UnitId;
                });
            input.ChooseCombatSpellTarget(caster);
            return true;
        }
        else
        {
            return false;
        }
    }

    // Spells.PAS:158
    public virtual CombatAction? CreateCombatAction(CombatObject source, CombatObject target, bool chargeMana) => default;

    // The caller names the action this spell builds. Another action class throws. Null stays null.
    // A failed cast releases the built action and throws the same invalid cast the language cast throws.
    public TAction CreateCombatAction<TAction>(CombatObject source, CombatObject target, bool chargeMana) where TAction : CombatAction
    {
        CombatAction? built = CreateCombatAction(source, target: target, chargeMana: chargeMana);
        if (built is null)
        {
            // The caller asks for the action of a spell that builds one, so it reads on.
            return default!;
        }

        if (built is TAction action)
        {
            return action;
        }

        RefCountedInitialization.ReleaseOnFailure(built);
        throw new InvalidCastException($"Unable to cast object of type '{built.GetType()}' to type '{typeof(TAction)}'.");
    }

    // Spells.PAS:178
    public virtual int GetCombatDamageValue(CombatObject source, CombatObject target) => 0;

    // Spells.PAS:182
    public virtual void GetCombatDamageValues(CombatObject source, CombatObject target, ref AbilityDamageValues values)
    {
        values.SourceDamage = 0;
        values.SourceCost = 0;
        values.TargetDamage = 0;
        values.TargetCost = 0;
        values.DamageTypes = DamageTypes.None;
    }

    // Spells.PAS:326
    public virtual void TacticalBattleGetDamageValues(CombatObject source, CombatObject target, ref AbilityDamageValues values) => GetCombatDamageValues(source, target, ref values);

    // Spells.PAS:339
    public virtual int TacticalBattleGetDamageValue(CombatObject source, CombatObject target) => GetCombatDamageValue(source, target);

    // Spells.PAS:320
    public virtual void FastBattlePrefetchCombatCommands(FastBattleCommandList commands)
    {
    }

    // Spells.PAS:322
    public virtual bool FastBattleExecuteCombatCommand(FastBattleUnit source, FastBattleCommand command) => false;

    // Spells.PAS:316
    public virtual void FastBattleGetDamageValues(CombatObject source, CombatObject target, WallSituation wallSituation, ref AbilityDamageValues values) => values = default;

    // Hero.PAS:2098. The price of a cast now. A Mastery doubles the prices of the opposite sphere for every
    // player, its caster included. Every test of the price, every charge and every display takes it from here
    // (deviations.md section 156).
    public int GetCastingMana()
        => GetEngine().StrategicMap.GlobalMagicControl.GetSphereManaDoubled(MagicSphere) ? BaseManaCost * 2 : BaseManaCost;

    // The price for the places where the original reads the base cost and misses the doubling. The original-bug
    // switch gives them the base cost back (deviations.md section 156).
    public int GetCastingManaWithOriginalSlip() => GateSwitches.EmulateOriginalBugs ? BaseManaCost : GetCastingMana();

    // Spells.PAS:193
    public void CastingDone(Troop? source, int mana)
    {
        if (source is Hero hero)
        {
            hero.CastingDone(SpellId, mana);
        }
    }

    // Spells.PAS:198
    public void CombatCastingDone(CombatObject? source, int mana)
    {
        if (source is CombatUnit combatUnit && combatUnit.Troop is Hero hero)
        {
            hero.CastingDone(SpellId, mana);
            combatUnit.UpdateWallCombatFeatures();
            // Spells.PAS:198 tests the battle. A fast battle creates only fast battle units, and a
            // plain battle also creates them (the replay viewer), so both tests stay.
            if (source is FastBattleUnit { Combat: FastBattle } fastUnit)
            {
                fastUnit.UpdateWallSiegeObjectRegistration();
            }
        }
    }

    // Spells.PAS:371
    public bool AIRequestCastSpellExpense(Troop source, int budget, int mana, int upkeep)
    {
        if (upkeep > 0)
        {
            mana -= GetEngine().StrategicMap.Players.GetPlayers(source.Player).MagicControl.AIRequestOverrideUpkeep(Round(upkeep * 0.8));
            if (mana < 0)
            {
                mana = 0;
            }
        }

        StrategicMap strategicMap = GetEngine().StrategicMap;
        AIBudgetManager manager = strategicMap.Players.GetPlayers(source.Player).AIBudget;
        return strategicMap.Players.GetPlayers(source.Player).MagicControl.GetCheatEnabled() || manager.RequestBudgetExpense(0, mana: budget, goldUpkeep: 0, manaUpkeep: mana, budget: manager.DefaultBudget, usePool: 1 != 0);
    }

    // Spells.PAS:396
    public bool AICastSpellExpenseMade(Troop source, int budget, int mana, int upkeep)
    {
        if (AIRequestCastSpellExpense(source, budget, mana, upkeep))
        {
            StrategicMap strategicMap = GetEngine().StrategicMap;
            AIBudgetManager manager = strategicMap.Players.GetPlayers(source.Player).AIBudget;
            return strategicMap.Players.GetPlayers(source.Player).MagicControl.GetCheatEnabled() || manager.BudgetExpenseMade(0, mana: budget, goldUpkeep: 0, manaUpkeep: mana, budget: manager.DefaultBudget, mode: AIBudgetManager.ExpenseMode.PoolThenBudget);
        }
        else
        {
            return false;
        }
    }

    public virtual bool CanActivateCombat(Troop source, ref string reason) => GetEngine().StrategicMap.Combat is not null;

    public virtual void GetCombatInfo(Troop? source, ref SpellCombatInfo info)
    {
        info.Attack = 0;
        info.Damage = 0;
        info.DamageTypes = default;
        info.RepeatCount = 1;
        info.Range = 0;
        info.Radius = 0;
        info.TargetTypes = default;
    }

    public virtual AICastSpellAction CreateCastSpellAction()
    {
        AICastSpellAction action = new(null) { Holder = CreationHolder() };
        // TEObject.Create only calls SetOwner. It bypasses descendant constructor bodies.
        try
        {
            action.SetOwner(null);
        }
        catch
        {
            action.Dispose();
            throw;
        }
        return action;
    }

    public virtual void SetupCastSpellAction(Troop source, AICastSpellAction action)
    {
        action.SpellId = SpellId;
        action.SourceUnitId = source.UnitId;
    }

    // Spells.PAS:215. The casting view aliases the combat unit's hero.
    public void CombatSpellCast(CombatUnit source)
        => CombatCastingDone(source, mana: source.Troop.CastingMana(this));
}
