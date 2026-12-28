namespace RestApiCommunication.Interfaces;

/// <summary>
/// Supplies the ambient <see cref="IExecutionContext"/> a transmit should run inside.
/// </summary>
/// <remarks>
/// These two interfaces are kept in this project, next to their only consumer, so that callers
/// do not have to depend on a contracts assembly that carries MongoDB, Entity Framework Core and
/// other packages just for two dependency-free interfaces.
/// </remarks>
public interface IExecutionContextAccessor
{
    IExecutionContext GetExecutionContext();
}

/// <summary>
/// A scope a transmit is executed within — the seam that lets a caller wrap every remote service call in its
/// own ambient state (a unit of work, a correlation scope) without this project knowing what that is.
/// </summary>
public interface IExecutionContext
{
    TResult Execute<TResult>(Func<TResult> func);

    Task<TResult> ExecuteAsync<TResult>(Func<Task<TResult>> func);
}
