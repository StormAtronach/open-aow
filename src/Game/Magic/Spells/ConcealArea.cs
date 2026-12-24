// Translated from GlobalSpells.pas.
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Events;
using Aow.Game.Magic.Abilities;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Rtl;

namespace Aow.Game.Magic.Spells;

// inherited name, spell ID, mana, sphere, level, type
public class ConcealArea : Spell
{
    // GlobalSpells.pas:286
    public ConcealArea(CustomNode? owner, EngineObject holder) : base(owner, holder: holder, spellId: SpellId.ConcealArea)
    {
        SpellName = AbilityRules.TranslateResourceString(GetEngine(), S: s_concealAreaText);
        SpellType = SpellType.Global;
        BaseManaCost = 5;
        SpellLevel = 1;
        MagicSphere = MagicSphere.Earth;
    }

    // GlobalSpells.pas:302
    public override bool ExecuteTokenEvent(SpellTokenEvent eventValue, Troop source, int executeCount)
    {
        _ = base.ExecuteTokenEvent(eventValue, source, executeCount);
        CastingDone(source, mana: eventValue.EventMana);
        MapCoordinate location = source.GetLocation();
        int x = location.X;
        int y = location.Y;
        int mapLevel = location.MapLevel;
        if (source.Player == GetEngine().StrategicMap.SeatedPlayer)
        {
            ConcealAreaHexSprite conceal = new(null) { Holder = CreationHolder() };
            conceal.StartAnimation(x, y, layer: mapLevel, radius: 14);
        }

        for (int playerNumber = 1, last = GetEngine().StrategicMap.Players.Count - 1; playerNumber <= last; playerNumber++)
        {
            StrategicMap strategicMap = GetEngine().StrategicMap;
            MapLevel level = strategicMap.MapContainer.MapLevels[mapLevel];
            LocationTextEventLog? log;
            if (strategicMap.Players.GetDiplomaticRelation(source.Player, otherPlayer: PlayerId.FromOriginal((sbyte)playerNumber)) == DiplomaticRelation.War && playerNumber != PlayerIdExtensions.ToOriginal(source.Player))
            {
                log = null;
                HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, x, y, radius: 0);
                while (walk.Radius <= 14)
                {
                    if (walk.X >= 0 && walk.Y >= 0 && walk.X < level.Width && walk.Y < level.Height)
                    {
                        MapField mapField = level.GetField(walk.X, walk.Y);
                        if (mapField.GetExplored(PlayerId.FromOriginal(playerNumber)) && !GetEngine().StrategicMap.VisibleForPlayer(walk.X, walk.Y, mapLevel, player: PlayerId.FromOriginal((sbyte)playerNumber)))
                        {
                            mapField.SetExplored(PlayerId.FromOriginal(playerNumber), value: false);
                            if (log is null)
                            {
                                // The initialize step below sets it.
                                EventLogbook logbook = null!;
                                log = RefCountedInitialization.Run(
                                    () => new LocationTextEventLog(null, holder: CreationHolder()),
                                    initialize: built =>
                                    {
                                        built.Location = new MapCoordinate((sbyte)walk.X, (sbyte)walk.Y, (sbyte)mapLevel);
                                        built.Player = source.Player;
                                        string concealArea = AbilityRules.TranslateResourceString(GetEngine(), S: s_concealAreaText);
                                        built.Text = DelphiFormat.Format(AbilityRules.TranslateResourceString(GetEngine(), S: GameText.CastFormat), args: [concealArea]);
                                        logbook = GetEngine().StrategicMap.Players.GetPlayers(playerNumber).EventLogbook;
                                    });
                                RefCountedInitialization.HandOffAndRelease(log, handOff: () => logbook.AddEvent(log));
                            }
                        }
                    }

                    HexNumberWalkData.WalkToNextHexNumber(ref walk);
                }
            }
            else
            {
                if (GetEngine().StrategicMap.VisibleForPlayer(x, y, mapLevel, player: PlayerId.FromOriginal((sbyte)playerNumber)))
                {
                    // The initialize step below sets it.
                    EventLogbook logbook = null!;
                    log = RefCountedInitialization.Run(
                        () => new LocationTextEventLog(null, holder: CreationHolder()),
                        initialize: built =>
                        {
                            built.Location = new MapCoordinate((sbyte)x, (sbyte)y, (sbyte)mapLevel);
                            built.Player = source.Player;
                            string concealArea = AbilityRules.TranslateResourceString(GetEngine(), S: s_concealAreaText);
                            built.Text = DelphiFormat.Format(AbilityRules.TranslateResourceString(GetEngine(), S: GameText.CastFormat), args: [concealArea]);
                            logbook = GetEngine().StrategicMap.Players.GetPlayers(playerNumber).EventLogbook;
                        });
                    RefCountedInitialization.HandOffAndRelease(log, handOff: () => logbook.AddEvent(log));
                }
            }
        }

        return false;
    }

    // GlobalSpells.pas:297
    public override bool Enabled => GetEngine().StrategicMap.ExplorationEnabled;

    // GlobalSpells.pas:368
    public override bool CanActivate(Troop source, ref string messageText)
    {
        bool result = base.CanActivate(source, ref messageText);
        if (result)
        {
            bool isAtWar = false;
            StrategicMap strategicMap = GetEngine().StrategicMap;
            for (int playerNumber = 1, last = strategicMap.Players.Count - 1; playerNumber <= last; playerNumber++)
            {
                isAtWar = isAtWar || strategicMap.Players.GetPlayers(source.Player).DiplomaticRelations.GetDiplomaticRelation(PlayerId.FromOriginal((sbyte)playerNumber)) == DiplomaticRelation.War;
            }

            if (!isAtWar)
            {
                string concealArea = AbilityRules.TranslateResourceString(GetEngine(), S: s_concealAreaText);
                messageText = DelphiFormat.Format(AbilityRules.TranslateResourceString(GetEngine(), S: s_warRelationIsRequiredFormat), args: [concealArea]);
                return false;
            }
        }

        return result;
    }

    // GlobalSpells.pas:388
    public override bool Activate(Troop source)
    {
        string reason = "";
        _ = base.Activate(source);
        if (CanActivate(source, messageText: ref reason) && !GetEngine().StrategicMap.Players.GetPlayers(source.Player).GetBusy())
        {
            // The initialize step below sets it.
            TokenControl tokenControl = null!;
            SpellTokenEvent tokenEvent = RefCountedInitialization.Run(
                () => new SpellTokenEvent(null),
                initialize: built =>
                {
                    built.Holder = CreationHolder();
                    built.Initialize(SpellId, playerIndex: PlayerId.FromOriginal((byte)PlayerIdExtensions.ToOriginal(source.Player)), sourceId: source.UnitId, mana: GetCastingManaWithOriginalSlip());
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

    private static readonly string s_warRelationIsRequiredFormat = "A state of WAR is required for %s";
    private static readonly string s_concealAreaText = "Conceal Area";
}
