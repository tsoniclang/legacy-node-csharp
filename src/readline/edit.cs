namespace tsonic.node_csharp;
using System;
using System.Collections.Generic;
using System.Text;
using System.Runtime.InteropServices;

internal sealed partial class LineEdit : IDisposable
{
    internal readonly List<int> Left = new(), Right = new();
    private readonly List<string> entries = new();
    private string saved = "";
    internal int Selected, Escape, Argument;
    internal long Limit;
    internal bool Unique;
    private readonly long tab;
    private nint locale;
    [LibraryImport("libc", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint newlocale(int mask, string name, nint old);
    [LibraryImport("libc")]
    private static partial nint uselocale(nint locale);
    [LibraryImport("libc")]
    private static partial void freelocale(nint locale);
    [LibraryImport("libc")]
    private static partial int wcwidth(uint code);
    internal LineEdit(bool terminal, long tabSize)
    {
        tab = Math.Max(1, tabSize);
        if (terminal)
            locale = newlocale(OperatingSystem.IsMacOS() ? 2 : 1, "C.UTF-8", 0);
    }

    public void Dispose()
    {
        if (locale != 0)
        {
            freelocale(locale);
            locale = 0;
        }

        GC.SuppressFinalize(this);
    }

    ~LineEdit()
    {
        if (locale != 0)
            freelocale(locale);
    }

    internal string Contents()
    {
        var text = new StringBuilder();
        foreach (int value in Left)
            text.Append(new Rune(value));
        for (int i = Right.Count - 1; i >= 0; i--)
            text.Append(new Rune(Right[i]));
        return text.ToString();
    }

    private long Column(long column, int code)
    {
        if (code == 9)
            return column + tab - column % tab;
        if (code < 32)
            return code is 10 or 13 ? 0 : column;
        if (code < 127)
            return column + 1;
        nint old = locale == 0 ? 0 : uselocale(locale);
        try
        {
            int width = wcwidth((uint)code);
            return column + (width < 0 ? 1 : width);
        }
        finally
        {
            if (old != 0)
                _ = uselocale(old);
            GC.KeepAlive(this);
        }
    }

    internal string Render(string prompt)
    {
        long column = 0;
        bool escape = false;
        foreach (var rune in prompt.EnumerateRunes())
        {
            int c = rune.Value;
            if (escape)
            {
                if (c != 91 && c is >= 64 and <= 126)
                    escape = false;
            }
            else if (c == 27)
                escape = true;
            else
                column = Column(column, c);
        }

        foreach (int code in Left)
            column = Column(column, code);
        return $"\u001b[1G\u001b[0J{prompt}{Contents()}\u001b[{column + 1}G";
    }

    internal void Remember(string text)
    {
        Selected = 0;
        saved = "";
        if (Limit == 0 || text.Length == 0 || entries.Count != 0 && entries[^1] == text)
            return;
        if (Unique)
            entries.RemoveAll(value => value == text);
        if (entries.Count >= Limit)
            entries.RemoveAt(0);
        entries.Add(text);
    }

    private void Select(int movement)
    {
        int next = (int)Math.Clamp((long)Selected + movement, 0, entries.Count);
        if (next == Selected)
            return;
        if (Selected == 0)
            saved = Contents();
        Selected = next;
        Left.Clear();
        Right.Clear();
        string text = next == 0 ? saved : entries[entries.Count - next];
        foreach (var rune in text.EnumerateRunes())
            Left.Add(rune.Value);
    }

    internal void Move(int n)
    {
        var from = n < 0 ? Left : Right;
        var to = n < 0 ? Right : Left;
        int count = Math.Min(Math.Abs(n), from.Count);
        for (int i = 0; i < count; i++)
        {
            to.Add(from[^1]);
            from.RemoveAt(from.Count - 1);
        }
    }

    private bool Sequence(int code)
    {
        if (Escape == 1)
        {
            Escape = code is 91 or 79 ? 2 : 0;
            Argument = 0;
            return false;
        }

        if (code is >= 48 and <= 57)
        {
            Argument = (int)Math.Min(Math.Max(5L, Math.Max((long)Left.Count + Right.Count, entries.Count)), (long)Argument * 10 + code - 48);
            return false;
        }

        if (code < 64)
            return false;
        Escape = 0;
        int steps = Math.Max(1, Argument);
        if (code is 65 or 66)
            Select(code == 65 ? steps : -steps);
        else if (code is 67 or 68)
            Move(code == 67 ? steps : -steps);
        else if (code == 72 || code == 126 && Argument == 1)
            Move(-Left.Count);
        else if (code == 70 || code == 126 && Argument == 4)
            Move(Right.Count);
        else if (code == 126 && Argument == 3 && Right.Count > 0)
            Right.RemoveAt(Right.Count - 1);
        else
            return false;
        return true;
    }

    internal bool Key(int code)
    {
        if (code == 27)
        {
            Escape = 1;
            return false;
        }

        if (Escape != 0)
            return Sequence(code);
        if (code is 8 or 127)
        {
            if (Left.Count > 0)
                Left.RemoveAt(Left.Count - 1);
        }
        else if (code == 4 && Right.Count > 0)
            Right.RemoveAt(Right.Count - 1);
        else if (code == 1)
            Move(-Left.Count);
        else if (code == 5)
            Move(Right.Count);
        else if (code is 2 or 6)
            Move(code == 2 ? -1 : 1);
        else if (code == 21)
            Left.Clear();
        else if (code == 11)
            Right.Clear();
        else if (code == 23)
        {
            while (Left.Count > 0 && Left[^1] == 32)
                Left.RemoveAt(Left.Count - 1);
            while (Left.Count > 0 && Left[^1] != 32)
                Left.RemoveAt(Left.Count - 1);
        }
        else if (code is 16 or 14)
            Select(code == 16 ? 1 : -1);
        else if (code == 9 || code >= 32)
            Left.Add(code);
        else
            return false;
        return true;
    }
}
