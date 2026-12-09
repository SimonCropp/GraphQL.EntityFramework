/// <summary>
/// Checks the paths a field's where and orderBy follow, before they are applied, with the rule of
/// the request's <see cref="Filters{TDbContext}"/>: the one passed to
/// <see cref="Filters{TDbContext}.CheckArgumentPaths"/>, or the default. The parsed arguments are
/// checked, so values given inline and through variables are treated the same.
/// </summary>
static class ArgumentGuard
{
    /// <summary>
    /// The field's own where and orderBy, which apply to <paramref name="entity"/>.
    /// </summary>
    public static void Check<TDbContext>(
        IResolveFieldContext context,
        Filters<TDbContext>? filters,
        IModel model,
        IReadOnlyDictionary<Type, List<string>> keyNames,
        Type entity)
        where TDbContext : DbContext
    {
        if (filters is not { ChecksPaths: true } ||
            !ArgumentReader.HasArguments(context))
        {
            return;
        }

        ArgumentReader.TryReadWhere(context, out var wheres);
        var orderBys = ArgumentReader.ReadOrderBy(context);
        Check(context, filters, model, keyNames, entity, wheres, orderBys);
    }

    public static void Check<TDbContext>(
        IResolveFieldContext context,
        Filters<TDbContext> filters,
        IModel model,
        IReadOnlyDictionary<Type, List<string>> keyNames,
        Type entity,
        IReadOnlyCollection<WhereExpression> wheres,
        IReadOnlyCollection<OrderBy> orderBys)
        where TDbContext : DbContext
    {
        if (wheres.Count == 0 &&
            orderBys.Count == 0)
        {
            return;
        }

        var walker = new Walker<TDbContext>(context, filters, model, keyNames, entity);
        foreach (var where in wheres)
        {
            walker.Where(where, entity, []);
        }

        foreach (var orderBy in orderBys)
        {
            var steps = new List<ArgumentPathStep>();
            walker.Append(steps, entity, orderBy.Path);
            walker.Check(ArgumentKind.OrderBy, steps, null);
        }
    }

    class Walker<TDbContext>(
        IResolveFieldContext context,
        Filters<TDbContext> filters,
        IModel model,
        IReadOnlyDictionary<Type, List<string>> keyNames,
        Type entity)
        where TDbContext : DbContext
    {
        /// <summary>
        /// and, or, not, and the members of a reference navigation, whose paths already start with
        /// the navigation's name, are relative to <paramref name="type"/>. A collection quantifier's
        /// path ends at the collection, and the expressions inside it are relative to the item type.
        /// </summary>
        public void Where(WhereExpression expression, Type type, List<ArgumentPathStep> prefix)
        {
            if (expression.Quantifier is null &&
                expression.GroupedExpressions is { Length: > 0 } grouped)
            {
                foreach (var item in grouped)
                {
                    Where(item, type, prefix);
                }

                return;
            }

            var steps = new List<ArgumentPathStep>(prefix);
            var reached = Append(steps, type, expression.Path);
            if (expression.Quantifier is null)
            {
                Check(ArgumentKind.Where, steps, expression.Comparison);
                return;
            }

            if (expression.GroupedExpressions is not { Length: > 0 } items)
            {
                // A quantifier with nothing inside it compares nothing
                Check(ArgumentKind.Where, steps, null);
                return;
            }

            foreach (var item in items)
            {
                Where(item, reached, steps);
            }
        }

        /// <summary>
        /// Adds the members of <paramref name="path"/> to <paramref name="steps"/>, and returns the
        /// type reached.
        /// </summary>
        public Type Append(List<ArgumentPathStep> steps, Type type, string path)
        {
            if (path.Length == 0)
            {
                return type;
            }

            var current = type;
            foreach (var name in path.Split('.'))
            {
                // The input types only produce paths of members they expose, so anything else is
                // refused rather than let through unchecked
                var member = EntityShape.Find(model, current, name) ??
                             throw new ExecutionError($"Unknown member {name} of {current.Name}.");
                // One property of a composite key is not the key: comparing it matches every
                // entity that shares that part
                var isKey = keyNames.TryGetValue(current, out var keys) &&
                            keys is [var key] &&
                            key == name;
                steps.Add(new(
                    current,
                    name,
                    member.Type,
                    IsNavigation: member.Kind != MemberKind.Scalar,
                    IsCollection: member.Kind == MemberKind.Collection,
                    isKey));
                current = member.Type;
            }

            return current;
        }

        public void Check(ArgumentKind kind, List<ArgumentPathStep> steps, Comparison? comparison)
        {
            var message = filters.CheckPath(context, new(kind, entity, steps, comparison));
            if (message is not null)
            {
                throw new ExecutionError(message);
            }
        }
    }
}
