#nullable disable warnings
// Translated from Engine.pas.
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game;

using Aow.Rtl;

namespace Aow.Engine;

// FEngine, FUsedPlugIns. the names of the plug-ins an engine uses, checked as the list changes
public sealed class PluginControl : EngineObject
{
    // The name of the abilities plug-in (TAbilityPlugIn in AoWEPACK, intf_P4_02.inc:3 and AoWAb.PAS:5783),
    // the one plug-in the game provides.
    private const string AbilitiesPlugin = "Abilities";
    private readonly DelphiStringList _usedPlugins;

    // Engine.pas:9284
    public DelphiStringCollection UsedPlugins
    {
        get => _usedPlugins;
        // Engine.pas:9279
        set => _usedPlugins.Assign(value);
    }

    // Engine.pas:9289
    internal void OnChange(object sender) => InitializePlugins();

    // Engine.pas:9299. The original looked each name up in the registry of loaded plug-ins and
    // initialized the plug-in for the engine. The game registers one plug-in, TAbilityPlugIn in
    // AoWEPACK, whose initialization only counted the engines using it, so a name is checked against it.
    internal void InitializePlugins()
    {
        for (int i = 0, last = _usedPlugins.Count - 1; i <= last; i++)
        {
            if (_usedPlugins[i] != AbilitiesPlugin)
            {
                throw new PluginMissingException($"PlugIn Missing ({_usedPlugins[i]})");
            }
        }
    }

    // Engine.pas:9252
    public PluginControl(CustomNode? owner) : base(owner)
    {
        _usedPlugins = new DelphiStringList
        {
            Sorted = true,
            OnChange = OnChange
        };
        Engine = null;
    }

    // Engine.pas:9262
    public override void Dispose()
    {
        _usedPlugins.Clear();
        _usedPlugins?.Dispose();
        base.Dispose();
    }

    // Engine.pas:9269. Before the engine is set the control reaches it as any node does.
    public override GameEngine? GetEngine() => Engine ?? base.GetEngine();

    // Engine.pas:9274
    public override ControlStyles GetControlStyle() => EngineServices.Stored | EngineServices.Shared;

    // Engine.pas:9331
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        // The original ReadWrite leaves out the used plug-ins under translate (the translate
        // stream), so a translated name does not reach the plug-in check of the list's change.
        if (!persister.Translating())
        {
            persister.Lines(name: "UsedPlugins", lines: _usedPlugins);
        }
    }

    public GameEngine? Engine { get; set; }
}
