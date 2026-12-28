using RestApiCommunication.Model.Delegates;

namespace RestApiCommunication.MessageInspector;

public abstract class RestApiMessageInspector : IHttpMessageInspector
{
    public RestApiLowLevelTransmitDelegate CustomTransmitDelegate { get; set; } = null;
    public RestApiLowLevelTransmitDelegateAsync CustomTransmitDelegateAsync { get; set; } = null;

    public virtual void AfterReceiveReply(string reply, HttpStatusCode? httpStatusCode, object correlationState) { /*do nothing;*/ }
    public virtual void AfterReceiveReply(string reply, HttpStatusCode? httpStatusCode) { /*do nothing;*/ }
    public virtual Task AfterReceiveReplyAsync(string reply, HttpStatusCode? httpStatusCode, object correlationState, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public virtual Task AfterReceiveReplyAsync(string reply, HttpStatusCode? httpStatusCode, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public virtual object BeforeSendRequest(string url, string request, string hostIp = null) => null;
    public virtual object BeforeSendRequest(string request) => null;
    public virtual Task<object> BeforeSendRequestAsync(string url, string request, string hostIp = null, CancellationToken cancellationToken = default) => Task.FromResult((object)null);
    public virtual Task<object> BeforeSendRequestAsync(string request, CancellationToken cancellationToken = default) => Task.FromResult((object)null);
}
