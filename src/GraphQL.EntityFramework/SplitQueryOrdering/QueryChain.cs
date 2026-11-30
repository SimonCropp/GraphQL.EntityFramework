/// <summary>
/// The operators of a query, each of which takes the query it is applied to as its first argument.
/// </summary>
static class QueryChain
{
    /// <summary>
    /// The operator <paramref name="expression"/> is, and the query it is applied to. False at the
    /// end of the chain, and at an operator that combines the query with another or regroups its
    /// rows, since what is beneath one of those is a subquery of it.
    /// </summary>
    public static bool TryGetNext(
        Expression expression,
        [NotNullWhen(true)] out MethodCallExpression? call,
        [NotNullWhen(true)] out Expression? source)
    {
        if (TryGetOperator(expression, out call, out source) &&
            !StartsSubquery(call))
        {
            return true;
        }

        call = null;
        source = null;
        return false;
    }

    public static bool TryGetOperator(
        Expression expression,
        [NotNullWhen(true)] out MethodCallExpression? call,
        [NotNullWhen(true)] out Expression? source)
    {
        if (expression is MethodCallExpression { Object: null, Arguments.Count: > 0 } operatorCall &&
            typeof(IEnumerable).IsAssignableFrom(operatorCall.Arguments[0].Type))
        {
            call = operatorCall;
            source = operatorCall.Arguments[0];
            return true;
        }

        call = null;
        source = null;
        return false;
    }

    public static Expression WithSource(MethodCallExpression call, Expression source)
    {
        if (call.Arguments[0] == source)
        {
            return call;
        }

        return call.Update(null, [source, .. call.Arguments.Skip(1)]);
    }

    /// <summary>
    /// The operators that select which rows come back by their position. Single is not one, since
    /// it throws when there is more than the row it returns.
    /// </summary>
    public static bool IsRowLimit(MethodCallExpression call) =>
        IsLinq(call) &&
        call.Method.Name is
            "Skip" or
            "Take" or
            "First" or
            "FirstOrDefault" or
            "Last" or
            "LastOrDefault" or
            "ElementAt" or
            "ElementAtOrDefault";

    public static bool IsOrdering(MethodCallExpression call) =>
        IsLinq(call) &&
        call.Arguments.Count == 2 &&
        call.Method.Name is
            "OrderBy" or
            "OrderByDescending" or
            "ThenBy" or
            "ThenByDescending";

    /// <summary>
    /// The operators EF does not keep the ordering of the rows beneath.
    /// </summary>
    public static bool LosesOrdering(MethodCallExpression call) =>
        IsLinq(call) &&
        call.Method.Name is
            "Distinct" or
            "DistinctBy" or
            "GroupBy" or
            "Concat" or
            "Union" or
            "UnionBy" or
            "Intersect" or
            "IntersectBy" or
            "Except" or
            "ExceptBy";

    static bool StartsSubquery(MethodCallExpression call) =>
        LosesOrdering(call) ||
        IsLinq(call) &&
        call.Method.Name is
            "Join" or
            "LeftJoin" or
            "RightJoin" or
            "GroupJoin" or
            "SelectMany";

    static bool IsLinq(MethodCallExpression call) =>
        call.Method.DeclaringType == typeof(Queryable) ||
        call.Method.DeclaringType == typeof(Enumerable);
}
