using System;
using System.Collections.Generic;
using AIReviewMod.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AIReviewMod.UI
{
    /// <summary>
    /// Fixed, newspaper-local entry point. Compatible with the host's AddComponent.
    /// Does not depend on GUIStory, modify native layouts, open news, or request in bulk.
    /// </summary>
    public sealed class NewsArticleButtons : MonoBehaviour
    {
        private sealed class Article
        {
            public SDateTime Date;
            public int Index;
            public string Title;
            public string Content;
            public List<Newspaper.Story> Source;
            public int Epoch;
        }

        private const int PageSize = 3;
        private readonly List<Article> articles = new List<Article>();
        private readonly Article[] rows = new Article[PageSize];
        private readonly Button[] rowButtons = new Button[PageSize];
        private readonly Text[] rowCaptions = new Text[PageSize];
        private Newspaper paper;
        private NewsReviewService service;
        private object save;
        private object company;
        private object dictionary;
        private string saveId;
        private SDateTime date;
        private bool hasDate;
        private int epoch;
        private int page;
        private Article selected;
        private GameObject root;
        private GameObject panel;
        private Button entry;
        private Text entryCaption;
        private Text heading;
        private Text selection;
        private Text status;
        private Text pageCaption;
        private Button previous;
        private Button next;
        private Button generate;
        private Text generateCaption;
        private Font font;
        private bool ownsFont;
        private bool expanded;
        private bool submitting;
        private float nextScan;
        private readonly Vector3[] corners = new Vector3[4];

        private void OnEnable()
        {
            GameSettings.IsDoneLoadingGame += GameLoaded;
            nextScan = 0;
        }

        private void GameLoaded(object sender, EventArgs args) { ResetContext(); }

        private void LateUpdate()
        {
            // Position every frame so the controls follow the native open/resize tween.
            try
            {
                if (Time.unscaledTime >= nextScan)
                {
                    nextScan = Time.unscaledTime + 0.35f;
                    Reconcile();
                }
                Position();
            }
            catch (Exception ex)
            {
                ResetContext();
                Debug.LogWarning("[AIReviewMod] Fixed news controls safely reset: " + ex.GetType().Name);
            }
        }

        private void Reconcile()
        {
            Newspaper current = Newspaper.Instance;
            NewsReviewService currentService = NewsReviewService.Instance;
            GameSettings game = GameSettings.Instance;
            object currentSave = game == null ? null : game.AssociatedSave;
            object currentCompany = game == null ? null : game.MyCompany;
            string currentId = game == null || game.AssociatedSave == null ? null : game.AssociatedSave.FileName;
            object currentDictionary = current == null ? null : current.Stories;
            if (current != paper || currentService != service || !ReferenceEquals(save, currentSave) ||
                !ReferenceEquals(company, currentCompany) || !ReferenceEquals(dictionary, currentDictionary) ||
                !String.Equals(saveId, currentId, StringComparison.Ordinal))
            {
                ResetContext();
                paper = current; service = currentService; save = currentSave;
                company = currentCompany; dictionary = currentDictionary; saveId = currentId;
            }
            if (Loading()) { ResetContext(); return; }
            if (paper == null || paper.rect == null) { DestroyControls(); return; }
            if (root == null) CreateControls();
            if (!hasDate || !date.Equals(paper.CurrentDate))
            {
                epoch++; date = paper.CurrentDate; hasDate = true;
                selected = null; page = 0; expanded = false;
            }

            articles.Clear();
            List<Newspaper.Story> stories;
            if (service != null && save != null && paper.Stories != null &&
                paper.Stories.TryGetValue(date, out stories) && stories != null)
            {
                for (int i = 0; i < stories.Count; i++)
                {
                    Newspaper.Story story = stories[i];
                    if (!service.CanProcessPlayerArticle(date, i, story.Title, story.Content)) continue;
                    articles.Add(new Article { Date = date, Index = i, Title = story.Title,
                        Content = story.Content, Source = stories, Epoch = epoch });
                }
            }
            Article refreshed = null;
            foreach (Article article in articles)
                if (selected != null && article.Index == selected.Index && article.Title == selected.Title &&
                    ReferenceEquals(article.Source, selected.Source)) refreshed = article;
            selected = refreshed;
            Refresh();
        }

        private void Refresh()
        {
            if (root == null) return;
            page = Mathf.Clamp(page, 0, Math.Max(0, (articles.Count - 1) / PageSize));
            panel.SetActive(expanded);
            entryCaption.text = expanded ? "收起 AI 文章列表" : "AI 文章 · 选择生成";
            heading.text = "当前报纸日期 " + date.Year + "/" + date.Month + "/" + date.Day +
                " · 玩家文章 " + articles.Count + " 篇";
            for (int i = 0; i < PageSize; i++)
            {
                int index = page * PageSize + i;
                rows[i] = index < articles.Count ? articles[index] : null;
                rowButtons[i].gameObject.SetActive(rows[i] != null);
                if (rows[i] != null)
                    rowCaptions[i].text = (selected != null && rows[i].Index == selected.Index ? "▶ " : "选择：") + rows[i].Title;
            }
            pageCaption.text = (page + 1) + " / " + Math.Max(1, (articles.Count + PageSize - 1) / PageSize);
            previous.interactable = page > 0;
            next.interactable = (page + 1) * PageSize < articles.Count;
            selection.text = selected == null ? "先在上方选择一篇文章，再点击生成。" : "已选：" + selected.Title;
            string state = selected == null || service == null ? "invalid" :
                service.GetPlayerArticleState(selected.Date, selected.Index, selected.Title, selected.Content);
            generate.interactable = !submitting && (state == "ready" || state == "failed");
            generateCaption.text = state == "completed" ? "此篇已生成" : state == "queued" ? "此篇已排队…" :
                state == "running" ? "此篇生成中…" : state == "failed" ? "重试此篇" : "生成所选文章";
            status.text = articles.Count == 0 ?
                (service == null ? "快讯服务尚未就绪，入口保留；请稍后重试。" :
                save == null || String.IsNullOrEmpty(saveId) ? "请先手动保存游戏，等待可靠存档上下文。" :
                "当前日期没有可可靠识别的玩家产品文章；不会处理竞品或其他日期。") :
                state == "completed" ? "此篇正文已更新；标题与游戏评分不变。" :
                state == "queued" || state == "running" || state == "failed" ? service.Status :
                "仅请求所选单篇；展开和选择不会生成，不会批量处理。";
        }

        private static bool Loading()
        {
            return SaveGameManager.Instance != null && SaveGameManager.Instance.isLoading;
        }

        private bool Valid(Article article)
        {
            GameSettings game = GameSettings.Instance;
            List<Newspaper.Story> stories;
            return article != null && article.Epoch == epoch && !Loading() &&
                paper != null && paper == Newspaper.Instance && paper.rect != null && paper.rect.rect.height > 160 &&
                paper.rect.gameObject.activeInHierarchy && service != null && service == NewsReviewService.Instance &&
                game != null && ReferenceEquals(save, game.AssociatedSave) && ReferenceEquals(company, game.MyCompany) &&
                game.AssociatedSave != null && String.Equals(saveId, game.AssociatedSave.FileName, StringComparison.Ordinal) &&
                ReferenceEquals(dictionary, paper.Stories) && article.Date.Equals(paper.CurrentDate) &&
                paper.Stories.TryGetValue(article.Date, out stories) && ReferenceEquals(stories, article.Source) &&
                service.CanProcessPlayerArticle(article.Date, article.Index, article.Title, article.Content);
        }

        private void Choose(int slot)
        {
            Article article = rows[slot];
            if (!Valid(article)) { nextScan = 0; return; }
            selected = article;
            Refresh();
        }

        private void Generate()
        {
            Article article = selected;
            if (submitting || !Valid(article)) { nextScan = 0; return; }
            string state = service.GetPlayerArticleState(article.Date, article.Index, article.Title, article.Content);
            if (state != "ready" && state != "failed") { Refresh(); return; }
            submitting = true;
            generate.interactable = false;
            try
            {
                // The only mutating Core call in this component, reachable only by this button.
                service.ProcessPlayerArticle(article.Date, article.Index, article.Title, article.Content);
                Refresh();
                status.text = service.Status;
            }
            catch (Exception ex) { status.text = "请求未启动，可重试（" + ex.GetType().Name + "）"; }
            finally { submitting = false; nextScan = 0; }
        }

        private void CreateControls()
        {
            if (font == null)
            {
                font = Font.CreateDynamicFontFromOSFont(new string[] { "Microsoft YaHei", "SimHei", "Arial" }, 14);
                ownsFont = font != null;
                if (font == null) font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            }
            root = Box("AIReviewFixedNewsEntry", paper.rect, false);
            root.AddComponent<LayoutElement>().ignoreLayout = true;
            Text caption;
            entry = MakeButton(root.transform, "ArticleSelector", 0, 0, 190, 30, out caption);
            entryCaption = caption;
            entry.onClick.AddListener(delegate { expanded = !expanded; Refresh(); nextScan = 0; });
            panel = Box("SingleArticlePanel", root.transform, true);
            SetRect((RectTransform)panel.transform, 0, 34, 440, 304);
            heading = MakeLabel(panel.transform, 10, 6, 420, 25, 13);
            for (int i = 0; i < PageSize; i++)
            {
                int slot = i;
                rowButtons[i] = MakeButton(panel.transform, "SelectArticle" + i, 10, 34 + i * 38, 420, 34, out caption);
                rowCaptions[i] = caption;
                rowButtons[i].onClick.AddListener(delegate { Choose(slot); });
            }
            previous = MakeButton(panel.transform, "PreviousPage", 10, 152, 64, 25, out caption); caption.text = "上一页";
            previous.onClick.AddListener(delegate { page--; Refresh(); });
            pageCaption = MakeLabel(panel.transform, 82, 152, 104, 25, 12);
            next = MakeButton(panel.transform, "NextPage", 190, 152, 64, 25, out caption); caption.text = "下一页";
            next.onClick.AddListener(delegate { page++; Refresh(); });
            selection = MakeLabel(panel.transform, 10, 182, 420, 42, 13);
            generate = MakeButton(panel.transform, "GenerateSelectedOnly", 10, 226, 190, 28, out caption);
            generateCaption = caption; generate.onClick.AddListener(Generate);
            status = MakeLabel(panel.transform, 10, 260, 420, 40, 12);
            panel.SetActive(false);
        }

        private void Position()
        {
            if (root == null || paper == null || paper.rect == null) return;
            RectTransform host = paper.rect;
            bool visible = host.gameObject.activeInHierarchy && host.rect.height > 160 && !Loading();
            root.SetActive(visible);
            if (!visible) { expanded = false; panel.SetActive(false); return; }
            // Measure the public native filter, not the article viewport: its row can
            // move independently of ScrollArea during layout and window animations.
            float x = 57.5f, filterTop = 54;
            RectTransform filter = paper.SectionSelector == null ? null :
                paper.SectionSelector.transform as RectTransform;
            RectTransform reference = filter;
            if (reference == null && paper.ScrollArea != null)
                reference = paper.ScrollArea.transform as RectTransform;
            if (reference != null)
            {
                reference.GetWorldCorners(corners);
                float left = float.PositiveInfinity, top = float.NegativeInfinity;
                for (int i = 0; i < corners.Length; i++)
                {
                    Vector3 point = host.InverseTransformPoint(corners[i]);
                    left = Mathf.Min(left, point.x);
                    top = Mathf.Max(top, point.y);
                }
                x = left - host.rect.xMin + 47.5f;
                filterTop = host.rect.yMax - top;
                // Only a fallback when the native selector is unavailable; reserve
                // an additional row above the viewport instead of treating it as the filter.
                if (filter == null) filterTop -= 36;
            }

            // Intersect the window with the visible screen in host-local coordinates.
            // Screen pixels must be projected through the canvas camera/UI scale.
            float minX = 4, minY = 4;
            float maxX = host.rect.width - 4, maxY = host.rect.height - 4;
            Canvas canvas = host.GetComponentInParent<Canvas>();
            if (canvas != null)
            {
                Canvas screenCanvas = canvas.rootCanvas;
                Camera camera = screenCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : screenCanvas.worldCamera;
                float screenLeft = float.PositiveInfinity, screenRight = float.NegativeInfinity;
                float screenBottom = float.PositiveInfinity, screenTop = float.NegativeInfinity;
                bool projected = true;
                for (int i = 0; i < 4; i++)
                {
                    Vector2 point;
                    Vector2 screenPoint = new Vector2((i == 0 || i == 1) ? 4 : Screen.width - 4,
                        (i == 0 || i == 3) ? 4 : Screen.height - 4);
                    if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(host, screenPoint, camera, out point))
                    { projected = false; break; }
                    screenLeft = Mathf.Min(screenLeft, point.x);
                    screenRight = Mathf.Max(screenRight, point.x);
                    screenBottom = Mathf.Min(screenBottom, point.y);
                    screenTop = Mathf.Max(screenTop, point.y);
                }
                if (projected)
                {
                    minX = Mathf.Max(minX, screenLeft - host.rect.xMin);
                    maxX = Mathf.Min(maxX, screenRight - host.rect.xMin);
                    minY = Mathf.Max(minY, host.rect.yMax - screenTop);
                    maxY = Mathf.Min(maxY, host.rect.yMax - screenBottom);
                }
            }

            float width = expanded ? 440 : 190;
            float height = expanded ? 338 : 30;
            const float gap = 8;
            float scale = Mathf.Min(1f, Mathf.Min((maxX - minX) / width, (maxY - minY) / height));
            // Fit the entry entirely ABOVE the actual filter row, including a gap.
            // Never clamp it down onto the filter if the window is near the screen top.
            scale = Mathf.Min(scale, (filterTop - gap - minY) / 30f);
            if (scale < 0.1f) { root.SetActive(false); return; }
            x = Mathf.Clamp(x, minX, maxX - width * scale);
            float y = Mathf.Clamp(filterTop - gap - 30 * scale, minY, maxY - height * scale);
            SetRect((RectTransform)root.transform, x, y, 440, height);
            root.transform.localScale = new Vector3(scale, scale, 1);
            root.transform.SetAsLastSibling();
        }

        private static GameObject Box(string name, Transform parent, bool background)
        {
            GameObject obj = new GameObject(name, typeof(RectTransform));
            obj.transform.SetParent(parent, false);
            if (background) obj.AddComponent<Image>().color = new Color(0.94f, 0.94f, 0.92f, 1);
            return obj;
        }

        private static void SetRect(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(0, 1);
            rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, height);
        }

        private Text MakeLabel(Transform parent, float x, float y, float width, float height, int size)
        {
            GameObject obj = Box("Label", parent, false);
            SetRect((RectTransform)obj.transform, x, y, width, height);
            Text text = obj.AddComponent<Text>();
            text.font = font; text.fontSize = size; text.color = Color.black;
            text.alignment = TextAnchor.MiddleLeft; text.raycastTarget = false;
            text.supportRichText = false; text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            return text;
        }

        private Button MakeButton(Transform parent, string name, float x, float y, float width, float height, out Text caption)
        {
            GameObject obj = Box(name, parent, true);
            SetRect((RectTransform)obj.transform, x, y, width, height);
            Image image = obj.GetComponent<Image>(); image.color = new Color(0.76f, 0.83f, 0.88f, 1);
            Button button = obj.AddComponent<Button>(); button.targetGraphic = image;
            Navigation navigation = button.navigation; navigation.mode = Navigation.Mode.None; button.navigation = navigation;
            caption = MakeLabel(obj.transform, 6, 0, width - 12, height, 13);
            caption.alignment = TextAnchor.MiddleCenter;
            return button;
        }

        private void DestroyControls()
        {
            if (root != null)
            {
                foreach (Button button in root.GetComponentsInChildren<Button>(true)) button.onClick.RemoveAllListeners();
                root.SetActive(false); Destroy(root);
            }
            root = null; panel = null;
            for (int i = 0; i < PageSize; i++) { rows[i] = null; rowButtons[i] = null; rowCaptions[i] = null; }
        }

        private void ResetContext()
        {
            epoch++; DestroyControls(); articles.Clear(); selected = null;
            paper = null; service = null; save = null; company = null; dictionary = null; saveId = null;
            hasDate = false; expanded = false; submitting = false; page = 0; nextScan = 0;
        }

        private void OnDisable()
        {
            GameSettings.IsDoneLoadingGame -= GameLoaded;
            ResetContext();
        }

        private void OnDestroy()
        {
            GameSettings.IsDoneLoadingGame -= GameLoaded;
            ResetContext();
            if (ownsFont && font != null) Destroy(font);
            font = null;
        }
    }
}
