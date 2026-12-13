using Microsoft.Extensions.Configuration;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using System.Runtime.CompilerServices;

namespace OnlineChatRoomServer.Services
{
    /// <summary>
    /// DeepSeek LLM 访问封装：基于 Semantic Kernel 的 OpenAI 兼容接口。
    /// ModelName 来自 appsettings.json 的 DeepSeek 节；
    /// ApiKey 与 BaseUrl 来自环境变量 DeepSeek__ApiKey / DeepSeek__BaseUrl。
    /// 注册为单例，Kernel 线程安全，可并发调用。
    /// </summary>
    public class LLMHelper
    {
        private readonly Kernel _kernel;
        private readonly IChatCompletionService _chatService;
        private readonly ILogger<LLMHelper> _logger;

        public LLMHelper(IConfiguration configuration, ILogger<LLMHelper> logger)
        {
            _logger = logger;

            var modelName = configuration["DeepSeek:ModelName"]
                ?? throw new InvalidOperationException("缺少配置 DeepSeek:ModelName");
            var apiKey = configuration["DeepSeek:ApiKey"]
                ?? throw new InvalidOperationException("缺少配置 DeepSeek:ApiKey（请设置环境变量 DeepSeek__ApiKey）");
            var baseUrl = configuration["DeepSeek:BaseUrl"]
                ?? throw new InvalidOperationException("缺少配置 DeepSeek:BaseUrl（请设置环境变量 DeepSeek__BaseUrl）");

            _kernel = Kernel.CreateBuilder()
                .AddOpenAIChatCompletion(modelName, new Uri(baseUrl), apiKey)
                .Build();

            _chatService = _kernel.GetRequiredService<IChatCompletionService>();
        }

        /// <summary>
        /// 流式多轮对话：逐块返回模型回复的文本增量。
        /// 不负责管理 ChatHistory（由调用方在流结束后写入 assistant 回复）。
        /// </summary>
        public IAsyncEnumerable<string> StreamChatReplyAsync(
            ChatHistory history,
            CancellationToken cancellationToken = default)
        {
            return StreamChatReplyCoreAsync(history, cancellationToken);
        }

        private async IAsyncEnumerable<string> StreamChatReplyCoreAsync(
            ChatHistory history,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await foreach (var chunk in _chatService.GetStreamingChatMessageContentsAsync(
                history, cancellationToken: cancellationToken))
            {
                var text = chunk.Content;
                if (text is { Length: > 0 })
                {
                    yield return text;
                }
            }
        }
    }
}
