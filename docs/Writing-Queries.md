All queries start from a `RootType<T>` which the source generator will create for
you.  You can then project a result from it using a C# `Expression` which has it's
limitations, much like with Entity Framework, but still very powerful.  This library
is fairly new, and if you've ever looked into Expression Trees, hopefully you'll 
understand that it will take time to cover all the bases.  A range of expressions 
can be converted as demonstrated by [the `TranslationProviderTests`](https://github.com/dibble-james/LinQL/blob/interface-support/LinQL.Tests/Translation/TranslationProviderTests.cs).  If you come
accross something that doesn't work, please raise an issue or a pull request with 
a supporting test.

### Naming the operation
Every document declares its operation as `linql`, which is the name a server reports in its telemetry:
```graphql
query linql {
  __typename
  number
}
```

Set `LinQLOptions.OperationName` to name it after the call instead, so one query can be told from another
in the server's traces:
```csharp
var client = graph.WithLinQL(new LinQLOptions { OperationName = "GetNumber" });
```
```graphql
query GetNumber {
  __typename
  number
}
```
The name has to be a GraphQL name; anything else is rejected with `ArgumentException` when the query is
translated. It applies to expressions translated when the query is sent. A declared query is named after the field
it is declared as instead, because its document is generated at build time: `Queries.FilmTitleById` sends
`query FilmTitleById(…)` whatever the options say, and a field whose name is not a GraphQL name is `LINQLGEN21`.

### Field selection
By default, if an expression terminates on a type, it will get all the scalar fields
available on that type.  For example if you have a type like such:
```csharp
[OperationType]
public class Root
{
    public ExampleType ExampleType { get; set; }
}

public class ExampleType
{
    public int Number { get; set; }

    public string Text { get; set; }

    [GraphQLOperation]
    public bool IsTrue() => true;

    public IEnumerable<string> Strings { get; set; }

    public ExampleType Nested { get; set; }

    [GraphQLOperation]
    public ExampleType GetNestedById(int id) { get; set; }
}
```
If you were to query:
```csharp
(Root x) => x.ExampleType;
```
would produce:
```graphql
query linql {
  __typename
  exampleType {
    __typename
    number
    text
  }
}
```
Every document carries `__typename` on each selection of an object, interface or union type and on
the root selection set itself, so a response says which type each entity is without the projection
having to ask. The rule is unconditional and not configurable: the document is part of the operation
cache key, so a switch would file the same query under two different keys. A subscription omits it at
the root, because GraphQL does not allow `__typename` in a subscription's root selection set.

And if you query:
If you were to query:
```csharp
(Root x) => x.ExampleType.Nested;
```
would produce:
```graphql
query linql {
  __typename
  exampleType {
    __typename
    nested {
      __typename
      number
      text
    }
  }
}
```
The lambda synax we're using here might look a little odd, we're used to having the compiler
infer the parameter type IE `x => x` but here we're doing `(Root x) => x`.  This is mearly a
suggestion as it gives a hint to the compiler what generic types are in play instead of having
to do `Query<Root, int>(x => x.Number)` which is ever so slightly verbose.  Any suggestions on
how to improve this are welcome!

If you would like to explicitly request all fields there is a helper method `SelectAll`
so you could do
```csharp
(Root x) => x.ExampleType.SelectAll().Nested;
```
which would produce:
```graphql
query linql {
  __typename
  exampleType {
    __typename
    number
    text
    nested {
      __typename
      number
      text
    }
  }
}
```

You can also of course project to get specific results:
```csharp
(Root x) => new { x.ExampleType.Number, x.ExampleType.Nested.Text, IsAvailable = x.ExampleType.IsTrue() };
```
Or if you suppose an array of ExampleTypes you can use the native LINQ `Select` on arrays too:
```csharp
(Root x) => x.ExampleTypes.Select(y => new { y.Number, y.Text, IsAvailable = y.IsTrue() });
```
You can then of course do whatever you like with the results
```csharp
(await Query((Root x) => x.ExampleTypes.Select(y => new { y.Number, y.Text, IsAvailable = y.IsTrue() })))
    .Where(x => x.IsAvailable).ToList();
```

Another scenario is where you have the results of an operation or a nested type that you need to retrieve fields from. In this instance you can use the `Project` helper method.
```csharp
(await Query((Root x) => new { Number = x.ExampleType.Number, Obj = x.ExampleType.GetByNumber(123).Project(y => new { y.Number, y.Text }) });
```

### Adding extra fields with `Includes`

The document only asks for the fields the projection uses. When something other than the projection
needs a field — an id for a cache key, a related object you only inspect afterwards — add it with
`Includes`:

```csharp
var films = await Query((Root x) => x
    .Films
    .Includes(f => f.Characters.Select(c => c.Name))
    .Select(f => new { f.Title }));
```

`Includes` is a translation-only modifier: it returns its receiver and has no effect at runtime, so the
projection in `OriginalQuery` is unchanged. The fields its lambda selects are added to the field it is
called on, which means it can target a nested selection rather than only the document root:

```csharp
(Root x) => x.Film.Includes(f => f.Director)
```

adds `director` to the `film` selection. On a collection the lambda receives the element type, so
`x.Films.Includes(f => …)` reads `f` as a film. The order of `Includes`, `Filter`, `First`, `Sort` and
`Select` does not matter: each call attaches to the field its receiver resolves to.

`Includes` also works inside a `Select` or an `On` lambda, where it attaches to the selection that lambda
is scoped to. `x.Films.Select(f => f.Includes(x => x.Director))` produces the same document as
`x.Films.Includes(f => f.Director)`, and on an interface field it adds the fields the interface itself
declares — a field of an implementing type is still written with `OfType<T>()` or `On<T>()`.

The generated types implement `ICanHaveIncludes`, and `Includes` is constrained to it, so a scalar or an
input object is a compile error rather than a rejected query. A hand-written client type implements the
interface to opt in, and declares collection fields as arrays: the two overloads cover `T` and `T[]`.

Because the extra field is part of the document, it is part of the operation cache key, so a query with
and without the include are two cached operations.

### Filtering

Hot Chocolate filtering is a resolver *argument* (`products(where: ProductFilterInput)`), not a
selection modifier, so LinQL exposes it as its own operation rather than translating `Where`.
The reasoning is covered in [Why not `Where`](#why-not-where).

#### The generated extensions

When an SDL field takes an argument whose input type is named `<Something>FilterInput`, the
generated client gets a `Filter` extension method for the field's type. For this SDL:

```graphql
type Query {
  products(where: ProductFilterInput): [Product!]!
}
```

the generator produces an extension that takes a builder for the filter, plus a builder class for
every filter input type:

```csharp
public static class FieldExtensions
{
    [GraphQLFilter(Argument = "where", GQLType = "ProductFilterInput")]
    public static Product[] Filter(
        this Product[] source,
        Expression<Func<ProductFilterInputBuilder, ProductFilterInputBuilder>> filter) => source;
}

public partial class ProductFilterInputBuilder
{
    [GraphQLFilterField(Name = "price")]
    public ProductFilterInputBuilder Price(Func<DecimalOperationFilterInputBuilder, DecimalOperationFilterInputBuilder> price) => this;

    [GraphQLFilterField(Name = "name")]
    public ProductFilterInputBuilder Name(Func<StringOperationFilterInputBuilder, StringOperationFilterInputBuilder> name) => this;
}
```

Calling it sends the filter as a variable:

```csharp
var products = await client.SendAsync((Root q) => q
    .Products
    .Filter(f => f
        .Price(p => p.Gt(10))
        .Name(n => n.Contains("widget")))
    .Select(p => new { p.Id, p.Name, p.Price }));
```

```graphql
query linql($var1: ProductFilterInput) {
  __typename
  products(where: $var1) {
    __typename
    id
    name
    price
  }
}
```

```json
{ "var1": { "price": { "gt": 10 }, "name": { "contains": "widget" } } }
```

The argument name and type come from the SDL, so a filter convention that renames the argument
still works, and every filter input type in the SDL gets a builder named `<TypeName>Builder`. The
`<Something>FilterInput` name is Hot Chocolate's convention and is what the generator looks for (a
type named exactly `FilterInput` is treated as an ordinary input); a custom convention that renames
the input type needs the extension and builders added by hand for now.

Because the extension is declared on the field's type rather than on the field, one `Filter` method
serves every field returning that type, so those fields have to name the filter argument the same
way. Hot Chocolate's convention does that schema-wide; when an SDL disagrees the generator reports
`LINQLGEN06` on the argument that would be ignored.

The generated input objects still work too: pass one to `Filter` instead of a lambda and it is
normalised the same way as a builder, with unset operations dropped. That only works because the generated input
types declare every operation nullable. A hand-written filter type has to do the same — a
non-nullable value type (`decimal`, `bool`) cannot say "not set", so normalising one throws rather
than silently filtering on `0` or `false`.

#### Fields with other arguments

A filterable field usually takes more than the filter — `products(where:, order:, first:)` under
Hot Chocolate's paging conventions. Each of those arguments gets an extension method of its own,
named after the argument, so the call site reads like the field's argument list:

```graphql
type Query {
  featured(first: Int!, where: ProductFilterInput, order: [ProductSortInput!]): [Product!]!
}
```

```csharp
[GraphQLArgument(Name = "first", GQLType = "Int!")]
public static Product[] First(this Product[] source, int first) => source;

[GraphQLArgument(Name = "order", GQLType = "[ProductSortInput!]")]
public static Product[] Order(this Product[] source, ProductSortInput[]? order = null) => source;

[GraphQLArgument(Name = "order", GQLType = "[ProductSortInput!]")]
public static Product[] Sort(this Product[] source, ProductSortInput[]? order = null) => source;
```

`order` also gets a `Sort` alias, because ordering is the one argument every call site reads as a verb;
both attach the same `order` argument. The other arguments keep the schema's spelling, so the call
site still names what the field declares.

There is no fixed list of paging names: every argument a *filterable* field declares gets a method,
so `first`, `after`, `last`, `before` or a custom name all arrive on their own — the small schema
above simply declares only `first`. A field with no filter argument gets no extensions at all, so a
paged field that takes no `where` has to be queried through its `Execute…` method.

```csharp
client.SendAsync((Root q) => q
    .Featured
    .First(10)
    .Filter(f => f.Price(p => p.Gt(10)))
    .Sort(sorts)
    .Select(p => new { p.Name }));
```

```graphql
query linql($var1: Int!, $var2: ProductFilterInput, $var3: [ProductSortInput!]) {
  __typename
  featured(first: $var1, where: $var2, order: $var3) {
    __typename
    name
  }
}
```

The order of the calls does not matter: each one adds an argument to the field the expression
selects, so a filter can be applied to a paged field without a special signature for every
combination. A required GraphQL argument is a required parameter, so a document the server would
reject for a missing argument does not compile. Sorting and paging themselves are still not
translated — the value is attached as an argument, nothing more.

Argument values are sent in the shape GraphQL variables take rather than their CLR shape: input
object fields are camelCased (or use their `[JsonPropertyName]` when the type declares one),
properties marked `[JsonIgnore]` are left out, enums go out by name, unset fields are dropped, a
dictionary stays a JSON object with its keys unchanged, a type that declares `[JsonConverter]` is
written by that converter, and a `JsonElement` is written as the JSON it already holds, so
`new ProductSortInput { Price = SortEnumType.DESC }` becomes `{"price":"DESC"}`.

#### Only the operations you set are sent

The builder records only the operations you call, and a generated input object passed to `Filter`
is normalised the same way: unset properties, including empty nested objects, are
dropped, so only what you set appears in the variable. Enums are sent by name.

This matters because Hot Chocolate treats `null` as a **value**, not as absence: on a nullable
property `{ "eq": null }` means `IS NULL` and silently narrows the results, and on a non-nullable
property it is an error. An entirely empty filter (`{}`) is worse: Hot Chocolate 13 throws and
Hot Chocolate 16 silently returns every row. LinQL refuses to send either — a filter with no
operations throws an `InvalidOperationException` instead, so omit the extension to query without a
filter.

#### Nested objects, `and`/`or` and collections

Nested inputs work exactly like scalar ones:

```csharp
.Filter(f => f.Brand(b => b.Name(n => n.Eq("acme"))))
// => { "brand": { "name": { "eq": "acme" } } }
```

`And` and `Or` take further filter inputs. Anything already set on the filter is folded into the
first branch of the combinator, because sibling fields are `AND` in Hot Chocolate:

```csharp
.Filter(f => f.Price(p => p.Gt(10)).Or(o => o.Name(n => n.Eq("widget"))))
// => { "or": [ { "price": { "gt": 10 } }, { "name": { "eq": "widget" } } ] }
```

Collection filters use the wrapper Hot Chocolate generates for the element type. It has `some`,
`all`, `none` and `any` and nothing else:

```csharp
.Filter(f => f.Tags(t => t.Some(s => s.Label(l => l.Eq("new")))))
// => { "tags": { "some": { "label": { "eq": "new" } } } }
```

`some` is `Any`, `all` is `All` (vacuously true on an empty list), `none` is `!Any` and
`any: false` matches empty lists. `in`/`nin` belong to the element filter, so "has any of" is
`Some(s => s.Label(l => l.In(values)))`. There is no `not` field anywhere in the schema; use the
negated operations (`neq`, `nin`, `ncontains`, `ngt`, …).

#### Why not `Where`

`.Where(p => p.Price > 10)` is **not** translated into a filter argument. `ExpressionTranslator`
has no case for it, so the predicate stays in `OriginalQuery` and is applied by the adapter
*after* the response arrives: the full result set is still fetched and then filtered in memory.
There is no plan to map it onto `where`, because the two are not the same operation:

- Hot Chocolate's vocabulary is per schema (`gt`, `contains`, `some`, `in`, negated variants …),
  while a C# predicate is arbitrary. Any automatic mapping would silently change results —
  `p.Price > 10` and `price.gt(10)` already differ for nulls.
- `Where` cannot express `or` at the top level without rewriting the expression, and rewriting a
  predicate into the server's vocabulary is exactly the lossy translation this design avoids.
- It would move evaluation from the client to the server without the caller asking, which changes
  both the number of rows fetched and which rows are returned.

Filtering is therefore explicit and one-to-one with the schema. `Where` keeps working as before
for shaping results you already have.

#### Not covered

- Translating sorting (`order`) and paging. Any argument a filterable field declares can be attached
  — `first`, `after`, `last`, `before`, `order` — but the values are passed through as given, and the
  `…Connection` shape that cursor paging middleware returns has no selection support yet.
- Filtering an interface-typed field by its implementations' fields. Hot Chocolate generates the
  filter input from the interface itself (`SearchResultFilterInput`, holding only the interface's
  fields), and the generator follows the SDL. A filter *is* accepted on an interface-returning
  resolver — the end-to-end tests cover exactly that — but only that input type can be sent.

#### Prerequisites

The SDL must contain the filter input types, so export it from a server with `AddFiltering()` or
`[UseFiltering]`. Hot Chocolate 16 disables introspection by default; use `GET /graphql?sdl` or
the Hot Chocolate CLI to produce the SDL.

Filtering lives in `LinQL` itself, so the Strawberry Shake adapter supports it the same way.

### Declared queries

Everything above is translated when the query is sent: the expression becomes a document, the document is
cached against its own text, and the response is projected. A declared query moves that translation to build
time. The expression is written once, the document is generated once, and a call site only supplies values.

```csharp
using System.Linq.Expressions;
using LinQL.Description;

public static class Queries
{
    [LinQLQuery("StarWars.Types")]
    public static readonly Expression<Func<Root, string, string?>> FilmTitleById =
        (q, id) => q.ExecuteFilm(id).Select(f => f.Title);
}
```

The first lambda parameter is the schema's root type, as it is for a runtime expression. The remaining
parameters are the query's values, and the last type argument is what the response is projected to — a
projection to an anonymous type declares `object?`, because the type cannot be named in a field declaration.

#### The attribute

`[LinQLQuery]` takes the `LinQLClientNamespace` of the SDL the query is written against, which is the same
value you put on the `<AdditionalFiles>` item. It is required rather than inferred: a project may reference
several SDLs, and a declaration's meaning should not depend on which other types happen to be in scope.

It is applied to a field that is `static` and holds an `Expression<Func<TRoot, …>>`. Anything else is
`LINQLGEN14`, including a `const string` that looks like a query, because there is no expression to translate.

#### What the generator emits

A companion class in the declaration's namespace, named after the declaring type and field — `Queries` and
`FilmTitleById` become `QueriesFilmTitleById` — holding the document and the operation's name as constants, and
a binder named after the field:

```csharp
public static global::LinQL.LinQLQuery<global::StarWars.Types.Root, string?> FilmTitleById(string id)
    => global::LinQL.LinQLQuery<global::StarWars.Types.Root, string?>.Bind(
        Document,
        OperationName,
        global::LinQL.Description.RootOperationType.Query,
        global::Queries.FilmTitleById,
        ("var1", (object?)id));
```

The binder keeps the lambda's parameters and their declared types, so a call reads like any other method:

```csharp
var title = await client.SendAsync(QueriesFilmTitleById.FilmTitleById("1"));
```

A declaration with any diagnostic produces no document and no binder. Emitting the part that could be
translated would build a query that silently differs from the code it was generated from, which is worse than
a build failure.

#### Values and variables

An argument is either one of the query's parameters, which becomes a variable, or a value the compiler can
see, which is written into the document. There is no runtime translator to fall back on, so the split is
decided at build time:

| Declaration | Document |
|---|---|
| `q.ExecuteCharacter(id)` with parameter `id` | `character(id: $var1)`, `$var1: ID!` |
| `q.ExecuteCharacter("1")` | `character(id: "1")` |
| `q.ExecuteCharacter(Id)` where `const string Id = "1"` | `character(id: "1")` |
| `q.ExecuteEpisodes(Episode.EMPIRE)` | `episodes(only: EMPIRE)` |
| `q.ExecuteCharacters(new[] { "1", "2" })` | `characters(ids: ["1", "2"])` |
| `q.ExecuteSearch(new SearchInput { Name = name })` | `search(where: { name: $var1 })`, `$var1: String` |

- Variable names are `var1`…`varN` in traversal order, the same numbering a runtime expression produces.
- A variable's type comes from the SDL argument, not from the C# parameter: `names(ids: [ID!]!)` yields
  `$var1: [ID!]!`. A parameter filling two arguments therefore attaches two variables, which the binder maps
  back to its one value.
- Values and variables mix inside an input object, because GraphQL input literals allow it. A parameter
  standing in an initialiser is still `$varN`, typed from the position it stands in.
- Anything else is `LINQLGEN11`: a method call, a property getter, `DateTime.Now`, a captured local or field.
  There is no runtime fallback by design — a value that looks precomputed but is evaluated per call would
  make the document a lie.

Names and types come from the SDL throughout, and a value that is valid C# but wrong for the schema is left
for the server to reject, as it is on the runtime path. Declared queries do not add build-time type
validation.

#### What translates

Selections and fragments are the ones described above, because they are checked against the same schema:

| Declaration | Document |
|---|---|
| `q.Hero.Select(h => new { h.Name })` | `hero { __typename name }` |
| `q.Hero.SelectAll()` | every scalar field the SDL lists for `Hero` |
| `q.Hero.Includes(h => h.Friend.Select(f => new { f.Name }))` | adds `friend` to `hero`'s selection |
| `q.Products.Filter(p => p.Price(x => x.Gt(min)))` | `products(where: $var1)`, `$var1: ProductFilterInput` |
| `q.Products.Sort(order)` | `products(order: $var1)`, `$var1: [ProductSortInput!]` |
| `q.Result.On((Character c) => c.Name)` | `result { __typename ... on Character { __typename name } }` |
| `((Character)q.Result).Name` | the same fragment, written without `On` |
| `q.Results.OfType<Film>().Select(f => new { f.Title })` | `results { __typename ... on Film { __typename title } }` |

- **`Includes`, `On`, casts and `OfType` attach to the selection they are called on**, exactly as they do at
  runtime, so the same expression produces the same document on either path.
- **A chain is read from the outside in**, so `Select`, `SelectAll`, `Includes` and `On` combine in source
  order without needing a merge step.
- **A cast is a type condition**, so `((Film)q.Result).Title` and `q.Result.On((Film f) => f.Title)` write the
  same inline fragment. A cast with nothing selected from it writes the type's scalar fields, as `SelectAll`
  does. A cast found inside a `Select` body belongs to the projection's own selection set, not the enclosing
  one.
- **`OfType<T>()` filters a collection to a possible type**, so its fragment lives in the field's selection and
  whatever is chained after it selects from the filtered type.
- **A type the schema does not declare is reported**, naming the type. Whether it can actually be a member of
  the union is the server's business, as above.

#### Filters and sorting

`Filter`, `Order` and `Sort` are read from the same extensions the generated client gives the field, so a filter
is written the way it is at runtime:

```csharp
[LinQLQuery("StarWars.Types")]
public static readonly Expression<Func<Root, decimal, Product[]>> ExpensiveProducts =
    (q, min) => q.Products.Filter(p => p.Price(x => x.Gt(min))).SelectAll();
```

A filter is **one variable holding the whole filter**, because that is the shape Hot Chocolate's `where`
argument takes: nested dictionaries, not a variable per operation. The values inside the lambda are therefore
rebuilt when the query is sent, through `FilterValue`, rather than becoming variables of their own:

```csharp
public static global::LinQL.LinQLQuery<global::StarWars.Types.Root, Product[]> ExpensiveProducts(decimal min)
    => global::LinQL.LinQLQuery<…>.Bind(
        Document,
        OperationName,
        global::LinQL.Description.RootOperationType.Query,
        global::Queries.ExpensiveProducts,
        ("var1", global::LinQL.Filters.FilterValue.Create()
            .Set("price", global::LinQL.Filters.FilterValue.Create().Set("gt", (object?)min))));
```

- The document is the same whatever `min` is, which is what keeps a declared query cacheable.
- `and` and `or` fold everything built before them into their first branch, exactly as the runtime
  translator's `Combine` does, so `p.Price(x => x.Gt(10)).And(a => a.Name(n => n.Eq("x")))` is
  `{ and: [{ price: { gt: 10 } }, { name: { eq: "x" } }] }`.
- A filter value may be a parameter, a constant, an enum member, or a list of those. Anything the compiler
  cannot see through — a method call, a property, a captured local — is `LINQLGEN11`, never a runtime fallback.
- An empty filter is `LINQLGEN09`: there is no operation to send, so the filter should be omitted instead.
- `Sort`/`Order` are ordinary arguments. `Sort(order)` binds `$var1`, and an initialiser is written into the
  document with any parameter inside it still a variable — `Sort(new[] { new ProductSortInput { Name = direction } })`
  is `order: [{ name: $var1 }]`.
- An argument attached twice is `LINQLGEN09` naming the field and the argument, because `Order` and `Sort` both
  name `order`.

#### The projection rule

The document does not depend on the values, so a projection that read one would be compiled with `default`
substituted for it and return a result that looks computed and is not. `LINQLGEN10` reports a value used
anywhere in a selection:

```csharp
// Reported: the projection is the value itself.
(q, name) => q.Hero.Select(h => name)

// Reported: the value is part of the projected object.
(q, name) => q.Hero.Select(h => new { h.Id, Label = name })

// Reported: the value is read from, not just mentioned.
(q, name) => q.Hero.Select(h => name.ToUpper())

// Accepted: an argument is the one place a value belongs.
(q, name) => q.ExecuteSearch(new SearchInput { Name = name })
```

A value is checked for before a shape, so `h.Select(name)` names the value as the problem rather than
reporting that a projection has to be an expression taking the field's type.

#### Diagnostics

| Id | Reported when |
|----|---------------|
| `LINQLGEN08` | a field returning a type is selected without `.Select(...)` or `.SelectAll()` |
| `LINQLGEN09` | the construct cannot be translated: a member the schema does not declare, an argument the field does not declare, or a fragment the document cannot name |
| `LINQLGEN10` | a projection reads one of the query's values |
| `LINQLGEN11` | an argument's value cannot be written: it is not a parameter, a constant, an enum member, or an initialiser of those |
| `LINQLGEN12` | the named client namespace is not declared by any SDL in the project |
| `LINQLGEN13` | the schema exists but does not generate the root type the expression uses |
| `LINQLGEN14` | the member is not a static `Expression<Func<TRoot, TData>>` field |
| `LINQLGEN15` | the field is not initialised with a lambda, so there is no expression source to read |
| `LINQLGEN21` | the field's name is not a GraphQL name, so the document cannot be named after it |

All are errors on the declaration. 08–11 are the translator's rules and match the runtime path's behaviour;
12–15 and 21 happen before translation, when the declaration is matched to a schema, its name is read, and its
source is read.

The document is generated from the lambda's *source*, which is why `15` exists: a field built by a method —
`= Build()` — cannot be translated, and reporting that is better than emitting nothing and leaving the call
site to fail on a missing binder.

#### Naming the operation

The document is named after the field, so `QueriesFilmTitleById.FilmTitleById` sends
`query FilmTitleById($var1: ID!) { … }` and a server's telemetry names the operation instead of reporting every
LinQL call as the same one. The name is the field's, so renaming the field renames the operation — and the
persisted id with it, because the id is the document's hash.

#### Sending one

`SendAsync` runs a declared query or mutation on both adapters. A declared subscription uses the adapter's
stream method — `Watch` on Strawberry Shake, `CreateSubscriptionStream` on `GraphQL.Client`:

```csharp
var title = await client.SendAsync(QueriesFilmTitleById.FilmTitleById("1"));

var numbers = client.Watch(QueriesNumbers.Numbers());
var stream = graph.CreateSubscriptionStream(QueriesNumbers.Numbers());
```

`SendAsync` refuses a subscription, because a subscription is a stream rather than a single response. The
declared path still goes through the same cache as the runtime one, but the document is a constant, so cached
operations differ only by their variables.

#### Persisted operations

A declared query is the same text on every call, so it can be registered on the server once and then sent by id.
The generator emits the id beside the document, and one registry for the project:

```csharp
public static class QueriesFilmTitleById
{
    public const string Document = "query FilmTitleById($var1: ID!) { … }";
    public const string OperationName = "FilmTitleById";
    public const string DocumentId = "…";

    public static global::LinQL.LinQLQuery<…> FilmTitleById(string id) => …;
}

namespace LinQL.Generated;

public static class PersistedQueries
{
    public static IReadOnlyDictionary<string, string> Documents { get; }
}
```

- The id is the lowercase hexadecimal SHA-256 of the document's UTF-8 bytes, which is the id Hot Chocolate
  computes with `.AddSha256DocumentHashProvider(HashFormat.Hex)`. `LinQLQuery.Id` carries the same value.
- The build writes the files when the project sets an output directory:

  ```xml
  <LinQLPersistedOperationOutput>persisted-operations</LinQLPersistedOperationOutput>
  ```

  One `<id>.graphql` file is written per document, relative to the project unless the path is absolute — the
  layout `AddFileSystemOperationDocumentStorage` reads, so that directory is what you deploy. The property is
  empty by default, so a project that never sets it writes nothing. The target runs after the project builds,
  and also removes files it wrote earlier whose declaration is gone, so a renamed query leaves no orphan. What
  it wrote is recorded in `linql-<project>.manifest` beside the project file, which you can commit or ignore,
  and it removes only its own documents — so several projects can share a directory and a document you wrote by
  hand is never touched. A query two projects declare is one file, so it disappears when one of them drops it,
  until the other builds again.
- `PersistedQueries.Documents` is the same map for a storage that reads its documents from code instead.
- A query written inline has no build-time id, so it is always sent as a document. On Strawberry Shake a
  declared query is sent by id when `PersistedOperations` is set ([details](StrawberryShake.md#declared-queries)).

#### Not covered

- Fields that both a projection and an `Includes` select are not de-duplicated. GraphQL merges them, so the
  document is valid, just redundant.
- A `Select`, `SelectAll` or `Includes` argument must be a lambda; there is no inline-value form to translate.
- A declared query's projection is compiled per call, exactly as a runtime expression's is.
- A filter argument the schema declares as a list is not translated, because a filter is one value: the pass
  reports it rather than guessing which entry a lambda sets.
