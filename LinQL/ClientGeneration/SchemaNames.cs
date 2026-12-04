namespace LinQL.ClientGeneration;

using LinQL.Expressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

// The rules that turn GraphQL names into the C# names the generator emits.
//
// Every rule here is a pure function of a name, so they live apart from SchemaModel: an emitter or a diagnostic
// can apply them without holding a schema.
internal static class SchemaNames
{
    // Hot Chocolate names the input type of a where argument this way, and the generator keys its filter
    // builders, extensions and diagnostics on it.
    internal const string FilterInputSuffix = "FilterInput";

    /// <summary>
    /// Gets whether a type name is a filter input type's name.
    /// </summary>
    /// <param name="typeName">The type name.</param>
    /// <returns><see langword="true"/> when the name ends in the filter input suffix.</returns>
    public static bool IsFilterInputType(string typeName)
        => typeName.Length > FilterInputSuffix.Length && typeName.EndsWith(FilterInputSuffix, StringComparison.Ordinal);

    /// <summary>
    /// Gets the name of the fluent builder generated for a filter input type.
    /// </summary>
    /// <param name="filterTypeName">The filter input type's name.</param>
    /// <returns>The builder's name.</returns>
    public static string FilterBuilderName(string filterTypeName) => filterTypeName + "Builder";

    /// <summary>
    /// Gets the C# member name for a GraphQL field or argument name.
    /// </summary>
    /// <param name="field">The GraphQL name.</param>
    /// <returns>The name with its first character upper-cased.</returns>
    public static string FieldName(string field)
        => char.ToUpperInvariant(field.First()) + field.ToCamelCase().Substring(1);

    /// <summary>
    /// Gets the name of the method that selects a field carrying arguments.
    /// </summary>
    /// <param name="field">The GraphQL field name.</param>
    /// <returns>The method's name.</returns>
    /// <remarks>
    /// A field with arguments is selected through a method rather than a property, so the generator that
    /// emits it and the translators that read it back all go through this one spelling.
    /// </remarks>
    public static string ExecuteName(string field) => "Execute" + FieldName(field);

    /// <summary>
    /// Gets whether a name is one a GraphQL document can carry.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns><see langword="true"/> when the name is a letter or an underscore followed by letters, digits or underscores.</returns>
    /// <remarks>
    /// A C# identifier can hold characters a GraphQL name cannot, so a name taken from one has to be checked
    /// before it is written into a document rather than passed through.
    /// </remarks>
    public static bool IsGraphQLName(string name)
    {
        if (name.Length == 0 || !IsNameCharacter(name[0], first: true))
        {
            return false;
        }

        for (var index = 1; index < name.Length; index++)
        {
            if (!IsNameCharacter(name[index], first: false))
            {
                return false;
            }
        }

        return true;

        static bool IsNameCharacter(char character, bool first)
            => character is '_' || (character >= 'A' && character <= 'Z')
            || (character >= 'a' && character <= 'z')
            || (!first && character >= '0' && character <= '9');
    }

    /// <summary>
    /// Gets the identifier for a GraphQL name, escaping it when it is a C# keyword.
    /// </summary>
    /// <param name="name">The GraphQL name.</param>
    /// <returns>The identifier.</returns>
    public static SyntaxToken IdentifierFor(string name)
        => SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None
            ? SyntaxFactory.VerbatimIdentifier(SyntaxTriviaList.Empty, name, name, SyntaxTriviaList.Empty)
            : SyntaxFactory.Identifier(name);
}
