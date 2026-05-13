using CH.Toolkit.Types;
using FluentAssertions;

namespace CH.Toolkit.Types.Tests;

public class ClickHouseTypeCatalogCompletenessTests
{
    [Fact]
    public void Catalog_contains_an_instance_of_every_concrete_ClickHouseType()
    {
        var catalogTypes = AllClickHouseTypes.Enumerate()
            .Select(t => t.GetType())
            .ToHashSet();

        var concreteVariants = typeof(ClickHouseType).Assembly.GetTypes()
            .Where(t => !t.IsAbstract && t.IsSubclassOf(typeof(ClickHouseType)))
            .ToList();

        var missing = concreteVariants.Where(t => !catalogTypes.Contains(t))
            .Select(t => t.Name)
            .OrderBy(n => n)
            .ToList();

        missing.Should().BeEmpty(
            "every concrete ClickHouseType variant must be represented in AllClickHouseTypes.Enumerate(); " +
            "missing: {0}",
            string.Join(", ", missing));
    }
}
