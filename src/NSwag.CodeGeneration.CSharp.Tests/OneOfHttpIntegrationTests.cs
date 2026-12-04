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
using Microsoft.CodeAnalysis.CSharp.Syntax;
using NJsonSchema;
using NJsonSchema.CodeGeneration.CSharp;
using NSwag.CodeGeneration.OperationNameGenerators;

namespace NSwag.CodeGeneration.CSharp.Tests;

public class OneOfHttpIntegrationTests
{
    private const string ContractsNamespace = "Skywatch.Contracts";
    private const string Binary = """{ "type": "string", "format": "binary" }""";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Generated_interface_round_trips_discriminated_unions_over_http(bool splitOutput)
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
        var sources = new List<SyntaxTree>();
        if (splitOutput)
        {
            // Match the CLI's split generation order and namespace setup, reusing its generator.
            var implementationNamespace = settings.CSharpGeneratorSettings.Namespace;
            settings.CSharpGeneratorSettings.Namespace = ContractsNamespace;
            sources.Add(CSharpSyntaxTree.ParseText(generator.GenerateFile(ClientGeneratorOutputType.Contracts),
                parseOptions, "SkywatchContracts.g.cs"));

            settings.CSharpGeneratorSettings.Namespace = implementationNamespace;
            settings.AdditionalNamespaceUsages = [ContractsNamespace];
            sources.Add(CSharpSyntaxTree.ParseText(generator.GenerateFile(ClientGeneratorOutputType.Implementation),
                parseOptions, "SkywatchClient.g.cs"));

            // Scope the import to the harness so the implementation must emit its own import.
            var harnessRoot = (CompilationUnitSyntax)await harnessTree.GetRootAsync();
            harnessTree = harnessTree.WithRootAndOptions(
                harnessRoot.AddUsings(SyntaxFactory.UsingDirective(SyntaxFactory.ParseName(ContractsNamespace))), parseOptions);
        }
        else
        {
            sources.Add(CSharpSyntaxTree.ParseText(generator.GenerateFile(), parseOptions, "SkywatchClient.g.cs"));
        }
        sources.Add(harnessTree);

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
        var contractsNamespace = splitOutput ? ContractsNamespace : settings.CSharpGeneratorSettings.Namespace;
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

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Nullable_binary_only_response_reports_unsupported_oneOf_in_either_order(bool binaryFirst)
    {
        const string nullOnly = """{ "enum": [null] }""";
        await AssertUnsupportedBinaryOneOf(binaryFirst, nullOnly, "binary response schemas cannot be modeled through oneOf");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Shared_inheritance_base_keeps_ordinary_shapes_and_wraps_oneOf_request_and_response(bool suppliedResolver)
    {
        var document = await OpenApiDocument.FromJsonAsync("""
            {
              "openapi": "3.0.3",
              "info": { "title": "Shared shape API", "version": "1.0.0" },
              "paths": {
                "/shape": {
                  "get": {
                    "operationId": "GetShape",
                    "responses": {
                      "200": {
                        "description": "A plain shape",
                        "content": { "application/json": { "schema": { "$ref": "#/components/schemas/Shape" } } }
                      }
                    }
                  }
                },
                "/choice": {
                  "post": {
                    "operationId": "SendChoice",
                    "requestBody": {
                      "required": true,
                      "content": { "application/json": { "schema": { "$ref": "#/components/schemas/ShapeAlias" } } }
                    },
                    "responses": {
                      "200": {
                        "description": "One of the mapped shapes",
                        "content": { "application/json": { "schema": { "$ref": "#/components/schemas/ShapeAlias" } } }
                      }
                    }
                  }
                },
                "/envelope": {
                  "get": {
                    "operationId": "GetEnvelope",
                    "responses": {
                      "200": {
                        "description": "An ordinary shape property",
                        "content": { "application/json": { "schema": { "$ref": "#/components/schemas/Envelope" } } }
                      }
                    }
                  }
                }
              },
              "components": {
                "schemas": {
                  "ShapeAlias": { "oneOf": [{ "$ref": "#/components/schemas/ShapeChoice" }] },
                  "ShapeChoice": {
                    "oneOf": [
                      { "$ref": "#/components/schemas/Circle" },
                      { "$ref": "#/components/schemas/Square" }
                    ]
                  },
                  "Shape": {
                    "type": "object",
                    "required": ["kind", "name"],
                    "properties": {
                      "kind": { "type": "string" },
                      "name": { "type": "string" }
                    },
                    "discriminator": {
                      "propertyName": "kind",
                      "mapping": {
                        "circle-v1": "#/components/schemas/Circle",
                        "square-v1": "#/components/schemas/Square"
                      }
                    }
                  },
                  "Circle": {
                    "allOf": [
                      { "$ref": "#/components/schemas/Shape" },
                      {
                        "type": "object",
                        "required": ["radius"],
                        "properties": { "radius": { "type": "number", "format": "double" } }
                      }
                    ]
                  },
                  "Square": {
                    "allOf": [
                      { "$ref": "#/components/schemas/Shape" },
                      {
                        "type": "object",
                        "required": ["side"],
                        "properties": { "side": { "type": "number", "format": "double" } }
                      }
                    ]
                  },
                  "Envelope": {
                    "type": "object",
                    "properties": {
                      "shape": { "$ref": "#/components/schemas/Shape" },
                      "choice": { "$ref": "#/components/schemas/ShapeChoice" }
                    }
                  }
                }
              }
            }
            """, "", SchemaType.OpenApi3);

        var settings = CreateSettings();
        CSharpClientGenerator generator;
        if (suppliedResolver)
        {
            var resolver = new CSharpTypeResolver(settings.CSharpGeneratorSettings);
            // Register the alias before its owning component is known to this resolver.
            resolver.RegisterSchemaDefinitions(document.Definitions.Where(pair => pair.Key != "ShapeChoice")
                .ToDictionary(pair => pair.Key, pair => pair.Value));
            // The only ordinary use of Shape now belongs to a DTO registered on the supplied resolver.
            document.Paths.Remove("/shape");
            document.Paths.Remove("/envelope");
            document.Definitions.Remove("Envelope");
            generator = new CSharpClientGenerator(document, settings, resolver);
        }
        else
        {
            generator = new CSharpClientGenerator(document, settings);
        }
        var generatedCode = generator.GenerateFile();
        if (!suppliedResolver)
        {
            Assert.Contains("Task<Shape> GetShapeAsync(", generatedCode, StringComparison.Ordinal);
        }
        Assert.Contains("Task<ShapeChoice> SendChoiceAsync(ShapeChoice body", generatedCode, StringComparison.Ordinal);
        Assert.Contains("public static implicit operator ShapeChoice(Circle value)", generatedCode, StringComparison.Ordinal);
        Assert.Contains("public bool TryGet(out Circle value)", generatedCode, StringComparison.Ordinal);

        var compilation = CSharpCompilation.Create(
            "SharedInheritanceOneOfClient",
            [CSharpSyntaxTree.ParseText(generatedCode, new CSharpParseOptions(LanguageVersion.CSharp11), "SharedInheritanceClient.g.cs")],
            ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"))
                .Split(Path.PathSeparator)
                .Append(typeof(Newtonsoft.Json.JsonConvert).Assembly.Location)
                .Distinct(StringComparer.Ordinal)
                .Select(path => MetadataReference.CreateFromFile(path)),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        using var assemblyStream = new MemoryStream();
        var emit = compilation.Emit(assemblyStream);
        Assert.True(emit.Success, string.Join(Environment.NewLine, emit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));

        var assembly = Assembly.Load(assemblyStream.ToArray());
        Type GeneratedType(string name) => assembly.GetType("Skywatch." + name, throwOnError: true);

        var shapeType = GeneratedType("Shape");
        var choiceType = GeneratedType("ShapeChoice");
        var envelopeType = GeneratedType("Envelope");
        var clientType = GeneratedType("SkywatchClient");

        var send = clientType.GetMethod("SendChoiceAsync", [choiceType]);
        Assert.NotNull(send);
        Assert.Equal(choiceType, send.ReturnType.GetGenericArguments()[0]);
        if (!suppliedResolver)
        {
            Assert.Equal(shapeType, clientType.GetMethod("GetShapeAsync", Type.EmptyTypes).ReturnType.GetGenericArguments()[0]);
            Assert.Equal(envelopeType, clientType.GetMethod("GetEnvelopeAsync", Type.EmptyTypes).ReturnType.GetGenericArguments()[0]);
        }

        var shapeProperty = envelopeType.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Single(property => property.GetCustomAttribute<Newtonsoft.Json.JsonPropertyAttribute>()?.PropertyName == "shape");
        var choiceProperty = envelopeType.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Single(property => property.GetCustomAttribute<Newtonsoft.Json.JsonPropertyAttribute>()?.PropertyName == "choice");
        Assert.Equal(shapeType, shapeProperty.PropertyType);
        Assert.Equal(choiceType, choiceProperty.PropertyType);

        var circleType = GeneratedType("Circle");
        var circle = Activator.CreateInstance(circleType);
        SetJsonProperty(circle, "name", "round");
        SetJsonProperty(circle, "radius", 12.5d);
        var implicitConversion = choiceType.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(method => method.Name == "op_Implicit" && method.GetParameters().Length == 1 &&
                method.GetParameters()[0].ParameterType == circleType);
        var choice = implicitConversion.Invoke(null, [circle]);

        var ordinaryJson = Newtonsoft.Json.JsonConvert.SerializeObject(circle);
        Assert.Equal("circle-v1", (string)Newtonsoft.Json.Linq.JObject.Parse(ordinaryJson)["kind"]);
        Assert.IsType(circleType, Newtonsoft.Json.JsonConvert.DeserializeObject(ordinaryJson, shapeType));

        var json = Newtonsoft.Json.JsonConvert.SerializeObject(choice, Newtonsoft.Json.Formatting.None);
        Assert.Equal("circle-v1", (string)Newtonsoft.Json.Linq.JObject.Parse(json)["kind"]);
        var roundTrippedChoice = Newtonsoft.Json.JsonConvert.DeserializeObject(json, choiceType);
        var tryGetCircle = choiceType.GetMethod("TryGet", [circleType.MakeByRefType()]);
        var circleResult = new object[] { null };
        Assert.True((bool)tryGetCircle.Invoke(roundTrippedChoice, circleResult));
        Assert.Equal(circleType, circleResult[0].GetType());
        Assert.Equal("round", GetJsonProperty(circleResult[0], "name"));
        Assert.Equal(12.5d, GetJsonProperty(circleResult[0], "radius"));

        using var handler = new ShapeChoiceHandler();
        using var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://shapes.example/") };
        var client = Activator.CreateInstance(clientType, httpClient);
        var call = (Task)send.Invoke(client, [choice]);
        await call;
        var response = call.GetType().GetProperty("Result").GetValue(call);
        var squareType = GeneratedType("Square");
        var squareResult = new object[1];
        Assert.True((bool)choiceType.GetMethod("TryGet", [squareType.MakeByRefType()]).Invoke(response, squareResult));
        Assert.Equal(squareType, squareResult[0].GetType());
        Assert.Equal("corner", GetJsonProperty(squareResult[0], "name"));
        Assert.Equal(8d, GetJsonProperty(squareResult[0], "side"));
        Assert.True(handler.RequestObserved);
    }

    private sealed class ShapeChoiceHandler : HttpMessageHandler
    {
        public bool RequestObserved { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("/choice", request.RequestUri.AbsolutePath);
            var json = await request.Content.ReadAsStringAsync(cancellationToken);
            Assert.True(Newtonsoft.Json.Linq.JToken.DeepEquals(
                Newtonsoft.Json.Linq.JObject.Parse("""{"kind":"circle-v1","name":"round","radius":12.5}"""),
                Newtonsoft.Json.Linq.JObject.Parse(json)));
            RequestObserved = true;
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent("""{"kind":"square-v1","name":"corner","side":8}""", System.Text.Encoding.UTF8, "application/json"),
            };
        }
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

    private static void SetJsonProperty(object instance, string jsonName, object value)
    {
        var property = instance.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Single(property => property.GetCustomAttribute<Newtonsoft.Json.JsonPropertyAttribute>()?.PropertyName == jsonName);
        property.SetValue(instance, value);
    }

    private static object GetJsonProperty(object instance, string jsonName)
    {
        var property = instance.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Single(property => property.GetCustomAttribute<Newtonsoft.Json.JsonPropertyAttribute>()?.PropertyName == jsonName);
        return property.GetValue(instance);
    }
}
