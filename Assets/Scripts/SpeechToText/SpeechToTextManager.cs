using System;
using System.Threading.Tasks;
using UnityEngine;
using Whisper;
using Whisper.Utils;

namespace InterviewGame.SpeechToText
{
    /// <summary>
    /// Module autonome de reconnaissance vocale (Speech-to-Text) utilisant Whisper.
    ///
    /// UTILISATION SIMPLE:
    /// 1. Ajouter ce composant à un GameObject (ou utiliser FindObjectOfType)
    /// 2. Appeler Initialize() au démarrage
    /// 3. Utiliser StartRecording() / StopRecording() pour capturer la voix
    /// 4. S'abonner aux événements pour recevoir les transcriptions
    ///
    /// EXEMPLE:
    /// <code>
    /// var manager = gameObject.AddComponent&lt;SpeechToTextManager&gt;();
    /// await manager.Initialize();
    ///
    /// manager.OnTranscriptionComplete += (text) => {
    ///     Debug.Log("Transcription: " + text);
    ///     // Sauvegarder dans ReponseTentative.TexteReponse
    /// };
    ///
    /// manager.StartRecording();  // Démarrer
    /// // ... l'utilisateur parle ...
    /// manager.StopRecording();    // Arrêter et transcrire
    /// </code>
    ///
    /// AUTEUR: Gregory (Module speech-to-text)
    /// DATE: 2026-10-29
    /// </summary>
    public class SpeechToTextManager : MonoBehaviour
    {
        #region Configuration

        [Header("Configuration Whisper")]
        [Tooltip("Chemin du modèle Whisper dans StreamingAssets (ex: Whisper/ggml-base.bin)")]
        public string modelPath = "Whisper/ggml-base.bin";

        [Tooltip("Langue de transcription")]
        public string language = "fr";

        [Tooltip("Utiliser l'accélération GPU si disponible (Vulkan/Metal)")]
        public bool useGPU = true;

        [Header("Enregistrement Audio")]
        [Tooltip("Durée maximale d'enregistrement en secondes (0 = illimité)")]
        public float maxRecordingDuration = 120f;

        [Tooltip("Fréquence d'échantillonnage audio (Hz)")]
        public int sampleRate = 16000;

        [Header("Options de transcription")]
        [Tooltip("Afficher les résultats partiels pendant la transcription")]
        public bool enablePartialResults = false;

        [Tooltip("Traduire vers l'anglais au lieu de transcrire")]
        public bool translateToEnglish = false;

        #endregion

        #region Événements Publics

        /// <summary>
        /// Déclenché quand la transcription est complète.
        /// Paramètre: Le texte transcrit
        /// </summary>
        public event Action<string> OnTranscriptionComplete;

        /// <summary>
        /// Déclenché en cas d'erreur.
        /// Paramètre: Message d'erreur
        /// </summary>
        public event Action<string> OnTranscriptionError;

        /// <summary>
        /// Déclenché pendant la transcription (résultats partiels).
        /// Paramètre: Texte partiel en cours
        /// </summary>
        public event Action<string> OnPartialResult;

        /// <summary>
        /// Déclenché quand l'enregistrement démarre
        /// </summary>
        public event Action OnRecordingStarted;

        /// <summary>
        /// Déclenché quand l'enregistrement s'arrête
        /// </summary>
        public event Action OnRecordingStopped;

        #endregion

        #region Propriétés Publiques

        /// <summary>
        /// Indique si un enregistrement est en cours
        /// </summary>
        public bool IsRecording => audioRecorder != null && audioRecorder.IsRecording;

        /// <summary>
        /// Indique si une transcription est en cours de traitement
        /// </summary>
        public bool IsProcessing { get; private set; }

        /// <summary>
        /// Indique si le module est initialisé et prêt
        /// </summary>
        public bool IsInitialized { get; private set; }

        /// <summary>
        /// Dernière transcription obtenue
        /// </summary>
        public string LastTranscription { get; private set; }

        /// <summary>
        /// Durée actuelle de l'enregistrement en secondes
        /// </summary>
        public float RecordingDuration => audioRecorder?.RecordingDuration ?? 0f;

        #endregion

        #region Composants Internes

        private AudioRecorder audioRecorder;
        private WhisperTranscriber transcriber;
        private bool isInitializing;

        #endregion

        #region Initialisation

        /// <summary>
        /// Initialise le système de reconnaissance vocale.
        /// DOIT être appelé avant toute utilisation.
        /// </summary>
        /// <returns>True si l'initialisation réussit, False sinon</returns>
        public async Task<bool> Initialize()
        {
            if (IsInitialized)
            {
                Debug.LogWarning("[SpeechToText] Déjà initialisé.");
                return true;
            }

            if (isInitializing)
            {
                Debug.LogWarning("[SpeechToText] Initialisation déjà en cours...");
                return false;
            }

            isInitializing = true;

            try
            {
                Debug.Log("[SpeechToText] Initialisation du module...");

                // 1. Créer le transcripteur Whisper
                transcriber = gameObject.AddComponent<WhisperTranscriber>();

                // 2. Configurer et initialiser Whisper
                bool whisperReady = await transcriber.Initialize(modelPath, language, useGPU);
                if (!whisperReady)
                {
                    OnTranscriptionError?.Invoke("Échec du chargement du modèle Whisper");
                    return false;
                }

                // 3. Créer l'enregistreur audio
                audioRecorder = gameObject.AddComponent<AudioRecorder>();
                audioRecorder.Initialize(sampleRate, maxRecordingDuration);

                // 4. Brancher les événements
                audioRecorder.OnRecordingStarted += () => OnRecordingStarted?.Invoke();
                audioRecorder.OnRecordingStopped += () => OnRecordingStopped?.Invoke();
                audioRecorder.OnError += (error) => OnTranscriptionError?.Invoke(error);

                IsInitialized = true;
                Debug.Log("[SpeechToText] ✓ Module initialisé avec succès.");
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogError($"[SpeechToText] Erreur d'initialisation: {ex.Message}");
                OnTranscriptionError?.Invoke($"Erreur d'initialisation: {ex.Message}");
                return false;
            }
            finally
            {
                isInitializing = false;
            }
        }

        #endregion

        #region API Publique

        /// <summary>
        /// Démarre l'enregistrement vocal.
        /// L'utilisateur peut parler dans le microphone.
        /// </summary>
        public void StartRecording()
        {
            if (!IsInitialized)
            {
                Debug.LogError("[SpeechToText] Appelez Initialize() avant d'utiliser le module!");
                OnTranscriptionError?.Invoke("Module non initialisé");
                return;
            }

            if (IsRecording)
            {
                Debug.LogWarning("[SpeechToText] Enregistrement déjà en cours.");
                return;
            }

            if (IsProcessing)
            {
                Debug.LogWarning("[SpeechToText] Transcription en cours, attendez la fin.");
                return;
            }

            audioRecorder.StartRecording();
            Debug.Log("[SpeechToText] 🎤 Enregistrement démarré.");
        }

        /// <summary>
        /// Arrête l'enregistrement et lance la transcription.
        /// Le résultat sera envoyé via l'événement OnTranscriptionComplete.
        /// </summary>
        public async void StopRecording()
        {
            if (!IsRecording)
            {
                Debug.LogWarning("[SpeechToText] Aucun enregistrement en cours.");
                return;
            }

            AudioClip recordedClip = audioRecorder.StopRecording();
            Debug.Log("[SpeechToText] ⏹ Enregistrement arrêté, début de la transcription...");

            await TranscribeAudioClip(recordedClip);
        }

        /// <summary>
        /// Récupère la dernière transcription obtenue.
        /// </summary>
        /// <returns>Le texte transcrit, ou string.Empty si aucune transcription</returns>
        public string GetLastTranscription()
        {
            return LastTranscription ?? string.Empty;
        }

        /// <summary>
        /// Annule l'enregistrement en cours sans transcrire.
        /// </summary>
        public void CancelRecording()
        {
            if (!IsRecording)
            {
                Debug.LogWarning("[SpeechToText] Aucun enregistrement à annuler.");
                return;
            }

            audioRecorder.CancelRecording();
            Debug.Log("[SpeechToText] ❌ Enregistrement annulé.");
        }

        #endregion

        #region Transcription

        private async Task TranscribeAudioClip(AudioClip clip)
        {
            if (clip == null)
            {
                Debug.LogError("[SpeechToText] AudioClip null, impossible de transcrire.");
                OnTranscriptionError?.Invoke("Audio invalide");
                return;
            }

            IsProcessing = true;

            try
            {
                // Configurer les options de transcription
                var options = new TranscriptionOptions
                {
                    Language = language,
                    Translate = translateToEnglish,
                    EnablePartialResults = enablePartialResults
                };

                // Brancher les événements partiels si activés
                if (enablePartialResults)
                {
                    transcriber.OnPartialResult += HandlePartialResult;
                }

                // Lancer la transcription
                string result = await transcriber.Transcribe(clip, options);

                // Débrancher les événements partiels
                if (enablePartialResults)
                {
                    transcriber.OnPartialResult -= HandlePartialResult;
                }

                // Vérifier le résultat
                if (string.IsNullOrWhiteSpace(result))
                {
                    Debug.LogWarning("[SpeechToText] Aucun texte détecté.");
                    OnTranscriptionError?.Invoke("Aucun texte détecté");
                }
                else
                {
                    LastTranscription = result.Trim();
                    Debug.Log($"[SpeechToText] ✓ Transcription: \"{LastTranscription}\"");
                    OnTranscriptionComplete?.Invoke(LastTranscription);
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"[SpeechToText] Erreur de transcription: {ex.Message}");
                OnTranscriptionError?.Invoke($"Erreur de transcription: {ex.Message}");
            }
            finally
            {
                IsProcessing = false;
            }
        }

        private void HandlePartialResult(string partialText)
        {
            OnPartialResult?.Invoke(partialText);
        }

        #endregion

        #region Nettoyage

        /// <summary>
        /// Nettoie les ressources utilisées.
        /// Appelé automatiquement à la destruction, mais peut être appelé manuellement.
        /// </summary>
        public void Cleanup()
        {
            if (audioRecorder != null)
            {
                if (IsRecording)
                {
                    audioRecorder.CancelRecording();
                }
                Destroy(audioRecorder);
                audioRecorder = null;
            }

            if (transcriber != null)
            {
                transcriber.Cleanup();
                Destroy(transcriber);
                transcriber = null;
            }

            IsInitialized = false;
            Debug.Log("[SpeechToText] Ressources nettoyées.");
        }

        private void OnDestroy()
        {
            Cleanup();
        }

        #endregion
    }

    #region Classes de configuration

    /// <summary>
    /// Options de transcription
    /// </summary>
    public class TranscriptionOptions
    {
        public string Language { get; set; } = "fr";
        public bool Translate { get; set; } = false;
        public bool EnablePartialResults { get; set; } = false;
    }

    #endregion
}
