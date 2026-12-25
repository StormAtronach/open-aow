#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
// Translated from Storms.pas.
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Draw.Images;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Rtl;
namespace Aow.Game.Draw.Animations;

// player
public class Storm(CustomNode owner) : Animation(owner)
{
    public PlayerId? Player { get; private set; } = PlayerId.Independent;

    // The map whose event windows wait for this storm. Null before the start and after the end.
    private StrategicMap? _lockedMap;

    // Storms.pas:34
    public virtual StormDamageInfo GetTargetDamageInfo(PlayerId? player, int x, int y, int mapLevel, StormDamageInfo info) => throw AbstractErrorException.Create("Abstract Error");

    // Storms.pas:236
    public virtual void UpdateTargetSelection(TargetSelectionControl selection)
    {
        selection.SetShowHandler(ShowTargetSelection);
        selection.TargetMode |= TargetSelectionModes.OwnerDraw;
    }

    // Storms.pas:209
    public virtual void InitializeStorm(PlayerId? player, int x, int y, int mapLevel)
    {
        Player = player;
        AnimationLevel = 28;
        StrategicMap map = GetEngine().StrategicMap;
        map.LockExecuteEventLog();
        _lockedMap = map;
        map.MapDestroying += EndWithMap;
    }

    // Storms.pas:216
    public virtual bool UpdateStorm() => false;

    // Storms.pas:221
    // The lock goes back once. A closing map opens no window any more (deviations.md section 180).
    public virtual void FinalizeStorm()
    {
        if (_lockedMap is not { } map)
        {
            return;
        }

        _lockedMap = null;
        map.MapDestroying -= EndWithMap;
        if (!map.Status.Contains(HexSpriteMapStatuses.Destroying))
        {
            map.UnlockExecuteEventLog();
        }
    }

    // A storm whose event fails and a storm on a closing map end here, before their last frame.
    public override void Dispose()
    {
        try
        {
            if (_lockedMap is not null)
            {
                TeardownSequence.RunRelease(name: "storm", release: FinalizeStorm);
            }
        }
        finally
        {
            base.Dispose();
        }
    }

    private void EndWithMap(object? sender, EventArgs e) => Dispose();

    // Storms.pas:226
    public void ShowTargetSelection(TargetSelectionControl selection, int hexNumber, int x, int y, in LockedSurface lockedSurface)
    {
        hexNumber = HexGeometry.HexNumberToRadius(hexNumber);
        int intensity = (Math.Abs(((GetEngine().StrategicMap.Frame + hexNumber) % 9) - 4) * 20) + 20;
        BlendTable lookupTable = GraphicsState.IntensityBlendTable.GetLookupTables(intensity);
        ImageDraw.Required(selection.ImageLibrary, index: 0).ShowBlended(x - 8, y, lockedSurface, table: lookupTable);
    }

    // Storms.pas:242
    public bool GetBestTarget(PlayerId? player, int x, int y, int mapLevel, int range, out MapCoordinate target, out StormDamageInfo info)
    {
        GameEngine engine = GetEngine()!;
        MapLevel level = engine.StrategicMap.MapContainer.MapLevels[mapLevel];
        target = MapCoordinate.None;
        bool result = false;
        info = default;
        StormDamageInfo candidate = default;
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, x, y, radius: 0);
        while (walk.Radius <= range)
        {
            if (walk.X >= 0 && walk.Y >= 0 && walk.X < level.Width && walk.Y < level.Height)
            {
                ArmyHexSprite armyHexSprite = level.Field[walk.X, walk.Y].GetArmyHexSprite();
                if (armyHexSprite is not null && armyHexSprite.Army.Player != PlayerId.Independent && AbilityRules.ValidAttackRelation(player, independentRelation: 0, targetPlayer: armyHexSprite.Army.Player, targetRace: 0, engine: engine))
                {
                    candidate = GetTargetDamageInfo(player, walk.X.TruncateToSByte(), walk.Y.TruncateToSByte(), mapLevel: mapLevel.TruncateToSByte(), info: candidate);
                    if (info.EnemyDamage - info.FriendlyDamage < candidate.EnemyDamage - candidate.FriendlyDamage)
                    {
                        info = candidate;
                        target = new MapCoordinate((sbyte)walk.X, (sbyte)walk.Y, (sbyte)mapLevel);
                        result = true;
                    }
                }
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }

        return result;
    }

    // Storms.pas:39
    public virtual string Name() => throw AbstractErrorException.Create("Abstract Error");

}
