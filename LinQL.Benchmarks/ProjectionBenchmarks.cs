namespace LinQL.Benchmarks;

using System.Linq.Expressions;
using BenchmarkDotNet.Attributes;
using FastExpressionCompiler;
using LinQL.Description;

/// <summary>
/// Compiles a declared query's projection per execution against reusing the compiled delegate.
/// </summary>
/// <remarks>
/// Both benchmarks go through the binder, because that is what an execution does: a generated binder builds a
/// new <see cref="LinQLQuery{TRoot, TData}"/> for every call and hands over the declaring field, so a cache
/// that hung off the query instance would compile every time.
/// </remarks>
[MemoryDiagnoser]
[SimpleJob(warmupCount: 5, iterationCount: 10)]
public class ProjectionBenchmarks
{
    private const string Document = "query linql { __typename films { __typename title episode } }";

    private const string DocumentId = "b7c7e5b2b9b0c5b1a8f0e3d4c6a9f8e2d1c0b3a6e9f2c5d8b1a4e7f0c3d6b9a2";

    // Stands in for the field a [LinQLQuery] declaration compiles to: one expression instance, whatever the
    // binder is called with.
    private static readonly Expression<Func<Query, int[]>> Projection = q => q.Films.Select(f => f.Episode).ToArray();

    private readonly Query response = new()
    {
        Films = [new Film { Title = "A New Hope", Episode = 4 }, new Film { Title = "The Empire Strikes Back", Episode = 5 }],
    };

    /// <summary>
    /// Gets what an execution paid before the fix: bind, compile the projection, then run it.
    /// </summary>
    /// <returns>The projection's result.</returns>
    [Benchmark(Baseline = true)]
    public int CompilePerExecution() => Declare().Projection.CompileFast()(this.response).Length;

    /// <summary>
    /// Gets what an execution pays now: bind, then run the projection the declaration compiled once.
    /// </summary>
    /// <returns>The projection's result.</returns>
    [Benchmark]
    public int CachedCompiledProjection() => Declare().CompiledProjection(this.response).Length;

    // What the emitted binder does on every call: a fresh query over the declaration's own expression.
    private static LinQLQuery<Query, int[]> Declare()
        => LinQLQuery<Query, int[]>.Bind(Document, DocumentId, RootOperationType.Query, Projection);
}

/// <summary>
/// The root operation type the benchmark's declared query is bound to.
/// </summary>
[OperationType(RootOperationType.Query)]
public sealed class Query : RootType<Query>
{
    /// <summary>
    /// Gets or sets the films the projection selects from.
    /// </summary>
    public Film[] Films { get; set; } = [];
}

/// <summary>
/// A film the projection reads.
/// </summary>
public sealed class Film
{
    /// <summary>
    /// Gets or sets the film's title.
    /// </summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the film's episode number.
    /// </summary>
    public int Episode { get; set; }
}
