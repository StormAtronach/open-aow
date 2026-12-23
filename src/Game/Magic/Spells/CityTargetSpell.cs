// Translated from CitySpells.pas.
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Draw.Animations;
using Aow.Game.Magic.Abilities;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Game.World.Structures;
using Aow.Rtl;
using static Aow.Rtl.DelphiFormat;

namespace Aow.Game.Magic.Spells;

// source unit ID. city target modes
public class CityTargetSpell : Spell
{
    private int _sourceId;

    public CityTargetModes CityTargetMode { get; protected init; }

    // CitySpells.pas:209
    public CityTargetSpell(CustomNode? owner, EngineObject holder, SpellId spellId) : base(owner, holder: holder, spellId: spellId) => SpellType = SpellType.Global;

    // CitySpells.pas:377
    public override bool Activate(Troop source)
    {
        string reason = "";
        if (CanActivate(source, messageText: ref reason))
        {
            _sourceId = source.UnitId;
            SetupTargetSelection(source, GetEngine().StrategicMap.TargetSelection);
            GetEngine().StrategicMap.TargetSelection.Activate();
            return true;
        }
        else
        {
            return false;
        }
    }

    // CitySpells.pas:288
    public virtual void TargetSelection_Changed(object? sender, TargetSelectionChangedEventArgs e)
    {
        TargetSelectionControl targetSelection = (TargetSelectionControl)sender!;
        Troop? source = GetEngine().StrategicMap.UnitControl.FindUnit(_sourceId);
        if (source is not null)
        {
            switch (e.Change)
            {
                case TargetSelectionChange.Deactivated:
                    targetSelection.Changed -= TargetSelection_Changed;
                    targetSelection.Deactivate();
                    break;
                case TargetSelectionChange.Selected:
                    bool valid = default;
                    ValidateTarget(targetSelection, targetSelection.Target.X, targetSelection.Target.Y, L: targetSelection.Target.MapLevel, ref valid);
                    if (valid)
                    {
                        if (TargetSelected(source, targetSelection.Target.X, targetSelection.Target.Y, L: targetSelection.Target.MapLevel))
                        {
                            targetSelection.Changed -= TargetSelection_Changed;
                            targetSelection.Deactivate();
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
            targetSelection.Changed -= TargetSelection_Changed;
            targetSelection.Deactivate();
        }
    }

    // CitySpells.pas:215
    public virtual void PlayDefaultCityEffects(Troop source, City targetCity)
    {
        bool playSound = false;
        int hexLevel = targetCity.HexLevel;
        MapLevel level = GetEngine().StrategicMap.MapContainer.GetMapLevel(hexLevel);
        int hexY = targetCity.HexY;
        int hexX = targetCity.HexX;
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, hexX, hexY, radius: 0);
        while (walk.HexNumber < targetCity.Resource.TerrainList.Count)
        {
            if (walk.X >= 0 && walk.Y >= 0 && walk.X < level.Width && walk.Y < level.Height && targetCity.Resource.TerrainList.Used[walk.HexNumber])
            {
                StrategicMap strategicMap = GetEngine().StrategicMap;
                bool condition = source.Player == strategicMap.SeatedPlayer;
                if (!condition)
                {
                    int targetCityHexLevel = targetCity.HexLevel;
                    condition = strategicMap.TerrainVisible(walk.X.TruncateToSByte(), walk.Y.TruncateToSByte(), L: targetCityHexLevel, radius: 0);
                }

                if (condition)
                {
                    // { Original passes the city layer before the radius. }
                    ImageSequenceAnimation a = new(null) { Holder = CreationHolder() };
                    a.SetImageSequence(GetEngine().GamePack.SpellControl[SpellId].CastImages.ImageSequences[0]);
                    a.FrameCounter = PresentationRandom.Draw(5);
                    a.AnimationLevel = 27;
                    int targetCityHexLevel = targetCity.HexLevel;
                    _ = GetEngine().StrategicMap.PlaceHex(a, walk.X, walk.Y, L: targetCityHexLevel);
                    StrategicMap engineStrategicMap = GetEngine().StrategicMap;
                    bool test = source.Player == engineStrategicMap.SeatedPlayer;
                    if (!test)
                    {
                        int hexLevel2 = targetCity.HexLevel;
                        test = engineStrategicMap.WatchingTerrain(walk.X.TruncateToSByte(), walk.Y.TruncateToSByte(), L: hexLevel2, radius: 0);
                    }

                    if (test)
                    {
                        playSound = true;
                    }
                }
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }

        if (playSound)
        {
            _ = GetEngine().GamePack.SpellControl[SpellId].CastSounds.Play(0);
        }
    }

    // CitySpells.pas:323
    public virtual void SetupTargetSelection(Troop source, TargetSelectionControl targetSelection)
    {
        targetSelection.Initialize(source);
        targetSelection.TargetMode |= TargetSelectionModes.ValidateDistance | TargetSelectionModes.ExternalFloater;
        string format = Format(AbilityRules.TranslateResourceString(GetEngine(), S: s_selectTargetCityForOnMapFormat), args: [SpellName]);
        targetSelection.Text.Text = format;
        targetSelection.Title = SpellName;
        targetSelection.CancelText = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.CancelText);
        GamePack gamePack = GetEngine().GamePack;
        targetSelection.SourceImage = gamePack.SpellControl[SpellId].CastImages.ImageSequences[20].GetPreviewImage();
        targetSelection.ValidTargetImage = gamePack.SpellControl[SpellId].CastImages.ImageSequences[21].GetPreviewImage();
        targetSelection.InvalidTargetImage = gamePack.SpellControl[SpellId].CastImages.ImageSequences[22].GetPreviewImage();
        MapCoordinate coordinate58 = source.GetLocation();
        int x = coordinate58.X;
        int y = coordinate58.Y;
        int l = coordinate58.MapLevel;
        targetSelection.SourceLocation = new MapCoordinate((sbyte)x, (sbyte)y, (sbyte)l);
        targetSelection.Range = 12;
        if (targetSelection.ChangedHandlerCount > 1)
        {
            // { Original rejects two existing listeners. }
            throw new InvalidOperationException("oohps");
        }

        targetSelection.Changed += TargetSelection_Changed;
        targetSelection.SetValidateTargetHandler(ValidateTarget);
    }

    // CitySpells.pas:359
    public virtual bool TargetSelected(Troop source, int X, int Y, int L)
    {
        bool result = false;
        if (!GetEngine().StrategicMap.Players.GetPlayers(source.Player).GetBusy())
        {
            bool accepted = false;
            // The initialize step below sets it when the spell accepts the target, and the hand off reads it only then.
            TokenControl eventControl = null!;
            CityTargetSpellTokenEvent eventValue = RefCountedInitialization.Run(
                CreateTokenEvent,
                initialize: built =>
                {
                    accepted = SetupTokenEvent(built, source, X, Y, L);
                    if (accepted)
                    {
                        eventControl = GetEngine().StrategicMap.TokenManager.GetTokenControl(source.Player);
                    }
                });
            RefCountedInitialization.HandOffAndRelease(eventValue, handOff: () =>
            {
                if (accepted)
                {
                    eventControl.AddEvent(eventValue);
                    result = true;
                }
                else
                {
                    result = false;
                }
            });
        }
        else
        {
            return false;
        }

        return result;
    }

    // CitySpells.pas:248
    public virtual bool ValidTargetCity(Troop source, City targetCity)
    {
        bool result = (CityTargetMode.Contains(CityTargetModes.Own) && targetCity.Player == source.Player) || (CityTargetMode.Contains(CityTargetModes.Enemy) && targetCity.Player != source.Player);
        result = result && (!targetCity.GetRazed() || CityTargetMode.Contains(CityTargetModes.Razed));
        if (result && CityTargetMode.Contains(CityTargetModes.SkipSource))
        {
            MapCoordinate coordinate59 = source.GetLocation();
            int x = coordinate59.X;
            int y = coordinate59.Y;
            int l = coordinate59.MapLevel;
            City? found = GetEngine().StrategicMap.MapContainer.GetField(x, y, l).FindNoneTransparentHexSprite<City>();
            return targetCity != found;
        }

        return result;
    }

    // CitySpells.pas:346
    public virtual CityTargetSpellTokenEvent CreateTokenEvent()
        => RefCountedInitialization.Run(
            () => new CityTargetSpellTokenEvent(null),
            initialize: built => built.Holder = CreationHolder());

    // CityTargetSpell.CreateTokenEvent constructs CityTargetSpellTokenEvent.
    public sealed override bool ExecuteTokenEvent(SpellTokenEvent eventValue, Troop source, int executeCount)
        => ExecuteTokenEvent((CityTargetSpellTokenEvent)eventValue, source: source, executeCount: executeCount);

    protected virtual bool ExecuteTokenEvent(CityTargetSpellTokenEvent eventValue, Troop source, int executeCount) => false;

    // CitySpells.pas:351
    public virtual bool SetupTokenEvent(CityTargetSpellTokenEvent eventValue, Troop source, int X, int Y, int L)
    {
        eventValue.Initialize(SpellId, playerIndex: PlayerId.FromOriginal((byte)PlayerIdExtensions.ToOriginal(source.Player)), sourceId: source.UnitId, mana: BaseManaCost);
        eventValue.SetLocation(X.TruncateToSByte(), Y.TruncateToSByte(), L.TruncateToSByte());
        eventValue.TargetPlayer = eventValue.GetSelectedCity().Player;
        return true;
    }

    // CitySpells.pas:262
    public void ValidateTarget(TargetSelectionControl targetSelection, sbyte X, sbyte Y, sbyte L, ref bool valid)
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        MapLevel level = strategicMap.MapContainer.GetMapLevel(L);
        Troop? source = strategicMap.UnitControl.FindUnit(_sourceId);
        if (source is not null && X >= 0 && Y >= 0 && X < level.Width && Y < level.Height)
        {
            MapField field = level.GetField(X, Y);
            valid = !strategicMap.ExplorationEnabled || field.GetExplored(source.Player);
            if (valid)
            {
                City? targetCity = field.FindNoneTransparentHexSprite<City>();
                valid = targetCity is not null && ValidTargetCity(source, targetCity);
            }
        }
        else
        {
            valid = false;
        }
    }

    private static readonly string s_selectTargetCityForOnMapFormat = "Select target city for %s on map.";
}
