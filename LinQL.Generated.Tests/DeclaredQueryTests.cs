namespace LinQL.Generated.Tests;

using System.Collections.Generic;
using FluentAssertions;
using LinQL.Generated.Tests.Filtering;

/// <summary>
/// Calls a binder the generator emitted for a <c>[LinQLQuery]</c> declaration, so the document, the values and
/// the projection a call site sends are the ones the declaration compiled to.
/// </summary>
/// <remarks>
/// The declaration carries a filter and a plain argument, which are the two shapes a binder builds differently:
/// the filter is one <c>where</c> variable holding nested dictionaries, and the argument is a variable of its
/// own.
/// </remarks>
public class DeclaredQueryTests
{
    [Fact]
    public void DocumentIsTheOneTheDeclarationCompiledTo()
        => DeclaredQueriesProductsByName.ProductsByName("widget", 2).Document.Should().Be(
            """
            query ProductsByName($var1: ProductFilterInput, $var2: Int) {
              __typename
              products(where: $var1, in: $var2) {
                __typename
                name
              }
            }
            """);

    [Fact]
    public void VariablesCarryTheFilterAndThePlainArgument()
    {
        var query = DeclaredQueriesProductsByName.ProductsByName("widget", 2);

        query.Variables.Should().HaveCount(2);
        query.Variables["var2"].Should().Be(2);

        var filter = query.Variables["var1"].Should().BeAssignableTo<IReadOnlyDictionary<string, object?>>().Subject;
        var name = filter["name"].Should().BeAssignableTo<IReadOnlyDictionary<string, object?>>().Subject;

        name["eq"].Should().Be("widget");
    }

    [Fact]
    public void ProjectionReadsTheResultThroughTheDeclaration()
    {
        var projection = DeclaredQueriesProductsByName.ProductsByName("widget", 2).Projection;

        // The declaration's parameters are document values, so the projection takes the root alone.
        projection.Parameters.Should().ContainSingle();

        var products = new[]
        {
            new Product { Id = "1", Name = "widget" },
            new Product { Id = "2", Name = "gadget" },
        };

        projection.Compile()(new Query { Products = products }).Should().Equal("widget", "gadget");
    }
}
