/// <summary>
/// Adds the key to the end of the ordering of a query, so that no two rows tie.
/// </summary>
class TotalOrdering(IModel model, Func<DbContext?> data)
{
    static FrozenDictionary<(Type Type, string Name), MethodInfo> orderMethods =
        new[] {typeof(Queryable), typeof(Enumerable)}
            .SelectMany(_ => _.GetMethods())
            .Where(_ => _.Name is "OrderBy" or "OrderByDescending" or "ThenBy" or "ThenByDescending" &&
                        _.GetParameters().Length == 2)
            .ToFrozenDictionary(_ => (_.DeclaringType!, _.Name));

    RowIdentity identity = new(model);

    /// <summary>
    /// Whether there was a limit that could not be given an ordering with no ties.
    /// </summary>
    public bool IsUndetermined { get; private set; }

    /// <summary>
    /// Adds the key to the ordering of the query, or orders it by the key when it has none.
    /// </summary>
    public Expression Order(Expression source)
    {
        switch (GetOrigin(source))
        {
            case Origin.Database:
                if (TryExtend(source, out var extended))
                {
                    return extended;
                }

                return AddOrdering(source);
            case Origin.Position:
                if (TryExtend(source, out var positional) ||
                    !QueryChain.IsReordered(source))
                {
                    return positional;
                }

                return AddOrdering(source);
            case Origin.Memory:
                // EF can also send the list to the database, and then the order it is in is only that
                // of the list until something reorders it
                IsUndetermined |= QueryChain.IsReordered(source);
                return source;
            default:
                IsUndetermined = true;
                return source;
        }
    }

    /// <summary>
    /// Adds the key to the ordering of the query, and leaves it as it is when it has none.
    /// </summary>
    public Expression Extend(Expression source)
    {
        // There is no limit yet, so nothing that has to be determined
        var isUndetermined = IsUndetermined;
        TryExtend(source, out var extended);
        IsUndetermined = isUndetermined;
        return extended;
    }

    /// <summary>
    /// Writes a MinBy or MaxBy out as the ordering and First that EF makes of it, since there is
    /// nowhere in it to add the key.
    /// </summary>
    /// <remarks>
    /// EF 12 orders a nullable selector differently, and keeps the ordering beneath to break a tie, so
    /// this has to change with it. The MinBy and MaxBy cases of Rows_are_unchanged in the tests fail
    /// until it does.
    /// </remarks>
    public Expression OrderMinMaxBy(MethodCallExpression call)
    {
        var source = call.Arguments[0];
        if (GetOrigin(source) is Origin.Memory or Origin.Unknown ||
            QueryChain.GetLambda(call.Arguments[1]) is not { } selector)
        {
            IsUndetermined = true;
            return call;
        }

        // Replaced by the ordering of the operator
        while (source is MethodCallExpression beneath &&
               (QueryChain.IsOrdering(beneath) || QueryChain.IsClosedOrdering(beneath)))
        {
            source = beneath.Arguments[0];
        }

        var name = call.Method.Name == "MinBy" ? "OrderBy" : "OrderByDescending";
        var ordered = Order(source, name, selector);
        var extended = AddKey(ordered);
        // Selects the same row every time as it is, or there is no key to add
        if (extended == ordered)
        {
            return call;
        }

        var type = call.Method.GetGenericArguments()[0];
        var canBeNull = !type.IsValueType || Nullable.GetUnderlyingType(type) is not null;
        return Expression.Call(
            call.Method.DeclaringType!,
            canBeNull ? "FirstOrDefault" : "First",
            [type],
            extended);
    }

    enum Origin
    {
        Database,
        // A list that was captured. It is evaluated before the query is, and its First is its first
        // item, not the one with the lowest key.
        Memory,
        // A collection that has an order of its own
        Position,
        Unknown
    }

    Origin GetOrigin(Expression expression)
    {
        while (expression.Type != typeof(string) &&
               QueryChain.TryGetOperator(expression, out _, out var source))
        {
            expression = source;
        }

        // The characters of a string are in the order they are in, whatever the string was made from
        if (expression.Type == typeof(string))
        {
            return Origin.Position;
        }

        if (IsRoot(expression))
        {
            return Origin.Database;
        }

        // Evaluated by EF, the same as a list that was captured is
        if (CapturedQuery.IsOfDatabase(expression) == false)
        {
            return Origin.Memory;
        }

        var isOfRow = IsOfRow(expression);

        // Could result in either. What a method returns, and any other query that is not a root, can be
        // a query of the database or a list, and which is not known until EF evaluates it.
        if (!isOfRow &&
            (expression is MethodCallExpression ||
             typeof(IQueryable).IsAssignableFrom(expression.Type)))
        {
            return Origin.Unknown;
        }

        var element = QueryChain.GetElementType(expression.Type);
        if (element is null ||
            !isOfRow)
        {
            return Origin.Memory;
        }

        return identity.IsPositional(expression, element) switch
        {
            true => Origin.Position,
            false => Origin.Database,
            null => Origin.Unknown
        };
    }

    /// <summary>
    /// Whether an expression is a query of the database, such as a DbSet, the Set of a DbContext, or SQL.
    /// </summary>
    static bool IsRoot(Expression expression)
    {
        if (!typeof(IQueryable).IsAssignableFrom(expression.Type))
        {
            return false;
        }

        if (expression is MethodCallExpression call)
        {
            return typeof(DbContext).IsAssignableFrom(call.Object?.Type) ||
                   call.Method.DeclaringType == typeof(RelationalDatabaseFacadeExtensions);
        }

        return expression is QueryRootExpression ||
               CapturedQuery.IsOfDatabase(expression) == true;
    }

    /// <summary>
    /// Whether an expression is of a row of the query, or of a group of them, or of a row that a limit
    /// selected from a query of the database.
    /// </summary>
    static bool IsOfRow(Expression expression)
    {
        while (true)
        {
            // Before a member is read through, since a DbSet that was captured is a member
            if (IsRoot(expression))
            {
                return true;
            }

            switch (expression)
            {
                case MemberExpression { Expression: { } instance }:
                    expression = instance;
                    continue;
                case UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.TypeAs } unary:
                    expression = unary.Operand;
                    continue;
                // EF.Property for a navigation, and a navigation of the row another limit selected
                case MethodCallExpression { Object: null, Arguments.Count: > 0 } call:
                    expression = call.Arguments[0];
                    continue;
                case ParameterExpression:
                    return true;
                default:
                    return false;
            }
        }
    }

    /// <summary>
    /// Adds the key to the ordering the query has. False, with the query as it is, when it has none.
    /// </summary>
    bool TryExtend(Expression expression, out Expression result)
    {
        result = expression;
        if (!QueryChain.TryGetOperator(expression, out var call, out var source) ||
            QueryChain.LosesOrdering(call))
        {
            return false;
        }

        if (QueryChain.IsOrdering(call))
        {
            result = AddKey(call);
            return true;
        }

        // A limit was ordered when it was reached itself
        if (QueryChain.IsClosedOrdering(call) ||
            QueryChain.IsRowLimit(call))
        {
            return true;
        }

        if (!TryExtend(source, out var extended))
        {
            return false;
        }

        // The rows that were made from the same one tie, and an ordering of those would replace this one
        if (Multiplies(call))
        {
            IsUndetermined = true;
        }

        result = QueryChain.WithSource(call, extended);
        return true;
    }

    /// <summary>
    /// Whether an operator can make more than one row from a row of the query it is applied to.
    /// </summary>
    bool Multiplies(MethodCallExpression call)
    {
        if (!QueryChain.IsLinq(call))
        {
            return false;
        }

        switch (call.Method.Name)
        {
            case "SelectMany" or "RightJoin" or "FullJoin":
                return true;
            case "Join" or "LeftJoin":
                return QueryChain.GetLambda(call.Arguments[3]) is not { } key ||
                       !identity.IsIdentity(call.Arguments[1], key);
            default:
                return false;
        }
    }

    MethodCallExpression AddKey(MethodCallExpression ordering)
    {
        if (StartsClosed(ordering))
        {
            return ordering;
        }

        var parameter = Expression.Parameter(ordering.Method.GetGenericArguments()[0], "_");
        var key = identity.Get(ordering.Arguments[0], parameter);
        if (key is null)
        {
            IsUndetermined = true;
            return ordering;
        }

        var ordered = GetPaths(ordering);
        var result = ordering;
        foreach (var body in key)
        {
            if (!MemberPath.TryGet(body, out _, out var path) ||
                !ordered.Contains(path))
            {
                result = Order(result, "ThenBy", Expression.Lambda(body, parameter));
            }
        }

        return result;
    }

    static bool StartsClosed(MethodCallExpression ordering)
    {
        Expression expression = ordering;
        while (expression is MethodCallExpression call &&
               QueryChain.IsOrdering(call))
        {
            expression = call.Arguments[0];
        }

        return expression is MethodCallExpression first &&
               QueryChain.IsClosedOrdering(first);
    }

    /// <summary>
    /// Orders a query that has no ordering by its key. Where EfOrderBy configures an ordering for
    /// the entity it is included, since EfOrderBy leaves a query that has an ordering as it is.
    /// Added where EfOrderBy would, which is beneath the operators that project the entity away.
    /// </summary>
    Expression AddOrdering(Expression expression)
    {
        var isOperator = QueryChain.TryGetOperator(expression, out var call, out var source);
        if (isOperator &&
            IsOrderedBeneath(call!))
        {
            return QueryChain.WithSource(call!, AddOrdering(source!));
        }

        var type = QueryChain.GetElementType(expression.Type)!;
        var parameter = Expression.Parameter(type, "_");
        var key = identity.Get(expression, parameter);
        if (key is null)
        {
            // What was filtered can still have the key that was projected away
            if (isOperator &&
                QueryChain.IsLinq(call!) &&
                call!.Method.Name == "Where")
            {
                return QueryChain.WithSource(call, AddOrdering(source!));
            }

            IsUndetermined = true;
            return expression;
        }

        // Without it, which rows the limit selects once EfOrderBy has ordered it is not known, so it is
        // left for EfOrderBy to order
        if (!TryGetDefaultOrdering(type, out var defaultOrdering))
        {
            IsUndetermined = true;
            return expression;
        }

        var result = expression;
        var name = "OrderBy";
        foreach (var (selector, descending) in defaultOrdering)
        {
            var lambda = selector;

            // EfOrderBy can be set to reject an ordering that repeats the one it is configured
            // with. It does not see through EF.Property, so the key is always read with that.
            if (MemberPath.TryGet(selector.Body, out _, out var path) &&
                key.Find(_ => MemberPath.TryGet(_, out var _, out var keyPath) && keyPath == path) is { } body)
            {
                key.Remove(body);
                lambda = Expression.Lambda(body, parameter);
            }

            result = Order(result, descending ? $"{name}Descending" : name, lambda);
            name = "ThenBy";
        }

        foreach (var body in key)
        {
            result = Order(result, name, Expression.Lambda(body, parameter));
            name = "ThenBy";
        }

        return result;
    }

    /// <summary>
    /// The ordering EfOrderBy applies to an entity when a query of it has none. False when it can not
    /// be read, which is when there is no DbContext to read it from.
    /// </summary>
    bool TryGetDefaultOrdering(Type type, out List<(LambdaExpression Selector, bool Descending)> ordering)
    {
        ordering = [];

        // Only an entity has one, so the DbContext is not asked for when the rows are anything else
        if (model.FindEntityType(type) is null)
        {
            return true;
        }

        if (data() is not { } context)
        {
            return false;
        }

        ordering = DefaultOrdering.Get(context, type);
        return true;
    }

    static bool IsOrderedBeneath(MethodCallExpression call)
    {
        if (QueryChain.IsLinq(call))
        {
            // EF reverses the ordering that is beneath a Reverse, and rejects one that has none
            return call.Method.Name is "Select" or "Reverse";
        }

        // Include, AsNoTracking, TagWith, and so on, which leave the rows as they are. Not FromSql, which
        // is given the DbSet the rows are of rather than a query of them, so nothing can go beneath it.
        return (call.Method.DeclaringType == typeof(EntityFrameworkQueryableExtensions) ||
                call.Method.DeclaringType == typeof(RelationalQueryableExtensions)) &&
               !IsOfDbSet(call);
    }

    static bool IsOfDbSet(MethodCallExpression call)
    {
        var type = call.Method.GetParameters()[0].ParameterType;
        return type.IsGenericType &&
               type.GetGenericTypeDefinition() == typeof(DbSet<>);
    }

    static MethodCallExpression Order(Expression source, string name, LambdaExpression selector)
    {
        var type = typeof(Enumerable);
        Expression argument = selector;
        if (typeof(IQueryable).IsAssignableFrom(source.Type))
        {
            type = typeof(Queryable);
            argument = Expression.Quote(selector);
        }

        var method = orderMethods[(type, name)].MakeGenericMethod(selector.Parameters[0].Type, selector.ReturnType);
        return Expression.Call(null, method, source, argument);
    }

    /// <summary>
    /// The paths a chain of orderings already orders by.
    /// </summary>
    static HashSet<string> GetPaths(Expression expression)
    {
        var paths = new HashSet<string>();
        while (expression is MethodCallExpression call &&
               QueryChain.IsOrdering(call))
        {
            if (QueryChain.GetLambda(call.Arguments[1]) is { } selector &&
                MemberPath.TryGet(selector.Body, out _, out var path))
            {
                paths.Add(path);
            }

            expression = call.Arguments[0];
        }

        return paths;
    }
}
