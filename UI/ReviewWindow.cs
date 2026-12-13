using System;
using System.IO;
using System.Collections;
using AIReviewMod.Network;
using AIReviewMod.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AIReviewMod.UI
{
    // Attach once to a GameObject owned by the mod's ModBehaviour entry point.
    public sealed class ReviewWindow : MonoBehaviour
    {
        [Serializable]
        private sealed class StoredSettings
        {
            public string url = "";
            public string apiKey = "";
            public string model = "";
            public bool autoReplaceNews = false;
            public bool autoGenerateReleaseMediaComments = false;
        }

        private static StoredSettings settings = new StoredSettings();
        private bool optionsOnly;
        private Text optionsStatus;
        private InputField optionsUrl;
        private InputField optionsKey;
        private bool showKey;
        private Button optionsShowKey;
        private InputField optionsModel;
        private bool syncingOptions;
        private Button optionsFetch, optionsPrevious, optionsNext;
        private Text optionsModelStatus;
        private Text optionsEndpointPreview;
        private Toggle optionsAutoNews, optionsAutoReleaseMedia;
        private Text optionsNewsStatus;
        private Button optionsProcessNews, optionsRestoreNews;
        private Vector2 windowScroll;
        private string newsActionStatus = "";
        private static bool fetchingModels;
        private static string[] models = new string[0];
        private static string modelsUrl, modelsKey;
        private static string modelsStatus = "可手动输入模型；拉取后选择。";
        private Vector2 modelsScroll;
        private readonly AiHttpClient client = new AiHttpClient();
        private Rect window = new Rect(80, 80, 580, 620);
        private Vector2 reviewScroll;
        private Vector2 productScroll;
        private SoftwareProduct selectedProduct;
        public SoftwareProduct SelectedProduct { get { return selectedProduct; } }
        private bool visible;
        private static bool testing;
        private static string status = "";
        private static bool settingsLoaded;
        private static ReviewWindow testRunner;
        private string review = "暂无评测内容。";
        private const int WindowId = 176493728;
        private GUISkin reviewSkin;
        private Font reviewFont;
        private bool skinAttempted;
        private bool clearFocus;
        private bool focusWindow;

        // Host supplies product capture and starts its own review request on the main thread.
        public event Action OnReviewRequested;

        private static string SettingsPath
        {
            get { return Path.Combine(Path.Combine(Application.persistentDataPath, "AIReviewMod"), "settings.json"); }
        }

        internal void InitializeOptions(Text statusText, InputField url, InputField key, InputField model, Button save, Button test, Button fetch, Button previous, Button next, Text modelStatus)
        {
            optionsOnly = true;
            optionsStatus = statusText;
            optionsUrl = url; optionsKey = key; optionsModel = model;
            optionsFetch = fetch; optionsPrevious = previous; optionsNext = next; optionsModelStatus = modelStatus;
            SyncOptions();
            url.onValueChanged.AddListener(delegate(string value) { if (!syncingOptions) settings.url = value; });
            key.onValueChanged.AddListener(delegate(string value) { if (!syncingOptions) settings.apiKey = value; });
            model.onValueChanged.AddListener(delegate(string value) { if (!syncingOptions) settings.model = value; });
            save.onClick.AddListener(SaveSettings);
            test.onClick.AddListener(delegate { if (!testing) TestConnection(); });
            fetch.onClick.AddListener(FetchModels);
            previous.onClick.AddListener(delegate { SelectRelativeModel(-1); });
            next.onClick.AddListener(delegate { SelectRelativeModel(1); });
        }

        internal void InitializeEndpointPreview(Text label) { optionsEndpointPreview = label; }

        private static string EndpointPreview()
        {
            string chat, modelList, error;
            if (!AiHttpClient.TryGetEndpoints(GetSettingsSnapshot(), out chat, out modelList, out error))
                return "端点预览：" + error;
            return "Chat：" + chat + "\nModels：" + modelList;
        }

        internal void InitializeKeyVisibility(Button button)
        {
            optionsShowKey = button;
            button.onClick.AddListener(delegate { SetKeyVisibility(!showKey); });
            SetKeyVisibility(false);
        }

        private void SetKeyVisibility(bool show)
        {
            showKey = show;
            if (optionsKey != null)
            {
                optionsKey.contentType = show ? InputField.ContentType.Standard : InputField.ContentType.Password;
                optionsKey.ForceLabelUpdate();
            }
            if (optionsShowKey != null) optionsShowKey.GetComponentInChildren<Text>().text = show ? "隐藏 Key" : "显示 Key";
        }

        internal void InitializeNewsOptions(Toggle automatic, Text newsStatus, Button process, Button restore)
        {
            optionsAutoNews = automatic; optionsNewsStatus = newsStatus;
            optionsProcessNews = process; optionsRestoreNews = restore;
            automatic.isOn = AutoReplaceNewsEnabled;
            automatic.onValueChanged.AddListener(delegate(bool enabled) { if (!syncingOptions) SetAutoReplaceNews(enabled); });
            process.onClick.AddListener(ProcessCurrentNews);
            restore.onClick.AddListener(RestoreNews);
        }

        internal void InitializeReleaseMediaOptions(Toggle automatic)
        {
            optionsAutoReleaseMedia = automatic;
            automatic.isOn = AutoGenerateReleaseMediaCommentsEnabled;
            automatic.onValueChanged.AddListener(delegate(bool enabled)
            {
                if (syncingOptions) return;
                settings.autoGenerateReleaseMediaComments = enabled;
                SaveSettings();
                SyncOptions();
            });
        }

        private void SyncOptions()
        {
            if (!optionsOnly || optionsUrl == null || optionsKey == null || optionsModel == null) return;
            syncingOptions = true;
            try
            {
                if (optionsUrl.text != (settings.url ?? "")) optionsUrl.text = settings.url ?? "";
                if (optionsKey.text != (settings.apiKey ?? "")) optionsKey.text = settings.apiKey ?? "";
                if (optionsModel.text != (settings.model ?? "")) optionsModel.text = settings.model ?? "";
                if (optionsAutoNews != null && optionsAutoNews.isOn != settings.autoReplaceNews) optionsAutoNews.isOn = settings.autoReplaceNews;
                if (optionsAutoReleaseMedia != null && optionsAutoReleaseMedia.isOn != settings.autoGenerateReleaseMediaComments)
                    optionsAutoReleaseMedia.isOn = settings.autoGenerateReleaseMediaComments;
            }
            finally { syncingOptions = false; }
        }

        private void OnEnable() { SetKeyVisibility(false); SyncOptions(); }

        private void Awake()
        {
            EnsureSettingsLoaded();
        }

        private void Update()
        {
            // F8 overlay retired; native options and in-game article buttons are the entry points.
            if (optionsOnly && optionsStatus != null)
            {
                optionsStatus.text = status;
                if (optionsEndpointPreview != null) optionsEndpointPreview.text = EndpointPreview();
                // The F8 window and options panel share settings; keep both views in sync.
                if (optionsUrl != null && !optionsUrl.isFocused && !optionsKey.isFocused && !optionsModel.isFocused) SyncOptions();
                if (optionsFetch != null) optionsFetch.interactable = !fetchingModels;
                bool available = ModelsMatchSettings() && models.Length > 0 && !fetchingModels;
                if (optionsPrevious != null) optionsPrevious.interactable = available;
                if (optionsNext != null) optionsNext.interactable = available;
                if (optionsModelStatus != null) optionsModelStatus.text = ModelsMatchSettings() || fetchingModels ? modelsStatus : "配置已更改，请重新拉取模型列表。";
                var news = NewsReviewService.Instance;
                if (optionsNewsStatus != null) optionsNewsStatus.text = GetNewsStatus();
                if (optionsProcessNews != null) optionsProcessNews.interactable = news != null && !news.IsBusy;
                if (optionsRestoreNews != null) optionsRestoreNews.interactable = news != null && news.BackupCount > 0;
            }
        }

        private void OnGUI()
        {
            if (clearFocus)
            {
                string focused = GUI.GetNameOfFocusedControl();
                if (focused == "AIReview.url" || focused == "AIReview.key" || focused == "AIReview.model" || focused == "AIReview.review")
                    GUI.FocusControl(null);
                clearFocus = false;
            }
            if (!visible) return;
            EnsureSkin();
            GUISkin previousSkin = GUI.skin;
            bool previousEnabled = GUI.enabled;
            try
            {
                if (reviewSkin != null) GUI.skin = reviewSkin;
                if (focusWindow) { GUI.BringWindowToFront(WindowId); focusWindow = false; }
                float maxWidth = Mathf.Max(200, Screen.width - 16);
                float maxHeight = Mathf.Max(200, Screen.height - 16);
                window.width = Mathf.Min(620, maxWidth);
                window.height = Mathf.Min(760, maxHeight);
                window.x = Mathf.Clamp(window.x, 0, Mathf.Max(0, Screen.width - window.width));
                window.y = Mathf.Clamp(window.y, 0, Mathf.Max(0, Screen.height - window.height));
                window = GUI.Window(WindowId, window, DrawWindow, "AI 评测与产品快讯（F8 显示/隐藏）");
            }
            finally { GUI.skin = previousSkin; GUI.enabled = previousEnabled; }
        }

        private void EnsureSkin()
        {
            if (skinAttempted) return;
            skinAttempted = true;
            try
            {
                // Use a private skin: never alter the game's shared IMGUI styles.
                reviewFont = Font.CreateDynamicFontFromOSFont(new string[]
                {
                    "Microsoft YaHei", "SimHei", "SimSun", "Noto Sans CJK SC", "Arial Unicode MS"
                }, 16);
                if (reviewFont == null || !reviewFont.HasCharacter('中'))
                {
                    if (reviewFont != null) Destroy(reviewFont);
                    reviewFont = null;
                    return;
                }
                reviewSkin = Instantiate(GUI.skin);
                reviewSkin.font = reviewFont;
                reviewSkin.label.font = reviewFont;
                reviewSkin.button.font = reviewFont;
                reviewSkin.button.richText = false;
                reviewSkin.textField.font = reviewFont;
                reviewSkin.textArea.font = reviewFont;
                reviewSkin.window.font = reviewFont;
            }
            catch (Exception)
            {
                if (reviewSkin != null) Destroy(reviewSkin);
                if (reviewFont != null) Destroy(reviewFont);
                reviewSkin = null;
                reviewFont = null;
            }
        }

        private void OnDestroy()
        {
            if (reviewSkin != null) Destroy(reviewSkin);
            if (reviewFont != null) Destroy(reviewFont);
        }

        private void DrawWindow(int id)
        {
            GUILayout.BeginVertical();
            windowScroll = GUILayout.BeginScrollView(windowScroll);
            GUILayout.Label("API 地址（远程须 HTTPS；自动补全聊天端点）：");
            GUI.SetNextControlName("AIReview.url");
            settings.url = GUILayout.TextField(settings.url ?? "");
            GUILayout.Label(EndpointPreview());
            GUILayout.BeginHorizontal();
            GUILayout.Label("API Key：");
            bool reveal = GUILayout.Toggle(showKey, "显示 Key", GUILayout.Width(100));
            if (reveal != showKey) { SetKeyVisibility(reveal); GUI.FocusControl(null); }
            GUILayout.EndHorizontal();
            GUI.SetNextControlName("AIReview.key");
            settings.apiKey = showKey ? GUILayout.TextField(settings.apiKey ?? "") : GUILayout.PasswordField(settings.apiKey ?? "", '*');
            GUILayout.Label("模型：");
            GUI.SetNextControlName("AIReview.model");
            settings.model = GUILayout.TextField(settings.model ?? "");
            GUI.enabled = !fetchingModels;
            if (GUILayout.Button(fetchingModels ? "正在拉取模型…" : "拉取模型列表")) FetchModels();
            GUI.enabled = true;
            GUILayout.Label(ModelsMatchSettings() || fetchingModels ? modelsStatus : "配置已更改，请重新拉取模型列表。");
            if (!fetchingModels && ModelsMatchSettings() && models.Length > 0)
            {
                modelsScroll = GUILayout.BeginScrollView(modelsScroll, GUILayout.Height(90));
                for (int i = 0; i < models.Length; i++)
                    if (GUILayout.Button(models[i])) settings.model = models[i];
                GUILayout.EndScrollView();
            }
            GUILayout.Label("注意：API Key 会以明文保存在本机游戏数据目录中，请保护该文件。");
            DrawProductSelector();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("保存配置")) SaveSettings();
            if (GUILayout.Button("生成评测"))
            {
                if (OnReviewRequested != null) OnReviewRequested();
                else status = "评测功能尚未接入宿主。";
            }
            GUI.enabled = !testing;
            if (GUILayout.Button(testing ? "测试中…" : "测试连接")) TestConnection();
            GUI.enabled = true;
            if (GUILayout.Button("关闭")) SetVisible(false);
            GUILayout.EndHorizontal();
            GUILayout.Label("测试连接会发送真实的最小聊天请求，可能产生服务用量。");
            if (!String.IsNullOrEmpty(status)) GUILayout.Label(status);
            DrawNewsControls();
            GUILayout.Label("评测内容：");
            reviewScroll = GUILayout.BeginScrollView(reviewScroll, GUILayout.Height(150));
            GUI.SetNextControlName("AIReview.review");
            GUILayout.TextArea(review ?? "");
            GUILayout.EndScrollView();
            GUILayout.EndScrollView();
            GUILayout.EndVertical();
            GUI.DragWindow(new Rect(0, 0, 10000, 24));
        }

        private void DrawNewsControls()
        {
            GUILayout.Label("产品快讯（与评测共用 URL / Key / 模型）");
            bool automatic = GUILayout.Toggle(AutoReplaceNewsEnabled, "自动替换新产品快讯（默认关闭，切换立即保存）");
            if (automatic != AutoReplaceNewsEnabled) SetAutoReplaceNews(automatic);
            GUILayout.Label("手动仅处理当前日期的产品快讯，不批量处理历史；可能产生 API 用量。");
            var news = NewsReviewService.Instance;
            GUILayout.BeginHorizontal();
            GUI.enabled = news != null && !news.IsBusy;
            if (GUILayout.Button("手动处理当前快讯")) ProcessCurrentNews();
            GUI.enabled = news != null && news.BackupCount > 0;
            if (GUILayout.Button("恢复当前存档快讯")) RestoreNews();
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            GUILayout.Label(GetNewsStatus());
        }

        private string GetNewsStatus()
        {
            var news = NewsReviewService.Instance;
            string message = news == null ? "快讯服务未启动，请进入存档。" :
                (news.Status ?? "") + "  队列：" + news.PendingCount + "  备份：" + news.BackupCount + (news.IsBusy ? "（处理中）" : "");
            return "自动替换：" + (AutoReplaceNewsEnabled ? "开启" : "关闭") + "\n" + message +
                (String.IsNullOrEmpty(newsActionStatus) ? "" : "\n" + newsActionStatus);
        }

        private void SetAutoReplaceNews(bool enabled)
        {
            EnsureSettingsLoaded();
            settings.autoReplaceNews = enabled;
            SaveSettings();
            var news = NewsReviewService.Instance;
            if (news != null) news.SetAutoReplace(enabled);
            SyncOptions();
        }

        private void ProcessCurrentNews()
        {
            var news = NewsReviewService.Instance;
            if (news == null) { newsActionStatus = "快讯服务未启动。"; return; }
            if (news.IsBusy) return;
            newsActionStatus = "";
            news.ProcessCurrentNews();
        }

        private void RestoreNews()
        {
            var news = NewsReviewService.Instance;
            if (news == null) { newsActionStatus = "快讯服务未启动。"; return; }
            int restored = news.RestoreCurrentSave();
            newsActionStatus = "已恢复当前存档快讯：" + restored + " 条。";
        }

        private void DrawProductSelector()
        {
            GameSettings game = GameSettings.Instance;
            if (game == null || game.MyCompany == null || game.MyCompany.Products == null)
            {
                selectedProduct = null;
                GUILayout.Label("请先进入游戏并加载玩家公司。");
                return;
            }
            var products = game.MyCompany.Products;
            if (selectedProduct != null && !products.Contains(selectedProduct)) selectedProduct = null;
            GUILayout.Label(selectedProduct == null ? "请选择产品：" : "已选择：" + (selectedProduct.Name ?? "未命名") + "（ID " + selectedProduct.ID + "）");
            if (products.Count == 0) { GUILayout.Label("当前公司没有产品。"); return; }
            productScroll = GUILayout.BeginScrollView(productScroll, GUILayout.Height(100));
            foreach (SoftwareProduct item in products)
            {
                if (item == null) continue;
                if (GUILayout.Button((item == selectedProduct ? "✓ " : "") + (item.Name ?? "未命名") + "（ID " + item.ID + "）")) selectedProduct = item;
            }
            GUILayout.EndScrollView();
        }

        // Call from Unity's main thread. Opens the window without initiating a request.
        public void ShowReview(string content)
        {
            review = content ?? "";
            reviewScroll = Vector2.zero;
            SetVisible(true);
        }

        // Returns a snapshot; consumers must not log it or its properties.
        public static bool AutoReplaceNewsEnabled
        {
            get { EnsureSettingsLoaded(); return settings.autoReplaceNews; }
        }

        public static bool AutoGenerateReleaseMediaCommentsEnabled
        {
            get { EnsureSettingsLoaded(); return settings.autoGenerateReleaseMediaComments; }
        }

        // Detached snapshot shared by review and news; never log credentials.
        public static AiClientSettings GetSettingsSnapshot()
        {
            EnsureSettingsLoaded();
            return new AiClientSettings { Url = settings.url, ApiKey = settings.apiKey, Model = settings.model, TimeoutSeconds = 60 };
        }

        public AiClientSettings GetSettings()
        {
            return GetSettingsSnapshot();
        }

        public void SetVisible(bool show)
        {
            if (visible == show) return;
            visible = show;
            if (show) { focusWindow = true; clearFocus = false; }
            else { SetKeyVisibility(false); clearFocus = true; }
        }

        private static bool ModelsMatchSettings()
        {
            return String.Equals(modelsUrl, settings.url, StringComparison.Ordinal) &&
                String.Equals(modelsKey, settings.apiKey, StringComparison.Ordinal);
        }

        private void SelectRelativeModel(int direction)
        {
            if (fetchingModels || !ModelsMatchSettings() || models.Length == 0) return;
            int index = Array.IndexOf(models, settings.model);
            if (index < 0) index = direction > 0 ? 0 : models.Length - 1;
            else index = (index + direction + models.Length) % models.Length;
            settings.model = models[index];
            SyncOptions();
        }

        private void FetchModels()
        {
            if (fetchingModels) return;
            AiClientSettings snapshot = GetSettings();
            models = new string[0]; modelsUrl = snapshot.Url; modelsKey = snapshot.ApiKey;
            fetchingModels = true; modelsStatus = "正在拉取模型列表…";
            try
            {
                if (testRunner == null)
                {
                    GameObject runner = new GameObject("AIReviewConnectionRunner");
                    DontDestroyOnLoad(runner);
                    testRunner = runner.AddComponent<ReviewWindow>();
                    testRunner.optionsOnly = true;
                }
                testRunner.StartCoroutine(testRunner.RunModelList(snapshot));
            }
            catch (Exception) { fetchingModels = false; modelsStatus = "无法启动模型列表请求。"; }
        }

        private IEnumerator RunModelList(AiClientSettings snapshot)
        {
            IEnumerator request = null;
            bool completed = false;
            try
            {
                request = client.ListModels(snapshot, delegate(AiModelListResult result)
                {
                    completed = true;
                    if (!ModelsMatchSettings()) { modelsStatus = "配置已更改，请重新拉取模型列表。"; return; }
                    if (result == null || !result.Success)
                    {
                        modelsStatus = result == null ? "拉取失败：客户端未返回结果。" : "拉取失败：" + (result.ErrorMessage ?? "未知错误。");
                        return;
                    }
                    var safe = new System.Collections.Generic.List<string>();
                    if (result.Models != null) foreach (string item in result.Models)
                    {
                        if (String.IsNullOrWhiteSpace(item) || item.Length > 256 || item.IndexOf('<') >= 0 || item.IndexOf('>') >= 0 ||
                            (!String.IsNullOrEmpty(snapshot.ApiKey) && item.IndexOf(snapshot.ApiKey, StringComparison.Ordinal) >= 0)) continue;
                        bool control = false;
                        foreach (char c in item) if (Char.IsControl(c)) { control = true; break; }
                        if (!control && !safe.Contains(item)) safe.Add(item);
                        if (safe.Count >= 500) break;
                    }
                    models = safe.ToArray();
                    modelsStatus = models.Length == 0 ? "没有可用模型；可手动输入。" : "找到 " + models.Length + " 个模型；请选择或手动输入。";
                });
                while (true)
                {
                    bool moved; object current = null;
                    try { moved = request.MoveNext(); if (moved) current = request.Current; }
                    catch (Exception) { modelsStatus = "模型列表请求发生异常，请检查配置及游戏环境。"; yield break; }
                    if (!moved) break;
                    yield return current;
                }
                if (!completed) modelsStatus = "拉取失败：客户端未返回结果。";
            }
            finally
            {
                IDisposable disposable = request as IDisposable;
                if (disposable != null) disposable.Dispose();
                fetchingModels = false;
            }
        }

        private void TestConnection()
        {
            if (testing) return;
            testing = true;
            status = "正在测试连接…";
            try
            {
                if (testRunner == null)
                {
                    GameObject runner = new GameObject("AIReviewConnectionRunner");
                    DontDestroyOnLoad(runner);
                    testRunner = runner.AddComponent<ReviewWindow>();
                    testRunner.optionsOnly = true;
                }
                testRunner.StartCoroutine(testRunner.RunConnectionTest());
            }
            catch (Exception)
            {
                testing = false;
                status = "无法启动连接测试，请检查游戏日志中的非敏感环境信息。";
            }
        }

        private IEnumerator RunConnectionTest()
        {
            IEnumerator request = client.TestConnection(GetSettings(), delegate(AiCallResult result)
            {
                testing = false;
                if (result == null) status = "测试失败：客户端未返回结果。";
                else if (result.Success) status = "连接测试成功。";
                else status = "连接测试失败：" + (result.ErrorMessage ?? "未知错误。") + "（" + (result.ErrorCode ?? "unknown") + "）";
            });
            try
            {
                while (true)
                {
                    bool moved;
                    object current = null;
                    try { moved = request.MoveNext(); if (moved) current = request.Current; }
                    catch (Exception) { status = "连接测试发生异常，请检查配置、网络及游戏环境。"; yield break; }
                    if (!moved) break;
                    yield return current;
                }
            }
            finally
            {
                IDisposable disposable = request as IDisposable;
                if (disposable != null) disposable.Dispose();
                testing = false;
            }
        }

        private void OnDisable() { SetKeyVisibility(false); StopAllCoroutines(); if (testRunner == this) { testing = false; fetchingModels = false; modelsStatus = "请求已中断，可重新拉取。"; } }

        private static void EnsureSettingsLoaded()
        {
            if (settingsLoaded) return;
            settingsLoaded = true;
            LoadSettings();
        }

        private static void LoadSettings()
        {
            try
            {
                if (!File.Exists(SettingsPath)) return;
                StoredSettings loaded = JsonUtility.FromJson<StoredSettings>(File.ReadAllText(SettingsPath));
                if (loaded == null) { status = "配置文件无效；请检查或重新保存。"; return; }
                settings = loaded;
            }
            catch (Exception)
            {
                status = "读取配置失败，请检查游戏数据目录的文件权限或配置格式。";
            }
        }

        private void SaveSettings()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath));
                File.WriteAllText(SettingsPath, JsonUtility.ToJson(settings, true));
                status = "配置已保存至游戏数据目录；API Key 为明文。";
            }
            catch (Exception)
            {
                status = "保存配置失败，请检查游戏数据目录的写入权限及磁盘空间。";
            }
        }
    }
}
