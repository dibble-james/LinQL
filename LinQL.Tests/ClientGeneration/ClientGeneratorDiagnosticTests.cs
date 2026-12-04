namespace LinQL.Tests.ClientGeneration;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Threading;
using LinQL.ClientGeneration;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using Xunit;

public class ClientGeneratorDiagnosticTests
{
    private const string MissingFilterInputSdl = """
        schema {
          query: Query
        }

        type Query {
          products(where: ProductFilterInput): [Product!]!
        }

        type Product {
          name: String!
        }
        """;

    private const string DeclaredFilterInputSdl = """
        schema {
          query: Query
        }

        type Query {
          products(where: ProductFilterInput): [Product!]!
        }

        type Product {
          name: String!
        }

        input ProductFilterInput {
          name: StringOperationFilterInput
        }

        input StringOperationFilterInput {
          eq: String
        }
        """;

    private const string ConflictingFilterArgumentSdl = """
        schema {
          query: Query
        }

        type Query {
          products(where: ProductFilterInput): [Product!]!
          recommended(filter: ProductFilterInput): [Product!]!
        }

        type Product {
          name: String!
        }

        input ProductFilterInput {
          name: StringOperationFilterInput
        }

        input StringOperationFilterInput {
          eq: String
        }
        """;

    private const string AgreeingFilterArgumentSdl = """
        schema {
          query: Query
        }

        type Query {
          products(where: ProductFilterInput): [Product!]!
          recommended(where: ProductFilterInput): [Product!]!
        }

        type Product {
          name: String!
        }

        input ProductFilterInput {
          name: StringOperationFilterInput
        }

        input StringOperationFilterInput {
          eq: String
        }
        """;

    [Fact]
    public void MissingFilterInputTypeIsReported()
    {
        var diagnostics = Generate(MissingFilterInputSdl);

        var diagnostic = Assert.Single(diagnostics, x => x.Id == "LINQLGEN05");

        Assert.Contains("'where'", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.Contains("'products'", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.Contains("'ProductFilterInput'", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);

        // The diagnostic points at the argument itself, not at the file.
        var position = diagnostic.Location.GetLineSpan().StartLinePosition;

        Assert.Equal(5, position.Line);
        Assert.Equal(11, position.Character);
    }

    [Fact]
    public void DeclaredFilterInputTypeIsNotReported()
        => Assert.DoesNotContain(Generate(DeclaredFilterInputSdl), x => x.Id == "LINQLGEN05");

    [Fact]
    public void ConflictingFilterArgumentNameIsReported()
    {
        // Both fields return Product[], so one generated Filter method serves both: the second field's
        // argument name cannot be expressed and would be silently ignored.
        var diagnostics = Generate(ConflictingFilterArgumentSdl);

        var diagnostic = Assert.Single(diagnostics, x => x.Id == "LINQLGEN06");

        Assert.Contains("'filter'", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.Contains("'recommended'", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.Contains("'where'", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.Contains("'products'", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.Contains("'Product[]'", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);

        // The diagnostic points at the argument that is ignored, not at the file.
        var position = diagnostic.Location.GetLineSpan().StartLinePosition;

        Assert.Equal(6, position.Line);
        Assert.Equal(14, position.Character);
    }

    [Fact]
    public void AgreeingFilterArgumentNamesAreNotReported()
        => Assert.DoesNotContain(Generate(AgreeingFilterArgumentSdl), x => x.Id == "LINQLGEN06");

    [Fact]
    public void TypesAsBuildPropertySelectsRecordGeneration()
    {
        // Asserts the property reaches the generator through the same build_property channel
        // LinQL.props declares, rather than only being reachable from Generate. The schema has no
        // filter inputs, so every generated type declaration is a schema type.
        var source = string.Join("\n", Run(PlainSdl, "Record").GeneratedTrees.Select(x => x.ToString()));

        Assert.Contains("public partial record Character", source, StringComparison.Ordinal);
        Assert.Contains("public partial record Query : RootType<Query>", source, StringComparison.Ordinal);
        Assert.DoesNotContain("public partial class", source, StringComparison.Ordinal);
    }

    [Fact]
    public void UnknownTypesAsValueIsReported()
    {
        var diagnostic = Assert.Single(Generate(DeclaredFilterInputSdl, "Structs"), x => x.Id == "LINQLGEN07");

        Assert.Contains("'Structs'", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public void KnownTypesAsValuesAreNotReported()
    {
        Assert.DoesNotContain(Generate(DeclaredFilterInputSdl, "Class"), x => x.Id == "LINQLGEN07");
        Assert.DoesNotContain(Generate(DeclaredFilterInputSdl, "record"), x => x.Id == "LINQLGEN07");
    }

    [Fact]
    public void DeclaredQueryBoundToItsSchemaIsNotReported()
        => Assert.DoesNotContain(
            Generate(PlainSdl, source: DeclaredQuerySource("Filtering")),
            x => x.Id is "LINQLGEN12" or "LINQLGEN13" or "LINQLGEN14");

    [Fact]
    public void DeclaredQueryNamingAnUnknownSchemaIsReported()
    {
        var diagnostic = Assert.Single(Generate(PlainSdl, source: DeclaredQuerySource("Nope")), x => x.Id == "LINQLGEN12");

        Assert.Contains("'Value'", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.Contains("'Nope'", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);

        // The diagnostic points at the declared field, not at the file.
        Assert.Equal(23, diagnostic.Location.GetLineSpan().StartLinePosition.Line);
    }

    [Fact]
    public void DeclaredQueryUsingARootTypeTheSchemaDoesNotGenerateIsReported()
    {
        var diagnostic = Assert.Single(Generate(PlainSdl, source: DeclaredQuerySource("Filtering", "Product")), x => x.Id == "LINQLGEN13");

        Assert.Contains("'Filtering'", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.Contains("'Product'", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.Contains("'Value'", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public void DeclaredQuerySelectingATypeFieldImplicitlyIsReported()
    {
        var diagnostic = Assert.Single(Generate(PlainSdl, source: DeclaredQuerySource("Filtering", body: "x.Hero")), x => x.Id == "LINQLGEN08");

        Assert.Contains("'hero'", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.Contains("'Character'", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public void DeclaredQueryReadingAValueInItsProjectionIsReported()
    {
        var diagnostic = Assert.Single(
            Generate(PlainSdl, source: DeclaredQuerySource("Filtering", body: "x.Hero.Select(h => new { h.Name, Prefix = name })", values: "name")),
            x => x.Id == "LINQLGEN10");

        Assert.Contains("'name'", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public void DeclaredQueryDocumentIsEmitted()
        => Snapshot.Match(DeclaredQueryTree("x.Hero.Select(h => new { h.Name })"));

    [Fact]
    public void DeclaredQueryDocumentIsNamedAfterItsField()
        => Assert.Contains(
            "public const string Document = \"query Value {",
            DeclaredQueryTree("x.Hero.Select(h => new { h.Name })"),
            StringComparison.Ordinal);

    [Fact]
    public void DeclaredQueryNameThatIsNotAGraphQLNameIsReported()
    {
        // 'é' is a C# identifier character but not a GraphQL name character, so the operation this would name
        // could not be written into a document.
        var diagnostic = Assert.Single(
            Generate(PlainSdl, source: DeclaredQuerySource("Filtering", field: "Hero\u00e9")),
            x => x.Id == "LINQLGEN21");

        Assert.Contains("'Hero\u00e9'", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public void DeclaredQueryArgumentsBecomeVariables()
        => Snapshot.Match(DeclaredQueryTree("x.ExecuteCharacter(id).Select(c => new { c.Name })", "id"));

    [Fact]
    public void DeclaredQueryLiteralBecomesAValue()
        => Snapshot.Match(DeclaredQueryTree("""x.ExecuteCharacter("1").SelectAll()"""));

    [Fact]
    public void DeclaredQueryBinderTakesTheDeclarationsParameters()
        => Snapshot.Match(Assert.Single(
            Run(PlainSdl, source: TypedParameterSource).GeneratedTrees,
            x => x.FilePath.EndsWith("DeclarationsValue.g.cs", StringComparison.Ordinal)).ToString());

    [Fact]
    public void DeclaredQueryFilterIsRebuiltThroughFilterValue()
        => Snapshot.Match(DeclaredQueryTree(
            "x.Products.Filter(p => p.Name(n => n.Contains(term))).SelectAll()",
            "term",
            FilteredQuerySdl));

    [Fact]
    public void DeclaredQueryFilterCombinatorUsesCombine()
        => Snapshot.Match(DeclaredQueryTree(
            "x.Products.Filter(p => p.Name(n => n.Contains(\"widget\")).And(a => a.Name(n => n.Contains(term)))).SelectAll()",
            "term",
            FilteredQuerySdl));

    [Fact]
    public void DeclaredQuerySortArgumentBecomesAVariable()
        => Snapshot.Match(DeclaredQueryTree("x.Products.Sort(order).SelectAll()", "order", FilteredQuerySdl));

    [Fact]
    public void EmittedFilterBinderCompiles()
    {
        // The declaration is compiled against the client and filter builders the generator emits, so this
        // covers what a snapshot cannot: that a rebuilt filter is the shape FilterValue takes.
        var result = Run(FilteredQuerySdl, source: DeclaredFilterWithoutClientTypes);

        var compilation = CSharpCompilation.Create(
            "Filtered",
            [CSharpSyntaxTree.ParseText(DeclaredFilterWithoutClientTypes, cancellationToken: TestContext.Current.CancellationToken), .. result.GeneratedTrees],
            References,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var errors = compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(x => x.Severity == DiagnosticSeverity.Error).ToList();

        Assert.Empty(errors);
    }

    [Fact]
    public void DeclarationWithAProblemEmitsNoDeclaredQuery()
        => Assert.DoesNotContain(
            Run(PlainSdl, source: DeclaredQuerySource("Filtering", body: "x.Hero")).GeneratedTrees,
            x => x.FilePath.EndsWith("DeclarationsValue.g.cs", StringComparison.Ordinal));

    [Fact]
    public void EmittedBinderCompiles()
    {
        // The declaration is compiled against the client the generator emits itself, so this covers what a
        // snapshot cannot: that the binder's return type, projection reference and bound values type-check.
        var result = Run(PlainSdl, source: DeclaredQueryWithoutClientTypes);

        var compilation = CSharpCompilation.Create(
            "Emitted",
            [CSharpSyntaxTree.ParseText(DeclaredQueryWithoutClientTypes, cancellationToken: TestContext.Current.CancellationToken), .. result.GeneratedTrees],
            References,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        Assert.Empty(compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(x => x.Severity == DiagnosticSeverity.Error));
    }

    [Fact]
    public void DeclarationThatIsNotAParameterisedExpressionIsReported()
    {
        var diagnostic = Assert.Single(Generate(PlainSdl, source: NotAQuerySource), x => x.Id == "LINQLGEN14");

        Assert.Contains("'Value'", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public void DeclarationInitialisedByAFactoryIsReported()
    {
        var result = Run(PlainSdl, source: FactorySource);

        var diagnostic = Assert.Single(result.Diagnostics, x => x.Id == "LINQLGEN15");

        Assert.Contains("'Value'", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.DoesNotContain(result.GeneratedTrees, x => x.FilePath.Contains("DeclarationsValue.g.cs", StringComparison.Ordinal));
    }

    [Fact]
    public void DeclarationsNamedAlikeInTwoNamespacesAreBothEmitted()
    {
        var result = Run(PlainSdl, source: TwoNamespacesSource);

        Assert.DoesNotContain(result.Diagnostics, x => x.Severity == DiagnosticSeverity.Error);
        Assert.Equal(
            2,
            result.GeneratedTrees.Count(x => x.FilePath.Contains("DeclarationsValue.g.cs", StringComparison.Ordinal)));
    }

    // A declaration written against the client types the generator emits, selecting an entity with its key so
    // the cache is emitted too, so the emitted cache can be compiled.
    private const string CachedQueryWithoutClientTypes = """
        using System;
        using System.Linq.Expressions;
        using LinQL;
        using LinQL.Description;

        namespace Queries
        {
            public static class Declarations
            {
                [LinQLQuery("Filtering")]
                public static readonly Expression<Func<Filtering.Query, object?>> Value =
                    x => x.Hero.SelectAll();
            }
        }
        """;

    [Fact]
    public void EmittedCacheCompiles()
    {
        // The cache is emitted as syntax nodes, and every test that reads it asserts the tree rather than a
        // successful build. Compiling it beside the client it names covers what a tree cannot: that the
        // emitted Write, its key reads and its object initializers all type-check.
        var result = Run(
            EntitySelectionSdl,
            source: CachedQueryWithoutClientTypes,
            extensions: "extend schema @key(fields: \"id\")");

        Assert.Contains(
            result.GeneratedTrees,
            x => x.FilePath.EndsWith("DeclarationsValueCache.g.cs", StringComparison.Ordinal));

        var compilation = CSharpCompilation.Create(
            "Cached",
            [
                CSharpSyntaxTree.ParseText(CachedQueryWithoutClientTypes, cancellationToken: TestContext.Current.CancellationToken),
                .. result.GeneratedTrees,
            ],
            References,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        Assert.Empty(compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(x => x.Severity == DiagnosticSeverity.Error));
    }

    private const string TypedParameterSource = """
        using System;
        using System.Linq.Expressions;
        using LinQL.Description;

        namespace Filtering
        {
            public class Query
            {
                public string? Hero { get; set; }
            }
        }

        namespace Queries
        {
            public static class Declarations
            {
                [LinQLQuery("Filtering")]
                public static readonly Expression<Func<Filtering.Query, string, int?, object?>> Value =
                    (x, id, count) => x.ExecuteCharacter(id).Select(c => new { c.Name });
            }
        }
        """;

    // A declaration written against the client types the generator emits, so the emitted binder can be
    // compiled.
    private const string DeclaredQueryWithoutClientTypes = """
        using System;
        using System.Linq.Expressions;
        using LinQL;
        using LinQL.Description;

        namespace Queries
        {
            public static class Declarations
            {
                [LinQLQuery("Filtering")]
                public static readonly Expression<Func<Filtering.Query, string, object?>> Value =
                    (x, id) => x.ExecuteCharacter(id).SelectAll();
            }
        }
        """;

    // A declaration whose expression is produced by a method, so there is no source to read.
    private const string FactorySource = """
        using System;
        using System.Linq.Expressions;
        using LinQL.Description;

        namespace Queries
        {
            public static class Declarations
            {
                [LinQLQuery("Filtering")]
                public static readonly Expression<Func<Filtering.Query, object?>> Value = Build();

                private static Expression<Func<Filtering.Query, object?>> Build()
                    => x => x.Hero.Select(h => new { h.Name });
            }
        }
        """;

    // Two declarations that agree on their containing type and field name, which is legal across namespaces.
    private const string TwoNamespacesSource = """
        using System;
        using System.Linq.Expressions;
        using LinQL.Description;

        namespace First
        {
            public static class Declarations
            {
                [LinQLQuery("Filtering")]
                public static readonly Expression<Func<Filtering.Query, object?>> Value
                    = x => x.Hero.Select(h => new { h.Name });
            }
        }

        namespace Second
        {
            public static class Declarations
            {
                [LinQLQuery("Filtering")]
                public static readonly Expression<Func<Filtering.Query, object?>> Value
                    = x => x.Hero.Select(h => new { h.Name });
            }
        }
        """;

    // A declaration filtered through the client types the generator emits, so the emitted binder can be
    // compiled.
    private const string DeclaredFilterWithoutClientTypes = """
        using System;
        using System.Linq.Expressions;
        using Filtering;
        using LinQL;
        using LinQL.Description;

        namespace Queries
        {
            public static class Declarations
            {
                [LinQLQuery("Filtering")]
                public static readonly Expression<Func<Filtering.Query, string, object?>> Value =
                    (x, term) => x.Products.Filter(p => p.Name(n => n.Contains(term))).SelectAll();
            }
        }
        """;

    private const string NotAQuerySource = """
        using LinQL.Description;

        namespace Queries
        {
            public static class Declarations
            {
                [LinQLQuery("Filtering")]
                public const string Value = "not a query";
            }
        }
        """;

    private const string PlainSdl = """
        schema {
          query: Query
        }

        type Query {
          hero: Character
          character(id: ID!): Character
        }

        type Character {
          name: String!
        }
        """;

    // A schema whose query takes a filter and an order, so the binder a filter emits can be compared.
    private const string FilteredQuerySdl = """
        schema {
          query: Query
        }

        type Query {
          products(where: ProductFilterInput, order: [ProductSortInput!]): [Product!]!
        }

        type Product {
          name: String!
        }

        input ProductFilterInput {
          name: StringOperationFilterInput
          and: [ProductFilterInput!]
        }

        input StringOperationFilterInput {
          contains: String
        }

        input ProductSortInput {
          name: String
        }
        """;

    // A schema whose types cover the ways an entity key can be written.
    private const string EntityKeySdl = """
        schema {
          query: Query
        }

        type Query {
          film: Film
        }

        type Film {
          id: ID!
          title: String!
          hero: Character
        }

        type Character {
          id: ID!
          name: String!
        }
        """;

    [Fact]
    public void MultiFieldEntityKeyIsReported()
    {
        var diagnostics = Generate(EntityKeySdl, extensions: "extend schema @key(fields: \"id sku\")");

        var diagnostic = Assert.Single(diagnostics, x => x.Id == "LINQLGEN16");

        Assert.Contains("the schema", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.Contains("'id sku'", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public void UnknownEntityKeyFieldIsReported()
    {
        var diagnostics = Generate(EntityKeySdl, extensions: "extend type Film @key(fields: \"sku\")");

        var diagnostic = Assert.Single(diagnostics, x => x.Id == "LINQLGEN17");

        Assert.Contains("'Film'", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.Contains("'sku'", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public void NonLeafEntityKeyFieldIsReported()
    {
        var diagnostics = Generate(EntityKeySdl, extensions: "extend type Film @key(fields: \"hero\")");

        var diagnostic = Assert.Single(diagnostics, x => x.Id == "LINQLGEN18");

        Assert.Contains("'Film'", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.Contains("'hero'", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public void AUsableEntityKeyIsNotReported()
        => Assert.DoesNotContain(
            Generate(EntityKeySdl, extensions: "extend schema @key(fields: \"id\")"),
            x => x.Id is "LINQLGEN16" or "LINQLGEN17" or "LINQLGEN18");

    // A schema whose root field returns an entity a declaration can select without its key.
    private const string EntitySelectionSdl = """
        schema {
          query: Query
        }

        type Query {
          hero: Film
        }

        type Film {
          id: ID!
          title: String!
        }
        """;

    // A schema whose root field returns an interface a declared query has to select through.
    private const string EntityInterfaceSdl = """
        schema {
          query: Query
        }

        type Query {
          hero: Character
        }

        interface Character {
          id: ID!
          name: String!
        }

        type Film implements Character {
          id: ID!
          name: String!
          title: String!
        }
        """;

    // A stub whose type can be selected, so the declaration's body reads as a selection.
    private const string SelectableFilm = "public class Film : ICanHaveIncludes { public string? Id { get; set; } public string? Title { get; set; } }";

    [Fact]
    public void AnEntitySelectedWithoutItsKeyIsReported()
    {
        var diagnostics = Generate(
            EntitySelectionSdl,
            source: DeclaredQuerySource("Filtering", body: "x.Hero.Includes(h => new { h.Title })", heroType: "Film", extraTypes: SelectableFilm),
            extensions: "extend schema @key(fields: \"id\")");

        var diagnostic = Assert.Single(diagnostics, x => x.Id == "LINQLGEN20");

        Assert.Contains("'Declarations.Value'", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.Contains("'Film'", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.Contains("'id'", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public void ASelectionThroughAnInterfaceIsReported()
    {
        var diagnostics = Generate(
            EntityInterfaceSdl,
            source: DeclaredQuerySource(
                "Filtering",
                body: "x.Hero.SelectAll()",
                heroType: "Character",
                extraTypes: "public class Character : ICanHaveIncludes { public string? Id { get; set; } public string? Name { get; set; } }"),
            extensions: "extend schema @key(fields: \"id\")");

        var diagnostic = Assert.Single(diagnostics, x => x.Id == "LINQLGEN19");

        Assert.Contains("'Character'", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public void ANormalisedEntitySelectionIsNotReported()
        => Assert.DoesNotContain(
            Generate(
                EntitySelectionSdl,
                source: DeclaredQuerySource("Filtering", body: "x.Hero.SelectAll()", heroType: "Film", extraTypes: SelectableFilm),
                extensions: "extend schema @key(fields: \"id\")"),
            x => x.Id is "LINQLGEN19" or "LINQLGEN20");

    [Fact]
    public void TheCacheIsEmittedIntoTheDeclarationsNamespace()
    {
        // The binder calls the cache by its bare name, so the two have to share a namespace: a cache emitted at
        // the top level is only reachable through the fallback and collides with a same-named declaration in
        // another namespace.
        var cache = Assert.Single(
            Run(
                EntitySelectionSdl,
                source: DeclaredQuerySource("Filtering", body: "x.Hero.SelectAll()", heroType: "Film", extraTypes: SelectableFilm),
                extensions: "extend schema @key(fields: \"id\")").GeneratedTrees,
            x => x.FilePath.EndsWith("DeclarationsValueCache.g.cs", StringComparison.Ordinal)).ToString();

        Assert.Contains("namespace Queries", cache, StringComparison.Ordinal);
    }

    [Fact]
    public void ASchemaWithoutEntityKeysReportsNoOptOut()
        => Assert.DoesNotContain(
            Generate(
                EntitySelectionSdl,
                source: DeclaredQuerySource("Filtering", body: "x.Hero.Includes(h => new { h.Title })", heroType: "Film", extraTypes: SelectableFilm)),
            x => x.Id is "LINQLGEN19" or "LINQLGEN20");

    // Gets the generated declared-query file a source produces.
    //
    // Returns the generated source.
    private static string DeclaredQueryTree(string body, string? values = null, string sdl = PlainSdl)
        => Assert.Single(
            Run(sdl, source: DeclaredQuerySource("Filtering", body: body, values: values)).GeneratedTrees,
            x => x.FilePath.EndsWith("DeclarationsValue.g.cs", StringComparison.Ordinal)).ToString();

    private static ImmutableArray<Diagnostic> Generate(string sdl, string? typesAs = null, string? source = null, string? extensions = null)
        => [.. Run(sdl, typesAs, source, extensions).Diagnostics];

    private static GeneratorDriverRunResult Run(string sdl, string? typesAs = null, string? source = null, string? extensions = null)
    {
        SyntaxTree[] trees = source is null ? [] : [CSharpSyntaxTree.ParseText(source)];

        AdditionalText[] additionalTexts = extensions is null
            ? [new SdlFile("SDLs/Filtering.graphql", sdl)]
            : [new SdlFile("SDLs/Filtering.graphql", sdl), new SdlFile("SDLs/Filtering.extensions.graphql", extensions)];

        return CSharpGeneratorDriver.Create(
            generators: [new ClientGenerator().AsSourceGenerator()],
            additionalTexts: additionalTexts,
            optionsProvider: new NamespaceOptions(typesAs))
        .RunGenerators(CSharpCompilation.Create(
            "Filtering",
            trees,
            References,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)))
        .GetRunResult();
    }

    // The references a declared query needs to be understood: the framework, and LinQL itself for the
    // attribute and the root type it names.
    private static readonly MetadataReference[] References =
    [
        .. (AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(x => MetadataReference.CreateFromFile(x)),
        MetadataReference.CreateFromFile(typeof(LinQLOptions).Assembly.Location),
    ];

    // Builds a source file declaring one query.
    //
    // Returns the source, whose declared field is on line 24.
    private static string DeclaredQuerySource(
        string clientNamespace,
        string rootType = "Query",
        string body = "null",
        string? values = null,
        string heroType = "string",
        string extraTypes = "",
        string field = "Value")
    {
        var parameters = values is null ? "x" : $"(x, {values})";
        var valueTypes = values is null ? string.Empty : string.Concat(Enumerable.Repeat(", object?", values.Split(',').Length));

        return $$"""
            using System.Linq.Expressions;
            using LinQL;
            using LinQL.Description;

            namespace Filtering
            {
                public class Query
                {
                    public {{heroType}}? Hero { get; set; }
                }

                public class Product
                {
                    public string? Name { get; set; }
                }
                {{extraTypes}}
            }

            namespace Queries
            {
                public static class Declarations
                {
                    [LinQLQuery("{{clientNamespace}}")]
                    public static readonly Expression<System.Func<Filtering.{{rootType}}{{valueTypes}}, object?>> {{field}} = {{parameters}} => {{body}};
                }
            }
            """;
    }

    private sealed class SdlFile(string path, string content) : AdditionalText
    {
        public override string Path { get; } = path;

        public override SourceText GetText(CancellationToken cancellationToken = default)
            => SourceText.From(content);
    }

    // Supplies the additional-file metadata LinQL.props would add to the csproj.
    private sealed class NamespaceOptions(string? typesAs) : AnalyzerConfigOptionsProvider
    {
        private readonly TestOptions options = new(typesAs);

        public override AnalyzerConfigOptions GlobalOptions => this.options;

        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => this.options;

        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => this.options;
    }

    private sealed class TestOptions(string? typesAs) : AnalyzerConfigOptions
    {
        private readonly Dictionary<string, string> values = Create(typesAs);

        public override bool TryGetValue(string key, [NotNullWhen(true)] out string? value)
            => this.values.TryGetValue(key, out value);

        private static Dictionary<string, string> Create(string? typesAs)
        {
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["build_metadata.additionalfiles.LinQLClientNamespace"] = "Filtering",
            };

            if (typesAs is not null)
            {
                values["build_property.LinQLTypesAs"] = typesAs;
            }

            return values;
        }
    }
}
