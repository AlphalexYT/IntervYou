using UnityEngine;
using UnityEngine.UIElements;

// Help window (video tutorials + FAQ) shown over any screen, WITHOUT signing in.
// Content: "For students" (StreamingAssets/Help/student) and "For teachers" (StreamingAssets/Help).
// Each path only sees its own help; only the home screen shows both, as two tabs:
//  - home screen (Credits): "Help" next to About and Quit (S_Credits) -> both tabs;
//  - student sign-in / sign-up: "Need help?" and the "Help" item of the student menu (NavigationEtudiant) -> students;
//  - teacher sign-in: "Need help?" (LoginController) -> teachers.
// The signed-in teacher space has its own Help page (NavigationController).
// Each tab is a HelpCenter. Styles: Assets/Resources/HelpWindow.uss (loaded with Resources.Load: keep its name and folder).
// Escape or "Close" closes the window; the video stops and its resources are released.
public static class HelpWindow
{
    public enum Audience { Student, Teacher }

    private static VisualElement overlay;
    private static VisualElement studentPage, teacherPage;
    private static HelpCenter studentHelp, teacherHelp;
    private static Button studentTab, teacherTab;
    private static StyleSheet styles;

    // true while the window is on screen (the home screen ignores clicks on its cards then)
    public static bool IsOpen => overlay != null && overlay.panel != null;

    // Opens the window over "root" (the screen's root element).
    // bothTabs = true (home screen only) shows the two tabs, starting on "audience".
    public static void Open(VisualElement root, Audience audience, bool bothTabs = false)
    {
        Close();
        if (styles == null)
            styles = Resources.Load<StyleSheet>("HelpWindow");

        // Dark layer over the whole screen: it also blocks the clicks on the screen below
        overlay = new VisualElement { focusable = true };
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

        VisualElement window = Add(overlay, new VisualElement(), "helpw-window");
        // Narrow window (small screen or projector at low resolution): videos above the list
        window.RegisterCallback<GeometryChangedEvent>(evt => window.EnableInClassList("helpw-narrow", window.layout.width < 900f));

        // Header: title and Close
        VisualElement head = Add(window, new VisualElement(), "helpw-head");
        VisualElement titles = Add(head, new VisualElement(), "helpw-titles");
        Add(titles, new Label(bothTabs ? "Help center" : audience == Audience.Student ? "Help for students" : "Help for teachers"), "helpw-title");
        Add(titles, new Label("Video tutorials and answers to frequent questions. No sign-in needed."), "helpw-subtitle");
        Button close = Add(head, new Button(Close) { text = "Close" }, "helpw-close");
        close.tooltip = "Close the help (Esc)";

        // Tabs only on the home screen
        if (bothTabs)
        {
            VisualElement tabs = Add(window, new VisualElement(), "helpw-tabs");
            studentTab = Add(tabs, new Button(() => Show(Audience.Student)) { text = "For students" }, "helpw-tab");
            teacherTab = Add(tabs, new Button(() => Show(Audience.Teacher)) { text = "For teachers" }, "helpw-tab");
        }

        // One page per audience shown; each HelpCenter builds itself the first time it is shown
        VisualElement body = Add(window, new VisualElement(), "helpw-body");
        if (bothTabs || audience == Audience.Student)
        {
            studentPage = Add(body, new VisualElement(), "helpw-page");
            studentHelp = new HelpCenter(studentPage, HelpCenter.StudentHelpFolder, "camera, group, export");
        }
        if (bothTabs || audience == Audience.Teacher)
        {
            teacherPage = Add(body, new VisualElement(), "helpw-page");
            teacherHelp = new HelpCenter(teacherPage, HelpCenter.TeacherHelpFolder, "password, import, PDF");
        }

        root.Add(overlay);
        overlay.BringToFront();
        Show(audience);
        overlay.schedule.Execute(() => overlay?.Focus()).ExecuteLater(10);
    }

    // Closes the window (nothing happens if it is not open).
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

    // Shows one tab; the other one stops its video.
    private static void Show(Audience audience)
    {
        bool student = audience == Audience.Student;
        if (studentPage != null) studentPage.style.display = student ? DisplayStyle.Flex : DisplayStyle.None;
        if (teacherPage != null) teacherPage.style.display = student ? DisplayStyle.None : DisplayStyle.Flex;
        studentTab?.EnableInClassList("helpw-tab--on", student);
        teacherTab?.EnableInClassList("helpw-tab--on", !student);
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
