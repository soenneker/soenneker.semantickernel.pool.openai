using Microsoft.SemanticKernel;
using OpenAI;
using Soenneker.Dtos.HttpClientOptions;
using Soenneker.Extensions.ValueTask;
using Soenneker.SemanticKernel.Dtos.Options;
using Soenneker.SemanticKernel.Enums.KernelType;
using Soenneker.SemanticKernel.Pool.Abstract;
using Soenneker.Utils.HttpClientCache.Abstract;
using System;
using System.ClientModel;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Soenneker.SemanticKernel.Pool.OpenAi;

/// <summary>
/// Provides OpenAI connector registration extensions for <see cref="ISemanticKernelPool"/>.
/// </summary>
public static class SemanticKernelPoolOpenAiExtension
{
    /// <summary>
    /// Registers an OpenAI model in the kernel pool with the specified kernel type and optional rate/token limits.
    /// </summary>
    /// <param name="pool">Pool that supplies the reusable resource.</param>
    /// <param name="poolId">Identifier of the target pool.</param>
    /// <param name="key">Key used to locate the target entry.</param>
    /// <param name="type">The connector type. Chat, embedding, audio, and image are supported.</param>
    /// <param name="modelId">Identifier of the model to use.</param>
    /// <param name="apiKey">API key used to authenticate the request.</param>
    /// <param name="endpoint">Service endpoint to call.</param>
    /// <param name="httpClientCache">http Client Cache used to communicate with the external service.</param>
    /// <param name="rps">Optional requests-per-second limit.</param>
    /// <param name="rpm">Optional requests-per-minute limit.</param>
    /// <param name="rpd">Optional requests-per-day limit.</param>
    /// <param name="tokensPerDay">Optional daily token limit.</param>
    /// <param name="cancellationToken">Token used to cancel the operation.</param>
    /// <returns>A task that completes when the open ai addition is complete.</returns>
    public static ValueTask AddOpenAi(this ISemanticKernelPool pool, string poolId, string key, KernelType type, string modelId, string apiKey, string endpoint,
        IHttpClientCache httpClientCache, int? rps, int? rpm, int? rpd, int? tokensPerDay = null, CancellationToken cancellationToken = default)
    {
        var options = new SemanticKernelOptions
        {
            Type = type,
            ModelId = modelId,
            Endpoint = endpoint,
            ApiKey = apiKey,
            RequestsPerSecond = rps,
            RequestsPerMinute = rpm,
            RequestsPerDay = rpd,
            TokensPerDay = tokensPerDay,
            KernelFactory = async (opts, factoryCancellationToken) =>
            {
                factoryCancellationToken.ThrowIfCancellationRequested();
                KernelType? connectorType = opts.Type;
                var credential = new ApiKeyCredential(opts.ApiKey!);
                var endpointUri = new Uri(opts.Endpoint!);

#pragma warning disable SKEXP0010
                if (connectorType == KernelType.Chat || connectorType == KernelType.Embedding)
                {
                    var client = new OpenAIClient(credential, new OpenAIClientOptions { Endpoint = endpointUri });
                    return connectorType == KernelType.Chat
                        ? Kernel.CreateBuilder().AddOpenAIChatCompletion(opts.ModelId!, client)
                        : Kernel.CreateBuilder().AddOpenAIEmbeddingGenerator(opts.ModelId!, client);
                }

                HttpClient httpClient = await httpClientCache.Get($"openai:{poolId}:{key}", static () => new HttpClientOptions
                {
                    Timeout = TimeSpan.FromSeconds(300)
                }, factoryCancellationToken)
                .NoSync();

                return connectorType switch
                {
                    var t when t == KernelType.Audio => Kernel.CreateBuilder().AddOpenAITextToAudio(opts.ModelId!, opts.ApiKey!, httpClient: httpClient),
                    var t when t == KernelType.Image => Kernel.CreateBuilder().AddOpenAITextToImage(opts.ApiKey!, null, opts.ModelId, httpClient: httpClient),
                    _ => throw new NotSupportedException($"Unsupported KernelType '{connectorType}' for OpenAI registration.")
                };
#pragma warning restore SKEXP0010
            }
        };

        return pool.Add(poolId, key, options, cancellationToken);
    }

    /// <summary>
    /// Unregisters an OpenAI model from the kernel pool and removes the associated kernel cache entry.
    /// </summary>
    /// <param name="pool">Pool that supplies the reusable resource.</param>
    /// <param name="poolId">Identifier of the target pool.</param>
    /// <param name="key">Key used to locate the target entry.</param>
    /// <param name="httpClientCache">http Client Cache used to communicate with the external service.</param>
    /// <param name="cancellationToken">Token used to cancel the operation.</param>
    /// <returns>A task that completes when the open ai removal is complete.</returns>
    public static async ValueTask RemoveOpenAi(this ISemanticKernelPool pool, string poolId, string key, IHttpClientCache httpClientCache, CancellationToken cancellationToken = default)
    {
        await pool.Remove(poolId, key, cancellationToken).NoSync();
        await httpClientCache.Remove($"openai:{poolId}:{key}").NoSync();
    }
}
