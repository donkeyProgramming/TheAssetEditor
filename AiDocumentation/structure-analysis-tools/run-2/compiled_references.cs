#:package Mono.Cecil@0.11.6
#:property PublishAot=false
#:property ImplicitUsings=enable
#:property Nullable=disable
// Cross-checks the text-based graphs against the compiled assemblies. Build AssetEditor.sln in Debug first, then:
//
//     dotnet run AiDocumentation/structure-analysis-tools/run-2/compiled_references.cs -- <repo folder> <output file>
//
// The report lists leads, not findings. It can't see types reached only by reflection or XAML, or enum values and
// constants, which the compiler copies into the code that uses them.
using System.Text.RegularExpressions;
using Mono.Cecil;

var repo = args[0];
var output = args[1];
string[] sharedLibraries = ["Shared.Core", "Shared.Ui", "Shared.GameFormats", "GameWorld.Core", "Editors.Shared.Core", "Editors.Audio", "Shared.EmbeddedResources", "Shared.ByteParsing"];

bool IsBuildOutput(string path) => path.Contains("\\obj\\") || path.Contains("\\bin\\") || path.Contains("_scratch");
var projects = Directory.GetFiles(repo, "*.csproj", SearchOption.AllDirectories)
    .Where(x => !IsBuildOutput(x))
    .ToDictionary(x => Path.GetFileNameWithoutExtension(x));

var modules = new Dictionary<string, ModuleDefinition>();
foreach (var (name, path) in projects)
{
    var folder = Path.Combine(Path.GetDirectoryName(path), "obj", "Debug");
    var dll = Directory.Exists(folder)
        ? Directory.GetFiles(folder, name + ".dll", SearchOption.AllDirectories).FirstOrDefault(x => !x.Contains("\\ref"))
        : null;
    if (dll == null)
        Console.WriteLine($"Not built, left out: {name}");
    else
        modules[name] = ModuleDefinition.ReadModule(dll);
}

// Which type uses which, nested types counted as their outermost one
var uses = new HashSet<(string FromAssembly, string FromType, string ToAssembly, string ToType)>();
foreach (var (name, module) in modules)
{
    foreach (var type in module.GetTypes())
    {
        var from = Outermost(type).FullName;
        void Use(TypeReference reference)
        {
            if (reference is GenericInstanceType generic)
                foreach (var argument in generic.GenericArguments)
                    Use(argument);
            while (reference is TypeSpecification specification)
                reference = specification.ElementType;
            if (reference is null or GenericParameter)
                return;
            var target = Outermost(reference);
            var assembly = target.Scope is AssemblyNameReference other ? other.Name : name;
            if (modules.ContainsKey(assembly) && (assembly != name || target.FullName != from))
                uses.Add((name, from, assembly, target.FullName));
        }
        void UseAttributes(ICustomAttributeProvider provider)
        {
            foreach (var attribute in provider.CustomAttributes)
                Use(attribute.AttributeType);
        }

        Use(type.BaseType);
        UseAttributes(type);
        foreach (var x in type.Interfaces) Use(x.InterfaceType);
        foreach (var x in type.Fields) { Use(x.FieldType); UseAttributes(x); }
        foreach (var x in type.Properties) UseAttributes(x);
        foreach (var method in type.Methods)
        {
            Use(method.ReturnType);
            UseAttributes(method);
            foreach (var x in method.Parameters) Use(x.ParameterType);
            foreach (var x in method.GenericParameters.SelectMany(x => x.Constraints)) Use(x.ConstraintType);
            if (!method.HasBody)
                continue;
            foreach (var x in method.Body.Variables) Use(x.VariableType);
            foreach (var x in method.Body.ExceptionHandlers) Use(x.CatchType);
            foreach (var operand in method.Body.Instructions.Select(x => x.Operand))
            {
                if (operand is TypeReference typeOperand)
                    Use(typeOperand);
                else if (operand is FieldReference field)
                {
                    Use(field.DeclaringType);
                    Use(field.FieldType);
                }
                else if (operand is MethodReference called)
                {
                    Use(called.DeclaringType);
                    Use(called.ReturnType);
                    foreach (var x in called.Parameters) Use(x.ParameterType);
                    if (called is GenericInstanceMethod generic)
                        foreach (var x in generic.GenericArguments) Use(x);
                }
            }
        }
    }
}

var xaml = string.Join("\n", Directory.GetFiles(repo, "*.xaml", SearchOption.AllDirectories).Where(x => !IsBuildOutput(x)).Select(File.ReadAllText));
using var writer = new StreamWriter(output);

writer.WriteLine("## Project references with no type used (xaml: the project's XAML names the assembly)");
foreach (var name in modules.Keys.Order())
{
    foreach (Match match in Regex.Matches(File.ReadAllText(projects[name]), "<ProjectReference\\s+Include=\"([^\"@]+)\""))
    {
        var target = Path.GetFileNameWithoutExtension(match.Groups[1].Value.Replace('\\', '/'));
        if (uses.Any(x => x.FromAssembly == name && x.ToAssembly == target))
            continue;
        var inXaml = Directory.GetFiles(Path.GetDirectoryName(projects[name]), "*.xaml", SearchOption.AllDirectories)
            .Any(x => File.ReadAllText(x).Contains("assembly=" + target));
        writer.WriteLine($"{name} -> {target}  xaml={inXaml}");
    }
}

writer.WriteLine("\n## Types used across assemblies");
foreach (var edge in uses.Where(x => x.FromAssembly != x.ToAssembly && !IsTest(x.FromAssembly)).GroupBy(x => (x.FromAssembly, x.ToAssembly)).OrderBy(x => x.Key))
{
    var types = edge.Select(x => x.ToType).Distinct().ToList();
    writer.WriteLine($"{edge.Key.FromAssembly} -> {edge.Key.ToAssembly}: {types.Count}  {(types.Count <= 8 ? string.Join(", ", types.Select(x => x.Split('.')[^1])) : "")}");
}

var usersOf = uses.Where(x => !IsTest(x.FromAssembly)).ToLookup(x => (x.ToAssembly, x.ToType));
writer.WriteLine("\n## Types no production code uses");
foreach (var (name, module) in modules.Where(x => !IsTest(x.Key)).OrderBy(x => x.Key))
{
    foreach (var type in module.Types.Where(x => !x.FullName.Contains('<') && !x.FullName.StartsWith("XamlGeneratedNamespace") && !usersOf[(name, x.FullName)].Any()))
    {
        var simpleName = type.Name.Split('`')[0];
        writer.WriteLine($"{name} | {type.FullName} | xaml={Regex.IsMatch(xaml, $"\\b{Regex.Escape(simpleName)}\\b")}");
    }
}

writer.WriteLine("\n## Shared types only one other assembly uses (inside: types of their own assembly that use them)");
foreach (var name in sharedLibraries.Where(modules.ContainsKey))
{
    foreach (var type in modules[name].Types)
    {
        var users = usersOf[(name, type.FullName)].ToList();
        var others = users.Select(x => x.FromAssembly).Where(x => x != name).Distinct().ToList();
        if (others.Count == 1)
            writer.WriteLine($"{name} | {type.FullName} | only {others[0]} | inside={users.Count(x => x.FromAssembly == name)}");
    }
}
Console.WriteLine($"{modules.Count} assemblies read, report in {output}");

static bool IsTest(string name) => name.StartsWith("Test.") || name.EndsWith("Test");

static TypeReference Outermost(TypeReference type)
{
    while (type.DeclaringType != null)
        type = type.DeclaringType;
    return type;
}
