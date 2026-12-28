namespace RestApiCommunication.Model.Authentication;
public abstract class RestApiAuthentication
{
    public virtual RestApiHeaderCollection ToRestApiHeaderCollection() => null;

    public virtual Task<RestApiHeaderCollection> ToRestApiHeaderCollectionAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(ToRestApiHeaderCollection());

    public virtual void Invoke() { }
}
