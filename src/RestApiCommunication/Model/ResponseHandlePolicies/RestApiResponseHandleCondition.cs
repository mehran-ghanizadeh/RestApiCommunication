
namespace RestApiCommunication.Model.ResponseHandlePolicies;

public sealed class RestApiResponseHandleCondition
{
    public List<HttpStatusCode> StatusCodes { get; set; } = [];
    public List<string> RegexPatterns { get; set; } = [];
    public Func<string, bool> CustomValidator { get; set; }

    public bool MeetsCondition(RestApiResponse response) 
        => (StatusCodes?.Count > 0 && StatusCodes.Contains(response.StatusCode)) ||
            (RegexPatterns?.Count > 0 && RegexPatterns.Any(pattern => RegexHelper.IsMatch(response.Content, pattern))) ||
            (CustomValidator is not null && CustomValidator.Invoke(response.Content));
}