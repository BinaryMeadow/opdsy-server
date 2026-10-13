using System.Reflection;
using System.Xml.Linq;

namespace Opdsy.Server.Architecture.Tests;

public sealed class ModuleBoundaryTests
{
    private static readonly Dictionary<string, string[]> AllowedReferences = new()
    {
        ["Opdsy.Server.Data"] = [],
        ["Opdsy.Server.Metadata"] = [],
        ["Opdsy.Server.Library"] = ["Opdsy.Server.Data", "Opdsy.Server.Metadata"],
        ["Opdsy.Server.Opds"] = ["Opdsy.Server.Data"],
        ["Opdsy.Server.Auth"] = ["Opdsy.Server.Data"],
        ["Opdsy.Server.Admin"] = ["Opdsy.Server.Data", "Opdsy.Server.Metadata", "Opdsy.Server.Library", "Opdsy.Server.Auth"],
    };

    public static TheoryData<string> Modules => [.. AllowedReferences.Keys];

    [Theory]
    [MemberData(nameof(Modules))]
    public void Module_project_references_are_declared(string module)
    {
        var references = ProjectReferences(module);

        Assert.Empty(references.Except(AllowedReferences[module]));
    }

    [Theory]
    [MemberData(nameof(Modules))]
    public void Module_assembly_does_not_reference_host_or_undeclared_modules(string module)
    {
        var referenced = Assembly.Load(module).GetReferencedAssemblies()
            .Select(a => a.Name ?? "")
            .Where(n => n.StartsWith("Opdsy.", StringComparison.Ordinal));

        Assert.Empty(referenced.Except(AllowedReferences[module]));
    }

    [Fact]
    public void Every_source_project_is_covered_by_the_rules()
    {
        var projects = Directory.GetDirectories(Path.Combine(RepositoryRoot(), "src"))
            .Select(Path.GetFileName)
            .Where(n => n != "Opdsy.Server.Host");

        Assert.Equal(AllowedReferences.Keys.Order(), projects.Order());
    }

    private static IEnumerable<string> ProjectReferences(string module)
    {
        var project = XDocument.Load(Path.Combine(RepositoryRoot(), "src", module, $"{module}.csproj"));
        return project.Descendants("ProjectReference")
            .Select(r => Path.GetFileNameWithoutExtension(r.Attribute("Include")!.Value.Replace('\\', '/')));
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Opdsy.Server.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
