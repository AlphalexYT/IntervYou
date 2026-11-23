using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// "FAQ" page of the student space: frequently asked questions in the same look as the other student pages
/// (sidebar, blue banner, white panels - styles of EntretienPro.uss, plus Resources/StudentFaq.uss).
///
/// How it works (no scene or UXML change):
///  - AddMenuItem(root) adds a "FAQ" entry in the sidebar of a student page, just above "Help"
///    (called by NavigationEtudiant.BrancherMenus for every page that has a sidebar);
///  - clicking it builds the page in code and lays it over the content area of that page (the sidebar stays visible);
///  - clicking any other menu item (or changing page) closes it: Close() is also called by NavigationEtudiant.MontrerSeulement.
/// The questions are read from StreamingAssets/Help/student/faq.json, the same file as the Help window:
/// edit that file to change the texts (no code needed).
/// </summary>
public static class StudentFaqPage
{
    [Serializable] private class FaqItem { public string question; public string answer; }
    [Serializable] private class FaqCategory { public string title; public List<FaqItem> items = new List<FaqItem>(); }
    [Serializable] private class FaqContent { public List<FaqCategory> categories = new List<FaqCategory>(); }

    private const float DefaultSidebarWidth = 240f;

    private static VisualElement page;                       // the page on screen (null when closed)
    private static Label openMenuItem;                       // the "FAQ" entry that is highlighted
    private static readonly List<VisualElement> dimmedItems = new List<VisualElement>(); // entries un-highlighted while open
    private static StyleSheet styles;

    /// <summary>true while the FAQ page is on screen.</summary>
    public static bool IsOpen => page != null && page.panel != null;

    /// <summary>Adds the "FAQ" entry to the sidebar of a student page (nothing happens if the page has no sidebar).</summary>
    public static void AddMenuItem(VisualElement root)
    {
        Label help = root?.Q<Label>("MenuAide");
        if (help == null || help.parent == null || root.Q<Label>("MenuFaq") != null)
            return;

        Label faq = new Label("FAQ") { name = "MenuFaq" };
        faq.AddToClassList("menu-item");
        faq.RegisterCallback<ClickEvent>(evt => Open(root, faq));
        help.parent.Insert(help.parent.IndexOf(help), faq);

        // Any other menu entry closes the FAQ first, even when it leads to the page we are already on
        // ("Help" opens the help window on top of the FAQ, so it keeps the page)
        foreach (Label item in help.parent.Query<Label>(className: "menu-item").ToList())
        {
            if (item == faq || item == help)
                continue;
            item.RegisterCallback<ClickEvent>(evt => Close(), TrickleDown.TrickleDown);
        }
    }

    /// <summary>Closes the FAQ page (nothing happens if it is not open).</summary>
    public static void Close()
    {
        if (page == null)
            return;
        page.RemoveFromHierarchy();
        page = null;

        openMenuItem?.RemoveFromClassList("menu-item-actif");
        openMenuItem = null;
        foreach (VisualElement item in dimmedItems)
            item.AddToClassList("menu-item-actif");
        dimmedItems.Clear();
    }

    // Builds the page over the content area of "root"
    private static void Open(VisualElement root, Label menuItem)
    {
        if (root == null)
            return;
        if (IsOpen && page.parent == root)
            return;
        Close();

        if (styles == null)
            styles = Resources.Load<StyleSheet>("StudentFaq");
        if (styles == null)
            Debug.LogWarning("[FAQ] Resources/StudentFaq.uss was not found: the FAQ page has fewer styles.");

        // The page covers the content area only: the sidebar stays visible and usable
        VisualElement sidebar = root.Q<VisualElement>(className: "barre-laterale");
        float left = sidebar != null && sidebar.resolvedStyle.width > 0f ? sidebar.resolvedStyle.width : DefaultSidebarWidth;

        page = new VisualElement { name = "student-faq-page" };
        page.AddToClassList("faq-page");
        if (styles != null)
            page.styleSheets.Add(styles);
        page.style.position = Position.Absolute;
        page.style.left = left; page.style.top = 0; page.style.right = 0; page.style.bottom = 0;

        ScrollView scroll = new ScrollView(ScrollViewMode.Vertical) { name = "student-faq-scroll" };
        scroll.AddToClassList("contenu");
        scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
        page.Add(scroll);

        FaqContent content = Load(out string error);
        int total = 0;
        if (content != null)
            foreach (FaqCategory category in content.categories)
                total += category?.items?.Count ?? 0;

        BuildBanner(scroll, total);
        BuildQuestions(scroll, root, content, error);

        // Sidebar: "FAQ" highlighted, the entry of the page below is not
        foreach (VisualElement item in root.Query<VisualElement>(className: "menu-item-actif").ToList())
        {
            item.RemoveFromClassList("menu-item-actif");
            dimmedItems.Add(item);
        }
        menuItem.AddToClassList("menu-item-actif");
        openMenuItem = menuItem;

        root.Add(page);
        page.BringToFront();
    }

    // ---------------- Page ----------------

    private static void BuildBanner(VisualElement parent, int total)
    {
        VisualElement banner = Add(parent, new VisualElement(), "banniere");
        VisualElement texts = Add(banner, new VisualElement(), null);
        Add(texts, new Label("Student space  ›  FAQ"), "banniere-fil");
        Add(texts, new Label("Frequently asked questions"), "banniere-titre");
        Add(texts, new Label("Quick answers about your account, your assignment and the interview."), "banniere-texte");

        VisualElement badge = Add(banner, new VisualElement(), "carte-bienvenue");
        Add(badge, new Label(total.ToString()), "faq-count");
        Add(badge, new Label(total == 1 ? "answer" : "answers"), "bienvenue-role");
    }

    private static void BuildQuestions(VisualElement parent, VisualElement root, FaqContent content, string error)
    {
        TextField search = Add(parent, new TextField { name = "student-faq-search" }, "champ");
        search.AddToClassList("faq-search");
        search.textEdition.placeholder = "Search a question (for example: camera, group, export)";
        search.textEdition.hidePlaceholderOnFocus = false;

        VisualElement list = Add(parent, new VisualElement { name = "student-faq-list" }, null);
        Label empty = Add(parent, new Label("No question matches your search."), "faq-empty");
        empty.style.display = DisplayStyle.None;

        // (question row, lower-case text to search, category block)
        List<(VisualElement item, string text, VisualElement block)> rows = new List<(VisualElement, string, VisualElement)>();

        if (content == null || content.categories == null || content.categories.Count == 0)
        {
            empty.text = error ?? "No question is available yet.";
            empty.style.display = DisplayStyle.Flex;
            search.SetEnabled(false);
        }
        else
        {
            foreach (FaqCategory category in content.categories)
            {
                if (category == null || category.items == null || category.items.Count == 0)
                    continue;
                VisualElement block = Add(list, new VisualElement(), null);
                Add(block, new Label((category.title ?? string.Empty).ToUpperInvariant()), "titre-section");
                VisualElement panel = Add(block, new VisualElement(), "panneau");
                panel.AddToClassList("faq-panel");

                foreach (FaqItem item in category.items)
                {
                    if (item == null || string.IsNullOrWhiteSpace(item.question))
                        continue;
                    VisualElement row = BuildQuestion(panel, item);
                    rows.Add((row, ((category.title ?? string.Empty) + " " + item.question + " " + item.answer).ToLowerInvariant(), block));
                }
            }
        }

        search.RegisterValueChangedCallback(evt =>
        {
            string query = (evt.newValue ?? string.Empty).Trim().ToLowerInvariant();
            int visible = 0;
            HashSet<VisualElement> shown = new HashSet<VisualElement>();
            foreach ((VisualElement item, string text, VisualElement block) in rows)
            {
                bool match = query.Length == 0 || text.Contains(query);
                item.style.display = match ? DisplayStyle.Flex : DisplayStyle.None;
                if (match) { visible++; shown.Add(block); }
            }
            foreach (VisualElement block in list.Children())
                block.style.display = shown.Contains(block) ? DisplayStyle.Flex : DisplayStyle.None;
            empty.text = "No question matches your search.";
            empty.style.display = visible == 0 && rows.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        });

        // Videos and teacher: the help window has the tutorials
        Add(parent, new Label("STILL NEED HELP?"), "titre-section");
        VisualElement more = Add(parent, new VisualElement(), "panneau");
        more.AddToClassList("faq-more");
        VisualElement moreTexts = Add(more, new VisualElement(), "faq-more-texts");
        Add(moreTexts, new Label("Watch the video tutorials"), "panneau-titre");
        Add(moreTexts, new Label("Short videos show each step with the real screens of Interv_You. "
            + "If something is still unclear, ask your teacher."), "faq-more-text");
        Add(more, new Button(() => HelpWindow.Open(root, HelpWindow.Audience.Student)) { name = "student-faq-videos", text = "Open the tutorials" }, "bouton");
    }

    // One question: a clickable row (question + chevron) and its answer, hidden until the row is clicked
    private static VisualElement BuildQuestion(VisualElement panel, FaqItem item)
    {
        VisualElement row = Add(panel, new VisualElement(), "faq-item");
        Button head = Add(row, new Button(), "faq-question");
        Label question = Add(head, new Label(item.question.Trim()), "faq-question-text");
        Label chevron = Add(head, new Label("+"), "faq-chevron");
        question.pickingMode = PickingMode.Ignore;
        chevron.pickingMode = PickingMode.Ignore;

        Label answer = Add(row, new Label((item.answer ?? string.Empty).Trim()), "faq-answer");
        answer.style.display = DisplayStyle.None;
        head.clicked += () =>
        {
            bool open = answer.style.display == DisplayStyle.None;
            answer.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
            chevron.text = open ? "−" : "+";
            row.EnableInClassList("faq-item--open", open);
        };
        return row;
    }

    // ---------------- Helpers ----------------

    // Reads StreamingAssets/Help/student/faq.json (null + a message for the page when it is missing or invalid)
    private static FaqContent Load(out string error)
    {
        error = null;
        string path = Path.Combine(HelpCenter.StudentHelpFolder, "faq.json");
        try
        {
            if (!File.Exists(path))
            {
                error = "The questions are missing (faq.json).";
                return null;
            }
            return JsonUtility.FromJson<FaqContent>(File.ReadAllText(path));
        }
        catch (Exception exception)
        {
            Debug.LogWarning("[FAQ] faq.json could not be read: " + exception.Message);
            error = "The questions could not be read (faq.json).";
            return null;
        }
    }

    private static T Add<T>(VisualElement parent, T child, string className) where T : VisualElement
    {
        if (!string.IsNullOrEmpty(className))
            child.AddToClassList(className);
        parent.Add(child);
        return child;
    }
}
