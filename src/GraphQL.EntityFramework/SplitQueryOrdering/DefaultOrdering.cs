using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;

/// <summary>
/// The ordering EfOrderBy applies to an entity when a query of it has none. EfOrderBy applies it
/// when the query is compiled, so it is not in the expression of the query before then, and does
/// not apply it to a query that has been given an ordering. It removes its configuration from the
/// model, so it is read from what its interceptor does to a query of nothing but the entity.
/// No other interceptor is asked, since one can reject a query, such as for having no limit.
/// </summary>
static class DefaultOrdering
{
    static ConcurrentDictionary<(Type Context, Type Entity), IReadOnlyList<(LambdaExpression Selector, bool Descending)>> cache = new();

    public static IReadOnlyList<(LambdaExpression Selector, bool Descending)> Get(DbContext data, Type type)
    {
        var key = (data.GetType(), type);
        if (cache.TryGetValue(key, out var ordering))
        {
            return ordering;
        }

        return cache.GetOrAdd(key, Read(data, type));
    }

    static List<(LambdaExpression Selector, bool Descending)> Read(DbContext data, Type type)
    {
        var ordering = new List<(LambdaExpression Selector, bool Descending)>();
        var entity = data.Model.FindEntityType(type);
        var interceptor = data.GetService<IDbContextOptions>()
            .FindExtension<CoreOptionsExtension>()
            ?.Interceptors
            ?.OfType<IQueryExpressionInterceptor>()
            .FirstOrDefault(_ => _.GetType().Assembly.GetName().Name == "EfOrderBy");
        if (entity is null ||
            interceptor is null)
        {
            return ordering;
        }

        Expression expression = new EntityQueryRootExpression(entity);
        var eventData = new QueryExpressionEventData(null!, null!, data, expression, new());
        expression = interceptor.QueryCompilationStarting(expression, eventData);

        while (expression is MethodCallExpression call &&
               QueryChain.IsOrdering(call))
        {
            var selector = (LambdaExpression) ((UnaryExpression) call.Arguments[1]).Operand;
            // Outermost first
            ordering.Insert(0, (selector, call.Method.Name.EndsWith("Descending")));
            expression = call.Arguments[0];
        }

        return ordering;
    }
}
