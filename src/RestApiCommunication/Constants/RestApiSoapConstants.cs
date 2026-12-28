namespace RestApiCommunication.Constants
{
    public static class RestApiSoapConstants
    {
        private static readonly XNamespace SoapEnv11 = "http://schemas.xmlsoap.org/soap/envelope/";
        private static readonly XNamespace SoapEnv12 = "http://www.w3.org/2003/05/soap-envelope";

        public static XNamespace GetSoapSchema(RestApiSoapVersion soapVersion) =>
            soapVersion switch
            {
                RestApiSoapVersion.SoapV12 => SoapEnv12,
                RestApiSoapVersion.SoapV11 => SoapEnv11,
                _ => null,
            };

        public static readonly XNamespace Addressing = "http://www.w3.org/2005/08/addressing";
        public static readonly XNamespace AddressingAnonymous = "http://www.w3.org/2005/08/addressing/anonymous";
        public static readonly XNamespace AddressingMicrosoftNone = "http://schemas.microsoft.com/ws/2005/05/addressing/none";
        public static readonly XNamespace SchemaInstance = "http://www.w3.org/2001/XMLSchema-instance";
        public static readonly XNamespace XSD = "http://www.w3.org/2001/XMLSchema";
    }
}