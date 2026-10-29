using System;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;

// NOTE: Les using Whisper sont commentés car le package n'est pas encore importé
// Décommentez ces lignes après avoir ouvert Unity et importé Whisper.Unity
// using Whisper;
// using Whisper.Utils;

namespace InterviewGame.SpeechToText
{
    /// <summary>
    /// Composant responsable de la transcription audio via Whisper.
    /// Interface avec la librairie Whisper.Unity.
    ///
    /// IMPORTANT: Ce fichier utilise des types du package Whisper.Unity.
    /// Pour que le code compile complètement, vous devez:
    /// 1. Ouvrir Unity (qui importera automatiquement Whisper.Unity)
    /// 2. Décommenter les "using Whisper" en haut de ce fichier
    /// 3. Remplacer les stubs par le vrai code (voir région IMPLEMENTATION_WHISPER)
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

        // NOTE: Ces types seront disponibles après import de Whisper.Unity
        private object whisperManager;  // Sera: WhisperManager
        private object whisperStream;   // Sera: WhisperStream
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

#if WHISPER_UNITY_AVAILABLE
                // ═══════════════════════════════════════════════════════════
                // SECTION À DÉCOMMENTER APRÈS IMPORT DE WHISPER.UNITY
                // ═══════════════════════════════════════════════════════════

                // Créer le WhisperManager
                whisperManager = gameObject.AddComponent<WhisperManager>();

                // Charger le modèle de façon asynchrone
                await ((WhisperManager)whisperManager).InitModel(fullPath);

                // Configurer les paramètres
                ConfigureWhisperSettings();
#else
                // Version stub pour compilation sans Whisper.Unity
                Debug.LogError("[WhisperTranscriber] Whisper.Unity n'est pas encore importé!");
                Debug.LogError("→ Ouvrez Unity pour importer le package automatiquement");
                Debug.LogError("→ Puis décommentez le code dans la région IMPLEMENTATION_WHISPER");
                await Task.Delay(100); // Simuler un chargement
                return false;
#endif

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
#if WHISPER_UNITY_AVAILABLE
            // ═══════════════════════════════════════════════════════════
            // DÉCOMMENTER APRÈS IMPORT DE WHISPER.UNITY
            // ═══════════════════════════════════════════════════════════
            /*
            if (whisperManager == null)
                return;

            var manager = (WhisperManager)whisperManager;

            // Configuration de base
            manager.language = currentLanguage;
            manager.translateToEnglish = false;

            // Activer GPU si disponible et demandé
            if (useGPU)
            {
                manager.useGPU = true;
                Debug.Log("[WhisperTranscriber] Accélération GPU activée (Vulkan/Metal)");
            }
            else
            {
                manager.useGPU = false;
                Debug.Log("[WhisperTranscriber] Mode CPU uniquement");
            }

            // Autres paramètres optimaux
            manager.printProgress = false;
            manager.printRealtime = false;
            */
#endif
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

            options = options ?? new TranscriptionOptions();

            try
            {
                Debug.Log($"[WhisperTranscriber] Transcription de {audioClip.length:F1}s d'audio...");

#if WHISPER_UNITY_AVAILABLE
                // ═══════════════════════════════════════════════════════════
                // DÉCOMMENTER APRÈS IMPORT DE WHISPER.UNITY
                // ═══════════════════════════════════════════════════════════
                /*
                // Appliquer les options
                ApplyTranscriptionOptions(options);

                // Convertir l'audio au format requis
                float[] audioData = AudioRecorder.ConvertToMonoFloat(audioClip);

                // Resample si nécessaire
                if (audioClip.frequency != 16000)
                {
                    Debug.Log($"[WhisperTranscriber] Resampling {audioClip.frequency}Hz → 16000Hz");
                    audioData = AudioRecorder.ResampleAudio(audioData, audioClip.frequency, 16000);
                }

                // Lancer la transcription
                string result;
                if (options.EnablePartialResults)
                    result = await TranscribeWithStreaming(audioData);
                else
                    result = await TranscribeNormal(audioData);

                Debug.Log($"[WhisperTranscriber] ✓ Transcription terminée: \"{result}\"");
                return result;
                */
#endif

                // Version stub
                Debug.LogError("[WhisperTranscriber] Whisper.Unity non disponible!");
                await Task.Delay(1000);
                return "[ERREUR: Whisper.Unity non importé]";
            }
            catch (Exception ex)
            {
                Debug.LogError($"[WhisperTranscriber] Erreur: {ex.Message}");
                return string.Empty;
            }
        }

        private void ApplyTranscriptionOptions(TranscriptionOptions options)
        {
#if WHISPER_UNITY_AVAILABLE
            // Décommenter après import
            /*
            if (whisperManager == null) return;
            var manager = (WhisperManager)whisperManager;
            manager.language = options.Language;
            manager.translateToEnglish = options.Translate;
            */
#endif
        }

        private async Task<string> TranscribeNormal(float[] audioData)
        {
#if WHISPER_UNITY_AVAILABLE
            // Décommenter après import
            /*
            var manager = (WhisperManager)whisperManager;
            var result = await manager.GetTextAsync(audioData);
            return result?.Result ?? string.Empty;
            */
#endif
            await Task.Delay(100);
            return string.Empty;
        }

        private async Task<string> TranscribeWithStreaming(float[] audioData)
        {
#if WHISPER_UNITY_AVAILABLE
            // Décommenter après import
            /*
            if (whisperStream == null)
            {
                whisperStream = gameObject.AddComponent<WhisperStream>();
                await ((WhisperStream)whisperStream).InitModel((WhisperManager)whisperManager);
            }

            string fullTranscription = string.Empty;
            bool isComplete = false;

            var stream = (WhisperStream)whisperStream;
            stream.OnStreamResultUpdated += (segment) =>
            {
                if (!string.IsNullOrEmpty(segment.Text))
                    OnPartialResult?.Invoke(segment.Text);
            };

            stream.OnStreamFinished += (fullText) =>
            {
                fullTranscription = fullText;
                isComplete = true;
            };

            await stream.ProcessAsync(audioData);

            while (!isComplete)
                await Task.Delay(100);

            return fullTranscription;
            */
#endif
            await Task.Delay(100);
            return string.Empty;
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
                "fr", "en", "es", "de", "it", "pt", "nl", "pl", "ru",
                "zh", "ja", "ko", "ar"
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
                Destroy((MonoBehaviour)whisperStream);
                whisperStream = null;
            }

            if (whisperManager != null)
            {
                Destroy((MonoBehaviour)whisperManager);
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
