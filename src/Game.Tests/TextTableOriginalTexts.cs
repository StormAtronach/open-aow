using System.Collections.Frozen;

namespace Aow.Game.Tests;

public sealed partial class TextTableTests
{
    // Each value is the original text in the original order. The comment on an entry names the
    // Delphi constant and the resourcestrings that the recovery's current main declares for it.
    // The test reads none of those files.
    private static readonly FrozenDictionary<string, string[]> s_originalTexts = BuildOriginalTexts();

    public static IEnumerable<object[]> PinnedTables()
    {
        foreach (string tableName in s_originalTexts.Keys.Order(StringComparer.Ordinal))
        {
            yield return new object[] { tableName };
        }
    }

    [Theory]
    [MemberData(nameof(PinnedTables))]
    public void FilledTableMatchesTheOriginalTextAndOrder(string tableName) => Assert.Equal(expected: s_originalTexts[tableName], actual: TextsOf(tableName));

    private static FrozenDictionary<string, string[]> BuildOriginalTexts()
    {
        Dictionary<string, string[]> tables = new(StringComparer.Ordinal)
        {
            // intf_P1_14.inc line 43, TCombatModeRStr. TCombatMode is intf_P1_01.inc line 458. The strings are
            // NoneRStr (intf_P2_10.inc line 146), MeleeRStr and TouchRStr line 201, ShortRangeRStr and
            // MediumRangeRStr line 202, and LongRangeRStr line 203.
            ["Aow.Game.Magic.Abilities.Ability.s_combatModeTexts"] =
            [
                "None", "Melee", "Touch", "Short Range", "Medium Range", "Long Range",
            ],
            // intf_P1_14.inc line 41, TDamageTypeRStr. TDamageType is intf_P1_01.inc line 420, and dtNone
            // is last. The strings are FireRStr and ColdRStr (intf_P2_10.inc line 195), LightningRStr and
            // MagicRStr line 196, PoisonRStr and DeathRStr line 197, HolyRStr and PhysicalRStr line 198,
            // WallRStr line 199 and NoneRStr line 146.
            ["Aow.Game.Magic.Abilities.Ability.s_damageTypeTexts"] =
            [
                "Fire", "Cold", "Lightning", "Magic", "Poison", "Death", "Holy", "Physical", "Wall", "None",
            ],
            // intf_P1_14.inc line 17, ExplosionSFX.
            ["Aow.Game.Magic.Abilities.AbilityRules.ExplosionSfx"] =
            [
                "SFX\\ATTACK\\STORM.WAV", "SFX\\ATTACK\\EXPLOD1.WAV",
            ],
            // intf_P1_14.inc line 48, TAbilityTypeRStr. TAbilityType is intf_P1_01.inc line 441. The strings
            // are in intf_P2_10.inc lines 208 to 210.
            ["Aow.Game.Magic.Abilities.GameTables.AbilityTypeTexts"] =
            [
                "Enhancement", "Handicap", "Movement", "Combat", "Enchantment",
            ],
            // intf_P1_14.inc line 45, TDiplomaticRelationRStr. TDiplomaticRelation is intf_P1_01.inc line
            // 444. The strings are PeaceRStr and AllianceRStr (intf_P2_10.inc line 257), WarRStr line 258
            // and UnknownRStr line 401.
            ["Aow.Game.Magic.Abilities.GameTables.DiplomaticRelationTexts"] =
            [
                "Peace", "War", "Alliance", "Unknown",
            ],
            // intf_P1_14.inc line 43, TMagicSphereRStr. TMagicSphere is intf_P1_01.inc line 463. The strings
            // are CosmosRStr (intf_P2_10.inc line 199), LifeRStr and AirRStr line 200, DeathRStr line 197,
            // EarthRStr line 134, FireRStr line 195, WaterRStr line 131, SecretRStr line 210 and NoneRStr
            // line 146.
            ["Aow.Game.Magic.Abilities.GameTables.MagicSphereTexts"] =
            [
                "Cosmos", "Life", "Death", "Earth", "Air", "Fire", "Water", "Secret", "None",
            ],
            // intf_P1_14.inc line 44, TPlayerBehaviorRStr. TPlayerBehavior is intf_P1_01.inc line 396. The
            // strings are in intf_P2_10.inc lines 295 to 297, and RandomRStr is line 300.
            ["Aow.Game.Magic.Abilities.GameTables.PlayerBehaviorTexts"] =
            [
                "Normal", "Aggressor", "Defender", "Expander", "Scorcher", "Random",
            ],
            // intf_P1_14.inc line 45, TPlayerTypeRStr. TPlayerType is intf_P1_01.inc line 405. The strings
            // are HumanRStr (intf_P2_10.inc line 242), IndependentRStr line 254, FreeRStr line 148 and the
            // CPU names in lines 301 to 303.
            ["Aow.Game.Magic.Abilities.GameTables.PlayerTypeTexts"] =
            [
                "Human", "CPU Squire", "CPU Knight", "CPU Lord", "Independent", "Free", "CPU King", "CPU Emperor",
            ],
            // intf_P1_14.inc line 50, RaceNamesRStr. The strings are in intf_P2_10.inc lines 242 to 254.
            ["Aow.Game.Magic.Abilities.GameTables.RaceNames"] =
            [
                "Human", "Azrac", "Lizard", "Frostling", "Elf", "Halfling", "Dwarf", "Highman", "DarkElf", "Orc", "Goblin", "Undead", "Independent",
            ],
            // intf_P1_14.inc line 51, RaceNamesPluralRStr. The strings are in intf_P2_10.inc lines 242 to
            // 253, and IndependentsRStr is line 229.
            ["Aow.Game.Magic.Abilities.GameTables.RaceNamesPluralTexts"] =
            [
                "Humans", "Azracs", "Lizards", "Frostlings", "Elves", "Halflings", "Dwarves", "Highmen", "Dark Elves", "Orcs", "Goblins", "Undead(plural)", "Independents",
            ],
            // intf_P1_14.inc line 45, TSpellTypeRStr. TSpellType is intf_P1_01.inc line 465. The strings are
            // CombatRStr (intf_P2_10.inc line 209), UnitRStr line 256 and GlobalRStr line 343.
            ["Aow.Game.Magic.Abilities.GameTables.SpellTypeTexts"] =
            [
                "Combat", "Unit", "Global",
            ],
            // intf_P1_14.inc line 42, TStatusRStr. TStatus is intf_P1_01.inc line 451. The strings are in
            // intf_P2_10.inc lines 232 to 237.
            ["Aow.Game.Magic.Abilities.GameTables.StatusTexts"] =
            [
                "Hostile", "Wary", "Neutral", "Polite", "Friendly",
            ],
            // intf_P1_14.inc line 49, TStormTypeRStr. TStormType is intf_P1_01.inc line 398. The strings are
            // NoneRStr (intf_P2_10.inc line 146) and the storm names in lines 271 to 274.
            ["Aow.Game.Magic.Abilities.GameTables.StormTypeTexts"] =
            [
                "None", "Fire Storm", "Death Storm", "Divine Storm", "Ice Storm", "Lightning Storm", "Pestilence cloud",
            ],
            // intf_P1_14.inc line 42, TAlignmentRStr. TAlignment is intf_P1_01.inc line 442. The strings are
            // in intf_P2_10.inc lines 230 to 232, and NoneRStr is line 146.
            ["Aow.Game.Magic.Abilities.GameText.AlignmentTexts"] =
            [
                "Pure Good", "Good", "Pure Neutral", "Neutral", "Evil", "Pure Evil", "None",
            ],
            // intf_P1_14.inc line 47, TPlayModeRStr. TPlayMode is intf_P1_01.inc line 430, and pmTurn is
            // Classic. The strings are NoneRStr (intf_P2_10.inc line 146), ClassicRStr line 613 and
            // SimultaneousRStr line 614.
            ["Aow.Game.Magic.Abilities.GameText.PlayModeTexts"] =
            [
                "None", "Classic", "Simultaneous",
            ],
            // intf_P1_14.inc line 47, TCampaignDifficultyLevelRStr. The strings are EasyRStr (intf_P2_10.inc
            // line 727), NormalRStr line 295 and HardRStr line 728.
            ["Aow.Game.UI.Dialogs.CampaignSettingsDialog.s_campaignDifficultyLevelTexts"] =
            [
                "Easy", "Normal", "Hard",
            ],
            // City.pas line 349, TCivilStatusRStr. The strings are in intf_P2_10.inc lines 290 to 293, and
            // SlaveryRStr is 'Enslaved' at line 293.
            ["Aow.Game.UI.Dialogs.CityScreen.CivilStatusTexts"] =
            [
                "Unruly", "Unrest", "Stable", "Content", "Cheerful", "Oppressed", "Enslaved",
            ],
            // intf_P1_14.inc line 49, TPartyStatusRStr. TPartyStatus is intf_P1_01.inc line 467. The strings
            // are in intf_P2_10.inc lines 290 to 292.
            ["Aow.Game.UI.Dialogs.ControlWindow.s_partyStatusTexts"] =
            [
                "Unruly", "Unrest", "Stable", "Content", "Cheerful",
            ],
            // intf_P1_14.inc line 46, TCombatResolveModeRStr. TCombatResolveMode is AoWReg.pas line 18. The
            // strings are in intf_P2_10.inc lines 672 to 674.
            ["Aow.Game.UI.Dialogs.GamePlayDialog.s_combatResolveModeTexts"] =
            [
                "Choose", "Always fast combat", "Always tactical combat",
            ],
            // intf_P1_14.inc line 47, TPlayerConnectionTypeRStr. The strings are in intf_P2_10.inc lines 149
            // to 150.
            ["Aow.Game.UI.Dialogs.PopupWindows.s_playerConnectionTypeTexts"] =
            [
                "Single Computer", "Internet/Lan", "Play by email",
            ],
            // intf_P1_14.inc line 48, TVictoryConditionRStr. The strings are NoneRStr (intf_P2_10.inc line
            // 146) and lines 169 to 170. Conquer the map is ConquerTheMapRStr at line 263, a separate string
            // used when the condition is vcNone, and it is not an entry of this table.
            ["Aow.Game.UI.Dialogs.PopupWindows.s_victoryConditionTexts"] =
            [
                "None", "Conquer locations", "Accumulate gold", "Accumulate mana",
            ],
            // intf_P1_14.inc line 48, TTacticalCombatAvailabilityRStr. The strings are in intf_P2_10.inc lines
            // 739 to 741.
            ["Aow.Game.UI.Dialogs.ScenarioSetup.TacticalCombatAvailabilityTexts"] =
            [
                "Never", "Between Humans", "Always",
            ],
            // AoWTitleScene.pas line 68, TitleButtons. The strings are ScenarioRStr (intf_P2_10.inc line 591),
            // CampaignRStr, TutorialRStr and LoadGameRStr lines 592 to 594, and ExitRStr line 540.
            ["Aow.Game.UI.Dialogs.TitleCaptions.TitleButtons"] =
            [
                "Scenario", "Campaign", "Tutorial", "Load Game", "Exit",
            ],
            // intf_P1_14.inc line 41, TMoraleRStr. TMorale is intf_P1_01.inc line 450, and mOK is Okay. The
            // strings are in intf_P2_10.inc lines 233 to 234, and GoodRStr is line 230.
            ["Aow.Game.UI.Dialogs.UnitWindow.s_moraleTexts"] =
            [
                "Terrible", "Poor", "Okay", "Good", "High",
            ],
            // intf_P1_14.inc line 44, TGroupBehaviorStr. TGroupBehavior is intf_P1_01.inc line 397. The
            // strings are NoneRStr (intf_P2_10.inc line 146), lines 279 to 285, UndefinedRStr line 299,
            // lines 295 to 298, SkirmishRStr line 721 and TransportRStr line 289.
            ["Aow.Game.Units.SelectedArmy.s_groupBehaviorTexts"] =
            [
                "None", "Patrol", "Guard", "Guard Area", "Scout", "Refuge", "Raid", "Aggressive", "Defensive", "Fortify", "Suicidal", "Passive", "Undefined", "Hunt", "Expand", "Scorch", "Normal", "Skirmish", "Transport",
            ],
            // Combat.pas lines 286 to 287, CheatNames.
            ["Aow.Game.World.Map.HexSpriteMapKeyboard.s_cheatNames"] =
            [
                "gold", "mana", "explore", "fog", "spells", "win", "freemove", "towns", "lose", "research",
            ],
            // City.pas line 349, TCityEnchantmentIDRStr. The strings are in intf_P2_10.inc lines 352, 361
            // and 373.
            ["Aow.Game.World.Structures.CityEnchantment.s_cityEnchantmentIdTexts"] =
            [
                "Fountain Of Life", "Gold Rush", "Anti Magic Shell", "Warmonger",
            ],
            // Startup.cs keeps GFXE, ImageLib, and Sound. AoW.dpr lines 7 to 136 list the program uses and
            // do not name these three units. The order is a port decision. The names come from the
            // original units. GFXE.pas initialization is line 11285, ImageLib.pas initialization is line
            // 10741, and Sound.pas initialization is line 1562. The original has no separate string table
            // for these section names.
            ["Aow.Game.Startup.Units"] =
            [
                "GFXE", "ImageLib", "Sound",
            ],
        };
        return tables.ToFrozenDictionary(StringComparer.Ordinal);
    }
}
