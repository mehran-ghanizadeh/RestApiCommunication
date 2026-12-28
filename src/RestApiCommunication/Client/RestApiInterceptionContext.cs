using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RestApiCommunication.Client;

public class RestApiInterceptionContext<TContext> : IExecutionContext
    where TContext : IDisposable
{

    public Action<TContext> BeforeInterception { get; set; } = null;
    public Action<TContext> AfterInterception { get; set; } = null;
    public Func<TContext> DisposableContextFactory { get; set; } = null;

    public TResult Execute<TResult>(Func<TResult> func)
    {
        if (DisposableContextFactory is null)
            return func();

        using var ctx = DisposableContextFactory();
        BeforeInterception?.Invoke(ctx);
        var result = func();
        AfterInterception?.Invoke(ctx);
        return result;
    }

    public async Task<TResult> ExecuteAsync<TResult>(Func<Task<TResult>> func)
    {
        if (DisposableContextFactory is null)
            return await func();

        using var ctx = DisposableContextFactory();
        BeforeInterception?.Invoke(ctx);
        var result = await func();
        AfterInterception?.Invoke(ctx);
        return result;
    }
}
