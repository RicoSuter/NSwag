using NSwag.CodeGeneration.Tests;

namespace NSwag.CodeGeneration.CSharp.Tests;

public class MultipartUploadSnapshotTests
{
    [Fact]
    public async Task Generates_client_with_both_multipart_files()
    {

        // Arrange

        var path = Path.Combine(AppContext.BaseDirectory, "TestData", "MultipartUpload.openapi.json");
        var document = await OpenApiDocument.FromFileAsync(path);
        var settings = new CSharpClientGeneratorSettings
        {
            ClassName = "AttachmentsClient"
        };

        // Act

        var code = new CSharpClientGenerator(document, settings).GenerateFile();

        // Assert

        CSharpCompiler.AssertCompile(code);
        await VerifyHelper.Verify(code);
    }
}
