using System;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using Whisper;
using Whisper.Utils;

namespace InterviewGame.SpeechToText
{
    /// <summary>
    /// Composant responsable de la transcription audio via Whisper.
    /// Interface avec la librairie Whisper.Unity.
    ///
    /// FONCTIONNALITÉS:
    /// - Chargement et gestion du modèle Whisper
    /// - Transcription d'AudioClip en texte
    /// - Support multilingue (français, anglais, etc.)
    /// - Accélération GPU optionnelle (Vulkan/Metal)
    /// - Résultats partiels en temps réel (optionnel)
    ///
    /// AUTEUR: Gregory (Module speech-to-text)
    /// DATE: 2026-10-29
    /// </summary>
    public class WhisperTranscriber : MonoBehaviour
    {
        #region Événements

        /// <summary>
        /// Résultats partiels pendant la transcription
        /// </summary>
        public event Action<string> OnPartialResult;

        #endregion

        #region Variables Privées

        private WhisperManager whisperManager;
        private WhisperStream whisperStream;
        private string currentLanguage = "fr";
        private bool isInitialized;
        private bool useGPU = true;

        #endregion

        #region Initialisation

        /// <summary>
        /// Initialise le transcripteur Whisper
        /// </summary>
        /// <param name="modelPath">Chemin du modèle dans StreamingAssets (ex: "Whisper/ggml-base.bin")</param>
        /// <param name="language">Code de langue (fr, en, es, etc.)</param>
        /// <param name="enableGPU">Activer l'accélération GPU si disponible</param>
        /// <returns>True si initialisé avec succès</returns>
        public async Task<bool> Initialize(string modelPath, string language = "fr", bool enableGPU = true)
        {
            if (isInitialized)
            {
                Debug.LogWarning("[WhisperTranscriber] Déjà initialisé.");
                return true;
            }

            currentLanguage = language;
            useGPU = enableGPU;

            try
            {
                Debug.Log($"[WhisperTranscriber] Chargement du modèle: {modelPath}");

                // Construire le chemin complet vers le modèle
                string fullPath = Path.Combine(Application.streamingAssetsPath, modelPath);

                // Vérifier l'existence du fichier
                if (!File.Exists(fullPath))
                {
                    Debug.LogError($"[WhisperTranscriber] Modèle introuvable: {fullPath}");
                    Debug.LogError("→ Consultez Assets/StreamingAssets/Whisper/DOWNLOAD_MODEL_HERE.txt");
                    return false;
                }

                // Créer le WhisperManager
                whisperManager = gameObject.AddComponent<WhisperManager>();

                // Charger le modèle de façon asynchrone
                await whisperManager.InitModel(fullPath);

                // Configurer les paramètres
                ConfigureWhisperSettings();

                isInitialized = true;
                Debug.Log("[WhisperTranscriber] ✓ Modèle Whisper chargé avec succès.");
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogError($"[WhisperTranscriber] Erreur d'initialisation: {ex.Message}");
                Debug.LogError($"Stack trace: {ex.StackTrace}");
                return false;
            }
        }

        private void ConfigureWhisperSettings()
        {
            if (whisperManager == null)
                return;

            // Configuration de base
            whisperManager.language = currentLanguage;
            whisperManager.translateToEnglish = false;

            // Activer GPU si disponible et demandé
            if (useGPU)
            {
                // Whisper.Unity détecte automatiquement Vulkan/Metal
                whisperManager.useGPU = true;
                Debug.Log("[WhisperTranscriber] Accélération GPU activée (Vulkan/Metal)");
            }
            else
            {
                whisperManager.useGPU = false;
                Debug.Log("[WhisperTranscriber] Mode CPU uniquement");
            }

            // Autres paramètres optimaux pour la reconnaissance vocale
            whisperManager.printProgress = false; // Pas de spam dans la console
            whisperManager.printRealtime = false;
        }

        #endregion

        #region Transcription

        /// <summary>
        /// Transcrit un AudioClip en texte
        /// </summary>
        /// <param name="audioClip">L'audio à transcrire</param>
        /// <param name="options">Options de transcription</param>
        /// <returns>Le texte transcrit</returns>
        public async Task<string> Transcribe(AudioClip audioClip, TranscriptionOptions options = null)
        {
            if (!isInitialized)
            {
                Debug.LogError("[WhisperTranscriber] Non initialisé. Appelez Initialize() d'abord.");
                return string.Empty;
            }

            if (audioClip == null)
            {
                Debug.LogError("[WhisperTranscriber] AudioClip null.");
                return string.Empty;
            }

            // Utiliser options par défaut si non fournies
            options = options ?? new TranscriptionOptions();

            try
            {
                Debug.Log($"[WhisperTranscriber] Transcription de {audioClip.length:F1}s d'audio...");

                // Appliquer les options
                ApplyTranscriptionOptions(options);

                // Convertir l'audio au format requis (mono float array)
                float[] audioData = AudioRecorder.ConvertToMonoFloat(audioClip);

                // Resample si nécessaire (Whisper utilise 16kHz)
                if (audioClip.frequency != 16000)
                {
                    Debug.Log($"[WhisperTranscriber] Resampling {audioClip.frequency}Hz → 16000Hz");
                    audioData = AudioRecorder.ResampleAudio(audioData, audioClip.frequency, 16000);
                }

                // Lancer la transcription
                string result;

                if (options.EnablePartialResults)
                {
                    // Mode streaming avec résultats partiels
                    result = await TranscribeWithStreaming(audioData);
                }
                else
                {
                    // Mode normal (plus rapide)
                    result = await TranscribeNormal(audioData);
                }

                Debug.Log($"[WhisperTranscriber] ✓ Transcription terminée: \"{result}\"");
                return result;
            }
            catch (Exception ex)
            {
                Debug.LogError($"[WhisperTranscriber] Erreur de transcription: {ex.Message}");
                Debug.LogError($"Stack trace: {ex.StackTrace}");
                return string.Empty;
            }
        }

        private void ApplyTranscriptionOptions(TranscriptionOptions options)
        {
            if (whisperManager == null)
                return;

            whisperManager.language = options.Language;
            whisperManager.translateToEnglish = options.Translate;
        }

        private async Task<string> TranscribeNormal(float[] audioData)
        {
            // Utiliser GetTextAsync pour une transcription simple
            var result = await whisperManager.GetTextAsync(audioData);
            return result?.Result ?? string.Empty;
        }

        private async Task<string> TranscribeWithStreaming(float[] audioData)
        {
            // Mode streaming pour résultats partiels
            if (whisperStream == null)
            {
                whisperStream = gameObject.AddComponent<WhisperStream>();
                await whisperStream.InitModel(whisperManager);
            }

            string fullTranscription = string.Empty;
            bool isComplete = false;

            // S'abonner aux événements de streaming
            whisperStream.OnStreamResultUpdated += (segment) =>
            {
                if (!string.IsNullOrEmpty(segment.Text))
                {
                    OnPartialResult?.Invoke(segment.Text);
                }
            };

            whisperStream.OnStreamFinished += (fullText) =>
            {
                fullTranscription = fullText;
                isComplete = true;
            };

            // Lancer le streaming
            await whisperStream.ProcessAsync(audioData);

            // Attendre la fin
            while (!isComplete)
            {
                await Task.Delay(100);
            }

            return fullTranscription;
        }

        #endregion

        #region Utilitaires

        /// <summary>
        /// Obtient la liste des langues supportées par Whisper
        /// </summary>
        public static string[] GetSupportedLanguages()
        {
            return new string[]
            {
                "fr", // Français
                "en", // Anglais
                "es", // Espagnol
                "de", // Allemand
                "it", // Italien
                "pt", // Portugais
                "nl", // Néerlandais
                "pl", // Polonais
                "ru", // Russe
                "zh", // Chinois
                "ja", // Japonais
                "ko", // Coréen
                "ar", // Arabe
                // ... Whisper supporte ~60 langues au total
            };
        }

        /// <summary>
        /// Vérifie si une langue est supportée
        /// </summary>
        public static bool IsLanguageSupported(string languageCode)
        {
            return Array.IndexOf(GetSupportedLanguages(), languageCode.ToLower()) >= 0;
        }

        #endregion

        #region Nettoyage

        /// <summary>
        /// Libère les ressources Whisper
        /// </summary>
        public void Cleanup()
        {
            if (whisperStream != null)
            {
                Destroy(whisperStream);
                whisperStream = null;
            }

            if (whisperManager != null)
            {
                Destroy(whisperManager);
                whisperManager = null;
            }

            isInitialized = false;
            Debug.Log("[WhisperTranscriber] Ressources libérées.");
        }

        private void OnDestroy()
        {
            Cleanup();
        }

        #endregion
    }
}
