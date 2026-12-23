// Translated from EventLog.pas.
using Aow.Engine.Nodes;
using Aow.Game.Combat;

using Aow.Game.Magic.Abilities;

namespace Aow.Game.Events;

// password, title, prompt, button
public partial class PasswordEventLog : EventLog
{
    // EventLog.pas:877
    public PasswordEventLog(CustomNode? owner, EngineObject holder) : base(owner, holder: holder)
    {
        try
        {
            Password = "";
            Prompt = AbilityRules.TranslateResourceString(GetEngine(), S: s_enterPasswordText);
            Title = AbilityRules.TranslateResourceString(GetEngine(), S: s_passwordVerificationText);
            PressedButton = PressedEventLogButton.None;
        }
        catch
        {
            RefCountedInitialization.ReleaseOnFailure(this);
            throw;
        }
    }

    public string Password { get; set; } = "";
    public string Title { get; set; } = "";
    public string Prompt { get; set; } = "";
    public PressedEventLogButton PressedButton { get; set; }

    private static readonly string s_enterPasswordText = "Enter password:";
    private static readonly string s_passwordVerificationText = "Password Verification";

}
