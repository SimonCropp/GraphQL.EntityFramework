/// <summary>
/// What tells one row of a query from another, as expressions the query can be ordered by. Two rows
/// that have the same identity are the same, so it does not matter which of them is selected.
/// </summary>
class RowIdentity(IModel model)
{
    static MethodInfo propertyMethod = typeof(EF).GetMethod(nameof(EF.Property))!;

    static FrozenSet<Type> valueTypes =
    [
        typeof(string),
        typeof(decimal),
        typeof(Guid),
        typeof(DateTime),
        typeof(DateTimeOffset),
        typeof(Date),
        typeof(Time),
        typeof(TimeSpan)
    ];

    /// <summary>
    /// The identity of <paramref name="row"/>, which is a row of <paramref name="source"/>. Null when
    /// it has none, or has one that can not be ordered by.
    /// </summary>
    public List<Expression>? Get(Expression source, Expression row)
    {
        var type = row.Type;
        if (IsEntity(type))
        {
            // One that a lambda constructed has only what the lambda gave it, which might not be the key
            if (IsConstructed(source))
            {
                return GetProjected(source, row);
            }

            return GetKey(row);
        }

        if (IsGrouping(type))
        {
            return GetValues(Expression.Property(row, "Key"));
        }

        if (IsValue(type))
        {
            return [row];
        }

        return GetProjected(source, row);
    }

    /// <summary>
    /// Whether the elements of a collection have an order of their own, so that an operator such as
    /// First selects the same one every time. Null when that can not be told.
    /// </summary>
    public bool? IsPositional(Expression collection, Type element)
    {
        if (IsEntity(element))
        {
            // A document, which is an array. Ordering it by the key EF makes up for an element does
            // not result in the order of the array.
            return model.FindEntityTypes(element).Any(_ => _.IsMappedToJson());
        }

        // The rows of a group, or of a group join
        if (collection is ParameterExpression)
        {
            return false;
        }

        // A collection of values, or of complex types, that is stored in a column of the entity
        if (collection is MemberExpression { Expression: { } instance } &&
            IsEntity(instance.Type))
        {
            return true;
        }

        return null;
    }

    /// <summary>
    /// Whether a selector reads the whole of the identity of a row, so no two rows result in the same value.
    /// </summary>
    public bool IsIdentity(Expression source, LambdaExpression selector) =>
        MemberPath.TryGet(selector.Body, out var row, out var path) &&
        Get(source, row) is [var identity] &&
        MemberPath.TryGet(identity, out _, out var identityPath) &&
        path == identityPath;

    bool IsEntity(Type type) =>
        model.FindEntityTypes(type).Any();

    static bool IsGrouping(Type type) =>
        type.IsGenericType &&
        type.GetGenericTypeDefinition() == typeof(IGrouping<,>);

    static bool IsValue(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        return type.IsPrimitive ||
               type.IsEnum ||
               valueTypes.Contains(type);
    }

    List<Expression>? GetKey(Expression row)
    {
        // There is more than one when it is an owned type with more than one owner
        var keys = model.FindEntityTypes(row.Type)
            .Select(_ => _.IsMappedToJson() ? null : _.FindPrimaryKey())
            .ToList();
        var first = keys[0];
        if (first is null ||
            !keys.All(_ => _ is not null &&
                           _.Properties.Select(_ => (_.Name, _.ClrType)).SequenceEqual(first.Properties.Select(_ => (_.Name, _.ClrType)))))
        {
            return null;
        }

        // Not a member access, since the key can be a shadow property
        return first.Properties
            .Select(Expression (_) => Expression.Call(
                null,
                propertyMethod.MakeGenericMethod(_.ClrType),
                row,
                Expression.Constant(_.Name)))
            .ToList();
    }

    /// <summary>
    /// Every value in something that is known to be in the SQL, such as the key of a group.
    /// </summary>
    List<Expression>? GetValues(Expression instance)
    {
        var type = instance.Type;
        if (IsEntity(type))
        {
            return GetKey(instance);
        }

        if (IsValue(type))
        {
            return [instance];
        }

        if (!type.IsDefined(typeof(CompilerGeneratedAttribute), false))
        {
            return null;
        }

        return Combine(type.GetProperties().Select(_ => GetValues(Expression.Property(instance, _))));
    }

    /// <summary>
    /// The identity of a row that a lambda made, which is that of the rows it made it from. Null when
    /// the lambda did not keep the whole of that.
    /// </summary>
    List<Expression>? GetProjected(Expression source, Expression row)
    {
        if (!TryGetProjection(source, out var projection, out var rows, out var combined) ||
            GetMembers(projection.Body) is not { } members)
        {
            return null;
        }

        // The rows of two queries, or one for several that have the same values, so it is the values
        // that identify it. EF requires that they are all in the SQL.
        if (combined)
        {
            return Combine(members.Select(_ => GetValues(Expression.MakeMemberAccess(row, _.Member))));
        }

        var identity = Combine(rows.Select(_ => GetBeneath(_.Value, _.Key)));
        if (identity is null)
        {
            return null;
        }

        return Combine(identity.Select(_ => ReadThrough(members, row, _)));
    }

    List<Expression>? GetBeneath(Expression? source, Expression row)
    {
        // The key of a group, which is not the row of a query
        if (source is null)
        {
            return GetValues(row);
        }

        return Get(source, row);
    }

    /// <summary>
    /// The lambda that made the rows of a query, and the query that each of its parameters is a row of.
    /// </summary>
    static bool TryGetProjection(
        Expression source,
        [NotNullWhen(true)] out LambdaExpression? projection,
        out Dictionary<ParameterExpression, Expression?> rows,
        out bool combined)
    {
        rows = [];
        combined = false;
        projection = null;
        while (QueryChain.TryGetOperator(source, out var call, out var beneath))
        {
            var name = QueryChain.IsLinq(call) ? call.Method.Name : "";
            var arguments = call.Arguments;
            switch (name)
            {
                case "Select":
                    projection = QueryChain.GetLambda(arguments[1]);
                    if (projection is not { Parameters.Count: 1 })
                    {
                        return false;
                    }

                    rows.Add(projection.Parameters[0], beneath);
                    return true;
                case "SelectMany":
                    projection = QueryChain.GetLambda(arguments[^1]);
                    if (arguments.Count != 3 ||
                        projection is not { Parameters.Count: 2 } ||
                        QueryChain.GetLambda(arguments[1]) is not { } collection)
                    {
                        return false;
                    }

                    rows.Add(projection.Parameters[0], beneath);
                    rows.Add(projection.Parameters[1], collection.Body);
                    return true;
                case "Join" or "LeftJoin" or "RightJoin" or "FullJoin" or "GroupJoin":
                    projection = QueryChain.GetLambda(arguments[4]);
                    if (projection is null)
                    {
                        return false;
                    }

                    rows.Add(projection.Parameters[0], beneath);
                    // The rows a group join gives to the lambda are those that go with the first
                    if (name != "GroupJoin")
                    {
                        rows.Add(projection.Parameters[1], arguments[1]);
                    }

                    return true;
                case "GroupBy":
                    projection = QueryChain.GetLambda(arguments[^1]);
                    if (projection is not { Parameters.Count: 2 })
                    {
                        return false;
                    }

                    rows.Add(projection.Parameters[0], null);
                    return true;
            }

            combined |= QueryChain.LosesOrdering(call);
            source = beneath;
        }

        return false;
    }

    /// <summary>
    /// Whether the rows of a query were constructed by a lambda, such as with new Entity { ... }, rather
    /// than read from the database.
    /// </summary>
    static bool IsConstructed(Expression source) =>
        TryGetProjection(source, out var projection, out _, out _) &&
        projection.Body is NewExpression or MemberInitExpression;

    static List<(MemberInfo Member, Expression Value)>? GetMembers(Expression body)
    {
        switch (body)
        {
            case NewExpression { Members: { } members } construct:
                return members.Zip(construct.Arguments).ToList();
            case MemberInitExpression { NewExpression.Arguments.Count: 0 } initialize
                when initialize.Bindings.All(_ => _ is MemberAssignment):
                return initialize.Bindings
                    .Select(_ => (_.Member, ((MemberAssignment) _).Expression))
                    .ToList();
            default:
                return null;
        }
    }

    /// <summary>
    /// Has an expression of a row that was projected read it from the projection instead. Null when
    /// the projection does not have it.
    /// </summary>
    static List<Expression>? ReadThrough(List<(MemberInfo Member, Expression Value)> members, Expression projection, Expression expression)
    {
        if (!MemberPath.TryGet(expression, out var row, out var path))
        {
            return null;
        }

        foreach (var (member, value) in members)
        {
            if (MemberPath.TryGet(value, out var valueRow, out var valuePath) &&
                valueRow == row &&
                valuePath == path)
            {
                return [Expression.MakeMemberAccess(projection, member)];
            }
        }

        // The projection can have the row itself, or a part of it
        switch (expression)
        {
            case MemberExpression { Expression: { } instance } member:
                if (ReadThrough(members, projection, instance) is [var memberInstance] &&
                    memberInstance.Type == instance.Type)
                {
                    return [member.Update(memberInstance)];
                }

                return null;
            case MethodCallExpression { Arguments: [var instance, var name] } property:
                if (ReadThrough(members, projection, instance) is [var propertyInstance] &&
                    propertyInstance.Type == instance.Type)
                {
                    return [property.Update(null, [propertyInstance, name])];
                }

                return null;
            default:
                return null;
        }
    }

    // Null when any of them are
    static List<Expression>? Combine(IEnumerable<List<Expression>?> parts)
    {
        var result = new List<Expression>();
        foreach (var part in parts)
        {
            if (part is null)
            {
                return null;
            }

            result.AddRange(part);
        }

        return result;
    }
}
