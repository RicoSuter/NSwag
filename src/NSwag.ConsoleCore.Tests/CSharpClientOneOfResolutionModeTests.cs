//-----------------------------------------------------------------------
// <copyright file="CSharpClientOneOfResolutionModeTests.cs" company="NSwag">
//     Copyright (c) Rico Suter. All rights reserved.
// </copyright>
// <license>https://github.com/RicoSuter/NSwag/blob/master/LICENSE.md</license>
//-----------------------------------------------------------------------

using NConsole;
using Newtonsoft.Json.Linq;
using NJsonSchema.CodeGeneration.CSharp;
using NSwag.CodeGeneration.CSharp;
using NSwag.Commands;
using NSwag.Commands.CodeGeneration;

namespace NSwag.ConsoleCore.Tests
{
    [CollectionDefinition("CSharp client host settings", DisableParallelization = true)]
    public class CSharpClientHostSettingsTestsGroup;

    [Collection("CSharp client host settings")]
    public class CSharpClientOneOfResolutionModeTests
    {
        private const string Input = """/input:{"openapi":"3.0.0","info":{"title":"Mode test","version":"1.0.0"},"paths":{}}""";
        private const string ClientNamespace = "/namespace:ModeTest";
        private const string Config = """{"codeGenerators":{"openApiToCSharpClient":{}}}""";
        private const string ConfigModePath = "codeGenerators.openApiToCSharpClient.oneOfResolutionMode";

        [Theory]
        [InlineData("", CSharpOneOfResolutionMode.Legacy)]
        [InlineData("Legacy", CSharpOneOfResolutionMode.Legacy)]
        [InlineData("Polymorphic", CSharpOneOfResolutionMode.Polymorphic)]
        public async Task Cli_forwards_oneOf_mode_to_generator_settings(string mode, CSharpOneOfResolutionMode expected)
        {
            var processor = CreateProcessor();
            string[] args = mode.Length == 0
                ? ["openapi2csclient", Input, ClientNamespace]
                : ["openapi2csclient", Input, ClientNamespace, $"/oneOfResolutionMode:{mode}"];
            var result = await processor.ProcessSingleAsync(args);
            var command = Assert.IsType<OpenApiToCSharpClientCommand>(result.Command);

            Assert.Equal(expected, command.Settings.CSharpGeneratorSettings.OneOfResolutionMode);
        }

        [Theory]
        [InlineData("", CSharpOneOfResolutionMode.Legacy)]
        [InlineData("Legacy", CSharpOneOfResolutionMode.Legacy)]
        [InlineData("Polymorphic", CSharpOneOfResolutionMode.Polymorphic)]
        public void Nswag_document_round_trips_oneOf_mode_as_a_string(string mode, CSharpOneOfResolutionMode expected)
        {
            var config = JObject.Parse(Config);
            if (mode.Length != 0)
            {
                config["codeGenerators"]["openApiToCSharpClient"]["oneOfResolutionMode"] = mode;
            }

            var document = NSwagDocumentBase.FromJson<NSwagDocument>(null, config.ToString());
            Assert.Equal(expected, document.CodeGenerators.OpenApiToCSharpClientCommand.Settings.CSharpGeneratorSettings.OneOfResolutionMode);

            var savedJson = document.ToJson();
            var savedMode = JObject.Parse(savedJson).SelectToken(ConfigModePath);
            Assert.NotNull(savedMode);
            Assert.Equal(JTokenType.String, savedMode.Type);
            Assert.Equal(expected.ToString(), (string)savedMode);

            var reloaded = NSwagDocumentBase.FromJson<NSwagDocument>(null, savedJson);
            Assert.Equal(expected, reloaded.CodeGenerators.OpenApiToCSharpClientCommand.OneOfResolutionMode);
        }

        [Fact]
        public void Controller_command_and_programmatic_settings_keep_the_legacy_default()
        {
            Assert.Equal(CSharpOneOfResolutionMode.Legacy, new OpenApiToCSharpControllerCommand().Settings.CSharpGeneratorSettings.OneOfResolutionMode);
            Assert.Equal(CSharpOneOfResolutionMode.Legacy, new CSharpControllerGeneratorSettings().CSharpGeneratorSettings.OneOfResolutionMode);
            Assert.Equal(CSharpOneOfResolutionMode.Legacy, new CSharpClientGeneratorSettings().CSharpGeneratorSettings.OneOfResolutionMode);
        }

        [Fact]
        public void Host_default_applies_only_when_the_document_omits_the_setting()
        {
            const string key = "NSwag.CSharpClient.OneOfResolutionMode";
            var previous = AppContext.GetData(key);
            try
            {
                AppContext.SetData(key, nameof(CSharpOneOfResolutionMode.Polymorphic));
                Assert.Equal(CSharpOneOfResolutionMode.Polymorphic, new OpenApiToCSharpClientCommand().OneOfResolutionMode);
                Nswag_document_round_trips_oneOf_mode_as_a_string("", CSharpOneOfResolutionMode.Polymorphic);
                Nswag_document_round_trips_oneOf_mode_as_a_string("Legacy", CSharpOneOfResolutionMode.Legacy);
                Controller_command_and_programmatic_settings_keep_the_legacy_default();
            }
            finally
            {
                AppContext.SetData(key, previous);
            }
        }

        private static CommandLineProcessor CreateProcessor()
        {
            var processor = new CommandLineProcessor(new ConsoleHost(interactiveMode: false));
            processor.RegisterCommand<OpenApiToCSharpClientCommand>();
            return processor;
        }
    }
}
