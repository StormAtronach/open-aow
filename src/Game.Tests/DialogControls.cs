using System.Reflection;

namespace Aow.Game.Tests;

/// <summary>
/// Gives a dialog module plain controls without its layout, which needs the game's graphics. Each
/// public control property that is still empty gets a new control of its type under one owner.
/// The handlers the layout binds stay unbound.
/// </summary>
internal static class DialogControls
{
    public static void Fill(object dialog, Component owner)
    {
        foreach (PropertyInfo property in dialog.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public))
        {
            if (property.SetMethod is null || !typeof(Component).IsAssignableFrom(property.PropertyType) || property.GetValue(dialog) is not null)
            {
                continue;
            }

            ConstructorInfo constructor = property.PropertyType.GetConstructor([typeof(Component)])
                ?? throw new InvalidOperationException($"{dialog.GetType().Name}.{property.Name}: {property.PropertyType.Name} has no constructor that takes an owner.");
            property.SetValue(dialog, value: constructor.Invoke([owner]));
        }
    }
}
