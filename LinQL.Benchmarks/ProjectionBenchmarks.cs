namespace LinQL.Benchmarks;

using System.Linq.Expressions;
using BenchmarkDotNet.Attributes;
using FastExpressionCompiler;
using LinQL.Description;

/// <summary>
/// Compiles a declared query's projection per execution against reusing the compiled delegate.
/// </summary>
[MemoryDiagnoser]
[SimpleJob(warmupCount: 5, iterationCount: 10)]
public class ProjectionBenchmarks
{
    private static readonly Expression<Func<Query, int[]>> Projection = q => q.Films.Select(f => f.Episode).ToArray();

    private readonly Query response = new()
    {
        Films = [new Film { Title = "A New Hope", Episode = 4 }, new Film { Title = "The Empire Strikes Back", Episode = 5 }],
    };

    private LinQLQuery<Query, int[]> declared = null!;

    [GlobalSetup]
    public void Setup() => this.declared = LinQLQuery<Query, int[]>.Bind(
        "query linql { __typename films { __typename title episode } }",
        RootOperationType.Query,
        Projection);

    /// <summary>
    /// Gets the work an execution did before the fix: compile the projection, then run it.
    /// </summary>
    /// <returns>The projection's result.</returns>
    [Benchmark(Baseline = true)]
    public int CompilePerExecution() => this.declared.Projection.CompileFast()(this.response).Length;

    /// <summary>
    /// Gets the work an execution does now: run the projection compiled with the query.
    /// </summary>
    /// <returns>The projection's result.</returns>
    [Benchmark]
    public int CachedCompiledProjection() => this.declared.CompiledProjection(this.response).Length;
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
