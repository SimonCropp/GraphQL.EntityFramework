/// <summary>
/// Every entity has a reference navigation, which is what makes EF page in a subquery, and a
/// collection to split out. The rank is the same on every row, so ordering by it is all ties, other
/// than where a default ordering of EfOrderBy uses it, which has ten rows for each.
/// </summary>
public class PagingDbContext(DbContextOptions options) :
    DbContext(options)
{
    public const int Count = 40;

    protected override void OnConfiguring(DbContextOptionsBuilder builder)
    {
        builder.UseDefaultOrderBy(throwOnRedundantOrderBy: true);
        builder.ConfigureWarnings(_ =>
            _.Ignore(
                CoreEventId.RowLimitingOperationWithoutOrderByWarning,
                CoreEventId.FirstWithoutOrderByAndFilterWarning,
                RelationalEventId.MultipleCollectionIncludeWarning,
                RelationalEventId.OwnedEntityMappedToJsonCollectionWarning));
    }

    public DbSet<PagedEntity> Entities { get; set; } = null!;
    public DbSet<PagedChild> Children { get; set; } = null!;
    public DbSet<PagedCategory> Categories { get; set; } = null!;
    public DbSet<PagedComposite> Composites { get; set; } = null!;
    public DbSet<PagedAnimal> Animals { get; set; } = null!;
    public DbSet<PagedUnprojectable> Unprojectables { get; set; } = null!;
    public DbSet<PagedFilteredInclude> FilteredIncludes { get; set; } = null!;
    public DbSet<PagedOwner> Owners { get; set; } = null!;
    public DbSet<PagedAutoIncluded> AutoIncludeds { get; set; } = null!;
    public DbSet<PagedShadowKey> ShadowKeys { get; set; } = null!;
    public DbSet<PagedDocument> Documents { get; set; } = null!;
    public DbSet<PagedDefaultOrdered> DefaultOrdereds { get; set; } = null!;
    public DbSet<PagedDefaultOrderedByKey> DefaultOrderedByKeys { get; set; } = null!;

    protected override void OnModelCreating(ModelBuilder builder)
    {
        var entity = builder.Entity<PagedEntity>();
        entity.HasOne(_ => _.Category).WithMany(_ => _.Entities).HasForeignKey(_ => _.CategoryId);
        entity.HasMany(_ => _.Children).WithOne(_ => _.Parent).HasForeignKey(_ => _.ParentId);
        entity.HasMany(_ => _.Tags).WithOne().HasForeignKey(_ => _.ParentId);
        builder.Entity<PagedChild>()
            .HasMany(_ => _.Grandchildren)
            .WithOne()
            .HasForeignKey(_ => _.ParentId);

        var composite = builder.Entity<PagedComposite>();
        composite.HasKey(_ => new
        {
            _.Group,
            _.Number
        });
        composite.HasOne(_ => _.Category).WithMany().HasForeignKey(_ => _.CategoryId);
        composite
            .HasMany(_ => _.Children)
            .WithOne()
            .HasForeignKey(_ => new
            {
                _.ParentGroup,
                _.ParentNumber
            });

        var animal = builder.Entity<PagedAnimal>();
        animal.HasOne(_ => _.Category).WithMany().HasForeignKey(_ => _.CategoryId);
        animal.HasMany(_ => _.Children).WithOne().HasForeignKey(_ => _.ParentId);
        var dog = builder.Entity<PagedDog>();
        dog.HasBaseType<PagedAnimal>();
        dog.HasMany(_ => _.Toys).WithOne().HasForeignKey(_ => _.ParentId);
        builder.Entity<PagedCat>().HasBaseType<PagedAnimal>();

        var unprojectable = builder.Entity<PagedUnprojectable>();
        unprojectable.HasOne(_ => _.Category).WithMany().HasForeignKey(_ => _.CategoryId);
        unprojectable.HasMany(_ => _.Children).WithOne().HasForeignKey(_ => _.ParentId);

        builder.Entity<PagedFilteredInclude>()
            .HasMany(_ => _.Children)
            .WithOne()
            .HasForeignKey(_ => _.ParentId);
        builder.Entity<PagedFilteredIncludeChild>()
            .HasMany(_ => _.Children)
            .WithOne()
            .HasForeignKey(_ => _.ParentId);

        var owner = builder.Entity<PagedOwner>();
        owner.HasOne(_ => _.Category).WithMany().HasForeignKey(_ => _.CategoryId);
        owner.OwnsMany(_ => _.Owned);
        owner.OwnsOne(_ => _.Reference, _ => _.OwnsMany(_ => _.Items));

        var autoIncluded = builder.Entity<PagedAutoIncluded>();
        autoIncluded.HasOne(_ => _.Category).WithMany().HasForeignKey(_ => _.CategoryId);
        autoIncluded.HasMany(_ => _.Children).WithOne().HasForeignKey(_ => _.ParentId);
        autoIncluded.Navigation(_ => _.Children).AutoInclude();

        var shadowKey = builder.Entity<PagedShadowKey>();
        shadowKey.Property<int>("ShadowId");
        shadowKey.HasKey("ShadowId");
        shadowKey.HasOne(_ => _.Category).WithMany().HasForeignKey(_ => _.CategoryId);
        shadowKey.HasMany(_ => _.Children).WithOne().HasForeignKey("ParentId");

        var document = builder.Entity<PagedDocument>();
        document.OwnsMany(_ => _.Json, _ => _.ToJson());
        document.ComplexCollection(_ => _.Complex, _ => _.ToJson());

        builder.Entity<PagedKeyless>()
            .HasNoKey()
            .ToSqlQuery("select Number, Rank from Entities");

        var defaultOrdered = builder.Entity<PagedDefaultOrdered>();
        defaultOrdered.HasOne(_ => _.Category).WithMany().HasForeignKey(_ => _.CategoryId);
        defaultOrdered.HasMany(_ => _.Children).WithOne().HasForeignKey(_ => _.ParentId);
        defaultOrdered.OrderByDescending(_ => _.Rank);

        var defaultOrderedByKey = builder.Entity<PagedDefaultOrderedByKey>();
        defaultOrderedByKey.HasOne(_ => _.Category).WithMany().HasForeignKey(_ => _.CategoryId);
        defaultOrderedByKey.HasMany(_ => _.Children).WithOne().HasForeignKey(_ => _.ParentId);
        defaultOrderedByKey.OrderByDescending(_ => _.Rank).ThenBy(_ => _.Id);
    }

    public static async Task Seed(PagingDbContext data)
    {
        var categories = new List<PagedCategory>();
        for (var index = 0; index < 20; index++)
        {
            var category = new PagedCategory
            {
                Name = "Category"
            };
            category.Items.Add(new());
            category.Items.Add(new());
            categories.Add(category);
        }

        data.AddRange(categories);
        data.Add(
            new PagedFilteredInclude
            {
                Children = Enumerable.Range(0, Count)
                    .Select(_ => new PagedFilteredIncludeChild
                    {
                        Number = _,
                        Children = [new() {Owner = _}, new() {Owner = _}]
                    })
                    .ToList()
            });
        var secondary = new PagedSecondary
        {
            Name = "Secondary"
        };
        for (var number = 0; number < Count; number++)
        {
            var category = categories[number % categories.Count];
            data.Add(
                new PagedEntity
                {
                    Number = number,
                    Optional = number % 2 == 0 ? number : null,
                    Category = category,
                    Secondary = secondary,
                    Children = [Child(number), Child(number)],
                    Tags = [new() {Owner = number}, new() {Owner = number}]
                });
            data.Add(
                new PagedComposite
                {
                    Group = number % 3,
                    Number = number,
                    Category = category,
                    Children = [new() {Owner = number}, new() {Owner = number}]
                });
            PagedAnimal animal = number % 2 == 0 ? new PagedDog() : new PagedCat();
            animal.Number = number;
            animal.Category = category;
            animal.Children = [new() {Owner = number}, new() {Owner = number}];
            if (animal is PagedDog dog)
            {
                dog.Toys = [new() {Owner = number}, new() {Owner = number}];
            }

            data.Add(animal);
            data.Add(
                new PagedUnprojectable
                {
                    Number = number,
                    Category = category,
                    Children = [new() {Owner = number}, new() {Owner = number}]
                });
            data.Add(
                new PagedOwner
                {
                    Number = number,
                    Category = category,
                    Owned = [new() {Owner = number}, new() {Owner = number}],
                    Reference = new()
                    {
                        Value = number,
                        Items = [new() {Owner = number}, new() {Owner = number}]
                    }
                });
            data.Add(
                new PagedAutoIncluded
                {
                    Number = number,
                    Category = category,
                    Children = [new() {Owner = number}, new() {Owner = number}]
                });
            data.Add(
                new PagedShadowKey
                {
                    Number = number,
                    Category = category,
                    Children = [new() {Owner = number}, new() {Owner = number}]
                });
            data.Add(
                new PagedDocument
                {
                    Number = number,
                    Json = [new() {Value = number + 3}, new() {Value = number + 1}],
                    Complex = [new() {Value = number + 3}, new() {Value = number + 1}],
                    Primitives = [number + 3, number + 1, number + 2]
                });
            data.Add(
                new PagedDefaultOrdered
                {
                    Number = number,
                    Rank = number / 10,
                    Category = category,
                    Children = [new() {Owner = number}, new() {Owner = number}]
                });
            data.Add(
                new PagedDefaultOrderedByKey
                {
                    Number = number,
                    Rank = number / 10,
                    Category = category,
                    Children = [new() {Owner = number}, new() {Owner = number}]
                });
        }

        await data.SaveChangesAsync();
    }

    static PagedChild Child(int number) =>
        new()
        {
            Owner = number,
            Grandchildren = [new() {Owner = number}, new() {Owner = number}]
        };
}

public class PagedCategory
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = null!;
    public IList<PagedEntity> Entities { get; set; } = [];
    public IList<PagedCategoryItem> Items { get; set; } = [];
}

public class PagedSecondary
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = null!;
}

public class PagedCategoryItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PagedCategoryId { get; set; }
}

public class PagedEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int Number { get; set; }
    public int Rank { get; set; }
    // Null for the odd numbers, and different for the rest
    public int? Optional { get; set; }
    public Guid CategoryId { get; set; }
    public PagedCategory Category { get; set; } = null!;
    public Guid? SecondaryId { get; set; }
    public PagedSecondary? Secondary { get; set; }
    public IList<PagedChild> Children { get; set; } = [];
    public IList<PagedTag> Tags { get; set; } = [];
}

public class PagedChild
{
    public Guid Id { get; set; } = Guid.NewGuid();
    // The number of the entity this belongs to, so a test can tell it was given to the right one
    public int Owner { get; set; }
    public int Rank { get; set; }
    public Guid ParentId { get; set; }
    public PagedEntity Parent { get; set; } = null!;
    public IList<PagedGrandchild> Grandchildren { get; set; } = [];
}

public class PagedGrandchild
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int Owner { get; set; }
    public Guid ParentId { get; set; }
}

public class PagedTag
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int Owner { get; set; }
    public Guid ParentId { get; set; }
}

public class PagedComposite
{
    public int Group { get; set; }
    public int Number { get; set; }
    public int Rank { get; set; }
    public Guid CategoryId { get; set; }
    public PagedCategory Category { get; set; } = null!;
    public IList<PagedCompositeChild> Children { get; set; } = [];
}

public class PagedCompositeChild
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int Owner { get; set; }
    public int ParentGroup { get; set; }
    public int ParentNumber { get; set; }
}

public abstract class PagedAnimal
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int Number { get; set; }
    public int Rank { get; set; }
    public Guid CategoryId { get; set; }
    public PagedCategory Category { get; set; } = null!;
    public IList<PagedAnimalChild> Children { get; set; } = [];
}

public class PagedDog :
    PagedAnimal
{
    public IList<PagedToy> Toys { get; set; } = [];
}

public class PagedToy
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int Owner { get; set; }
    public Guid ParentId { get; set; }
}

public class PagedCat :
    PagedAnimal;

public class PagedAnimalChild
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int Owner { get; set; }
    public Guid ParentId { get; set; }
}

// Selecting the expression bodied property makes it load through includes rather than a projection
public class PagedUnprojectable
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int Number { get; set; }
    public int Rank { get; set; }
    public string Display => $"Number {Number}";
    public Guid CategoryId { get; set; }
    public PagedCategory Category { get; set; } = null!;
    public IList<PagedUnprojectableChild> Children { get; set; } = [];
}

public class PagedUnprojectableChild
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int Owner { get; set; }
    public Guid ParentId { get; set; }
}

// The collections are loaded with the entity, whether or not a request selects them
public class PagedOwner
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int Number { get; set; }
    public int Rank { get; set; }
    public string Display => $"Number {Number}";
    public Guid CategoryId { get; set; }
    public PagedCategory Category { get; set; } = null!;
    public IList<PagedOwned> Owned { get; set; } = [];
    public PagedOwnedReference Reference { get; set; } = null!;
}

public class PagedOwned
{
    public int Owner { get; set; }
}

public class PagedFilteredInclude
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int Rank { get; set; }
    public string Display => $"Rank {Rank}";
    public IList<PagedFilteredIncludeChild> Children { get; set; } = [];
}

public class PagedFilteredIncludeChild
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int Number { get; set; }
    public int Rank { get; set; }
    public Guid ParentId { get; set; }
    public IList<PagedFilteredIncludeGrandchild> Children { get; set; } = [];
}

public class PagedFilteredIncludeGrandchild
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int Owner { get; set; }
    public Guid ParentId { get; set; }
}

public class PagedOwnedReference
{
    public int Value { get; set; }
    public IList<PagedOwned> Items { get; set; } = [];
}

public class PagedAutoIncluded
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int Number { get; set; }
    public int Rank { get; set; }
    public string Display => $"Number {Number}";
    public Guid CategoryId { get; set; }
    public PagedCategory Category { get; set; } = null!;
    public IList<PagedAutoIncludedChild> Children { get; set; } = [];
}

public class PagedAutoIncludedChild
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int Owner { get; set; }
    public Guid ParentId { get; set; }
}

public class PagedShadowKey
{
    public int Number { get; set; }
    public int Rank { get; set; }
    public Guid CategoryId { get; set; }
    public PagedCategory Category { get; set; } = null!;
    public IList<PagedShadowKeyChild> Children { get; set; } = [];
}

public class PagedShadowKeyChild
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int Owner { get; set; }
}

public class PagedDocument
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int Number { get; set; }
    public List<PagedDocumentItem> Json { get; set; } = [];
    public List<PagedDocumentValue> Complex { get; set; } = [];
    public List<int> Primitives { get; set; } = [];
}

public class PagedDocumentItem
{
    public int Value { get; set; }
}

public class PagedDocumentValue
{
    public int Value { get; set; }
}

public class PagedKeyless
{
    public int Number { get; set; }
    public int Rank { get; set; }
}

public class PagedDefaultOrdered
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int Number { get; set; }
    public int Rank { get; set; }
    public Guid CategoryId { get; set; }
    public PagedCategory Category { get; set; } = null!;
    public IList<PagedDefaultOrderedChild> Children { get; set; } = [];
}

public class PagedDefaultOrderedChild
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int Owner { get; set; }
    public Guid ParentId { get; set; }
}

public class PagedDefaultOrderedByKey
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int Number { get; set; }
    public int Rank { get; set; }
    public Guid CategoryId { get; set; }
    public PagedCategory Category { get; set; } = null!;
    public IList<PagedDefaultOrderedByKeyChild> Children { get; set; } = [];
}

public class PagedDefaultOrderedByKeyChild
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int Owner { get; set; }
    public Guid ParentId { get; set; }
}
