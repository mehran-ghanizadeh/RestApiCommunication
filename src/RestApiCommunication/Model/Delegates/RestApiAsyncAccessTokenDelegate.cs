using RestApiCommunication.Model.Authentication;

namespace RestApiCommunication.Model.Delegates;

public delegate Task<RestApiAccessToken> RestApiAsyncAccessTokenDelegate(bool forceOverwrite, CancellationToken cancellationToken);
