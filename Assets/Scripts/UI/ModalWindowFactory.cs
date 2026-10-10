using System;
using System.Collections.Generic;
using UnityEngine.UIElements;

public static class ModalWindowFactory
{
    public static void OpenForm(VisualElement root, string title, List<string> fieldNames, Dictionary<string, string> existingData, Action<Dictionary<string, string>> onSubmit)
    {
        // 1. Fond sombre de blocage
        VisualElement backdrop = new VisualElement();
        backdrop.AddToClassList("modal-backdrop");

        // 2. La boîte centrale
        VisualElement box = new VisualElement();
        box.AddToClassList("modal-box");
        backdrop.Add(box);

        // Header
        VisualElement header = new VisualElement();
        header.AddToClassList("modal-header");
        Label titleLabel = new Label(title);
        titleLabel.AddToClassList("modal-title");
        header.Add(titleLabel);
        box.Add(header);

        // Génération dynamique des champs textuels
        Dictionary<string, TextField> textFields = new();
        foreach (var fieldName in fieldNames)
        {
            VisualElement fieldGroup = new VisualElement();
            fieldGroup.AddToClassList("modal-field");

            Label label = new Label(fieldName);
            fieldGroup.Add(label);

            TextField input = new TextField();
            // Si on est en mode édition, on pré-remplit la case
            if (existingData != null && existingData.ContainsKey(fieldName))
            {
                input.value = existingData[fieldName];
            }
            fieldGroup.Add(input);
            box.Add(fieldGroup);

            textFields.Add(fieldName, input);
        }

        // Footer avec les boutons
        VisualElement footer = new VisualElement();
        footer.AddToClassList("modal-footer");

        Button cancelBtn = new Button(() => root.Remove(backdrop)) { text = "Cancel" };
        cancelBtn.AddToClassList("modal-btn");
        cancelBtn.AddToClassList("btn-modal-cancel");
        footer.Add(cancelBtn);

        Button submitBtn = new Button();
        submitBtn.text = (existingData == null) ? "Create" : "Save Changes";
        submitBtn.AddToClassList("modal-btn");
        submitBtn.AddToClassList("btn-modal-submit");

        submitBtn.clicked += () =>
        {
            Dictionary<string, string> results = new();
            foreach (var kp in textFields)
            {
                results.Add(kp.Key, kp.Value.value.Trim());
            }
            onSubmit?.Invoke(results);
            root.Remove(backdrop); // Ferme le formulaire
        };

        footer.Add(submitBtn);
        box.Add(footer);

        // Injection finale au-dessus de l'UI actuelle
        root.Add(backdrop);
    }
}
