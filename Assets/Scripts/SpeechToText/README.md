# 🎤 Module Speech-to-Text pour InterviewGame

Module autonome de reconnaissance vocale (dictée vocale vers texte) utilisant Whisper.Unity.

**Auteur**: Gregory
**Date**: 2026-10-29
**Version Unity**: 6.0.6+
**Dépendance**: [Whisper.Unity](https://github.com/Macoron/whisper.unity)

---

## 📋 Table des matières

1. [Vue d'ensemble](#vue-densemble)
2. [Installation](#installation)
3. [Utilisation rapide](#utilisation-rapide)
4. [API complète](#api-complète)
5. [Exemples d'intégration](#exemples-dintégration)
6. [Configuration](#configuration)
7. [Troubleshooting](#troubleshooting)
8. [Performance](#performance)

---

## 🎯 Vue d'ensemble

Ce module fournit une interface simple pour la reconnaissance vocale en français (et autres langues) dans Unity, sans dépendance à des services cloud payants. Il fonctionne **100% localement** sur la machine de l'utilisateur.

### Fonctionnalités

✅ Reconnaissance vocale multilingue (français, anglais, espagnol, etc.)
✅ Fonctionne hors ligne (aucune connexion requise)
✅ Gratuit et open-source
✅ API simple à intégrer
✅ Événements asynchrones pour callbacks
✅ Résultats partiels en temps réel (optionnel)
✅ Accélération GPU optionnelle (Vulkan/Metal)
✅ Compatible Windows, macOS, Linux

### Architecture

```
SpeechToTextManager   ← API publique (StartRecording, StopRecording, événements)
    ├─ AudioRecorder  ← Enregistrement microphone
    └─ WhisperTranscriber ← Transcription via Whisper.Unity
```

---

## 📦 Installation

### Prérequis

- Unity 6.0+ (testé avec 6.0.6)
- .NET Standard 2.1
- Windows, macOS ou Linux
- ~200MB d'espace disque (modèle Whisper)

### Étape 1: Vérifier la dépendance Whisper.Unity

Le fichier `Packages/manifest.json` devrait déjà contenir:

```json
{
  "dependencies": {
    "com.whisper.unity": "https://github.com/Macoron/whisper.unity.git?path=/Packages/com.whisper.unity",
    ...
  }
}
```

Si ce n'est pas le cas, ajoutez cette ligne manuellement et laissez Unity importer le package.

### Étape 2: Télécharger le modèle Whisper

⚠️ **IMPORTANT**: Le modèle n'est pas inclus dans Git (trop volumineux).

1. Téléchargez le modèle **ggml-base.bin** (~140MB):
   - URL: https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-base.bin

2. Placez-le dans:
   ```
   Assets/StreamingAssets/Whisper/ggml-base.bin
   ```

3. Vérifiez que le fichier est présent (Unity ne compilera pas sans lui).

**Alternative légère** (si contraintes de performance):
- Modèle **ggml-tiny.bin** (~75MB): Plus rapide mais moins précis
- https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-tiny.bin

### Étape 3: Vérifier l'installation

Les fichiers suivants doivent exister:

```
Assets/
├── Scripts/
│   └── SpeechToText/
│       ├── SpeechToTextManager.cs    ✓
│       ├── AudioRecorder.cs          ✓
│       ├── WhisperTranscriber.cs     ✓
│       └── README.md                 ✓ (ce fichier)
│
└── StreamingAssets/
    └── Whisper/
        └── ggml-base.bin             ✓ (à télécharger manuellement)
```

---

## 🚀 Utilisation rapide

### Méthode 1: Ajouter à un GameObject existant

```csharp
using InterviewGame.SpeechToText;
using UnityEngine;

public class InterviewController : MonoBehaviour
{
    private SpeechToTextManager speechManager;

    async void Start()
    {
        // 1. Créer ou récupérer le manager
        speechManager = gameObject.AddComponent<SpeechToTextManager>();

        // 2. Initialiser (charge le modèle Whisper)
        bool success = await speechManager.Initialize();
        if (!success)
        {
            Debug.LogError("Échec de l'initialisation du speech-to-text");
            return;
        }

        // 3. S'abonner aux événements
        speechManager.OnTranscriptionComplete += OnSpeechRecognized;
        speechManager.OnTranscriptionError += OnError;

        Debug.Log("Module speech-to-text prêt!");
    }

    void OnRecordButtonClick()
    {
        // Démarrer l'enregistrement
        speechManager.StartRecording();
    }

    void OnStopButtonClick()
    {
        // Arrêter et transcrire
        speechManager.StopRecording();
    }

    void OnSpeechRecognized(string text)
    {
        Debug.Log($"Texte reconnu: {text}");
        // TODO: Sauvegarder dans ReponseTentative.TexteReponse
    }

    void OnError(string error)
    {
        Debug.LogError($"Erreur: {error}");
    }
}
```

### Méthode 2: GameObject dédié (recommandé)

1. Créez un **GameObject vide** dans la scène: `SpeechManager`
2. Ajoutez le composant **SpeechToTextManager**
3. Configurez dans l'Inspector:
   - Model Path: `Whisper/ggml-base.bin`
   - Language: `fr`
   - Use GPU: `true` (recommandé)
4. Récupérez-le depuis n'importe quel script:

```csharp
var manager = FindObjectOfType<SpeechToTextManager>();
await manager.Initialize();
```

---

## 📚 API complète

### SpeechToTextManager

#### Méthodes publiques

| Méthode | Description | Retour |
|---------|-------------|--------|
| `Initialize()` | Initialise le module (charge Whisper) | `Task<bool>` |
| `StartRecording()` | Démarre l'enregistrement vocal | `void` |
| `StopRecording()` | Arrête et transcrit l'audio | `void` |
| `CancelRecording()` | Annule sans transcrire | `void` |
| `GetLastTranscription()` | Récupère la dernière transcription | `string` |
| `Cleanup()` | Libère les ressources | `void` |

#### Propriétés publiques

| Propriété | Type | Description |
|-----------|------|-------------|
| `IsRecording` | `bool` | Enregistrement en cours? |
| `IsProcessing` | `bool` | Transcription en cours? |
| `IsInitialized` | `bool` | Module prêt? |
| `LastTranscription` | `string` | Dernier texte transcrit |
| `RecordingDuration` | `float` | Durée actuelle (secondes) |

#### Événements

| Événement | Paramètre | Quand? |
|-----------|-----------|--------|
| `OnTranscriptionComplete` | `string text` | Transcription terminée |
| `OnTranscriptionError` | `string error` | Erreur survenue |
| `OnPartialResult` | `string partial` | Résultat partiel (si activé) |
| `OnRecordingStarted` | - | Enregistrement démarré |
| `OnRecordingStopped` | - | Enregistrement arrêté |

#### Configuration (Inspector)

| Paramètre | Type | Défaut | Description |
|-----------|------|--------|-------------|
| `modelPath` | `string` | `Whisper/ggml-base.bin` | Chemin du modèle |
| `language` | `string` | `fr` | Langue de transcription |
| `useGPU` | `bool` | `true` | Accélération GPU |
| `maxRecordingDuration` | `float` | `120` | Durée max (secondes, 0=illimité) |
| `sampleRate` | `int` | `16000` | Fréquence audio (Whisper=16kHz) |
| `enablePartialResults` | `bool` | `false` | Résultats partiels temps réel |
| `translateToEnglish` | `bool` | `false` | Traduire vers anglais |

---

## 💡 Exemples d'intégration

### Exemple 1: Intégration dans l'écran d'entrevue

```csharp
// Dans EntrevueController.cs ou un nouveau script
using InterviewGame.SpeechToText;

public class EntrevueManager : MonoBehaviour
{
    private SpeechToTextManager speechManager;
    private string currentTranscription = "";

    async void OnEnable()
    {
        // Récupérer le manager (peut être sur un autre GameObject)
        speechManager = FindObjectOfType<SpeechToTextManager>();

        if (speechManager != null)
        {
            await speechManager.Initialize();
            speechManager.OnTranscriptionComplete += SaveStudentAnswer;
        }
    }

    public void OnRecordButtonPressed()
    {
        if (!speechManager.IsRecording)
            speechManager.StartRecording();
        else
            speechManager.StopRecording();
    }

    void SaveStudentAnswer(string text)
    {
        currentTranscription = text;

        // Sauvegarder dans la base de données
        var reponse = new ReponseTentative
        {
            TexteReponse = text,
            TempsDebut = Time.time,
            TempsFin = Time.time + speechManager.RecordingDuration
        };

        // TODO: Appeler le service de sauvegarde
        Debug.Log($"Réponse sauvegardée: {text}");
    }
}
```

### Exemple 2: Affichage temps réel de la transcription

```csharp
using UnityEngine.UIElements;

public class TranscriptionDisplay : MonoBehaviour
{
    private SpeechToTextManager speechManager;
    private Label transcriptionLabel;

    void Start()
    {
        speechManager = FindObjectOfType<SpeechToTextManager>();
        speechManager.enablePartialResults = true; // Activer résultats partiels

        // S'abonner aux résultats partiels
        speechManager.OnPartialResult += UpdateDisplay;
        speechManager.OnTranscriptionComplete += OnFinalTranscription;

        // Récupérer le label UI Toolkit
        var root = GetComponent<UIDocument>().rootVisualElement;
        transcriptionLabel = root.Q<Label>("TranscriptionText");
    }

    void UpdateDisplay(string partialText)
    {
        transcriptionLabel.text = partialText + "...";
    }

    void OnFinalTranscription(string finalText)
    {
        transcriptionLabel.text = finalText;
    }
}
```

### Exemple 3: Bouton avec état visuel

```csharp
public class RecordButton : MonoBehaviour
{
    private SpeechToTextManager speechManager;
    private Button recordButton;
    private bool isRecording = false;

    void Start()
    {
        speechManager = FindObjectOfType<SpeechToTextManager>();

        var root = GetComponent<UIDocument>().rootVisualElement;
        recordButton = root.Q<Button>("RecordButton");
        recordButton.clicked += ToggleRecording;

        // Écouter les événements pour mettre à jour l'UI
        speechManager.OnRecordingStarted += () => UpdateButtonState(true);
        speechManager.OnRecordingStopped += () => UpdateButtonState(false);
    }

    void ToggleRecording()
    {
        if (!isRecording)
            speechManager.StartRecording();
        else
            speechManager.StopRecording();
    }

    void UpdateButtonState(bool recording)
    {
        isRecording = recording;
        recordButton.text = recording ? "⏹ Arrêter" : "🎤 Enregistrer";
        recordButton.style.backgroundColor = recording ? Color.red : Color.blue;
    }
}
```

---

## ⚙️ Configuration

### Changer la langue

```csharp
speechManager.language = "en";  // Anglais
speechManager.language = "es";  // Espagnol
speechManager.language = "de";  // Allemand
// ... Whisper supporte ~60 langues
```

### Utiliser un modèle différent

| Modèle | Taille | Vitesse | Précision | Utilisation |
|--------|--------|---------|-----------|-------------|
| tiny | 75 MB | Très rapide | Correcte | Tests, prototypage |
| base | 140 MB | Rapide | **Bonne** | **RECOMMANDÉ** |
| small | 466 MB | Moyen | Très bonne | CPU puissants |
| medium | 1.5 GB | Lent | Excellente | Serveur uniquement |

```csharp
speechManager.modelPath = "Whisper/ggml-tiny.bin";  // Plus rapide
```

### Désactiver GPU (CPU uniquement)

```csharp
speechManager.useGPU = false;
```

### Durée maximale d'enregistrement

```csharp
speechManager.maxRecordingDuration = 60f;  // 1 minute max
speechManager.maxRecordingDuration = 0f;   // Illimité
```

---

## 🐛 Troubleshooting

### Problème: "Modèle introuvable"

**Erreur**: `[WhisperTranscriber] Modèle introuvable: ...`

**Solution**:
1. Vérifiez que `ggml-base.bin` existe dans `Assets/StreamingAssets/Whisper/`
2. Téléchargez-le: https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-base.bin
3. Relancez Unity

### Problème: "Aucun microphone disponible"

**Erreur**: `[AudioRecorder] Aucun microphone détecté`

**Solution**:
1. Vérifiez que Windows a bien accès au micro (Paramètres → Confidentialité → Microphone)
2. Branchez un micro ou activez le micro intégré
3. Testez avec une autre application (Enregistreur vocal Windows)

### Problème: Transcription vide ou incorrecte

**Causes possibles**:
- Bruit ambiant trop fort
- Distance du micro trop grande
- Mauvaise langue configurée
- Audio trop court (<1 seconde)

**Solutions**:
```csharp
// Vérifier la langue
speechManager.language = "fr"; // Assurez-vous que c'est "fr" pour français

// Parler plus fort et plus lentement
// Enregistrer au moins 2-3 secondes d'audio

// Vérifier le niveau du micro
Debug.Log($"Durée: {speechManager.RecordingDuration}s");
```

### Problème: Lenteur de transcription

**Causes**:
- Modèle trop gros (medium/large)
- GPU non activé
- CPU trop faible

**Solutions**:
```csharp
// Utiliser le modèle tiny pour plus de vitesse
speechManager.modelPath = "Whisper/ggml-tiny.bin";

// Activer GPU
speechManager.useGPU = true;
```

### Problème: Conflit avec EntrevueController

**Erreur**: Le micro est déjà utilisé par `EntrevueController.cs`

**Solution temporaire**:
```csharp
// Dans EntrevueController.cs, commenter les lignes:
// DemarrerMicro();  (ligne 43)
// ou arrêter le micro existant avant d'utiliser le module
```

---

## ⚡ Performance

### Benchmarks (CPU: Intel i5, modèle base)

| Audio | Transcription CPU | Transcription GPU (Vulkan) |
|-------|-------------------|----------------------------|
| 5s | ~1-2s | ~0.2s |
| 10s | ~2-3s | ~0.4s |
| 30s | ~6-8s | ~1.2s |

### Optimisations recommandées

1. **Utiliser GPU si disponible**: ~10x plus rapide
   ```csharp
   speechManager.useGPU = true;
   ```

2. **Modèle adapté au matériel**:
   - Laboratoire standard: `ggml-base.bin`
   - PC performant: `ggml-small.bin`
   - PC faible: `ggml-tiny.bin`

3. **Limiter la durée d'enregistrement**:
   ```csharp
   speechManager.maxRecordingDuration = 30f; // Max 30 secondes
   ```

4. **Éviter les résultats partiels** (plus rapide):
   ```csharp
   speechManager.enablePartialResults = false;
   ```

---

## 📝 Notes pour l'équipe

### Ce qui est FAIT ✅

- ✅ Module autonome fonctionnel
- ✅ API simple et documentée
- ✅ Support français
- ✅ Événements asynchrones
- ✅ Gestion du microphone
- ✅ Intégration Whisper.Unity
- ✅ Configuration flexible
- ✅ Gestion des erreurs

### Ce qui reste à INTÉGRER 🔧

- 🔧 Brancher les boutons UI (`Entrevue.uxml`)
- 🔧 Afficher la transcription à l'écran
- 🔧 Sauvegarder dans `ReponseTentative.TexteReponse`
- 🔧 Ajouter feedback visuel (micro actif, traitement en cours)
- 🔧 Tester en conditions réelles (laboratoire)
- 🔧 Coordonner avec le système de questions existant

### Points d'attention ⚠️

1. **Conflit potentiel**: `EntrevueController.cs` utilise déjà le micro pour afficher le volume. Il faudra peut-être désactiver cette fonctionnalité ou partager l'accès au micro.

2. **Modèle Git**: Le fichier `.bin` est ignoré dans `.gitignore`. Chaque développeur doit le télécharger localement.

3. **Performance**: Tester sur matériel scolaire pour valider que c'est suffisamment rapide.

4. **Service de sauvegarde**: Le module ne sauvegarde pas dans la BD, il fournit juste le texte. L'intégrateur doit créer/utiliser un `TentativeService`.

---

## 🆘 Support

**Développeur du module**: Gregory
**Branch Git**: `feature/speech-to-text`

Pour toute question ou problème:
1. Vérifier ce README
2. Consulter les logs Unity (préfixe `[SpeechToText]`)
3. Contacter Gregory

---

## 📄 Licence

Ce module utilise [Whisper.Unity](https://github.com/Macoron/whisper.unity) (MIT License).
