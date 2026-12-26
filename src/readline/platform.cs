namespace tsonic.node_csharp;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;

public static class @readline_platform
{
    public sealed class Editor
    {
        private readonly @string_decoder.NativeDecoder decoder = new("utf8");
        private readonly LineEdit edit;
        private readonly bool terminal;
        private readonly long delay;
        private readonly StringBuilder line = new(), display = new();
        private string promptText;
        private long? carriage;
        private bool ended;
        public Editor(string prompt, bool terminal, uint delay, uint tabSize)
        {
            promptText = prompt;
            this.terminal = terminal;
            this.delay = (long)(Math.Max(100u, delay) / 1000.0 * Stopwatch.Frequency);
            edit = new LineEdit(terminal, tabSize);
        }

        public void history(uint size, bool removeDuplicates)
        {
            edit.Limit = size;
            edit.Unique = removeDuplicates;
        }

        private void Complete(List<string> lines)
        {
            if (terminal)
            {
                string text = edit.Contents();
                edit.Remember(text);
                lines.Add(text);
                edit.Left.Clear();
                edit.Right.Clear();
                edit.Escape = 0;
                display.Append("\r\n");
            }
            else
            {
                lines.Add(line.ToString());
                line.Clear();
            }
        }

        private string[] Consume(string text, bool final)
        {
            var result = new List<string>();
            bool redraw = false;
            if (ended)
                return[];
            foreach (var rune in text.EnumerateRunes())
            {
                int code = rune.Value;
                if (carriage is long old)
                {
                    carriage = null;
                    if (code == 10 && Stopwatch.GetTimestamp() - old <= delay)
                        continue;
                }

                if (code is 10 or 13)
                {
                    if (code == 13)
                        carriage = Stopwatch.GetTimestamp();
                    if (redraw)
                    {
                        display.Append(edit.Render(promptText));
                        redraw = false;
                    }

                    Complete(result);
                }
                else if (terminal && (code == 3 || code == 4 && edit.Left.Count == 0 && edit.Right.Count == 0))
                {
                    ended = true;
                    break;
                }
                else if (terminal)
                {
                    if (edit.Key(code))
                        redraw = true;
                }
                else
                    line.Append(rune);
            }

            if (redraw)
                display.Append(edit.Render(promptText));
            if (final)
            {
                if (terminal ? edit.Left.Count + edit.Right.Count > 0 : line.Length > 0)
                    Complete(result);
                ended = true;
            }

            if (ended)
                close();
            return result.ToArray();
        }

        public string[] read(byte[]? data) => ended ? [] : Consume(decoder.read(data ?? Array.Empty<byte>(), data is null), data is null);
        public string[] write(string text) => Consume(text, false);
        public string output()
        {
            string value = display.ToString();
            display.Clear();
            return value;
        }

        public bool closed() => ended;
        public void prompt(bool preserveCursor)
        {
            if (ended)
                return;
            if (!terminal)
            {
                display.Append(promptText);
                return;
            }

            if (!preserveCursor)
                edit.Move(-edit.Left.Count);
            display.Append(edit.Render(promptText));
        }

        public string getPrompt() => promptText;
        public void setPrompt(string value) => promptText = value;
        public void close()
        {
            ended = true;
            decoder.Dispose();
            edit.Dispose();
        }
    }
}
