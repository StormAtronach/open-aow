using System.Collections.Immutable;
using Aow.Game.Magic.Abilities;

namespace Aow.Game.UI.Dialogs;

internal static class TitleCaptions
{
    private static readonly string s_titleScenarioText = "Scenario";

    private static readonly string s_titleCampaignText = "Campaign";

    private static readonly string s_titleLoadGameText = "Load Game";

    internal static ImmutableArray<string> TitleButtons { get; } = [s_titleScenarioText, s_titleCampaignText, GameText.TutorialText, s_titleLoadGameText, LayerText.ExitText];
}
