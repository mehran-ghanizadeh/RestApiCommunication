using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using RestApiCommunication.Client;
using RestApiCommunication.Model.Delegates;

#nullable enable

namespace RestApiCommunication.Extensions.ExecutionContext;
public static class RestApiExecutionContextExtensions
{
    public static RestApiTransmitDelegate WrapWithContext(this RestApiTransmitDelegate func, RestApiClientAbstractWrapper abstractWrapper)
    {
        if (abstractWrapper is IExecutionContextAccessor abstractWrapperContext
            && abstractWrapperContext.GetExecutionContext() is { } executionContext)
        {
            return (requestContent, url, timeout, options) =>
                executionContext.Execute(() => func(requestContent, url, timeout, options));
        }

        return func;
    }

    public static RestApiTransmitDelegateAsync WrapWithContextAsync(this RestApiTransmitDelegateAsync func, RestApiClientAbstractWrapper abstractWrapper)
    {
        if (abstractWrapper is IExecutionContextAccessor abstractWrapperContext
            && abstractWrapperContext.GetExecutionContext() is { } executionContext)
        {
            return (requestContent, url, options) =>
                executionContext.ExecuteAsync(() => func(requestContent, url, options));
        }

        return func;
    }
}
