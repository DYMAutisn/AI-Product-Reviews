# 游戏内界面接入

由游戏 ModBehaviour 宿主在 Unity 主线程的持久 GameObject 上添加一次 `AIReviewMod.UI.ReviewWindow` 组件，并在宿主销毁时销毁该组件。F8 切换窗口；标题栏可拖动。宿主订阅 `OnReviewRequested`，捕获当前产品并发起评测；通过 `GetSettings()` 取得网络配置快照，通过 `ShowReview(string)` 展示评测内容并打开窗口，或用 `SetVisible(bool)` 控制显示。这些接口须在主线程调用；评测的状态和失败信息也可传给 `ShowReview`。宿主应防止重复并发评测并在卸载时停止请求。示例：

```csharp
var window = gameObject.AddComponent<AIReviewMod.UI.ReviewWindow>();
window.OnReviewRequested += () => {
    var settings = window.GetSettings();
    // 宿主自行获取产品、开始异步评测，完成时调用 window.ShowReview(text)。
};
```

输入 OpenAI 兼容 API 主机、基础路径或完整 chat completions 端点、API Key 和模型后（主机自动补 `/v1/chat/completions`，其他基础路径补 `/chat/completions`，不强加 `/v1`），点击保存配置；配置位于 `Application.persistentDataPath/AIReviewMod/settings.json`，由 Unity 确定游戏独立数据目录。**API Key 在文件中明文存储，不是加密或安全凭据库**；有本机文件访问权限的其他用户或程序可能读取，备份/分享时不要包含该文件。不要记录配置或 Key 到日志。测试连接仅在点击时发送真实的最小聊天请求，可能消耗服务用量；远程仅支持 HTTPS，本机回环允许 HTTP。测试错误显示网络模块的安全提示，不显示服务端响应体或异常细节。

模型支持手动输入；也可主动点击“拉取模型列表”，F8 窗口点击列表选择，设置面板用上一个/下一个模型按钮选择。仅在点击时请求，使用当前未保存的地址和密钥；修改地址或密钥后旧列表不可选，需重新拉取。拉取状态和错误显示在界面中，列表失败不影响手动输入。模型列表为服务端不可信内容，界面过滤控制字符、富文本标记及包含当前密钥的条目；并限制显示数量。

实际游戏内窗口、输入焦点、网络通信和跨次启动持久化仍需验证。
