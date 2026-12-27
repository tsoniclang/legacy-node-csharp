namespace tsonic.node_csharp;
using System;
using System.Buffers;

public static class path_lexical
{
    // The caller keeps the root slash and requests a trailing slash only
    // if present. Windows roots are stripped before separator conversion.
    public static string reduced(string path, bool above, bool rooted, bool trailing)
    {
        ReadOnlySpan<char> input = path;
        char[]? rented = null;
        Span<char> output = input.Length <= 256 ? stackalloc char[input.Length]
            : (rented = ArrayPool<char>.Shared.Rent(input.Length)).AsSpan(0, input.Length);
        try
        {
            int root = rooted ? 1 : 0;
            int floor = root, used = root, read = root;
            bool written = false;
            while (read < input.Length)
            {
                if (input[read] == '/') { read++; continue; }
                int first = read;
                while (read < input.Length && input[read] != '/') read++;
                var part = input[first..read];
                if (part.SequenceEqual(".")) continue;
                bool parent = part.SequenceEqual("..");
                if (parent && used > floor)
                {
                    ReadOnlySpan<char> prefix = written ? output : input;
                    while (used > floor && prefix[used - 1] != '/') used--;
                    if (used > floor) used--;
                    continue;
                }
                if (parent && !above) continue;
                // Until a component actually moves, the prefix is the input.
                int start = used > root ? used + 1 : used;
                if (start != first)
                {
                    if (!written) input[..used].CopyTo(output);
                    written = true;
                    if (used > root) output[used] = '/';
                    part.CopyTo(output[start..]);
                }
                used = start + part.Length;
                if (parent) floor = used;
            }
            if (trailing && used > root)
            {
                if (written) output[used] = '/';
                used++;
            }
            if (written) return new string(output[..used]);
            return used == input.Length ? path : path[..used];
        }
        finally
        {
            if (rented != null) ArrayPool<char>.Shared.Return(rented);
        }
    }
}
