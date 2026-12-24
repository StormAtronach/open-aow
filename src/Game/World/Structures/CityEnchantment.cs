// Translated from City.pas.
using System.Collections.Immutable;

using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;

using Aow.Game.Magic;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.World.Map;

namespace Aow.Game.World.Structures;

// CityEnchantmentId, EnchantmentLocation
public class CityEnchantment : GlobalEnchantment
{
    // City.pas:2722
    public new const int ClassId = 131_820;

    public CityEnchantmentId CityEnchantmentId { get; set; }

    public MapCoordinate EnchantmentLocation { get; internal set; }

    // City.pas:2727
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        CityEnchantmentId = persister.Enum("CityEnchantmentId", value: CityEnchantmentId);
        int location = persister.Int32("EnchantmentLocation", value: StoredCoordinateImage.From(EnchantmentLocation).ToInt32());
        EnchantmentLocation = StoredCoordinateImage.FromInt32(location).ReadCheckedLocation("EnchantmentLocation", ownDocument: persister.OwnDocument(), refuseOriginal: false);
    }

    // City.pas:2716
    public CityEnchantment(CustomNode? owner) : base(owner) => EnchantmentMode &= ~(GlobalEnchantmentModes.TrueGlobal | GlobalEnchantmentModes.Owned);

    // City.pas:2762
    public override string GetName() => AbilityRules.TranslateResourceString(GetEngine(), S: s_cityEnchantmentIdTexts[(int)CityEnchantmentId]);

    // City.pas:2739
    public override MapCoordinate GetLocation() => new(X: EnchantmentLocation.X, Y: EnchantmentLocation.Y, MapLevel: EnchantmentLocation.MapLevel);

    // City.pas:2767
    public override int GetAIUpkeepPriority()
    {
        City? city = FindCity();
        return city is not null ? city.AICityEnchantmentUpkeepPriority(CityEnchantmentId) : 0;
    }

    // City.pas:2746
    public override bool Deactivate(PlayerId? player)
    {
        bool result;
        if (EnchantmentStatus.Contains(GlobalEnchantmentStatuses.Activated))
        {
            result = base.Deactivate(player);
            GetCity().DeactivateEnchantment(this);
        }
        else
        {
            return false;
        }

        return result;
    }

    // City.pas:2734
    public override bool VisibleForPlayer(PlayerId? player) => GetCity().VisibleForPlayer(player);

    // City.pas:2756. The location is that of the city the enchantment belongs to. A reader that runs
    // without the city asks FindCity.
    public City GetCity() => FindCity()!;

    /// <summary>The city at the location of the enchantment, or null when none stands there.</summary>
    public City? FindCity() => GetEngine().StrategicMap.MapContainer.GetField(EnchantmentLocation.X, EnchantmentLocation.Y, EnchantmentLocation.MapLevel).FindNoneTransparentHexSprite<City>();

    private static readonly ImmutableArray<string> s_cityEnchantmentIdTexts = [GameText.FountainOfLifeText, GameText.GoldRushText, GameText.AntiMagicShellText, GameText.WarmongerText];

}
