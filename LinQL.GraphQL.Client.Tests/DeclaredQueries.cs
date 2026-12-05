namespace LinQL.GraphQL.Client.Tests;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using LinQL.Description;
using LinQL.GraphQL.Client.Tests.Filtering;

// The declared query the adapter tests send.
//
// The declarations in LinQL.Generated.Tests are only compiled and run against the documents they emit; this one
// goes through SendAsync, so it shows the adapter sends the document and the values the declaration bound.
internal static class DeclaredQueries
{
    private const string Client = "LinQL.GraphQL.Client.Tests.Filtering";

    /// <summary>
    /// The names of the featured products a filter matches, taking the filter's term and how many products the
    /// server should consider as parameters.
    /// </summary>
    [LinQLQuery(Client)]
    public static readonly Expression<Func<Query, string?, int, IEnumerable<string>>> FeaturedByName =
        (q, name, take) => q
            .Featured
            .First(take)
            .Filter(f => f.Name(n => n.Ncontains(name)))
            .Select(p => p.Name);
}
