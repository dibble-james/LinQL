namespace LinQL;

using System.Text.RegularExpressions;

// The rule a GraphQL name follows, in the one place both writers of a document can reach it: the runtime
// translator, which takes a name from the options, and the generator, which takes one from a declaration's field.
// A C# identifier can hold characters this rule rejects, so a name taken from one is checked before it is written.
internal static class GraphQLName
{
    private static readonly Regex Pattern = new("^[_A-Za-z][_0-9A-Za-z]*$", RegexOptions.Compiled);

    public static bool IsValid(string? name) => name is not null && Pattern.IsMatch(name);
}
