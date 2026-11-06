using UnityEngine.UIElements;

/// <summary>
/// UI Toolkit has no media queries: this adds size classes to the teacher UI root whenever the panel is resized,
/// and Responsive.uss adapts the layout with them.
///  rl-compact : short screen (laptop at 125 %, small windows): smaller header, sidebar and spacing.
///  rl-narrow  : narrow screen: side-by-side panels stay side by side, header items do not wrap.
///  rl-wide    : very large screen (2K / 4K): content keeps a comfortable reading width.
/// Sizes are in UI points (after the panel scaling), so they follow the real readable space.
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
        Apply(root);
    }

    private static void OnGeometryChanged(GeometryChangedEvent evt)
    {
        Apply(evt.currentTarget as VisualElement);
    }

    private static void Apply(VisualElement root)
    {
        if (root == null)
            return;
        float width = root.layout.width;
        float height = root.layout.height;
        if (float.IsNaN(width) || float.IsNaN(height) || width <= 0 || height <= 0)
            return;
        root.EnableInClassList("rl-compact", height < CompactHeight);
        root.EnableInClassList("rl-narrow", width < NarrowWidth);
        root.EnableInClassList("rl-wide", width >= WideWidth);
    }
}
