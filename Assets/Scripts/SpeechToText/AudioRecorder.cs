using System;
using UnityEngine;

namespace InterviewGame.SpeechToText
{
    /// <summary>
    /// Composant responsable de l'enregistrement audio depuis le microphone.
    /// Utilisé par SpeechToTextManager.
    ///
    /// FONCTIONNALITÉS:
    /// - Enregistrement du microphone par défaut du système
    /// - Conversion automatique au format requis par Whisper (16kHz mono)
    /// - Détection automatique des périphériques disponibles
    /// - Gestion de la durée maximale d'enregistrement
    ///
    /// AUTEUR: Gregory (Module speech-to-text)
    /// DATE: 2026-10-29
    /// </summary>
    public class AudioRecorder : MonoBehaviour
    {
        #region Événements

        public event Action OnRecordingStarted;
        public event Action OnRecordingStopped;
        public event Action<string> OnError;

        #endregion

        #region Propriétés Publiques

        /// <summary>
        /// Indique si un enregistrement est en cours
        /// </summary>
        public bool IsRecording { get; private set; }

        /// <summary>
        /// Durée de l'enregistrement actuel en secondes
        /// </summary>
        public float RecordingDuration { get; private set; }

        #endregion

        #region Variables Privées

        private AudioClip recordedClip;
        private string microphoneDevice;
        private int sampleRate = 16000; // Whisper utilise 16kHz
        private float maxDuration = 120f;
        private float recordingStartTime;

        #endregion

        #region Initialisation

        /// <summary>
        /// Initialise l'enregistreur audio
        /// </summary>
        /// <param name="targetSampleRate">Fréquence d'échantillonnage cible (Whisper = 16000Hz)</param>
        /// <param name="maxRecordingDuration">Durée maximale en secondes (0 = illimité)</param>
        public void Initialize(int targetSampleRate = 16000, float maxRecordingDuration = 120f)
        {
            sampleRate = targetSampleRate;
            maxDuration = maxRecordingDuration;

            // Détecter le microphone par défaut
            if (Microphone.devices.Length == 0)
            {
                Debug.LogError("[AudioRecorder] Aucun microphone détecté sur le système!");
                OnError?.Invoke("Aucun microphone disponible");
                return;
            }

            microphoneDevice = Microphone.devices[0];
            Debug.Log($"[AudioRecorder] Microphone détecté: {microphoneDevice}");
        }

        #endregion

        #region Enregistrement

        /// <summary>
        /// Démarre l'enregistrement audio
        /// </summary>
        public void StartRecording()
        {
            if (IsRecording)
            {
                Debug.LogWarning("[AudioRecorder] Enregistrement déjà en cours.");
                return;
            }

            if (string.IsNullOrEmpty(microphoneDevice))
            {
                Debug.LogError("[AudioRecorder] Aucun microphone configuré. Appelez Initialize() d'abord.");
                OnError?.Invoke("Microphone non configuré");
                return;
            }

            // Vérifier que le micro n'est pas déjà utilisé
            if (Microphone.IsRecording(microphoneDevice))
            {
                Microphone.End(microphoneDevice);
                Debug.LogWarning("[AudioRecorder] Microphone déjà en cours, arrêt forcé.");
            }

            try
            {
                // Calculer la durée en secondes (0 = illimité devient un grand nombre)
                int recordingLength = maxDuration > 0 ? Mathf.CeilToInt(maxDuration) : 3600;

                // Démarrer l'enregistrement
                recordedClip = Microphone.Start(microphoneDevice, false, recordingLength, sampleRate);

                if (recordedClip == null)
                {
                    Debug.LogError("[AudioRecorder] Échec du démarrage du microphone.");
                    OnError?.Invoke("Impossible de démarrer le microphone");
                    return;
                }

                IsRecording = true;
                recordingStartTime = Time.time;
                RecordingDuration = 0f;

                Debug.Log($"[AudioRecorder] 🎤 Enregistrement démarré ({microphoneDevice}, {sampleRate}Hz)");
                OnRecordingStarted?.Invoke();
            }
            catch (Exception ex)
            {
                Debug.LogError($"[AudioRecorder] Erreur lors du démarrage: {ex.Message}");
                OnError?.Invoke($"Erreur microphone: {ex.Message}");
                IsRecording = false;
            }
        }

        /// <summary>
        /// Arrête l'enregistrement et retourne l'AudioClip capturé
        /// </summary>
        /// <returns>L'AudioClip enregistré, ou null en cas d'erreur</returns>
        public AudioClip StopRecording()
        {
            if (!IsRecording)
            {
                Debug.LogWarning("[AudioRecorder] Aucun enregistrement en cours à arrêter.");
                return null;
            }

            try
            {
                // Arrêter le microphone
                int micPosition = Microphone.GetPosition(microphoneDevice);
                Microphone.End(microphoneDevice);

                IsRecording = false;
                RecordingDuration = Time.time - recordingStartTime;

                // Créer un clip de la bonne taille (sans le silence à la fin)
                AudioClip trimmedClip = TrimAudioClip(recordedClip, micPosition);

                Debug.Log($"[AudioRecorder] ⏹ Enregistrement arrêté ({RecordingDuration:F1}s)");
                OnRecordingStopped?.Invoke();

                return trimmedClip;
            }
            catch (Exception ex)
            {
                Debug.LogError($"[AudioRecorder] Erreur lors de l'arrêt: {ex.Message}");
                OnError?.Invoke($"Erreur arrêt microphone: {ex.Message}");
                IsRecording = false;
                return null;
            }
        }

        /// <summary>
        /// Annule l'enregistrement en cours sans retourner l'audio
        /// </summary>
        public void CancelRecording()
        {
            if (!IsRecording)
            {
                Debug.LogWarning("[AudioRecorder] Aucun enregistrement à annuler.");
                return;
            }

            Microphone.End(microphoneDevice);
            IsRecording = false;
            RecordingDuration = 0f;

            if (recordedClip != null)
            {
                Destroy(recordedClip);
                recordedClip = null;
            }

            Debug.Log("[AudioRecorder] ❌ Enregistrement annulé.");
            OnRecordingStopped?.Invoke();
        }

        #endregion

        #region Traitement Audio

        /// <summary>
        /// Découpe un AudioClip pour enlever le silence à la fin
        /// </summary>
        private AudioClip TrimAudioClip(AudioClip original, int samples)
        {
            if (original == null || samples <= 0)
                return original;

            // Limiter au nombre d'échantillons réellement enregistrés
            samples = Mathf.Min(samples, original.samples);

            // Créer un nouveau clip de la bonne taille
            AudioClip trimmed = AudioClip.Create(
                "RecordedAudio",
                samples,
                original.channels,
                original.frequency,
                false
            );

            // Copier les données audio
            float[] data = new float[samples * original.channels];
            original.GetData(data, 0);
            trimmed.SetData(data, 0);

            return trimmed;
        }

        /// <summary>
        /// Convertit un AudioClip en tableau de float mono (requis par Whisper)
        /// </summary>
        /// <param name="clip">L'AudioClip à convertir</param>
        /// <returns>Tableau de samples float mono</returns>
        public static float[] ConvertToMonoFloat(AudioClip clip)
        {
            if (clip == null)
                return null;

            int sampleCount = clip.samples;
            int channelCount = clip.channels;

            // Récupérer toutes les données
            float[] allSamples = new float[sampleCount * channelCount];
            clip.GetData(allSamples, 0);

            // Si déjà mono, retourner directement
            if (channelCount == 1)
                return allSamples;

            // Convertir en mono en moyennant les canaux
            float[] monoSamples = new float[sampleCount];
            for (int i = 0; i < sampleCount; i++)
            {
                float sum = 0f;
                for (int c = 0; c < channelCount; c++)
                {
                    sum += allSamples[i * channelCount + c];
                }
                monoSamples[i] = sum / channelCount;
            }

            return monoSamples;
        }

        /// <summary>
        /// Resample un AudioClip vers une fréquence cible (ex: 16kHz pour Whisper)
        /// </summary>
        public static float[] ResampleAudio(float[] samples, int originalRate, int targetRate)
        {
            if (samples == null || samples.Length == 0)
                return samples;

            if (originalRate == targetRate)
                return samples;

            // Calcul du ratio de resampling
            float ratio = (float)targetRate / originalRate;
            int newLength = Mathf.FloorToInt(samples.Length * ratio);
            float[] resampled = new float[newLength];

            // Interpolation linéaire simple
            for (int i = 0; i < newLength; i++)
            {
                float sourceIndex = i / ratio;
                int index0 = Mathf.FloorToInt(sourceIndex);
                int index1 = Mathf.Min(index0 + 1, samples.Length - 1);
                float frac = sourceIndex - index0;

                resampled[i] = Mathf.Lerp(samples[index0], samples[index1], frac);
            }

            return resampled;
        }

        #endregion

        #region Update

        private void Update()
        {
            if (IsRecording)
            {
                RecordingDuration = Time.time - recordingStartTime;

                // Arrêt automatique si durée maximale atteinte
                if (maxDuration > 0 && RecordingDuration >= maxDuration)
                {
                    Debug.LogWarning($"[AudioRecorder] Durée maximale atteinte ({maxDuration}s), arrêt automatique.");
                    StopRecording();
                }
            }
        }

        #endregion

        #region Nettoyage

        private void OnDestroy()
        {
            if (IsRecording)
            {
                CancelRecording();
            }

            if (recordedClip != null)
            {
                Destroy(recordedClip);
                recordedClip = null;
            }
        }

        #endregion
    }
}
