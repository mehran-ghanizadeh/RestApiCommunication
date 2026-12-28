namespace RestApiCommunication.Tests;

/// <summary>
/// Fixtures trimmed from real captures, keeping the parts that actually stress the renderer:
/// two transactions in one file, an HTML response body, a JSON response body, a JWT long enough to
/// need wrapping, and the cURL block.
/// </summary>
/// <remarks>
/// The Northwind fixtures carry the corrected file header. The Fabrikam ones deliberately keep the legacy
/// <c>Id: [427])</c> form with its stray close parenthesis — that typo shipped for years, so every
/// capture already on disk has it, and the renderer has to keep handling both.
/// </remarks>
internal static class SampleLogs
{
    /// <summary>
    /// A capture in the format written since the cURL move: no embedded <c>cURL:</c> block, a
    /// <c>Transmit:</c> facts line in its place. The renderer synthesizes the repro from this.
    /// </summary>
    internal const string NewFormatWithTransmit = """
######## Service: [Northwind] #### Id: [398] #### BaseId: 400023
======================================================================

============================================================================================ Action: [Confirm] ======================

##################### Request #####################

Request Time:
================
2026-08-08 11:02:41

Url:
================
[POST]  https://connect.northwind.net/v1/booking/1361444

MachineName:
================
WEB01

Headers:
================
Accept        application/json
X-API-Key     ***

Body:
================
⸨
{"bookingId":1361444}
⸩

Transmit:
================
timeout=300; tls=1.2

""";

    /// <summary>
    /// New format with every transmit fact at its default, so the writer emits no <c>Transmit:</c>
    /// section at all — the ordinary case, which must still synthesize a cURL, just without flags.
    /// </summary>
    internal const string NewFormatNoTransmit = """
######## Service: [Northwind] #### Id: [398] #### BaseId: 400023
======================================================================

============================================================================================ Action: [Ping] ======================

##################### Request #####################

Request Time:
================
2026-08-08 11:02:41

Url:
================
[GET]  https://connect.northwind.net/v1/ping

MachineName:
================
WEB01

Headers:
================
Accept        application/json

""";

    /// <summary>
    /// <see cref="TwoTransactions"/> as the writers actually emit it: the response terminator sharing a
    /// line with the next action banner.
    /// </summary>
    /// <remarks>
    /// <c>RestApiResponseExtensions</c> closes its block with "🔚" and <b>no trailing newline</b>, and
    /// <c>RestApiRequestExtensions</c> opens the next with the "====… Action: […] ====" banner — so on
    /// every capture holding more than one call the two share a line. <see cref="TwoTransactions"/>
    /// keeps the terminator on its own line, which is the grammar as designed but not as written; both
    /// have to render alike. Derived rather than duplicated so the two fixtures cannot drift.
    /// </remarks>
    internal static readonly string TwoTransactionsGluedTerminator =
        TwoTransactions.Replace("🔚\r\n", "🔚").Replace("🔚\n", "🔚");

    /// <summary>An Northwind Confirm that timed out at the gateway, then succeeded on retry.</summary>
    internal const string TwoTransactions = """
######## Service: [Northwind] #### Id: [398] #### BaseId: 400023
======================================================================

============================================================================================ Action: [Confirm] ======================


##################### Request #####################

Request Time:
================
2026-07-27 12:37:00.452

Url:
================
[PATCH]  https://connect.northwind.net/v1/booking/1361444

MachineName:
================
HOST-2-AF

Headers:
================
Accept                 application/json
Accept-Encoding        gzip
X-ServiceId       398
X-API-Key              c64496c8-f0f9-5ab4-8244-7350362d9ece
Authorization          Bearer eyJ0eXAiOiJKV1QiLCJhbGciOiJSUzI1NiJ9.eyJhdWQiOiI1ZGUyNjEwYWQxODVjNzVlYWY0NWJiNzIifQ.ugnzJ1WefHs7nKXLJ2919xCfKE4c3RIRZkKkz8ESWiaCfHtDCEanL9QvIqxxS2wM
Content-Type           application/json
Content-Length         0


cURL:
================
❮
curl -X PATCH -H "Accept: application/json" -H "X-API-Key: c64496c8-f0f9-5ab4-8244-7350362d9ece" "https://connect.northwind.net/v1/booking/1361444" --max-time 300
❯



##################### Response #####################

Reply Time:
================
2026-07-27 12:38:00.464

Headers:
================
HTTPS/1.1 504 Gateway Time-out

Server           nginx
Date             Mon, 27 Jul 2026 09:08:00 GMT
Content-Type     text/html
Content-Length   167


Body:
================
⟦
<html>
<head><title>504 Gateway Time-out</title></head>
<body>
<center><h1>504 Gateway Time-out</h1></center>
<hr><center>nginx/1.28.3</center>
</body>
</html>

⟧

🔚
============================================================================================ Action: [Confirm] ======================


##################### Request #####################

Request Time:
================
2026-07-27 12:38:05.100

Url:
================
[PATCH]  https://connect.northwind.net/v1/booking/1361444

MachineName:
================
HOST-2-AF

Headers:
================
Accept                 application/json
Content-Type           application/json

Body:
================
⸨
{"status":"confirmed","remark":"اتاق دو تخته","adults":2,"refundable":true,"note":null}
⸩


##################### Response #####################

Reply Time:
================
2026-07-27 12:38:07.921

Headers:
================
HTTPS/1.1 200 OK

Server           nginx
Content-Type     application/json


Body:
================
⟦
{"bookingId":1361444,"status":"CONFIRMED","hotel":{"name":"Espinas Palace","city":"تهران"},"price":128.50,"cancelled":false}
⟧

🔚
""";

    /// <summary>A SOAP capture: exercises the XML tokenizer, including a namespace-prefixed root.</summary>
    internal const string SoapTransaction = """
######## Service: [Fabrikam] #### Id: [427]) #### BaseId: 400091
======================================================================

============================================================================================ Action: [Search] ======================


##################### Request #####################

Url:
================
[POST]  https://fabrikam.example/ws/Search.asmx

Headers:
================
Content-Type           text/xml; charset=utf-8

Body:
================
⸨
<?xml version="1.0" encoding="utf-8"?>
<soap:Envelope xmlns:soap="http://schemas.xmlsoap.org/soap/envelope/">
  <soap:Body>
    <!-- one way -->
    <Search origin="THR" destination="MHD"><Date>2026-08-01</Date></Search>
  </soap:Body>
</soap:Envelope>
⸩


##################### Response #####################

Headers:
================
HTTPS/1.1 200 OK

Body:
================
⟦
<Result count="0"><Message>موردی یافت نشد</Message></Result>
⟧

🔚
""";

    /// <summary>Truncated mid-payload, the way a capture looks when the remote service drops the connection.</summary>
    internal const string Truncated = """
######## Service: [Northwind] #### Id: [398] #### BaseId: 400023
======================================================================

============================================================================================ Action: [Search] ======================


##################### Response #####################

Headers:
================
HTTPS/1.1 200 OK

Body:
================
⟦
{"hotels":[{"id":1,"name":"Espinas","rooms":[{"code":"DBL","price":
""";

    /// <summary>
    /// Both payloads are logged as <c>text/plain</c> while being JSON and HTML. Shape is detected from
    /// the payload itself, never from the logged Content-Type, and this pins that down.
    /// </summary>
    internal const string PlainContentTypeBodies = """
######## Service: [Northwind] #### Id: [398] #### BaseId: 400023
======================================================================

============================================================================================ Action: [Notify] ======================


##################### Request #####################

Url:
================
[POST]  https://connect.northwind.net/v1/notify

Headers:
================
Content-Type           text/plain

Body:
================
⸨
{"event":"CONFIRMED","bookingId":1361444,"legs":[{"code":"A"},{"code":"B"}]}
⸩


##################### Response #####################

Headers:
================
HTTPS/1.1 200 OK

Content-Type     text/plain; charset=utf-8


Body:
================
⟦
<!DOCTYPE html>
<html><body><p>Accepted</p><hr><span>ref 99</span></body></html>
⟧

🔚
""";

    /// <summary>A form-urlencoded request body plus a URL carrying a query string.</summary>
    internal const string FormAndQuery = """
######## Service: [Northwind] #### Id: [398] #### BaseId: 400023
======================================================================

============================================================================================ Action: [OrderList] ======================


##################### Request #####################

Url:
================
[POST]  https://connect.northwind.net/v1/orders?page=1&size=50&status=TICKETED&debug

Headers:
================
Content-Type           application/x-www-form-urlencoded

Body:
================
⸨
officeId=OFFICE-01&userName=api.user&password=*****&holderEmail=sample%40example.com
⸩

cURL:
================
❮
curl -X POST -H "Content-Type: application/x-www-form-urlencoded" "https://connect.northwind.net/v1/orders?page=1&size=50" --max-time 300
❯


##################### Response #####################

Headers:
================
HTTPS/1.1 200 OK

Body:
================
⟦
{"total":0}
⟧

🔚
""";

    /// <summary>Nested past the default open depth, so the deeper nodes must start folded.</summary>
    internal const string DeepJson = """
######## Service: [Northwind] #### Id: [398] #### BaseId: 400023
======================================================================

##################### Response #####################

Headers:
================
HTTPS/1.1 200 OK

Body:
================
⟦
{"a":{"b":{"c":{"d":{"e":{"f":"bottom"}}}}},"empty":{},"none":[]}
⟧

🔚
""";

    /// <summary>Same, for XML: an unterminated tag and an unescaped ampersand.</summary>
    internal const string MalformedXml = """
######## Service: [Fabrikam] #### Id: [427]) #### BaseId: 400091
======================================================================

##################### Response #####################

Headers:
================
HTTPS/1.1 500 Internal Server Error

Body:
================
⟦
<Fault><Reason>Bed & Breakfast</Reason><Detail unterminated="yes
⟧

🔚
""";

    /// <summary>
    /// A call that never reached a response body: the request is logged in the MODERN format and the
    /// reply is the LEGACY <c>"#### Replay Time:"</c> / <c>"#### Replay:"</c> pair, because
    /// <c>RestApiClient</c>'s catch logs its exception through the inspector's <c>correlationState</c>
    /// overload. Trimmed from a real Example Air authenticate timeout, and the exact shape that rendered
    /// the exception INSIDE the request block: there is no Response banner and no <c>🔚</c> terminator
    /// for the walk to stop at.
    /// </summary>
    internal const string ExceptionReplyAfterRequest = """
######## Service: [Example Air - ABN2] #### Id: [2719] #### ServiceBase: ExampleAir [200031]
======================================================================

============================================================================================ Action: [Flight Search] ======================


##################### Request #####################

Request Time:
================
2026-08-11 14:54:35.253

Url:
================
[POST]  ~ https://api.exampleair.com/res/v3/authenticate

MachineName:
================
HOST-3-AF

Headers:
================
Accept                 application/json
Content-Type           application/x-www-form-urlencoded

Body:
================
⸨
client_id=ZXLAG_FZRES_OTA_P&client_secret=***&grant_type=password&scope=res
⸩

Transmit:
================
timeout=10



#### Replay Time: 2026-08-11 14:54:45.262

#### Replay:

Exception :: RestApiCommunication.Exceptions.RestApiTimeoutException: RestApiException:: RestApiTimeoutException :: request Timeout. 10.0048201 seconds :: case 1: completed != sendTask.
   at RestApiCommunication.Client.RestApiClientHelper.SendWithTimeoutAndCancellationAsync(HttpClient client, HttpRequestMessage request, RestApiClientOptions clientOptions, RestApiBaseTransmitOptions transmitOptions)
   at RestApiCommunication.Extensions.ExecuteSyncExtensions.RunSync[T](Task`1 task)
   at RestApiCommunication.Client.RestApiClient.Execute(RestApiRequest request, RestApiTransmitOptions transmitOptions, RestApiMethod method)
""";

    /// <summary>
    /// The legacy grammar end to end, in the OTHER spacing the writers emit — <c>"#### Replay Time : "</c>
    /// and <c>"#### Replay : "</c> with a space before each colon, which is what the two SOAP
    /// <c>CustomMessageInspector</c> paths write. The reader matches the words, not the exact strings, so
    /// this and <see cref="ExceptionReplyAfterRequest"/> have to render the same way.
    /// </summary>
    internal const string LegacySoapReplySpacing = """
######## Service: [Fabrikam] #### Id: [427]) #### BaseId: 400091
======================================================================

============================================================================================ Action: [Ticket] ======================

#### Send Time : 2026-08-11 09:15:02.100

#### Url :

https://fabrikam.example/ticket.asmx

####Request :

<Ticket><Pnr>ABC123</Pnr></Ticket>

#### Replay Time : 2026-08-11 09:15:04.400

#### Replay :

<TicketResult><Status>OK</Status></TicketResult>
""";
}
