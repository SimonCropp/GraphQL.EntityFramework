/// <summary>
/// Adds the key to the end of the ordering of a query, so that no two rows tie.
/// </summary>
class TotalOrdering(IModel model, Func<DbContext> data)
{
    static MethodInfo propertyMethod = typeof(EF).GetMethod(nameof(EF.Property))!;

    static FrozenDictionary<(Type Type, string Name), MethodInfo> orderMethods =
        new[] {typeof(Queryable), typeof(Enumerable)}
            .SelectMany(_ => _.GetMethods())
            .Where(_ => _.Name is "OrderBy" or "OrderByDescending" or "ThenBy" or "ThenByDescending" &&
                        _.GetParameters().Length == 2)
            .ToFrozenDictionary(_ => (_.DeclaringType!, _.Name));

    /// <summary>
    /// Adds the key to the ordering of the query, or orders it by the key when it has none.
    /// </summary>
    public Expression Order(Expression source)
    {
        if (!IsTranslated(source))
        {
            return source;
        }

        if (TryExtend(source, out var extended))
        {
            return extended;
        }

        return AddOrdering(source);
    }

    /// <summary>
    /// Adds the key to the ordering of the query, and leaves it as it is when it has none.
    /// </summary>
    public Expression Extend(Expression source)
    {
        TryExtend(source, out var extended);
        return extended;
    }

    /// <summary>
    /// Whether the rows come from the database. An in memory list that was captured is evaluated
    /// before the query is, and its First is its first item, not the one with the lowest key.
    /// </summary>
    static bool IsTranslated(Expression expression)
    {
        while (QueryChain.TryGetOperator(expression, out _, out var source))
        {
            expression = source;
        }

        if (typeof(IQueryable).IsAssignableFrom(expression.Type))
        {
            return true;
        }

        while (true)
        {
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
                // A row of the query, or a group of them
                case ParameterExpression:
                    return true;
                default:
                    return typeof(IQueryable).IsAssignableFrom(expression.Type);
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

        // Ordered when the limit itself was
        if (QueryChain.IsRowLimit(call))
        {
            return true;
        }

        if (!TryExtend(source, out var extended))
        {
            return false;
        }

        result = QueryChain.WithSource(call, extended);
        return true;
    }

    Expression AddKey(MethodCallExpression ordering)
    {
        var type = ordering.Method.GetGenericArguments()[0];
        var parameter = Expression.Parameter(type, "_");
        HashSet<string>? ordered = null;
        Expression result = ordering;
        foreach (var (path, body) in GetKeys(parameter))
        {
            ordered ??= GetPaths(ordering);
            if (!ordered.Contains(path))
            {
                result = Order(result, "ThenBy", Expression.Lambda(body, parameter));
            }
        }

        return result;
    }

    /// <summary>
    /// Orders a query that has no ordering by its key. Where EfOrderBy configures an ordering for
    /// the entity it is included, since EfOrderBy leaves a query that has an ordering as it is.
    /// Added where EfOrderBy would, which is beneath the operators that project the entity away.
    /// </summary>
    Expression AddOrdering(Expression expression)
    {
        if (QueryChain.TryGetOperator(expression, out var call, out var source) &&
            IsOrderedBeneath(call))
        {
            return QueryChain.WithSource(call, AddOrdering(source));
        }

        var type = GetElementType(expression.Type);
        if (type is null)
        {
            return expression;
        }

        var parameter = Expression.Parameter(type, "_");
        var keys = GetKeys(parameter).ToList();
        if (keys.Count == 0)
        {
            return expression;
        }

        var result = expression;
        var name = "OrderBy";
        foreach (var (selector, descending) in DefaultOrdering.Get(data(), type))
        {
            var lambda = selector;

            // EfOrderBy can be set to reject an ordering that repeats the one it is configured
            // with. It does not see through EF.Property, so the key is always read with that.
            var key = keys.Find(_ => _.Path == GetPath(selector.Body));
            if (key.Body is not null)
            {
                keys.Remove(key);
                lambda = Expression.Lambda(key.Body, parameter);
            }

            result = Order(result, descending ? $"{name}Descending" : name, lambda);
            name = "ThenBy";
        }

        foreach (var (_, body) in keys)
        {
            result = Order(result, name, Expression.Lambda(body, parameter));
            name = "ThenBy";
        }

        return result;
    }

    static bool IsOrderedBeneath(MethodCallExpression call)
    {
        if (call.Method.DeclaringType == typeof(Queryable) ||
            call.Method.DeclaringType == typeof(Enumerable))
        {
            return call.Method.Name == "Select";
        }

        // Include, AsNoTracking, TagWith, and so on, which leave the rows as they are
        return call.Method.DeclaringType == typeof(EntityFrameworkQueryableExtensions) ||
               call.Method.DeclaringType == typeof(RelationalQueryableExtensions);
    }

    static Expression Order(Expression source, string name, LambdaExpression selector)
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
    /// What identifies a row: the key of an entity, the keys of the entities of an anonymous type,
    /// such as what a join selects, or the key of a group.
    /// </summary>
    IEnumerable<(string Path, Expression Body)> GetKeys(Expression instance, string? path = null)
    {
        var type = instance.Type;
        var entity = model.FindEntityType(type);
        if (entity is not null)
        {
            var key = entity.FindPrimaryKey();
            if (key is null)
            {
                yield break;
            }

            foreach (var property in key.Properties)
            {
                // Not a member access, since the key can be a shadow property
                yield return (
                    Combine(path, property.Name),
                    Expression.Call(null, propertyMethod.MakeGenericMethod(property.ClrType), instance, Expression.Constant(property.Name)));
            }

            yield break;
        }

        if (type.IsGenericType &&
            type.GetGenericTypeDefinition() == typeof(IGrouping<,>))
        {
            var key = Expression.Property(instance, "Key");
            if (key.Type.IsValueType ||
                key.Type == typeof(string))
            {
                yield return (Combine(path, "Key"), key);
            }

            yield break;
        }

        if (!type.IsDefined(typeof(CompilerGeneratedAttribute), false))
        {
            yield break;
        }

        foreach (var property in type.GetProperties())
        {
            foreach (var key in GetKeys(Expression.Property(instance, property), Combine(path, property.Name)))
            {
                yield return key;
            }
        }
    }

    /// <summary>
    /// The properties a chain of orderings already orders by.
    /// </summary>
    static HashSet<string> GetPaths(Expression expression)
    {
        var paths = new HashSet<string>();
        while (expression is MethodCallExpression call &&
               QueryChain.IsOrdering(call))
        {
            if (UnwrapQuote(call.Arguments[1]) is LambdaExpression selector &&
                GetPath(selector.Body) is { } path)
            {
                paths.Add(path);
            }

            expression = call.Arguments[0];
        }

        return paths;
    }

    static string? GetPath(Expression expression)
    {
        switch (expression)
        {
            case UnaryExpression { NodeType: ExpressionType.Convert } convert:
                return GetPath(convert.Operand);
            case MemberExpression { Expression: ParameterExpression, Member: var member }:
                return member.Name;
            case MemberExpression { Expression: { } instance, Member: var member }:
                if (GetPath(instance) is { } memberPath)
                {
                    return Combine(memberPath, member.Name);
                }

                return null;
            case MethodCallExpression { Method.Name: nameof(EF.Property), Arguments: [var instance, ConstantExpression { Value: string name }] } call
                when call.Method.DeclaringType == typeof(EF):
                if (instance is ParameterExpression)
                {
                    return name;
                }

                if (GetPath(instance) is { } propertyPath)
                {
                    return Combine(propertyPath, name);
                }

                return null;
            default:
                return null;
        }
    }

    static string Combine(string? path, string name)
    {
        if (path is null)
        {
            return name;
        }

        return $"{path}.{name}";
    }

    static Expression UnwrapQuote(Expression expression)
    {
        if (expression is UnaryExpression { NodeType: ExpressionType.Quote } quote)
        {
            return quote.Operand;
        }

        return expression;
    }

    static Type? GetElementType(Type type)
    {
        if (type.IsGenericType &&
            type.GetGenericTypeDefinition() == typeof(IEnumerable<>))
        {
            return type.GetGenericArguments()[0];
        }

        return type.GetInterfaces()
            .FirstOrDefault(_ => _.IsGenericType &&
                                 _.GetGenericTypeDefinition() == typeof(IEnumerable<>))
            ?.GetGenericArguments()[0];
    }
}
