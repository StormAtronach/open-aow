#nullable disable warnings
// Translated from AoWE.pas.
using Aow.Engine.Nodes;

using Aow.Game.Draw;
using Aow.Game.Session;
using Aow.Game.World.Map;
using Aow.Rtl;

namespace Aow.Game.Units;

// UnitIds. Player. FX, FY, FL
public sealed partial class ArmyId(CustomNode? owner) : EngineObject(owner)
{

    public new const int ClassId = 131_616;

    public List<int> UnitIds { get; } = [];

    /// <summary>The stored default of <see cref="UnitIds"/>, 0 from the constructor. A load keeps a different one.</summary>
    public int UnitIdsDefault { get; private set; }

    public PlayerId? Player { get; set; } = PlayerId.Independent;

    public MapCoordinate Location { get; set; }

    // Army.PAS:7
    public override void Dispose() => base.Dispose();

    // Army.PAS:24
    public bool Valid()
    {
        bool result;
        if (Location.X != -1)
        {
            ArmyHexSprite armyHexSprite = GetEngine().StrategicMap.MapContainer.GetField(Location.X, Location.Y, Location.MapLevel).GetArmyHexSprite();
            if (armyHexSprite is not null && armyHexSprite.Army.Player == Player)
            {
                int i = UnitIds.Count;
                result = true;
                while (result && i != 0)
                {
                    i -= 1;
                    int item = UnitIds[i];
                    result = armyHexSprite.Army.Units.IndexOfId(item) != -1;
                }
            }
            else
            {
                return false;
            }
        }
        else
        {
            return false;
        }

        return result;
    }

    // Army.PAS:45
    public bool RetrieveArmy(ref ArmyHexSprite? armyHexSprite, ref int selection)
    {
        bool result;
        if (Location.X != -1)
        {
            selection = 0;
            armyHexSprite = GetEngine().StrategicMap.MapContainer.GetField(Location.X, Location.Y, Location.MapLevel).GetArmyHexSprite();
            if (armyHexSprite is not null && armyHexSprite.Army.Player == Player)
            {
                int i = UnitIds.Count;
                result = true;
                while (result && i != 0)
                {
                    i -= 1;
                    int item = UnitIds[i];
                    int index = armyHexSprite.Army.Units.IndexOfId(item);
                    // { Original shifts by the missing unit index before reporting failure. }
                    selection = (selection | (1 << index)).TruncateToByte();
                    result = index != -1;
                }
            }
            else
            {
                result = false;
            }
        }
        else
        {
            result = false;
        }

        if (!result)
        {
            armyHexSprite = null;
            selection = 0;
        }

        return result;
    }
}
