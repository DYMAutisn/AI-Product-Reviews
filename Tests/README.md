# 独立真实 JSON 网络离线测试

## 运行与实际结果

在项目根目录运行：

```powershell
& '.\AIReviewMod\Tests\run-real-json-tests.ps1'
```

2026-12-12 实际执行结果：**60 checks, 0 failures**。脚本调用 Windows 内置 .NET Framework 4 C# 编译器，没有 dotnet restore / NuGet / 联网操作。产物与完整逐项结果在 [results.txt](Artifacts/results.txt)，捕获的真正上传字节解码后保存为 [captured-request.json](Artifacts/captured-request.json)。

## 测试边界

- 编译真实生产 `Network/AiHttpClient.cs`、`Network/AiJsonCodec.cs`，没有复制或修改生产实现。
- [UnityTransportDouble.cs](UnityTransportDouble.cs) 仅替换 Unity HTTP API：捕获 URL/方法/头/字节、返回给定状态和响应原文、记录 Dispose。没有实现 JsonUtility，没有 JSON 解析或反射伪造业务对象，没有 socket。
- 请求体先由真实 codec 序列化，再通过独立框架解析器 `System.Web.Script.Serialization.JavaScriptSerializer` 和生产 `Decode` 双重验证；角色、空字符串、中文、引号、反斜杠、换行、控制字符、代理对 emoji 均逐字 roundtrip。
- Fixtures 全部为**人工构造的协议形状样本**，不是从服务端捕获，不代表联网验证。DeepSeek 模型列表含 object/data/id/object/owned_by；聊天含 id/object/created/model/choices/message/finish_reason/usage；reasoner 含 reasoning_content 与最终 content。
- 仅使用 `offline-fixture-not-a-real-key` 测试常量。不读取用户配置、key、环境变量凭据或聊天记录。

## 已执行覆盖

1. Chat 协程完整请求流程、独立解析上传 JSON、200 DeepSeek 形状成功响应。
2. POST Content-Type、Authorization 测试常量、超时、禁止重定向、回调一次和 Dispose。
3. GET 模型列表 URL、无上传体、真实模型 ID 去重排序与非法/测试凭据条目过滤。
4. reasoner 只返回最终 content，不把 reasoning_content 当正文。
5. 非法 JSON：截断、尾逗号、重复字段、前导零、NaN、尾随垃圾、裸换行、孤立代理项。
6. json_parse_error / missing_data / missing_choices / invalid_response / response_limit 的实际区分。
7. 5000 项真实 JSON 模型列表可接受；100001 项及超过 16 Mi 字符响应可正确限制。
8. HTTP 422 JSON 校验、模型、消息结构、参数类别；未知理由保留“可能”措辞；不回显测试凭据。
9. 传输错误与 HTTP 错误区分。

## 网络 bug 根因：事实与推测分开

### 可以证明的事实

旧 `Network/OfflineTests.cs.txt` 第 7–27 行定义假的 `JsonUtility`：`ToJson` 第 12 行恒返回 `{}`，`FromJson` 根据静态字段反射制造对象而不解析 `value`。因此旧测试所谓通过**不能证明请求是有效完整 JSON，也不能证明真实响应能解析**；这是可以直接阅读源代码核实的测试盲区，不是服务器根因证据。

新测试实际捕获的请求包含非空 `model`、完整 `messages` 与 boolean `stream:false`，经独立 JSON 实现成功解析；DeepSeek 形状响应通过生产 codec 实际解析。所有 60 项通过的原始执行证据已保存。

### 422 是否只是推测？

**本次没有真实服务返回 422 的实测证据，因此“用户故障就是 HTTP 422，且由某字段/JsonUtility 引起”的说法仍然只是推测，不能下定论。**

注入人工 422 样本只能证明：若传输返回该状态和该 JSON，客户端保留 422/http_error 并给出安全分类；不能证明服务曾返回该状态，不能证明模型/消息/参数是哪项出错。HTTP 422 自身也不唯一对应序列化问题。

### 未验证边界

- 没有真实 Unity JsonUtility 行为复现，故没有证明旧 JsonUtility 在实际 Unity 中必然生成坏 JSON。
- 没有真实 UnityWebRequest/TLS/代理/网络/服务端/账号权限测试。
- 没有验证用户当前部署 DLL 是否即最新版本。
- 没有读取实际 key 或实际服务端错误响应，也没有验证真实端点的兼容性。
- 不支持将离线样本通过宣称为真实连通成功。进一步确认根因需要经授权获取不含密钥的实际 HTTP 状态、完整安全诊断类别及部署版本等证据。
