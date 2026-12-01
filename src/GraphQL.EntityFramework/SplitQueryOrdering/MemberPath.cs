/// <summary>
/// The names of the members an expression reads to get from a row to a value, such as Category.Name.
/// It is empty for the row itself. A member and an EF.Property of the same name are the same path.
/// </summary>
static class MemberPath
{
    public static bool TryGet(Expression expression, [NotNullWhen(true)] out ParameterExpression? row, [NotNullWhen(true)] out string? path)
    {
        while (true)
        {
            switch (expression)
            {
                case ParameterExpression parameter:
                    row = parameter;
                    path = "";
                    return true;
                case UnaryExpression
                {
                    NodeType: ExpressionType.Convert
                } convert:
                    expression = convert.Operand;
                    continue;
                case MemberExpression
                {
                    Expression: { } instance,
                    Member.Name: var name
                }:
                    return TryGetMember(instance, name, out row, out path);
                case MethodCallExpression
                {
                    Method.Name: nameof(EF.Property),
                    Arguments:
                    [
                        var instance,
                        ConstantExpression
                        {
                            Value: string name
                        }
                    ]
                } call when call.Method.DeclaringType == typeof(EF):
                    return TryGetMember(instance, name, out row, out path);
                default:
                    row = null;
                    path = null;
                    return false;
            }
        }
    }

    static bool TryGetMember(
        Expression instance,
        string name,
        [NotNullWhen(true)] out ParameterExpression? row,
        [NotNullWhen(true)] out string? path)
    {
        if (!TryGet(instance, out row, out path))
        {
            return false;
        }

        path = path.Length == 0 ? name : $"{path}.{name}";
        return true;
    }
}
