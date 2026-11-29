namespace LinQL.Tests.ClientGeneration;

using System;
using System.Globalization;
using HotChocolate.Language;
using LinQL.ClientGeneration;
using Xunit;

public class DeclaredQueryCacheTests
{
    // A schema whose only root field returns an entity, so a selection of it is a selection of an entity.
    private const string Sdl = """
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

    [Fact]
    public void AnEntitySelectedOnlyForItsTypenameIsReported()
    {
        // __typename is added to every non-scalar selection, so a document can name an entity and still read
        // none of its fields. There is no key to write the instance under, so the operation opts out rather
        // than caching an entity the store could never find again.
        var model = ClientGenerator.CreateModel($"{Sdl}\nextend schema @key(fields: \"id\")", "Entities", LinQLTypesAs.Class);

        var (cache, problems) = DeclaredQueryCache.Emit(
            Utf8GraphQLParser.Parse("query { hero { __typename } }"),
            model,
            "Query",
            "Entities",
            "DeclarationsValue",
            "Declarations.Value",
            Microsoft.CodeAnalysis.Location.None);

        Assert.Null(cache);

        var diagnostic = Assert.Single(problems);

        Assert.Equal("LINQLGEN20", diagnostic.Id);
        Assert.Contains("'Film'", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.Contains("'id'", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }
}
