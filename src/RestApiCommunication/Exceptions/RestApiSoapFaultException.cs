using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Xml;

namespace RestApiCommunication.Exceptions;

public partial class RestApiSoapFaultException : RestApiDeserializationException<object>
{
    // HTML content (a WAF block page, proxy 502, login redirect) can never contain a SOAP Fault.
    // The token must end at whitespace or '>' so a legitimate XML root such as <bodyguard> is not
    // mistaken for <body>.
    [GeneratedRegex(@"^\s*<(?:!DOCTYPE|html|body)[\s>]", RegexOptions.IgnoreCase)]
    private static partial Regex HtmlContentStartRegex();
    public string FaultCode { get; }
    public string SubCode { get; }
    public string Reason { get; }
    public string Role { get; }
    public string Node { get; }
    public string FaultActor { get; } // for SOAP 1.1
    public string ErrorCode { get; }
    public string ErrorMessage { get; }

    public string Code { get => $"{ErrorCode}-{FaultCode}-{SubCode}"; }
    public string Error { get => $"{Message}-{ErrorMessage}-{Reason}"; }

    public Dictionary<string, string> AdditionalDetails { get; } = [];
    public Dictionary<string, string> ReasonTexts { get; } = []; // for multilingual

    private RestApiSoapFaultException(
        string message,
        string faultCode = null,
        string subCode = null,
        string reason = null,
        string role = null,
        string node = null,
        string faultActor = null,
        string errorCode = null,
        string errorMessage = null,
        Dictionary<string, string> additionalDetails = null,
        Dictionary<string, string> reasonTexts = null,
        Exception innerException = null)
        : base(message, innerException)
    {
        FaultCode = faultCode;
        SubCode = subCode;
        Reason = reason;
        Role = role;
        Node = node;
        FaultActor = faultActor;
        ErrorCode = errorCode;
        ErrorMessage = errorMessage;

        if (additionalDetails is not null)
            AdditionalDetails = additionalDetails;

        if (reasonTexts is not null)
            ReasonTexts = reasonTexts;
    }

    public static Exception RaiseAppropriateException(string content, Exception alternateException, Exception innerException = null)
    {
        var fault = FromSoapXml(content, innerException);
        if (fault is not null)
            return fault;

        return alternateException;
    }

    private static RestApiSoapFaultException FromSoapXml(string soapXml, Exception exception = null)
    {
        try
        {
            // Skip the XML parse for empty content and HTML error pages instead of throwing
            // into the catch below — same null result, no exception-driven control flow.
            if (string.IsNullOrWhiteSpace(soapXml) || HtmlContentStartRegex().IsMatch(soapXml))
                return null;

            var doc = new XmlDocument();
            doc.LoadXml(soapXml);

            var nsMgr = new XmlNamespaceManager(doc.NameTable);
            nsMgr.AddNamespace("soap11", "http://schemas.xmlsoap.org/soap/envelope/");
            nsMgr.AddNamespace("soap12", "http://www.w3.org/2003/05/soap-envelope");

            var faultNode = (doc.SelectSingleNode("//soap11:Fault", nsMgr) ??
                            doc.SelectSingleNode("//soap12:Fault", nsMgr)) ??
                            throw new InvalidOperationException("No Fault element found in SOAP response.");

            var isSoap12 = faultNode.NamespaceURI == "http://www.w3.org/2003/05/soap-envelope";

            string faultCode = null, subCode = null, reason = null, role = null, faultActor = null, node = null;
            string errorCode = null, errorMessage = null;
            var reasonTexts = new Dictionary<string, string>();
            var additionalDetails = new Dictionary<string, string>();

            if (isSoap12)
            {
                faultCode = faultNode.SelectSingleNode("soap12:Code/soap12:Value", nsMgr)?.InnerText;
                subCode = faultNode.SelectSingleNode("soap12:Code/soap12:Subcode/soap12:Value", nsMgr)?.InnerText;
                reason = faultNode.SelectSingleNode("soap12:Reason/soap12:Text", nsMgr)?.InnerText;
                node = faultNode.SelectSingleNode("soap12:Node", nsMgr)?.InnerText;
                role = faultNode.SelectSingleNode("soap12:Role", nsMgr)?.InnerText;

                foreach (XmlNode textNode in faultNode.SelectNodes("soap12:Reason/soap12:Text", nsMgr))
                {
                    var lang = textNode.Attributes["xml:lang"]?.Value ?? "unknown";
                    reasonTexts[lang] = textNode.InnerText;
                }

                var detail = faultNode.SelectSingleNode("soap12:Detail", nsMgr);
                if (detail is not null)
                {
                    foreach (XmlNode nodeChild in detail.ChildNodes)
                    {
                        switch (nodeChild.Name.ToLowerInvariant())
                        {
                            case "errorcode":
                                errorCode = nodeChild.InnerText;
                                break;
                            case "errormessage":
                                errorMessage = nodeChild.InnerText;
                                break;
                            default:
                                additionalDetails[nodeChild.Name] = nodeChild.InnerText;
                                break;
                        }
                    }
                }
            }
            else
            {
                faultCode = faultNode.SelectSingleNode("faultcode")?.InnerText;
                reason = faultNode.SelectSingleNode("faultstring")?.InnerText;
                faultActor = faultNode.SelectSingleNode("faultactor")?.InnerText;

                var detail = faultNode.SelectSingleNode("detail");
                if (detail is not null)
                {
                    foreach (XmlNode nodeChild in detail.ChildNodes)
                    {
                        switch (nodeChild.Name.ToLowerInvariant())
                        {
                            case "errorcode":
                                errorCode = nodeChild.InnerText;
                                break;
                            case "errormessage":
                                errorMessage = nodeChild.InnerText;
                                break;
                            default:
                                additionalDetails[nodeChild.Name] = nodeChild.InnerText;
                                break;
                        }
                    }
                }
            }

            return new RestApiSoapFaultException(
                message: reason ?? errorMessage ?? "SOAP Fault occurred.",
                faultCode: faultCode,
                subCode: subCode,
                reason: reason,
                role: role,
                node: node,
                faultActor: faultActor,
                errorCode: errorCode,
                errorMessage: errorMessage,
                additionalDetails: additionalDetails,
                reasonTexts: reasonTexts,
                innerException: exception
            );
        }
        catch (Exception)
        {
            return null;
        }
    }

}
