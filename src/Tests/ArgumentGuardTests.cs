using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;

public class ArgumentGuardTests
{
    static IModel model = BuildModel();

    // Matching by key only tells the caller whether the entity whose key they have is the one
    // related. A range finds keys they do not have, so only equality is allowed.
    [Test]
    [Arguments(Comparison.Equal, true)]
    [Arguments(Comparison.NotEqual, true)]
    [Arguments(Comparison.In, true)]
    [Arguments(Comparison.GreaterThan, false)]
    [Arguments(Comparison.GreaterThanOrEqual, false)]
    [Arguments(Comparison.LessThan, false)]
    [Arguments(Comparison.LessThanOrEqual, false)]
    public async Task Key_of_filtered_reference_allows_only_equality(Comparison comparison, bool allowed)
    {
        var filters = new Filters<IntegrationDbContext>();
        filters.For<GuardOrder>().Add(_ => _.Id > 0);
        var where = new WhereExpression
        {
            Path = "Order.Id",
            Comparison = comparison,
            Value = [1]
        };

        var message = Check(filters, typeof(GuardLine), where);

        if (allowed)
        {
            await Assert.That(message).IsNull();
            return;
        }

        var name = char.ToLowerInvariant(comparison.ToString()[0]) + comparison.ToString()[1..];
        await Assert.That(message).IsEqualTo($"The where path Order.Id is not permitted with {name}. GuardOrder has a filter, so its key can only be compared with equal, notEqual or in.");
    }

    // A part of a composite key matches every entity that shares it
    [Test]
    public async Task Part_of_composite_key_of_filtered_collection_is_refused()
    {
        var filters = new Filters<IntegrationDbContext>();
        filters.For<GuardLine>().Add(_ => _.Number > 0);
        var where = new WhereExpression
        {
            Path = "Lines",
            Quantifier = Quantifier.Any,
            GroupedExpressions =
            [
                new()
                {
                    Path = "OrderId",
                    Comparison = Comparison.Equal,
                    Value = [1]
                }
            ]
        };

        var message = Check(filters, typeof(GuardOrder), where);

        await Assert.That(message).IsEqualTo("The where path Lines.OrderId is not permitted. GuardLine has a filter, so a where can only compare its key.");
    }

    [Test]
    public async Task Custom_rule_gets_the_comparison()
    {
        var paths = new List<(string Path, ArgumentKind Kind, Comparison? Comparison)>();
        var filters = new Filters<IntegrationDbContext>();
        filters.CheckArgumentPaths((_, path) =>
        {
            paths.Add((path.ToString(), path.Kind, path.Comparison));
            return null;
        });
        var where = new WhereExpression
        {
            GroupedExpressions =
            [
                new()
                {
                    Path = "Id",
                    Comparison = Comparison.GreaterThan,
                    Value = [1]
                },
                new()
                {
                    Path = "Lines",
                    Quantifier = Quantifier.Any,
                    GroupedExpressions = []
                },
                new()
                {
                    Path = "Lines",
                    Quantifier = Quantifier.Any,
                    GroupedExpressions =
                    [
                        new()
                        {
                            Path = "Product",
                            Comparison = Comparison.StartsWith,
                            Value = ["A"]
                        }
                    ]
                }
            ]
        };
        var orderBy = new OrderBy
        {
            Path = "Id"
        };

        ArgumentGuard.Check(new ResolveFieldContext(), filters, model, model.GetKeyNames(), typeof(GuardOrder), [where], [orderBy]);

        List<(string Path, ArgumentKind Kind, Comparison? Comparison)> expected =
        [
            ("Id", ArgumentKind.Where, Comparison.GreaterThan),
            ("Lines", ArgumentKind.Where, null),
            ("Lines.Product", ArgumentKind.Where, Comparison.StartsWith),
            ("Id", ArgumentKind.OrderBy, null)
        ];
        await Assert.That(paths).IsEquivalentTo(expected, CollectionOrdering.Matching);
    }

    static string? Check(Filters<IntegrationDbContext> filters, Type entity, WhereExpression where)
    {
        try
        {
            ArgumentGuard.Check(new ResolveFieldContext(), filters, model, model.GetKeyNames(), entity, [where], []);
            return null;
        }
        catch (ExecutionError exception)
        {
            return exception.Message;
        }
    }

    static IModel BuildModel()
    {
        var builder = SqlServerConventionSetBuilder.CreateModelBuilder();
        builder.Entity<GuardOrder>()
            .HasMany(_ => _.Lines)
            .WithOne(_ => _.Order)
            .HasForeignKey(_ => _.OrderId);
        builder.Entity<GuardLine>()
            .HasKey(_ => new
            {
                _.OrderId,
                _.Number
            });
        return builder.FinalizeModel();
    }

    public class GuardOrder
    {
        public int Id { get; set; }
        public List<GuardLine> Lines { get; set; } = [];
    }

    public class GuardLine
    {
        public int OrderId { get; set; }
        public int Number { get; set; }
        public string? Product { get; set; }
        public GuardOrder Order { get; set; } = null!;
    }
}
