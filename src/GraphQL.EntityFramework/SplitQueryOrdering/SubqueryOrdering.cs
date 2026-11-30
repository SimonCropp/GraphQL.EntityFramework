/// <summary>
/// Orders the row limits that are not on the chain of the query itself: those in a lambda, such as
/// a predicate, in a query that is combined with another, such as the second of a union, and in a
/// query a resolver captured. Which rows the query returns depends on them, so they have to select
/// the same rows in each statement too. A group's First can otherwise return the children of a
/// different row of the group.
/// </summary>
/// <remarks>
/// Not part of https://github.com/dotnet/efcore/issues/39206, and not covered by the fix for it in
/// https://github.com/dotnet/efcore/pull/39687, so this stays when <see cref="PagedOrdering"/> is
/// removed.
/// </remarks>
class SubqueryOrdering(TotalOrdering ordering) :
    ExpressionVisitor
{
    public Expression Apply(Expression expression)
    {
        if (!QueryChain.TryGetNext(expression, out var call, out var source))
        {
            return Visit(expression);
        }

        var changed = false;
        var arguments = call.Arguments.ToArray();
        arguments[0] = Apply(source);
        changed |= arguments[0] != source;
        for (var index = 1; index < arguments.Length; index++)
        {
            arguments[index] = Visit(arguments[index]);
            changed |= arguments[index] != call.Arguments[index];
        }

        if (!changed)
        {
            return expression;
        }

        return call.Update(null, arguments);
    }

    protected override Expression VisitMethodCall(MethodCallExpression node)
    {
        // The source first, since a limit relies on the ordering of the one beneath it
        var visited = base.VisitMethodCall(node);
        if (visited is not MethodCallExpression call)
        {
            return visited;
        }

        if (QueryChain.IsMinMaxBy(call))
        {
            return ordering.OrderMinMaxBy(call);
        }

        if (QueryChain.IsRowLimit(call))
        {
            return QueryChain.WithSource(call, ordering.Order(call.Arguments[0]));
        }

        return visited;
    }

    protected override Expression VisitMember(MemberExpression node)
    {
        if (!CapturedQuery.TryGet(node, out var expression))
        {
            return base.VisitMember(node);
        }

        // Replaced by the query it holds, which is what EF does with it
        var visited = Visit(expression);
        if (visited == expression ||
            !node.Type.IsAssignableFrom(visited.Type))
        {
            return node;
        }

        return visited;
    }
}
