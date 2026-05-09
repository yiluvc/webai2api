using System.Collections.Generic;

namespace Chat2API.Core;

/// <summary>
/// Built-in Provider Configurations
/// </summary>
public static class BuiltinProviders
{
    public static List<BuiltinProviderConfig> GetAll() => new()
    {
        DeepSeek,
        GLM,
        Kimi,
        MiniMax,
        Mimo,
        Perplexity,
        Qwen,
        QwenAi,
        Zai
    };
    
    public static BuiltinProviderConfig DeepSeek => new()
    {
        Id = "deepseek",
        Name = "DeepSeek",
        Type = ProviderType.Builtin,
        AuthType = AuthType.UserToken,
        ApiEndpoint = "https://chat.deepseek.com/api",
        ChatPath = "/v0/chat/completion",
        Enabled = true,
        Description = "DeepSeek AI assistant, supports deep thinking and web search",
        Headers = new Dictionary<string, string>
        {
            ["Content-Type"] = "application/json",
            ["Accept"] = "*/*",
            ["Accept-Encoding"] = "gzip, deflate, br, zstd",
            ["Accept-Language"] = "zh-CN,zh;q=0.9,en;q=0.8",
            ["Origin"] = "https://chat.deepseek.com",
            ["Referer"] = "https://chat.deepseek.com/",
            ["User-Agent"] = "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/134.0.0.0 Safari/537.36",
            ["X-App-Version"] = "20241129.1",
            ["X-Client-Locale"] = "zh-CN",
            ["X-Client-Platform"] = "web",
            ["X-Client-Version"] = "1.6.1",
        },
        SupportedModels = new List<string>
        {
            "deepseek-v4-pro", "deepseek-v4-pro-think", "deepseek-v4-pro-search",
            "deepseek-v4-pro-think-search", "deepseek-v4-flash", "deepseek-v4-flash-think",
            "deepseek-v4-flash-search", "deepseek-v4-flash-think-search",
            "deepseek-chat", "deepseek-reasoner", "DeepSeek-V3.2",
            "DeepSeek-Search", "DeepSeek-R1", "DeepSeek-R1-Search"
        },
        ModelMappings = new Dictionary<string, string>
        {
            ["deepseek-v4-pro"] = "deepseek-chat",
            ["deepseek-v4-pro-think"] = "deepseek-chat",
            ["deepseek-v4-pro-search"] = "deepseek-chat",
            ["deepseek-v4-pro-think-search"] = "deepseek-chat",
            ["deepseek-v4-flash"] = "deepseek-chat",
            ["deepseek-v4-flash-think"] = "deepseek-chat",
            ["deepseek-v4-flash-search"] = "deepseek-chat",
            ["deepseek-v4-flash-think-search"] = "deepseek-chat",
            ["deepseek-chat"] = "deepseek-chat",
            ["deepseek-reasoner"] = "deepseek-chat",
            ["DeepSeek-V3.2"] = "deepseek-chat",
            ["DeepSeek-Search"] = "deepseek-chat",
            ["DeepSeek-R1"] = "deepseek-chat",
            ["DeepSeek-R1-Search"] = "deepseek-chat"
        },
        CredentialFields = new List<CredentialField>
        {
            new()
            {
                Name = "token",
                Label = "User Token",
                Type = "password",
                Required = true,
                Placeholder = "Enter DeepSeek user token",
                HelpText = "Authentication token obtained from DeepSeek web version"
            }
        },
        TokenCheckEndpoint = "/v0/users/current",
        TokenCheckMethod = "GET"
    };
    
    public static BuiltinProviderConfig GLM => new()
    {
        Id = "glm",
        Name = "GLM (智谱)",
        Type = ProviderType.Builtin,
        AuthType = AuthType.RefreshToken,
        ApiEndpoint = "https://chat.glm.ai/api",
        ChatPath = "/chat/completions",
        Enabled = true,
        Description = "Zhipu GLM AI assistant",
        Headers = new Dictionary<string, string>
        {
            ["Content-Type"] = "application/json",
            ["Accept"] = "*/*",
            ["Origin"] = "https://chat.glm.ai",
            ["Referer"] = "https://chat.glm.ai/",
            ["User-Agent"] = "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/537.36"
        },
        SupportedModels = new List<string> { "glm-4", "glm-4-air", "glm-4-flash", "glm-4-long" },
        CredentialFields = new List<CredentialField>
        {
            new()
            {
                Name = "refresh_token",
                Label = "Refresh Token",
                Type = "password",
                Required = true,
                Placeholder = "Enter GLM refresh token"
            }
        }
    };
    
    public static BuiltinProviderConfig Kimi => new()
    {
        Id = "kimi",
        Name = "Kimi (月之暗面)",
        Type = ProviderType.Builtin,
        AuthType = AuthType.JWT,
        ApiEndpoint = "https://kimi.moonshot.cn/api",
        ChatPath = "/assistant-api/conversation/create",
        Enabled = true,
        Description = "Moonshot Kimi AI assistant",
        Headers = new Dictionary<string, string>
        {
            ["Content-Type"] = "application/json",
            ["Accept"] = "*/*",
            ["Origin"] = "https://kimi.moonshot.cn",
            ["Referer"] = "https://kimi.moonshot.cn/",
            ["User-Agent"] = "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/537.36"
        },
        SupportedModels = new List<string> { "kimi-latest", "kimi-thinking", "kimi-k1" },
        CredentialFields = new List<CredentialField>
        {
            new()
            {
                Name = "jwt",
                Label = "JWT Token",
                Type = "password",
                Required = true,
                Placeholder = "Enter Kimi JWT token"
            }
        }
    };
    
    public static BuiltinProviderConfig MiniMax => new()
    {
        Id = "minimax",
        Name = "MiniMax",
        Type = ProviderType.Builtin,
        AuthType = AuthType.RealUserIDToken,
        ApiEndpoint = "https://api.minimax.chat/v1",
        ChatPath = "/text/chatcompletion_v2",
        Enabled = true,
        Description = "MiniMax AI assistant",
        Headers = new Dictionary<string, string>
        {
            ["Content-Type"] = "application/json",
            ["Accept"] = "*/*",
            ["User-Agent"] = "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/537.36"
        },
        SupportedModels = new List<string> { "abab6.5", "abab6.5s", "abab7" },
        CredentialFields = new List<CredentialField>
        {
            new()
            {
                Name = "real_user_id",
                Label = "Real User ID",
                Type = "text",
                Required = true,
                Placeholder = "Enter MiniMax real user ID"
            },
            new()
            {
                Name = "token",
                Label = "Token",
                Type = "password",
                Required = true,
                Placeholder = "Enter MiniMax token"
            }
        }
    };
    
    public static BuiltinProviderConfig Mimo => new()
    {
        Id = "mimo",
        Name = "Mimo",
        Type = ProviderType.Builtin,
        AuthType = AuthType.Token,
        ApiEndpoint = "https://mimo.io/api",
        ChatPath = "/chat/completions",
        Enabled = true,
        Description = "Mimo AI assistant",
        Headers = new Dictionary<string, string>
        {
            ["Content-Type"] = "application/json",
            ["Accept"] = "*/*",
            ["User-Agent"] = "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/537.36"
        },
        SupportedModels = new List<string> { "mimo-v1" },
        CredentialFields = new List<CredentialField>
        {
            new()
            {
                Name = "token",
                Label = "API Token",
                Type = "password",
                Required = true,
                Placeholder = "Enter Mimo API token"
            }
        }
    };
    
    public static BuiltinProviderConfig Perplexity => new()
    {
        Id = "perplexity",
        Name = "Perplexity",
        Type = ProviderType.Builtin,
        AuthType = AuthType.Token,
        ApiEndpoint = "https://www.perplexity.ai/a/i",
        ChatPath = "",
        Enabled = true,
        Description = "Perplexity AI search assistant",
        Headers = new Dictionary<string, string>
        {
            ["Content-Type"] = "application/json",
            ["Accept"] = "*/*",
            ["Origin"] = "https://www.perplexity.ai",
            ["Referer"] = "https://www.perplexity.ai/",
            ["User-Agent"] = "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/537.36"
        },
        SupportedModels = new List<string> { "sonar", "sonar-pro", "r1-1776" },
        CredentialFields = new List<CredentialField>
        {
            new()
            {
                Name = "cookie",
                Label = "Cookie",
                Type = "password",
                Required = true,
                Placeholder = "Enter Perplexity cookie"
            }
        }
    };
    
    public static BuiltinProviderConfig Qwen => new()
    {
        Id = "qwen",
        Name = "Qwen (通义千问)",
        Type = ProviderType.Builtin,
        AuthType = AuthType.TongyiSSOTicket,
        ApiEndpoint = "https://tongyi.aliyun.com/api",
        ChatPath = "/aps/mrpc/proxy/api_v2",
        Enabled = true,
        Description = "Alibaba Qwen AI assistant",
        Headers = new Dictionary<string, string>
        {
            ["Content-Type"] = "application/json",
            ["Accept"] = "*/*",
            ["Origin"] = "https://tongyi.aliyun.com",
            ["Referer"] = "https://tongyi.aliyun.com/",
            ["User-Agent"] = "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/537.36"
        },
        SupportedModels = new List<string> { "qwen-max", "qwen-plus", "qwen-turbo", "qwen-long" },
        CredentialFields = new List<CredentialField>
        {
            new()
            {
                Name = "tongyi_sso_ticket",
                Label = "Tongyi SSO Ticket",
                Type = "password",
                Required = true,
                Placeholder = "Enter Tongyi SSO ticket"
            }
        }
    };
    
    public static BuiltinProviderConfig QwenAi => new()
    {
        Id = "qwen-ai",
        Name = "Qwen AI (International)",
        Type = ProviderType.Builtin,
        AuthType = AuthType.Token,
        ApiEndpoint = "https://chat.qwen.ai/api",
        ChatPath = "/inference-api/stream",
        Enabled = true,
        Description = "Alibaba Qwen AI international version",
        Headers = new Dictionary<string, string>
        {
            ["Content-Type"] = "application/json",
            ["Accept"] = "*/*",
            ["Origin"] = "https://chat.qwen.ai",
            ["Referer"] = "https://chat.qwen.ai/",
            ["User-Agent"] = "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/537.36"
        },
        SupportedModels = new List<string> { "qwen2.5-vl-72b-instruct", "qwen2.5-coder-32b-instruct" },
        CredentialFields = new List<CredentialField>
        {
            new()
            {
                Name = "token",
                Label = "API Token",
                Type = "password",
                Required = true,
                Placeholder = "Enter Qwen AI token"
            }
        }
    };
    
    public static BuiltinProviderConfig Zai => new()
    {
        Id = "zai",
        Name = "Zai (昆仑万维)",
        Type = ProviderType.Builtin,
        AuthType = AuthType.Cookie,
        ApiEndpoint = "https://tiangong.kunlun.com/api",
        ChatPath = "/chat",
        Enabled = true,
        Description = "Kunlun TianGong AI assistant",
        Headers = new Dictionary<string, string>
        {
            ["Content-Type"] = "application/json",
            ["Accept"] = "*/*",
            ["Origin"] = "https://tiangong.kunlun.com",
            ["Referer"] = "https://tiangong.kunlun.com/",
            ["User-Agent"] = "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/537.36"
        },
        SupportedModels = new List<string> { "SkyWork-MiniMax", "SkyWork-LLaMA" },
        CredentialFields = new List<CredentialField>
        {
            new()
            {
                Name = "cookie",
                Label = "Cookie",
                Type = "password",
                Required = true,
                Placeholder = "Enter TianGong cookie"
            }
        }
    };
}
