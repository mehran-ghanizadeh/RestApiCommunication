namespace RestApiCommunication.Enums
{
    public enum RestApiSerializerType
    {
        None,
        Json,
        JsonArrayUsingStream,
        JsonArrayUsingRegex,
        Xml,
        QueryString,
        SoapEnvelope,
        Custom,
        GraphQL,
        FormUrlEncoded
    }
}