//-----------------------------------------------------------------------
// <copyright file="NullablePolymorphicBodyTests.cs" company="NSwag">
//     Copyright (c) Rico Suter. All rights reserved.
// </copyright>
// <license>https://github.com/RicoSuter/NSwag/blob/master/LICENSE.md</license>
//-----------------------------------------------------------------------

using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NJsonSchema;
using NJsonSchema.CodeGeneration.CSharp;
using NSwag.CodeGeneration.OperationNameGenerators;

namespace NSwag.CodeGeneration.CSharp.Tests;

public class NullablePolymorphicBodyTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task Required_JSON_body_and_response_use_union_nullability(bool array, bool exclusive)
    {
        const string unionReference = """{ "$ref": "#/components/schemas/ActionChoice" }""";
        var body = array ? $$"""{ "type": "array", "nullable": true, "items": {{unionReference}} }""" : unionReference;
        var composition = exclusive ? "oneOf" : "anyOf";
        var brightensNull = exclusive ? "true" : "false";
        var document = await OpenApiDocument.FromJsonAsync($$"""
            {
              "openapi": "3.0.3",
              "info": { "title": "Fictional stage controls", "version": "1" },
              "paths": { "/stage/actions": { "post": {
                "operationId": "SendAction",
                "requestBody": { "required": true, "content": { "application/json": { "schema": {{body}} } } },
                "responses": { "200": { "description": "Returned action", "content": { "application/json": { "schema": {{body}} } } } }
              } } },
              "components": { "schemas": {
                "ActionChoice": {
                  "{{composition}}": [{ "$ref": "#/components/schemas/Darken" }, { "$ref": "#/components/schemas/Brighten" }],
                  "discriminator": { "propertyName": "kind", "mapping": { "darken": "#/components/schemas/Darken", "brighten": "#/components/schemas/Brighten" } }
                },
                "Darken": { "type": "object", "nullable": true, "required": ["kind"], "properties": { "kind": { "type": "string", "enum": ["darken"] } } },
                "Brighten": { "type": "object", "nullable": {{brightensNull}}, "required": ["kind"], "properties": { "kind": { "type": "string", "enum": ["brighten"] } } }
              } }
            }
            """, "", SchemaType.OpenApi3);
        var settings = new CSharpClientGeneratorSettings
        {
            ClassName = "StageClient",
            UseBaseUrl = false,
            SerializeTypeInformation = true,
            OperationNameGenerator = new SingleClientFromOperationIdOperationNameGenerator(),
        };
        settings.CSharpGeneratorSettings.Namespace = "Stage";
        settings.CSharpGeneratorSettings.OneOfResolutionMode = CSharpOneOfResolutionMode.Polymorphic;
        settings.CSharpGeneratorSettings.GenerateNullableReferenceTypes = true;
        var generator = array
            ? new CSharpClientGenerator(document, settings, new CSharpTypeResolver(new CSharpGeneratorSettings
            {
                SchemaType = SchemaType.Swagger2,
                OneOfResolutionMode = CSharpOneOfResolutionMode.Polymorphic,
                GenerateNullableReferenceTypes = true,
            }))
            : new CSharpClientGenerator(document, settings);
        var generated = generator.GenerateFile();
        Assert.Contains(array ? "IEnumerable<ActionChoice?>? body" : exclusive ? "ActionChoice body" : "ActionChoice? body",
            generated, StringComparison.Ordinal);
        Assert.Contains(array ? "Task<System.Collections.Generic.ICollection<ActionChoice?>?>" : exclusive ? "Task<ActionChoice>" : "Task<ActionChoice?>",
            generated, StringComparison.Ordinal);

        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"))
            .Split(Path.PathSeparator).Append(typeof(Newtonsoft.Json.JsonConvert).Assembly.Location)
            .Distinct(StringComparer.Ordinal).Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("NullableStageClient",
            [CSharpSyntaxTree.ParseText(generated, new CSharpParseOptions(LanguageVersion.CSharp11))], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var stream = new MemoryStream();
        var result = compilation.Emit(stream);
        Assert.True(result.Success, string.Join(Environment.NewLine, result.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)));

        var type = Assembly.Load(stream.ToArray()).GetType("Stage.StageClient", throwOnError: true);
        using var handler = new NullJsonHandler(exclusive);
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://stage.example/") };
        var client = Activator.CreateInstance(type, http);
        var send = type.GetMethods().Single(method => method.Name == "SendActionAsync" && method.GetParameters().Length == 1);
        var response = (Task)send.Invoke(client, [null]);
        if (exclusive)
        {
            await Assert.ThrowsAsync<ArgumentNullException>(() => response);
            Assert.Equal(0, handler.Calls);

            var choice = Newtonsoft.Json.JsonConvert.DeserializeObject("""{"kind":"darken"}""", send.GetParameters()[0].ParameterType);
            var error = await Assert.ThrowsAnyAsync<Exception>(() => (Task)send.Invoke(client, [choice]));
            Assert.Contains("Response was null which was not expected.", error.Message, StringComparison.Ordinal);
            Assert.Equal(1, handler.Calls);
        }
        else
        {
            await response;
            Assert.Null(response.GetType().GetProperty("Result").GetValue(response));
            Assert.Equal(1, handler.Calls);
        }
    }

    [Fact]
    public async Task A_single_binary_reference_in_oneOf_is_not_silently_treated_as_a_file_response()
    {
        var document = await OpenApiDocument.FromJsonAsync("""
            {
              "openapi": "3.0.3",
              "info": { "title": "Fictional archive", "version": "1" },
              "paths": { "/archive": { "get": {
                "operationId": "ReadArchive",
                "responses": { "200": { "description": "Archive", "content": { "application/octet-stream": {
                  "schema": { "oneOf": [{ "$ref": "#/components/schemas/Archive" }] }
                } } } }
              } } },
              "components": { "schemas": { "Archive": { "type": "string", "format": "binary" } } }
            }
            """, "", SchemaType.OpenApi3);
        var settings = new CSharpClientGeneratorSettings();
        settings.CSharpGeneratorSettings.OneOfResolutionMode = CSharpOneOfResolutionMode.Polymorphic;
        var error = Assert.Throws<InvalidOperationException>(() => new CSharpClientGenerator(document, settings).GenerateFile());
        Assert.Contains("binary response schemas cannot be modeled through oneOf", error.GetBaseException().Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Referenced_multi_query_array_does_not_gain_a_second_collection_layer()
    {
        var document = await OpenApiDocument.FromJsonAsync("""
            {
              "swagger": "2.0",
              "info": { "title": "Fictional labels", "version": "1" },
              "paths": { "/labels": { "get": {
                "operationId": "FindLabels",
                "parameters": [{ "name": "labels", "in": "query", "required": true, "collectionFormat": "multi",
                  "x-schema": { "$ref": "#/definitions/Labels" } }],
                "responses": { "200": { "description": "Found labels", "schema": { "type": "string" } } }
              } } },
              "definitions": { "Labels": { "type": "array", "items": { "type": "string" } } }
            }
            """, "", SchemaType.Swagger2);
        var settings = new CSharpClientGeneratorSettings { OperationNameGenerator = new SingleClientFromOperationIdOperationNameGenerator() };
        settings.CSharpGeneratorSettings.OneOfResolutionMode = CSharpOneOfResolutionMode.Polymorphic;
        var code = new CSharpClientGenerator(document, settings).GenerateFile();
        Assert.Contains("FindLabelsAsync(Labels labels", code, StringComparison.Ordinal);

        settings.CSharpGeneratorSettings.InlineNamedArrays = true;
        code = new CSharpClientGenerator(document, settings).GenerateFile();
        Assert.Contains("FindLabelsAsync(System.Collections.Generic.IEnumerable<string> labels", code, StringComparison.Ordinal);
    }

    [Fact]
    public async Task XML_only_body_uses_raw_string_without_projecting_its_schema()
    {
        var document = await OpenApiDocument.FromJsonAsync("""
            {
              "openapi": "3.0.3",
              "info": { "title": "Fictional XML service", "version": "1" },
              "paths": { "/report": { "post": {
                "operationId": "SendReport",
                "requestBody": { "required": true, "content": { "application/xml": {
                  "schema": { "oneOf": [{ "type": "string" }, { "type": "integer" }] }
                } } },
                "responses": { "204": { "description": "Accepted" } }
              } } }
            }
            """, "", SchemaType.OpenApi3);
        var settings = new CSharpClientGeneratorSettings { OperationNameGenerator = new SingleClientFromOperationIdOperationNameGenerator() };
        settings.CSharpGeneratorSettings.OneOfResolutionMode = CSharpOneOfResolutionMode.Polymorphic;
        var generated = new CSharpClientGenerator(document, settings).GenerateFile();
        Assert.Contains("SendReportAsync(string body", generated, StringComparison.Ordinal);
        Assert.Contains("new System.Net.Http.StringContent(body)", generated, StringComparison.Ordinal);
    }

    private sealed class NullJsonHandler(bool nonNullRequest) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("/stage/actions", request.RequestUri.AbsolutePath);
            var requestBody = await request.Content.ReadAsStringAsync(cancellationToken);
            if (nonNullRequest)
            {
                Assert.Equal("darken", (string)Newtonsoft.Json.Linq.JObject.Parse(requestBody)["kind"]);
            }
            else
            {
                Assert.Equal("null", requestBody);
            }
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent("null", System.Text.Encoding.UTF8, "application/json"),
            };
        }
    }
}
