using System;
using System.Collections;
using System.IO;
using System.Text;
using AIReviewMod.Network;
using UnityEngine;
using UnityEngine.UI;

namespace AIReviewMod.UI
{
    // Host: AddComponent<ReleaseMediaComments>().Initialize(modDirectory).
    // Only public presentation APIs are used. No score/product/private-field access.
    public sealed class ReleaseMediaComments : MonoBehaviour
    {
        private sealed class Row
        {
            public ReviewerPanel Panel;
            public Text Name;
            public TextLerp Review;
            public string Media, Original, Expected;
        }
        private string modPath;
        private FinalReviewWindow window;
        private GUIWindow nativeWindow;
        private Row[] rows;
        private object save, company;
        private string saveId, label;
        private Text windowLabel;
        private GameObject root;
        private Text caption;
        private Button button;
        private Font font;
        private bool ownsFont, busy, automaticAttempted;
        private readonly Vector3[] titleCorners = new Vector3[4];
        private IEnumerator request;
        private string requestKey;
        private AiCallResult response;
        private int index;
        private string state = "手动生成媒体 AI 短评";
        private readonly AiHttpClient client = new AiHttpClient();

        public void Initialize(string path)
        {
            Reset();
            modPath = path;
        }
        private void OnEnable() { GameSettings.IsDoneLoadingGame += Loaded; }
        private void Loaded(object sender, EventArgs e) { Reset(); }
        private static bool Loading()
        {
            return SaveGameManager.Instance != null && SaveGameManager.Instance.isLoading;
        }
        private static FinalReviewWindow Current()
        {
            return HUD.Instance == null ? null : HUD.Instance.finalReviewWindow;
        }
        private static bool Visible(FinalReviewWindow w)
        {
            return w != null && w.Window != null && w.Window.Shown &&
                w.Window.gameObject.activeInHierarchy && !Loading();
        }
        private void LateUpdate()
        {
            try
            {
                FinalReviewWindow w = Current();
                if (String.IsNullOrEmpty(modPath) || !Visible(w)) { Reset(); return; }
                if (window != null && !Valid()) { Reset(); return; }
                if (window == null) Capture(w);
                if (root == null) return;
                PositionControls();
                if (!automaticAttempted && ReviewWindow.AutoGenerateReleaseMediaCommentsEnabled && Ready()) Generate();
                if (busy) TickRequest();
                // Native tween can still assign its old endpoint after replacement.
                // Never rewrite text here; maintain visibility only while the full guard holds.
                if (rows != null && Valid())
                    foreach (Row row in rows)
                        if (row.Expected != row.Original && row.Review.MaxChars < row.Expected.Length)
                            row.Review.MaxChars = row.Expected.Length;
                button.interactable = !busy && Ready();
                caption.text = busy ? "媒体 " + (index + 1) + "/" + rows.Length + " 生成中…" : state;
                root.transform.SetAsLastSibling();
            }
            catch (Exception ex)
            {
                // Preserve the per-window attempt latch after request/layout errors.
                // Resetting here would recapture the same window and retry every frame.
                automaticAttempted = true; busy = false;
                DisposeRequest(); response = null;
                state = "生成异常 · 点击重试";
                Debug.LogWarning("[AIReviewMod] Release comments stopped: " + ex.GetType().Name);
            }
        }
        private void Capture(FinalReviewWindow w)
        {
            GameSettings game = GameSettings.Instance;
            if (game == null || game.AssociatedSave == null || w.Reviewers == null || w.Reviewers.Length == 0) return;
            Row[] captured = new Row[w.Reviewers.Length];
            for (int i = 0; i < captured.Length; i++)
            {
                ReviewerPanel p = w.Reviewers[i];
                if (p == null || p.Name == null || p.Review == null || String.IsNullOrWhiteSpace(p.Name.text) ||
                    String.IsNullOrWhiteSpace(p.Review.text)) return;
                captured[i] = new Row { Panel = p, Name = p.Name, Review = p.Review,
                    Media = p.Name.text, Original = p.Review.text, Expected = p.Review.text };
            }
            window = w; nativeWindow = w.Window; rows = captured;
            save = game.AssociatedSave; company = game.MyCompany; saveId = game.AssociatedSave.FileName;
            windowLabel = w.Label; label = windowLabel == null ? null : windowLabel.text;
            CreateControls();
        }
        private bool Valid()
        {
            GameSettings game = GameSettings.Instance;
            if (!Visible(window) || window != Current() || window.Window != nativeWindow || rows == null ||
                game == null || !ReferenceEquals(save, game.AssociatedSave) || !ReferenceEquals(company, game.MyCompany) ||
                game.AssociatedSave == null || saveId != game.AssociatedSave.FileName ||
                window.Label != windowLabel || (windowLabel != null && windowLabel.text != label) ||
                window.Reviewers == null || window.Reviewers.Length != rows.Length) return false;
            for (int i = 0; i < rows.Length; i++)
            {
                Row r = rows[i];
                if (r.Panel == null || window.Reviewers[i] != r.Panel || r.Panel.Name != r.Name ||
                    r.Panel.Review != r.Review || r.Name == null || r.Review == null ||
                    r.Name.text != r.Media || r.Review.text != r.Expected) return false;
            }
            return true;
        }
        private bool Ready()
        {
            if (!Valid()) return false;
            // text contains the complete source from SetReview; MaxChars is the actual
            // typewriter gate. Do not race its native animation or generate from a prefix.
            foreach (Row r in rows) if (r.Review.MaxChars < r.Expected.Length) return false;
            return true;
        }
        private void Generate()
        {
            if (busy || !Ready()) return;
            automaticAttempted = true;
            busy = true; index = 0; state = "";
            BeginNext();
        }
        private void BeginNext()
        {
            if (!Valid()) { Reset(); return; }
            if (index >= rows.Length) { busy = false; state = "短评已生成 · 点击重新生成"; return; }
            string prompt;
            try
            {
                // Read verbatim for EVERY media request; never supply a fallback prompt.
                prompt = AIReviewMod.Core.PromptStore.Read("prompt_release_media_comment.md");
                if (String.IsNullOrWhiteSpace(prompt)) throw new IOException();
            }
            catch (Exception)
            {
                busy = false; state = "提示词读取失败 · 点击重试"; return;
            }
            Row row = rows[index];
            string input = "产品标签：未知\n媒体名（原文）：\n" + row.Media +
                "\n原媒体短评（原文）：\n" + row.Original;
            response = null;
            var settings = ReviewWindow.GetSettingsSnapshot();
            requestKey = settings.ApiKey;
            request = client.Chat(settings, new AiChatMessage[] {
                new AiChatMessage("system", prompt), new AiChatMessage("user", input)
            }, delegate(AiCallResult result) { response = result; });
        }
        private void TickRequest()
        {
            if (!Valid()) { Reset(); return; }
            if (request == null) { BeginNext(); return; }
            // Drive the iterator ourselves so Reset always disposes the active request,
            // including its UnityWebRequest using/finally, rather than orphaning a coroutine.
            UnityEngine.AsyncOperation pending = request.Current as UnityEngine.AsyncOperation;
            if (pending != null && !pending.isDone) return;
            if (request.MoveNext()) return;
            DisposeRequest();
            if (!Valid()) { Reset(); return; }
            if (response == null || !response.Success)
            {
                busy = false; state = "生成失败 · " + (response == null ? "无返回结果" : response.ErrorMessage) + " · 点击重试"; return;
            }
            string text = (response.Content ?? "").Trim();
            // Fail closed on non-short/plain output; never truncate a generated sentence.
            if (text.Length == 0 || text.Length > 600 || text.IndexOf('<') >= 0 || text.IndexOf('>') >= 0 ||
                (!String.IsNullOrEmpty(requestKey) && text.IndexOf(requestKey, StringComparison.Ordinal) >= 0))
            {
                busy = false; state = "短评格式无效 · 点击重试"; return;
            }
            if (!Ready()) { busy = false; state = "原文动画未完成 · 点击重试"; return; }
            Row row = rows[index];
            row.Expected = text;
            row.Review.text = text;
            row.Review.MaxChars = Math.Max(row.Review.MaxChars, text.Length);
            index++;
            BeginNext();
        }
        private void DisposeRequest()
        {
            IEnumerator old = request; request = null;
            IDisposable disposable = old as IDisposable;
            if (disposable != null) disposable.Dispose();
        }
        private void PositionControls()
        {
            if (root == null || nativeWindow == null) return;
            RectTransform parent = nativeWindow.rectTransform;
            RectTransform rect = (RectTransform)root.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1);
            rect.pivot = new Vector2(0.5f, 0);
            rect.sizeDelta = new Vector2(Mathf.Min(280, Mathf.Max(120, parent.rect.width - 24)), 30);
            // Bottom sits just above the actual native title, never on the star artwork.
            // Convert corners to the button parent's coordinates to respect UI scaling.
            float bottom = parent.rect.yMax + 6;
            if (windowLabel != null && windowLabel.rectTransform.IsChildOf(parent))
            {
                windowLabel.rectTransform.GetWorldCorners(titleCorners);
                float titleTop = float.NegativeInfinity;
                for (int i = 0; i < titleCorners.Length; i++)
                    titleTop = Mathf.Max(titleTop, parent.InverseTransformPoint(titleCorners[i]).y);
                if (!float.IsInfinity(titleTop) && !float.IsNaN(titleTop))
                    bottom = Mathf.Max(bottom, titleTop + 6);
            }
            rect.anchoredPosition = new Vector2(0, bottom - parent.rect.yMax);
        }

        private void CreateControls()
        {
            if (font == null)
            {
                font = Font.CreateDynamicFontFromOSFont(new string[] { "Microsoft YaHei", "SimHei", "Arial" }, 14);
                ownsFont = font != null;
                if (font == null) font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            }
            root = new GameObject("AIReleaseMediaComments", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            root.transform.SetParent(nativeWindow.rectTransform, false);
            root.GetComponent<LayoutElement>().ignoreLayout = true;
            RectTransform rect = (RectTransform)root.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1); rect.pivot = new Vector2(0.5f, 0);
            rect.anchoredPosition = new Vector2(0, 6); rect.sizeDelta = new Vector2(280, 30);
            Image image = root.GetComponent<Image>(); image.color = new Color(0.85f, 0.9f, 0.94f, 1);
            button = root.GetComponent<Button>(); button.targetGraphic = image;
            Navigation nav = button.navigation; nav.mode = Navigation.Mode.None; button.navigation = nav;
            button.onClick.AddListener(Generate);
            GameObject text = new GameObject("Caption", typeof(RectTransform), typeof(Text)); text.transform.SetParent(root.transform, false);
            RectTransform tr = (RectTransform)text.transform; tr.anchorMin = Vector2.zero; tr.anchorMax = Vector2.one;
            tr.offsetMin = new Vector2(4, 0); tr.offsetMax = new Vector2(-4, 0);
            caption = text.GetComponent<Text>(); caption.font = font; caption.fontSize = 13;
            caption.alignment = TextAnchor.MiddleCenter; caption.color = Color.black; caption.raycastTarget = false; caption.supportRichText = false;
        }
        private void Reset()
        {
            DisposeRequest(); response = null; busy = false; automaticAttempted = false; index = 0;
            if (button != null) button.onClick.RemoveAllListeners();
            if (root != null) { root.SetActive(false); Destroy(root); }
            root = null; button = null; caption = null; rows = null; window = null; nativeWindow = null;
            save = null; company = null; saveId = null; windowLabel = null; label = null;
            state = "手动生成媒体 AI 短评";
        }
        private void OnDisable() { GameSettings.IsDoneLoadingGame -= Loaded; Reset(); }
        public void OnDestroy()
        {
            GameSettings.IsDoneLoadingGame -= Loaded; Reset();
            if (ownsFont && font != null) Destroy(font);
            font = null;
        }
    }
}
