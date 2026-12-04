namespace LinQL;

using LinQL.Description;

/// <summary>
/// LinQL configuration
/// </summary>
public class LinQLOptions
{
    /// <summary>
    /// The name an operation is declared under when <see cref="OperationName"/> is not set.
    /// </summary>
    public const string DefaultOperationName = "linql";

    /// <summary>
    /// Gets the scalar types discovered in the schema
    /// </summary>
    /// <remarks>
    /// The native scalars are copied rather than shared, so generated <c>WithKnownScalars</c> calls
    /// only affect the options they are made on.
    /// </remarks>
    public ICollection<Scalar> Scalars { get; } = [.. Scalar.NativeScalars];

    /// <summary>
    /// Gets or sets the name every operation translated at runtime is declared under.
    /// </summary>
    /// <remarks>
    /// A server reports the operation name in its telemetry, so naming the operation after the call is what
    /// tells one LinQL query apart from another. It has to be a GraphQL name, which is checked when a query is
    /// translated. A declared query is named after its field instead, because its document is generated at build
    /// time.
    /// </remarks>
    public string OperationName { get; set; } = DefaultOperationName;
}
