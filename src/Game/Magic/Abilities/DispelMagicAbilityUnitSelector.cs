// Translated from AoWE.pas.
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.Units;

namespace Aow.Game.Magic.Abilities;

public sealed class DispelMagicAbilityUnitSelector(EngineObject creator) : UnitSelector(creator)
{

    // AoWAb.PAS:4403
    public override bool CanSelectUnit(Troop troop) => troop.CanDispelEnchantment(Player);

    // AoWAb.PAS:4407
    public override bool Select()
    {
        string error = "";
        // Another player's event can end the caster while the window is open (deviations.md section 141).
        Troop? source = Creator.GetEngine().StrategicMap.UnitControl.FindUnitInPlay(SourceUnitId);
        if (source is not null && CanSelect(ref error) && !Creator.GetEngine().StrategicMap.Players.GetPlayers(source.Player).GetBusy())
        {
            int i = 0;
            Troop? target = null;
            while (target is null && i != Units.GetCount())
            {
                if ((Selection & (1 << i)) != 0)
                {
                    target = Units.GetUnit(i);
                }

                i += 1;
            }

            if (target is not null)
            {
                // The initializer below sets it.
                TokenControl eventValueControl = null!;
                DispelMagicAbilityTokenEvent eventValue = RefCountedInitialization.Run(
                    () => new DispelMagicAbilityTokenEvent(null),
                    initialize: built =>
                    {
                        built.Holder = Creator.CreationHolder();
                        built.SourceId = source.UnitId;
                        built.SourcePlayer = PlayerId.FromOriginal((byte)PlayerIdExtensions.ToOriginal(source.Player));
                        built.TargetId = target.UnitId;
                        built.TargetPlayer = PlayerId.FromOriginal((byte)PlayerIdExtensions.ToOriginal(target.Player));
                        eventValueControl = Creator.GetEngine().StrategicMap.TokenManager.GetTokenControl(source.Player);
                    });
                RefCountedInitialization.HandOffAndRelease(eventValue, handOff: () => eventValueControl.AddEvent(eventValue));
                return true;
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
    }
}
