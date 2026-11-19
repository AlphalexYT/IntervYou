using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// Help window (video tutorials + FAQ) shown over any screen, WITHOUT signing in.
/// Two tabs: "For students" (StreamingAssets/Help/student) and "For teachers" (StreamingAssets/Help).
///
/// Opened from:
///  - the home screen (Credits): "Help" button next to About and Quit (S_Credits);
///  - the student sign-in and sign-up screens: "Need help?" (NavigationEtudiant);
///  - the student menu of every signed-in page: "Help" (NavigationEtudiant);
///  - the teacher sign-in screen: "Need help?" (LoginController).
/// The teacher space keeps its own Help page in the menu (NavigationController, same content).
///
/// How it works: the window is built in code and added on top of the screen's root element; each tab is
/// a HelpCenter built inside its own container. Styles: Assets/Resources/HelpWindow.uss, loaded with
/// Resources.Load (keep the file in a "Resources" folder and keep its name). Escape or "Close" closes it;
/// the video stops and its resources are released.
/// To change the texts or videos: edit the JSON files and videos in StreamingAssets/Help (no code needed).
/// </summary>
public static class HelpWindow
{
    public enum Audience { Student, Teacher }

    private static VisualElement overlay;
    private static VisualElement studentPage, teacherPage;
    private static HelpCenter studentHelp, teacherHelp;
    private static Button studentTab, teacherTab;
    private static StyleSheet styles;

    /// <summary>true while the window is on screen (the home screen ignores clicks on its cards then).</summary>
    public static bool IsOpen => overlay != null && overlay.panel != null;

    /// <summary>Opens the window over "root" (the screen's root element), on the given tab.</summary>
    /// <param name="from">Where the click came from (written in the Console to find a problem).</param>
    public static void Open(VisualElement root, Audience audience, string from = "?")
    {
        // DIAGNOSTIC: every opening writes one "[HELP]" line in the Console (and in the Player.log of a build).
        // If the help does not appear on a computer, filter the Console with "[HELP]" and read the lines below.
        Debug.Log("[HELP] Open requested from " + from + " (tab " + audience + ", Unity " + Application.unityVersion + ")");
        if (root == null)
        {
            Debug.LogError("[HELP] Cannot open the help: the screen's root element is null (" + from + ").");
            return;
        }
        try
        {
            Build(root, audience, from);
        }
        catch (System.Exception exception)
        {
            Debug.LogError("[HELP] The help window could not be opened from " + from + ": " + exception);
            Close();
        }
    }

    private static void Build(VisualElement root, Audience audience, string from)
    {
        Close();

        if (styles == null)
            styles = Resources.Load<StyleSheet>("HelpWindow");
        if (styles == null)
            Debug.LogWarning("[HELP] Resources/HelpWindow.uss was not found: the help window has no styles. "
                + "Check that Assets/Resources/HelpWindow.uss and its .meta file were pulled, then reopen Unity.");
        CheckContent(HelpCenter.StudentHelpFolder, "student");
        CheckContent(HelpCenter.TeacherHelpFolder, "teacher");
        if (root.panel == null)
            Debug.LogWarning("[HELP] The screen's root element is not attached to a panel (" + from + "): the window will not be visible.");
        else if (root.resolvedStyle.display == DisplayStyle.None)
            Debug.LogWarning("[HELP] The screen that opens the help is hidden (display: none) (" + from + ").");

        // Dark layer over the whole screen: it also blocks the clicks on the screen below
        overlay = new VisualElement { name = "help-window-overlay", focusable = true };
        overlay.AddToClassList("helpw-overlay");
        if (styles != null)
            overlay.styleSheets.Add(styles);
        overlay.style.position = Position.Absolute;
        overlay.style.left = 0; overlay.style.top = 0; overlay.style.right = 0; overlay.style.bottom = 0;
        overlay.RegisterCallback<KeyDownEvent>(evt =>
        {
            if (evt.keyCode == KeyCode.Escape)
                Close();
        });

        VisualElement window = Add(overlay, new VisualElement { name = "help-window" }, "helpw-window");
        // Narrow window (small screen or projector at low resolution): videos above the list
        window.RegisterCallback<GeometryChangedEvent>(evt => window.EnableInClassList("helpw-narrow", window.layout.width < 900f));

        // Header: title, tabs, close button
        VisualElement head = Add(window, new VisualElement(), "helpw-head");
        VisualElement titles = Add(head, new VisualElement(), "helpw-titles");
        Add(titles, new Label("Help center"), "helpw-title");
        Add(titles, new Label("Video tutorials and answers to frequent questions. No sign-in needed."), "helpw-subtitle");
        Button close = Add(head, new Button(Close) { name = "help-window-close", text = "Close" }, "helpw-close");
        close.tooltip = "Close the help (Esc)";

        VisualElement tabs = Add(window, new VisualElement(), "helpw-tabs");
        studentTab = Add(tabs, new Button(() => Show(Audience.Student)) { name = "help-window-tab-student", text = "For students" }, "helpw-tab");
        teacherTab = Add(tabs, new Button(() => Show(Audience.Teacher)) { name = "help-window-tab-teacher", text = "For teachers" }, "helpw-tab");

        // One container per tab; each HelpCenter builds itself the first time its tab is shown
        VisualElement body = Add(window, new VisualElement(), "helpw-body");
        studentPage = Add(body, new VisualElement { name = "help-window-student" }, "helpw-page");
        teacherPage = Add(body, new VisualElement { name = "help-window-teacher" }, "helpw-page");
        studentHelp = new HelpCenter(studentPage, HelpCenter.StudentHelpFolder, "camera, group, export");
        teacherHelp = new HelpCenter(teacherPage, HelpCenter.TeacherHelpFolder, "password, import, PDF");

        root.Add(overlay);
        overlay.BringToFront();
        Show(audience);
        overlay.schedule.Execute(() => overlay?.Focus()).ExecuteLater(10);

        // DIAGNOSTIC: once the layout is computed, report the size of the window on screen.
        // A size of 0 means the window exists but cannot be seen (root element without size, hidden screen...).
        VisualElement shown = overlay;
        shown.schedule.Execute(() =>
        {
            if (shown.panel == null) return;
            Rect r = window.worldBound;
            if (r.width < 10f || r.height < 10f)
                Debug.LogWarning("[HELP] The help window is open but has no size on screen (" + r.width + "x" + r.height
                    + "). Root element size: " + root.layout.width + "x" + root.layout.height + " (" + from + ").");
            else
                Debug.Log("[HELP] Help window shown from " + from + ": " + Mathf.RoundToInt(r.width) + "x" + Mathf.RoundToInt(r.height)
                    + ", styles " + (styles != null ? "loaded" : "MISSING") + ".");
        }).ExecuteLater(200);
    }

    // DIAGNOSTIC: warns when the help content of a tab is missing on this computer
    private static void CheckContent(string folder, string audience)
    {
        if (!System.IO.Directory.Exists(folder))
        {
            Debug.LogWarning("[HELP] The " + audience + " help folder is missing: " + folder);
            return;
        }
        foreach (string file in new[] { "faq.json", "videos.json" })
            if (!System.IO.File.Exists(System.IO.Path.Combine(folder, file)))
                Debug.LogWarning("[HELP] The " + audience + " help file is missing: " + System.IO.Path.Combine(folder, file));
    }

    /// <summary>Closes the window (nothing happens if it is not open).</summary>
    public static void Close()
    {
        if (overlay == null)
            return;
        studentHelp?.OnHidden();
        teacherHelp?.OnHidden();
        overlay.RemoveFromHierarchy();
        overlay = null;
        studentHelp = teacherHelp = null;
        studentPage = teacherPage = null;
        studentTab = teacherTab = null;
    }

    // Shows one tab: the other one stops its video
    private static void Show(Audience audience)
    {
        if (overlay == null)
            return;
        bool student = audience == Audience.Student;
        studentPage.style.display = student ? DisplayStyle.Flex : DisplayStyle.None;
        teacherPage.style.display = student ? DisplayStyle.None : DisplayStyle.Flex;
        studentTab.EnableInClassList("helpw-tab--on", student);
        teacherTab.EnableInClassList("helpw-tab--on", !student);
        try
        {
            (student ? teacherHelp : studentHelp)?.OnHidden();
            (student ? studentHelp : teacherHelp)?.OnShown();
        }
        catch (System.Exception exception)
        {
            Debug.LogError("[HELP] The " + audience + " tab could not be built: " + exception);
        }
    }

    private static T Add<T>(VisualElement parent, T child, string className) where T : VisualElement
    {
        child.AddToClassList(className);
        parent.Add(child);
        return child;
    }
}
