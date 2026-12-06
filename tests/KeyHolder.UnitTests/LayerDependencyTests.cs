using System.Reflection;

namespace KeyHolder.UnitTests;

public sealed class LayerDependencyTests
{
    private static readonly string[] OuterLayerNames =
    [
        "KeyHolder.Desktop",
        "KeyHolder.Infrastructure",
    ];

    [Fact]
    public void DomainDoesNotReferenceOuterLayers()
    {
        AssertDoesNotReference(
            typeof(Domain.AssemblyMarker).Assembly,
            OuterLayerNames.Append("KeyHolder.Cryptography"));
    }

    [Fact]
    public void DomainDoesNotReferenceStorageOrKeyDerivationLibraries()
    {
        AssertDoesNotReference(
            typeof(Domain.AssemblyMarker).Assembly,
            ["Microsoft.Data.Sqlite", "Konscious.Security.Cryptography.Argon2"]);
    }

    [Fact]
    public void CryptographyDoesNotReferenceStorage()
    {
        AssertDoesNotReference(
            typeof(Cryptography.AssemblyMarker).Assembly,
            ["Microsoft.Data.Sqlite"]);
    }

    [Fact]
    public void CryptographyDoesNotReferenceOuterLayers()
    {
        AssertDoesNotReference(
            typeof(Cryptography.AssemblyMarker).Assembly,
            OuterLayerNames.Append("KeyHolder.Domain"));
    }

    [Fact]
    public void InfrastructureDoesNotReferenceDesktop()
    {
        AssertDoesNotReference(
            typeof(Infrastructure.AssemblyMarker).Assembly,
            ["KeyHolder.Desktop"]);
    }

    private static void AssertDoesNotReference(
        Assembly assembly,
        IEnumerable<string> forbiddenAssemblyNames)
    {
        var references = assembly
            .GetReferencedAssemblies()
            .Select(reference => reference.Name);

        Assert.Empty(references.Intersect(forbiddenAssemblyNames, StringComparer.Ordinal));
    }
}
