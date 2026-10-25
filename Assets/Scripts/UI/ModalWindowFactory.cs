using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

public static class ModalWindowFactory
{
    private static VisualElement modalHost;
    private static VisualElement loginContainer;
    private static VisualElement dashboardView;
    private static Action closeActiveModal;

    public static void Initialize(VisualElement host, VisualElement loginViewContainer, VisualElement dashboardViewContainer)
    {
        CloseActive();
        modalHost = host;
        loginContainer = loginViewContainer;
        dashboardView = dashboardViewContainer;
        if (modalHost != null) modalHost.style.display = DisplayStyle.None;
    }

    public static void CloseActive()
    {
        closeActiveModal?.Invoke();
        closeActiveModal = null;
    }

    public static void OpenForm(VisualElement root, string title, List<string> fieldNames, Dictionary<string, string> existingData, Action<Dictionary<string, string>> onSubmit, string submitText = null)
    {
        if (root == null)
            return;

        if (modalHost == null)
        {
            Debug.LogError("[MODAL] The global 'overlay-container' has not been initialized.");
            return;
        }

        CloseActive();
        DisplayStyle previousLoginDisplay = loginContainer != null ? loginContainer.resolvedStyle.display : DisplayStyle.None;
        DisplayStyle previousDashboardDisplay = dashboardView != null ? dashboardView.resolvedStyle.display : DisplayStyle.None;
        if (loginContainer != null) loginContainer.style.display = DisplayStyle.None;
        if (dashboardView != null) dashboardView.style.display = DisplayStyle.None;

        modalHost.Clear();
        modalHost.style.display = DisplayStyle.Flex;

        VisualElement backdrop = new VisualElement();
        backdrop.AddToClassList("modal-backdrop");
        VisualElement box = new VisualElement();
        box.AddToClassList("modal-box");
        backdrop.Add(box);

        VisualElement header = new VisualElement();
        header.AddToClassList("modal-header");
        Label titleLabel = new Label(title);
        titleLabel.AddToClassList("modal-title");
        header.Add(titleLabel);
        box.Add(header);

        Dictionary<string, TextField> textFields = new Dictionary<string, TextField>();
        if (fieldNames != null)
        {
            foreach (string fieldName in fieldNames)
            {
                VisualElement fieldGroup = new VisualElement();
                fieldGroup.AddToClassList("modal-field");

                Label label = new Label(fieldName);
                fieldGroup.Add(label);

                TextField input = new TextField();
                if (existingData != null && existingData.TryGetValue(fieldName, out string existingValue))
                    input.value = existingValue;

                fieldGroup.Add(input);
                box.Add(fieldGroup);
                textFields.Add(fieldName, input);
            }
        }

        VisualElement footer = new VisualElement();
        footer.AddToClassList("modal-footer");

        Button cancelButton = new Button(CloseActive) { text = "Cancel" };
        cancelButton.AddToClassList("modal-btn");
        cancelButton.AddToClassList("btn-modal-cancel");
        footer.Add(cancelButton);

        Button submitButton = new Button
        {
            text = submitText ?? (existingData == null ? "Create" : "Save changes")
        };
        submitButton.AddToClassList("modal-btn");
        submitButton.AddToClassList("btn-modal-submit");

        bool isSubmitting = false;
        submitButton.clicked += () =>
        {
            if (isSubmitting) return;
            isSubmitting = true;
            submitButton.SetEnabled(false);

            try
            {
                Dictionary<string, string> results = new Dictionary<string, string>();
                foreach (KeyValuePair<string, TextField> field in textFields)
                    results.Add(field.Key, field.Value.value.Trim());

                onSubmit?.Invoke(results);
                CloseActive();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                submitButton.SetEnabled(true);
                isSubmitting = false;
            }
        };

        footer.Add(submitButton);
        box.Add(footer);
        modalHost.Add(backdrop);

        closeActiveModal = () =>
        {
            if (modalHost == null) return;
            modalHost.Clear();
            modalHost.style.display = DisplayStyle.None;
            if (loginContainer != null) loginContainer.style.display = previousLoginDisplay;
            if (dashboardView != null) dashboardView.style.display = previousDashboardDisplay;
        };
    }
}
