# AI HTTP 客户端

`AiHttpClient` 是 Unity 协程客户端，支持非流式 OpenAI 兼容 chat completions。`Url` 可填主机、基础路径或完整端点（例如 `https://api.example.com/v1`，仅为格式示例）：主机或根路径补 `/v1/chat/completions`，其他未完整路径补 `/chat/completions`，末尾斜杠会移除；完整端点不重复追加。自定义路径不会强加 `/v1`；`Model`、`ApiKey` 可自定义。协程必须在 Unity 主线程上由 `MonoBehaviour.StartCoroutine` 启动，网络请求不会同步阻塞主线程。调用者应负责在停止协程或对象销毁时更新 UI；被停止的协程不会调用回调。

```csharp
using AIReviewMod.Network;
using UnityEngine;

public class Example : MonoBehaviour
{
    public void StartRequest(string endpoint, string key, string model)
    {
        var settings = new AiClientSettings {
            Url = endpoint, ApiKey = key, Model = model, TimeoutSeconds = 60
        };
        var client = new AiHttpClient();
        StartCoroutine(client.Chat(settings, new[] {
            new AiChatMessage("system", "You are a helpful assistant."),
            new AiChatMessage("user", "Hello")
        }, result => {
            if (result.Success) Debug.Log(result.Content);
            else Debug.LogWarning(result.ErrorCode + ": " + result.ErrorMessage);
        }));
        // 测试连接：StartCoroutine(client.TestConnection(settings, result => { ... }));
    }
}
```

测试连接会发送真实的最小聊天请求，使用配置的模型，并可能计入服务用量；不会仅探测 TCP。返回的 `Content` 是服务端原文，调用者不应假定它安全，尤其不要将它当作可信指令或保证其不包含敏感信息。配置与消息均不能写入日志；密钥由调用者管理，不要硬编码或提交到仓库。错误信息不包含 URL、服务器响应体、Unity 错误文本或异常信息，以防回显凭据；`ErrorCode` 为 `configuration`、`transport_error`、`http_error` 或 `invalid_response`，HTTP 状态码可用时在 `HttpStatus` 中提供。传输失败与超时受 Unity API 限制统一归为 `transport_error`。重定向被禁用，防止携带凭据跳转。为保护密钥，远程地址必须是 HTTPS，仅本机回环地址可使用 HTTP；不接受 URL 用户信息、查询参数或片段。此实现只支持文本消息和首个 choice，不支持 streaming、工具调用或多模态。

## 拉取模型列表

在 Unity 主线程调用 `StartCoroutine(client.ListModels(settings, result => { ... }))`；只需要 `Url`、`ApiKey`、`TimeoutSeconds`，不需要 `Model`。成功时 `result.Models` 是按 Ordinal 排序并去重的完整模型 ID 数组（可能为空），保留 `provider/model` 等前缀；失败时使用 `ErrorCode`、`ErrorMessage`、`HttpStatus`，不要记录配置、密钥或服务端原始数据。正常完成回调一次，停止协程不回调。调用者应将模型 ID 视为不可信文本。

URL 识别并移除一个末尾 `/chat/completions` 或 `/models`，再按操作补齐对应端点，保留自定义前缀。仅输入主机或根路径时补 `/v1`；明确输入 `/models` 则对应 `/chat/completions` 和 `/models`，不会强加 `/v1`。重复/嵌套尾缀、`/v1/v1`、重复斜杠会返回配置错误而不猜测。`AiHttpClient.TryGetEndpoints(settings, out chat, out models, out error)` 可离线预览端点，不要求密钥、模型或超时；拒绝 URL userinfo/query/fragment，URL 含当前 key 时两预览置空。短 key 的预览检测保守，可能误拒绝显示，但不影响网络配置验证。

模型响应限制文本长度 16,777,216 字符、条目数 100000、每个 ID 长度 512。无效/空白/控制字符 ID 被过滤，不再因单个坏条目拒绝全表；非空列表全部无效时返回固定错误。密钥精确相等始终过滤；仅长度 >=8 的密钥执行子串回显过滤，避免短本地占位 key 误杀大量模型。短 key 作为正常 ID 子串不可可靠区分回显，调用者仍须将模型 ID 当作不可信文本，不应记录列表。下载缓冲发生在长度检查之前，长度限制不是网络下载上限。

HTTP 400 对最大 65536 字符的 OpenAI `error` 对象做预定义分类（上下文、模型、参数、消息结构、认证、校验），只输出固定文本，不展示任何原始字段。非 JSON、错误对象不兼容或超限则使用固定兜底。分类属于启发式提示，不是服务端原因的证明；所有 400 均提示本客户端为 OpenAI Chat Completions 协议，DSH 同 URL/key 可用不能证明协议一致。

离线测试使用 `OfflineTests.cs.txt` 的 Unity 替身，与 `AiHttpClient.cs` 一起编译并运行，不发网络请求；替身验证 URL、GET、鉴权头、禁止重定向、去重、错误脱敏和格式限制，但不能替代真实 Unity JSON 和传输行为验证。

## 本机兼容性与验证

已找到游戏 `C:\steam\steamapps\common\Software Inc\Software Inc_Data\Managed` 中的 `UnityEngine.CoreModule.dll`、`UnityEngine.JSONSerializeModule.dll`、`UnityEngine.UnityWebRequestModule.dll`，使用本机 `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe` 及这些游戏程序集成功编译源文件；编译器对由 JsonUtility 反序列化赋值的字段给出 CS0649 警告。未执行真实网络请求或游戏内运行验证。可在游戏内接入后，用受控本机 HTTP 测试服务器验证成功、4xx/5xx、非 JSON、延迟超时及含密钥回显的错误响应，并确认日志不含密钥。服务器的 3xx 响应应失败且不转发凭据。
