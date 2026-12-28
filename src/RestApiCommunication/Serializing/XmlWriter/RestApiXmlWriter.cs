using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RestApiCommunication.Serializing.XmlWriter;

public class RestApiXmlWriter : System.Xml.XmlWriter
{
    private class CustomStringWriter(bool omitXmlDeclaration) : StringWriter
    {
        public override Encoding Encoding => Encoding.UTF8;
        private bool _skippedDeclaration = false;
        public override void Write(string value)
        {
            // Skip the first line if it's the XML declaration. Ordinal: the bare overload is
            // culture-sensitive, which both costs an ICU comparison per write and lets ignorable
            // characters decide whether a declaration is recognised.
            if (omitXmlDeclaration && !_skippedDeclaration && value.StartsWith("<?xml", StringComparison.Ordinal))
            {
                _skippedDeclaration = true;
                return; // omit the XML declaration line
            }

            base.Write(value);
        }
    }

    private readonly XmlWriterSettings _xmlWriterSettings;
    private readonly StringWriter _stringWriter;
    private readonly System.Xml.XmlWriter _inner;
    private readonly bool _omitXmlDeclaration;
    private readonly bool _preserveWhiteSpaces;

    public RestApiXmlWriter(RestApiSoapOptions soapOptions)
    {
        _omitXmlDeclaration = soapOptions?.OmitXmlDeclaration ?? true;
        _preserveWhiteSpaces = soapOptions?.PreserveWhiteSpaces ?? true;

        _xmlWriterSettings = new XmlWriterSettings
        {
            // Compact, like the JSON path: what this writer produces is both the request body on the
            // wire and the body written into the capture, and the HTML viewer re-indents XML into a
            // collapsible tree when a capture is opened. Indenting here paid for the whitespace in
            // every SOAP request and on every byte of every log so that nothing would read it.
            //
            // It also INSERTS whitespace between elements, which is why WriteString below has to
            // special-case a lone space: with Indent on, a meaningful single-space text node was
            // indistinguishable from the writer's own padding. Off, the document carries only the
            // whitespace the payload actually has.
            Indent = false,
            OmitXmlDeclaration = _omitXmlDeclaration
        };

        // Always use UTF8-like encoding (StringWriter defaults to UTF-16 otherwise)
        _stringWriter = new CustomStringWriter(_xmlWriterSettings.OmitXmlDeclaration);
        _inner = System.Xml.XmlWriter.Create(_stringWriter, _xmlWriterSettings);
    }


    public override void WriteString(string text)
    {
        // Special case: ensure single space is written as raw text
        if (_preserveWhiteSpaces && text.All(c => c == ' '))
            _inner.WriteRaw(" ");
        else
            _inner.WriteString(text);
    }

    public string GetXml()
    {
        // Make sure everything is written
        _inner.Flush();
        var serialized = _stringWriter.ToString();

        if (!_omitXmlDeclaration)
            return serialized;

        // The declaration is already suppressed twice before this line: XmlWriterSettings.OmitXmlDeclaration
        // is set from the same flag, and CustomStringWriter drops a leading "<?xml" write. So this third
        // guard finds nothing on every real document — but the pattern is unanchored, so it was still a
        // full backtracking scan of a SOAP envelope on every request. An ordinal IndexOf is vectorized and
        // decides the same question; where it finds nothing, the regex provably could not have matched, so
        // the output is unchanged. The regex is kept rather than deleted because it is the only one of the
        // three guards that would still catch a declaration written mid-document by a future writer.
        return serialized.Contains("<?xml", StringComparison.Ordinal)
            ? RegexHelper.Replace(serialized, @"<\?xml.*?\?>\s*", "")
            : serialized;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _inner.Dispose();
            _stringWriter.Dispose();
        }
        base.Dispose(disposing);
    }

    // Forward everything else
    public override void WriteStartElement(string prefix, string localName, string ns) => _inner.WriteStartElement(prefix, localName, ns);
    public override void WriteEndElement() => _inner.WriteEndElement();
    public override void WriteFullEndElement() => _inner.WriteFullEndElement();
    public override void WriteStartAttribute(string prefix, string localName, string ns) => _inner.WriteStartAttribute(prefix, localName, ns);
    public override void WriteEndAttribute() => _inner.WriteEndAttribute();
    public override void WriteCData(string text) => _inner.WriteCData(text);
    public override void WriteComment(string text) => _inner.WriteComment(text);
    public override void WriteProcessingInstruction(string name, string text) => _inner.WriteProcessingInstruction(name, text);
    public override void WriteEntityRef(string name) => _inner.WriteEntityRef(name);
    public override void WriteCharEntity(char ch) => _inner.WriteCharEntity(ch);
    public override void WriteWhitespace(string ws) => _inner.WriteWhitespace(ws);
    public override void WriteSurrogateCharEntity(char lowChar, char highChar) => _inner.WriteSurrogateCharEntity(lowChar, highChar);
    public override void WriteChars(char[] buffer, int index, int count) => _inner.WriteChars(buffer, index, count);
    public override void WriteRaw(char[] buffer, int index, int count) => _inner.WriteRaw(buffer, index, count);
    public override void WriteRaw(string data) => _inner.WriteRaw(data);
    public override void WriteBase64(byte[] buffer, int index, int count) => _inner.WriteBase64(buffer, index, count);
    public override void Flush() => _inner.Flush();
    public override string LookupPrefix(string ns) => _inner.LookupPrefix(ns);
    public override System.Xml.WriteState WriteState => _inner.WriteState;
    public override void Close() => _inner.Close();
    public override void WriteStartDocument() => _inner.WriteStartDocument();
    public override void WriteStartDocument(bool standalone) => _inner.WriteStartDocument(standalone);
    public override void WriteEndDocument() => _inner.WriteEndDocument();
    public override void WriteDocType(string name, string pubid, string sysid, string subset) => _inner.WriteDocType(name, pubid, sysid, subset);
}
