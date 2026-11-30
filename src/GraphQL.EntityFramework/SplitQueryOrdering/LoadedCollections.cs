/// <summary>
/// The collections a query can load other than those the request selects. A query that loads no
/// collection has the one statement however it is executed, so there is nothing for AsSingleQuery
/// to do to it.
/// </summary>
class LoadedCollections(IModel model)
{
    // Bounded by the model
    ConcurrentDictionary<Type, bool> broughtBy = new();

    /// <summary>
    /// Whether an entity that is loaded whole brings a collection with it: one it owns, or auto
    /// includes, or that an entity it brings does.
    /// </summary>
    public bool AnyBroughtBy(Type type)
    {
        if (broughtBy.TryGetValue(type, out var any))
        {
            return any;
        }

        // Only an entity is kept, since this is asked of the type of anything in a query
        var entities = model.FindEntityTypes(type).ToList();
        if (entities.Count == 0)
        {
            return false;
        }

        return broughtBy.GetOrAdd(type, FindAnyBroughtBy(entities));
    }

    static bool FindAnyBroughtBy(List<IEntityType> entities)
    {
        var visited = new HashSet<IEntityType>();
        var pending = new Stack<IEntityType>(entities);
        while (pending.TryPop(out var entity))
        {
            // A row can be of a derived type, which brings its own
            foreach (var derived in entity.GetDerivedTypesInclusive())
            {
                if (!visited.Add(derived))
                {
                    continue;
                }

                foreach (var navigation in derived.GetNavigations().Concat<INavigationBase>(derived.GetSkipNavigations()))
                {
                    if (!IsBrought(navigation))
                    {
                        continue;
                    }

                    if (navigation.IsCollection)
                    {
                        return true;
                    }

                    pending.Push(navigation.TargetEntityType);
                }
            }
        }

        return false;
    }

    // An owned entity is loaded with its owner, the same as a navigation that is auto included. One
    // that is mapped to JSON is a column of the row, so it is not loaded by a statement of its own.
    static bool IsBrought(INavigationBase navigation) =>
        navigation.IsEagerLoaded &&
        !navigation.TargetEntityType.IsMappedToJson();

    /// <summary>
    /// Whether the query a resolver composed has a collection in it: one it includes or projects, or
    /// an entity it projects whole that brings one. Leans towards there being one, so one that is
    /// only used to filter counts, and so does a string Include, which is not resolved.
    /// </summary>
    public bool AnyIn(Expression query)
    {
        var finder = new Finder(this, model);
        var expression = query;
        while (expression is MethodCallExpression {Object: null, Arguments.Count: > 0} call)
        {
            foreach (var argument in call.Arguments.Skip(1))
            {
                if (IsInclude(call) &&
                    argument is ConstantExpression {Value: string})
                {
                    return true;
                }

                finder.Visit(argument);
            }

            if (finder.Found)
            {
                return true;
            }

            expression = call.Arguments[0];
        }

        return false;
    }

    static bool IsInclude(MethodCallExpression call) =>
        call.Method.DeclaringType == typeof(EntityFrameworkQueryableExtensions) &&
        call.Method.Name == nameof(EntityFrameworkQueryableExtensions.Include);

    class Finder(LoadedCollections collections, IModel model) :
        ExpressionVisitor
    {
        public bool Found { get; private set; }

        [return: NotNullIfNotNull(nameof(node))]
        public override Expression? Visit(Expression? node)
        {
            if (Found ||
                node is null)
            {
                return node;
            }

            if (IsCollection(node.Type) ||
                BringsCollection(node))
            {
                Found = true;
                return node;
            }

            return base.Visit(node);
        }

        // The parameters of a lambda are the rows, which the lambda does not have to keep whole
        protected override Expression VisitLambda<T>(Expression<T> node)
        {
            Visit(node.Body);
            return node;
        }

        bool IsCollection(Type type) =>
            type != typeof(string) &&
            QueryChain.GetElementType(type) is { } element &&
            model.FindEntityTypes(element).Any();

        // A row is not one, since what the request selects of it is what is loaded
        bool BringsCollection(Expression node) =>
            node is not ParameterExpression &&
            collections.AnyBroughtBy(node.Type);
    }
}
