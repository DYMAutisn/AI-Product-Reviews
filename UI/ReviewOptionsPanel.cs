using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace AIReviewMod.UI
{
    // Native uGUI controls embedded in the mod options container.
    public static class ReviewOptionsPanel
    {
        private static Font font;

        public static void Create(RectTransform parent)
        {
            // OptionsWindow already owns a ScrollRect. Its AddModOption measures
            // sizeDelta and child bounds immediately after this method returns.
            // Give it real, rebuilt content bounds, not a second scrolling viewport.
            GameObject root = new GameObject("AIReviewOptions", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            root.transform.SetParent(parent, false);
            var rect = (RectTransform)root.transform;
            rect.anchorMin = new Vector2(0, 1); rect.anchorMax = new Vector2(0, 1);
            rect.pivot = new Vector2(0, 1); rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(Mathf.Max(320, parent.rect.width - 20), 0);
            var layout = root.GetComponent<VerticalLayoutGroup>();
            layout.spacing = 6; layout.padding = new RectOffset(12, 12, 8, 8);
            layout.childControlWidth = true; layout.childControlHeight = true;
            layout.childForceExpandWidth = true; layout.childForceExpandHeight = false;
            var fit = root.GetComponent<ContentSizeFitter>(); fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            font = Font.CreateDynamicFontFromOSFont(new string[] { "Microsoft YaHei", "SimHei", "Arial" }, 16);
            if (font == null) font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            Label(root.transform, "网络版本：" + AIReviewMod.Network.AiHttpClient.BuildVersion, 25);
            Label(root.transform, "API 地址（远程须 HTTPS；自动补全聊天端点）", 25);
            InputField url = Input(root.transform, false);
            Text endpoints = Label(root.transform, "", 64);
            endpoints.supportRichText = false;
            Label(root.transform, "API Key", 25);
            InputField key = Input(root.transform, true);
            Button showKey = Button(root.transform, "显示 Key");
            Label(root.transform, "模型", 25);
            InputField model = Input(root.transform, false);
            Button fetch = Button(root.transform, "拉取模型列表");
            Button previous = Button(root.transform, "上一个模型");
            Button next = Button(root.transform, "下一个模型");
            Text modelStatus = Label(root.transform, "可手动输入模型；拉取后使用按钮选择。", 35);
            modelStatus.supportRichText = false;
            Label(root.transform, "注意：API Key 明文保存在本机游戏数据目录。", 25);
            Button save = Button(root.transform, "保存配置");
            Button test = Button(root.transform, "测试连接");
            Label(root.transform, "测试连接会发送真实的最小聊天请求，可能产生服务用量。", 30);
            Text status = Label(root.transform, "", 40);
            status.supportRichText = false;
            Label(root.transform, "提示词 TXT 目录：" + AIReviewMod.Core.PromptStore.DirectoryPath + "\n" + AIReviewMod.Core.PromptStore.Status + "\n已有 TXT 不会被更新覆盖；编辑后下次生成读取。", 100).supportRichText = false;
            Label(root.transform, "产品快讯（共用上方 URL / Key / 模型）", 25);
            Toggle automatic = NewsToggle(root.transform, "AutoReplaceNews", "自动替换新产品快讯（默认关闭，切换立即保存）");
            Label(root.transform, "手动仅处理当前日期产品快讯，不处理历史全量；可能产生 API 用量。恢复作用于当前存档备份。", 48);
            Button process = Button(root.transform, "手动处理当前快讯");
            Button restore = Button(root.transform, "恢复当前存档快讯");
            Text newsStatus = Label(root.transform, "", 92);
            newsStatus.supportRichText = false;
            Label(root.transform, "发售弹窗媒体短评（共用上方 URL / Key / 模型）", 25);
            Toggle automaticMedia = NewsToggle(root.transform, "AutoGenerateReleaseMediaComments", "自动生成发售媒体短评（默认关闭，切换立即保存）");
            Label(root.transform, "等待原文动画结束后，每个窗口自动尝试一次；失败可手动重试。关闭自动生成仍保留弹窗手动按钮。", 64);
            var controller = root.AddComponent<ReviewWindow>();
            controller.InitializeOptions(status, url, key, model, save, test, fetch, previous, next, modelStatus);
            controller.InitializeEndpointPreview(endpoints);
            controller.InitializeKeyVisibility(showKey);
            controller.InitializeNewsOptions(automatic, newsStatus, process, restore);
            controller.InitializeReleaseMediaOptions(automaticMedia);
            var sizing = root.AddComponent<ReviewOptionsSizing>();
            sizing.Initialize(parent, rect);
        }

        private static Toggle NewsToggle(Transform parent, string name, string title)
        {
            var obj = new GameObject(name, typeof(RectTransform), typeof(Toggle), typeof(LayoutElement));
            obj.transform.SetParent(parent, false);
            obj.GetComponent<LayoutElement>().preferredHeight = 40;
            var box = new GameObject("Checkbox", typeof(RectTransform), typeof(Image));
            box.transform.SetParent(obj.transform, false);
            var boxRect = (RectTransform)box.transform;
            boxRect.anchorMin = new Vector2(0, 0.5f); boxRect.anchorMax = new Vector2(0, 0.5f);
            boxRect.sizeDelta = new Vector2(22, 22); boxRect.anchoredPosition = new Vector2(12, 0);
            box.GetComponent<Image>().color = Color.white;
            var mark = new GameObject("Checkmark", typeof(RectTransform), typeof(Image));
            mark.transform.SetParent(box.transform, false);
            var markRect = (RectTransform)mark.transform;
            markRect.anchorMin = Vector2.zero; markRect.anchorMax = Vector2.one;
            markRect.offsetMin = new Vector2(4, 4); markRect.offsetMax = new Vector2(-4, -4);
            mark.GetComponent<Image>().color = new Color(0.2f, 0.45f, 0.2f, 1);
            Text label = Label(obj.transform, title, 40);
            label.supportRichText = false;
            var labelRect = (RectTransform)label.transform;
            labelRect.anchorMin = Vector2.zero; labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = new Vector2(32, 0); labelRect.offsetMax = Vector2.zero;
            var toggle = obj.GetComponent<Toggle>();
            toggle.targetGraphic = box.GetComponent<Image>(); toggle.graphic = mark.GetComponent<Image>();
            return toggle;
        }

        private static Text Label(Transform parent, string value, float height)
        {
            var obj = new GameObject("Label", typeof(RectTransform), typeof(Text), typeof(LayoutElement));
            obj.transform.SetParent(parent, false);
            var text = obj.GetComponent<Text>(); text.font = font; text.fontSize = 16; text.text = value;
            text.color = Color.black; text.alignment = TextAnchor.MiddleLeft;
            obj.GetComponent<LayoutElement>().preferredHeight = height;
            return text;
        }

        private static InputField Input(Transform parent, bool password)
        {
            var obj = new GameObject("Input", typeof(RectTransform), typeof(Image), typeof(InputField), typeof(LayoutElement));
            obj.transform.SetParent(parent, false); obj.GetComponent<Image>().color = Color.white;
            obj.GetComponent<LayoutElement>().preferredHeight = 32;
            Text text = Label(obj.transform, "", 32);
            var r = (RectTransform)text.transform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
            r.offsetMin = new Vector2(6, 2); r.offsetMax = new Vector2(-6, -2);
            text.supportRichText = false;
            var field = obj.GetComponent<InputField>(); field.textComponent = text;
            if (password) field.contentType = InputField.ContentType.Password;
            return field;
        }

        private static Button Button(Transform parent, string title)
        {
            var obj = new GameObject("Button", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            obj.transform.SetParent(parent, false); obj.GetComponent<Image>().color = new Color(0.8f, 0.8f, 0.8f, 1);
            obj.GetComponent<LayoutElement>().preferredHeight = 32;
            Text text = Label(obj.transform, title, 32); text.alignment = TextAnchor.MiddleCenter;
            var r = (RectTransform)text.transform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
            r.offsetMin = Vector2.zero; r.offsetMax = Vector2.zero;
            return obj.GetComponent<Button>();
        }
    }

    // Reconcile the game's one-time bounds measurement with subsequent viewport
    // resizing. No ScrollRect here: wheel/drag/scrollbar all use the host's scroll.
    internal sealed class ReviewOptionsSizing : MonoBehaviour
    {
        private RectTransform container, content;
        private float lastWidth = -1;
        private GUIWindow expandedWindow;
        private readonly List<RectState> expandedRects = new List<RectState>();
        private bool loggedHierarchy;

        private sealed class RectState
        {
            internal RectTransform Rect;
            internal Vector2 Size, Position;
            internal float Height, TopInset;
            internal RectState(RectTransform rect)
            {
                Rect = rect; Size = rect.sizeDelta; Position = rect.anchoredPosition;
                Height = rect.rect.height;
                var parent = rect.parent as RectTransform;
                TopInset = parent == null ? 0 : parent.rect.yMax - rect.localPosition.y - (1 - rect.pivot.y) * Height;
            }
        }

        // The game disables only the DLL mod, not necessarily its expanded content.
        // Match our actual content in the public registry; never affect another mod.
        private bool IsOurModActive(OptionsWindow options)
        {
            if (options.ModOptions == null) return false;
            foreach (var pair in options.ModOptions)
            {
                var objects = pair.Value;
                if (objects != null && objects.Length > 1 && objects[1] != null &&
                    content.IsChildOf(objects[1].transform)) return pair.Key.Active;
            }
            return false;
        }

        private void FitHost(ScrollRect scroll, RectTransform viewport)
        {
            var options = OptionsWindow.Instance;
            if (options == null || options.Window == null || !IsOurModActive(options) || options.Window.IsCollapsed)
            {
                RestoreHost(); return;
            }
            var window = options.Window;
            var windowRect = window.rectTransform;
            var parentRect = windowRect == null ? null : windowRect.parent as RectTransform;
            var canvas = windowRect == null ? null : windowRect.GetComponentInParent<Canvas>();
            if (parentRect == null || canvas == null || canvas.renderMode == RenderMode.WorldSpace ||
                !viewport.IsChildOf(windowRect)) { RestoreHost(); return; }
            // Find the native scroll by its actual content relationship, not just the
            // nearest component (ModContentPrefab can contain a nested ScrollRect).
            if (scroll.content == null || !content.IsChildOf(scroll.content)) { RestoreHost(); return; }
            if (expandedWindow != null && expandedWindow != window) RestoreHost();
            Camera camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            Vector2 bottom, top;
            // Screen pixel coordinates converted to actual UI coordinates: works with UI scaling.
            float margin = Mathf.Min(24, Screen.height * 0.04f);
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(parentRect, new Vector2(Screen.width * 0.5f, margin), camera, out bottom) ||
                !RectTransformUtility.ScreenPointToLocalPointInRectangle(parentRect, new Vector2(Screen.width * 0.5f, Screen.height - margin), camera, out top)) return;
            float height = top.y - bottom.y;
            if (height <= 0 || windowRect.rect.height <= 0) return;
            // Capture BEFORE changing any parent: stretched children would otherwise
            // be measured after expansion and have the height delta applied twice.
            if (expandedWindow == null)
            {
                var path = new List<RectTransform>();
                Transform node = content.parent;
                while (node != null && node != windowRect)
                {
                    var rect = node as RectTransform;
                    if (rect == null) return;
                    // Content height belongs to ContentSizeFitter. Only resize the
                    // non-scrolling ancestors, including ALL actual clipping masks.
                    if (rect != scroll.content && !rect.IsChildOf(scroll.content)) path.Add(rect);
                    node = node.parent;
                }
                if (node != windowRect || !path.Contains(viewport)) return;
                expandedWindow = window;
                expandedRects.Add(new RectState(windowRect));
                for (int i = path.Count - 1; i >= 0; i--) expandedRects.Add(new RectState(path[i]));
                if (scroll.verticalScrollbar != null)
                {
                    var bar = (RectTransform)scroll.verticalScrollbar.transform;
                    // Only a native sibling/descendant of our viewport path; never
                    // change an unrelated scrollbar or its Sliding Area/handle.
                    if (bar.IsChildOf(windowRect) && !bar.IsChildOf(scroll.content) &&
                        !path.Contains(bar)) expandedRects.Add(new RectState(bar));
                }
                if (!loggedHierarchy)
                {
                    loggedHierarchy = true;
                    var diagnostic = new System.Text.StringBuilder("[AIReviewMod] ModOptions resize chain:");
                    foreach (var state in expandedRects)
                        diagnostic.Append(" ").Append(state.Rect.name).Append("[").Append(state.Height)
                            .Append(state.Rect.GetComponent<RectMask2D>() != null ? ",RectMask2D" : "")
                            .Append(state.Rect.GetComponent<Mask>() != null ? ",Mask" : "").Append("]");
                    Debug.Log(diagnostic.ToString());
                }
            }
            float delta = height - expandedRects[0].Height;
            bool windowChanged = Mathf.Abs(windowRect.rect.height - height) > 0.5f;
            windowRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
            var position = windowRect.localPosition;
            position.y = top.y - (1 - windowRect.pivot.y) * height;
            windowRect.localPosition = position;
            // Native size listeners/layouts may write fixed sizes. Run them FIRST,
            // then impose the actual clip/scroll rectangles every LateUpdate.
            if (windowChanged && window.OnSizeChanged != null) window.OnSizeChanged.Invoke();
            for (int i = 1; i < expandedRects.Count; i++)
            {
                var state = expandedRects[i];
                if (state.Rect == null) continue;
                float childHeight = Mathf.Max(1, state.Height + delta);
                state.Rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, childHeight);
                var childPosition = state.Rect.localPosition;
                childPosition.y = ((RectTransform)state.Rect.parent).rect.yMax - state.TopInset - (1 - state.Rect.pivot.y) * childHeight;
                state.Rect.localPosition = childPosition;
            }
            scroll.Rebuild(CanvasUpdate.PostLayout);
        }

        private void RestoreHost()
        {
            if (expandedWindow == null && expandedRects.Count == 0) return;
            var window = expandedWindow;
            bool collapsing = window != null && (window.IsCollapsed ||
                (window.MainPanel != null && !window.MainPanel.activeSelf));
            for (int i = collapsing ? 1 : 0; i < expandedRects.Count; i++)
            {
                var state = expandedRects[i];
                if (state.Rect == null) continue;
                state.Rect.sizeDelta = state.Size;
                state.Rect.anchoredPosition = state.Position;
            }
            expandedRects.Clear(); expandedWindow = null;
            if (!collapsing && window != null && window.OnSizeChanged != null) window.OnSizeChanged.Invoke();
        }

        private void OnDisable() { RestoreHost(); }
        private void OnDestroy() { RestoreHost(); }

        internal void Initialize(RectTransform parent, RectTransform root)
        {
            container = parent; content = root;
            Resize(Mathf.Max(320, parent.rect.width - 20));
        }

        private void LateUpdate()
        {
            if (container == null || content == null) return;
            ScrollRect hostScroll = null;
            var options = OptionsWindow.Instance;
            // ModPanel is the native shared ModOptions content (AddModOption IL).
            // Prefer its owning scroll over any scroll inside ModContentPrefab.
            for (Transform node = container; node != null; node = node.parent)
            {
                var candidate = node.GetComponent<ScrollRect>();
                if (candidate == null || candidate.content == null || !content.IsChildOf(candidate.content)) continue;
                if (hostScroll == null) hostScroll = candidate;
                if (options != null && options.ModPanel != null &&
                    (options.ModPanel == candidate.content || options.ModPanel.IsChildOf(candidate.content)))
                { hostScroll = candidate; break; }
            }
            if (hostScroll == null) { RestoreHost(); return; }
            RectTransform viewport = hostScroll.viewport != null ? hostScroll.viewport : (RectTransform)hostScroll.transform;
            FitHost(hostScroll, viewport);
            // Account for wrappers/padding between the content and host viewport;
            // measure actual screen-relative bounds rather than a fixed width.
            Bounds bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(viewport, container);
            float left = Mathf.Max(0, bounds.min.x - viewport.rect.xMin);
            float right = 20;
            if (hostScroll.verticalScrollbar != null)
                right += ((RectTransform)hostScroll.verticalScrollbar.transform).rect.width;
            float width = Mathf.Max(200, viewport.rect.width - left - right);
            if (Mathf.Abs(width - lastWidth) > 0.5f) Resize(width);
        }

        private void Resize(float width)
        {
            lastWidth = width;
            content.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
            LayoutRebuilder.ForceRebuildLayoutImmediate(content);
            float height = LayoutUtility.GetPreferredHeight(content);
            content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
            container.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width + 20);
            container.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height + 20);
            LayoutRebuilder.MarkLayoutForRebuild(container);
        }
    }
}
