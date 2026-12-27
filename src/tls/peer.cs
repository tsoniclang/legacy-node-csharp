namespace tsonic.node_csharp;
using System;
using System.Collections.Generic;
using System.Formats.Asn1;
using System.Globalization;
using System.Net;
using System.Security.Cryptography.X509Certificates;
using System.Text;

internal static class PeerFields
{
    // This is the field encoding consumed by the portable TLS identity checker.
    private static string Quote(string value, bool alternative = false)
    {
        var text = new StringBuilder();
        foreach (char c in value)
        {
            if (c is '"' or '\\') text.Append('\\').Append(c);
            else if (c < ' ' || alternative && c is ',' or '\x7f')
                text.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
            else text.Append(c);
        }
        return alternative && text.Length == value.Length ? value : "\"" + text + "\"";
    }

    private static string Label(string id) => id switch
    {
        "2.5.4.3" => "CN", "2.5.4.4" => "SN", "2.5.4.5" => "serialNumber",
        "2.5.4.6" => "C", "2.5.4.7" => "L", "2.5.4.8" => "ST",
        "2.5.4.9" => "street", "2.5.4.10" => "O", "2.5.4.11" => "OU",
        "2.5.4.12" => "title", "2.5.4.42" => "GN", "2.5.4.46" => "dnQualifier",
        "0.9.2342.19200300.100.1.25" => "DC", "0.9.2342.19200300.100.1.1" => "UID",
        "1.2.840.113549.1.9.1" => "emailAddress", _ => id
    };

    internal static string Name(X500DistinguishedName source)
    {
        var groups = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var sequence = new AsnReader(source.RawData, AsnEncodingRules.DER).ReadSequence();
        while (sequence.HasData)
        {
            var attributes = sequence.ReadSetOf();
            while (attributes.HasData)
            {
                var field = attributes.ReadSequence();
                string key = Label(field.ReadObjectIdentifier());
                if (!groups.TryGetValue(key, out var entries)) groups.Add(key, entries = []);
                var type = (UniversalTagNumber)field.PeekTag().TagValue;
                entries.Add(Quote(field.ReadCharacterString(type)));
                field.ThrowIfNotEmpty();
            }
        }
        var fields = new List<string>();
        foreach (var (key, entries) in groups)
            fields.Add(Quote(key) + ":" + (entries.Count == 1 ? entries[0] : "[" + string.Join(",", entries) + "]"));
        return "{" + string.Join(",", fields) + "}";
    }

    internal static string Alternatives(X509Extension? extension)
    {
        if (extension == null) return "";
        var fields = new List<string>();
        var names = new AsnReader(extension.RawData, AsnEncodingRules.DER).ReadSequence();
        while (names.HasData)
        {
            var tag = names.PeekTag();
            if (tag.TagClass != TagClass.ContextSpecific) throw new AsnContentException();
            if (tag.TagValue is 1 or 2 or 6)
            {
                string label = tag.TagValue switch { 1 => "email:", 2 => "DNS:", _ => "URI:" };
                fields.Add(label + Quote(names.ReadCharacterString(UniversalTagNumber.IA5String, tag), true));
            }
            else if (tag.TagValue == 7)
                fields.Add("IP Address:" + new IPAddress(names.ReadOctetString(tag)));
            else if (tag.TagValue == 8)
                fields.Add("Registered ID:" + names.ReadObjectIdentifier(tag));
            else if (tag.TagValue == 4)
            {
                var directory = names.ReadSequence(tag);
                var name = new X500DistinguishedName(directory.ReadEncodedValue().ToArray());
                fields.Add(Quote("DirName:" + name.Name, true));
            }
            else
            {
                names.ReadEncodedValue();
                fields.Add(tag.TagValue switch
                {
                    0 => "othername:<unsupported>", 3 => "X400Name:<unsupported>",
                    5 => "EdiPartyName:<unsupported>", _ => throw new AsnContentException()
                });
            }
        }
        return string.Join(", ", fields);
    }
}
