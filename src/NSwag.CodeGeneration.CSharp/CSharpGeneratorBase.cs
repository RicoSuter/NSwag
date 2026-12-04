//-----------------------------------------------------------------------
// <copyright file="SwaggerToCSharpGeneratorBase.cs" company="NSwag">
//     Copyright (c) Rico Suter. All rights reserved.
// </copyright>
// <license>https://github.com/RicoSuter/NSwag/blob/master/LICENSE.md</license>
// <author>Rico Suter, mail@rsuter.com</author>
//-----------------------------------------------------------------------

using NJsonSchema;
using NJsonSchema.CodeGeneration;
using NJsonSchema.CodeGeneration.CSharp;
using NSwag.CodeGeneration.CSharp.Models;

namespace NSwag.CodeGeneration.CSharp
{
    /// <summary>The CSharp generator base class.</summary>
    public abstract class CSharpGeneratorBase : ClientGeneratorBase<CSharpOperationModel, CSharpParameterModel, CSharpResponseModel>
    {
        private readonly CSharpGeneratorBaseSettings _settings;
        private readonly CSharpTypeResolver _resolver;
        private readonly OpenApiDocument _document;

        /// <summary>Initializes a new instance of the <see cref="CSharpGeneratorBase"/> class.</summary>
        /// <param name="document">The document.</param>
        /// <param name="settings">The settings.</param>
        /// <param name="resolver">The resolver.</param>
        protected CSharpGeneratorBase(OpenApiDocument document, CSharpGeneratorBaseSettings settings, CSharpTypeResolver resolver)
            : base(document, settings.CodeGeneratorSettings, resolver)
        {
            _document = document;
            _settings = settings;
            _resolver = resolver;
            if (settings.CSharpGeneratorSettings.OneOfResolutionMode == CSharpOneOfResolutionMode.Polymorphic)
            {
                PrepareSchemaUsages(document, resolver);
            }
        }

        /// <summary>Gets the type.</summary>
        /// <param name="schema">The schema.</param>
        /// <param name="isNullable">Specifies whether the type is nullable..</param>
        /// <param name="typeNameHint">The type name hint.</param>
        /// <returns>The type name.</returns>
        public override string GetTypeName(JsonSchema schema, bool isNullable, string typeNameHint)
        {
            if (schema == null)
            {
                return "void";
            }

            if (_resolver.IsBinaryResponseSchema(schema, typeNameHint))
            {
                return GetBinaryResponseTypeName();
            }

            var resolved = _settings.CSharpGeneratorSettings.OneOfResolutionMode == CSharpOneOfResolutionMode.Polymorphic
                ? schema
                : schema.ActualSchema;
            return Resolver.Resolve(resolved, isNullable, typeNameHint)
                .Replace(_settings.CSharpGeneratorSettings.ArrayType + "<", _settings.ResponseArrayType + "<")
                .Replace(_settings.CSharpGeneratorSettings.DictionaryType + "<", _settings.ResponseDictionaryType + "<");
        }

        /// <summary>
        /// Gets name of type for binary response
        /// </summary>
        /// <returns>FileResponse by default, FileResult if ControllerTarget parameter is AspNetCore</returns>
        public override string GetBinaryResponseTypeName()
        {
            if (_settings is CSharpControllerGeneratorSettings controllerSettings
                && controllerSettings.ControllerTarget == CSharpControllerTarget.AspNetCore)
            {
                return "Microsoft.AspNetCore.Mvc.FileResult";
            }

            return base.GetBinaryResponseTypeName();
        }

        /// <summary>Creates a new resolver, adds the given schema definitions and registers an exception schema if available.</summary>
        /// <param name="settings">The settings.</param>
        /// <param name="document">The document </param>
        public static CSharpTypeResolver CreateResolverWithExceptionSchema(CSharpGeneratorSettings settings, OpenApiDocument document)
        {
            var exceptionSchema = document.Definitions.TryGetValue("Exception", out JsonSchema value) ? value : null;

            var resolver = new CSharpTypeResolver(settings, exceptionSchema);
            PrepareSchemaUsages(document, resolver);
            return resolver;
        }

        private static void PrepareSchemaUsages(OpenApiDocument document, CSharpTypeResolver resolver)
        {
            var definitions = document.Definitions.Where(p => p.Value != resolver.ExceptionSchema)
                .ToDictionary(p => p.Key, p => p.Value);
            if (resolver.Settings.OneOfResolutionMode == CSharpOneOfResolutionMode.Polymorphic)
            {
                // The supplied resolver can use a different settings instance than the generator.
                resolver.Settings.SchemaType = document.SchemaType;
                var usages = document.GetOperations().SelectMany(static description => GetSchemaUsages(description.Operation));
                resolver.RegisterSchemaDefinitions(definitions, usages);
            }
            else
            {
                resolver.RegisterSchemaDefinitions(definitions);
            }
        }

        private static IEnumerable<JsonSchema> GetSchemaUsages(OpenApiOperation operation)
        {
            var hasXmlBody = false;
            foreach (var parameter in operation.ActualParameters)
            {
                if (parameter.IsXmlBodyParameter)
                {
                    hasXmlBody = true;
                    continue;
                }
                yield return parameter.Schema ?? parameter.CustomSchema ?? parameter;
            }
            if (!hasXmlBody && operation.ActualRequestBody is { } body)
            {
                foreach (var media in body.Content.Values)
                {
                    if (media.Schema != null)
                    {
                        yield return media.Schema;
                    }
                }
            }
            foreach (var response in operation.ActualResponses.Values)
            {
                if (response.Schema != null)
                {
                    yield return response.Schema;
                }
                foreach (var media in response.Content.Values)
                {
                    if (media.Schema != null)
                    {
                        yield return media.Schema;
                    }
                }
            }
        }

        /// <summary>Generates the file.</summary>
        /// <param name="clientTypes">The client types.</param>
        /// <param name="dtoTypes">The DTO types.</param>
        /// <param name="outputType">Type of the output.</param>
        /// <returns>The code.</returns>
        protected override string GenerateFile(IEnumerable<CodeArtifact> clientTypes, IEnumerable<CodeArtifact> dtoTypes, ClientGeneratorOutputType outputType)
        {
            var model = new CSharpFileTemplateModel(clientTypes, dtoTypes, outputType, _document, _settings, this, (CSharpTypeResolver)Resolver);
            var template = _settings.CodeGeneratorSettings.TemplateFactory.CreateTemplate("CSharp", "File", model);
            return template.Render();
        }

        /// <summary>Generates all DTO types.</summary>
        /// <returns>The code artifact collection.</returns>
        protected override IEnumerable<CodeArtifact> GenerateDtoTypes()
        {
            var generator = new CSharpGenerator(_document, _settings.CSharpGeneratorSettings, _resolver);
            return generator.GenerateTypes();
        }
    }
}