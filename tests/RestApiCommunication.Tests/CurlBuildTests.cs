using System.Collections.Generic;
using System.Security.Authentication;
using RestApiCommunication.Utilities;
using Xunit;

namespace RestApiCommunication.Tests;

/// <summary>
/// <see cref="Curl.Build"/> assembles the repro from what a capture already holds — method, URL,
/// headers, body — plus the <c>Transmit:</c> facts the file cannot carry. It does no masking: the
/// write path masked both headers and body before either reached disk.
/// </summary>
public class CurlBuildTests
{
    private static readonly List<(string, string)> NoHeaders = [];

    [Fact]
    public void A_minimal_get_builds()
    {
        var curl = Curl.Build("GET", "https://api.example/ping", NoHeaders, null, default);
        Assert.Equal("curl -X GET \"https://api.example/ping\"", curl);
    }

    [Fact]
    public void Headers_are_emitted_verbatim()
    {
        List<(string, string)> headers = [("Accept", "application/json"), ("Authorization", "***")];

        var curl = Curl.Build("GET", "https://api.example/ping", headers, null, default);

        Assert.Contains("-H \"Accept: application/json\"", curl);
        Assert.Contains("-H \"Authorization: ***\"", curl);
    }

    [Fact]
    public void A_post_body_is_emitted_with_d()
    {
        var curl = Curl.Build("POST", "https://api.example/book", NoHeaders, "{\"a\":1}", default);
        Assert.Contains("-d '{\"a\":1}'", curl);
    }

    [Fact]
    public void A_multipart_content_type_switches_to_F()
    {
        List<(string, string)> headers = [("Content-Type", "multipart/form-data; boundary=x")];

        var curl = Curl.Build("POST", "https://api.example/upload", headers, "payload", default);

        Assert.Contains("-F 'payload'", curl);
        Assert.DoesNotContain("-d 'payload'", curl);
    }

    [Fact]
    public void The_transmit_facts_become_flags()
    {
        var facts = new CurlTransmitFacts(
            timeoutSeconds: 300, tls: SslProtocols.Tls12, insecure: true, proxy: true);

        var curl = Curl.Build("GET", "https://api.example/ping", NoHeaders, null, facts);

        Assert.Contains("--max-time 300", curl);
        Assert.Contains("--tlsv1.2", curl);
        Assert.Contains("-k", curl);
        Assert.Contains("--proxy \"***\"", curl);
    }

    [Fact]
    public void Default_facts_add_no_flags()
    {
        var curl = Curl.Build("GET", "https://api.example/ping", NoHeaders, null, default);

        Assert.DoesNotContain("--max-time", curl);
        Assert.DoesNotContain("--tlsv1", curl);
        Assert.DoesNotContain("-k", curl);
        Assert.DoesNotContain("--proxy", curl);
    }

    [Fact]
    public void Tls13_renders_its_own_flag()
    {
        var curl = Curl.Build("GET", "https://s.example/p", NoHeaders, null,
                              new CurlTransmitFacts(tls: SslProtocols.Tls13));

        Assert.Contains("--tlsv1.3", curl);
    }

    [Fact]
    public void A_user_agent_header_becomes_the_A_flag_rather_than_a_H()
    {
        List<(string, string)> headers = [("User-Agent", "SampleClient/1.0")];

        var curl = Curl.Build("GET", "https://api.example/ping", headers, null, default);

        Assert.Contains("-A \"SampleClient/1.0\"", curl);
        Assert.DoesNotContain("-H \"User-Agent", curl);
    }

    [Fact]
    public void GraphQL_bodies_are_whitespace_compacted()
    {
        var curl = Curl.Build("POST", "https://api.example/gql", NoHeaders,
                              "{ query {  a   b } }", new CurlTransmitFacts(graphQl: true));

        Assert.Contains("-d '{query{a b}}'", curl);
    }

    [Fact]
    public void A_body_is_left_alone_when_the_serializer_is_not_GraphQL()
    {
        var curl = Curl.Build("POST", "https://api.example/gql", NoHeaders, "{ a:  1 }", default);
        Assert.Contains("-d '{ a:  1 }'", curl);
    }

    [Fact]
    public void An_empty_method_falls_back_to_GET()
    {
        Assert.Contains("-X GET", Curl.Build(null, "https://s.example/p", NoHeaders, null, default));
        Assert.Contains("-X GET", Curl.Build("  ", "https://s.example/p", NoHeaders, null, default));
    }

    [Fact]
    public void A_lowercase_method_is_normalized() 
        => Assert.Contains("-X POST", Curl.Build("post", "https://s.example/p", NoHeaders, null, default));

    [Fact]
    public void Build_never_throws_on_malformed_input()
    {
        // The renderer must never lose a whole log page because one capture was odd — a broken cURL
        // panel degrades to a message, it does not take the document down.
        var curl = Curl.Build(null, null, null, null, default);
        Assert.NotNull(curl);
    }

    [Fact]
    public void A_header_value_cannot_break_out_of_its_shell_quotes()
    {
        // The panel carries a Copy button and, for a public-API capture, the header values are
        // client-controlled. Unescaped, `a" ; id ; echo "` closes the quote and appends commands to
        // whatever a developer pastes into a shell.
        List<(string, string)> headers = [("X-Foo", "a\" ; id ; echo \"")];

        var curl = Curl.Build("GET", "https://s.example/p", headers, null, default);

        Assert.DoesNotContain("\" ; id ; echo \"", curl);
        Assert.Contains("\\\"", curl);
    }

    [Fact]
    public void A_url_cannot_break_out_of_its_shell_quotes()
    {
        var curl = Curl.Build("GET", "https://s.example/p?x=\" ; id ; \"", NoHeaders, null, default);
        Assert.DoesNotContain("\" ; id ; \"", curl);
    }

    [Fact]
    public void Dollar_and_backtick_in_a_header_value_are_escaped()
    {
        // Both still expand inside double quotes.
        List<(string, string)> headers = [("X-Foo", "$(id) `id`")];

        var curl = Curl.Build("GET", "https://s.example/p", headers, null, default);

        Assert.Contains("\\$(id)", curl);
        Assert.Contains("\\`id\\`", curl);
    }

    [Fact]
    public void A_control_character_in_a_header_value_is_dropped()
    {
        // A newline would split the one-line repro into two commands.
        List<(string, string)> headers = [("X-Foo", "a\r\nX-Evil: b")];

        var curl = Curl.Build("GET", "https://s.example/p", headers, null, default);

        Assert.DoesNotContain("\n", curl);
        Assert.Contains("-H \"X-Foo: aX-Evil: b\"", curl);
    }

    [Fact]
    public void A_single_quote_in_the_body_cannot_close_the_d_argument()
    {
        var curl = Curl.Build("POST", "https://s.example/p", NoHeaders, "{\"a\":\"it's\"}", default);
        Assert.Contains("'\\''", curl);
    }

    [Fact]
    public void A_nameless_header_is_skipped_rather_than_emitted_empty()
    {
        List<(string, string)> headers = [("", "orphan"), ("Accept", "application/json")];

        var curl = Curl.Build("GET", "https://s.example/p", headers, null, default);

        Assert.DoesNotContain("orphan", curl);
        Assert.Contains("-H \"Accept: application/json\"", curl);
    }
}
