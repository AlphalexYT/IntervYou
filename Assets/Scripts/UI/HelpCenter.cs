using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.Video;

/// <summary>
/// "Help" page: video tutorials and frequently asked questions.
/// Content comes from a folder of StreamingAssets/Help (videos.json, faq.json, videos/*.mp4), so the team can
/// change it without touching the code:
///  - teacher help: StreamingAssets/Help            (TeacherHelpFolder)
///  - student help: StreamingAssets/Help/student    (StudentHelpFolder)
/// Used in two places:
///  - teacher Help page: built inside the empty "help-page" container of MainLayout.uxml
///    (styles in Responsive.uss, section "Help page");
///  - HelpWindow: the help window opened from the home screen, the sign-in screens and the student menu
///    (styles in Resources/HelpWindow.uss), available without signing in.
/// </summary>
public class HelpCenter
{
    [Serializable] private class VideoEntry { public string file; public string title; public string description; }
    [Serializable] private class VideoList { public List<VideoEntry> videos = new List<VideoEntry>(); }
    [Serializable] private class FaqItem { public string question; public string answer; }
    [Serializable] private class FaqCategory { public string title; public List<FaqItem> items = new List<FaqItem>(); }
    [Serializable] private class FaqContent { public List<FaqCategory> categories = new List<FaqCategory>(); }

    public static string HelpFolder => Path.Combine(Application.streamingAssetsPath, "Help");
    public static string TeacherHelpFolder => HelpFolder;
    public static string StudentHelpFolder => Path.Combine(HelpFolder, "student");

    private readonly VisualElement page;
    private readonly string contentFolder;   // folder that holds faq.json, videos.json and videos/
    private readonly string searchExample;   // examples shown in the empty search field
    private bool built;

    // Video player
    private VisualElement screen;
    private Label screenMessage, nowTitle, nowDescription, timeLabel;
    private VisualElement progressFill;
    private Button playButton;
    private Button sizeButton;               // "Larger video" / "Smaller video"
    private VisualElement videoLayout;       // player + list (row, or column when the video is larger)
    private VisualElement playerColumn;      // video, controls and title of the current video
    private ScrollView helpScroll;
    private readonly List<Button> videoCards = new List<Button>();
    private GameObject playerObject;
    private VideoPlayer player;
    private RenderTexture texture;

    // FAQ
    private TextField search;
    private VisualElement faqList;
    private Label faqEmpty;
    private readonly List<(VisualElement item, string text, VisualElement category)> faqItems = new List<(VisualElement, string, VisualElement)>();

    // Teacher Help page of MainLayout.uxml (teacher content)
    public HelpCenter(VisualElement root)
    {
        page = root?.Q<VisualElement>("help-page");
        contentFolder = TeacherHelpFolder;
        searchExample = "password, import, PDF";
        if (page == null)
            Debug.LogError("[HELP] MainLayout.uxml: 'help-page' was not found.");
    }

    // Help built inside any container (used by HelpWindow), with the content of the given folder
    public HelpCenter(VisualElement container, string folder, string searchExamples)
    {
        page = container;
        contentFolder = string.IsNullOrEmpty(folder) ? TeacherHelpFolder : folder;
        searchExample = string.IsNullOrEmpty(searchExamples) ? "password" : searchExamples;
    }

    public void OnShown()
    {
        if (page == null)
            return;
        if (!built)
        {
            Build();
            built = true;
        }
    }

    /// <summary>Called when the Help page is hidden: the video stops and its resources are released.</summary>
    public void OnHidden()
    {
        DisposePlayer();
        foreach (Button card in videoCards)
            card.RemoveFromClassList("help-video-card--on");
        if (screenMessage != null)
        {
            screenMessage.text = "Choose a tutorial in the list.";
            screenMessage.style.display = DisplayStyle.Flex;
        }
        SetPlaying(false);
    }

    // ---------------- Page ----------------

    private void Build()
    {
        page.Clear();
        ScrollView scroll = Add(page, new ScrollView(ScrollViewMode.Vertical) { name = "help-scroll" }, "help-scroll");
        scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
        helpScroll = scroll;

        // Video tutorials
        VisualElement videos = Add(scroll, new VisualElement { name = "help-videos" }, "help-section");
        Add(videos, new Label("Video tutorials"), "help-section-title");
        Add(videos, new Label("Short videos that show each task step by step, with the real screens of Interv_You."), "help-section-text");
        VisualElement layout = Add(videos, new VisualElement(), "help-video-layout");
        videoLayout = layout;

        playerColumn = Add(layout, new VisualElement(), "help-player");
        screen = Add(playerColumn, new VisualElement { name = "help-video-screen" }, "help-video-screen");
        screenMessage = Add(screen, new Label("Choose a tutorial in the list."), "help-video-message");
        VisualElement controls = Add(playerColumn, new VisualElement(), "help-video-controls");
        playButton = Add(controls, new Button(TogglePlay) { name = "help-video-play", text = "Play" }, "help-video-button");
        playButton.SetEnabled(false);
        VisualElement track = Add(controls, new VisualElement(), "help-video-track");
        progressFill = Add(track, new VisualElement(), "help-video-fill");
        track.RegisterCallback<PointerDownEvent>(evt => Seek(track, evt.localPosition.x));
        timeLabel = Add(controls, new Label("0:00 / 0:00") { name = "help-video-time" }, "help-video-time");
        // Larger video: the player takes the whole width and the list of tutorials goes below it
        sizeButton = Add(controls, new Button(ToggleSize) { name = "help-video-size", text = "Larger video" }, "help-video-button");
        sizeButton.AddToClassList("help-video-size");
        nowTitle = Add(playerColumn, new Label(string.Empty) { name = "help-video-now" }, "help-video-now");
        nowDescription = Add(playerColumn, new Label(string.Empty), "help-video-now-text");

        VisualElement list = Add(layout, new VisualElement { name = "help-video-list" }, "help-video-list");
        VideoList entries = LoadJson<VideoList>(contentFolder, "videos.json", out string videoError);
        if (entries == null || entries.videos == null || entries.videos.Count == 0)
        {
            Add(list, new Label(videoError ?? "No tutorial is available yet."), "help-empty");
        }
        else
        {
            int number = 1;
            foreach (VideoEntry entry in entries.videos)
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.title)) continue;
                VideoEntry current = entry;
                string path = string.IsNullOrWhiteSpace(entry.file) ? null : Path.Combine(contentFolder, "videos", entry.file);
                bool available = path != null && File.Exists(path);
                Button card = Add(list, new Button { name = "help-video-" + number }, "help-video-card");
                Add(card, new Label(number.ToString()), "help-video-number");
                VisualElement texts = Add(card, new VisualElement(), "help-video-texts");
                Add(texts, new Label(entry.title.Trim()), "help-video-title");
                Add(texts, new Label(available ? (entry.description ?? string.Empty) : "Video coming soon."), "help-video-text");
                card.SetEnabled(available);
                card.clicked += () => Select(card, current, path);
                videoCards.Add(card);
                number++;
            }
        }

        // FAQ
        VisualElement faq = Add(scroll, new VisualElement { name = "help-faq" }, "help-section");
        Add(faq, new Label("Frequently asked questions"), "help-section-title");
        search = Add(faq, new TextField { name = "help-faq-search" }, "help-search");
        search.textEdition.placeholder = "Search the questions (for example: " + searchExample + ")";
        search.textEdition.hidePlaceholderOnFocus = false;
        search.RegisterValueChangedCallback(evt => Filter(evt.newValue));
        faqList = Add(faq, new VisualElement { name = "help-faq-list" }, "help-faq-list");
        faqEmpty = Add(faq, new Label("No question matches your search."), "help-empty");
        faqEmpty.style.display = DisplayStyle.None;

        FaqContent content = LoadJson<FaqContent>(contentFolder, "faq.json", out string faqError);
        if (content == null || content.categories == null || content.categories.Count == 0)
        {
            faqEmpty.text = faqError ?? "No question is available yet.";
            faqEmpty.style.display = DisplayStyle.Flex;
            return;
        }
        foreach (FaqCategory category in content.categories)
        {
            if (category == null || category.items == null || category.items.Count == 0) continue;
            VisualElement block = Add(faqList, new VisualElement(), "help-faq-category");
            Add(block, new Label(category.title ?? string.Empty), "help-faq-category-title");
            foreach (FaqItem item in category.items)
            {
                if (item == null || string.IsNullOrWhiteSpace(item.question)) continue;
                VisualElement row = Add(block, new VisualElement(), "help-faq-item");
                Button question = Add(row, new Button { text = "+  " + item.question.Trim() }, "help-faq-question");
                Label answer = Add(row, new Label(item.answer ?? string.Empty), "help-faq-answer");
                answer.style.display = DisplayStyle.None;
                string questionText = item.question.Trim();
                question.clicked += () =>
                {
                    bool open = answer.style.display == DisplayStyle.None;
                    answer.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
                    question.text = (open ? "−  " : "+  ") + questionText;
                    row.EnableInClassList("help-faq-item--open", open);
                };
                faqItems.Add((row, (category.title + " " + item.question + " " + item.answer).ToLowerInvariant(), block));
            }
        }
    }

    private void Filter(string text)
    {
        string query = (text ?? string.Empty).Trim().ToLowerInvariant();
        int visible = 0;
        HashSet<VisualElement> shownCategories = new HashSet<VisualElement>();
        foreach ((VisualElement item, string searchable, VisualElement category) in faqItems)
        {
            bool match = query.Length == 0 || searchable.Contains(query);
            item.style.display = match ? DisplayStyle.Flex : DisplayStyle.None;
            if (match) { visible++; shownCategories.Add(category); }
        }
        foreach (VisualElement category in faqList.Children())
            category.style.display = shownCategories.Contains(category) ? DisplayStyle.Flex : DisplayStyle.None;
        faqEmpty.style.display = visible == 0 ? DisplayStyle.Flex : DisplayStyle.None;
    }

    // ---------------- Video ----------------

    private void Select(Button card, VideoEntry entry, string path)
    {
        foreach (Button other in videoCards)
            other.EnableInClassList("help-video-card--on", other == card);
        nowTitle.text = entry.title ?? string.Empty;
        nowDescription.text = entry.description ?? string.Empty;
        if (path == null || !File.Exists(path))
        {
            screenMessage.text = "This video is not available yet.";
            screenMessage.style.display = DisplayStyle.Flex;
            return;
        }
        EnsurePlayer();
        player.Stop();
        player.url = new Uri(path).AbsoluteUri;
        screenMessage.text = "Loading…";
        screenMessage.style.display = DisplayStyle.Flex;
        playButton.SetEnabled(false);
        SetPlaying(false);
        player.Prepare();
    }

    private void EnsurePlayer()
    {
        if (player != null)
            return;
        texture = new RenderTexture(1920, 1080, 0, RenderTextureFormat.ARGB32) { name = "HelpVideoTexture" };
        texture.Create();
        screen.style.backgroundImage = Background.FromRenderTexture(texture);
        playerObject = new GameObject("HelpVideoPlayer");
        player = playerObject.AddComponent<VideoPlayer>();
        player.playOnAwake = false;
        player.isLooping = false;
        player.renderMode = VideoRenderMode.RenderTexture;
        player.targetTexture = texture;
        player.audioOutputMode = VideoAudioOutputMode.None;
        player.prepareCompleted += OnPrepared;
        player.loopPointReached += OnFinished;
        player.errorReceived += OnError;
        screen.schedule.Execute(UpdateProgress).Every(200);
    }

    private void OnPrepared(VideoPlayer source)
    {
        screenMessage.style.display = DisplayStyle.None;
        playButton.SetEnabled(true);
        source.Play();
        SetPlaying(true);
    }

    private void OnFinished(VideoPlayer source)
    {
        SetPlaying(false);
    }

    private void OnError(VideoPlayer source, string message)
    {
        Debug.LogWarning("[HELP] Video could not be played: " + message);
        screenMessage.text = "This video could not be played.";
        screenMessage.style.display = DisplayStyle.Flex;
        playButton.SetEnabled(false);
        SetPlaying(false);
    }

    private void TogglePlay()
    {
        if (player == null || !player.isPrepared)
            return;
        if (player.isPlaying) player.Pause(); else player.Play();
        SetPlaying(player.isPlaying);
    }

    private void ToggleSize()
    {
        if (videoLayout == null)
            return;
        bool wide = !videoLayout.ClassListContains("help-video-layout--wide");
        videoLayout.EnableInClassList("help-video-layout--wide", wide);
        sizeButton.text = wide ? "Smaller video" : "Larger video";
        // Once the new layout is computed, bring the video and its controls into view
        if (helpScroll != null && playerColumn != null)
            helpScroll.schedule.Execute(() => helpScroll.ScrollTo(playerColumn)).ExecuteLater(50);
    }

    private void SetPlaying(bool playing)
    {
        if (playButton != null)
            playButton.text = playing ? "Pause" : "Play";
    }

    private void Seek(VisualElement track, float x)
    {
        if (player == null || !player.isPrepared || player.length <= 0 || track.layout.width <= 0)
            return;
        player.time = Mathf.Clamp01(x / track.layout.width) * player.length;
    }

    private void UpdateProgress()
    {
        if (player == null || progressFill == null)
            return;
        double length = player.isPrepared ? player.length : 0;
        double time = player.isPrepared ? player.time : 0;
        progressFill.style.width = Length.Percent(length > 0 ? (float)(time / length * 100.0) : 0f);
        timeLabel.text = Clock(time) + " / " + Clock(length);
    }

    private static string Clock(double seconds)
    {
        int s = Mathf.Max(0, Mathf.RoundToInt((float)seconds));
        return (s / 60) + ":" + (s % 60).ToString("00");
    }

    private void DisposePlayer()
    {
        if (player != null)
        {
            player.prepareCompleted -= OnPrepared;
            player.loopPointReached -= OnFinished;
            player.errorReceived -= OnError;
            player.Stop();
            player.targetTexture = null;
            player = null;
        }
        if (texture != null)
        {
            texture.Release();
            UnityEngine.Object.Destroy(texture);
            texture = null;
        }
        if (playerObject != null)
        {
            UnityEngine.Object.Destroy(playerObject);
            playerObject = null;
        }
        if (screen != null)
            screen.style.backgroundImage = StyleKeyword.None;
        if (progressFill != null)
            progressFill.style.width = Length.Percent(0);
        if (timeLabel != null)
            timeLabel.text = "0:00 / 0:00";
        playButton?.SetEnabled(false);
    }

    // ---------------- Helpers ----------------

    // Reads folder/fileName (null + a message for the page when the file is missing or invalid)
    private static T LoadJson<T>(string folder, string fileName, out string error) where T : class
    {
        error = null;
        string path = Path.Combine(folder, fileName);
        try
        {
            if (!File.Exists(path))
            {
                error = "The help content is missing (" + fileName + ").";
                return null;
            }
            return JsonUtility.FromJson<T>(File.ReadAllText(path));
        }
        catch (Exception exception)
        {
            Debug.LogWarning("[HELP] " + fileName + " could not be read: " + exception.Message);
            error = "The help content could not be read (" + fileName + ").";
            return null;
        }
    }

    private static T Add<T>(VisualElement parent, T child, string className) where T : VisualElement
    {
        child.AddToClassList(className);
        parent.Add(child);
        return child;
    }
}
