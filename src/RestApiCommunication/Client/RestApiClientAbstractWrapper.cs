using System.Threading;
using RestApiCommunication.MessageInspector;
using RestApiCommunication.Model.ResponseHandlePolicies;
using RestApiCommunication.Model.ResponseHandlePolicies.Redirect;
using RestApiCommunication.Model.ResponseHandlePolicies.UnauthorizedAccess;
using RestApiCommunication.Model.TransmitOptions;

namespace RestApiCommunication.Client;

public abstract class RestApiClientAbstractWrapper<TContext>
    : RestApiClientAbstractWrapper, IExecutionContextAccessor
    where TContext : IDisposable
{
    public RestApiInterceptionContext<TContext> ExecutionContext { get; set; } = null;

    IExecutionContext IExecutionContextAccessor.GetExecutionContext() => ExecutionContext;
}

public abstract class RestApiClientAbstractWrapper
{
    protected static DummySerializable dummy = new();

    protected List<RestApiHeader> CustomRequestHeaders { get; set; } = [];

    public List<RestApiBaseResponseHandlePolicy> ResponseHandlePolicyList { get; set; } = [];

    protected RestApiAuthentication Authentication { get; set; }
    protected Encoding Encoding { get; set; } = Encoding.UTF8;
    /// <summary>Opt this remote service out of body masking in the log. See <c>RestApiLogMaskingOptions</c>.</summary>
    protected bool SkipBodyMasking { get; set; } = false;
    protected bool LogResponseBodyOnlyOnFailure { get; set; } = false;
    public virtual IHttpMessageInspector MessageInspector { get; protected set; } = new RestApiDummyMessageInspector();

    private string _endPoint;
    public string CustomUniqueKey { get; set; }
    public string ProxyUrl { get; set; }

    // Per remote service, default-off TLS server-certificate-validation bypass. Set from the remote service's
    // parameters by the remote service base class; merged into RestApiClientOptions in GetClientParameters.
    public bool IgnoreSslCertificateValidation { get; set; }

    /// <summary>
    /// Should only used in first level of hierarchy.
    /// </summary>
    /// <param name="endPoint"></param>
    protected void __SetEndPoint(string endPoint) 
        => this._endPoint = endPoint;

    //protected (RestApiClientOptions restApiClientOptions, RestApiRequest restApiRequest) GetClientParameters(string requestData, string url, IRestApiTransmitOptions transmitOptions)
    //{
    //    var param = GetClientParameters(requestData, url, transmitOptions);
    //}

    protected (RestApiClientOptions restApiClientOptions, RestApiRequest restApiRequest) GetClientParameters(string requestData, string url, IRestApiTransmitOptions transmitOptions)
    {
        if (!string.IsNullOrEmpty(transmitOptions.SoapOptions?.SoapAction))
            transmitOptions.AdditionalRequestHeaders.Add(new RestApiHeaderSoapAction(transmitOptions.SoapOptions.SoapAction));

        var restApiRequest = new RestApiRequest
        {
            Url = url,
            ContentType = transmitOptions.RequestContentType,
            Encoding = Encoding,
            AcceptContentType = transmitOptions.ResponseContentType,
            Authentication = transmitOptions.Authentication ?? Authentication,
            Headers = [
                RestApiHeaderAcceptEncoding.Default,
                .. CustomRequestHeaders,
                .. transmitOptions.AdditionalRequestHeaders
            ],
            Content = requestData
        };

        var restApiClientOptions = new RestApiClientOptions(transmitOptions)
        {
            Encoding = Encoding,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
            IgnoreSslCertificateValidation = this.IgnoreSslCertificateValidation,
            SslProtocols = transmitOptions.SslProtocolType,
            SkipBodyMasking = SkipBodyMasking,
            ProxyUrl = ProxyUrl,
            CustomUniqueKey = CustomUniqueKey,
            NetworkCredential = (restApiRequest.Authentication as RestApiNetworkCredentialAuthentication)?.Credentials,
            NetworkCredentialIdentity = (restApiRequest.Authentication as RestApiNetworkCredentialAuthentication)?.PoolIdentity ?? string.Empty,
            LogResponseBodyOnlyOnFailure = LogResponseBodyOnlyOnFailure || transmitOptions.LogResponseBodyOnlyOnFailure
        };

        return (restApiClientOptions, restApiRequest);
    }

    protected (RestApiClientOptions restApiClientOptions, RestApiRequest restApiRequest) GetClientParameters(HttpContent customHttpContent, string url, IRestApiTransmitOptions transmitOptions)
    {
        if (!string.IsNullOrEmpty(transmitOptions.SoapOptions?.SoapAction))
            transmitOptions.AdditionalRequestHeaders.Add(new RestApiHeaderSoapAction(transmitOptions.SoapOptions.SoapAction));

        var restApiRequest = new RestApiRequest
        {
            Url = url,
            ContentType = transmitOptions.RequestContentType,
            Encoding = Encoding,
            AcceptContentType = transmitOptions.ResponseContentType,
            Authentication = transmitOptions.Authentication ?? Authentication,
            Headers = [
                RestApiHeaderAcceptEncoding.Default,
                .. CustomRequestHeaders,
                .. transmitOptions.AdditionalRequestHeaders
            ],
            CustomHttpContent = customHttpContent
        };

        var restApiClientOptions = new RestApiClientOptions(transmitOptions)
        {
            Encoding = Encoding,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
            IgnoreSslCertificateValidation = this.IgnoreSslCertificateValidation,
            SslProtocols = transmitOptions.SslProtocolType,
            SkipBodyMasking = SkipBodyMasking,
            ProxyUrl = ProxyUrl,
            CustomUniqueKey = CustomUniqueKey,
            NetworkCredential = (restApiRequest.Authentication as RestApiNetworkCredentialAuthentication)?.Credentials,
            NetworkCredentialIdentity = (restApiRequest.Authentication as RestApiNetworkCredentialAuthentication)?.PoolIdentity ?? string.Empty,
            LogResponseBodyOnlyOnFailure = LogResponseBodyOnlyOnFailure || transmitOptions.LogResponseBodyOnlyOnFailure
        };

        return (restApiClientOptions, restApiRequest);
    }

    protected virtual string TransmitMultipart(HttpContent content, string url, RestApiTransmitOptions transmitOptions, RestApiMethod method)
    {
        url = AbsoluteUrl(url);
        var responseContent = string.Empty;
        try
        {
            var (restApiClientOptions, request) = GetClientParameters(content, url, transmitOptions);
            using var client = new RestApiClient(restApiClientOptions, MessageInspector);

            var response = client.Execute(request, transmitOptions, method);
            responseContent = response.Content;

            transmitOptions.CustomValidatorBeforeDeserialization?.Invoke(responseContent);

            return HandleResponse(response, transmitOptions, () => LogCustomException(url, "<multipart>", responseContent, response.StatusCode));
        }
        catch (Exception ex)
            when (ex is not RestApiException)
        {
            LogException(ex, url, "<multipart>", responseContent);
            return transmitOptions.ExceptionHandlePolicy.HandleException(ex);
        }
    }

    /// <summary>
    /// Refuses a call whose cancellation token is already signalled, before anything it would cost.
    /// </summary>
    /// <remarks>
    /// <c>DispatchRunTasksAndAggregateResultsAsync</c> arms every task's <c>perTaskTimeout</c> at
    /// DISPATCH time — <c>ExecuteTask</c> runs <c>CancelAfter</c> before its first await, inside a
    /// synchronous foreach — so on a batch larger than the transport can drain within that deadline the
    /// tail arrives here already cancelled. Each of those calls used to build a request, await two
    /// call-log file writes and publish a <c>CallCounter</c> row reporting 408 against the
    /// vendor. One Booking hotel search on 2026-09-08 did that 1,208 times, for requests nobody sent, in
    /// the 5.5 seconds after its last useful call had already completed.
    /// <para>
    /// Called INSIDE the caller's try on purpose: both transmit methods filter their catch on
    /// <c>when (ex is not RestApiException)</c>, so this propagates without reaching
    /// <c>LogException</c> or the <c>ExceptionHandlePolicy</c> — the same shape a transport failure has
    /// today — while <c>AbsoluteUrl</c> resolution still happens first so the message can name the real
    /// target. <c>RestApiTransmissionScope.MarkTransmitted</c> is deliberately NOT called.
    /// </para>
    /// </remarks>
    private static void ThrowIfDeadlineAlreadySpent(RestApiBaseTransmitOptions transmitOptions, string url, RestApiMethod method)
    {
        if (transmitOptions?.CancellationToken.IsCancellationRequested != true)
            return;

        // Only the target: the exception type carries the reason.
        throw new RestApiCancelledBeforeTransmitException($"{method.ToString().ToUpperInvariant()} {url}");
    }

    protected virtual async Task<string> TransmitMultipartAsync(HttpContent content, string url, RestApiTransmitAsyncOptions transmitOptions, RestApiMethod method)
    {
        url = AbsoluteUrl(url);
        var responseContent = string.Empty;
        try
        {
            ThrowIfDeadlineAlreadySpent(transmitOptions, url, method);

            var (restApiClientOptions, request) = GetClientParameters(content, url, transmitOptions);
            using var client = new RestApiClient(restApiClientOptions, MessageInspector);

            var response = await client.ExecuteAsync(request, transmitOptions, method);
            responseContent = response.Content;

            transmitOptions.CustomValidatorBeforeDeserialization?.Invoke(responseContent);

            return HandleResponse(response, transmitOptions, () => LogCustomException(url, "<multipart>", responseContent, response.StatusCode));
        }
        catch (Exception ex)
            when (ex is not RestApiException)
        {
            LogException(ex, url, "<multipart>", responseContent);
            return transmitOptions.ExceptionHandlePolicy.HandleException(ex);
        }
    }

    protected virtual string PostMultipart(HttpContent content, string url, TimeSpan timeout, RestApiTransmitOptions transmitOptions)
    {
        transmitOptions.CancellationContext = CancellationContext.FromTimeout(timeout);
        return TransmitMultipart(content, url, transmitOptions, RestApiMethod.Post);
    }

    protected virtual Task<string> PostMultipartAsync(HttpContent content, string url, RestApiTransmitAsyncOptions transmitOptions) 
        => TransmitMultipartAsync(content, url, transmitOptions, RestApiMethod.Post);

    protected virtual string PutMultipart(HttpContent content, string url, TimeSpan timeout, RestApiTransmitOptions transmitOptions)
    {
        transmitOptions.CancellationContext = CancellationContext.FromTimeout(timeout);
        return TransmitMultipart(content, url, transmitOptions, RestApiMethod.Put);
    }

    protected virtual Task<string> PutMultipartAsync(HttpContent content, string url, RestApiTransmitAsyncOptions transmitOptions) 
        => TransmitMultipartAsync(content, url, transmitOptions, RestApiMethod.Put);

    protected virtual string PatchMultipart(HttpContent content, string url, TimeSpan timeout, RestApiTransmitOptions transmitOptions)
    {
        transmitOptions.CancellationContext = CancellationContext.FromTimeout(timeout);
        return TransmitMultipart(content, url, transmitOptions, RestApiMethod.Patch);
    }

    protected virtual Task<string> PatchMultipartAsync(HttpContent content, string url, RestApiTransmitAsyncOptions transmitOptions) 
        => TransmitMultipartAsync(content, url, transmitOptions, RestApiMethod.Patch);

    protected virtual string TransmitData(string requestContent, string url, RestApiTransmitOptions transmitOptions, RestApiMethod method)
    {
        url = AbsoluteUrl(url);
        var responseContent = string.Empty;
        try
        {
            var (restApiClientOptions, request) = GetClientParameters(requestContent, url, transmitOptions);
            using var client = new RestApiClient(restApiClientOptions, MessageInspector);


            var response = client.Execute(request, transmitOptions, method);
            responseContent = response.Content;

            transmitOptions.CustomValidatorBeforeDeserialization?.Invoke(responseContent);

            return HandleResponse(response, transmitOptions, () => LogCustomException(url, requestContent, responseContent, response.StatusCode));
        }
        catch (Exception ex)
            when (ex is not RestApiException)
        {
            LogException(ex, url, requestContent, responseContent);
            return transmitOptions.ExceptionHandlePolicy.HandleException(ex);
        }
    }

    protected virtual async Task<string> TransmitDataAsync(string requestContent, string url, RestApiTransmitAsyncOptions transmitOptions, RestApiMethod method)
    {
        url = AbsoluteUrl(url);
        var responseContent = string.Empty;
        try
        {
            ThrowIfDeadlineAlreadySpent(transmitOptions, url, method);

            var (restApiClientOptions, request) = GetClientParameters(requestContent, url, transmitOptions);
            using var client = new RestApiClient(restApiClientOptions, MessageInspector);

            transmitOptions.CustomValidatorAfterSerialization?.Invoke(requestContent);
            var response = await client.ExecuteAsync(request, transmitOptions, method);
            responseContent = response.Content;

            transmitOptions.CustomValidatorBeforeDeserialization?.Invoke(responseContent);

            return HandleResponse(response, transmitOptions, () => LogCustomException(url, requestContent, responseContent, response.StatusCode));
        }
        catch (Exception ex)
            when (ex is not RestApiException)
        {
            LogException(ex, url, requestContent, responseContent);
            return transmitOptions.ExceptionHandlePolicy.HandleException(ex);
        }
    }

    protected virtual string HandleResponse(RestApiResponse response, IRestApiTransmitOptions transmitOptions, Action logAction = null)
    {
        if (response.StatusCode.Failed())
        {
            logAction?.Invoke();
            transmitOptions.ExceptionHandlePolicy.HandleResponse(response);
        }

        return response.Content;
    }

    protected virtual void Initialize() { }

    public virtual string AbsoluteUrl(string urlChunk, params string[] args)
    {
        // Trim stray whitespace from the configured values first: a leading space in the base URL (or endpoint)
        // would otherwise defeat the "http" check below, so an absolute URL gets misclassified as a relative path
        // and the bare-slash arm prepends "/", producing a bogus "/ http://..." URL.
        urlChunk = urlChunk?.Trim();
        var endPoint = _endPoint?.Trim() ?? string.Empty;

        // Ordinal, not InvariantCultureIgnoreCase: linguistic comparison ignores zero-width and
        // soft-hyphen characters, so a chunk prefixed with one of those matched "http" here and was
        // classified absolute while the bare-slash arm below saw it as relative. The scheme test is
        // an ASCII token test; it has no linguistic content. EndsWith('/') takes the char overload
        // for the same reason — the string overload without a StringComparison is culture-sensitive.
        var url = true switch
        {
            _ when string.IsNullOrWhiteSpace(urlChunk) => endPoint,
            _ when urlChunk.StartsWith("http", StringComparison.OrdinalIgnoreCase) => urlChunk,
            _ when endPoint.EndsWith('/') => $"{endPoint}{urlChunk}",
            _ => $"{endPoint}/{urlChunk}"
        };

        // Format ONLY when the caller actually passed arguments. The composed URL used to be handed
        // to string.Format unconditionally, which made every '{' and '}' in it a format placeholder:
        // a URL carrying JSON in its query string, or an un-substituted "{id}", threw FormatException
        // on transmit and surfaced as a remote service call failure with nothing pointing back here. All
        // four internal callers (TransmitData/TransmitMultipart and their async twins) pass no args,
        // so this also drops a brace-scan and a full copy of the URL from every outbound request.
        return args is { Length: > 0 } ? string.Format(url, args) : url;
    }

    #region Log
    public virtual void LogException(Exception ex, string url, string requestContent, string responseContent, HttpStatusCode? statusCode = null) { }

    public virtual void LogCustomException(string url, string requestContent, string responseContent, HttpStatusCode? statusCode = null) { }
    #endregion Log


    protected virtual string PostData(string requestContent, string url, TimeSpan timeout, RestApiTransmitOptions transmitOptions)
    {
        transmitOptions.CancellationContext = CancellationContext.FromTimeout(timeout);
        return TransmitData(requestContent, url, transmitOptions, RestApiMethod.Post);
    }

    protected virtual Task<string> PostDataAsync(string requestContent, string url, RestApiTransmitAsyncOptions transmitOptions) 
        => TransmitDataAsync(requestContent, url, transmitOptions, RestApiMethod.Post);

    protected virtual string PutData(string requestContent, string url, TimeSpan timeout, RestApiTransmitOptions transmitOptions)
    {
        transmitOptions.CancellationContext = CancellationContext.FromTimeout(timeout);
        return TransmitData(requestContent, url, transmitOptions, RestApiMethod.Put);
    }

    protected virtual Task<string> PutDataAsync(string requestContent, string url, RestApiTransmitAsyncOptions transmitOptions) 
        => TransmitDataAsync(requestContent, url, transmitOptions, RestApiMethod.Put);

    protected virtual string GetData(string requestContent, string url, TimeSpan timeout, RestApiTransmitOptions transmitOptions)
    {
        transmitOptions.CancellationContext = CancellationContext.FromTimeout(timeout);
        return TransmitData(requestContent, url, transmitOptions, RestApiMethod.Get);
    }

    protected virtual Task<string> GetDataAsync(string requestContent, string url, RestApiTransmitAsyncOptions transmitOptions) 
        => TransmitDataAsync(requestContent, url, transmitOptions, RestApiMethod.Get);

    protected virtual string DeleteData(string requestContent, string url, TimeSpan timeout, RestApiTransmitOptions transmitOptions)
    {
        transmitOptions.CancellationContext = CancellationContext.FromTimeout(timeout);
        return TransmitData(requestContent, url, transmitOptions, RestApiMethod.Delete);
    }

    protected virtual Task<string> DeleteDataAsync(string requestContent, string url, RestApiTransmitAsyncOptions transmitOptions)
        => TransmitDataAsync(requestContent, url, transmitOptions, RestApiMethod.Delete);

    /// <summary>
    /// DELETE with <paramref name="requestContent"/> in the request BODY, for a vendor whose DELETE reads one.
    /// </summary>
    /// <remarks>
    /// <see cref="DeleteDataAsync"/> appends its content to the URL as a query string and sends no body
    /// (<c>RestApiRequest</c> treats GET, DELETE and HEAD alike), and the clients that use it depend on
    /// that. This goes through the custom-content path instead, which sends what it is given for any
    /// method. The content type is the request's own, without a charset — the header a POST sends.
    /// </remarks>
    protected virtual Task<string> DeleteDataWithBodyAsync(string requestContent, string url, RestApiTransmitAsyncOptions transmitOptions)
    {
        var content = new StringContent(requestContent ?? string.Empty, Encoding ?? System.Text.Encoding.UTF8);
        content.Headers.ContentType = MediaTypeHeaderValue.Parse(transmitOptions.RequestContentType.ToInternalContentType());

        return TransmitMultipartAsync(content, url, transmitOptions, RestApiMethod.Delete);
    }

    protected virtual string PatchData(string requestContent, string url, TimeSpan timeout, RestApiTransmitOptions transmitOptions)
    {
        transmitOptions.CancellationContext = CancellationContext.FromTimeout(timeout);
        return TransmitData(requestContent, url, transmitOptions, RestApiMethod.Patch);
    }

    protected virtual Task<string> PatchDataAsync(string requestContent, string url, RestApiTransmitAsyncOptions transmitOptions) 
        => TransmitDataAsync(requestContent, url, transmitOptions, RestApiMethod.Patch);
}
