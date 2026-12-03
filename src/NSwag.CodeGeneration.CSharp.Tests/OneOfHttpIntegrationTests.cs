//-----------------------------------------------------------------------
// <copyright file="OneOfHttpIntegrationTests.cs" company="NSwag">
//     Copyright (c) Rico Suter. All rights reserved.
// </copyright>
// <license>https://github.com/RicoSuter/NSwag/blob/master/LICENSE.md</license>
//-----------------------------------------------------------------------

using System.Reflection;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NJsonSchema;
using NJsonSchema.CodeGeneration.CSharp;
using NSwag.CodeGeneration.OperationNameGenerators;

namespace NSwag.CodeGeneration.CSharp.Tests;

public class OneOfHttpIntegrationTests
{
    private const string Binary = """{ "type": "string", "format": "binary" }""";

    [Fact]
    public async Task Generated_interface_round_trips_discriminated_unions_over_http()
    {
        var fixture = Path.Combine(AppContext.BaseDirectory, "TestData", "OneOfHttp");
        var document = await OpenApiDocument.FromJsonAsync(
            await File.ReadAllTextAsync(Path.Combine(fixture, "skywatch.openapi.json")), "", SchemaType.OpenApi3);
        // The Web SDK copies .config fixtures to the test output without a project-file change.
        var harness = XElement.Parse(await File.ReadAllTextAsync(Path.Combine(fixture, "SkywatchHttpSmoke.cs.config"))).Value;
        var parseOptions = new CSharpParseOptions(LanguageVersion.CSharp11);
        var harnessTree = CSharpSyntaxTree.ParseText(harness, parseOptions, "SkywatchHttpSmoke.cs");
        var settings = CreateSettings();
        var generator = new CSharpClientGenerator(document, settings);
        var sources = new[]
        {
            CSharpSyntaxTree.ParseText(generator.GenerateFile(), parseOptions, "SkywatchClient.g.cs"),
            harnessTree
        };

        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"))
            .Split(Path.PathSeparator)
            .Append(typeof(Newtonsoft.Json.JsonConvert).Assembly.Location)
            .Distinct(StringComparer.Ordinal)
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create(
            "SkywatchHttpSmoke",
            sources,
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        using var assemblyStream = new MemoryStream();
        var emit = compilation.Emit(assemblyStream);
        Assert.True(emit.Success, string.Join(Environment.NewLine, emit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));

        var assembly = Assembly.Load(assemblyStream.ToArray());
        var contractsNamespace = settings.CSharpGeneratorSettings.Namespace;
        Assert.NotNull(assembly.GetType(contractsNamespace + ".ISkywatchClient"));
        Assert.NotNull(assembly.GetType(contractsNamespace + ".StationNotice"));
        Assert.NotNull(assembly.GetType(contractsNamespace + ".Observation"));

        var entryPoint = assembly.GetType("SkywatchHttpSmoke", throwOnError: true).GetMethod("Main");
        await (Task)entryPoint.Invoke(null, null);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Mixed_binary_and_object_response_reports_unsupported_oneOf_in_either_order(bool binaryFirst)
    {
        const string report = """{ "type": "object", "properties": { "headline": { "type": "string" } } }""";
        await AssertUnsupportedBinaryOneOf(binaryFirst, report, "object DTO");
    }

    private static async Task AssertUnsupportedBinaryOneOf(bool binaryFirst, string otherAlternative, string reason)
    {
        var alternatives = binaryFirst ? $"{Binary}, {otherAlternative}" : $"{otherAlternative}, {Binary}";
        // Keep the union inline in a JSON response so it reaches the HTTP generator's response
        // type selection, instead of being rejected earlier during component registration.
        var document = await OpenApiDocument.FromJsonAsync($$"""
            {
              "openapi": "3.0.3",
              "info": { "title": "Fictional Skywatch Archive", "version": "1.0.0" },
              "paths": {
                "/archive": {
                  "get": {
                    "operationId": "ReadArchive",
                    "responses": {
                      "200": {
                        "description": "An archive entry",
                        "content": {
                          "application/json": { "schema": { "oneOf": [{{alternatives}}] } }
                        }
                      }
                    }
                  }
                }
              }
            }
            """, "", SchemaType.OpenApi3);

        var exception = Assert.Throws<InvalidOperationException>(() =>
            new CSharpClientGenerator(document, CreateSettings()).GenerateFile());
        var diagnostic = exception.GetBaseException().Message;
        Assert.Contains("Unsupported C# oneOf", diagnostic, StringComparison.Ordinal);
        Assert.Contains(reason, diagnostic, StringComparison.Ordinal);
        Assert.Contains("Legacy", diagnostic, StringComparison.Ordinal);
    }

    private static CSharpClientGeneratorSettings CreateSettings()
    {
        // Keep in sync with the CLI arguments in SkywatchHttpSmoke.cs.config.
        var settings = new CSharpClientGeneratorSettings
        {
            ClassName = "SkywatchClient",
            GenerateClientInterfaces = true,
            UseBaseUrl = false,
            OperationNameGenerator = new SingleClientFromOperationIdOperationNameGenerator()
        };
        settings.CSharpGeneratorSettings.Namespace = "Skywatch";
        settings.CSharpGeneratorSettings.JsonLibrary = CSharpJsonLibrary.NewtonsoftJson;
        settings.CSharpGeneratorSettings.OneOfResolutionMode = CSharpOneOfResolutionMode.Polymorphic;
        settings.CSharpGeneratorSettings.UseRequiredKeyword = true;
        return settings;
    }
}
