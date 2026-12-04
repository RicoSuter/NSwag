using NJsonSchema;
using NSwag.CodeGeneration.Tests;

namespace NSwag.CodeGeneration.CSharp.Tests
{
    public class FileUploadTests
    {
        [Theory]
        [InlineData(1, false, false, false)]
        [InlineData(2, false, false, false)]
        [InlineData(5, false, false, true)]
        [InlineData(2, true, false, true)]
        [InlineData(2, false, true, true)]
        public async Task When_multipart_allOf_contains_files_then_all_file_parameters_are_generated(
            int fileCount, bool useReferences, bool nestComposition, bool includeDirectProperty)
        {

            // Arrange

            var schema = new JsonSchema { Type = JsonObjectType.Object };
            if (includeDirectProperty)
            {
                schema.Properties["description"] = new JsonSchemaProperty { Type = JsonObjectType.String };
            }

            var document = new OpenApiDocument { SchemaType = SchemaType.OpenApi3 };
            var operation = new OpenApiOperation
            {
                OperationId = "Upload",
                RequestBody = new OpenApiRequestBody()
            };
            operation.RequestBody.Content["multipart/form-data"] = new OpenApiMediaType { Schema = schema };
            operation.Responses["200"] = new OpenApiResponse { Description = "OK" };
            document.Paths["/upload"] = new OpenApiPathItem { { OpenApiOperationMethod.Post, operation } };

            for (var i = 1; i <= fileCount; i++)
            {
                var part = new JsonSchema { Type = JsonObjectType.Object };
                part.Properties["file" + i] = new JsonSchemaProperty
                {
                    Type = JsonObjectType.String,
                    Format = JsonFormatStrings.Binary
                };
                if (useReferences)
                {
                    document.Definitions["Part" + i] = part;
                    part = new JsonSchema { Reference = part };
                }

                schema.AllOf.Add(part);
            }

            if (nestComposition)
            {
                var nested = new JsonSchema { Type = JsonObjectType.Object };
                nested.AllOf.Add(schema.AllOf.Last());
                schema.AllOf.Remove(schema.AllOf.Last());
                schema.AllOf.Add(nested);
            }

            document = await OpenApiDocument.FromJsonAsync(document.ToJson());

            // Act

            var generator = new CSharpClientGenerator(document, new CSharpClientGeneratorSettings());
            var code = generator.GenerateFile();

            // Assert

            var fileParameters = string.Join(", ", Enumerable.Range(1, fileCount).Select(i => "FileParameter file" + i));
            var directParameter = includeDirectProperty ? "string description, " : string.Empty;
            Assert.Contains("UploadAsync(" + directParameter + fileParameters + ", System.Threading.CancellationToken cancellationToken)", code);
            if (includeDirectProperty)
            {
                Assert.Contains("content_.Add(new System.Net.Http.StringContent(ConvertToString(description, System.Globalization.CultureInfo.InvariantCulture)), \"description\");", code);
            }

            for (var i = 1; i <= fileCount; i++)
            {
                Assert.Contains("var content_file" + i + "_ = new System.Net.Http.StreamContent(file" + i + ".Data);", code);
                Assert.Contains("content_.Add(content_file" + i + "_, \"file" + i + "\", file" + i + ".FileName ?? \"file" + i + "\");", code);
            }
        }

        [Fact]
        public async Task When_openapi3_contains_octet_stream_response_then_FileResponse_is_generated()
        {
            // Arrange
            var json = @"{
  ""x-generator"": ""NSwag v13.0.6.0 (NJsonSchema v10.0.23.0 (Newtonsoft.Json v12.0.0.0))"",
  ""openapi"": ""3.0.0"",
  ""info"": {
    ""title"": ""Apimundo API"",
    ""version"": ""1.0.0""
  },
  ""paths"": {
    ""/api/endpoints/{endpointId}/environments/{environmentId}/documents/openapi/compare"": {
      ""post"": {
        ""tags"": [
          ""Endpoints""
        ],
        ""summary"": ""Compares a new document against an existing document."",
        ""operationId"": ""Endpoints_CompareOpenApiDocument"",
        ""parameters"": [],
        ""requestBody"": {
          ""content"": {
            ""application/json"": {
              ""schema"": {
                ""type"": ""file""
              }
            }
          }
        },
        ""responses"": {
          ""200"": {
            ""description"": ""The comparison result."",
            ""content"": {
              ""application/json"": {
                ""schema"": {
                  ""type"": ""string""
                }
              }
            }
          }
        }
      }
    }
  },
  ""components"": {
    ""schemas"": { }
  }
}";
            var document = await OpenApiDocument.FromJsonAsync(json, null, SchemaType.OpenApi3, null);

            // Act
            var codeGenerator = new CSharpClientGenerator(document, new CSharpClientGeneratorSettings
            {
                GenerateClientInterfaces = true
            });
            var code = codeGenerator.GenerateFile();

            // Assert
            await VerifyHelper.Verify(code);
            CSharpCompiler.AssertCompile(code);
        }
    }
}
