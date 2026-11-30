using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;

/// <summary>
/// A split query loads each collection with a statement of its own, and every one of them selects
/// the parents again. Where a row limit selects the parents, and its ordering has ties, the
/// database breaks the ties however suits the plan of that statement, so the statements can select
/// different parents. The rows of a collection are then given to no parent, which EF 11 throws a
/// DbQueryConcurrencyException for and EF 10 returned as empty collections. Retrying does not help,
/// since the plans are the same the next time.
/// A row limit is instead given an ordering with no ties, by adding the key to the end of it. Where
/// that can not be done, such as for a row that has no key, the query is not split.
/// There are two parts, since EF has a fix for only one of them: <see cref="PagedOrdering"/> and
/// <see cref="SubqueryOrdering"/>.
/// </summary>
static class SplitQueryOrdering
{
    static MethodInfo asSingleQueryMethod = typeof(RelationalQueryableExtensions)
        .GetMethod(nameof(RelationalQueryableExtensions.AsSingleQuery))!;

    /// <param name="data">
    /// Only called when it is needed, since a resolver that builds its own query can have a field
    /// context that a DbContext can not be resolved from. Null when one can not be. A limit that
    /// needs it is then left as it is, and the query is not split.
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
    /// <param name="loadsCollection">
    /// Whether the query can load a collection once it is complete. One that loads none has the one
    /// statement however it is executed. Only called when a limit could not be ordered.
    /// </param>
    public static IQueryable<TItem> Apply<TItem>(
        IQueryable<TItem> query,
        IModel model,
        Func<DbContext?> data,
        bool limitFollows,
        bool callerComposes,
        Func<bool> loadsCollection)
        where TItem : class
    {
        // Not a query of EF, such as a list a resolver returned as a queryable
        if (query.Provider is not IAsyncQueryProvider)
        {
            return query;
        }

        var expression = query.Expression;

        // A single query has only the one statement to select the rows
        if (!CanBeSplit(expression, model, data, callerComposes))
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

        // With only the one statement, there is no other for it to disagree with. A query that loads
        // no collection has only the one as it is, and AsSingleQuery would do nothing to it.
        if ((ordering.IsUndetermined ||
             NondeterminismFinder.Find(expression)) &&
            loadsCollection())
        {
            expression = Expression.Call(null, asSingleQueryMethod.MakeGenericMethod(typeof(TItem)), expression);
        }

        if (expression == query.Expression)
        {
            return query;
        }

        return query.Provider.CreateQuery<TItem>(expression);
    }

    static bool CanBeSplit(Expression expression, IModel model, Func<DbContext?> data, bool callerComposes)
    {
        var chosen = SplittingFinder.Find(expression);
        if (chosen is not null)
        {
            return chosen.Value;
        }

        // The caller can still call AsSplitQuery, where the provider has it. The options of the context
        // are not looked at, since a DbContext can not always be resolved for a caller that composes.
        if (callerComposes ||
            data() is not { } context)
        {
            return IsRelational(model);
        }

        foreach (var extension in context.GetService<IDbContextOptions>().Extensions)
        {
            if (extension is RelationalOptionsExtension relational)
            {
                return relational.QuerySplittingBehavior == QuerySplittingBehavior.SplitQuery;
            }
        }

        return false;
    }

    // A model that a context has not initialized has no type mappings
    static bool IsRelational(IModel model) =>
        model.GetEntityTypes()
            .SelectMany(_ => _.GetProperties())
            .Select(_ => _.FindTypeMapping())
            .FirstOrDefault(_ => _ is not null) is null or RelationalTypeMapping;

    /// <summary>
    /// A value that is different each time a statement is executed, which no ordering can make up for.
    /// </summary>
    class NondeterminismFinder :
        ExpressionVisitor
    {
        bool found;

        public static bool Find(Expression expression)
        {
            var finder = new NondeterminismFinder();
            finder.Visit(expression);
            return finder.found;
        }

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            found |= node.Method.DeclaringType == typeof(Guid) &&
                     node.Method.Name is nameof(Guid.NewGuid) or nameof(Guid.CreateVersion7) ||
                     node.Method.DeclaringType == typeof(DbFunctionsExtensions) &&
                     node.Method.Name == nameof(DbFunctionsExtensions.Random);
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
