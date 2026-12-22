#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
// Translated from GlobalTargetSpells.pas.
using System.Diagnostics.CodeAnalysis;
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.World.Map;
using Aow.Rtl;
namespace Aow.Game.Magic.Spells;

// FCasterID, FCasterPlayer, FAboveGroundOnly CanActivate/Activate and the target predicates
// return Boolean. Procedure declarations retained for shared TSpell and P7 overrides.
// ShowTargetSelection variants: reordered locals, split/inline radius, target with-scope, and
// inline map-field lookup. SetupTargetSelection variants: explicit class local, repeated casts,
// class with-scope, record fields, record with-scope and reversed coordinate local order
public class GlobalTargetSpell : Spell
{

    private int _casterId;
    private PlayerId? _casterPlayer = PlayerId.Independent;

    public bool AboveGroundOnly { get; protected init; }

    // GlobalTargetSpells.pas:439
    public GlobalTargetSpell(CustomNode owner, EngineObject holder, SpellId spellId) : base(owner, holder: holder, spellId: spellId) => SpellType = SpellType.Global;

    // GlobalTargetSpells.pas:569
    public override bool CanActivate(Troop source, ref string messageText)
    {
        bool result = base.CanActivate(source, ref messageText);
        if (result && AboveGroundOnly)
        {
            MapCoordinate coordinate68 = source.GetLocation();
            _ = coordinate68.X;
            _ = coordinate68.Y;
            int layer = coordinate68.MapLevel;
            if (layer != 0)
            {
                result = false;
                messageText = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.CannotCastSpellInUndergroundText);
            }
        }

        return result;
    }

    // GlobalTargetSpells.pas:618
    public override bool Activate(Troop source)
    {
        string messageText = "";
        _ = base.Activate(source);
        if (CanActivate(source, ref messageText))
        {
            _casterId = source.UnitId;
            _casterPlayer = source.Player;
            SetupTargetSelection(source, GetEngine().StrategicMap.TargetSelection);
            GetEngine().StrategicMap.TargetSelection.Activate();
            return true;
        }
        else
        {
            return false;
        }
    }

    // GlobalTargetSpells.pas:445
    public virtual void ShowTargetSelection(TargetSelectionControl target, int hexNumber, int xs, int ys, in LockedSurface lockedSurface)
    {
        int x = default;
        int y = default;
        StrategicMap strategicMap = GetEngine().StrategicMap;
        MapLevel level = strategicMap.MapContainer.MapLevels[target.Target.MapLevel];
        HexGeometry.CenterHexNumberToHex(target.Target.X, target.Target.Y, hexNumber, ref x, ref y);
        // Issue 518 (docs/specs/deviations.md section 25): Width and Height are off the level. The
        // original test used <= and then read that field.
        if (x >= 0 && y >= 0 && x < level.Width && y < level.Height)
        {
            MapField mapField = level.Field[x, y];
            if (ValidTargetSelectionMapField(mapField))
            {
                int radius = HexGeometry.HexNumberToRadius(hexNumber);
                int intensity = (Math.Abs(((strategicMap.Frame + radius) % 9) - 4) * 20) + 20;
                ImageDraw.Required(target.ImageLibrary, index: 0).ShowBlended(xs - 8, ys, lockedSurface, table: GraphicsState.IntensityBlendTable.LookupTables[intensity]);
            }
            else
            {
                ImageDraw.Required(target.ImageLibrary, index: 1).Show(xs - 8, ys, lockedSurface);
            }
        }
    }

    // GlobalTargetSpells.pas:521
    public virtual void SetupTargetSelection(Troop source, TargetSelectionControl targetSelection)
    {
        targetSelection.Initialize(source);
        targetSelection.TargetMode |= TargetSelectionModes.OwnerDraw | TargetSelectionModes.ValidateDistance | TargetSelectionModes.ExternalFloater;
        MapCoordinate coordinate69 = source.GetLocation();
        int unitX = coordinate69.X;
        int unitY = coordinate69.Y;
        int unitLayer = coordinate69.MapLevel;
        targetSelection.SourceLocation = new MapCoordinate((sbyte)unitX, (sbyte)unitY, (sbyte)unitLayer);
        targetSelection.Range = 12;
        targetSelection.Changed += TargetSelection_Changed;
        targetSelection.SetShowHandler(ShowTargetSelection);
        string format = DelphiFormat.Format(AbilityRules.TranslateResourceString(GetEngine(), S: GameText.SelectTargetLocationForOnMapFormat), args: [SpellName]);
        targetSelection.Text.Text = format;
        targetSelection.Title = SpellName;
        targetSelection.CancelText = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.CancelText);
        GamePack gamePack = GetEngine().GamePack;
        targetSelection.SourceImage = gamePack.SpellControl[SpellId].CastImages.ImageSequences[20].GetPreviewImage();
        targetSelection.ValidTargetImage = gamePack.SpellControl[SpellId].CastImages.ImageSequences[21].GetPreviewImage();
        targetSelection.InvalidTargetImage = gamePack.SpellControl[SpellId].CastImages.ImageSequences[22].GetPreviewImage();
    }

    // GlobalTargetSpells.pas:544
    public virtual bool TargetSelected(Troop source, int X, int Y, int L) => false;

    // GlobalTargetSpells.pas:487
    public virtual bool ValidTargetSelection(TargetSelectionControl targetSelection) => true;

    // GlobalTargetSpells.pas:475
    public virtual bool ValidTargetSelectionMapField(MapField field)
    {
        if (GetEngine().StrategicMap.ExplorationEnabled && !field.GetExplored(_casterPlayer))
        {
            // Preserve the result for callers.
            return false;
        }

        return true;
    }

    // GlobalTargetSpells.pas:469
    public virtual bool ValidTargetMapField(MapField field) => true;

    // GlobalTargetSpells.pas:492. The recovered view aliases this control.
    public virtual void TargetSelection_Changed(object? sender, TargetSelectionChangedEventArgs e)
    {
        TargetSelectionControl target = (TargetSelectionControl)sender!;
        Troop? caster = GetEngine().StrategicMap.UnitControl.FindUnit(_casterId);
        if (caster is null || e.Change == TargetSelectionChange.Deactivated)
        {
            target.Changed -= TargetSelection_Changed;
            target.Deactivate();
        }
        else if (e.Change == TargetSelectionChange.Selected && ValidTargetSelection(target) &&
            TargetSelected(caster, target.Target.X, target.Target.Y, L: target.Target.MapLevel))
        {
            target.Changed -= TargetSelection_Changed;
            target.Deactivate();
        }
    }

    internal static bool GlobalTargetCanActivate(GlobalTargetSpell spell, Troop caster, ref string messageText)
    {
        bool result = spell.CanActivateStatic(caster, ref messageText);
        if (result && spell.AboveGroundOnly)
        {
            MapCoordinate coordinate70 = caster.GetLocation();
            _ = coordinate70.X;
            _ = coordinate70.Y;
            int layer = coordinate70.MapLevel;
            if (layer != 0)
            {
                result = false;
                messageText = AbilityRules.TranslateResourceString(spell.GetEngine(), S: GameText.CannotCastSpellInUndergroundText);
            }
        }

        return result;
    }

    [SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "The Delphi signature keeps unused on purpose.")]
    internal static bool GlobalTargetActivate(GlobalTargetSpell spell, Troop caster, int unused)
    {
        string messageText = "";
        _ = spell.ActivateStatic(caster);
        if (spell.CanActivate(caster, ref messageText))
        {
            spell._casterId = caster.UnitId;
            spell._casterPlayer = caster.Player;
            spell.SetupTargetSelection(caster, spell.GetEngine().StrategicMap.TargetSelection);
            spell.GetEngine().StrategicMap.TargetSelection.Activate();
            return true;
        }
        else
        {
            return false;
        }
    }
}
