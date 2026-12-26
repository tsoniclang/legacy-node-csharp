using System;
using System.Diagnostics.CodeAnalysis;
using System.Text;

public static class @process
{
    public static string[] programArguments()
    {
        var args = Environment.GetCommandLineArgs();
        return [Environment.ProcessPath ?? args[0], .. args];
    }

    public static string workingFolder() => Environment.CurrentDirectory;

    [DoesNotReturn]
    public static void endProgram(int code) => Environment.Exit(code);

    public static void writeStream(bool error, string text)
    {
        using var output = error ? Console.OpenStandardError() : Console.OpenStandardOutput();
        output.Write(Encoding.UTF8.GetBytes(text));
        output.Flush();
    }
}
