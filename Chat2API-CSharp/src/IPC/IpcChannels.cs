namespace Chat2API.IPC;

/// <summary>
/// IPC Channel Definitions - Maps to Electron IPC channels for Web API compatibility
/// </summary>
public static class IpcChannels
{
    // Proxy Service Channels
    public const string ProxyStart = "proxy:start";
    public const string ProxyStop = "proxy:stop";
    public const string ProxyGetStatus = "proxy:getStatus";
    public const string ProxyStatusChanged = "proxy:statusChanged";
    public const string ProxyGetStatistics = "proxy:getStatistics";
    public const string ProxyResetStatistics = "proxy:resetStatistics";

    // Configuration Channels
    public const string ConfigGet = "config:get";
    public const string ConfigUpdate = "config:update";
    public const string ConfigChanged = "config:changed";

    // Store Channels
    public const string StoreGet = "store:get";
    public const string StoreSet = "store:set";
    public const string StoreDelete = "store:delete";
    public const string StoreClearAll = "store:clearAll";
    public const string StoreInitError = "store:initError";
    public const string StoreRetryInit = "store:retryInit";

    // Provider Channels
    public const string ProvidersGetAll = "providers:getAll";
    public const string ProvidersGetBuiltin = "providers:getBuiltin";
    public const string ProvidersAdd = "providers:add";
    public const string ProvidersUpdate = "providers:update";
    public const string ProvidersDelete = "providers:delete";
    public const string ProvidersCheckStatus = "providers:checkStatus";
    public const string ProvidersCheckAllStatus = "providers:checkAllStatus";
    public const string ProvidersDuplicate = "providers:duplicate";
    public const string ProvidersExport = "providers:export";
    public const string ProvidersImport = "providers:import";
    public const string ProvidersSyncModels = "providers:syncModels";
    public const string ProvidersUpdateModels = "providers:updateModels";
    public const string ProvidersGetEffectiveModels = "providers:getEffectiveModels";
    public const string ProvidersAddCustomModel = "providers:addCustomModel";
    public const string ProvidersRemoveModel = "providers:removeModel";
    public const string ProvidersResetModels = "providers:resetModels";

    // Account Channels
    public const string AccountsGetAll = "accounts:getAll";
    public const string AccountsGetById = "accounts:getById";
    public const string AccountsGetByProvider = "accounts:getByProvider";
    public const string AccountsAdd = "accounts:add";
    public const string AccountsUpdate = "accounts:update";
    public const string AccountsDelete = "accounts:delete";
    public const string AccountsValidate = "accounts:validate";
    public const string AccountsValidateToken = "accounts:validateToken";
    public const string AccountsGetCredits = "accounts:getCredits";
    public const string AccountsClearChats = "accounts:clearChats";

    // OAuth Channels
    public const string OAuthStartLogin = "oauth:startLogin";
    public const string OAuthCancelLogin = "oauth:cancelLogin";
    public const string OAuthCallback = "oauth:callback";
    public const string OAuthLoginWithToken = "oauth:loginWithToken";
    public const string OAuthValidateToken = "oauth:validateToken";
    public const string OAuthRefreshToken = "oauth:refreshToken";
    public const string OAuthGetStatus = "oauth:getStatus";
    public const string OAuthProgress = "oauth:progress";
    public const string OAuthStartInAppLogin = "oauth:startInAppLogin";
    public const string OAuthCancelInAppLogin = "oauth:cancelInAppLogin";
    public const string OAuthInAppLoginStatus = "oauth:inAppLoginStatus";

    // Log Channels
    public const string LogsGet = "logs:get";
    public const string LogsGetStats = "logs:getStats";
    public const string LogsGetTrend = "logs:getTrend";
    public const string LogsGetAccountTrend = "logs:getAccountTrend";
    public const string LogsClear = "logs:clear";
    public const string LogsExport = "logs:export";
    public const string LogsGetById = "logs:getById";
    public const string LogsNewLog = "logs:newLog";

    // Request Log Channels
    public const string RequestLogsGet = "requestLogs:get";
    public const string RequestLogsGetById = "requestLogs:getById";
    public const string RequestLogsGetStats = "requestLogs:getStats";
    public const string RequestLogsGetTrend = "requestLogs:getTrend";
    public const string RequestLogsClear = "requestLogs:clear";
    public const string RequestLogsNew = "requestLogs:new";

    // Statistics Channels
    public const string StatisticsGet = "statistics:get";
    public const string StatisticsGetToday = "statistics:getToday";

    // App Channels
    public const string AppGetVersion = "app:getVersion";
    public const string AppCheckUpdate = "app:checkUpdate";
    public const string AppDownloadUpdate = "app:downloadUpdate";
    public const string AppInstallUpdate = "app:installUpdate";
    public const string AppUpdateChecking = "app:updateChecking";
    public const string AppUpdateAvailable = "app:updateAvailable";
    public const string AppUpdateNotAvailable = "app:updateNotAvailable";
    public const string AppUpdateProgress = "app:updateProgress";
    public const string AppUpdateDownloaded = "app:updateDownloaded";
    public const string AppUpdateError = "app:updateError";
    public const string AppGetUpdateStatus = "app:getUpdateStatus";
    public const string AppMinimize = "app:minimize";
    public const string AppMaximize = "app:maximize";
    public const string AppClose = "app:close";
    public const string AppShowWindow = "app:showWindow";
    public const string AppHideWindow = "app:hideWindow";
    public const string AppOpenExternal = "app:openExternal";

    // Prompt Channels
    public const string PromptsGetAll = "prompts:getAll";
    public const string PromptsGetBuiltin = "prompts:getBuiltin";
    public const string PromptsGetCustom = "prompts:getCustom";
    public const string PromptsGetById = "prompts:getById";
    public const string PromptsAdd = "prompts:add";
    public const string PromptsUpdate = "prompts:update";
    public const string PromptsDelete = "prompts:delete";
    public const string PromptsGetByType = "prompts:getByType";

    // Session Channels
    public const string SessionGetConfig = "session:getConfig";
    public const string SessionUpdateConfig = "session:updateConfig";
    public const string SessionGetAll = "session:getAll";
    public const string SessionGetActive = "session:getActive";
    public const string SessionGetById = "session:getById";
    public const string SessionGetByAccount = "session:getByAccount";
    public const string SessionGetByProvider = "session:getByProvider";
    public const string SessionDelete = "session:delete";
    public const string SessionClearAll = "session:clearAll";
    public const string SessionCleanExpired = "session:cleanExpired";

    // Management API Channels
    public const string ManagementApiGetConfig = "managementApi:getConfig";
    public const string ManagementApiUpdateConfig = "managementApi:updateConfig";
    public const string ManagementApiGenerateSecret = "managementApi:generateSecret";

    // Context Management Channels
    public const string ContextManagementGetConfig = "contextManagement:getConfig";
    public const string ContextManagementUpdateConfig = "contextManagement:updateConfig";
}

/// <summary>
/// IPC Request/Response DTOs
/// </summary>
public class IpcRequest<T>
{
    public string Channel { get; set; } = "";
    public T? Payload { get; set; }
}

public class IpcResponse<T>
{
    public bool Success { get; set; }
    public T? Data { get; set; }
    public string? Error { get; set; }
}

public class IpcEvent<T>
{
    public string Channel { get; set; } = "";
    public T? Payload { get; set; }
}
