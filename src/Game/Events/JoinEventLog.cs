// Translated from AoWE.pas.
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Rtl;

namespace Aow.Game.Events;

// { Interface declaration run owned by P5. }
// FirstUnitID, UnitIDs, Location, Selection, JoinIndex, JoinMessage, Gold, JoinMode, Text
public class JoinEventLog(CustomNode? owner, EngineObject holder) : EventLog(owner, holder: holder)
{

    public int FirstUnitId { get; set; }

    public List<int> UnitIds { get; } = [];

    /// <summary>The stored default of <see cref="UnitIds"/>, 0 from the constructor. A load keeps a different one.</summary>
    public int UnitIdsDefault { get; private set; }

    private MapCoordinate _location = new(-1, -1, -1);

    public int Selection { get; set; }
    public int JoinIndex { get; set; } = -1;

    public DelphiStringList JoinMessage { get; } = [];

    public int Gold { get; set; }
    public JoinMode JoinMode { get; set; }
    public string Text { get; set; } = "";

    // Diplomacy.pas:12
    public override void Dispose()
    {
        JoinMessage.Dispose();
        base.Dispose();
    }

    // Diplomacy.pas:19
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        FirstUnitId = persister.Int32("FirstUnitId", value: FirstUnitId);
        UnitIdsDefault = persister.Int32List(name: "UnitIds", list: UnitIds, defaultValue: UnitIdsDefault);
        Selection = persister.Byte("Selection", value: Selection.TruncateToByte());
        persister.Lines(name: "JoinMessage", lines: JoinMessage);
        Gold = persister.Int32("Gold", value: Gold);
        int location = persister.Int32("Location", value: StoredCoordinateImage.From(_location).ToInt32());
        _location = StoredCoordinateImage.FromInt32(location).ReadCheckedLocation("Location", ownDocument: persister.OwnDocument(), refuseOriginal: false);
        JoinMode = persister.Enum("JoinMode", value: JoinMode);
        Text = persister.String("Text", value: Text);
        JoinIndex = persister.Int32("JoinIndex", value: JoinIndex, fallback: -1);
    }

    // Diplomacy.pas:58
    public virtual bool Validate()
    {
        bool result = true;
        int index = UnitIds.Count;
        while (result && index != 0)
        {
            index -= 1;
            int unitId = UnitIds[index];
            Troop? troop = GetEngine().StrategicMap.UnitControl.FindUnit(unitId);
            // { Original behavior: missing and dead units do not invalidate the offer. }
            if (troop is not null && troop.Player == PlayerId.Independent)
            {
                MapCoordinate unitLocation = troop.GetLocation();
                int locationX = unitLocation.X;
                int locationY = unitLocation.Y;
                int locationMapLevel = unitLocation.MapLevel;
                MapCoordinate location = new((sbyte)locationX, (sbyte)locationY, (sbyte)locationMapLevel);
                result = _location.X == location.X && _location.Y == location.Y && _location.MapLevel == location.MapLevel;
            }
        }

        return result;
    }

    /// <summary>Whether a unit of the offer is still in the game. An offer that lists no unit has none to lose.</summary>
    public bool HasUnitInPlay() => UnitIds.Count == 0 || UnitIds.Exists(unitId => GetEngine().StrategicMap.UnitControl.FindUnitInPlay(unitId) is not null);

    public override bool IsDueAfterBattle(PlayerId? seat, bool hasFallen) => base.IsDueAfterBattle(seat, hasFallen) && Validate() && HasUnitInPlay();

    // Diplomacy.pas:80
    /// <summary>
    /// Adds the listed units that are still in play to <paramref name="units"/> and returns the
    /// selection mask of the added units, one bit per added unit in list order. A unit that left
    /// play after the log was set up is skipped with its bit. The original passes the nil from
    /// FindUnit to AddUnit, which faults (Diplomacy.pas:80, deviations.md). With no unit gone the
    /// mask is <see cref="Selection"/>.
    /// </summary>
    public virtual int ListJoinUnits(UnitUserList units)
    {
        UnitControl unitControl = GetEngine().StrategicMap.UnitControl;
        int selection = Selection;
        int listedCount = 0;
        for (int i = 0; i < UnitIds.Count; i++)
        {
            if (unitControl.FindUnitInPlay(UnitIds[i]) is not { } troop)
            {
                // Drop the gone unit's bit and move the higher bits down one place.
                int lowerBits = (1 << listedCount) - 1;
                selection = (selection & lowerBits) | ((selection >>> 1) & ~lowerBits);
                continue;
            }

            _ = units.AddUnit(troop);
            listedCount += 1;
        }

        return selection;
    }

    // Diplomacy.pas:93
    public virtual bool Accept(ref string errorText)
    {
        if (GetEngine().StrategicMap.Players.GetPlayers(Player).Gems >= Gold)
        {
            return true;
        }
        else
        {
            errorText = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.NotEnoughGoldText);
        }

        return false;
    }

    // Diplomacy.pas:105
    public virtual bool Cancel() => true;

    // Diplomacy.pas:110
    public virtual bool Reject(ref string errorText) => true;

    // Diplomacy.pas:33
    public void SetupJoinArmy(Army army, PlayerId? player, JoinMode joinMode)
    {
        FirstUnitId = 0;
        Player = PlayerId.FromOriginal((sbyte)(byte)PlayerIdExtensions.ToOriginal(player));
        Selection = army.GetJoinSelection(player);
        Gold = army.JoinAmount(player, Selection);
        JoinMode = joinMode;
        UnitIds.Clear();
        for (int index = 0, last = army.Units.Count - 1; index <= last; index++)
        {
            if (FirstUnitId == 0 && ((1 << index) & Selection) != 0)
            {
                FirstUnitId = army.Units.GetUnit(index).UnitId;
                int selectionCount = army.SelectionCount(Selection);
                army.Units.GetUnit(index).GetJoinMessage(player, count: selectionCount - 1, amount: Gold, mode: joinMode, messages: JoinMessage);
            }

            Troop troop = army.Units.GetUnit(index);
            UnitIds.Add(troop.UnitId);
        }

        _location = new MapCoordinate(army.Location.X, army.Location.Y, army.Location.MapLevel);
    }
}
