using System.Collections.Immutable;

namespace Aow.Game.Magic.Abilities;

public static class GameTables
{
    internal static string UnknownText { get; } = "Unknown";

    private static readonly string s_aggressorText = "Aggressor";

    private static readonly string s_airText = "Air";

    private static readonly string s_allianceText = "Alliance";

    private static readonly string s_azracPluralText = "Azracs";

    private static readonly string s_azracText = "Azrac";

    private static readonly string s_cpuEmperorText = "CPU Emperor";

    private static readonly string s_cpuKingText = "CPU King";

    private static readonly string s_cpuKnightText = "CPU Knight";

    private static readonly string s_cpuLordText = "CPU Lord";

    private static readonly string s_cpuWarriorText = "CPU Squire";

    internal static string FireText { get; } = "Fire";

    internal static string CombatText { get; } = "Combat";

    private static readonly string s_cosmosText = "Cosmos";

    private static readonly string s_darkElfPluralText = "Dark Elves";

    private static readonly string s_darkElfText = "DarkElf";

    internal static string DeathText { get; } = "Death";

    internal static string DeathStormText { get; } = "Death Storm";

    private static readonly string s_defenderText = "Defender";

    internal static string DivineStormText { get; } = "Divine Storm";

    private static readonly string s_dwarfPluralText = "Dwarves";

    private static readonly string s_dwarfText = "Dwarf";

    private static readonly string s_elfPluralText = "Elves";

    private static readonly string s_elfText = "Elf";

    internal static string EnchantmentText { get; } = "Enchantment";

    private static readonly string s_enhancementText = "Enhancement";

    private static readonly string s_expanderText = "Expander";

    internal static string FireStormText { get; } = "Fire Storm";

    private static readonly string s_freeText = "Free";

    private static readonly string s_friendlyText = "Friendly";

    private static readonly string s_frostlingPluralText = "Frostlings";

    private static readonly string s_frostlingText = "Frostling";

    internal static string GlobalText { get; } = "Global";

    private static readonly string s_goblinPluralText = "Goblins";

    private static readonly string s_goblinText = "Goblin";

    private static readonly string s_halflingPluralText = "Halflings";

    private static readonly string s_halflingText = "Halfling";

    private static readonly string s_handicapText = "Handicap";

    private static readonly string s_highmanPluralText = "Highmen";

    private static readonly string s_highmanText = "Highman";

    private static readonly string s_hostileText = "Hostile";

    private static readonly string s_humanPluralText = "Humans";

    internal static string HumanText { get; } = "Human";

    internal static string IceStormText { get; } = "Ice Storm";

    private static readonly string s_independentText = "Independent";

    private static readonly string s_lifeText = "Life";

    internal static string LightningStormText { get; } = "Lightning Storm";

    private static readonly string s_lizardPluralText = "Lizards";

    private static readonly string s_lizardText = "Lizard";

    private static readonly string s_movementText = "Movement";

    internal static string NormalText { get; } = "Normal";

    private static readonly string s_orcPluralText = "Orcs";

    private static readonly string s_orcText = "Orc";

    internal static string PestilenceStormText { get; } = "Pestilence cloud";

    private static readonly string s_politeText = "Polite";

    private static readonly string s_randomText = "Random";

    private static readonly string s_scorcherText = "Scorcher";

    private static readonly string s_secretText = "Secret";

    private static readonly string s_unitText = "Unit";

    private static readonly string s_waryText = "Wary";

    internal static ImmutableArray<string> AbilityTypeTexts { get; } = [s_enhancementText, s_handicapText, s_movementText, CombatText, EnchantmentText];

    internal static ImmutableArray<string> PlayerTypeTexts { get; } = [HumanText, s_cpuWarriorText, s_cpuKnightText, s_cpuLordText, s_independentText, s_freeText, s_cpuKingText, s_cpuEmperorText];

    internal static ImmutableArray<string> RaceNamesPluralTexts { get; } = [s_humanPluralText, s_azracPluralText, s_lizardPluralText, s_frostlingPluralText, s_elfPluralText, s_halflingPluralText, s_dwarfPluralText, s_highmanPluralText, s_darkElfPluralText, s_orcPluralText, s_goblinPluralText, GameText.UndeadPluralText, GameText.IndependentsText];

    internal static ImmutableArray<string> RaceNames { get; } = [HumanText, s_azracText, s_lizardText, s_frostlingText, s_elfText, s_halflingText, s_dwarfText, s_highmanText, s_darkElfText, s_orcText, s_goblinText, GameText.UndeadText, s_independentText];

    internal static string WaterText { get; } = "Water";

    internal static string EarthText { get; } = "Earth";

    internal static ImmutableArray<string> StormTypeTexts { get; } = [GameText.NoneText, FireStormText, DeathStormText, DivineStormText, IceStormText, LightningStormText, PestilenceStormText];

    internal static string WarText { get; } = "War";

    internal static string PeaceText { get; } = "Peace";

    // The five tables below are in the order of their enums. They stand after the texts they hold,
    // because a static initializer runs in the order of the file.

    // MagicSphere: Cosmos, Life, Death, Earth, Air, Fire, Water, Secret, None.
    internal static ImmutableArray<string> MagicSphereTexts { get; } = [s_cosmosText, s_lifeText, DeathText, EarthText, s_airText, FireText, WaterText, s_secretText, GameText.NoneText];

    // SpellType: Combat, Unit, Global.
    internal static ImmutableArray<string> SpellTypeTexts { get; } = [CombatText, s_unitText, GlobalText];

    // PlayerBehavior: Normal, Aggressor, Defender, Expander, Scorcher, Random.
    internal static ImmutableArray<string> PlayerBehaviorTexts { get; } = [NormalText, s_aggressorText, s_defenderText, s_expanderText, s_scorcherText, s_randomText];

    // DiplomaticRelation: Peace, War, Alliance, Unknown.
    internal static ImmutableArray<string> DiplomaticRelationTexts { get; } = [PeaceText, WarText, s_allianceText, UnknownText];

    // Status: Hostile, Wary, Neutral, Polite, Friendly.
    internal static ImmutableArray<string> StatusTexts { get; } = [s_hostileText, s_waryText, GameText.NeutralText, s_politeText, s_friendlyText];
}
