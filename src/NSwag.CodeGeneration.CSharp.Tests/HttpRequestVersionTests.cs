using System.Net;
using System.Reflection;

namespace NSwag.CodeGeneration.CSharp.Tests;

public class HttpRequestVersionTests
{
    [Theory]
    [InlineData("NET5_0_OR_GREATER", false, 2, HttpVersionPolicy.RequestVersionOrHigher)]
    [InlineData("NETCOREAPP3_0_OR_GREATER", false, 2, HttpVersionPolicy.RequestVersionOrLower)]
    [InlineData("", false, 1, HttpVersionPolicy.RequestVersionOrLower)]
    [InlineData("NET5_0_OR_GREATER", true, 3, HttpVersionPolicy.RequestVersionExact)]
    [InlineData("NETCOREAPP3_0_OR_GREATER", true, 3, HttpVersionPolicy.RequestVersionExact)]
    [InlineData("", true, 3, HttpVersionPolicy.RequestVersionExact)]
    public async Task When_requests_are_created_then_http_version_settings_are_preserved(
        string frameworkSymbol, bool useCustomFactory, int expectedMajorVersion, HttpVersionPolicy expectedPolicy)
    {
        // Arrange

        var document = new OpenApiDocument();
        document.Paths["/test"] = new OpenApiPathItem
        {
            [OpenApiOperationMethod.Get] = new OpenApiOperation
            {
                OperationId = "Get",
                Responses = { ["204"] = new OpenApiResponse() }
            }
        };
        var generator = new CSharpClientGenerator(document, new CSharpClientGeneratorSettings
        {
            ClassName = "TestClient",
            CSharpGeneratorSettings = { Namespace = "TestNamespace" },
            UseBaseUrl = false,
            UseHttpRequestMessageCreationMethod = useCustomFactory
        });
        var code = generator.GenerateFile();
        if (useCustomFactory)
        {
            code += """

                namespace TestNamespace
                {
                    public partial class TestClient
                    {
                        private System.Threading.Tasks.Task<System.Net.Http.HttpRequestMessage> CreateHttpRequestMessageAsync(
                            System.Threading.CancellationToken cancellationToken)
                        {
                            return System.Threading.Tasks.Task.FromResult(new System.Net.Http.HttpRequestMessage
                            {
                                Version = new System.Version(3, 0),
                                VersionPolicy = System.Net.Http.HttpVersionPolicy.RequestVersionExact
                            });
                        }
                    }
                }
                """;
        }

        var symbols = string.IsNullOrEmpty(frameworkSymbol) ? Array.Empty<string>() : new[] { frameworkSymbol };
        var assembly = Assembly.Load(CSharpCompiler.Compile(code, symbols));
        var clientType = assembly.GetType("TestNamespace.TestClient");
        Assert.NotNull(clientType);
        using var handler = new RecordingHandler();
        using var httpClient = new HttpClient(handler, disposeHandler: false)
        {
            BaseAddress = new Uri("https://example.com"),
            DefaultRequestVersion = HttpVersion.Version20,
            DefaultVersionPolicy = HttpVersionPolicy.RequestVersionOrHigher
        };
        var client = Activator.CreateInstance(clientType, httpClient);
        var method = clientType.GetMethod("GetAsync", [typeof(CancellationToken)]);
        Assert.NotNull(method);

        // Act

        await Assert.IsAssignableFrom<Task>(method.Invoke(client, [CancellationToken.None]));

        // Assert

        Assert.Equal(new Version(expectedMajorVersion, expectedMajorVersion == 1 ? 1 : 0), handler.Version);
        Assert.Equal(expectedPolicy, handler.VersionPolicy);
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public Version Version { get; private set; }

        public HttpVersionPolicy VersionPolicy { get; private set; }

        /// <summary>Records the generated request settings without making a network request.</summary>
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Version = request.Version;
            VersionPolicy = request.VersionPolicy;

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent));
        }
    }
}
