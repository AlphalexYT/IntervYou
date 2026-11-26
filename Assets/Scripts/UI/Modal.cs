using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

// Small window shown over the teacher screens: a title, text fields, Cancel and a submit button.
// It is drawn in the "overlay-container" of MainLayout.uxml.
public static class Modal
{
    private static VisualElement host;

    public static void Initialize(VisualElement overlayContainer)
    {
        host = overlayContainer;
        Close();
    }

    public static void Close()
    {
        if (host == null)
            return;
        host.Clear();
        UI.Show(host, false);
    }

    // onSubmit receives the field values (by field name) and returns null when everything is fine
    // (the window closes) or an error message (shown in the window, which stays open).
    public static void Open(string title, List<string> fieldNames, Dictionary<string, string> values,
        Func<Dictionary<string, string>, string> onSubmit, string submitText = null)
    {
        Close();
        VisualElement backdrop = UI.Box("modal-backdrop");
        VisualElement box = UI.Box("modal-box");
        backdrop.Add(box);

        VisualElement header = UI.Box("modal-header");
        header.Add(UI.Label(title, "modal-title"));
        box.Add(header);

        var fields = new Dictionary<string, TextField>();
        foreach (string name in fieldNames)
        {
            VisualElement group = UI.Box("modal-field");
            group.Add(new Label(name));
            TextField field = new TextField { multiline = name == "Description" };
            if (values != null && values.TryGetValue(name, out string value))
                field.value = value ?? "";
            group.Add(field);
            box.Add(group);
            fields[name] = field;
        }

        Label error = UI.Label("", "modal-validation-message");
        UI.Show(error, false);
        box.Add(error);

        VisualElement footer = UI.Box("modal-footer");
        footer.Add(UI.Button("Cancel", Close, "modal-btn", "btn-modal-cancel"));
        footer.Add(UI.Button(submitText ?? (values == null ? "Create" : "Save changes"), () =>
        {
            var result = new Dictionary<string, string>();
            foreach (var pair in fields)
                result[pair.Key] = pair.Value.value;

            string message;
            try
            {
                message = onSubmit(result);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                message = "The changes could not be saved. Please try again.";
            }

            if (message == null)
                Close();
            else
            {
                error.text = message;
                UI.Show(error, true);
            }
        }, "modal-btn", "btn-modal-submit"));
        box.Add(footer);

        host.Add(backdrop);
        UI.Show(host, true);
        host.BringToFront();
    }

    // Information only: a title and an OK button.
    public static void Message(string title) => Open(title, new List<string>(), null, values => null, "OK");
}
