using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Stopwatch = System.Diagnostics.Stopwatch;
using System.Threading;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using PonyuDev.SherpaOnnx.Common.Platform;
using PonyuDev.SherpaOnnx.Tts;
using PonyuDev.SherpaOnnx.Tts.Cache;
using PonyuDev.SherpaOnnx.Tts.Config;
using PonyuDev.SherpaOnnx.Tts.Data;
using PonyuDev.SherpaOnnx.Tts.Engine;
using UnityEngine;

public enum InterviewerGender
{
    Unassigned = 0,
    Male = 1,
    Female = 2
}

public enum InterviewerVoiceProfile
{
    Ryan = 0,
    Amy = 1
}

public class TextToSpeechService : MonoBehaviour
{
    private const string ModelsSubfolder = "tts-models";

    [Header("Sherpa-ONNX")]
    [SerializeField] private bool initializeOnStart;

    [Header("Profils vocaux")]
    [SerializeField] private string amyProfile = "vits-piper-en_US-amy-medium";
    [SerializeField] private string ryanProfile = "vits-piper-en_US-ryan-medium";

    private readonly VoiceEndpoint _amy = new(InterviewerVoiceProfile.Amy);
    private readonly VoiceEndpoint _ryan = new(InterviewerVoiceProfile.Ryan);
    private readonly ConcurrentQueue<TtsPlaybackHandle> _cancelledHandles = new();
    private readonly List<ActivePlayback> _activePlaybacks = new();
    private readonly SemaphoreSlim _generationGate = new(1, 1);
    private readonly CancellationTokenSource _lifetimeCts = new();

    private Task _initializationTask;
    private int _activeGenerations;
    private bool _destroyed;
    private bool _cleanupScheduled;

    public bool IsReady => _amy.IsReady || _ryan.IsReady;
    public bool IsAmyReady => _amy.IsReady;
    public bool IsRyanReady => _ryan.IsReady;

    private void Start()
    {
        if (initializeOnStart)
            _ = InitializeAsync();
    }

    private void Update()
    {
        while (_cancelledHandles.TryDequeue(out var handle))
        {
            if (handle != null && !handle.IsStopped)
                handle.Stop();
        }
    }

    public static TextToSpeechService CreateForInterview(Transform parent)
    {
        var manager = new GameObject("InterviewTtsService");
        manager.SetActive(false);

        if (parent != null)
            manager.transform.SetParent(parent, false);

        var service = manager.AddComponent<TextToSpeechService>();
        service.initializeOnStart = true;
        manager.SetActive(true);
        return service;
    }

    public Task InitializeAsync()
    {
        if (_destroyed)
            return Task.FromException(new ObjectDisposedException(nameof(TextToSpeechService)));

        if (_initializationTask == null)
            _initializationTask = InitializeVoiceServicesAsync();

        return _initializationTask;
    }

    public void StopActivePlayback()
    {
        foreach (ActivePlayback playback in _activePlaybacks.ToArray())
        {
            playback.RequestCts.Cancel();
            if (playback.Handle != null && !playback.Handle.IsStopped)
                playback.Handle.Stop();
        }
    }

    public Task SpeakAsync(string text)
    {
        return SpeakAsync(text, InterviewerVoiceProfile.Amy, CancellationToken.None);
    }

    public Task SpeakAsync(
        string text,
        InterviewerVoiceProfile voice,
        CancellationToken cancellationToken = default)
    {
        return SpeakCoreAsync(text, voice, cancellationToken, false);
    }

    public Task SpeakToCompletionAsync(
        string text,
        InterviewerVoiceProfile voice,
        CancellationToken cancellationToken = default)
    {
        return SpeakCoreAsync(text, voice, cancellationToken, true);
    }

    private async Task SpeakCoreAsync(
        string text,
        InterviewerVoiceProfile voice,
        CancellationToken cancellationToken,
        bool waitForPlaybackCompletion)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            Debug.LogWarning("[TTS] Aucun texte à lire.");
            return;
        }

        await UniTask.SwitchToMainThread();

        var endpoint = GetEndpoint(voice);
        var requestTimer = Stopwatch.StartNew();
        var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken, _lifetimeCts.Token);
        bool linkedTokenTransferred = false;
        bool generationGateHeld = false;
        bool generationCounted = false;
        TtsPlaybackHandle playbackHandle = null;

        try
        {
            await AwaitTaskWithCancellation(InitializeAsync(), linkedCts.Token);

            var readyWaitMs = requestTimer.Elapsed.TotalMilliseconds;
            await AwaitTaskWithCancellation(endpoint.Ready.Task, linkedCts.Token);

            if (endpoint.Failure != null)
            {
                throw new InvalidOperationException(
                    $"The requested voice '{endpoint.Profile}' is unavailable: {endpoint.Failure.Message}",
                    endpoint.Failure);
            }

            var queueTimer = Stopwatch.StartNew();
            await _generationGate.WaitAsync(linkedCts.Token);
            generationGateHeld = true;
            var queueWaitMs = queueTimer.Elapsed.TotalMilliseconds;

            Interlocked.Increment(ref _activeGenerations);
            generationCounted = true;

            var generationAndPlayTimer = Stopwatch.StartNew();
            var handle = await endpoint.Cached.GenerateAndPlayWithHandleAsync(
                text, endpoint.Cached, linkedCts.Token);

            await UniTask.SwitchToMainThread();

            if (handle == null)
                throw new InvalidOperationException(
                    $"Sherpa-ONNX returned no playback handle for voice '{endpoint.Profile}'.");

            if (_destroyed || linkedCts.IsCancellationRequested)
            {
                handle.Dispose();
                linkedCts.Token.ThrowIfCancellationRequested();
                throw new ObjectDisposedException(nameof(TextToSpeechService));
            }

            playbackHandle = handle;
            // Voix propre à l'intervieweur qui parle (hauteur) et venant de sa place dans la salle (gauche/droite)
            IntervieweurAnime.AppliquerVoix(handle.Source);
            Track(handle, linkedCts);
            linkedTokenTransferred = true;

            var generateCacheAndPlayMs = generationAndPlayTimer.Elapsed.TotalMilliseconds;
            // Track owns the linked CTS after this point and may dispose it as
            // soon as a very short playback finishes. Only the caller token is
            // needed for this one-frame scheduling yield.
            await UniTask.Yield(PlayerLoopTiming.Update, cancellationToken);

            var firstPlayingFrame = handle.IsPlaying;
            Debug.Log(
                $"[TTS Metrics] voice={ProfileName(endpoint.Profile)} " +
                $"profile={endpoint.Cached.ActiveProfile?.profileName ?? "unavailable"} " +
                $"readyWaitMs={readyWaitMs:F1} " +
                $"generationQueueMs={queueWaitMs:F1} " +
                $"generateCacheAndPlayMs={generateCacheAndPlayMs:F1} " +
                $"requestToFirstPlayingFrameMs={requestTimer.Elapsed.TotalMilliseconds:F1} " +
                $"firstPlayingFrame={firstPlayingFrame} " +
                $"cacheEntries={((ITtsCacheControl)endpoint.Cached).ResultCacheCount}");
        }
        catch (OperationCanceledException)
        {
            Debug.Log($"[TTS] Request cancelled for voice {ProfileName(voice)}.");
            throw;
        }
        catch (Exception ex)
        {
            Debug.LogError($"[TTS] Request failed for voice {ProfileName(voice)}: {ex}");
            throw;
        }
        finally
        {
            if (generationCounted)
                Interlocked.Decrement(ref _activeGenerations);

            if (generationGateHeld)
                _generationGate.Release();

            if (!linkedTokenTransferred)
                linkedCts.Dispose();
        }

        if (waitForPlaybackCompletion && playbackHandle != null)
            await WaitForPlaybackAsync(playbackHandle, cancellationToken);
    }

    [ContextMenu("Test vocal - Amy")]
    private async void TestAmy()
    {
        await RunContextMenuTestAsync(
            "What is your name.", InterviewerVoiceProfile.Amy);
    }

    [ContextMenu("Test vocal - Ryan")]
    private async void TestRyan()
    {
        await RunContextMenuTestAsync(
            "Tell me about yourself.", InterviewerVoiceProfile.Ryan);
    }

    [ContextMenu("Diagnostic - Profils vocaux")]
    private void DiagnoseVoiceProfiles()
    {
        Debug.Log(
            $"[TTS] Amy ready={_amy.IsReady}, profile={_amy.Cached?.ActiveProfile?.profileName ?? "unavailable"}; " +
            $"Ryan ready={_ryan.IsReady}, profile={_ryan.Cached?.ActiveProfile?.profileName ?? "unavailable"}.");
    }

    private async Task RunContextMenuTestAsync(
        string text,
        InterviewerVoiceProfile voice)
    {
        try
        {
            await SpeakAsync(text, voice);
        }
        catch (Exception ex)
        {
            Debug.LogError($"[TTS] Test failed: {ex.Message}");
        }
    }

    private async Task InitializeVoiceServicesAsync()
    {
        var startupTimer = Stopwatch.StartNew();

        try
        {
            var settingsTimer = Stopwatch.StartNew();
            var settings = await TtsSettingsLoader.LoadAsync(
                null, _lifetimeCts.Token);
            await UniTask.SwitchToMainThread();

            Debug.Log(
                $"[TTS Metrics] settingsLoadMs={settingsTimer.Elapsed.TotalMilliseconds:F1} " +
                $"profiles={settings?.profiles?.Count ?? 0}");

            if (_destroyed || _lifetimeCts.IsCancellationRequested)
                throw new OperationCanceledException(_lifetimeCts.Token);

            if (settings?.profiles == null || settings.profiles.Count == 0)
                throw new InvalidOperationException("No TTS profiles were loaded.");

            if (settings.keepOnlyActiveProfile || settings.buildOnlyActiveProfile)
            {
                throw new InvalidOperationException(
                    "Both Amy and Ryan must be included. Disable keepOnlyActiveProfile and buildOnlyActiveProfile.");
            }

            var amy = FindProfile(settings, amyProfile);
            var ryan = FindProfile(settings, ryanProfile);

            var amyPreparationFailure = await PrepareProfileAsync(amy);
            var ryanPreparationFailure = await PrepareProfileAsync(ryan);

            await InitializeEndpointAsync(_amy, amy, amyPreparationFailure);
            if (!_destroyed && !_lifetimeCts.IsCancellationRequested)
                await InitializeEndpointAsync(_ryan, ryan, ryanPreparationFailure);
        }
        catch (OperationCanceledException ex)
        {
            FailEndpoint(_amy, ex);
            FailEndpoint(_ryan, ex);
        }
        catch (Exception ex)
        {
            FailEndpoint(_amy, ex);
            FailEndpoint(_ryan, ex);
        }
        finally
        {
            CompleteEndpoint(_amy);
            CompleteEndpoint(_ryan);

            if (!_destroyed)
            {
                Debug.Log(
                    $"[TTS Metrics] voiceBankReadyMs={startupTimer.Elapsed.TotalMilliseconds:F1} " +
                    $"amyReady={_amy.IsReady} ryanReady={_ryan.IsReady}");
            }
        }
    }

    private async Task<Exception> PrepareProfileAsync(TtsProfile profile)
    {
        if (profile == null)
            return new InvalidOperationException("The configured TTS profile was not found.");

        var timer = Stopwatch.StartNew();
        try
        {
            if (!await ProfileSourceResolver.EnsureLocalZipReadyAsync(
                    profile, ModelsSubfolder, "TextToSpeechService",
                    ct: _lifetimeCts.Token)
                || !await ProfileSourceResolver.EnsureRemoteReadyAsync(
                    profile, ModelsSubfolder, "TextToSpeechService",
                    ct: _lifetimeCts.Token)
                || !await ProfileSourceResolver.EnsureLocalReadyAsync(
                    profile, ModelsSubfolder, "TextToSpeechService",
                    ct: _lifetimeCts.Token))
            {
                throw new InvalidOperationException(
                    $"Model files for '{profile.profileName}' could not be prepared.");
            }

            await UniTask.SwitchToMainThread();
            Debug.Log(
                $"[TTS Metrics] profilePreparationMs={timer.Elapsed.TotalMilliseconds:F1} " +
                $"profile={profile.profileName}");
            return null;
        }
        catch (Exception ex)
        {
            if (!_destroyed)
                Debug.LogError(
                    $"[TTS] Could not prepare profile '{profile.profileName}': {ex.Message}");
            return ex;
        }
    }

    private async Task InitializeEndpointAsync(
        VoiceEndpoint endpoint,
        TtsProfile requestedProfile,
        Exception preparationFailure)
    {
        if (preparationFailure != null)
        {
            FailEndpoint(endpoint, preparationFailure);
            return;
        }

        if (requestedProfile == null)
        {
            FailEndpoint(endpoint, new InvalidOperationException(
                $"Profile '{ProfileName(endpoint.Profile)}' is missing from tts-settings.json."));
            return;
        }

        var engineInitializationTimer = Stopwatch.StartNew();
        var inner = new TtsService();
        endpoint.Inner = inner;

        try
        {
            await inner.InitializeAsync(ct: _lifetimeCts.Token);
            await UniTask.SwitchToMainThread();

            Debug.Log(
                $"[TTS Metrics] serviceInitializationMs={engineInitializationTimer.Elapsed.TotalMilliseconds:F1} " +
                $"requestedProfile={requestedProfile.profileName} " +
                $"initialProfile={inner.ActiveProfile?.profileName ?? "unavailable"}");

            if (_destroyed || _lifetimeCts.IsCancellationRequested)
                throw new OperationCanceledException(_lifetimeCts.Token);

            var loadedProfile = inner.ActiveProfile?.profileName;
            if (!string.Equals(
                    loadedProfile, requestedProfile.profileName,
                    StringComparison.Ordinal))
            {
                if (!inner.IsProfileAvailable(requestedProfile.profileName))
                {
                    throw new InvalidOperationException(
                        $"Profile '{requestedProfile.profileName}' is not available on this device.");
                }

                var switchTimer = Stopwatch.StartNew();
                await inner.SwitchProfileAsync(
                    requestedProfile.profileName, _lifetimeCts.Token);
                await UniTask.SwitchToMainThread();

                Debug.Log(
                    $"[TTS Metrics] profileSwitchMs={switchTimer.Elapsed.TotalMilliseconds:F1} " +
                    $"profile={requestedProfile.profileName}");
            }

            if (!inner.IsReady
                || !string.Equals(
                    inner.ActiveProfile?.profileName,
                    requestedProfile.profileName,
                    StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"TTS engine did not become ready with profile '{requestedProfile.profileName}'.");
            }

            if (_destroyed)
                throw new ObjectDisposedException(nameof(TextToSpeechService));

            endpoint.Cached = new CachedTtsService(
                inner, inner.Settings?.cache, transform);

            Debug.Log(
                $"[TTS] Voice ready: {requestedProfile.profileName} " +
                $"(nativePool={inner.EnginePoolSize}, cacheEntries={endpoint.Cached.ResultCacheCount}).");
        }
        catch (Exception ex)
        {
            FailEndpoint(endpoint, ex);
        }
        finally
        {
            CompleteEndpoint(endpoint);
        }
    }

    private void Track(TtsPlaybackHandle handle, CancellationTokenSource requestCts)
    {
        var playback = new ActivePlayback(handle, requestCts);
        _activePlaybacks.Add(playback);

        playback.CancellationRegistration = requestCts.Token.Register(
            () => _cancelledHandles.Enqueue(handle));

        playback.EndHandler = () => ReleasePlayback(playback);
        handle.Completed += playback.EndHandler;
        handle.Stopped += playback.EndHandler;

        if (handle.IsStopped)
            ReleasePlayback(playback);
    }

    private void ReleasePlayback(ActivePlayback playback)
    {
        if (playback == null || playback.Released)
            return;

        playback.Released = true;
        if (playback.EndHandler != null)
        {
            playback.Handle.Completed -= playback.EndHandler;
            playback.Handle.Stopped -= playback.EndHandler;
        }

        _activePlaybacks.Remove(playback);
        playback.CancellationRegistration.Dispose();
        playback.RequestCts.Dispose();
    }

    private void FailEndpoint(VoiceEndpoint endpoint, Exception exception)
    {
        if (endpoint.Failure == null)
            endpoint.Failure = exception;

        CompleteEndpoint(endpoint);

        if (!_destroyed)
        {
            Debug.LogError(
                $"[TTS] Voice {ProfileName(endpoint.Profile)} unavailable: {exception.Message}");
        }
    }

    private static void CompleteEndpoint(VoiceEndpoint endpoint)
    {
        endpoint.Ready.TrySetResult(true);
    }

    private static TtsProfile FindProfile(TtsSettingsData settings, string profileName)
    {
        if (settings?.profiles == null)
            return null;

        for (int i = 0; i < settings.profiles.Count; i++)
        {
            var profile = settings.profiles[i];
            if (profile != null
                && string.Equals(
                    profile.profileName, profileName,
                    StringComparison.Ordinal))
            {
                return profile;
            }
        }

        return null;
    }

    private static string ProfileName(InterviewerVoiceProfile profile)
    {
        return profile == InterviewerVoiceProfile.Amy
            ? "Amy"
            : "Ryan";
    }

    private VoiceEndpoint GetEndpoint(InterviewerVoiceProfile voice)
    {
        switch (voice)
        {
            case InterviewerVoiceProfile.Amy:
                return _amy;
            case InterviewerVoiceProfile.Ryan:
                return _ryan;
            default:
                throw new ArgumentOutOfRangeException(nameof(voice), voice, null);
        }
    }

    private static async Task AwaitTaskWithCancellation(
        Task task,
        CancellationToken cancellationToken)
    {
        if (!cancellationToken.CanBeCanceled)
        {
            await task;
            return;
        }

        var cancellation = new TaskCompletionSource<bool>();
        using (cancellationToken.Register(
                   () => cancellation.TrySetResult(true)))
        {
            var completed = await Task.WhenAny(task, cancellation.Task);
            if (completed != task)
                cancellationToken.ThrowIfCancellationRequested();
        }

        await task;
    }

    private static async Task WaitForPlaybackAsync(
        TtsPlaybackHandle handle,
        CancellationToken cancellationToken)
    {
        if (handle == null || handle.IsStopped)
            return;

        var completion = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        Action finish = () => completion.TrySetResult(true);
        handle.Completed += finish;
        handle.Stopped += finish;

        try
        {
            if (!handle.IsStopped)
                await AwaitTaskWithCancellation(completion.Task, cancellationToken);
        }
        finally
        {
            handle.Completed -= finish;
            handle.Stopped -= finish;
        }
    }

    private void OnDestroy()
    {
        _destroyed = true;
        _lifetimeCts.Cancel();

        var snapshot = _activePlaybacks.ToArray();
        foreach (var playback in snapshot)
        {
            playback.Handle?.Dispose();
            ReleasePlayback(playback);
        }

        if (_initializationTask == null || _initializationTask.IsCompleted)
        {
            if (Volatile.Read(ref _activeGenerations) == 0)
            {
                DisposeOwnedServices();
                _lifetimeCts.Dispose();
            }
            else
                ScheduleCleanupWhenIdle();
        }
        else
        {
            ScheduleCleanupWhenIdle();
        }

        while (_cancelledHandles.TryDequeue(out _)) { }
    }

    private void ScheduleCleanupWhenIdle()
    {
        if (_cleanupScheduled)
            return;

        _cleanupScheduled = true;
        _ = DisposeServicesWhenIdleAsync();
    }

    private async Task DisposeServicesWhenIdleAsync()
    {
        if (_initializationTask != null)
        {
            try { await _initializationTask; }
            catch { /* initialization already reported its failure */ }
        }

        while (Volatile.Read(ref _activeGenerations) > 0)
            await Task.Delay(10);

        DisposeOwnedServices();
        _lifetimeCts.Dispose();
    }

    private void DisposeOwnedServices()
    {
        DisposeEndpoint(_amy);
        DisposeEndpoint(_ryan);
    }

    private static void DisposeEndpoint(VoiceEndpoint endpoint)
    {
        if (endpoint.Cached != null)
        {
            endpoint.Cached.Dispose();
            endpoint.Cached = null;
            endpoint.Inner = null;
        }
        else if (endpoint.Inner != null)
        {
            endpoint.Inner.Dispose();
            endpoint.Inner = null;
        }
    }

    private sealed class VoiceEndpoint
    {
        public readonly InterviewerVoiceProfile Profile;
        public readonly TaskCompletionSource<bool> Ready =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TtsService Inner;
        public CachedTtsService Cached;
        public Exception Failure;

        public bool IsReady => Failure == null && Cached != null && Cached.IsReady;

        public VoiceEndpoint(InterviewerVoiceProfile profile)
        {
            Profile = profile;
        }
    }

    private sealed class ActivePlayback
    {
        public readonly TtsPlaybackHandle Handle;
        public readonly CancellationTokenSource RequestCts;
        public CancellationTokenRegistration CancellationRegistration;
        public Action EndHandler;
        public bool Released;

        public ActivePlayback(
            TtsPlaybackHandle handle,
            CancellationTokenSource requestCts)
        {
            Handle = handle;
            RequestCts = requestCts;
        }
    }
}
