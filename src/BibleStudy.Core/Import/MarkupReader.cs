using System.Net;

namespace BibleStudy.Core.Import;

/// <summary>
/// Reads XML (and web pages) piece by piece without ever refusing a file: modules made by hand have bare "&amp;" signs, unknown entities, tags that are never closed or end in the
/// middle. A strict reader gives up there and the whole Bible is lost; this one goes on with what it can read.
/// </summary>
public sealed class MarkupReader(string text)
{
    public enum Node { None, Start, End, Text }

    int _pos;
    string _tag = "";
    readonly List<string> _open = [];

    public Node Type { get; private set; }
    /// <summary>Name of the element without its prefix, in small letters.</summary>
    public string Name { get; private set; } = "";
    /// <summary>The text of a text node, entities decoded once.</summary>
    public string Value { get; private set; } = "";
    /// <summary>An element that has no content (&lt;v n="1"/&gt;).</summary>
    public bool IsEmpty { get; private set; }
    /// <summary>Elements that were open when the file ended (0 in a whole file).</summary>
    public int Unclosed => _open.Count;

    /// <summary>Where in the text the reader goes on.</summary>
    public int Position => _pos;

    public bool Read()
    {
        while (_pos < text.Length)
        {
            // "<<E>>": quotation marks around a word of one letter, not a tag
            if (text[_pos] == '<' && _pos + 1 < text.Length && !(_pos > 0 && text[_pos - 1] == '<'))
            {
                var next = text[_pos + 1];
                if (next == '!')
                {
                    if (string.CompareOrdinal(text, _pos, "<!--", 0, 4) == 0) { _pos = After("-->", _pos + 4); continue; }
                    if (string.CompareOrdinal(text, _pos, "<![CDATA[", 0, 9) == 0)
                    {
                        var end = text.IndexOf("]]>", _pos + 9, StringComparison.Ordinal);
                        Set(Node.Text, "", text[(_pos + 9)..(end < 0 ? text.Length : end)]);
                        _pos = end < 0 ? text.Length : end + 3;
                        return true;
                    }
                    // a document type may hold a list in brackets
                    var close = text.IndexOf('>', _pos); var bracket = text.IndexOf('[', _pos);
                    _pos = bracket >= 0 && bracket < close ? After(">", After("]", bracket)) : close < 0 ? text.Length : close + 1;
                    continue;
                }
                if (next == '?') { _pos = After(">", _pos); continue; }
                if (next == '/' || char.IsLetter(next) || next == '_')
                {
                    var end = TagEnd(_pos + 1);
                    if (end > 0)
                    {
                        _tag = text[(_pos + 1)..end];
                        _pos = end + 1;
                        var closing = _tag[0] == '/';
                        IsEmpty = !closing && _tag[^1] == '/';
                        var from = closing ? 1 : 0; var to = from;
                        while (to < _tag.Length && !char.IsWhiteSpace(_tag[to]) && _tag[to] != '/') to++;
                        var name = _tag[from..to]; var colon = name.IndexOf(':');
                        Set(closing ? Node.End : Node.Start, (colon >= 0 ? name[(colon + 1)..] : name).ToLowerInvariant(), "");
                        if (Name.Length == 0) continue;
                        if (closing) { var at = _open.LastIndexOf(Name); if (at >= 0) _open.RemoveRange(at, _open.Count - at); }
                        else if (!IsEmpty) _open.Add(Name);
                        return true;
                    }
                }
            }
            var stop = _pos + 1;
            while (stop < text.Length && !(text[stop] == '<' && stop + 1 < text.Length && (text[stop + 1] is '/' or '!' or '?' or '_' || char.IsLetter(text[stop + 1])))) stop++;
            var raw = text[_pos..stop];
            _pos = stop;
            Set(Node.Text, "", raw.Contains('&') ? WebUtility.HtmlDecode(raw) : raw);
            return true;
        }
        Type = Node.None;
        return false;
    }

    void Set(Node type, string name, string value) { Type = type; Name = name; Value = value; if (type != Node.Start) IsEmpty = false; }

    int After(string what, int from)
    {
        if (from >= text.Length) return text.Length;
        var at = text.IndexOf(what, from, StringComparison.Ordinal);
        return at < 0 ? text.Length : at + what.Length;
    }

    /// <summary>The ">" of a tag (one inside quotes does not count); -1 when this is no tag but a "&lt;" in the text.</summary>
    int TagEnd(int from)
    {
        var quote = '\0';
        for (var i = from; i < text.Length && i < from + 4000; i++)
        {
            var c = text[i];
            if (quote != '\0') { if (c == quote) quote = '\0'; }
            else if ((c == '"' || c == '\'') && (text[i - 1] == '=' || char.IsWhiteSpace(text[i - 1]))) quote = c;
            else if (c == '>') return i;
            else if (c == '<') return -1;
        }
        return -1;
    }

    /// <summary>The value of an attribute of the current element (any prefix, any case); null when it has none of these names.</summary>
    public string? Get(params ReadOnlySpan<string> names)
    {
        if (Type != Node.Start) return null;
        foreach (var name in names)
        {
            var at = 0;
            while ((at = _tag.IndexOf(name, at, StringComparison.OrdinalIgnoreCase)) >= 0)
            {
                var start = at; at += name.Length;
                if (start == 0 || !(char.IsWhiteSpace(_tag[start - 1]) || _tag[start - 1] == ':')) continue;
                var i = at;
                while (i < _tag.Length && char.IsWhiteSpace(_tag[i])) i++;
                if (i >= _tag.Length || _tag[i] != '=') continue;
                i++;
                while (i < _tag.Length && char.IsWhiteSpace(_tag[i])) i++;
                if (i >= _tag.Length) return "";
                int end;
                if (_tag[i] is '"' or '\'') { end = _tag.IndexOf(_tag[i], i + 1); i++; if (end < 0) end = _tag.Length; }
                else { end = i; while (end < _tag.Length && !char.IsWhiteSpace(_tag[end]) && _tag[end] != '/') end++; }
                var value = _tag[i..end];
                return value.Contains('&') ? WebUtility.HtmlDecode(value) : value;
            }
        }
        return null;
    }

    /// <summary>All attributes of the current element as they stand in the file.</summary>
    public string Attributes => Type == Node.Start ? _tag : "";

    /// <summary>Goes past the current element and gives the text that was in it.</summary>
    public string Skip(string between = "")
    {
        if (Type != Node.Start || IsEmpty) return "";
        var name = Name; var depth = 1;
        var sb = new System.Text.StringBuilder();
        while (Read())
        {
            if (Type == Node.Text) sb.Append(Value);
            else if (Type == Node.Start) { if (Name == name && !IsEmpty) depth++; if (between.Length > 0) sb.Append(between); }
            else if (Name == name && --depth == 0) break;
        }
        return sb.ToString();
    }
}
