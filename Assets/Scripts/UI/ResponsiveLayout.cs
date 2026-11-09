using UnityEngine.UIElements;

/// <summary>
/// UI Toolkit has no media queries: this adds size classes to the teacher UI root whenever the panel is resized,
/// and Responsive.uss adapts the layout with them.
///  rl-compact : short screen (laptop at 125 %, small windows): smaller header, sidebar and spacing.
///  rl-narrow  : narrow screen: side-by-side panels stay side by side, header items do not wrap.
///  rl-wide    : very large screen (2K / 4K): content keeps a comfortable reading width.
/// Sizes are in UI points (after the panel scaling), so they follow the real readable space.
///
/// The classes are changed only when the panel size itself changes, and outside the layout pass
/// (scheduled): changing a class during GeometryChangedEvent re-triggers the layout and Unity reports
/// "Layout update failed to stabilize after 10 iterations".
/// </summary>
public static class ResponsiveLayout
{
    public const float CompactHeight = 800f;
    public const float NarrowWidth = 1320f;
    public const float WideWidth = 2200f;

    public static void Attach(VisualElement root)
    {
        if (root == null)
            return;
        root.UnregisterCallback<GeometryChangedEvent>(OnGeometryChanged);
        root.RegisterCallback<GeometryChangedEvent>(OnGeometryChanged);
        root.schedule.Execute(() => Apply(root));
    }

    private static void OnGeometryChanged(GeometryChangedEvent evt)
    {
        if (evt.oldRect.size == evt.newRect.size)
            return;
        VisualElement root = evt.currentTarget as VisualElement;
        root?.schedule.Execute(() => Apply(root));
    }

    private static void Apply(VisualElement root)
    {
        float width = root.layout.width;
        float height = root.layout.height;
        if (float.IsNaN(width) || float.IsNaN(height) || width <= 0 || height <= 0)
            return;
        SetClass(root, "rl-compact", height < CompactHeight);
        SetClass(root, "rl-narrow", width < NarrowWidth);
        SetClass(root, "rl-wide", width >= WideWidth);
    }

    private static void SetClass(VisualElement root, string className, bool enabled)
    {
        if (root.ClassListContains(className) != enabled)
            root.EnableInClassList(className, enabled);
    }
}
