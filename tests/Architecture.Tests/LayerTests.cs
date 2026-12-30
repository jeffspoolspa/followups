using System.Reflection;

namespace Architecture.Tests;

/// <summary>Every reference points toward the domain.</summary>
public class LayerTests
{
    private static readonly string[] Layers = ["Domain", "Application", "Infrastructure", "Acl", "Presentation"];

    [Theory]
    [InlineData("Domain", new string[0])]
    [InlineData("Application", new[] { "Domain" })]
    [InlineData("Infrastructure", new[] { "Domain", "Application" })]
    [InlineData("Acl", new[] { "Domain", "Application" })]
    public void Each_layer_references_only_what_it_may(string layer, string[] allowed) =>
        Assert.Empty(Assembly.Load(layer).GetReferencedAssemblies().Select(a => a.Name!).Where(Layers.Contains).Except(allowed));

    [Fact]
    public void The_domain_uses_nothing_but_the_language() =>
        Assert.All(Assembly.Load("Domain").GetReferencedAssemblies(), a => Assert.StartsWith("System.", a.Name));
}
