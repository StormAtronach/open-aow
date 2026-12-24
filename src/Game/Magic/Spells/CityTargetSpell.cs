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
        Troop? source = GetEngine().StrategicMap.UnitControl.FindUnitInPlay(_sourceId);
        if (source is not null)
        {
            switch (e.Change)
            {
                case TargetSelectionChange.Deactivated:
                    targetSelection.Changed -= TargetSelection_Changed;
                    targetSelection.Deactivate();
                    break;
                case TargetSelectionChange.Selected:
                    bool isValid = default;
                    ValidateTarget(targetSelection, checked((sbyte)targetSelection.Target.X), checked((sbyte)targetSelection.Target.Y), mapLevel: checked((sbyte)targetSelection.Target.MapLevel), ref isValid);
                    if (isValid)
                    {
                        if (TargetSelected(source, checked((sbyte)targetSelection.Target.X), checked((sbyte)targetSelection.Target.Y), mapLevel: checked((sbyte)targetSelection.Target.MapLevel)))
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
                bool isVisible = source.Player == strategicMap.SeatedPlayer;
                if (!isVisible)
                {
                    int targetCityHexLevel = targetCity.HexLevel;
                    isVisible = strategicMap.TerrainVisible(walk.X.TruncateToSByte(), walk.Y.TruncateToSByte(), L: targetCityHexLevel, radius: 0);
                }

                if (isVisible)
                {
                    // { Original passes the city layer before the radius. }
                    ImageSequenceAnimation animation = new(null) { Holder = CreationHolder() };
                    animation.SetImageSequence(GetEngine().GamePack.SpellControl[SpellId].CastImages.ImageSequences[0]);
                    animation.FrameCounter = PresentationRandom.Draw(5);
                    animation.AnimationLevel = 27;
                    int targetCityHexLevel = targetCity.HexLevel;
                    _ = GetEngine().StrategicMap.PlaceHex(animation, walk.X, walk.Y, L: targetCityHexLevel);
                    StrategicMap engineStrategicMap = GetEngine().StrategicMap;
                    bool isWatched = source.Player == engineStrategicMap.SeatedPlayer;
                    if (!isWatched)
                    {
                        int hexLevel2 = targetCity.HexLevel;
                        isWatched = engineStrategicMap.WatchingTerrain(walk.X.TruncateToSByte(), walk.Y.TruncateToSByte(), L: hexLevel2, radius: 0);
                    }

                    if (isWatched)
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
        MapCoordinate location = source.GetLocation();
        int x = location.X;
        int y = location.Y;
        int mapLevel = location.MapLevel;
        targetSelection.SourceLocation = new MapCoordinate((sbyte)x, (sbyte)y, (sbyte)mapLevel);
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
    public virtual bool TargetSelected(Troop source, int x, int y, int mapLevel)
    {
        bool result = false;
        if (!GetEngine().StrategicMap.Players.GetPlayers(source.Player).GetBusy())
        {
            bool isAccepted = false;
            // The initialize step below sets it when the spell accepts the target, and the hand off reads it only then.
            TokenControl tokenControl = null!;
            CityTargetSpellTokenEvent tokenEvent = RefCountedInitialization.Run(
                CreateTokenEvent,
                initialize: built =>
                {
                    isAccepted = SetupTokenEvent(built, source, x, y, mapLevel);
                    if (isAccepted)
                    {
                        tokenControl = GetEngine().StrategicMap.TokenManager.GetTokenControl(source.Player);
                    }
                });
            RefCountedInitialization.HandOffAndRelease(tokenEvent, handOff: () =>
            {
                if (isAccepted)
                {
                    tokenControl.AddEvent(tokenEvent);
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
            MapCoordinate location = source.GetLocation();
            int x = location.X;
            int y = location.Y;
            int mapLevel = location.MapLevel;
            City? found = GetEngine().StrategicMap.MapContainer.GetField(x, y, mapLevel).FindNoneTransparentHexSprite<City>();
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

    protected virtual bool ExecuteTokenEvent(CityTargetSpellTokenEvent tokenEvent, Troop source, int executeCount) => false;

    // CitySpells.pas:351
    public virtual bool SetupTokenEvent(CityTargetSpellTokenEvent tokenEvent, Troop source, int x, int y, int mapLevel)
    {
        tokenEvent.Initialize(SpellId, playerIndex: PlayerId.FromOriginal((byte)PlayerIdExtensions.ToOriginal(source.Player)), sourceId: source.UnitId, mana: GetCastingManaWithOriginalSlip());
        tokenEvent.SetLocation(x.TruncateToSByte(), y.TruncateToSByte(), mapLevel.TruncateToSByte());
        tokenEvent.TargetPlayer = tokenEvent.GetSelectedCity().Player;
        return true;
    }

    // CitySpells.pas:262
    public void ValidateTarget(TargetSelectionControl targetSelection, sbyte x, sbyte y, sbyte mapLevel, ref bool isValid)
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        MapLevel level = strategicMap.MapContainer.GetMapLevel(mapLevel);
        Troop? source = strategicMap.UnitControl.FindUnitInPlay(_sourceId);
        if (source is not null && x >= 0 && y >= 0 && x < level.Width && y < level.Height)
        {
            MapField field = level.GetField(x, y);
            isValid = !strategicMap.ExplorationEnabled || field.GetExplored(source.Player);
            if (isValid)
            {
                City? targetCity = field.FindNoneTransparentHexSprite<City>();
                isValid = targetCity is not null && ValidTargetCity(source, targetCity);
            }
        }
        else
        {
            isValid = false;
        }
    }

    private static readonly string s_selectTargetCityForOnMapFormat = "Select target city for %s on map.";
}
