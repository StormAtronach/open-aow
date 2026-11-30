// Translated from AoWE.pas.
using Aow.Engine.Nodes;

namespace Aow.Game.Magic.Abilities;

public class AbilityActivation(CustomNode owner) : EngineObject(owner)
{
    private int _references = 1;

    public int UnitId { get; init; }
    public AbilityId AbilityId { get; init; }

    // Ability.PAS:926
    public override int AddRef()
    {
        _references += 1;
        return _references;
    }

    // Ability.PAS:932
    public override int Release()
    {
        _references -= 1;
        int count = _references;
        int result = count;
        if (count == 0)
        {
            Dispose();
        }

        return result;
    }
}
