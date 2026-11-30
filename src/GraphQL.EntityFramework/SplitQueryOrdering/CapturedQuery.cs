/// <summary>
/// A query held by a variable, or a member of one, that a lambda captured. It is a member access in
/// the expression of the lambda, and EF replaces it with the query.
/// </summary>
static class CapturedQuery
{
    public static bool TryGet(MemberExpression node, [NotNullWhen(true)] out Expression? expression)
    {
        expression = null;
        if (!typeof(IQueryable).IsAssignableFrom(node.Type) ||
            !TryEvaluate(node, out var value) ||
            value is not IQueryable { Provider: IAsyncQueryProvider } queryable)
        {
            return false;
        }

        expression = queryable.Expression;
        return expression != node;
    }

    /// <summary>
    /// Whether a captured query is one of EF, rather than a list that was made queryable. Null when it was
    /// not captured.
    /// </summary>
    public static bool? IsOfDatabase(Expression expression)
    {
        if (TryEvaluate(expression, out var value) &&
            value is IQueryable queryable)
        {
            return queryable.Provider is IAsyncQueryProvider;
        }

        return null;
    }

    static bool TryEvaluate(Expression? expression, out object? value)
    {
        value = null;
        switch (expression)
        {
            case ConstantExpression constant:
                value = constant.Value;
                return true;
            case MemberExpression member:
                object? instance = null;
                if (member.Expression is not null &&
                    (!TryEvaluate(member.Expression, out instance) || instance is null))
                {
                    return false;
                }

                if (member.Member is FieldInfo field)
                {
                    value = field.GetValue(instance);
                    return true;
                }

                if (member.Member is PropertyInfo property)
                {
                    value = property.GetValue(instance);
                    return true;
                }

                return false;
            default:
                return false;
        }
    }
}
