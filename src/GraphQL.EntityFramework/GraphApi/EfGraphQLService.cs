namespace GraphQL.EntityFramework;

public partial class EfGraphQLService<TDbContext> :
    IEfGraphQLService<TDbContext>
    where TDbContext : DbContext
{
    ResolveFilters<TDbContext>? resolveFilters;
    bool disableTracking;
    bool includeSqlInExceptions;
    ResolveDbContext<TDbContext> resolveDbContext;
    IReadOnlyDictionary<Type, List<string>> keyNames;

    /// <param name="disableTracking">Use <see cref="EntityFrameworkQueryableExtensions.AsNoTracking{TEntity}"/> for all <see cref="IQueryable{T}"/> operations.</param>
    /// <param name="includeSqlInExceptions">Include the generated sql in exception messages. Off by default, since those messages can reach clients and the sql carries table and column names and, depending on the provider, parameter values.</param>
    /// <param name="splitSideBySideCollections">Use <see cref="RelationalQueryableExtensions.AsSplitQuery{TEntity}"/> for a query whose request selects collections side by side, which multiply each other's rows in a single query. A query the resolver already called AsSplitQuery or AsSingleQuery on is left as it is. Needs a relational provider.</param>
    /// <param name="orderNavigationsByKey">Order a projected navigation list or connection field that has no orderBy argument by its key, so its items come back in a deterministic order. Pass false when the model orders the collections a projection loads by a default of its own, such as EfOrderBy 1.4 or later does, so that default is used instead of the key.</param>
    public EfGraphQLService(
        IModel model,
        ResolveDbContext<TDbContext> resolveDbContext,
        ResolveFilters<TDbContext>? resolveFilters = null,
        bool disableTracking = false,
        bool includeSqlInExceptions = false,
        bool splitSideBySideCollections = false,
        bool orderNavigationsByKey = true)
    {
        this.resolveFilters = resolveFilters;
        this.disableTracking = disableTracking;
        this.includeSqlInExceptions = includeSqlInExceptions;
        this.resolveDbContext = resolveDbContext;
        Model = model;

        keyNames = model.GetKeyNames();
        var foreignKeys = ForeignKeyExtractor.GetForeignKeyProperties(model);

        Navigations = NavigationReader.GetNavigationProperties(model);

        // A type with derived types is projected as a chain of type tests, most derived first,
        // so the derived types are listed base most first for wrapping
        var derivedTypes = model.GetEntityTypes()
            .Where(_ => _.GetDirectlyDerivedTypes().Any())
            .ToDictionary(
                _ => _.ClrType, IReadOnlyList<Type> (_) =>
                    _.GetDerivedTypes()
                    .OrderBy(derived => Depth(derived.ClrType))
                    .Select(derived => derived.ClrType)
                    .ToList());
        includeAppender = new(model, Navigations, keyNames, foreignKeys, derivedTypes, BackingFieldReader.GetBackingFields(model), splitSideBySideCollections, orderNavigationsByKey);
    }

    static int Depth(Type type)
    {
        var depth = 0;
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            depth++;
        }

        return depth;
    }

    public IReadOnlyDictionary<Type, IReadOnlyDictionary<string, Navigation>> Navigations { get; }

    public IModel Model { get; }

    IncludeAppender includeAppender;

    ResolveEfFieldContext<TDbContext, TSource> BuildContext<TSource>(
        IResolveFieldContext<TSource> context) =>
        new()
        {
            UserContext = context.UserContext,
            Arguments = context.Arguments,
            CancellationToken = context.CancellationToken,
            Document = context.Document,
            Errors = context.Errors,
            FieldAst = context.FieldAst,
            FieldDefinition = context.FieldDefinition,
            Metrics = context.Metrics,
            Operation = context.Operation,
            ParentType = context.ParentType,
            Path = context.Path,
            RootValue = context.RootValue,
            Schema = context.Schema,
            Source = context.Source,
            SubFields = context.SubFields,
            Variables = context.Variables,
            DbContext = ResolveDbContext(context),
            Filters = ResolveFilters(context),
            RequestServices = context.RequestServices,
            ResponsePath = context.ResponsePath,
            ArrayPool = context.ArrayPool,
            Parent = context.Parent,
            Directives = context.Directives,
            InputExtensions = context.InputExtensions,
            OutputExtensions = context.OutputExtensions,
            User = context.User
        };

    /// <summary>
    /// The DbContext of each execution. Every resolver that needed it resolved it again, and a
    /// navigation field resolves once per parent row, so a page of rows cost thousands of scoped
    /// service lookups, each taking the scope's lock. A request is served by the one DbContext,
    /// which is why queries execute serially, so it is resolved on first use and reused for the
    /// rest of the execution. Held weakly, so it lives no longer than the execution.
    /// </summary>
    ConditionalWeakTable<IExecutionContext, TDbContext> dbContexts = new();

    public TDbContext ResolveDbContext(IResolveFieldContext fieldContext)
    {
        var executionContext = fieldContext.ExecutionContext;
        // A context built outside an execution has nothing to hold the DbContext against
        // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
        if (executionContext is null)
        {
            return resolveDbContext(fieldContext.UserContext, fieldContext.RequestServices);
        }

        if (dbContexts.TryGetValue(executionContext, out var dbContext))
        {
            return dbContext;
        }

        var requestServices = executionContext.RequestServices ?? executionContext.ExecutionOptions.RequestServices;
        dbContext = resolveDbContext(fieldContext.UserContext, requestServices);
        // Only a parallel execution strategy can race here, and the loser's DbContext is dropped
        // in favour of the one already held, so the execution still sees a single DbContext
        return dbContexts.GetOrAdd(executionContext, dbContext);
    }

    public Filters<TDbContext>? ResolveFilters(IResolveFieldContext context) =>
        resolveFilters?.Invoke(context.UserContext);

    public IQueryable<TItem> ApplyProjection<TItem>(IResolveFieldContext context, IQueryable<TItem> query)
        where TItem : class =>
        includeAppender.ApplyProjection(
            context,
            ResolveFilters(context),
            query,
            () => TryResolveDbContext(context),
            disableTracking,
            callerComposes: true);

    /// <summary>
    /// A resolver can apply the projection in a field context it built, that a DbContext can not be
    /// resolved from. It has the query, so it has no other need of one.
    /// </summary>
    TDbContext? TryResolveDbContext(IResolveFieldContext context)
    {
        try
        {
            return ResolveDbContext(context);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// The generated sql carries table and column names and, depending on the provider, the parameter
    /// values too. These messages surface as GraphQL errors, so the sql is opt in rather than default.
    /// </summary>
    string QueryText(IQueryable? query)
    {
        if (!includeSqlInExceptions)
        {
            return "(omitted, pass includeSqlInExceptions when registering to include the generated sql)";
        }

        if (query is null)
        {
            return "(none)";
        }

        return query.SafeToQueryString();
    }

    /// <summary>
    /// The generated sql for a not found exception, or null when it should not be disclosed.
    /// </summary>
    string? NotFoundQueryText(IQueryable? query)
    {
        if (!includeSqlInExceptions)
        {
            return null;
        }

        return query?.SafeToQueryString();
    }

    static string JoinKeys(IReadOnlyCollection<string>? names)
    {
        if (names == null)
        {
            return "";
        }

        return string.Join(", ", names);
    }
}
