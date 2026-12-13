using System;
using System.Collections;
using System.Text;
using System.Collections.Generic;
using UnityEngine.Networking;

namespace AIReviewMod.Network
{
    // URL may be a base address or a complete chat completions endpoint.
    public sealed class AiClientSettings
    {
        public string Url;
        public string ApiKey;
        public string Model;
        public int TimeoutSeconds = 60;
    }

    public sealed class AiChatMessage
    {
        public string Role;
        public string Content;
        public AiChatMessage(string role, string content) { Role = role; Content = content; }
    }

    public sealed class AiCallResult
    {
        public bool Success;
        public string Content;
        public string ErrorCode;
        public string ErrorMessage;
        public long HttpStatus;
    }

    public sealed class AiModelListResult
    {
        public bool Success;
        public string[] Models;
        public string ErrorCode;
        public string ErrorMessage;
        public long HttpStatus;
    }

    public sealed class AiHttpClient
    {
        public const string BuildVersion = "network-json-20261212.1";

        // Runs on Unity's main thread; stopping the coroutine suppresses the callback.
        public IEnumerator ListModels(AiClientSettings settings, Action<AiModelListResult> callback)
        {
            if (callback == null) throw new ArgumentNullException("callback");
            Uri uri;
            string invalid = ValidateEndpoint(settings, true, out uri);
            if (invalid != null) { callback(ModelFail("configuration", invalid, 0)); yield break; }
            string key = settings.ApiKey;
            int timeout = settings.TimeoutSeconds;
            using (UnityWebRequest request = new UnityWebRequest(uri.AbsoluteUri, "GET"))
            {
                request.downloadHandler = new DownloadHandlerBuffer();
                request.SetRequestHeader("Authorization", "Bearer " + key);
                request.timeout = timeout;
                request.redirectLimit = 0;
                yield return request.SendWebRequest();
                long status = request.responseCode;
                if (request.isNetworkError || request.isHttpError || status < 200 || status >= 300)
                {
                    callback(ModelFail(status > 0 ? "http_error" : "transport_error", status > 0 ? HttpErrorDescription(status, request.downloadHandler.text) : "网络请求失败或超时。请检查网络、TLS 和超时设置。", status));
                    yield break;
                }
                callback(ParseModelList(request.downloadHandler.text, key, status));
            }
        }

        private const int MaxModelsBodyChars = 16 * 1024 * 1024;
        private const int MaxModelEntries = 100000;

        public static AiModelListResult ParseModelList(string body, string key, long status)
        {
            if (body != null && body.Length > MaxModelsBodyChars)
                return ModelFail("response_limit", "模型列表响应实际超过 16 Mi 字符限制。", status);
            Dictionary<string, object> response;
            try { response = AiJsonCodec.Decode(body) as Dictionary<string, object>; }
            catch (ArgumentNullException) { return ModelFail("json_parse_error", "模型列表响应为空，无法解析 JSON。", status); }
            catch (FormatException) { return ModelFail("json_parse_error", "模型列表响应不是严格有效的 JSON。", status); }
            if (response == null) return ModelFail("invalid_response", "模型列表 JSON 根节点必须为对象。", status);
            object raw;
            if (!response.TryGetValue("data", out raw)) return ModelFail("missing_data", "模型列表 JSON 缺少 data 字段。", status);
            List<object> data = raw as List<object>;
            if (data == null) return ModelFail("invalid_response", "模型列表 data 必须为数组。", status);
            if (data.Count > MaxModelEntries) return ModelFail("response_limit", "模型列表实际超过 100000 条限制。", status);
            var ids = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (object entry in data)
            {
                Dictionary<string, object> item = entry as Dictionary<string, object>;
                string id = item != null && item.TryGetValue("id", out raw) ? raw as string : null;
                if (String.IsNullOrWhiteSpace(id) || id.Length > 512 || id != id.Trim()) continue;
                if (!String.IsNullOrEmpty(key) && (id == key || (key.Length >= 8 && id.IndexOf(key, StringComparison.Ordinal) >= 0))) continue;
                bool valid = true;
                foreach (char c in id) if (Char.IsControl(c) || Char.IsWhiteSpace(c)) { valid = false; break; }
                if (valid && seen.Add(id)) ids.Add(id);
            }
            if (data.Count > 0 && ids.Count == 0)
                return ModelFail("invalid_response", "模型列表没有可用的模型 ID（非法或疑似凭据条目已过滤）。", status);
            ids.Sort(StringComparer.Ordinal);
            return new AiModelListResult { Success = true, Models = ids.ToArray(), HttpStatus = status };
        }

        public static AiCallResult ParseChatResponse(string body, long status)
        {
            if (body != null && body.Length > MaxModelsBodyChars)
                return Fail("response_limit", "聊天响应实际超过 16 Mi 字符限制。", status);
            Dictionary<string, object> root;
            try { root = AiJsonCodec.Decode(body) as Dictionary<string, object>; }
            catch (ArgumentNullException) { return Fail("json_parse_error", "聊天响应为空，无法解析 JSON。", status); }
            catch (FormatException) { return Fail("json_parse_error", "聊天响应不是严格有效的 JSON。", status); }
            object raw;
            if (root == null) return Fail("invalid_response", "聊天响应 JSON 根节点必须为对象。", status);
            if (!root.TryGetValue("choices", out raw)) return Fail("missing_choices", "聊天响应 JSON 缺少 choices 字段。", status);
            List<object> choices = raw as List<object>;
            Dictionary<string, object> choice = choices != null && choices.Count > 0 ? choices[0] as Dictionary<string, object> : null;
            Dictionary<string, object> message = choice != null && choice.TryGetValue("message", out raw) ? raw as Dictionary<string, object> : null;
            string content = message != null && message.TryGetValue("content", out raw) ? raw as string : null;
            if (content == null) return Fail("invalid_response", "服务端返回的响应不是可用的 chat completions 文本格式。", status);
            return new AiCallResult { Success = true, Content = content, HttpStatus = status };
        }
        private static AiModelListResult ModelFail(string code, string description, long status)
        {
            return new AiModelListResult { Success = false, ErrorCode = code, ErrorMessage = description, HttpStatus = status };
        }

        // Invoke via MonoBehaviour.StartCoroutine on Unity's main thread. The callback
        // fires once on normal completion; stopping the coroutine suppresses it.
        public IEnumerator Chat(AiClientSettings settings, AiChatMessage[] messages, Action<AiCallResult> callback)
        {
            if (callback == null) throw new ArgumentNullException("callback");
            Uri uri;
            string invalid = Validate(settings, messages, out uri);
            if (invalid != null)
            {
                callback(Fail("configuration", invalid, 0));
                yield break;
            }
            // Snapshot mutable settings so caller changes during the request do not
            // change the credentials or the error-redaction policy mid-flight.
            string key = settings.ApiKey;
            string model = settings.Model;
            int timeout = settings.TimeoutSeconds;
            string[] roles = new string[messages.Length];
            string[] contents = new string[messages.Length];
            for (int i = 0; i < messages.Length; i++) { roles[i] = messages[i].Role; contents[i] = messages[i].Content; }
            string json;
            try { json = AiJsonCodec.EncodeChatRequest(model, roles, contents); }
            catch (ArgumentException) { callback(Fail("configuration", "模型或消息包含无效 Unicode 字符。", 0)); yield break; }
            using (UnityWebRequest request = new UnityWebRequest(uri.AbsoluteUri, "POST"))
            {
                request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                request.downloadHandler = new DownloadHandlerBuffer();
                request.SetRequestHeader("Content-Type", "application/json");
                request.SetRequestHeader("Authorization", "Bearer " + key);
                request.timeout = timeout;
                // Never forward credentials to a redirect target.
                request.redirectLimit = 0;
                yield return request.SendWebRequest();
                long status = request.responseCode;
                if (request.isNetworkError || request.isHttpError || status < 200 || status >= 300)
                {
                    // Do not expose Unity error text, URL, response body or exception
                    // text: a server/proxy may echo credentials into any of them.
                    string code = status > 0 ? "http_error" : "transport_error";
                    string description = status > 0
                        ? HttpErrorDescription(status, request.downloadHandler.text)
                        : "网络请求失败或超时。请检查网络、TLS 和超时设置。";
                    callback(Fail(code, description, status));
                    yield break;
                }
                callback(ParseChatResponse(request.downloadHandler.text, status));
            }
        }

        // Sends a real, minimal chat completion; it is not a passive health check.
        public IEnumerator TestConnection(AiClientSettings settings, Action<AiCallResult> callback)
        {
            return Chat(settings, new AiChatMessage[] { new AiChatMessage("user", "Reply with OK.") }, callback);
        }

        private static string Validate(AiClientSettings settings, AiChatMessage[] messages, out Uri uri)
        {
            string invalid = ValidateEndpoint(settings, false, out uri);
            if (invalid != null) return invalid;
            if (String.IsNullOrWhiteSpace(settings.Model)) return "模型名称不能为空。";
            if (messages == null || messages.Length == 0) return "至少需要一条消息。";
            foreach (AiChatMessage message in messages)
                if (message == null || (message.Role != "system" && message.Role != "user" && message.Role != "assistant") || message.Content == null)
                    return "消息角色必须是 system、user 或 assistant，且内容不能为 null。";
            return null;
        }

        public static bool TryGetEndpoints(AiClientSettings settings, out string chat, out string models, out string error)
        {
            chat = models = null;
            Uri chatUri, modelsUri;
            error = NormalizeEndpoint(settings, false, out chatUri);
            if (error == null) error = NormalizeEndpoint(settings, true, out modelsUri);
            else modelsUri = null;
            if (error != null) return false;
            // A URL path may itself contain credentials. Never display it in previews.
            string key = settings.ApiKey;
            string decoded = Uri.UnescapeDataString(chatUri.AbsoluteUri);
            if (!String.IsNullOrEmpty(key) && decoded.IndexOf(key, StringComparison.Ordinal) >= 0)
            { error = "URL 中疑似包含 API key，不能显示端点预览；请把凭据仅填在 API key 字段。"; return false; }
            chat = chatUri.AbsoluteUri; models = modelsUri.AbsoluteUri;
            return true;
        }

        private static string ValidateEndpoint(AiClientSettings settings, bool models, out Uri uri)
        {
            string error = NormalizeEndpoint(settings, models, out uri);
            if (error != null) return error;
            if (String.IsNullOrWhiteSpace(settings.ApiKey) || settings.ApiKey.IndexOf('\r') >= 0 || settings.ApiKey.IndexOf('\n') >= 0) return "API key 为空或格式无效。";
            if (settings.TimeoutSeconds < 1 || settings.TimeoutSeconds > 600) return "超时必须为 1–600 秒。";
            return null;
        }

        private static string NormalizeEndpoint(AiClientSettings settings, bool models, out Uri uri)
        {
            uri = null;
            if (settings == null) return "未提供客户端配置。";
            if (String.IsNullOrWhiteSpace(settings.Url) || !Uri.TryCreate(settings.Url, UriKind.Absolute, out uri)) return "端点 URL 无效。";
            if ((uri.Scheme != Uri.UriSchemeHttps && !(uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback)) ||
                !String.IsNullOrEmpty(uri.UserInfo) || !String.IsNullOrEmpty(uri.Query) || !String.IsNullOrEmpty(uri.Fragment))
                return "端点必须为 HTTPS（本机回环允许 HTTP），且不能包含用户信息、查询参数或片段。";
            // Validate the original URI first: constructing a new path must not discard
            // a forbidden query, fragment or userinfo before the security checks.
            string path = uri.AbsolutePath.TrimEnd('/');
            if (path.IndexOf("//", StringComparison.Ordinal) >= 0)
                return "端点路径包含重复斜杠，请使用单个路径分隔符。";
            // Strip exactly one recognized endpoint, preserving the gateway prefix.
            string[] suffixes = { "/chat/completions", "/models" };
            foreach (string suffix in suffixes)
                if (path.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                { path = path.Substring(0, path.Length - suffix.Length); break; }
            // Reject malformed repetition rather than silently sending credentials to
            // a guessed route (including chat/completions/models and v1/v1).
            string lower = path.ToLowerInvariant();
            if (lower.IndexOf("/chat/completions", StringComparison.Ordinal) >= 0 ||
                lower.EndsWith("/models", StringComparison.Ordinal) ||
                lower.IndexOf("/models/", StringComparison.Ordinal) >= 0 ||
                lower.IndexOf("/v1/v1", StringComparison.Ordinal) >= 0 || path.IndexOf("//", StringComparison.Ordinal) >= 0)
                return "端点路径包含重复或嵌套的 API 尾缀。请填写基础路径或单个 chat/completions、models 端点。";
            if (path.Length == 0 && uri.AbsolutePath.Trim('/').Length == 0) path = "/v1";
            path += models ? "/models" : "/chat/completions";
            UriBuilder builder = new UriBuilder(uri);
            builder.Path = path;
            uri = builder.Uri;
            return null;
        }

        private static string BadRequestDescription(long status, string body)
        {
            string prefix = "HTTP " + status + "：";
            const string protocol = "本客户端仅支持 OpenAI Chat Completions 文本协议（非 Responses/Anthropic/Gemini 原生协议）；同 URL/Key 在 DSH 可用不代表其协议与请求参数相同。";
            string reason = null;
            if (body != null && body.Length <= 65536)
            {
                Dictionary<string, object> parsed = null;
                try { parsed = AiJsonCodec.Decode(body) as Dictionary<string, object>; } catch (FormatException) { }
                object raw;
                if (parsed != null && (parsed.TryGetValue("error", out raw) || parsed.TryGetValue("detail", out raw)))
                {
                    // Inspect fields only for classification; never echo server-controlled values.
                    StringBuilder fields = new StringBuilder();
                    CollectErrorText(raw, fields, 0);
                    string text = fields.ToString().ToLowerInvariant();
                    if (text.Contains("context_length") || text.Contains("maximum context") || text.Contains("too many tokens"))
                        reason = "上下文或令牌数超过服务端限制；请缩短消息或更换模型。";
                    else if (text.Contains("model_not_found") || text.Contains("invalid_model") || text.Contains("model") && (text.Contains("not found") || text.Contains("does not exist") || text.Contains("not supported")))
                        reason = "模型名称无效、不可用或不支持此端点；请使用模型列表的完整 ID（包括供应商前缀）。";
                    else if (text.Contains("unsupported_parameter") || text.Contains("unknown parameter") || text.Contains("unrecognized") || text.Contains("extra_forbidden"))
                        reason = "服务端拒绝请求参数，可能不支持 model/messages/stream 字段；请检查兼容接口。";
                    else if (text.Contains("messages") || text.Contains("role") || text.Contains("content"))
                        reason = "服务端不接受当前消息结构、角色或文本内容；请检查模型与聊天协议。";
                    else if (text.Contains("api_key") || text.Contains("authentication") || text.Contains("unauthorized"))
                        reason = "服务端报告凭据或认证格式无效；请核对该服务所需的认证方式。";
                    else if (text.Contains("json") || text.Contains("invalid_request") || text.Contains("validation"))
                        reason = "服务端请求校验失败；请检查端点与协议，不能据此认定是密钥错误。";
                }
            }
            return prefix + (reason ?? "服务端拒绝请求；可能是 URL、模型 ID、参数或协议不兼容。") + protocol;
        }

        private static void CollectErrorText(object value, StringBuilder text, int depth)
        {
            if (depth > 8 || text.Length >= 65536) return;
            string str = value as string;
            if (str != null) { text.Append(' '); text.Append(str); return; }
            var map = value as Dictionary<string, object>;
            if (map != null) foreach (var pair in map) { text.Append(' '); text.Append(pair.Key); CollectErrorText(pair.Value, text, depth + 1); }
            var list = value as List<object>;
            if (list != null) foreach (object entry in list) CollectErrorText(entry, text, depth + 1);
        }
        public static string HttpErrorDescription(long status, string body)
        {
            if (status == 400 || status == 422) return BadRequestDescription(status, body);
            string hint;
            switch (status)
            {
                case 400: hint = "请求格式无效，检查模型与服务商 API 格式"; break;
                case 401: hint = "身份验证失败，检查 API Key"; break;
                case 403: hint = "访问被拒绝，检查密钥权限及服务商限制"; break;
                case 404: hint = "端点或模型未找到，检查完整 URL 和模型名称"; break;
                case 408: hint = "服务端请求超时"; break;
                case 429: hint = "请求过于频繁或服务端限制请求"; break;
                case 500: case 502: case 503: case 504: hint = "服务端出现错误或暂时不可用"; break;
                default: hint = "检查端点、模型、凭据及服务端状态"; break;
            }
            return "HTTP " + status + "：" + hint + "。";
        }

        private static AiCallResult Fail(string code, string description, long status)
        {
            return new AiCallResult { Success = false, ErrorCode = code, ErrorMessage = description, HttpStatus = status };
        }
    }
}
