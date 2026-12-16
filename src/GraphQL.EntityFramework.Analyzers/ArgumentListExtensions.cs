namespace GraphQL.EntityFramework.Analyzers;

static class ArgumentListExtensions
{
    // Every diagnostic these analyzers raise reads a lambda argument, so a call without one can be
    // skipped before binding it. Indexed rather than Any(), which would box the list on every call.
    public static bool HasLambdaArgument(this ArgumentListSyntax list)
    {
        var arguments = list.Arguments;
        for (var index = 0; index < arguments.Count; index++)
        {
            if (arguments[index].Expression is LambdaExpressionSyntax)
            {
                return true;
            }
        }

        return false;
    }
}
