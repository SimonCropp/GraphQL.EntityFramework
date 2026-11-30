using System.Data.Common;

// A split query loads each collection with a statement of its own, and each statement sees the
// data as it is when it runs. From EF 11 a collection row that belongs to none of the parents the
// first statement returned throws a DbQueryConcurrencyException, where it was previously dropped.
// https://learn.microsoft.com/en-us/ef/core/what-is-new/ef-core-11.0/breaking-changes#split-queries-now-throw-when-concurrent-modifications-are-detected
public partial class IntegrationTests
{
    // Split by the resolver calling AsSplitQuery
    [Test]
    public async Task Split_query_throws_on_concurrent_modification()
    {
        var query =
            """
            {
              splitParentEntitiesConnection(first: 10) {
                items {
                  property
                  children {
                    property
                  }
                }
              }
            }
            """;

        await using var database = await sqlInstance.Build();
        await RunConcurrentModification(
            database,
            query,
            collectionTable: "ChildEntities",
            existing: Parent("1"),
            concurrent: Parent("2"));

        static ParentEntity Parent(string suffix) =>
            new()
            {
                Property = $"Parent{suffix}",
                Children =
                [
                    new()
                    {
                        Property = $"Child{suffix}"
                    }
                ]
            };
    }

    // The resolver does not split. It is split by the splitSideBySideCollections option, since the
    // request selects two collections.
    [Test]
    public async Task Split_side_by_side_collections_throws_on_concurrent_modification()
    {
        var query =
            """
            {
              baseEntities {
                property
                ... on DerivedWithNavigation {
                  childrenFromInterface {
                    items {
                      property
                    }
                  }
                  childrenFromDerived {
                    items {
                      property
                    }
                  }
                }
              }
            }
            """;

        await using var database = await sqlInstance.Build();
        await RunConcurrentModification(
            database,
            query,
            collectionTable: "DerivedChildEntities",
            existing: Parent("1"),
            concurrent: Parent("2"),
            splitSideBySideCollections: true);

        static DerivedWithNavigationEntity Parent(string suffix) =>
            new()
            {
                Property = $"Parent{suffix}",
                ChildrenFromBase =
                [
                    new()
                    {
                        Property = $"ChildFromBase{suffix}"
                    }
                ],
                Children =
                [
                    new()
                    {
                        Property = $"ChildFromDerived{suffix}"
                    }
                ]
            };
    }

    /// <summary>
    /// Executes <paramref name="query"/>, with <paramref name="concurrent"/> committed on another
    /// connection after the parents have been read and before the collection is.
    /// </summary>
    static async Task RunConcurrentModification(
        SqlDatabase<IntegrationDbContext> database,
        string query,
        string collectionTable,
        object existing,
        object concurrent,
        bool splitSideBySideCollections = false,
        [CallerFilePath] string sourceFile = "")
    {
        database.Context.Add(existing);
        await database.Context.SaveChangesAsync();

        var interceptor = new BeforeCollectionInterceptor(
            collectionTable,
            async () =>
            {
                await using var concurrentContext = database.NewConnectionOwnedDbContext();
                concurrentContext.Add(concurrent);

                // A marker is recorded in place of the inserts, to show where in the query's
                // statements they happen. Recording the inserts fails, since Verify.SqlServer can
                // not write a null int parameter.
                Recording.Pause();
                await concurrentContext.SaveChangesAsync();
                Recording.Resume();
                Recording.Add("sql", "Concurrent insert");
            });
        var builder = new DbContextOptionsBuilder<IntegrationDbContext>();
        builder.UseSqlServer(database.ConnectionString);
        builder.AddInterceptors(interceptor);
        await using var context = Construct(builder);

        Recording.Start();
        var exception = await Assert.ThrowsAsync<Exception>(Execute);
        Recording.Pause();

        await Assert.That(exception!.InnerException).IsTypeOf<DbQueryConcurrencyException>();

        // Nothing is wrong with the query or the data. The same query succeeds when the data does
        // not change while it executes.
        var retried = await Execute();

        await Verify(
                new
                {
                    exception,
                    retried = retried.Data
                },
                sourceFile: sourceFile)
            .IgnoreStackTrace()
            .ScrubInlineGuids();

        Task<ExecutionResult> Execute()
        {
            var services = new ServiceCollection();
            services.AddSingleton<Query>();
            services.AddSingleton<Mutation>();
            services.AddSingleton(context);
            services.AddGraphQL(null);
            foreach (var type in GetGraphQlTypes())
            {
                services.AddSingleton(type);
            }

            return QueryExecutor.ExecuteQuery(query, services, context, null, null, false, splitSideBySideCollections: splitSideBySideCollections);
        }
    }

    /// <summary>
    /// Runs <paramref name="action"/> once, before the first statement that reads
    /// <paramref name="collectionTable"/>.
    /// </summary>
    class BeforeCollectionInterceptor(string collectionTable, Func<Task> action) :
        DbCommandInterceptor
    {
        bool executed;

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            Cancel cancel = default)
        {
            if (!executed &&
                command.CommandText.Contains($"[{collectionTable}]"))
            {
                executed = true;
                await action();
            }

            return result;
        }
    }
}
