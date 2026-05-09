# Chat2API C# Version

将 [Chat2API](https://github.com/xiaoY233/Chat2API) 从 TypeScript/Electron 转换为 C#/.NET 8 的版本。

## 功能特性

- ✅ OpenAI 兼容的 API 接口 (`/v1/chat/completions`, `/v1/models`)
- ✅ 9 个内置 Provider 完整适配器 (DeepSeek, GLM, Kimi, MiniMax, Mimo, Perplexity, Qwen, Qwen-AI, Zai)
- ✅ 负载均衡 (Round Robin, Fill First, Failover)
- ✅ 配置持久化存储
- ✅ API Key 认证
- ✅ 请求日志
- ✅ Provider 适配器工厂模式
- ✅ Token 缓存和会话管理

## 快速开始

### 构建

```bash
dotnet build
```

### 运行

```bash
dotnet run
```

服务默认监听 `http://127.0.0.1:8080`

### API 端点

- `GET /` - 服务信息
- `GET /health` - 健康检查
- `GET /stats` - 统计信息
- `GET /v1/models` - 可用模型列表
- `POST /v1/chat/completions` - 聊天完成请求

## 使用示例

```bash
curl http://127.0.0.1:8080/v1/chat/completions \
  -H "Content-Type: application/json" \
  -d '{
    "model": "deepseek-chat",
    "messages": [
      {"role": "user", "content": "Hello!"}
    ]
  }'
```

## 项目结构

```
Chat2API-CSharp/
├── src/
│   ├── Core/              # 核心库 (类型定义、存储管理、负载均衡)
│   │   ├── Types.cs       # 核心类型定义 (Account, Provider, AppConfig 等)
│   │   ├── AppConfig.cs   # 应用配置管理
│   │   ├── OpenAITypes.cs # OpenAI API 兼容类型
│   │   ├── ProxyTypes.cs  # 代理相关类型
│   │   ├── ProviderStatus.cs # Provider 状态和统计
│   │   ├── StorageManager.cs # 持久化存储管理
│   │   ├── LoadBalancer.cs   # 负载均衡器
│   │   └── BuiltinProviders.cs # 9 个内置 Provider 配置
│   ├── Providers/         # Provider 适配器实现
│   │   ├── IProviderAdapter.cs # 适配器接口
│   │   ├── DeepSeekAdapter.cs  # DeepSeek 适配器
│   │   ├── GlmAdapter.cs       # GLM (智谱清言) 适配器
│   │   ├── KimiAdapter.cs      # Kimi 适配器
│   │   ├── MiniMaxAdapter.cs   # MiniMax 适配器
│   │   ├── MimoAdapter.cs      # XiaomiMIMO 适配器
│   │   ├── PerplexityAdapter.cs # Perplexity 适配器
│   │   ├── QwenAdapter.cs      # Qwen (通义千问) 适配器
│   │   ├── QwenAiAdapter.cs    # Qwen AI International 适配器
│   │   ├── ZaiAdapter.cs       # Z.ai 适配器
│   │   └── ProviderAdapterFactory.cs # 适配器工厂
│   └── Server/            # ASP.NET Core HTTP 服务器
│       ├── Program.cs     # 服务器入口
│       └── ProxyService.cs # 请求转发服务
├── Chat2API.csproj
└── README.md
```

## 已实现的 Provider 适配器

| Provider | 支持模型 | 认证方式 | 状态 |
|----------|---------|---------|------|
| DeepSeek | deepseek-v4-pro, deepseek-chat, DeepSeek-V3.2, DeepSeek-R1 | User Token | ✅ |
| GLM | GLM-5 | Refresh Token | ✅ |
| Kimi | Kimi-K2.6, Kimi-K2.5 | JWT Token | ✅ |
| MiniMax | MiniMax-M2.5, MiniMax-M2.7 | JWT Token + RealUserID | ✅ |
| Mimo | MiMo-V2.5-Pro, MiMo-V2.5, MiMo-V2-Flash | Service Token + User ID + PH Token | ✅ |
| Perplexity | Auto, Turbo, PPLX-Pro, GPT-5, Gemini-2.5-Pro, Claude-Sonnet-4 | Session Token | ✅ |
| Qwen | Qwen3, Qwen3-Max, Qwen3-Plus, Qwen3-Flash | SSO Ticket | ✅ |
| Qwen-AI | Qwen3.6-Plus, Qwen3.5-Plus, Qwen3.5-Omni-Plus | JWT Token + Cookies | ✅ |
| Zai | GLM-5-Turbo, glm-5, glm-4.7 | JWT Token | ✅ |

## 待实现功能

由于原项目规模较大 (272 个 TS 文件)，以下高级功能需要后续完善：

- [ ] 流式响应 (SSE)
- [ ] Tool Calling / Function Calling 完整支持
- [ ] OAuth 认证流程
- [ ] 桌面应用 UI
- [ ] 会话管理增强
- [ ] 上下文管理
- [ ] 请求重试和故障转移增强
- [ ] Challenge/Response 验证 (如 DeepSeek 的 PoW)

## License

MIT
