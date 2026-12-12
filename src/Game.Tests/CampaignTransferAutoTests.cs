using System.Reflection;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.UI.Dialogs;

namespace Aow.Game.Tests;

/// <summary>
/// Auto in the campaign transfer dialog clears the right-hand selection (issue 507). The original
/// keeps it, so Remove after an Auto refill reads a slot past the shorter list as 0 and removes
/// entry 0.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class CampaignTransferAutoTests
{
    [Fact]
    public void RemoveAfterAutoLeavesTheRefilledSelection()
    {
        GameEngine engine = EngineFixture.Engine;
        WorldMapCampaign? previousCampaign = engine.Campaign;
        WorldMapCampaign campaign = new(null!) { Holder = engine };
        SetCampaign(engine, campaign: campaign);
        try
        {
            CampaignTransferSettings settings = campaign.TransferSettings;
            // Item 0 costs the minimum 10 points and item 1 costs 15.
            new Item(null) { Holder = engine }.SetOwner(settings.Items);
            Item expensive = new(null) { Holder = engine };
            SetObtainValue(expensive, value: 15);
            expensive.SetOwner(settings.Items);
            SetTransferPointsMax(settings, value: 25);
            settings.ClearSelection();
            Assert.True(settings.AddItem(0));
            Assert.True(settings.AddItem(1));

            using Component owner = new(null);
            using CampaignTransferDialog dialog = new(new UIContext(engine));
            DialogControls.Fill(dialog, owner: owner);
            // The player selects item 1 on the right, then Auto refills with 10 points, which
            // holds item 0 alone.
            dialog.RItemsSelect(dialog.TransferItem2CheckBox, slot: 1);
            SetTransferPointsMax(settings, value: 10);
            dialog.AutoBtnClick();
            Assert.Equal([0], settings.SelectedItems);

            dialog.RemoveBtnClick();

            // The original reads slot 1 of the one-item list as 0 and removes item 0.
            Assert.Equal([0], settings.SelectedItems);
            Assert.False(dialog.TransferItem2CheckBox.Checked);
        }
        finally
        {
            SetCampaign(engine, campaign: previousCampaign);
            campaign.Dispose();
        }
    }

    private static void SetCampaign(GameEngine engine, WorldMapCampaign? campaign)
    {
        PropertyInfo property = typeof(GameEngine).GetProperty(nameof(GameEngine.Campaign))
            ?? throw new InvalidOperationException(nameof(GameEngine.Campaign));
        property.SetValue(obj: engine, value: campaign);
    }

    private static void SetTransferPointsMax(CampaignTransferSettings settings, int value)
    {
        PropertyInfo property = typeof(CampaignTransferSettings).GetProperty(nameof(CampaignTransferSettings.TransferPointsMax))
            ?? throw new InvalidOperationException(nameof(CampaignTransferSettings.TransferPointsMax));
        property.SetValue(obj: settings, value: value);
    }

    private static void SetObtainValue(Item item, int value)
    {
        FieldInfo field = typeof(Item).GetField("_obtainValue", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("The obtain value field is missing.");
        field.SetValue(item, value: value);
    }
}
