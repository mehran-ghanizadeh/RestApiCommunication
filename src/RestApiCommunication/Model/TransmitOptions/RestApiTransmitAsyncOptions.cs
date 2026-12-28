using RestApiCommunication.Client;
using RestApiCommunication.Extensions.ExecutionContext;
using RestApiCommunication.Model.Delegates;

namespace RestApiCommunication.Model.TransmitOptions;

public class RestApiTransmitAsyncOptions(RestApiTransmitDelegateAsync transmitAsync, RestApiClientAbstractWrapper abstractWrapper = null)
    : RestApiBaseTransmitOptions(ResolveWrapper(transmitAsync, abstractWrapper))
{
    public RestApiTransmitDelegateAsync TransmitAsync { get; private set; } =
        ResolveWrapper(transmitAsync, abstractWrapper) is { } wrapper ? transmitAsync.WrapWithContextAsync(wrapper) : transmitAsync;

    // See RestApiTransmitOptions.ResolveWrapper — recover the owning client from the delegate Target so
    // `new(PostDataAsync)` call sites still get the wrapper's ResponseHandlePolicyList and execution context.
    private static RestApiClientAbstractWrapper ResolveWrapper(RestApiTransmitDelegateAsync transmitAsync, RestApiClientAbstractWrapper explicitWrapper)
        => explicitWrapper ?? transmitAsync?.Target as RestApiClientAbstractWrapper;

    public override IRestApiTransmitOptions Clone()
    {
        var clone = new RestApiTransmitAsyncOptions(TransmitAsync);
        CopyProperties(this, clone);
        return clone;
    }
}
