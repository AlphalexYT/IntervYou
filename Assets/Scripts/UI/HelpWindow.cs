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
    public static void Open(VisualElement root, Audience audience)
    {
        if (root == null)
            return;
        Close();

        if (styles == null)
            styles = Resources.Load<StyleSheet>("HelpWindow");
        if (styles == null)
            Debug.LogWarning("[HELP] Resources/HelpWindow.uss was not found: the help window has no styles.");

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
        (student ? teacherHelp : studentHelp)?.OnHidden();
        (student ? studentHelp : teacherHelp)?.OnShown();
    }

    private static T Add<T>(VisualElement parent, T child, string className) where T : VisualElement
    {
        child.AddToClassList(className);
        parent.Add(child);
        return child;
    }
}
