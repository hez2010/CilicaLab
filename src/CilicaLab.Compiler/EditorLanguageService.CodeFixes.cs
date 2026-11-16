using System.Composition;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.Text;

namespace CilicaLab.Compiler;

public sealed partial class EditorLanguageService
{
    private readonly Lazy<Dictionary<string, CodeFixProvider[]>> _codeFixProviders;
    private readonly Dictionary<int, CodeFixSession> _codeFixes = [];
    private int _nextCodeFixSession;

    private sealed record CodeFixSession(Document Document, IReadOnlyList<CodeAction> Actions);

    private sealed class CodeFixImports
    {
        [ImportMany]
        public IEnumerable<Lazy<CodeFixProvider, IDictionary<string, object>>> Providers { get; set; } = null!;
    }

    private Dictionary<string, CodeFixProvider[]> CreateCodeFixProviderMap()
    {
        var imports = new CodeFixImports();
        _composition.SatisfyImports(imports);
        // These document-local fixes do not require Roslyn's desktop indexing services.
        return imports.Providers.Where(provider => ((IEnumerable<string>)provider.Metadata["Languages"]).Contains(LanguageNames.CSharp) &&
                provider.Metadata["Name"] is "AddExplicitCast" or "ImplementInterface")
            .SelectMany(provider => provider.Value.FixableDiagnosticIds.Select(id => (Id: id, Provider: provider.Value)))
            .GroupBy(entry => entry.Id)
            .ToDictionary(group => group.Key, group => group.Select(entry => entry.Provider).OrderByDescending(provider => provider.RequestPriority).ToArray());
    }

    public async Task<EditorCodeFixes?> GetCodeFixesAsync(string source, int start, int length)
    {
        var document = await GetDocumentAsync(source);
        var compilation = (await document.Project.GetCompilationAsync(_lifetime.Token))!;
        var span = new TextSpan(start, length);
        var diagnostics = compilation.GetDiagnostics(_lifetime.Token)
            .Where(diagnostic => !diagnostic.IsSuppressed && diagnostic.Location.IsInSource && diagnostic.Location.SourceSpan.IntersectsWith(span));
        var actions = new List<CodeAction>();
        var items = new List<EditorCodeFix>();
        var keys = new HashSet<(Type Provider, string Key)>();
        foreach (var diagnostic in diagnostics) {
            if (!_codeFixProviders.Value.TryGetValue(diagnostic.Id, out var providers)) continue;
            foreach (var provider in providers) {
                var context = new CodeFixContext(document, diagnostic, (action, _) => AddAction(action, provider, diagnostic.Id), _lifetime.Token);
                await provider.RegisterCodeFixesAsync(context);
            }
        }
        if (actions.Count == 0) return null;
        int sessionId = ++_nextCodeFixSession;
        _codeFixes.Add(sessionId, new CodeFixSession(document, actions));
        return new EditorCodeFixes(sessionId, items);

        void AddAction(CodeAction action, CodeFixProvider provider, string diagnosticId)
        {
            if (action is CodeActionWithOptions) return;
            if (!action.NestedActions.IsDefaultOrEmpty) {
                foreach (var nested in action.NestedActions) AddAction(nested, provider, diagnosticId);
            } else if (keys.Add((provider.GetType(), action.EquivalenceKey ?? action.Title))) {
                actions.Add(action);
                items.Add(new EditorCodeFix(action.Title, diagnosticId));
            }
        }
    }

    public async Task<IReadOnlyList<EditorTextEdit>?> ResolveCodeFixAsync(int sessionId, int index)
    {
        if (!_codeFixes.TryGetValue(sessionId, out var session)) return null;
        var operations = await session.Actions[index].GetOperationsAsync(_lifetime.Token);
        var change = operations.OfType<ApplyChangesOperation>().Single();
        var updated = change.ChangedSolution.GetDocument(session.Document.Id)!;
        var edits = await updated.GetTextChangesAsync(session.Document, _lifetime.Token);
        return edits.Select(edit => new EditorTextEdit(edit.Span.Start, edit.Span.Length, edit.NewText!)).ToArray();
    }

    public void ReleaseCodeFixes(int sessionId) => _codeFixes.Remove(sessionId);
}

public sealed record EditorCodeFix(string Title, string DiagnosticId);
public sealed record EditorCodeFixes(int SessionId, IReadOnlyList<EditorCodeFix> Items);
