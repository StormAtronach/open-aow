#nullable disable warnings
// Translated from GlobalTargetSpells.pas.
using Aow.Engine.Collections;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;

using Aow.Game.Magic;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;

using Aow.Game.Session;

using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Rtl;
using static Aow.Rtl.DelphiRandom;

namespace Aow.Game.Draw;

// state, unfog radius, enchantment, animation frame, unexplored HNs, visibility flag
public sealed class WatcherHexSprite : SingleHexSprite
{
    // GlobalTargetSpells.pas:1220
    public new const int ClassId = 132_989;

    public int WatcherState { get; private set; }

    private int _unfogRadius;

    public WatcherEnchantment Enchantment { get; }

    private int _animationFrame;
    private readonly Int32List _unexplored;
    private bool _visibleForSeatedPlayer;

    // GlobalTargetSpells.pas:1213
    public override void Dispose()
    {
        base.Dispose();
        Enchantment.Dispose();
    }

    // GlobalTargetSpells.pas:1344
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        persister.Object("Enchantment", objectValue: Enchantment);
    }

    // GlobalTargetSpells.pas:1203
    public WatcherHexSprite(CustomNode? owner) : base(owner)
    {
        Enchantment = new WatcherEnchantment(null)
        {
            Holder = CreationHolder(),
            Watcher = this
        };
        _unexplored = [];
        _visibleForSeatedPlayer = false;
        _animationFrame = -1;
    }

    // GlobalTargetSpells.pas:1422
    public override void MessageProc(ref EngineMessage message, EngineObject? sender)
    {
        base.MessageProc(ref message, sender);
        int id = message.MessageId;
        if (id == 537_001_992)
        {
            UpdateExploration();
            UpdateUnfog();
            return;
        }

        if (id == 537_001_990)
        {
            UpdateUnfog();
            UpdateVisibleForSeatedPlayer();
        }
    }

    // GlobalTargetSpells.pas:1223
    public override int Level => 27;

    // GlobalTargetSpells.pas:1255
    public override void Show(int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
    {
        bool condition = StrategicMap.Current.ViewMapLevel == HexLevel;
        if (condition)
        {
            int hexY = HexY;
            int hexX = HexX;
            condition = StrategicMap.Current.Visible(hexX, hexY, L: HexLevel, radius: 0);
        }

        if (condition)
        {
            int hexY = HexY;
            HexGeometry.HexToPixel(HexX, hexY, out int x, out int y);
            x = x - pixelXSurface + 16;
            y = y - pixelYSurface + 16;
            GamePack.Current.SpellControl[SpellId.Watcher].CastImages?.ShowLooped(1, x, y, StrategicMap.Current.Frame, lockedSurface);

            if (_animationFrame != -1)
            {
                _animationFrame += 1;
                // The original reads the shared AoWEngine animation detail. The map engine is
                // not the global read by this routine.
                if (GetEngine().AnimationDetail == 2 && StrategicMap.Current.ViewMapLevel == HexLevel)
                {
                    int intensity = 100 - _animationFrame;
                    int hexY2 = HexY;
                    HexGeometry.HexToPixel(HexX, hexY2, out x, out y);
                    x = x - pixelXSurface - 8;
                    y -= pixelYSurface;
                    int pixelX = default;
                    int pixelY = default;
                    for (int i = _unexplored.Count - 1; i >= 0; i--)
                    {
                        HexGeometry.HexNumberToPixel(_unexplored[i], ref pixelX, ref pixelY);
                        pixelX += x;
                        pixelY += y;
                        GamePack.Current.GeneralImages[5].ShowBlended(pixelX, pixelY, lockedSurface, table: GraphicsState.AlphaBlendTable.LookupTables[intensity]);
                    }
                }

                // { Original resets the shared random generator for deterministic particles. }
                RandSeed = StrategicMap.Current.InitialRandomSeed;
                for (int i = 0; i <= 300; i++)
                {
                    int radius = Random(VisibilityRange() << 5);
                    int angle = Random(360);
                    int delay = Random(80);
                    if (_animationFrame - delay >= 0)
                    {
                        AbilityRules.PolarToCartesian(angle, radius, out int deltaX, out int deltaY);
                        _ = GamePack.Current.SpellControl[SpellId.Watcher].CastImages.Show(0, x + deltaX, y + deltaY, frame: _animationFrame - delay, lockedSurface);
                    }
                }

                if (_animationFrame == 100)
                {
                    StopAnimation();
                }
            }
        }
    }

    // GlobalTargetSpells.pas:1388
    public override bool PlaceOnMap()
    {
        bool result = base.PlaceOnMap();
        Owner.UpdateMapField();
        return result;
    }

    // GlobalTargetSpells.pas:1394
    public override void RemoveFromMap()
    {
        MapField? mapField = Owner;
        base.RemoveFromMap();
        mapField.UpdateMapField();
    }

    // GlobalTargetSpells.pas:1438
    public override void MapFieldMessageProc(ref MapFieldMessage message)
    {
        ref MapFieldMessage mapFieldMessage = ref message;
        base.MapFieldMessageProc(ref message);
        int ownerPlayer;
        if (mapFieldMessage.MessageId == 4363)
        {
            if (Activated())
            {
                ownerPlayer = PlayerIdExtensions.ToOriginal(Enchantment.PlayerIndex);
                if (ownerPlayer == mapFieldMessage.Param[1].Int || (byte)StrategicMap.Current.Players.GetPlayers(ownerPlayer << 0).DiplomaticRelations.GetDiplomaticRelation(PlayerId.FromOriginal((sbyte)(byte)mapFieldMessage.Param[1].Int)) == 2)
                {
                    int visibilityRange = VisibilityRange();
                    if (mapFieldMessage.Param[0].Int <= visibilityRange)
                    {
                        mapFieldMessage.Result = 1;
                    }
                }
            }
        }

        if (mapFieldMessage.MessageId == 4362)
        {
            if (Activated())
            {
                ownerPlayer = PlayerIdExtensions.ToOriginal(Enchantment.PlayerIndex);
                if (ownerPlayer == mapFieldMessage.Param[1].Int || (byte)StrategicMap.Current.Players.GetPlayers(ownerPlayer << 0).DiplomaticRelations.GetDiplomaticRelation(PlayerId.FromOriginal((sbyte)(byte)mapFieldMessage.Param[1].Int)) == 2)
                {
                    int visibilityRange = VisibilityRange();
                    if (mapFieldMessage.Param[0].Int <= visibilityRange)
                    {
                        mapFieldMessage.Result = 1;
                    }
                }
            }
        }

        if (mapFieldMessage.MessageId == 4365)
        {
            if (VisibilityRange() >= mapFieldMessage.Param[0].Int)
            {
                // { Param[0] is already available. }
                StrategicMap.Current.UpdatePlayerSeen(Enchantment.PlayerIndex, Owner.HexX, Owner.HexY, L: Owner.HexLevel, sightRadius: mapFieldMessage.Param[0].Int, radius: mapFieldMessage.Param[0].Int);
            }

            UpdateVisibleForSeatedPlayer();
        }
    }

    // GlobalTargetSpells.pas:1350
    public override void Activate()
    {
        base.Activate();
        WatcherState = (byte)((States)WatcherState | States.Active);
        _ = Enchantment.Activate(Enchantment.PlayerIndex);
        MapField? mapField = Owner;
        StrategicMap.Current.NotifyPlayerChanged(mapField.HexX, mapField.HexY, L: mapField.HexLevel);

        MapField? mapFieldLocal = Owner;
        int visibilityRange = VisibilityRange();
        int visibilityRange2 = VisibilityRange();
        StrategicMap.Current.UpdatePlayerSeen(Enchantment.PlayerIndex, mapFieldLocal.HexX, mapFieldLocal.HexY, L: mapFieldLocal.HexLevel, sightRadius: visibilityRange, radius: visibilityRange2);
        UpdateExploration();
        UpdateUnfog();
    }

    // GlobalTargetSpells.pas:1366
    public override void Deactivate()
    {
        base.Deactivate();
        WatcherState = (byte)((States)WatcherState & ~States.Active);
        if (Enchantment.EnchantmentStatus.Contains(GlobalEnchantmentStatuses.Activated))
        {
            _ = Enchantment.Deactivate(PlayerId.FromOriginal((byte)PlayerIdExtensions.ToOriginal(Enchantment.PlayerIndex)));
        }

        StrategicMap.Current.NotifyPlayerChanged(Owner.HexX, Owner.HexY, L: Owner.HexLevel);
        UpdateUnfog();
    }

    // GlobalTargetSpells.pas:1403
    public override void UpdateMapField(in HexSpriteMapFieldInfo info)
    {
        if (info.HexNumber == 0)
        {
            info.MapField.FieldFlags = info.MapField.FieldFlags | MapField.ViewerFlag | MapField.PlayerChangeListenerFlag;
        }
    }

    // GlobalTargetSpells.pas:1226
    public void StartAnimation(int X, int Y, int layer)
    {
        _animationFrame = 0;
        _ = StrategicMap.Current.DynamicFixedVisibleHexSprite.AddChild(this);
        _ = GamePack.Current.SpellControl[SpellId.Watcher].CastSounds.Play(0);
        _unexplored.Clear();
        if (StrategicMap.Current.ExplorationEnabled)
        {
            HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, X, Y, radius: 0);
            MapLevel level = StrategicMap.Current.MapContainer.MapLevels[layer];
            while (true)
            {
                int visibilityRange = VisibilityRange();
                if (!(walk.Radius <= visibilityRange))
                {
                    break;
                }

                if (walk.X >= 0 && walk.Y >= 0 && walk.X < level.Width && walk.Y < level.Height)
                {
                    if (!level.Field[walk.X, walk.Y].GetExplored(StrategicMap.Current.SeatedPlayer))
                    {
                        _ = _unexplored.Add(walk.HexNumber);
                    }
                }

                HexNumberWalkData.WalkToNextHexNumber(ref walk);
            }
        }
    }

    // GlobalTargetSpells.pas:1248
    public void StopAnimation()
    {
        _ = StrategicMap.Current.DynamicFixedVisibleHexSprite.RemoveChild(this);
        _animationFrame = -1;
        _unexplored.Clear();
    }

    // GlobalTargetSpells.pas:1305
    public void UpdateExploration()
    {
        if (Activated())
        {
            for (int i = 1, last = StrategicMap.Current.Players.Count - 1; i <= last; i++)
            {
                int ownerPlayer = PlayerIdExtensions.ToOriginal(Enchantment.PlayerIndex);
                if (ownerPlayer == i || (byte)StrategicMap.Current.Players.GetPlayers(ownerPlayer).DiplomaticRelations.GetDiplomaticRelation(PlayerId.FromOriginal((sbyte)(byte)i)) == 2)
                {
                    int visibilityRange = VisibilityRange();
                    int hexY = HexY;
                    int hexX = HexX;
                    _ = StrategicMap.Current.ExploreArea(hexX, hexY, HexLevel, player: PlayerId.FromOriginal((sbyte)i), range: visibilityRange);
                }
            }
        }
    }

    // GlobalTargetSpells.pas:1321
    public void UpdateUnfog()
    {
        int radius = (byte)PlayerIdExtensions.ToOriginal(StrategicMap.Current.SeatedPlayer) != 255 && (Enchantment.PlayerIndex == StrategicMap.Current.SeatedPlayer || (byte)StrategicMap.Current.Players.GetPlayers(Enchantment.PlayerIndex).DiplomaticRelations.GetDiplomaticRelation(PlayerId.FromOriginal((sbyte)(byte)PlayerIdExtensions.ToOriginal(StrategicMap.Current.SeatedPlayer))) == 2) && Activated()
            ? VisibilityRange()
            : 0;
        if (radius != _unfogRadius)
        {
            if (_unfogRadius != 0)
            {
                int hexY = HexY;
                int hexX = HexX;
                _ = StrategicMap.Current.FogArea(hexX, hexY, HexLevel, range: _unfogRadius);
            }

            _unfogRadius = radius.TruncateToByte();
            if (_unfogRadius != 0)
            {
                int hexY = HexY;
                int hexX = HexX;
                _ = StrategicMap.Current.UnFogArea(hexX, hexY, HexLevel, range: _unfogRadius);
            }
        }
    }

    // GlobalTargetSpells.pas:1376
    public int VisibilityRange()
    {
        int result = 8;
        if (HexLevel != 0 || (PlayerIdExtensions.ToOriginal(Enchantment.PlayerIndex) > 0 && StrategicMap.Current.Players.GetPlayers(Enchantment.PlayerIndex).MagicControl.EnemyEnchantments.Contains(PlayerEnchantmentTypes.WaterMastery)))
        {
            result += 1;
            return result >>> 1;
        }

        return result;
    }

    // GlobalTargetSpells.pas:1410
    public void UpdateVisibleForSeatedPlayer()
    {
        bool visible = Enchantment.VisibleForPlayer(StrategicMap.Current.SeatedPlayer);
        if (_visibleForSeatedPlayer ^ visible)
        {
            _visibleForSeatedPlayer = visible;
            StrategicMap.Current.GlobalMagicControl.TriggerChangedEvent();
        }
    }

    [Flags]
    public enum States : byte
    {
        None = 0,
        Active = 1 << 0,
    }
}
