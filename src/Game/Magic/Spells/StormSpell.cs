// Translated from Storms.pas.
using Aow.Engine.Nodes;
using Aow.Game.AI;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Draw.Animations;
using Aow.Game.Magic.Abilities;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.World.Map;
using Aow.Rtl;

namespace Aow.Game.Magic.Spells;

// targeting storm, caster
public class StormSpell : Spell
{
    private Storm? _targetStorm;
    // Activate sets it before the target selection reads it.
    private Troop _source = null!;

    // Storms.pas:762
    public StormSpell(CustomNode? owner, EngineObject holder, SpellId spellId) : base(owner, holder: holder, spellId: spellId) => SpellType = SpellType.Global;

    // Storms.pas:888
    public override void AIPrefetchCastSpellActions(Troop source, AICastSpellActionList actions)
    {
        if (AIRequestCastSpellExpense(source, budget: GetCastingManaWithOriginalSlip(), mana: 0, upkeep: 0))
        {
            int priority = AICastSpellPriority(source);
            if (priority != -1)
            {
                AICastSpellAction action = CreateCastSpellAction();
                SetupCastSpellAction(source, action);
                action.Priority = priority;
                action.SetOwner(actions);
            }
        }
    }

    // Storms.pas:906
    public override bool AIExecuteCastSpellAction(Troop source)
    {
        bool result;
        if (AICastSpellPriority(source) != -1)
        {
            _ = AICastSpellExpenseMade(source, budget: GetCastingManaWithOriginalSlip(), mana: ManaUpkeep, upkeep: 0);
            string reason = "";
            if (source.CanCastSpellInstantly(SpellId, mana: GetCastingManaWithOriginalSlip(), ref reason))
            {
                MapCoordinate location = source.GetLocation();
                int x = location.X;
                int y = location.Y;
                int mapLevel = location.MapLevel;
                Storm storm = CreateStorm();
                if (storm.GetBestTarget(source.Player, x, y, mapLevel, range: 12, out MapCoordinate target, info: out _))
                {
                    _ = ExecuteStormSpell(source, target.X, target.Y, mapLevel: target.MapLevel);
                    result = true;
                }
                else
                {
                    result = false;
                }

                storm.Dispose();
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

        return result;
    }

    // Storms.pas:809
    public override bool CanActivate(Troop source, ref string messageText)
    {
        bool result = base.CanActivate(source, ref messageText);
        if (result)
        {
            MapCoordinate location = source.GetLocation();
            _ = location.X;
            _ = location.Y;
            int mapLevel = location.MapLevel;
            if (mapLevel != 0)
            {
                result = false;
                messageText = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.CannotCastSpellInUndergroundText);
            }
        }

        return result;
    }

    // Storms.pas:825
    public override bool Activate(Troop source)
    {
        string reason = "";
        _ = base.Activate(source);
        if (CanActivate(source, messageText: ref reason))
        {
            _source = source;
            MapCoordinate location = source.GetLocation();
            int x = location.X;
            int y = location.Y;
            int mapLevel = location.MapLevel;
            TargetSelectionControl selection = GetEngine().StrategicMap.TargetSelection;
            _targetStorm = CreateStorm();
            // The original names the spell as the source, so the selection does not end with the caster
            // (deviations.md section 141).
            selection.Initialize(source);
            selection.TargetMode |= TargetSelectionModes.ValidateDistance | TargetSelectionModes.ExternalFloater;
            selection.SourceLocation = new MapCoordinate((sbyte)x, (sbyte)y, (sbyte)mapLevel);
            GetEngine().StrategicMap.MakeVisible(x, y, mapLevel, radius: 5);
            string name = _targetStorm.Name();
            string format = DelphiFormat.Format(AbilityRules.TranslateResourceString(GetEngine(), S: GameText.SelectTargetLocationForOnMapFormat), args: [name]);
            selection.Text.Text = format;
            selection.Title = SpellName;
            selection.CancelText = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.CancelText);
            selection.Range = 12;
            selection.Changed += TargetSelection_Changed;
            GamePack gamePack = GetEngine().GamePack;
            selection.SourceImage = gamePack.SpellControl[SpellId].CastImages.ImageSequences[20].GetPreviewImage();
            selection.ValidTargetImage = gamePack.SpellControl[SpellId].CastImages.ImageSequences[21].GetPreviewImage();
            selection.InvalidTargetImage = gamePack.SpellControl[SpellId].CastImages.ImageSequences[22].GetPreviewImage();
            selection.Activate();
            _targetStorm.UpdateTargetSelection(GetEngine().StrategicMap.TargetSelection);
            return true;
        }
        else
        {
            return false;
        }
    }

    // Storms.pas:156
    public virtual Storm CreateStorm() => throw AbstractErrorException.Create("Abstract Error");

    // Storms.pas:768
    public virtual bool ExecuteStormSpell(Troop source, int x, int y, int mapLevel)
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (!strategicMap.Players.GetPlayers(source.Player).GetBusy())
        {
            // The initialize step below sets it.
            TokenControl tokenEventControl = null!;
            StormSpellTokenEvent tokenEvent = RefCountedInitialization.Run(
                () => new StormSpellTokenEvent(null),
                initialize: built =>
                {
                    built.Holder = CreationHolder();
                    built.Initialize(SpellId, playerIndex: PlayerId.FromOriginal((byte)PlayerIdExtensions.ToOriginal(source.Player)), sourceId: source.UnitId, mana: GetCastingManaWithOriginalSlip());
                    built.Location = new MapCoordinate((sbyte)x, (sbyte)y, (sbyte)mapLevel);
                    tokenEventControl = strategicMap.TokenManager.GetTokenControl(source.Player);
                });
            RefCountedInitialization.HandOffAndRelease(tokenEvent, handOff: () => tokenEventControl.AddEvent(tokenEvent));
            return true;
        }
        else
        {
            return false;
        }
    }

    // Storms.pas:860
    public virtual int AICastSpellPriority(Troop source)
    {
        int result;
        string reason = "";
        if (CanActivate(source, messageText: ref reason))
        {
            result = -1;
            MapCoordinate location = source.GetLocation();
            int x = location.X;
            int y = location.Y;
            int mapLevel = location.MapLevel;
            if (mapLevel == 0)
            {
                Storm storm = CreateStorm();
                if (storm.GetBestTarget(source.Player, x, y, mapLevel, range: 12, target: out _, out StormDamageInfo info))
                {
                    int damage = info.EnemyDamage - info.FriendlyDamage;
                    if ((double)(GetCastingManaWithOriginalSlip() * 0.75) < damage)
                    {
                        result = (damage * 5) + 750;
                    }
                }

                storm.Dispose();
            }
        }
        else
        {
            return -1;
        }

        return result;
    }

    // Storms.pas:786
    public void TargetSelection_Changed(object? sender, TargetSelectionChangedEventArgs e)
    {
        TargetSelectionControl selection = (TargetSelectionControl)sender!;
        switch (e.Change)
        {
            case TargetSelectionChange.Deactivated:
                Storm? targetStorm = _targetStorm;
                _targetStorm = null;
                selection.Changed -= TargetSelection_Changed;
                targetStorm?.Dispose();
                break;
            case TargetSelectionChange.Selected:
                // A refused target leaves the choice open, and the next click counts (deviations.md section 181).
                if (_source.HasLeftGame || ExecuteStormSpell(_source, selection.Target.X, selection.Target.Y, mapLevel: selection.Target.MapLevel))
                {
                    selection.Deactivate();
                }

                break;
            case TargetSelectionChange.None:
            case TargetSelectionChange.Activated:
            default:
                break;
        }
    }
}
