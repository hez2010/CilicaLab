using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Host;
using Microsoft.CodeAnalysis.Text;

namespace CilicaLab.Compiler;

internal sealed class SnippetWorkspace : Workspace
{
    private readonly DocumentId _documentId;

    public SnippetWorkspace(HostServices host, FrameworkReferences references) : base(host, "CilicaLab")
    {
        var projectId = ProjectId.CreateNewId();
        _documentId = DocumentId.CreateNewId(projectId);
        var document = DocumentInfo.Create(_documentId, "Snippet.cs", filePath: "Snippet.cs",
            loader: TextLoader.From(TextAndVersion.Create(SourceText.From(""), VersionStamp.Create())));
        OnProjectAdded(ProjectInfo.Create(projectId, VersionStamp.Create(), "CilicaLab.Snippet", "CilicaLab.Snippet", LanguageNames.CSharp,
            parseOptions: SnippetCompilation.ParseOptions,
            compilationOptions: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary),
            metadataReferences: references.Metadata, documents: [document]));
    }

    public Document Document => CurrentSolution.GetDocument(_documentId)!;

    public override bool CanApplyChange(ApplyChangesKind feature) => feature == ApplyChangesKind.ChangeDocument;
}
