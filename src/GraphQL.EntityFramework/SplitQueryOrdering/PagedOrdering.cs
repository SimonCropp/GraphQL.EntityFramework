/// <summary>
/// Orders the row limits on the chain of the query itself: the skip and take arguments, the page of
/// a connection, and those a resolver composed.
/// EF adds the key to the ordering of a limit for a split query, but not once it has moved the
/// limit into a subquery, which it does to join a reference navigation the limit does not need.
/// The key is then only in the ordering outside the subquery, after the page has been selected.
/// </summary>
/// <remarks>
/// TODO: Remove when the minimum EF version has the fix, which does the same to the generated SQL.
///  * Issue: https://github.com/dotnet/efcore/issues/39206
///  * Pull request: https://github.com/dotnet/efcore/pull/39687
///  * Commit: https://github.com/dotnet/efcore/commit/69af7468a80d592c78bed3af0130148ccdee9c9a
/// It is in the 12.0-preview1 milestone, and not in 11.0.
/// Split_query_paging_bug_is_still_in_EF and ApplyProjection_does_not_order_an_unordered_query in the
/// tests fail once it is fixed, and go with this, as do the two in SplitQueryLimitTests that have a
/// TODO. The rest of the tests stay, and pass, with EfOrderBy 2.0.1 or higher.
/// Remove with it:
///  * the call in <see cref="SplitQueryOrdering.Apply{TItem}"/>, where the ordering that
///    <see cref="SubqueryOrdering"/> applies stays
///  * the limitFollows parameter of <see cref="SplitQueryOrdering.Apply{TItem}"/> and
///    <see cref="IncludeAppender.ApplyProjection{TDbContext, TItem}"/>, and where it is passed
///  * the first two notes of Ordering of split queries in docs/mdsource/configuration.source.md
/// Keep <see cref="SubqueryOrdering"/>, which the fix does not cover.
/// </remarks>
static class PagedOrdering
{
    public static Expression Apply(Expression expression, TotalOrdering ordering, bool limitFollows, bool callerComposes)
    {
        expression = OrderLimits(expression, ordering);
        if (limitFollows)
        {
            return ordering.Order(expression);
        }

        // An ordering is not added to a query that has none, since when the caller does not limit
        // it, but ends it with a Single, the ordering does nothing, which can be set to throw
        if (callerComposes)
        {
            return ordering.Extend(expression);
        }

        return expression;
    }

    static Expression OrderLimits(Expression expression, TotalOrdering ordering)
    {
        if (!QueryChain.TryGetNext(expression, out var call, out var source))
        {
            return expression;
        }

        // The innermost first, since a limit relies on the ordering of the one beneath it
        var ordered = OrderLimits(source, ordering);
        if (QueryChain.IsRowLimit(call))
        {
            ordered = ordering.Order(ordered);
        }

        return QueryChain.WithSource(call, ordered);
    }
}
