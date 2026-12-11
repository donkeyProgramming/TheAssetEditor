#:package Microsoft.CodeAnalysis.Workspaces.MSBuild@5.0.0
#:package Microsoft.CodeAnalysis.CSharp.Workspaces@5.0.0
#:property TargetFramework=net10.0
#:property Nullable=disable
#:property NoWarn=NU1903;NU1902;CA1416
#:property PublishAot=false
#:property JsonSerializerIsReflectionEnabledByDefault=true

// Reads AssetEditor.sln with Roslyn and writes what graphs.py and the analysis need as one JSON file.
// Build the solution first. Usage: dotnet run extract.cs -- <AssetEditor.sln> <output.json>

using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.MSBuild;

var slnPath = Path.GetFullPath(args[0]);
var root = Path.GetDirectoryName(slnPath)!;

using var workspace = MSBuildWorkspace.Create();
var loadProblems = new List<string>();
workspace.RegisterWorkspaceFailedHandler(e => loadProblems.Add(e.Diagnostic.Message));
var solution = await workspace.OpenSolutionAsync(slnPath);

var projectNames = solution.Projects.Select(p => p.AssemblyName).ToHashSet();
var types = new Dictionary<string, TypeInfoRow>();
var edges = new Dictionary<(string, string), EdgeRow>();
var members = new Dictionary<string, MemberRow>();
var memberUses = new Dictionary<string, (int Prod, int Test, int Self)>();
var registrations = new List<object>();
var eventOps = new List<object>();
var locators = new List<object>();
var calls = new List<object>();
var statics = new List<object>();
var catches = new List<object>();
var asyncVoids = new List<object>();
var creations = new List<object>();

static bool IsTest(string project) => project.StartsWith("Test.") || project.EndsWith("Test");
string Rel(string path) => Path.GetRelativePath(root, path).Replace('\\', '/');
string Loc(SyntaxNode n)
{
    var span = n.GetLocation().GetLineSpan();
    return $"{Rel(span.Path)}:{span.StartLinePosition.Line + 1}";
}

var typeFormat = new SymbolDisplayFormat(
    typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces,
    genericsOptions: SymbolDisplayGenericsOptions.None);

string TypeId(INamedTypeSymbol t)
{
    t = t.OriginalDefinition;
    return t.ContainingAssembly?.Name + "|" + t.ToDisplayString(typeFormat) + (t.Arity > 0 ? "`" + t.Arity : "");
}

INamedTypeSymbol Outer(ITypeSymbol t)
{
    while (t is IArrayTypeSymbol a) t = a.ElementType;
    var n = t as INamedTypeSymbol;
    while (n?.ContainingType != null) n = n.ContainingType;
    return n?.OriginalDefinition;
}

bool Ours(ISymbol s) => s?.ContainingAssembly != null && projectNames.Contains(s.ContainingAssembly.Name);
string Show(ITypeSymbol t) => t?.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);

foreach (var project in solution.Projects)
{
    var compilation = await project.GetCompilationAsync();
    var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
    Console.Error.WriteLine($"{project.AssemblyName}: {project.Documents.Count()} files, {errors.Count} errors");
    foreach (var error in errors.Take(3)) Console.Error.WriteLine("   " + error);

    foreach (var tree in compilation.SyntaxTrees)
    {
        var path = tree.FilePath.Replace('\\', '/');
        var generated = path.Contains("/obj/") || path.EndsWith(".g.cs") || !path.StartsWith(root.Replace('\\', '/'));
        if (generated && !path.EndsWith(".g.cs")) continue;
        var model = compilation.GetSemanticModel(tree);
        var rootNode = await tree.GetRootAsync();

        foreach (var node in rootNode.DescendantNodes())
        {
            if (!generated) Declarations(node, model, project.AssemblyName);
            Uses(node, model, project.AssemblyName, generated);
        }
    }
}

void Declarations(SyntaxNode node, SemanticModel model, string project)
{
    if (node is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax)
    {
        var symbol = (INamedTypeSymbol)model.GetDeclaredSymbol(node);
        var id = TypeId(symbol);
        var span = node.GetLocation().GetLineSpan();
        var lines = span.EndLinePosition.Line - span.StartLinePosition.Line + 1;
        if (types.TryGetValue(id, out var existing))
        {
            existing.Lines += lines;
            existing.Files.Add(Loc(node));
        }
        else
        {
            var ctor = symbol.InstanceConstructors.Where(c => !c.IsImplicitlyDeclared).OrderByDescending(c => c.Parameters.Length).FirstOrDefault();
            types[id] = new TypeInfoRow
            {
                Id = id, Project = project, Namespace = symbol.ContainingNamespace.ToDisplayString(), Name = symbol.Name,
                Kind = symbol.TypeKind.ToString() + (symbol.IsStatic ? "/static" : "") + (symbol.IsAbstract && symbol.TypeKind == TypeKind.Class && !symbol.IsStatic ? "/abstract" : ""),
                Access = symbol.DeclaredAccessibility.ToString(), Nested = symbol.ContainingType != null, Lines = lines, Files = [Loc(node)],
                Base = Show(symbol.BaseType), BaseId = symbol.BaseType is { } b && Ours(b) ? TypeId(b) : null,
                Interfaces = symbol.AllInterfaces.Select(Show).ToList(),
                InterfaceIds = symbol.AllInterfaces.Where(Ours).Select(TypeId).ToList(),
                Ctor = ctor?.Parameters.Select(p => Show(p.Type)).ToList() ?? [],
                CtorIds = ctor?.Parameters.Select(p => p.Type is INamedTypeSymbol n ? TypeId(n) : Show(p.Type)).ToList() ?? [],
                PublicMembers = symbol.GetMembers().Count(m => m.DeclaredAccessibility == Accessibility.Public && !m.IsImplicitlyDeclared && m is not IMethodSymbol { AssociatedSymbol: not null }),
            };
        }
    }

    if (node is MemberDeclarationSyntax or VariableDeclaratorSyntax && node is not BaseTypeDeclarationSyntax and not BaseNamespaceDeclarationSyntax)
    {
        var symbol = model.GetDeclaredSymbol(node);
        if (symbol is IMethodSymbol or IPropertySymbol or IFieldSymbol or IEventSymbol && symbol.ContainingType != null)
        {
            var isInterfaceImpl = symbol.ContainingType.AllInterfaces.SelectMany(i => i.GetMembers())
                .Any(m => SymbolEqualityComparer.Default.Equals(symbol.ContainingType.FindImplementationForInterfaceMember(m), symbol));
            var key = MemberId(symbol);
            members.TryAdd(key, new MemberRow
            {
                Id = key, Project = project, Type = symbol.ContainingType.ToDisplayString(typeFormat), Name = symbol.Name,
                Kind = symbol.Kind.ToString() + (symbol is IMethodSymbol { MethodKind: not MethodKind.Ordinary } ms ? "/" + ms.MethodKind : ""),
                Access = symbol.DeclaredAccessibility.ToString(), Override = symbol.IsOverride, Implements = isInterfaceImpl,
                Attributes = symbol.GetAttributes().Select(a => a.AttributeClass?.Name).ToList(), Loc = Loc(node),
                OfInterface = symbol.ContainingType.TypeKind == TypeKind.Interface,
            });

            if (symbol is IFieldSymbol { IsStatic: true, IsConst: false } f)
                statics.Add(new { project, type = f.ContainingType.Name, name = f.Name, fieldType = Show(f.Type), readOnly = f.IsReadOnly, access = f.DeclaredAccessibility.ToString(), loc = Loc(node) });
            if (symbol is IPropertySymbol { IsStatic: true, SetMethod: not null } p)
                statics.Add(new { project, type = p.ContainingType.Name, name = p.Name, fieldType = Show(p.Type), readOnly = false, access = p.DeclaredAccessibility.ToString(), loc = Loc(node) });
            if (symbol is IMethodSymbol { IsAsync: true, ReturnsVoid: true } av)
                asyncVoids.Add(new { project, type = av.ContainingType.Name, name = av.Name, loc = Loc(node) });
        }
    }

    if (node is CatchClauseSyntax c)
        catches.Add(new { project, type = c.Declaration?.Type.ToString(), statements = c.Block.Statements.Count, body = c.Block.ToString(), loc = Loc(node) });
}

string MemberId(ISymbol s)
{
    s = s.OriginalDefinition;
    if (s is IMethodSymbol { ReducedFrom: { } r }) s = r;
    return s.ContainingAssembly?.Name + "|" + s.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat);
}

void Uses(SyntaxNode node, SemanticModel model, string project, bool generated)
{
    var declaring = node.Ancestors().OfType<BaseTypeDeclarationSyntax>().LastOrDefault();
    var from = declaring == null ? null : (INamedTypeSymbol)model.GetDeclaredSymbol(declaring);

    if (node is SimpleNameSyntax or ImplicitObjectCreationExpressionSyntax or ConstructorInitializerSyntax)
    {
        var info = model.GetSymbolInfo(node);
        var symbol = info.Symbol ?? info.CandidateSymbols.FirstOrDefault();
        if (symbol is IAliasSymbol alias) symbol = alias.Target;
        if (symbol != null && Ours(symbol))
        {
            var target = symbol is INamedTypeSymbol t ? Outer(t) : Outer(symbol.ContainingType);
            if (from != null && target != null && !SymbolEqualityComparer.Default.Equals(from.OriginalDefinition, target))
            {
                var key = (TypeId(from), TypeId(target));
                if (!edges.TryGetValue(key, out var edge)) edges[key] = edge = new EdgeRow { First = Loc(node) };
                edge.Count++;
            }
            if (symbol is IMethodSymbol or IPropertySymbol or IFieldSymbol or IEventSymbol)
            {
                var id = MemberId(symbol);
                memberUses.TryGetValue(id, out var uses);
                var self = symbol.ContainingType != null && from != null && SymbolEqualityComparer.Default.Equals(from.OriginalDefinition, Outer(symbol.ContainingType));
                memberUses[id] = IsTest(project) ? (uses.Prod, uses.Test + 1, uses.Self) : (uses.Prod + 1, uses.Test, uses.Self + (self ? 1 : 0));
            }
        }
    }

    if (generated) return;

    if (node is AssignmentExpressionSyntax assign && assign.Kind() is SyntaxKind.AddAssignmentExpression or SyntaxKind.SubtractAssignmentExpression
        && model.GetSymbolInfo(((AssignmentExpressionSyntax)node).Left).Symbol is IEventSymbol ev)
    {
        var a = (AssignmentExpressionSyntax)node;
        eventOps.Add(new
        {
            project, type = from?.Name, op = a.OperatorToken.Text, ev = ev.ContainingType.Name + "." + ev.Name, ours = Ours(ev), isStatic = ev.IsStatic,
            target = a.Left.ToString(), handler = a.Right is LambdaExpressionSyntax or AnonymousMethodExpressionSyntax ? "<lambda>" : a.Right.ToString(), loc = Loc(node)
        });
    }

    if (node is InvocationExpressionSyntax call && model.GetSymbolInfo(call).Symbol is IMethodSymbol method)
    {
        var name = method.Name;
        var container = method.ContainingType?.Name;
        if (name.StartsWith("Add") && container is "ServiceCollectionServiceExtensions" or "ServiceCollectionHostedServiceExtensions" or "ServiceCollectionDescriptorExtensions")
        {
            registrations.Add(new
            {
                project, method = name, generic = method.TypeArguments.Select(t => Show(t)).ToList(),
                ids = method.TypeArguments.Select(t => t is INamedTypeSymbol n ? TypeId(n) : Show(t)).ToList(),
                args = call.ArgumentList.Arguments.Select(x => x.ToString()).ToList(), loc = Loc(node)
            });
        }
        else if (container is "ServiceProviderServiceExtensions" or "ActivatorUtilities" || name is "GetService" && container == "IServiceProvider")
            locators.Add(new { project, type = from?.Name, call = name, arg = method.TypeArguments.Length > 0 ? Show(method.TypeArguments[0]) : call.ArgumentList.ToString(), loc = Loc(node) });
        else if (Ours(method) && (container is "IEventHub" or "IScopeRepository" or "IUiCommandFactory" or "IAbstractFormFactory`1" or "IEditorManager" or "IPackFileService" or "IPackFileSaveService" or "IFileSaveService"
                     || name is "Register" or "UnRegister" or "Publish" or "PublishGlobalEvent")
                 || container is "MessageBox" or "Dispatcher" or "GC" or "Thread" or "Process" && !Ours(method)
                 || container is "Task" && name is "Run" || name is "Wait" or "GetAwaiter" or "GetResult" && container is "Task" or "TaskAwaiter")
            calls.Add(new { project, type = from?.Name, target = container + "." + name, generic = method.TypeArguments.Select(Show).ToList(), loc = Loc(node) });
    }

    if (node is BaseObjectCreationExpressionSyntax create && model.GetTypeInfo(create).Type is INamedTypeSymbol made && Ours(made) && from != null)
        creations.Add(new { project, type = from.Name, made = TypeId(made), loc = Loc(node) });
}

var output = new
{
    commit = "", loadProblems,
    projects = solution.Projects.Select(p => new
    {
        name = p.AssemblyName, path = Rel(p.FilePath), test = IsTest(p.AssemblyName),
        references = p.ProjectReferences.Select(r => solution.GetProject(r.ProjectId)?.AssemblyName).Where(n => n != null).ToList()
    }).ToList(),
    types = types.Values, edges = edges.Select(e => new { from = e.Key.Item1, to = e.Key.Item2, count = e.Value.Count, first = e.Value.First }),
    members = members.Values.Select(m =>
    {
        memberUses.TryGetValue(m.Id, out var u);
        return new { m.Id, m.Project, m.Type, m.Name, m.Kind, m.Access, m.Override, m.Implements, m.OfInterface, m.Attributes, m.Loc, prod = u.Prod, test = u.Test, self = u.Self };
    }),
    registrations, eventOps, locators, calls, statics, catches, asyncVoids, creations
};
File.WriteAllText(args[1], JsonSerializer.Serialize(output, new JsonSerializerOptions { WriteIndented = false }));
Console.Error.WriteLine($"{types.Count} types, {edges.Count} edges, {members.Count} members, {loadProblems.Count} load problems");
foreach (var problem in loadProblems.Distinct().Take(10)) Console.Error.WriteLine("load: " + problem);

class TypeInfoRow
{
    public string Id { get; set; }
    public string Project { get; set; }
    public string Namespace { get; set; }
    public string Name { get; set; }
    public string Kind { get; set; }
    public string Access { get; set; }
    public bool Nested { get; set; }
    public int Lines { get; set; }
    public List<string> Files { get; set; }
    public string Base { get; set; }
    public string BaseId { get; set; }
    public List<string> Interfaces { get; set; }
    public List<string> InterfaceIds { get; set; }
    public List<string> Ctor { get; set; }
    public List<string> CtorIds { get; set; }
    public int PublicMembers { get; set; }
}

class EdgeRow
{
    public int Count { get; set; }
    public string First { get; set; }
}

class MemberRow
{
    public string Id { get; set; }
    public string Project { get; set; }
    public string Type { get; set; }
    public string Name { get; set; }
    public string Kind { get; set; }
    public string Access { get; set; }
    public bool Override { get; set; }
    public bool Implements { get; set; }
    public bool OfInterface { get; set; }
    public List<string> Attributes { get; set; }
    public string Loc { get; set; }
}
