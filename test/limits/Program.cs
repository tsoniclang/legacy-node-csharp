using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

// Parse both sets of declarations without compiling or running the provider.
var methods = new HashSet<(string, int)>();
var wide = new HashSet<(string, int)>();
var failures = new HashSet<string>();
foreach (var folder in new[] { "src", "test/native", "test/cost" })
{
    foreach (var file in Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories))
    {
        var text = File.ReadAllText(file);
        var options = CSharpParseOptions.Default;
        Check(file, text, options);
        if (text.Contains("#if")) Check(file, text, options.WithPreprocessorSymbols("TSONIC_MACOS"));
    }
}
Console.WriteLine($"{methods.Count} declarations, {wide.Count} fixed native signatures over five parameters");
return Environment.ExitCode;

void Check(string file, string text, CSharpParseOptions options)
{
    var tree = CSharpSyntaxTree.ParseText(text, options, file);
    foreach (var error in tree.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error))
    {
        if (failures.Add(error.ToString())) Console.Error.WriteLine(error);
        Environment.ExitCode = 1;
    }
    foreach (var node in tree.GetRoot().DescendantNodes())
    {
        var parameters = node switch
        {
            BaseMethodDeclarationSyntax method => method.ParameterList,
            LocalFunctionStatementSyntax local => local.ParameterList,
            TypeDeclarationSyntax type => type.ParameterList,
            DelegateDeclarationSyntax declaration => declaration.ParameterList,
            ParenthesizedLambdaExpressionSyntax lambda => lambda.ParameterList,
            _ => null
        };
        if (parameters == null) continue;
        // A primary constructor ends at its closing parenthesis.
        var declarationSpan = node is TypeDeclarationSyntax ? parameters.GetLocation() : node.GetLocation();
        var span = declarationSpan.GetLineSpan().Span;
        var key = (file, node.SpanStart);
        methods.Add(key);
        int length = span.End.Line - span.Start.Line + 1;
        int count = parameters.Parameters.Count;
        bool fixedSignature = node is MethodDeclarationSyntax methodNode &&
            methodNode.AttributeLists.SelectMany(list => list.Attributes)
                .Any(a => a.Name.ToString() is "LibraryImport" or "UnmanagedCallersOnly");
        if (count > 5 && fixedSignature) wide.Add(key);
        if (length <= 60 && (count <= 5 || fixedSignature)) continue;
        var error = $"{file}:{span.Start.Line + 1} has {length} lines and {count} parameters";
        if (failures.Add(error)) Console.Error.WriteLine(error);
        Environment.ExitCode = 1;
    }
}
