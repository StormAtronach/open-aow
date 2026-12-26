// Translated from AoWE.pas.

using System.Diagnostics.CodeAnalysis;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.AI;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Draw.Animations;
using Aow.Game.Events;
using Aow.Game.Host;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Game.World.Structures;
using Aow.Game.World.Terrain;
using Aow.Rtl;
using Aow.Rtl.Host;
using static Aow.Rtl.DelphiAssert;

namespace Aow.Game.Draw;

// Army. UnitIndex. UnitYOffset. MoveSteps
public partial class ArmyHexSprite : UnitHexSprite, IFieldOwner, INegotiationParty, IAITarget, IFireTarget, IStormTarget, IScannerIconSource, IBattleFieldInfoSource, IFieldViewer, IPlayerListObserver
{

    public new const int ClassId = 131_607;

    // Created with the sprite. Null after Dispose, for which a reader asks ArmyOrNull.
    [AllowNull]
    public Army Army { get; private set; }
    public Army? ArmyOrNull => Army;

    private byte _unitIndex;
    private int _unitYOffset;

    public int MoveSteps { get; private set; }

    // Army.PAS:2654
    public override void Dispose()
    {
        Army.SetUpdateHandler(null);
        TeardownSequence teardown = new();
        teardown.Step("army sprite", step: base.Dispose);
        teardown.Step("army", step: () => ArmyOrNull?.Dispose());
        Army = null;
        teardown.Finish();
    }

    // Army.PAS:3054
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        persister.Object("Army", objectValue: Army);
    }

    // Army.PAS:2648
    public ArmyHexSprite(CustomNode? owner) : base(owner) => Army = new Army(null) { Holder = CreationHolder() };

    // Army.PAS:2684
    public override void Clear()
    {
        base.Clear();
        Army.Clear();
    }

    // Army.PAS:3414. Base handling, then the army, then this class (inherited, FArmy.MsgProc,
    // UpdateFlagID). No ancestor handles a family notice, so the army comes before the whole after
    // step (EngineNoticeTests pins that).
    protected internal override void ForEachForward(EngineNotice notice, Action<EngineObject> visit, Action runAfterChildren)
    {
        if (ArmyOrNull is not null)
        {
            visit(Army);
        }

        base.ForEachForward(notice, visit: visit, runAfterChildren: runAfterChildren);
    }

    // Army.PAS:3418
    public virtual void PlayersChangedAfterChildren() => UpdateFlagId();

    // Army.PAS:2740
    public override bool GetSelected() => Army.Status.Contains(ArmyStatuses.Selected);

    // Army.PAS:3060. The water test reads the stored number, as Army.PAS:3063 does, so a field with no
    // terrain (-1) fails it and ValidTerrain decides.
    public override bool CanChangeTerrain(in HexSpriteSenderInfo info) => info.HexNumber != 0 || (info.MapField.TerrainNumber == TerrainType.Water.ToOriginal() && info.SenderOrNull is not null && (((EngineObject)info.Sender).EngineClass.ClassId == FireStorm.ClassId || ((EngineObject)info.Sender).EngineClass.ClassId == FrozenWaterHexSprite.ClassId)) || Army.ValidTerrain(terrainType: info.MapField.TerrainNumber, overlayType: info.MapField.OverlayType.ToOriginal());

    // Army.PAS:3069
    public override void TerrainChanged(in HexSpriteTerrainInfo info)
    {
        base.TerrainChanged(info);
        if (info.HexNumber == 0 && Army.Status.Contains(ArmyStatuses.Activated))
        {
            using (Army.BeginUpdate())
            {
                Army.ValidateTerrain(terrainType: info.TerrainNumber, overlayType: info.OverlayType.ToOriginal());
            }
        }
    }

    // Army.PAS:2690
    public override bool PlaceOnMap()
    {
        bool result = base.PlaceOnMap();
        if (result)
        {
            using (Army.BeginUpdate())
            {
                MapField mapField = Owner;
                Army.SetMapCoordinate(mapField.HexX, mapField.HexY, mapField.HexLevel);

                Army.UpdateUnfog();
                Army.UpdateExploration();
                Owner.Visit<IArmyPresenceObserver>((observer, visit) => observer.ArmyPlaced(this, visit: visit));
            }
        }

        return result;
    }

    // Army.PAS:2707
    public override void RemoveFromMap()
    {
        MapField? field = OwnerOrNull;
        if (field is not null)
        {
            Army.TurnUnFogOff();
        }

        base.RemoveFromMap();
        if (field is not null && FindEngine()?.StrategicMapOrNull is { } strategicMap && !strategicMap.Status.Contains(HexSpriteMapStatuses.Destroying))
        {
            field.Visit<IArmyPresenceObserver>((observer, visit) => observer.ArmyRemoved(this, visit: visit));
        }
    }

    public virtual void AddScannerIcon(ScannerIconQuery query, MapFieldVisit visit)
    {
        GameEngine engine = GetEngine();
        if (visit.HexNumber == 0 && !Army.Status.Contains(ArmyStatuses.FullyConcealed) && (!engine.StrategicMap.FogEnabled || Owner.FogCount != 0))
        {
            if (Army.Player != PlayerId.Independent)
            {
                Player? player = engine.StrategicMap.Players.GetPlayers(Army.Player);
                query.Value |= player.PlayerRace + 1;
            }
            else
            {
                query.Value |= 0b1101;
            }
        }
    }

    public virtual BattleFieldStrength GetBattleFieldStrength(in BattleFieldInfo info, MapFieldVisit visit)
    {
        if (visit.HexNumber == 0)
        {
            BattleFieldInfo battleFieldInfo = info with { FriendlyStrength = 0, Strength = 0 };
            Army.ReturnBattleFieldInfo(ref battleFieldInfo);
            return new BattleFieldStrength(FriendlyStrength: battleFieldInfo.FriendlyStrength, Strength: battleFieldInfo.Strength);
        }

        return default;
    }

    public virtual bool? SeesFor(PlayerId? player, int radius, MapFieldVisit visit)
    {
        if (visit.HexNumber == 0)
        {
            PlayerId? targetPlayer = player.NormalizeOptional();
            if (PlayerIdExtensions.ToOriginal(Army.Player) == PlayerIdExtensions.ToOriginal(targetPlayer) || GetEngine().StrategicMap.Players.GetPlayers(Army.Player).DiplomaticRelations.GetDiplomaticRelation(targetPlayer) == DiplomaticRelation.Alliance)
            {
                int visibilityRange = Army.VisibilityRange();
                if (radius <= visibilityRange)
                {
                    return true;
                }
            }
        }

        return null;
    }

    public virtual bool? TrueSightFor(PlayerId? player, int radius, MapFieldVisit visit)
    {
        if (visit.HexNumber == 0)
        {
            PlayerId? targetPlayer = player.NormalizeOptional();
            if (PlayerIdExtensions.ToOriginal(Army.Player) == PlayerIdExtensions.ToOriginal(targetPlayer) || GetEngine().StrategicMap.Players.GetPlayers(Army.Player).DiplomaticRelations.GetDiplomaticRelation(targetPlayer) == DiplomaticRelation.Alliance)
            {
                int trueVisionRange = Army.TrueVisionRange();
                if (radius <= trueVisionRange)
                {
                    return true;
                }
            }
        }

        return null;
    }

    public virtual void PlayerChanged(int radius, MapFieldVisit visit)
    {
        if (visit.HexNumber == 0)
        {
            if (radius <= 8)
            {
                Army.UpdateConcealment();
            }

            bool canSee = PlayerIdExtensions.ToOriginal(Army.Player) > 0;
            if (canSee)
            {
                int visibilityRange = Army.VisibilityRange();
                canSee = radius <= visibilityRange;
            }

            if (canSee)
            {
                int trueVisionRange = Army.TrueVisionRange();
                GetEngine().StrategicMap.UpdatePlayerSeen(Army.Player, visit.Field.HexX, visit.Field.HexY, L: visit.Field.HexLevel, sightRadius: radius, radius: trueVisionRange);
            }
        }
    }

    public virtual void Burn(Fire fire, MapFieldVisit visit)
    {
        if (visit.HexNumber == 0)
        {
            Army.TriggerFireDamage();
        }
    }

    public virtual void TakeStorm(StormType storm, int distance, PlayerId? player, MapFieldVisit visit)
    {
        if (visit.HexNumber == 0 && !visit.Field.GetMagicShieldActive())
        {
            Army.IncomingStorm(storm, distance: distance, player: player.NormalizeOptional());
        }
    }

    public virtual StormDamage GetStormDamage(StormType storm, int distance, in StormDamageInfo context, MapFieldVisit visit)
    {
        if (visit.HexNumber == 0 && !visit.Field.GetMagicShieldActive())
        {
            StormDamageInfo part = context with { FriendlyValue = 0, EnemyValue = 0, FriendlyDamage = 0, EnemyDamage = 0 };
            Army.RetrieveStormDamageInfo(storm, distance: distance, info: ref part);
            return new StormDamage(
                FriendlyValue: part.FriendlyValue,
                EnemyValue: part.EnemyValue,
                FriendlyDamage: part.FriendlyDamage,
                EnemyDamage: part.EnemyDamage);
        }

        return default;
    }

    public virtual PlayerId? GetFieldPlayer(MapFieldVisit visit)
        => visit.HexNumber == 0 ? Army.Player.NormalizeOptional() : null;

    public virtual MoveAction GetMoveAction(PlayerId? player, MoveAction currentAction, MapFieldVisit visit)
        => visit.HexNumber == 0 ? Army.GetMoveAction(player.NormalizeOptional()) : currentAction;

    public virtual PlayerId? GetPlayerSeen(MapFieldVisit visit, bool seenAlways)
        => visit.HexNumber == 0
            && (seenAlways || Army.ConcealedUnits != AbilityRules.ArmySelectionMasks[Army.Units.Count])
            ? Army.Player.NormalizeOptional()
            : null;

    public virtual bool IncomingNegotiateRequest(NegotiateRequestEventLog request, MapFieldVisit visit)
            => visit.HexNumber == 0 && Army.IncomingNegotiateRequest(request);

    public virtual bool? IncomingNegotiateOffer(NegotiateTokenEvent offer, MapFieldVisit visit)
            => visit.HexNumber == 0 && Army.IncomingNegotiateOffer(offer) ? true : null;

    public virtual sbyte? GetIndependentRelation(MapFieldVisit visit)
    {
        if (visit.HexNumber == 0 && Army.Player == PlayerId.Independent)
        {
            sbyte relation = (sbyte)Army.IndependentRelation;
            return relation == -1 ? null : relation;
        }

        return null;
    }

    public virtual bool? UpdateAITarget(AITargetQuery query, MapFieldVisit visit)
    {
        if (visit.HexNumber == 0)
        {
            AITargetData data = query.Data;
            Army.UpdateAITarget(query.Info, ref data);
            query.Data = data;
            if (query.Data.Priority < 0)
            {
                return true;
            }
        }

        return null;
    }

    // Army.PAS:3114
    public override void CanMoveOn(in HexSpriteMoveOnInfo info, ref HexSpriteMoveOnResult moveResult)
    {
        if (info.HexNumber == 0)
        {
            MoveControl control = (MoveControl)info.Sender;
            if (Army.Player == control.Player)
            {
                // A move that surrounds its target is the move of an army.
                if (!(control.Mode.Contains(MoveModes.Surround) && info.MoveOverCode != 1 && Owner.HexX == control.Destination.X && Owner.HexY == control.Destination.Y && Owner.HexLevel == control.Destination.MapLevel && !Army.CanCombine(control.ArmyHexSprite!.Army, selection: control.Selection.TruncateToByte())))
                {
                    if (control.ArmyHexSprite is not null && Army.IndexOfTransporter(255) != -1 && control.ArmyHexSprite.Army.Transporter(control.Selection.TruncateToByte()) is null)
                    {
                        moveResult.Code = 4;
                        moveResult.Done = true;
                    }
                }
                else
                {
                    moveResult.Code = -1;
                    moveResult.Done = true;
                }
            }
            else
            {
                if (info.MoveOverCode != 1)
                {
                    moveResult.Code = -1;
                    moveResult.Done = true;
                }
            }
        }
    }

    // Army.PAS:3080
    public override int CanMoveOver(in HexSpriteSenderInfo info)
    {
        return info.HexNumber == 0
            ? !((MoveControl)info.Sender).Mode.Contains(MoveModes.AI) && (FogEnabled || Army.Status.Contains(ArmyStatuses.FullyConcealed) || ((MoveControl)info.Sender).Mode.Contains(MoveModes.IgnoreArmies))
            ? 1
            : ((MoveControl)info.Sender).Player == Army.Player
            ? !((MoveControl)info.Sender).Mode.Contains(MoveModes.AvoidArmies) || this == ((MoveControl)info.Sender).TransporterArmy
            ? Army.Player != PlayerId.Independent ? ((MoveControl)info.Sender).Mode.Contains(MoveModes.AI) && Army.IndexOfTransporter(255) != -1
            ? 2
            : ((MoveControl)info.Sender).ArmyHexSprite is { } movingSprite && Army.CanCombine(movingSprite.Army, selection: ((MoveControl)info.Sender).Selection.TruncateToByte())
                            ? 1
                            : 2
            : 2
            : 0
            : GetEngine().StrategicMap.Players.GetDiplomaticRelation(((MoveControl)info.Sender).Player, otherPlayer: Army.Player) == DiplomaticRelation.Alliance
                    ? info.MapField.OverlayType != OverlayType.Structure || info.MapField.FindNoneTransparentHexSprite(typeof(PlayerStructure)) is null ? 2 : 0
                    : 0
            : 1;
    }

    // Army.PAS:3030
    public override void Activate()
    {
        base.Activate();
        int hexLevel = HexLevel;
        int hexY = HexY;
        int hexX = HexX;
        Army.SetMapCoordinate(hexX, hexY, hexLevel);
        // An army whose unit fails is on the map all the same, and its later changes reach the sprite
        // (deviations.md section 260).
        TeardownSequence activation = new();
        activation.Step("activate the army", step: Army.Activate);
        activation.Step("show the army", step: ShowActivatedArmy);
        activation.Finish();
    }

    private void ShowActivatedArmy()
    {
        Army.SetUpdateHandler(ArmyUpdated);
        GameEngine engine = GetEngine();
        if (this == Owner.GetArmyHexSprite())
        {
            if (Army.Units.Count != 0)
            {
                UpdateUnitGraphicsResource();
            }
            else
            {
                if (!engine.StrategicMap.Status.Contains(HexSpriteMapStatuses.Editting))
                {
                    Dispose();
                    return;
                }
            }
        }
        else if (Army.Units.Count != 0 && !GateSwitches.EmulateOriginalBugs && FindEngine()?.StrategicMapOrNull is { Day: not 0 } map && !map.Status.Contains(HexSpriteMapStatuses.Editting))
        {
            // A save of an older version can hold two armies on a hex. The original drops this one with its
            // units. The map gives it a hex of its own after the load (StrategicMap.SeparateArmies).
            UpdateUnitGraphicsResource();
        }
        else
        {
            Dispose();
        }
    }

    // Army.PAS:3048
    public override void Deactivate()
    {
        base.Deactivate();
        Army.Deactivate();
    }

    // Army.PAS:3135
    public override void UpdateMapField(in HexSpriteMapFieldInfo info)
    {
        if (info.HexNumber == 0)
        {
            info.MapField.FieldFlags = info.MapField.FieldFlags | MapField.MoveOverFlag | MapField.ViewerFlag | MapField.PlayerChangeListenerFlag | MapField.MoveOnFlag | MapField.OwnerFlag | MapField.BattleFieldInfoFlag | MapField.AITargetFlag;
        }
    }

    // Army.PAS:2734
    public override bool CanSelect(int pixelX, int pixelY) => !FogEnabled && GetEngine().StrategicMap.SeatedPlayer is not null && !Army.Status.Contains(ArmyStatuses.FullyConcealed) && base.CanSelect(pixelX, pixelY);

    // Army.PAS:2721
    public override void Select()
    {
        Army.Select();
        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (this != strategicMap.SelectedArmy.ArmyHexSprite)
        {
            strategicMap.SelectedArmy.SetArmyHexSprite(this);
        }
    }

    // Army.PAS:2727
    public override void Unselect()
    {
        base.Unselect();
        Army.Unselect();
        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (this == strategicMap.SelectedArmy.ArmyHexSprite)
        {
            strategicMap.SelectedArmy.SetArmyHexSprite(null);
        }
    }

    // Army.PAS:2679
    public override string EditName() => AbilityRules.TranslateResourceString(GetEngine(), S: s_armyText);

    // Army.PAS:3140
    public override bool MoveTo(MapField field, int moveCost)
    {
        using (Army.BeginUpdate())
        {
            MapField? oldField = OwnerOrNull;
            oldField?.Visit<IArmyPresenceObserver>((observer, visit) => observer.ArmyMoving(this, destination: field, visit: visit));

            _ = base.MoveTo(field, moveCost);
            GameEngine engine = GetEngine();
            if (oldField is not null && (field.HexLevel != oldField.HexLevel || !ConnectingHex(oldField.HexX, oldField.HexY, field.HexX, field.HexY)))
            {
                engine.StrategicMap.NotifyPlayerChanged(oldField.HexX, oldField.HexY, L: oldField.HexLevel);
                engine.StrategicMap.NotifyPlayerChanged(field.HexX, field.HexY, L: field.HexLevel);
            }
            else
            {
                engine.StrategicMap.NotifyPlayerChanged(field.HexX, field.HexY, L: field.HexLevel, radius: 13);
            }

            Army.Validate();
            Army.MovedTo(oldField, field, maxCost: moveCost);
            field.Visit<IArmyPresenceObserver>((observer, visit) => observer.ArmyArrived(this, visit: visit));
            if (PlayerIdExtensions.ToOriginal(Army.Player) > 0)
            {
                int visibilityRange = Army.VisibilityRange();
                int trueVisionRange = Army.TrueVisionRange();
                engine.StrategicMap.UpdatePlayerSeen(Army.Player, field.HexX, field.HexY, L: field.HexLevel, sightRadius: visibilityRange, radius: trueVisionRange);
            }

            return true;
        }
    }

    // Army.PAS:3187
    public override bool PlaceHex(MapContainer map, int hexX, int hexY, int hexLevel)
    {
        if (Army.CanPlace(hexX, hexY, mapLevel: hexLevel))
        {
            MapField field = map.GetField(hexX, hexY, hexLevel);
            EngineObject? armySprite = field.FindOwnedChild(ClassId);
            return (armySprite is null || EditMode) && base.PlaceHex(map, hexX, hexY, hexLevel);
        }
        else
        {
            return false;
        }
    }

    // Army.PAS:2760
    public override void UpdateFlagId()
    {
        if (PlayerIdExtensions.ToOriginal(Army.Player) > 0)
        {
            FlagId = (byte)GetEngine().StrategicMap.Players.GetPlayers(Army.Player).PlayerRace;
            return;
        }

        FlagId = 32;
    }

    // Army.PAS:3517
    public override int MoveFirst(int direction, bool instant)
    {
        sbyte[] resultCell = new sbyte[1];
        ref sbyte result = ref resultCell[0];
        result = (sbyte)base.MoveFirst(direction, instant);
        GameEngine engine = GetEngine();
        switch (engine.Registry.GetMovementSpeed())
        {
            case GameSettings.MovementSpeed.Normal:
                MoveSteps = base.GetMoveSteps().TruncateToSByte();
                break;
            case GameSettings.MovementSpeed.Fast:
                MoveSteps = base.GetMoveSteps().TruncateToSByte();
                MoveSteps = MoveSteps > 8 ? (MoveSteps - 4).TruncateToSByte() : 4;

                break;
            case GameSettings.MovementSpeed.Turbo:
                MoveSteps = 2;
                break;
            default:
                break;
        }

        StrategicMap strategicMap = engine.StrategicMap;
        if (strategicMap.FPS > 0)
        {
            if (strategicMap.FPS < 15)
            {
                MoveSteps /= 2;
            }
            else
            {
                if (strategicMap.FPS < 25)
                {
                    MoveSteps = (MoveSteps - 2).TruncateToSByte();
                }
            }

            if (MoveSteps < 2)
            {
                MoveSteps = 2;
            }
        }

        if (HexLevel > 0)
        {
            MapLevel level = Owner.Owner;
            int hexY = HexY;
            int x = default;
            int y = default;
            HexGeometry.CenterHexNumberToHex(HexX, hexY, hexNumber: direction, ref x, ref y);
            if (x >= 0 && y >= 0 && x < level.Width && y < level.Height)
            {
                if (level.GetField(x, y).TerrainNumber == TerrainType.Earth.ToOriginal())
                {
                    GamePack gamePack = engine.GamePack;
                    if (gamePack.AbilityControl[AbilityId.Tunneling].ImageSequences.GetImageSequence(0) is not null)
                    {
                        ImageSequenceAnimation animation = new(null) { Holder = CreationHolder() };
                        animation.SetImageSequence(gamePack.AbilityControl[AbilityId.Tunneling].ImageSequences.GetImageSequence(0));
                        animation.AnimationLevel = 27;
                        int deltaX = default;
                        int deltaY = default;
                        HexGeometry.HexNumberToPixel(direction, ref deltaX, ref deltaY);
                        animation.SetPixelXOffset(deltaX / 2);
                        animation.SetPixelYOffset(deltaY / 2);
                        int hexLevel = HexLevel;
                        int hexY2 = HexY;
                        int hexX = HexX;
                        _ = strategicMap.PlaceHex(animation, hexX, hexY2, L: hexLevel);
                    }
                }
            }
        }

        return result;
    }

    // Army.PAS:3555
    public override int GetMoveSteps() => Moving() ? MoveSteps : base.GetMoveSteps();

    // Army.PAS:2667
    public bool FogEnabled => GetEngine().StrategicMap.FogEnabled && Owner.FogCount == 0;

    // Army.PAS:2673
    public bool VisibleForSeatedPlayer() => (!GetEngine().StrategicMap.FogEnabled || Owner.FogCount != 0) && !Army.FullyConcealed;

    // Army.PAS:2745
    public void ArmyUpdated(object sender)
    {
        if (Army.Units.Count != 0)
        {
            Owner.Visit<IArmyPresenceObserver>((observer, visit) => observer.ArmyChanged(this, visit: visit));
            UpdateUnitGraphicsResource();
            FlagId = Army.Player != PlayerId.Independent ? (byte)GetEngine().StrategicMap.Players.GetPlayers(Army.Player).PlayerRace : (byte)32;
        }
        else
        {
            if (sender == Army)
            {
                Dispose();
            }
        }
    }

    // Army.PAS:2770
    public void UpdateUnitGraphicsResource()
    {
        int unitIndex;
        if (Army.Status.Contains(ArmyStatuses.Concealed))
        {
            unitIndex = 0;
            while (((Army.ConcealedUnits >>> unitIndex) & 1) == 1)
            {
                unitIndex += 1;
            }

            if (unitIndex >= Army.Units.Count)
            {
                unitIndex = 0;
            }
        }
        else
        {
            unitIndex = 0;
        }

        _unitIndex = (byte)unitIndex;
        SetUnitGraphicsResourceIndex(Army.Units.GetUnit(unitIndex).UnitGraphicsResourceIndex);
        _unitYOffset = Army.Units.GetUnit(unitIndex).GetMoveTypes().Contains(MoveTypes.Flying) ? -8 : 0;

        Assert(UnitGraphicsResourceOrNull is not null, message: "", file: "Army.PAS", line: 3027);
    }

    // The base takes a sprite whose activation fails out of play, and the units of an army are lost with it. The
    // army stays, and the log has the failure (deviations.md section 260).
    public override bool MainPlace(MapContainer map, int pixelX, int pixelY, int hexLevel)
    {
        if (GateSwitches.EmulateOriginalBugs)
        {
            return base.MainPlace(map, pixelX, pixelY, hexLevel);
        }

        bool result = Place(map, pixelX, pixelY, hexLevel);
        if (result)
        {
            try
            {
                Activate();
            }
            catch (Exception error)
            {
                HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
                result = ArmyOrNull is not null && OwnerOrNull is not null;
            }
        }

        return result;
    }

    /// <summary>
    /// Ends an army that got a part of the units of <paramref name="army"/> and failed before it was ready. The units
    /// go back (deviations.md section 260). It runs while the failure is on its way, so its own failures are only logged.
    /// </summary>
    internal void GiveUnitsBack(Army army)
    {
        TeardownSequence giveBack = new();
        foreach (Troop troop in Army.Units.ToList())
        {
            giveBack.Step("give a unit back", step: () => army.TakeBack(troop));
        }

        giveBack.Step("drop the empty army", step: () =>
        {
            if (ArmyOrNull is { Units.Count: 0 })
            {
                Dispose();
            }
        });
        try
        {
            giveBack.Finish();
        }
        catch (Exception error)
        {
            HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
        }
    }

    // Army.PAS:3200
    public bool PlacePrivate(MapContainer map, int hexX, int hexY, int hexLevel)
    {
        bool result = base.PlaceHex(map, hexX, hexY, hexLevel);
        if (result)
        {
            Activate();
        }

        return result;
    }

    // Army.PAS:3252
    public void ShowEnchantments(int x, int y, in LockedSurface lockedSurface)
    {
        UnitShowInfo info = default;
        if (Army.Units.Count > _unitIndex)
        {
            info.Overlays = UnitOverlayModes.None;
            info.Animation = UnitAnimation.None;
            info.Frame = GetEngine().StrategicMap.Frame + ((x + y + y) >>> 4);
            info.Looped = true;
            _ = Army.Units.GetUnit(_unitIndex).Show(x - 16, y - 20, lockedSurface, info);
        }
    }

    // Fire, poison and holy or unholy ground hurt an army that steps on them and is not immune.
    public bool IsEndangeredOn(MapField field) => field.Ask<IFieldHazard, bool>((hazard, visit) => hazard.Endangers(this, visit: visit)) is not null;

    // Army.PAS:3490
    public bool Place(int x, int y, int mapLevel, ArmyPlaceModes mode)
    {
        bool result = false;
        MapLevel level = GetEngine().StrategicMap.MapContainer.GetMapLevel(mapLevel);
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, x, y, radius: 0);
        while (!result && (walk.Radius == 0 || mode.Contains(ArmyPlaceModes.ScanArea)) && walk.Radius < 30)
        {
            if (walk.X >= 0 && walk.Y >= 0 && walk.X < level.Width && walk.Y < level.Height)
            {
                MapField field = level.GetField(walk.X, walk.Y);
                if (field.FindOwnedChild(ClassId) is null)
                {
                    int playerNumber = PlayerIdExtensions.ToOriginal(field.GetPlayer());
                    if (playerNumber == -1 || (playerNumber == PlayerIdExtensions.ToOriginal(Army.Player) && mode.Contains(ArmyPlaceModes.EnableOwnPlayerLocation)))
                    {
                        if (!IsEndangeredOn(field))
                        {
                            if (Army.CanPlace(walk.X.TruncateToSByte(), walk.Y.TruncateToSByte(), mapLevel: mapLevel))
                            {
                                _ = MoveTo(field, moveCost: 0);
                                result = true;
                            }
                        }
                    }
                }
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }

        return result;
    }

    private static readonly string s_armyText = "Army";

    private static bool ConnectingHex(int x, int y, int otherX, int otherY)
    {
        return x == otherX
            ? y == otherY + 1 || y == otherY - 1
            : (x == otherX - 1 || x == otherX + 1) && (!((x & 1) != 0) ? y == otherY || y == otherY + 1 : y == otherY || y == otherY - 1);
    }

    internal static ArmyCombatMoveTokenEvent? CreateArmyCombatMoveTokenEvent(ArmyHexSprite armySprite, int selection, MovePath path, ArmyMoveModes mode)
        => SetupArmyMoveTokenEvent(
            RefCountedInitialization.Run(
                () => new ArmyCombatMoveTokenEvent(null),
                initialize: built => built.Holder = armySprite),
            armySprite: armySprite,
            selection: selection,
            path: path,
            mode: mode);

    // Null when the army has no step to make.
    private static T? SetupArmyMoveTokenEvent<T>(T move, ArmyHexSprite armySprite, int selection, MovePath path, ArmyMoveModes mode)
        where T : MoveArmyTokenEvent
    {
        bool ready = false;
        _ = RefCountedInitialization.Run(
            move,
            initialize: () => ready = move.Setup(armySprite, selection: selection, path: path, mode: mode));
        if (ready)
        {
            return move;
        }

        _ = move.Release();
        return null;
    }

    internal static MoveArmyTokenEvent? CreateArmyMoveTokenEvent(ArmyHexSprite armySprite, int selection, MovePath path, MoveAction action, ArmyMoveModes mode)
    {
        MoveArmyTokenEvent move;
        switch (action)
        {
            case MoveAction.Normal:
                move = RefCountedInitialization.Run(
                    () => new ArmyDefaultMoveTokenEvent(null),
                    initialize: built => built.Holder = armySprite);
                break;
            case MoveAction.Combine:
                move = RefCountedInitialization.Run(
                    () => new ArmyCombineMoveTokenEvent(null),
                    initialize: built => built.Holder = armySprite);
                break;
            case MoveAction.Attack:
                return CreateArmyCombatMoveTokenEvent(armySprite, selection: selection, path: path, mode: mode);
            case MoveAction.Negotiate:
                move = RefCountedInitialization.Run(
                    () => new ArmyNegotiateMoveTokenEvent(null),
                    initialize: built => built.Holder = armySprite);
                break;
            default:
                return null;
        }

        return SetupArmyMoveTokenEvent(move, armySprite: armySprite, selection: selection, path: path, mode: mode);
    }

    internal static bool MoveArmy(ArmyHexSprite armySprite, int selection, MovePath path, ArmyMoveModes mode, bool force)
    {
        bool moved = false;
        if (force || !armySprite.GetEngine().StrategicMap.Players.GetPlayers(armySprite.Army.Player).GetBusy())
        {
            if (path.Count > 1)
            {
                int position = path.MovePointsToPosition(armySprite.Army.MovePoints(selection));
                MoveAction action;
                if (position == 0)
                {
                    PathStep stepForLevel = path[position];
                    PathStep stepForY = path[position];
                    PathStep stepForX = path[position];
                    action = armySprite.GetEngine().StrategicMap.MapContainer.GetField(stepForX.Location.X, stepForY.Location.Y, stepForLevel.Location.MapLevel).GetMoveAction(armySprite.Army.Player);
                }
                else
                {
                    action = MoveAction.Normal;
                }

                // A human attack into fog becomes a plain move. A CPU attack stays an attack. A driven
                // human keeps the attack, the same action a CPU seat issues.
                bool isHiddenAttack = action == MoveAction.Attack && !HeadlessHooks.HandSeatToAI(armySprite.GetEngine().StrategicMap.Players.GetPlayers(armySprite.Army.Player).PlayerType);
                if (isHiddenAttack)
                {
                    PathStep stepForLevel = path[0];
                    PathStep stepForY = path[0];
                    PathStep stepForX = path[0];
                    isHiddenAttack = !armySprite.GetEngine().StrategicMap.VisibleForPlayer(stepForX.Location.X, stepForY.Location.Y, stepForLevel.Location.MapLevel, armySprite.Army.Player);
                }

                if (isHiddenAttack)
                {
                    action = MoveAction.Normal;
                }

                MoveArmyTokenEvent? move = CreateArmyMoveTokenEvent(armySprite, selection, path, action, mode);
                if (move is not null)
                {
                    RefCountedInitialization.HandOffAndRelease(move, handOff: () => armySprite.GetEngine().StrategicMap.TokenManager.GetTokenControl(armySprite.Army.Player).AddEvent(move));
                    moved = true;
                }
            }
        }

        return moved;
    }

    internal static bool MoveArmy(ArmyHexSprite armySprite, int selection, MovePath path) => MoveArmy(armySprite, selection, path, mode: ArmyMoveModes.SelectEndLocation, force: false);

    internal static bool MoveArmyMapCoordinate(ArmyHexSprite armySprite, int selection, int x, int y, int mapLevel, bool force)
    {
        MoveControlSettings settings = RefCountedInitialization.Run(
            () => new MoveControlSettings(null),
            initialize: built =>
            {
                built.Holder = armySprite;
                int hexLevel = armySprite.HexLevel;
                int hexY = armySprite.HexY;
                built.SetSourcePosition(armySprite.HexX, hexY, hexLevel);
                built.Player = armySprite.Army.Player;
                built.ArmyHexSprite = armySprite;
                built.Selection = selection;
                built.SetDestinationPosition(x, y, mapLevel);
                _ = built.MovePointTable;
                MovePointTable movePointTable = armySprite.Army.CreateMovePointTable(selection);
                built.MovePointTable = movePointTable;
                built.GetEngine().StrategicMap.MoveControl.ProcessMove(built);
            });
        bool result = false;
        RefCountedInitialization.HandOffAndRelease(settings, handOff: () =>
        {
            result = settings.Path.Count != 0 && MoveArmy(armySprite, selection, settings.Path, mode: ArmyMoveModes.None, force);
        });

        return result;
    }
}
