namespace LinQL.Tests;

using System.Collections.Generic;
using System.Linq.Expressions;
using LinQL.Description;

public class LinQLQueryTests
{
    private static readonly Expression<Func<DeclaredQueryRoot, string>> Name = q => q.Name;

    private static readonly Expression<Func<DeclaredQueryRoot, object?>> Whole = q => q;
    [Fact]
    public void BindCarriesTheDocumentItsOperationAndEveryVariable()
    {
        var query = LinQLQuery<DeclaredQueryRoot, string>.Bind(
            "query linql($var1: ID!) { __typename character(id: $var1) { __typename name } }",
            RootOperationType.Query,
            Name,
            ("var1", "1"),
            ("var2", null));

        query.Document.Should().StartWith("query linql($var1:");
        query.OperationType.Should().Be(RootOperationType.Query);
        query.Variables.Should().HaveCount(2);
        query.Variables["var1"].Should().Be("1");
        query.Variables["var2"].Should().BeNull();
        query.Projection.Should().NotBeNull();
    }

    [Fact]
    public void BindNormalisesValuesTheWayRuntimeArgumentsAre()
    {
        var query = LinQLQuery<DeclaredQueryRoot, object?>.Bind(
            "query linql($var1: SearchInput) { __typename }",
            RootOperationType.Query,
            Whole,
            ("var1", new { Name = "widget" }));

        var value = query.Variables["var1"].Should().BeAssignableTo<IReadOnlyDictionary<string, object?>>().Subject;

        value.Should().ContainKey("name").WhoseValue.Should().Be("widget");
    }

    [Fact]
    public void TheOperationNameIsTheOneTheDocumentDeclares()
    {
        // Strawberry Shake finds the operation in the document by this name, so a query has to carry the name its
        // document declares rather than a name of its own.
        LinQLQuery<DeclaredQueryRoot, string>.Bind(
            "query FilmById($var1: ID!) { __typename character(id: $var1) { __typename name } }",
            RootOperationType.Query,
            Name).OperationName.Should().Be("FilmById");

        LinQLQuery<DeclaredQueryRoot, string>.Bind(
            "mutation Rename { __typename name }",
            RootOperationType.Mutation,
            Name).OperationName.Should().Be("Rename");
    }
}

/// <summary>
/// The root type the declared queries below are written against.
/// </summary>
[OperationType(RootOperationType.Query)]
public sealed class DeclaredQueryRoot : RootType<DeclaredQueryRoot>
{
    /// <summary>
    /// Gets or sets the field the projection reads.
    /// </summary>
    public string Name { get; set; } = string.Empty;
}
