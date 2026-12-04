namespace LinQL;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using FastExpressionCompiler;
using LinQL.Caching;
using LinQL.Description;
using LinQL.Filters;

/// <summary>
/// A declared query: the document generated at build time and the projection that turns a response into
/// <typeparamref name="TData"/>.
/// </summary>
/// <typeparam name="TRoot">The root operation type the document queries.</typeparam>
/// <typeparam name="TData">The projected result type.</typeparam>
/// <param name="document">The document the generator emitted from the declaration.</param>
/// <param name="id">The id the document is registered under as a persisted operation.</param>
/// <param name="operationType">The operation the document is.</param>
/// <param name="projection">The declaration's expression, which a response is projected through.</param>
/// <param name="variables">The value of each variable the document declares, by the name it uses.</param>
/// <remarks>
/// The document does not depend on the values, so it is generated once; the values are bound to the variables the
/// document declares, and the projection is the declaration's own expression, which is compiled once per
/// declaration however often the query is bound. A generated binder returns this, so the call site is
/// <c>client.SendAsync(Queries.FilmById("1"))</c>.
/// </remarks>
public sealed class LinQLQuery<TRoot, TData>(
    string document,
    string id,
    RootOperationType operationType,
    Expression<Func<TRoot, TData>> projection,
    IReadOnlyDictionary<string, object?> variables)
    where TRoot : RootType<TRoot>
{
    // A binder builds a new query for every call but hands over the same declaration, so the projection and the
    // delegate compiled from it belong to the declaration's expression rather than to the query instance. Both
    // tables are weak, so a declaration that is no longer reachable does not keep its delegate alive.
    private static readonly ConditionalWeakTable<LambdaExpression, Expression<Func<TRoot, TData>>> Projections = new();
    private static readonly ConditionalWeakTable<Expression<Func<TRoot, TData>>, Func<TRoot, TData>> CompiledProjections = new();

    /// <summary>
    /// Gets the document to send, which does not depend on the values.
    /// </summary>
    public string Document { get; } = document;

    /// <summary>
    /// Gets the id the document is registered under when it is sent as a persisted operation.
    /// </summary>
    /// <remarks>
    /// The generator emits it beside the document, so registering the document under this id tells the server
    /// which operation a request refers to without the document having to be sent.
    /// </remarks>
    public string Id { get; } = id;

    /// <summary>
    /// Gets the operation the document is.
    /// </summary>
    public RootOperationType OperationType { get; } = operationType;

    /// <summary>
    /// Gets the declaration's expression, which a response is projected through.
    /// </summary>
    public Expression<Func<TRoot, TData>> Projection { get; } = projection;

    /// <summary>
    /// Gets the projection as the delegate a response is read through.
    /// </summary>
    /// <remarks>
    /// Compiling an expression tree costs more than running it, so the delegate is compiled once per projection
    /// expression and reused. Every call of a generated binder passes the declaring field, so they share one.
    /// </remarks>
    public Func<TRoot, TData> CompiledProjection => CompiledProjections.GetValue(this.Projection, static x => x.CompileFast());

    /// <summary>
    /// Gets the value of each variable the document declares, by the name it uses.
    /// </summary>
    public IReadOnlyDictionary<string, object?> Variables { get; } = variables;

    /// <summary>
    /// Gets the entity-cache hook the generator emitted for this declaration, or <see langword="null"/> when the
    /// operation does not take part in entity caching.
    /// </summary>
    public LinQLOperationCache<TRoot>? Cache { get; private init; }

    /// <summary>
    /// Attaches the entity-cache hook the generator emitted for this declaration.
    /// </summary>
    /// <param name="cache">The hook.</param>
    /// <returns>The query, with its cache hook attached.</returns>
    /// <remarks>
    /// The generated binder calls this, so a hand-written query keeps the operation-level cache it always had.
    /// </remarks>
    public LinQLQuery<TRoot, TData> WithCache(LinQLOperationCache<TRoot> cache)
        => new(this.Document, this.Id, this.OperationType, this.Projection, this.Variables) { Cache = cache };

    /// <summary>
    /// Binds values to the variables a generated document declares, under the id it is registered with.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="id">The id the document is registered under as a persisted operation.</param>
    /// <param name="operationType">The operation the document is.</param>
    /// <param name="projection">The declaration's expression, which carries the query's parameters.</param>
    /// <param name="values">The value of each variable, by the name the document uses.</param>
    /// <returns>The query.</returns>
    /// <remarks>
    /// Values are normalised the way the runtime translator normalises an attached argument's value, so an input
    /// object reaches the wire in camelCase with enums by name and a filter as the dictionaries Hot Chocolate
    /// expects, rather than in CLR shape.
    /// The declaration's parameters are document values, not projection inputs, so they are replaced with their
    /// defaults to leave the single-parameter projection a response is read through.
    /// A generated binder passes the id the generator emitted beside the document, so it is known without the
    /// document being hashed again.
    /// </remarks>
    public static LinQLQuery<TRoot, TData> Bind(
        string document,
        string id,
        RootOperationType operationType,
        LambdaExpression projection,
        params (string Variable, object? Value)[] values)
        => new(document, id, operationType, Project(projection), values.ToDictionary(x => x.Variable, x => FilterValue.Normalize(x.Value), StringComparer.Ordinal));

    /// <summary>
    /// Binds values to the variables a generated document declares.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="operationType">The operation the document is.</param>
    /// <param name="projection">The declaration's expression, which carries the query's parameters.</param>
    /// <param name="values">The value of each variable, by the name the document uses.</param>
    /// <returns>The query.</returns>
    /// <remarks>
    /// A query written without a generated binder has no id to pass, so it is computed from the document. The id
    /// of a persisted operation is the document's, so both paths register the same operation under the same name.
    /// </remarks>
    public static LinQLQuery<TRoot, TData> Bind(
        string document,
        RootOperationType operationType,
        LambdaExpression projection,
        params (string Variable, object? Value)[] values)
        => Bind(document, PersistedQueryId.Compute(document), operationType, projection, values);

    /// <summary>
    /// Binds one value to the variable a generated document declares, under the id it is registered with.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="id">The id the document is registered under as a persisted operation.</param>
    /// <param name="operationType">The operation the document is.</param>
    /// <param name="projection">The declaration's expression, which carries the query's parameters.</param>
    /// <param name="value">The variable's name and its value.</param>
    /// <returns>The query.</returns>
    public static LinQLQuery<TRoot, TData> Bind(
        string document,
        string id,
        RootOperationType operationType,
        LambdaExpression projection,
        (string Variable, object? Value) value)
        => Bind(document, id, operationType, projection, [value]);

    /// <summary>
    /// Binds one value to the variable a generated document declares.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="operationType">The operation the document is.</param>
    /// <param name="projection">The declaration's expression, which carries the query's parameters.</param>
    /// <param name="value">The variable's name and its value.</param>
    /// <returns>The query.</returns>
    /// <remarks>
    /// A single tuple argument would otherwise be read as the whole array the parameter takes, so a generated
    /// binder with one value needs this overload to be written the same way as one with several.
    /// </remarks>
    public static LinQLQuery<TRoot, TData> Bind(
        string document,
        RootOperationType operationType,
        LambdaExpression projection,
        (string Variable, object? Value) value)
        => Bind(document, operationType, projection, [value]);

    // Reduces a declared query's expression to the projection a response is read through.
    //
    // A declaration's parameters are document values, not projection inputs, so replacing them with their
    // defaults leaves the body that depends on the response alone. The generator reports a projection that
    // reads one as LINQLGEN10, so a body reaching this method does not depend on a value.
    //
    // Returns the projection, which takes only the root.
    private static Expression<Func<TRoot, TData>> Project(LambdaExpression declaration)
        => Projections.GetValue(declaration, static x => Reduce(x));

    // Reduces the declaration's body to the projection a response is read through, which takes only the root.
    private static Expression<Func<TRoot, TData>> Reduce(LambdaExpression declaration)
    {
        var values = new HashSet<ParameterExpression>(declaration.Parameters.Skip(1));

        return Expression.Lambda<Func<TRoot, TData>>(
            new DefaultValues(values).Visit(declaration.Body),
            declaration.Parameters[0]);
    }

    // Replaces a declaration's value parameters with their defaults.
    private sealed class DefaultValues(HashSet<ParameterExpression> parameters) : ExpressionVisitor
    {
        /// <inheritdoc />
        protected override Expression VisitParameter(ParameterExpression node)
            => parameters.Contains(node) ? Expression.Default(node.Type) : base.VisitParameter(node);
    }
}
