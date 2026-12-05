namespace LinQL.Generated.Tests;

using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using LinQL.Description;
using LinQL.Generated.Tests.Filtering;

// The declared queries the generated-client tests send.
//
// The declarations in LinQL.StrawberryShake.Tests only select, so the value shapes a binder can build go
// untested there: a filter is rebuilt through FilterValue on every call, while a plain argument reaches the
// document as a variable of its own.
internal static class DeclaredQueries
{
    private const string Client = "LinQL.Generated.Tests.Filtering";

    /// <summary>
    /// The names of the products a filter matches, taking the filter's term and the list's <c>in</c> argument
    /// as parameters.
    /// </summary>
    [LinQLQuery(Client)]
    public static readonly Expression<Func<Query, string?, int?, IEnumerable<string>>> ProductsByName =
        (q, name, take) => q.Products
            .Filter(f => f.Name(n => n.Eq(name)))
            .In(take)
            .Select(p => p.Name);
}
