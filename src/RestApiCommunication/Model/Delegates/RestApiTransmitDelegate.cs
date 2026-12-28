using RestApiCommunication.Model.TransmitOptions;

namespace RestApiCommunication.Model.Delegates;

public delegate string RestApiTransmitDelegate(string requestContent, string url, TimeSpan timeout, RestApiTransmitOptions transmitOptions);
public delegate Task<string> RestApiTransmitDelegateAsync(string requestContent, string url, RestApiTransmitAsyncOptions transmitOptions);

public delegate TOutput RestApiTransmitDelegate<TInput, TOutput>(TInput request, string url, TimeSpan timeout, RestApiTransmitOptions transmitOptions);
public delegate Task<TOutput> RestApiTransmitDelegateAsync<TInput, TOutput>(TInput request, string url, RestApiTransmitAsyncOptions transmitOptions);