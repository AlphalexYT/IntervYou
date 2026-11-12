using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// "About" window of the Credits screen. Its text is read from StreamingAssets/about.json so the team can
/// change the description and the names without touching the code; the version comes from the project settings.
/// Styles: UI/USS/CreditsAbout.uss.
/// </summary>
public class CreditsAboutPanel
{
    [Serializable]
    private class TeamMember { public string name; public string role; }

    [Serializable]
    private class AboutContent
    {
        public string appName;
        public string tagline;
        public string description;
        public List<string> studentFeatures = new List<string>();
        public List<string> teacherFeatures = new List<string>();
        public string technology;
        public string teamTitle;
        public List<TeamMember> team = new List<TeamMember>();
        public string organization;
        public string context;
    }

    public const string FileName = "about.json";
    public const string OverlayName = "about-overlay";

    private readonly VisualElement root;
    private VisualElement overlay;

    public bool IsOpen => overlay != null && overlay.parent != null;

    public CreditsAboutPanel(VisualElement root)
    {
        this.root = root;
    }

    public void Open()
    {
        if (root == null || IsOpen)
            return;

        AboutContent content = Load(out string error);
        overlay = new VisualElement { name = OverlayName };
        overlay.AddToClassList("about-overlay");
        overlay.RegisterCallback<PointerDownEvent>(evt =>
        {
            evt.StopPropagation();                       // the Credits screen must not react behind the window
            if (evt.target == overlay) Close();          // a click outside the window closes it
        });
        overlay.RegisterCallback<KeyDownEvent>(evt =>
        {
            if (evt.keyCode == KeyCode.Escape) { evt.StopPropagation(); Close(); }
        });

        VisualElement window = new VisualElement { name = "about-window" };
        window.AddToClassList("about-window");
        overlay.Add(window);

        VisualElement head = Add(window, new VisualElement(), "about-head");
        VisualElement titles = Add(head, new VisualElement(), "about-titles");
        Add(titles, new Label(content?.appName ?? "Interv_You"), "about-title");
        Add(titles, new Label("Version " + Application.version), "about-version");
        Button close = Add(head, new Button(Close) { name = "about-close", text = "Close" }, "about-close");

        ScrollView body = Add(window, new ScrollView(ScrollViewMode.Vertical) { name = "about-body" }, "about-body");
        body.horizontalScrollerVisibility = ScrollerVisibility.Hidden;

        if (content == null)
        {
            Add(body, new Label(error), "about-error");
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(content.tagline))
                Add(body, new Label(content.tagline), "about-tagline");
            if (!string.IsNullOrWhiteSpace(content.description))
                Add(body, new Label(content.description), "about-text");

            VisualElement columns = Add(body, new VisualElement(), "about-columns");
            FeatureList(columns, "For students", content.studentFeatures);
            FeatureList(columns, "For teachers", content.teacherFeatures);

            if (content.team != null && content.team.Count > 0)
            {
                Add(body, new Label(string.IsNullOrWhiteSpace(content.teamTitle) ? "Team" : content.teamTitle), "about-section-title");
                VisualElement team = Add(body, new VisualElement { name = "about-team" }, "about-team");
                foreach (TeamMember member in content.team)
                {
                    if (member == null || string.IsNullOrWhiteSpace(member.name)) continue;
                    VisualElement chip = Add(team, new VisualElement(), "about-member");
                    Add(chip, new Label(member.name.Trim()), "about-member-name");
                    if (!string.IsNullOrWhiteSpace(member.role))
                        Add(chip, new Label(member.role.Trim()), "about-member-role");
                }
            }

            if (!string.IsNullOrWhiteSpace(content.technology))
                Add(body, new Label(content.technology), "about-note");
            string footer = string.Join(" · ", new[] { content.organization, content.context }.Where(s => !string.IsNullOrWhiteSpace(s)));
            if (footer.Length > 0)
                Add(body, new Label(footer), "about-footer");
        }

        root.Add(overlay);
        overlay.BringToFront();
        overlay.focusable = true;
        close.schedule.Execute(() => close.Focus());
        overlay.schedule.Execute(() => overlay.AddToClassList("visible"));   // fade in (transition in the USS)
    }

    public void Close()
    {
        if (!IsOpen)
            return;
        overlay.RemoveFromHierarchy();
        overlay = null;
    }

    private static void FeatureList(VisualElement parent, string title, List<string> items)
    {
        if (items == null || items.Count == 0)
            return;
        VisualElement column = Add(parent, new VisualElement(), "about-column");
        Add(column, new Label(title), "about-section-title");
        foreach (string item in items)
        {
            if (string.IsNullOrWhiteSpace(item)) continue;
            VisualElement row = Add(column, new VisualElement(), "about-feature");
            Add(row, new VisualElement(), "about-bullet");
            Add(row, new Label(item.Trim()), "about-feature-text");
        }
    }

    private static T Add<T>(VisualElement parent, T child, string className) where T : VisualElement
    {
        child.AddToClassList(className);
        parent.Add(child);
        return child;
    }

    private static AboutContent Load(out string error)
    {
        error = null;
        string path = Path.Combine(Application.streamingAssetsPath, FileName);
        try
        {
            if (!File.Exists(path))
            {
                error = "The information about this application is missing (" + FileName + ").";
                return null;
            }
            AboutContent content = JsonUtility.FromJson<AboutContent>(File.ReadAllText(path));
            if (content == null)
                error = "The information about this application could not be read.";
            return content;
        }
        catch (Exception exception)
        {
            Debug.LogWarning("[ABOUT] " + FileName + " could not be read: " + exception.Message);
            error = "The information about this application could not be read.";
            return null;
        }
    }
}
