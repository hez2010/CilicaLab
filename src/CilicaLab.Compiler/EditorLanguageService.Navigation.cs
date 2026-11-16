using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FindSymbols;

namespace CilicaLab.Compiler;

public sealed partial class EditorLanguageService
{
    public async Task<IReadOnlyList<EditorLocation>> GetDefinitionsAsync(string source, int position)
    {
        var document = await GetDocumentAsync(source);
        var symbol = await SymbolFinder.FindSymbolAtPositionAsync(document, position, _lifetime.Token);
        if (symbol == null) return [];
        if (symbol is IMethodSymbol { MethodKind: MethodKind.Constructor, IsImplicitlyDeclared: true }) symbol = symbol.ContainingType;
        var tree = await document.GetSyntaxTreeAsync(_lifetime.Token);
        return symbol.OriginalDefinition.Locations.Where(location => location.IsInSource && location.SourceTree == tree)
            .Select(location => new EditorLocation(location.SourceSpan.Start, location.SourceSpan.Length)).ToArray();
    }
}

public sealed record EditorLocation(int Start, int Length);
