extern alias EntitySystemSubscriptionsGenerator;

using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;
using Generator = EntitySystemSubscriptionsGenerator::Robust.Shared.EntitySystemSubscriptionsGenerator.EntitySystemSubscriptionGenerator;

namespace Robust.Analyzers.Tests;

[TestFixture]
public sealed class EntitySystemSubscriptionOrderTest
{
    [TestCase(false)]
    [TestCase(true)]
    public void SystemsUseOrdinalOrderWithoutReorderingHandlers(bool reverse)
    {
        const string definitions = """
            namespace Robust.Shared.Analyzers
            {
                public sealed class SubscribeLocalEventAttribute : System.Attribute
                {
                    public SubscribeLocalEventAttribute(System.Type[] before = null, System.Type[] after = null) { }
                }
            }
            namespace Robust.Shared.GameObjects
            {
                public abstract class EntitySystem
                {
                    public virtual void AutoSubscriptions() { }
                    protected void SubscribeLocalEvent<T>(System.Action<T> handler, System.Type[] before, System.Type[] after) { }
                }
            }
            namespace JetBrains.Annotations
            {
                public sealed class MustCallBaseAttribute : System.Attribute { }
            }
            public sealed class FirstEvent { }
            public sealed class SecondEvent { }
            """;
        var names = Enumerable.Range(0, 24).Select(i => $"System{i}").ToArray();
        var trees = (reverse ? names.Reverse() : names).Select(name => CSharpSyntaxTree.ParseText($$"""
            using Robust.Shared.Analyzers;
            namespace Example;
            public sealed partial class {{name}} : Robust.Shared.GameObjects.EntitySystem
            {
                [SubscribeLocalEvent] private void Zulu(FirstEvent ev) { }
                [SubscribeLocalEvent] private void Alpha(SecondEvent ev) { }
            }
            """, path: name + ".cs"));
        var compilation = CSharpCompilation.Create("OrderTest",
            trees.Append(CSharpSyntaxTree.ParseText(definitions, path: "Definitions.cs")),
            new[] { MetadataReference.CreateFromFile(typeof(object).Assembly.Location) },
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new Generator());
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics);
        Assert.That(diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty);
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty);
        var sources = driver.GetRunResult().Results.Single().GeneratedSources;
        var expected = names.OrderBy(name => name, StringComparer.Ordinal).Select(name => $"Example.{name}.g.cs");
        Assert.That(sources.Select(source => source.HintName), Is.EqualTo(expected));
        foreach (var source in sources)
        {
            var text = source.SourceText.ToString();
            var first = text.IndexOf("(Zulu,", StringComparison.Ordinal);
            Assert.That(first, Is.GreaterThanOrEqualTo(0));
            Assert.That(text.IndexOf("(Alpha,", StringComparison.Ordinal), Is.GreaterThan(first));
        }
    }
}
