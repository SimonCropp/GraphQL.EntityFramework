# Configuration


## Container Registration

Enabling is done via registering in a container.

The container registration can be done via adding to a [IServiceCollection](https://docs.microsoft.com/en-us/dotnet/api/microsoft.extensions.dependencyinjection.iservicecollection):

snippet: RegisterInContainer


### Inputs


#### IModel

Configuration requires an instance of `Microsoft.EntityFrameworkCore.Metadata.IModel`. This can be passed in as a parameter, or left as null to be resolved from the container. When `IModel` is resolved from the container, `IServiceProvider.GetService` is called first on `IModel`, then on `TDbContext`. If both return null, then an exception will be thrown.

To build an instance of an `IModel` at configuration time it can be helpful to have a class specifically for that purpose:

snippet: ModelBuilder


#### Resolve DbContext

A delegate that resolves the DbContext.

snippet: ResolveDbContext.cs

It has access to the current GraphQL user context.

If null then the DbContext will be resolved from the container.

It is called once per execution, when a field first needs the DbContext, and every other field of that execution reuses the DbContext it returned. An execution is served by one DbContext, which is why queries use the [serial execution strategy](#documentexecuter), so a delegate that creates a new DbContext on every call gets one per request.


#### Resolve Filters

A delegate that resolves the [Filters](filters.md).

snippet: ResolveFilters.cs

It has access to the current GraphQL user context.

If null then the Filters will be resolved from the container.


#### DisableTracking

Setting `disableTracking` to true results in the use of `EntityFrameworkQueryableExtensions.AsNoTracking<TEntity>` for all `IQueryable<T>` operations. This can result in better performance since EF does not need to track entities when querying. Not that `AsNoTracking` does no support results in a cycle, which will result in the following error:

```
The Include path 'DataItems->Section' results in a cycle.
Cycles are not allowed in no-tracking queries; either use a tracking query or remove the cycle.
```



#### IncludeSqlInExceptions

Setting `includeSqlInExceptions` to true appends the generated sql to the exception messages raised when a query fails, and to `SingleEntityNotFoundException` and `FirstEntityNotFoundException`.

It defaults to false. Those messages can surface to clients as GraphQL errors, and the generated sql carries table and column names and, depending on the provider, the parameter values too. `SingleEntityNotFoundException` and `FirstEntityNotFoundException` are raised on the ordinary not found path, so this is reachable by querying an id that does not exist.

Enable it in development, or where GraphQL errors are not returned to untrusted callers.


#### SplitSideBySideCollections

Setting `splitSideBySideCollections` to true calls `AsSplitQuery` on a query whose request selects collections side by side.

A single query joins every collection it loads, so collections side by side multiply each other's rows: a request for a travel request's acting arrangements and its member's roles returns a row for every arrangement and role pair. A collection nested in another does not multiply, since the query returns a row per item of the inner one, so a request for a group's users and each user's groups stays a single query.

The resolver can not know in advance which collections a request will select, so this decides per request, from the same selection the projection is built from.

 * A query the resolver already called `AsSplitQuery` or `AsSingleQuery` on is left as it is.
 * Split queries are separate round trips, and each sees the data as it is when it runs. Run them in a transaction where the collections have to agree.
 * It needs a relational provider.

It defaults to false.


##### Ordering of split queries

Each statement of a split query selects the parents again. When a page of them is ordered by something that ties, such as a title, the database can break the ties differently in each statement, and so select different parents. From EF 11 that throws `The results of a split query could not be correlated because the data was modified concurrently while the query was executing`, even though nothing was modified, and retrying does not help. Before EF 11 the collections came back empty.

So, for a query that is split, by this option, by `AsSplitQuery`, or by `UseQuerySplittingBehavior`, the key is added to the end of the ordering of every row limit: the `skip` and `take` arguments, the page of a connection, and any `Skip`, `Take`, `First`, or `MaxBy` a resolver composed, including those in a predicate or a subquery. A query that is not split is left as it is.

Where a limit can not be ordered that way, the query is executed as a single query instead, the same as with `AsSingleQuery`, since with one statement there is no other for it to disagree with. That is when the rows have nothing to identify them, such as a keyless entity, or a projection that does not have the key of what it projects, and when the ordering is random, such as by `Guid.NewGuid()`. A query that loads no collection is left as it is, since it has the one statement however it is executed.

 * Part of this is a bug in EF, [dotnet/efcore#39206](https://github.com/dotnet/efcore/issues/39206), that is [fixed](https://github.com/dotnet/efcore/pull/39687) for EF 12.
 * A resolver that calls `ApplyProjection`, and then limits the query it returns, has to order the query first. Whether a query with no ordering will be limited is not known at that point. Nor is whether it will be split, so the key is added to the ordering of one that has an ordering, unless it has had `AsSingleQuery` called on it. That lasts only while the request selects a collection. Where it selects none, `AsSingleQuery` is removed, the same as `AsSplitQuery` is, and the key is added, since the context can still split what an entity that is loaded whole brings with it, such as the collections it owns.
 * A query a resolver runs for itself is not changed.
 * A limit that is inside raw SQL, a view, or a function can not be seen, so call `AsSingleQuery` where one is not deterministic.


#### OrderNavigationsByKey

A navigation list or connection field loaded through a projection, with no `orderBy` argument, is ordered by its key so its items come back in a deterministic order.

Setting `orderNavigationsByKey` to false leaves such a collection unordered, for a model that orders the collections a projection loads by a default of its own. [EfOrderBy](https://github.com/SimonCropp/EntityFramework.OrderBy) 1.4 and later does this. EfOrderBy leaves a collection that is already ordered as it is, so the key ordering otherwise replaces the configured default, and a client that leaves out `orderBy` gets the items in key order rather than in the order the model defines.

 * An `orderBy` argument is still applied, and replaces the default.
 * A model with no default for an entity leaves that entity's collections in whatever order the database returns them, so only turn this off where every entity has one, for example with EfOrderBy's `requireOrderingForAllEntities`.

It defaults to true.


### Usage

snippet: RegisterInContainer

Then the `IEfGraphQLService` can be resolved via [dependency injection in GraphQL.net](https://graphql-dotnet.github.io/docs/guides/advanced#dependency-injection) to be used in `ObjectGraphType`s when adding query fields.


## DocumentExecuter

The default GraphQL `DocumentExecuter` uses [Task.WhenAll](https://docs.microsoft.com/en-us/dotnet/api/system.threading.tasks.task.whenall) to resolve async fields. This can result in multiple EF queries being executed on different threads and being resolved out of order. In this scenario the following exception will be thrown.

> Message: System.InvalidOperationException : A second operation started on this context before a previous operation completed. This is usually caused by different threads using the same instance of DbContext, however instance members are not guaranteed to be thread safe. This could also be caused by a nested query being evaluated on the client, if this is the case rewrite the query avoiding nested invocations.

To avoid this a custom implementation of `DocumentExecuter` but be used that uses `SerialExecutionStrategy` when the operation type is `OperationType.Query`. There is one included in this library named `EfDocumentExecuter`:

snippet: EfDocumentExecuter.cs


## Connection Types

GraphQL enables paging via [Connections](https://graphql.org/learn/pagination/#complete-connection-model). When using Connections in GraphQL.net it is [necessary to register several types in the container](https://github.com/graphql-dotnet/graphql-dotnet/issues/451#issuecomment-335894433):

```csharp
services.AddTransient(typeof(ConnectionType<>));
services.AddTransient(typeof(EdgeType<>));
services.AddSingleton<PageInfoType>();
```

There is a helper methods to perform the above:

```csharp
EfGraphQLConventions.RegisterConnectionTypesInContainer(IServiceCollection services);
```

or

```csharp
EfGraphQLConventions.RegisterConnectionTypesInContainer(Action<Type> register)
```


## DependencyInjection and ASP.Net Core

As with GraphQL .net, GraphQL.EntityFramework makes no assumptions on the container or web framework it is hosted in. However given [Microsoft.Extensions.DependencyInjection](https://docs.microsoft.com/en-us/aspnet/core/fundamentals/dependency-injection) and [ASP.Net Core](https://docs.microsoft.com/en-us/aspnet/core/) are the most likely usage scenarios, the below will address those scenarios explicitly.

See the GraphQL .net [documentation for ASP.Net Core](https://graphql-dotnet.github.io/docs/getting-started/dependency-injection#aspnet-core) and the [ASP.Net Core sample](https://github.com/graphql-dotnet/examples/tree/master/src/AspNetCoreCustom/Example).

The Entity Framework Data Context instance is generally [scoped per request](https://docs.microsoft.com/en-us/aspnet/core/fundamentals/dependency-injection#service-lifetimes-and-registration-options). This can be done in the [Startup.ConfigureServices method](https://docs.microsoft.com/en-us/aspnet/core/fundamentals/startup#the-configureservices-method):

```csharp
public class Startup
{
    public void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped(
          provider => MyDbContextBuilder.BuildDbContext());
    }
}
```

Entity Framework also provides [several helper methods](https://docs.microsoft.com/en-us/ef/core/miscellaneous/configuring-dbcontext#using-dbcontext-with-dependency-injection) to control a DbContexts lifecycle. For example:

```csharp
public class Startup
{
    public void ConfigureServices(IServiceCollection services)
    {
        services.AddDbContext<MyDbContext>(
          provider => DbContextBuilder.BuildDbContext());
    }
}
```

See also [EntityFrameworkServiceCollectionExtensions](https://docs.microsoft.com/en-us/ef/core/api/microsoft.extensions.dependencyinjection.entityframeworkservicecollectionextensions)

With the DbContext existing in the container, it can be resolved in the controller that handles the GraphQL query:

snippet: GraphQlController


## Multiple DbContexts

Multiple different DbContext types can be registered and used.


### Register in container

Register both DbContext types in the container and include how those instance can be extracted from the GraphQL context:

snippet: RegisterMultipleInContainer


### ExecutionOptions

Use the user type to pass in both DbContext instances.


snippet: MultiExecutionOptions


### Query

Use both DbContexts in a Query:

snippet: MultiContextQuery.cs


### GraphType

Use a DbContext in a Graph:

snippet: Entity1GraphType.cs


## Testing the GraphQlController

The `GraphQlController` can be tested using the [ASP.NET Integration tests](https://docs.microsoft.com/en-us/aspnet/core/test/integration-tests) via the [Microsoft.AspNetCore.Mvc.Testing NuGet package](https://www.nuget.org/packages/Microsoft.AspNetCore.Mvc.Testing).

snippet: GraphQlControllerTests


## GraphQlExtensions

The `GraphQlExtensions` class exposes some helper methods:


### ExecuteWithErrorCheck

Wraps the `DocumentExecuter.ExecuteAsync` to throw if there are any errors.

snippet: ExecuteWithErrorCheck


## EF Core TPH and GraphQL Interface

Map a [table-per-hierarchy (TPH) EF Core pattern](https://docs.microsoft.com/en-us/ef/core/modeling/inheritance) to a [GraphQL interface](https://graphql-dotnet.github.io/docs/getting-started/interfaces) to describe the shared properties in the base type, and then each type in the hierarchy to its own GraphQL type. From now on, a GraphQL query returning the interface type could be defined, allowing clients to request either common properties or specific one using [inline fragments](https://graphql.org/learn/queries/#inline-fragments).


### EF Core Entities

snippet: BaseEntity.cs

snippet: DerivedEntity.cs


### GraphQL types

snippet: BaseGraphType.cs

snippet: DerivedGraphType.cs


### GraphQL query

```csharp
efGraphQlService.AddQueryConnectionField(
    this,
    itemGraphType: typeof(InterfaceGraph),
    name: "interfaceGraphConnection",
    resolve: context => context.DbContext.InheritedEntities);
```