using RestApiCommunication.Client;
using RestApiCommunication.Extensions.ExecutionContext;
using RestApiCommunication.Model.Delegates;

namespace RestApiCommunication.Model.TransmitOptions;

public class RestApiTransmitOptions(RestApiTransmitDelegate transmit, RestApiClientAbstractWrapper abstractWrapper = null)
    : RestApiBaseTransmitOptions(ResolveWrapper(transmit, abstractWrapper))
{
    public RestApiTransmitDelegate Transmit { get; private set; } =
        ResolveWrapper(transmit, abstractWrapper) is { } wrapper ? transmit.WrapWithContext(wrapper) : transmit;

    // When a call site builds options with `new(PostData)` and no explicit wrapper, recover the owning
    // client from the delegate's Target. PostData/PostDataAsync are instance methods on the
    // RestApiClientAbstractWrapper, so Target IS that wrapper — this lets its ResponseHandlePolicyList
    // (RestApiBaseTransmitOptions seeds it) and execution context apply without every call site passing `this`.
    // Static methods / lambdas yield a non-wrapper Target, so this falls back to the prior (no-wrapper) behavior.
    private static RestApiClientAbstractWrapper ResolveWrapper(RestApiTransmitDelegate transmit, RestApiClientAbstractWrapper explicitWrapper)
        => explicitWrapper ?? transmit?.Target as RestApiClientAbstractWrapper;

    public override IRestApiTransmitOptions Clone()
    {
        var clone = new RestApiTransmitOptions(Transmit);
        CopyProperties(this, clone);
        return clone;
    }
}