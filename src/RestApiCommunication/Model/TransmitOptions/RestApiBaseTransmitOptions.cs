using System;
using System.Text;
using System.Threading;
using RestApiCommunication.Client;
using RestApiCommunication.Exceptions.ExceptionHandlePolicy;
using RestApiCommunication.Model;
using RestApiCommunication.Model.Delegates;
using RestApiCommunication.Model.ResponseHandlePolicies;
using RestApiCommunication.Model.ResponseHandlePolicies.Redirect;
using RestApiCommunication.Model.ResponseHandlePolicies.UnauthorizedAccess;

#nullable enable

namespace RestApiCommunication.Model.TransmitOptions;


public abstract class RestApiBaseTransmitOptions(RestApiClientAbstractWrapper abstractWrapper) : IRestApiTransmitOptions, IDisposable
{
    public RestApiClientAbstractWrapper AbstractWrapper { get; set; } = abstractWrapper;
    public RestApiSerializerType Serializer { get; set; } = RestApiSerializerType.Json;
    public RestApiSerializerType Deserializer { get; set; } = RestApiSerializerType.Json;
    public RestApiContentType RequestContentType { get; set; } = RestApiContentType.Json;
    public RestApiContentType ResponseContentType { get; set; } = RestApiContentType.Json;
    public SslProtocols SslProtocolType { get; set; }

    /// <summary>
    /// Forces the encoding used to decode the <b>response</b> body, overriding whatever charset the
    /// server declares.
    /// </summary>
    /// <remarks>
    /// Leave this <c>null</c> (the default) unless you have a specific reason not to: the normal path
    /// trusts the declared charset and falls back to UTF-8, and it deliberately prefers UTF-8 when a
    /// server mis-stamps a single-byte charset on bytes that are actually UTF-8.
    /// <para>
    /// Set it only for an endpoint that returns a legacy code page and does <b>not</b> declare it. There
    /// both of those rules are wrong: the declared charset is absent and the UTF-8 fallback silently
    /// produces mojibake. Jazeera_old's BookingDetails is the case this was added for -- it returns
    /// windows-1256 Arabic undeclared, and the hand-rolled HttpWebRequest it replaced forced code page
    /// 1256 on the reader for exactly that reason.
    /// </para>
    /// Note this governs the RESPONSE only. The request body encoding is the wrapper's
    /// <c>Encoding</c> property, which is a different setting.
    /// </remarks>
    public Encoding? ResponseEncoding { get; set; } = null;

    public RestApiExceptionHandlePolicy ExceptionHandlePolicy { get; set; } = RestApiExceptionHandlePolicy.IgnoreAndReturnResponse;
    public RestApiSoapOptions? SoapOptions { get; set; }
    public RestApiAuthentication? Authentication { get; set; }
    public RestApiHeaderCollection AdditionalRequestHeaders { get; set; } = [];

    public bool ThrowErrorOnSerializationError { get; set; } = true;
    public bool ThrowErrorOnDeserializationError { get; set; } = true;
    public bool ThrowErrorOnEmptyResponse { get; set; } = true;

    // A body the deserializer cannot parse at all -- a proxy's HTML error page, a gateway 502 -- is an
    // unreached case of ThrowErrorOnDeserializationError above, not a setting of its own: the
    // LooksLikeJson short-circuit answers `default` before Newtonsoft can throw, so that flag never
    // sees it. Asking for it to raise is a property of the OPERATION, via
    // Client.RestApiTransmissionScope.Begin(unparseableResponseIsTransportFailure: true) -- which is how
    // the base client layer covers a whole Book/OrderTicket without reaching into the options each
    // remote service's client builds for itself. ThrowErrorOnDeserializationError = false still refuses it.

    public bool UnescapeCharactersInLog { get; set; } = true;

    // When true, a successful (2xx) response logs only its status line + headers, not the body.
    // Non-success responses and exceptions are still logged in full.
    public bool LogResponseBodyOnlyOnFailure { get; set; } = false;

    public HttpCompletionOption CompletionOption { get; set; } = HttpCompletionOption.ResponseContentRead;

    public Action? CustomActionBeforeSerialization { get; set; } = null;
    public Action<RestApiRequest?>? CustomActionAfterSerialization { get; set; } = null;
    public Action<RestApiResponse?>? CustomActionBeforeDeserialization { get; set; } = null;
    public Action? CustomActionAfterDeserialization { get; set; } = null;

    public Action<string?>? CustomValidatorAfterSerialization { get; set; } = null;
    public Action<string?>? CustomValidatorBeforeDeserialization { get; set; } = null;

    /// <summary>
    /// Reclassifies the HTTP status this call <b>reports</b> to the message inspector — and therefore the
    /// status written to <c>CallCounter.HttpStatusCode</c> — from the response body. Takes
    /// <c>(body, statusTheRemoteSideSent)</c> and returns the status to report. Null (the default) reports
    /// what the remote service sent, unchanged.
    /// </summary>
    /// <remarks>
    /// For a remote service that answers <c>200 OK</c> and puts the failure in the payload: ExampleAir replies
    /// <c>200</c> with <c>{"status":"error","err":[{"code":59996,…}]}</c> for a rate-limit rejection, so
    /// every such call landed in the <c>*CallCounter</c> tables as a success and the one column the
    /// call-log grid can filter on could not name it. The remote service's own client is the only thing that
    /// knows how to read its payload, hence a delegate here rather than a rule in the transport.
    /// <para>
    /// Only the reported status changes. The status line in the remote service FILE LOG is rendered from the real
    /// <see cref="HttpResponseMessage"/> before this runs, so the log keeps saying what came off the wire —
    /// which is what makes a reclassified row auditable. <c>ResolveFailureStatusCode</c> is likewise
    /// untouched: it names a call that never got a status, and this one did.
    /// </para>
    /// <para>
    /// Invoked inside <c>RestApiClient.OnAfterResponse</c>'s try, so a resolver that throws would surface as
    /// a failed remote service call. <c>ResolveReportedStatus</c> therefore swallows and falls back to the real
    /// status: a metrics reclassification must never be able to fail a booking.
    /// </para>
    /// </remarks>
    public Func<string?, HttpStatusCode, HttpStatusCode>? ReportedStatusResolver { get; set; } = null;

    private CancellationContext? _cancellationContext;
    public CancellationContext? CancellationContext
    {
        get => _cancellationContext;
        set
        {
            _cancellationContext?.Dispose();
            _cancellationContext = value;
        }
    }

    public CancellationToken CancellationToken => _cancellationContext?.Token ?? CancellationToken.None;
    public bool IsTokenExplicit => _cancellationContext?.IsTokenExplicit ?? false;
    public TimeSpan? Timeout => _cancellationContext?.Timeout;

    public List<RestApiBaseResponseHandlePolicy> ResponseHandlePolicyList { get; set; }
        = [
            RestApiResponseHandlePolicyUnauthorizedAccess.GetTokenAndRetryDefaultSettings,
            RestApiResponseHandlePolicyRedirect.ApplyRedirectionDefaultSettings,
            .. abstractWrapper?.ResponseHandlePolicyList ?? []
        ];

    internal static IRestApiTransmitOptions CopyProperties(IRestApiTransmitOptions source, IRestApiTransmitOptions clone)
    {
        clone.Authentication = source.Authentication;
        clone.ExceptionHandlePolicy = source.ExceptionHandlePolicy;
        clone.Serializer = source.Serializer;
        clone.Deserializer = source.Deserializer;
        clone.RequestContentType = source.RequestContentType;
        clone.ResponseContentType = source.ResponseContentType;
        clone.SoapOptions = source.SoapOptions;
        clone.AdditionalRequestHeaders = source.AdditionalRequestHeaders;
        clone.UnescapeCharactersInLog = source.UnescapeCharactersInLog;
        clone.LogResponseBodyOnlyOnFailure = source.LogResponseBodyOnlyOnFailure;
        clone.CompletionOption = source.CompletionOption;
        clone.ThrowErrorOnEmptyResponse = source.ThrowErrorOnEmptyResponse;
        clone.ThrowErrorOnDeserializationError = source.ThrowErrorOnDeserializationError;
        clone.ThrowErrorOnSerializationError = source.ThrowErrorOnSerializationError;
        clone.CustomValidatorAfterSerialization = source.CustomValidatorAfterSerialization;
        clone.CustomValidatorBeforeDeserialization = source.CustomValidatorBeforeDeserialization;

        // Carried, or a retry (a response-handle policy re-executing the call) would report the raw status
        // for the attempt that actually completed.
        clone.ReportedStatusResolver = source.ReportedStatusResolver;

        clone.CustomActionBeforeSerialization = source.CustomActionBeforeSerialization;
        clone.CustomActionAfterSerialization = source.CustomActionAfterSerialization;
        clone.CustomActionBeforeDeserialization = source.CustomActionBeforeDeserialization;
        clone.CustomActionAfterDeserialization = source.CustomActionAfterDeserialization;
        clone.ResponseHandlePolicyList = source.ResponseHandlePolicyList;

        var srcCtx = source.CancellationContext;

        if (source.IsTokenExplicit)
        {
            clone.CancellationContext = srcCtx is not null ?
                new CancellationContext(srcCtx.Token, srcCtx.Timeout) :
                null;
        }
        else
        {
            if (source.Timeout.HasValue)
                clone.CancellationContext = srcCtx is not null ?
                    CancellationContext.FromTimeout(source.Timeout.Value) :
                    null;
        }

        return clone;
    }

    public abstract IRestApiTransmitOptions Clone();

    public IRestApiTransmitOptions Clone(RestApiSerializerType serializerType)
    {
        var clone = Clone();
        clone.Serializer = serializerType;
        clone.Deserializer = serializerType;

        return clone;
    }

    public IRestApiTransmitOptions Clone(RestApiContentType contentType)
    {
        var clone = Clone();
        clone.RequestContentType = contentType;
        clone.ResponseContentType = contentType;

        return clone;
    }

    public IRestApiTransmitOptions Clone(RestApiSerializerType serializerType, RestApiContentType contentType)
    {
        var clone = Clone(serializerType).Clone(contentType);
        return clone;
    }

    public void Dispose()
    {
        _cancellationContext?.Dispose();
        GC.SuppressFinalize(this);
    }
}
