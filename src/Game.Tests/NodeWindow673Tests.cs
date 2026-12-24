using System.Globalization;
using Aow.Game.Magic;
using Aow.Game.Session;
using Aow.Game.World.Structures;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 673. The window of a node shows the power that the rule gives, and no gold
/// (deviations.md section 172). The places come from the installed game.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class NodeWindow673Tests
{
    [InstalledManifestFact(playedSave: true)]
    public void TheRowsOfANodeAddUpToItsPowerAndItPaysNoGold()
    {
        using InvariantFlowTests.InstalledSession session = new();
        foreach (ProductionPlace node in Nodes(session))
        {
            (string[] names, int[] values) = Rows(node);
            Assert.Equal(node.GetPower(), values.Sum());
            Assert.DoesNotContain(names, static name => name.Contains("Extra", comparisonType: StringComparison.OrdinalIgnoreCase));
            Assert.Equal(0, node.GetIncome());
        }
    }

    [InstalledManifestFact(playedSave: true)]
    public void EmulationKeepsTheRowsAndTheGoldOfTheOriginal()
    {
        using EmulatedOriginalBugs emulation = new(isOn: true);
        using InvariantFlowTests.InstalledSession session = new();
        foreach (ProductionPlace node in Nodes(session))
        {
            int spherePower = Picks(session, node) * 5;
            (_, int[] values) = Rows(node);
            Assert.Equal([spherePower, DelphiRounding.Round(spherePower * 0.25)], values);
            Assert.Equal(10, node.GetIncome());
        }
    }

    private static int Picks(InvariantFlowTests.InstalledSession session, ProductionPlace node)
        => session.Map.Players.GetPlayers(node.Player)!.Leader!.GetSpherePicks(node.GetMagicSphere());

    // Every node of the save, owned in turn by each player who has a leader. One owner has picks in its sphere.
    private static IEnumerable<ProductionPlace> Nodes(InvariantFlowTests.InstalledSession session)
    {
        int count = 0;
        bool hasPower = false;
        bool hasNoPower = false;
        // A played turn is synchronized, and a place that changes its owner writes a log.
        session.Map.SynchronizeBegin();
        for (int i = 0; i < session.Map.StructureControl.GetCount(); i++)
        {
            if (session.Map.StructureControl[i] is not ProductionPlace node || node.GetMagicSphere() == MagicSphere.None || node.Building || node.GetRazed())
            {
                continue;
            }

            for (int playerIndex = 1; playerIndex < session.Map.Players.Count; playerIndex++)
            {
                if (session.Map.Players.GetPlayers(playerIndex)?.Leader is null)
                {
                    continue;
                }

                node.SetPlayer(PlayerId.FromInt32(playerIndex));
                if (node.Player != PlayerId.FromInt32(playerIndex))
                {
                    // An army of the independents on the hex keeps the node.
                    continue;
                }

                hasPower |= node.GetPower() > 0;
                hasNoPower |= node.GetPower() == 0;
                count++;
                yield return node;
            }
        }

        session.Map.SynchronizeEnd();
        Assert.True(count > 0 && hasPower && hasNoPower, userMessage: $"{count} nodes, power {hasPower}, no power {hasNoPower}");
    }

    private static (string[] Names, int[] Values) Rows(ProductionPlace node)
    {
        DelphiStringList names = [];
        DelphiStringList values = [];
        node.ListIncomeInfo(names, values: values);
        return ([.. names], [.. values.Select(static value => int.Parse(value, provider: CultureInfo.InvariantCulture))]);
    }
}
