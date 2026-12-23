using Aow.Engine.Nodes;
using Aow.Game.Draw.Animations;

using Aow.Game.Magic.Abilities;

namespace Aow.Game.World.Structures;

public class AltarOfLightning(CustomNode? owner) : Altar(owner)
{

    // AltLight.pas:36
    public new const int ClassId = 131_645;

    // AltLight.pas:39
    public override Storm CreateStorm() => new LightningStorm(null) { Holder = CreationHolder() };

    public new class Resource(CustomNode? owner) : AltarResource(owner)
    {

        // AltLight.pas:52
        public new const int ClassId = 131_646;

        // AltLight.pas:55
        public override int ResourceUserClassId() => AltarOfLightning.ClassId;

        // AltLight.pas:49
        public override string ResourceEditName() => AbilityRules.TranslateResourceString(GetEngine(), S: s_altarOfLightningText);

        private static readonly string s_altarOfLightningText = "Altar of Lightning";

    }
}
