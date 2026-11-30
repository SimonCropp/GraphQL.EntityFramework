using Microsoft.EntityFrameworkCore.Infrastructure;

/// <summary>
/// A split query loads each collection with a statement of its own, and every one of them selects
/// the parents again. Where a row limit selects the parents, and its ordering has ties, the
/// database breaks the ties however suits the plan of that statement, so the statements can select
/// different parents. The rows of a collection are then given to no parent, which EF 11 throws a
/// DbQueryConcurrencyException for and EF 10 returned as empty collections. Retrying does not help,
/// since the plans are the same the next time.
/// A row limit is instead given an ordering with no ties, by adding the key to the end of it.
/// There are two parts, since EF has a fix for only one of them: <see cref="PagedOrdering"/> and
/// <see cref="SubqueryOrdering"/>.
/// </summary>
static class SplitQueryOrdering
{
    /// <param name="data">
    /// Only called when it is needed, since a resolver that builds its own query can have a field
    /// context that a DbContext can not be resolved from.
    /// </param>
    /// <param name="limitFollows">
    /// Whether the caller limits the rows after this, so the limit is not part of the query yet.
    /// TODO: Remove with <see cref="PagedOrdering"/>, when the minimum EF version has the fix.
    ///  * https://github.com/dotnet/efcore/issues/39206
    ///  * https://github.com/dotnet/efcore/pull/39687
    ///  * https://github.com/dotnet/efcore/commit/69af7468a80d592c78bed3af0130148ccdee9c9a
    /// </param>
    /// <param name="callerComposes">
    /// Whether what is done with the query after this is up to a caller that is not known, and so
    /// whether it is split or limited is not.
    /// </param>
    public static IQueryable<TItem> Apply<TItem>(
        IQueryable<TItem> query,
        IModel model,
        Func<DbContext> data,
        bool limitFollows,
        bool callerComposes)
        where TItem : class
    {
        // Not a query of EF, such as a list a resolver returned as a queryable
        if (query.Provider is not IAsyncQueryProvider)
        {
            return query;
        }

        var expression = query.Expression;

        // A single query has only the one statement to select the rows
        if (!callerComposes &&
            !IsSplit(expression, data))
        {
            return query;
        }

        var ordering = new TotalOrdering(model, data);
        expression = new SubqueryOrdering(ordering).Apply(expression);

        // TODO: Remove when the minimum EF version has the fix. PagedOrdering lists what goes with it.
        //       https://github.com/dotnet/efcore/issues/39206
        //       https://github.com/dotnet/efcore/pull/39687
        //       https://github.com/dotnet/efcore/commit/69af7468a80d592c78bed3af0130148ccdee9c9a
        expression = PagedOrdering.Apply(expression, ordering, limitFollows, callerComposes);

        if (expression == query.Expression)
        {
            return query;
        }

        return query.Provider.CreateQuery<TItem>(expression);
    }

    static bool IsSplit(Expression expression, Func<DbContext> data)
    {
        var chosen = SplittingFinder.Find(expression);
        if (chosen is not null)
        {
            return chosen.Value;
        }

        foreach (var extension in data().GetService<IDbContextOptions>().Extensions)
        {
            if (extension is RelationalOptionsExtension relational)
            {
                return relational.QuerySplittingBehavior == QuerySplittingBehavior.SplitQuery;
            }
        }

        return false;
    }

    /// <summary>
    /// EF applies an AsSplitQuery or AsSingleQuery to the whole query wherever it is, such as on
    /// the second query of a union. A query with both is taken to be split.
    /// </summary>
    class SplittingFinder :
        ExpressionVisitor
    {
        bool? split;

        public static bool? Find(Expression expression)
        {
            var finder = new SplittingFinder();
            finder.Visit(expression);
            return finder.split;
        }

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            if (node.Method.DeclaringType == typeof(RelationalQueryableExtensions))
            {
                if (node.Method.Name == nameof(RelationalQueryableExtensions.AsSplitQuery))
                {
                    split = true;
                }
                else if (node.Method.Name == nameof(RelationalQueryableExtensions.AsSingleQuery))
                {
                    split ??= false;
                }
            }

            return base.VisitMethodCall(node);
        }

        protected override Expression VisitMember(MemberExpression node)
        {
            if (CapturedQuery.TryGet(node, out var expression))
            {
                Visit(expression);
                return node;
            }

            return base.VisitMember(node);
        }
    }
}
