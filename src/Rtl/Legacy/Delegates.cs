using System.Linq.Expressions;
using System.Reflection;

namespace Aow.Rtl;

public static class DelegateRoutines
{
    public static T? RebindDelegate<T>(Delegate? original) where T : Delegate
    {
        if (original is null)
        {
            return null;
        }

        if (original is T same)
        {
            return same;
        }

        Delegate[] subscribers = original.GetInvocationList();
        if (subscribers.Length > 1)
        {
            return (T)Delegate.Combine(subscribers.Select(RebindDelegate<T>).Cast<Delegate>().ToArray())!;
        }

        if (Delegate.CreateDelegate(typeof(T), firstArgument: original.Target, original.Method, throwOnBindFailure: false) is T compatible)
        {
            return compatible;
        }

        MethodInfo target = typeof(T).GetMethod("Invoke")!;
        MethodInfo source = original.GetType().GetMethod("Invoke")!;
        ParameterExpression[] parameters = [.. target.GetParameters().Select(parameter => Expression.Parameter(parameter.ParameterType, parameter.Name))];
        ParameterInfo[] inputs = source.GetParameters();
        if (inputs.Length != parameters.Length)
        {
            throw new InvalidCastException("Method pointer argument count differs");
        }
        // Delphi method-pointer casts retain the call and its object argument. Adapt the
        // managed reference type at invocation, including every multicast subscriber.
        IEnumerable<Expression> arguments = parameters.Select((parameter, index) => (Expression)Expression.Convert(parameter, type: inputs[index].ParameterType));
        return Expression.Lambda<T>(Expression.Invoke(Expression.Constant(original), arguments), parameters).Compile();
    }
}
