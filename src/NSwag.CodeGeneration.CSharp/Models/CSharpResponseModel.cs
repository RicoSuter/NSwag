//-----------------------------------------------------------------------
// <copyright file="CSharpResponseModel.cs" company="NSwag">
//     Copyright (c) Rico Suter. All rights reserved.
// </copyright>
// <license>https://github.com/RicoSuter/NSwag/blob/master/LICENSE.md</license>
// <author>Rico Suter, mail@rsuter.com</author>
//-----------------------------------------------------------------------

using NJsonSchema;
using NJsonSchema.CodeGeneration;
using NJsonSchema.CodeGeneration.CSharp;
using NSwag.CodeGeneration.Models;

namespace NSwag.CodeGeneration.CSharp.Models
{
    /// <summary>The CSharp response model.</summary>
    public class CSharpResponseModel : ResponseModelBase
    {
        private readonly OpenApiResponse _response;
        private readonly CSharpTypeResolver _resolver;

        /// <summary>Initializes a new instance of the <see cref="CSharpResponseModel"/> class.</summary>
        /// <param name="operationModel">The operation model.</param>
        /// <param name="operation">The operation.</param>
        /// <param name="statusCode">The status code.</param>
        /// <param name="response">The response.</param>
        /// <param name="isPrimarySuccessResponse">Specifies whether this is the success response.</param>
        /// <param name="exceptionSchema">The exception schema.</param>
        /// <param name="generator">The client generator.</param>
        /// <param name="resolver">The resolver.</param>
        /// <param name="settings">The settings.</param>
        public CSharpResponseModel(IOperationModel operationModel, OpenApiOperation operation, string statusCode, OpenApiResponse response,
            bool isPrimarySuccessResponse, JsonSchema exceptionSchema, IClientGenerator generator, TypeResolverBase resolver, CodeGeneratorSettingsBase settings)
            : base(operationModel, operation, statusCode, response, isPrimarySuccessResponse, exceptionSchema, resolver, settings, generator)
        {
            _response = response;
            _resolver = resolver as CSharpTypeResolver;
        }

        private bool UsePolymorphicProjection => _resolver?.Settings.OneOfResolutionMode == CSharpOneOfResolutionMode.Polymorphic;

        /// <inheritdoc />
        public override bool IsNullable => UsePolymorphicProjection && _resolver.Settings.SchemaType != SchemaType.Swagger2 && _response.Schema != null
            ? _resolver.IsNullable(_response.Schema)
            : base.IsNullable;

        /// <inheritdoc />
        protected override JsonSchema ResponseTypeSchema => UsePolymorphicProjection ? _response.Schema : base.ResponseTypeSchema;
    }
}