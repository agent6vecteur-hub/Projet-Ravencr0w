using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Glitchborn.Editor.GeminiAssetStudio
{
    /// <summary>
    /// Unity Editor window for generating Glitchborn textures, concept art, URP materials (Nano Banana 2.1),
    /// and adaptive enemy voice taunts (Gemini 3.8 TTS) directly into the Unity project.
    /// </summary>
    public sealed class GeminiAssetStudioWindow : EditorWindow
    {
        private const string WindowTitle = "Gemini Asset Studio";

        private readonly GeminiApiClient _client = new GeminiApiClient();
        private CancellationTokenSource _activeCts;
        private bool _isBusy;

        // Header & Key UI
        private Label _keyBadge;
        private TextField _apiKeyField;
        private Label _statusLabel;

        // Tabs
        private Button _imageTabButton;
        private Button _audioTabButton;
        private VisualElement _imagePanel;
        private VisualElement _audioPanel;

        // Image Tab UI
        private DropdownField _imageModelDropdown;
        private DropdownField _aspectRatioDropdown;
        private DropdownField _imageSizeDropdown;
        private TextField _imagePromptField;
        private ObjectField _referenceTextureField;
        private TextField _imageFolderField;
        private TextField _imageFileNameField;
        private Toggle _createUrpMaterialToggle;
        private Button _generateImageButton;
        private Button _cancelImageButton;
        private Image _previewImage;
        private Label _previewPlaceholder;
        private Label _imageResultInfo;
        private Button _revealImageButton;
        private Button _useAsReferenceButton;
        private Texture2D _lastGeneratedTexture;
        private string _lastImageAssetPath;

        // Audio Tab UI
        private DropdownField _ttsModelDropdown;
        private DropdownField _voiceDropdown;
        private TextField _styleField;
        private TextField _transcriptField;
        private TextField _audioFolderField;
        private TextField _audioFileNameField;
        private Button _generateAudioButton;
        private Button _cancelAudioButton;
        private Label _audioResultInfo;
        private Button _playAudioButton;
        private Button _stopAudioButton;
        private Button _revealAudioButton;
        private AudioClip _lastGeneratedClip;
        private string _lastAudioAssetPath;

        [MenuItem("Tools/Glitchborn/Gemini Asset Studio")]
        public static void ShowWindow()
        {
            var window = GetWindow<GeminiAssetStudioWindow>();
            window.titleContent = new GUIContent(WindowTitle);
            window.minSize = new Vector2(460f, 640f);
            window.Show();
        }

        private void OnDisable()
        {
            CancelActiveRequest();
            StopAudioClipPreview();
        }

        public void CreateGUI()
        {
            VisualElement root = rootVisualElement;
            root.Clear();
            root.AddToClassList("gb-root");
            LoadStylesheet(root);

            BuildHeader(root);
            BuildApiKeySection(root);
            BuildTabBar(root);

            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("gb-grow");
            root.Add(scroll);

            _imagePanel = BuildImagePanel();
            _audioPanel = BuildAudioPanel();
            scroll.Add(_imagePanel);
            scroll.Add(_audioPanel);

            _statusLabel = new Label("Ready. Enter a prompt or pick a Glitchborn preset to generate assets.");
            _statusLabel.AddToClassList("gb-status");
            root.Add(_statusLabel);

            SelectTab(isImageTab: true);
            RefreshApiKeyUi();
        }

        private void LoadStylesheet(VisualElement root)
        {
            StyleSheet sheet = null;
            MonoScript script = MonoScript.FromScriptableObject(this);
            if (script != null)
            {
                string scriptPath = AssetDatabase.GetAssetPath(script);
                string dir = Path.GetDirectoryName(scriptPath)?.Replace('\\', '/');
                if (!string.IsNullOrEmpty(dir))
                {
                    sheet = AssetDatabase.LoadAssetAtPath<StyleSheet>($"{dir}/GeminiAssetStudio.uss");
                }
            }

            if (sheet == null)
            {
                sheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(
                    "Assets/Scripts/Editor/GeminiAssetStudio/GeminiAssetStudio.uss");
            }

            if (sheet != null)
            {
                root.styleSheets.Add(sheet);
            }
        }

        private void BuildHeader(VisualElement parent)
        {
            var header = new VisualElement();
            header.AddToClassList("gb-header");

            var titleStack = new VisualElement();
            var title = new Label("GLITCHBORN // GEMINI ASSET STUDIO");
            title.AddToClassList("gb-title");
            var subtitle = new Label("Nano Banana 2.1 (Images & URP Materials)  •  Gemini 3.8 TTS (Enemy Voices)");
            subtitle.AddToClassList("gb-subtitle");
            titleStack.Add(title);
            titleStack.Add(subtitle);

            _keyBadge = new Label();
            _keyBadge.AddToClassList("gb-badge");

            header.Add(titleStack);
            header.Add(_keyBadge);
            parent.Add(header);
        }

        private void BuildApiKeySection(VisualElement parent)
        {
            var card = new VisualElement();
            card.AddToClassList("gb-card");

            var label = new Label("GEMINI API KEY (STORED LOCALLY IN EDITORPREFS — NEVER COMMITTED)");
            label.AddToClassList("gb-section-title");
            card.Add(label);

            var row = new VisualElement();
            row.AddToClassList("gb-row");

            _apiKeyField = new TextField { isPasswordField = true };
            _apiKeyField.AddToClassList("gb-grow");
            _apiKeyField.AddToClassList("gb-mr-6");

            var saveBtn = new Button(() =>
            {
                _client.SaveApiKey(_apiKeyField.value);
                RefreshApiKeyUi();
                SetStatus("Gemini API key saved locally in EditorPrefs.", StatusTone.Ok);
            })
            { text = "Save" };
            saveBtn.AddToClassList("gb-secondary-btn");
            saveBtn.AddToClassList("gb-mr-6");

            var clearBtn = new Button(() =>
            {
                _client.ClearApiKey();
                _apiKeyField.SetValueWithoutNotify(string.Empty);
                RefreshApiKeyUi();
                SetStatus("Cleared saved EditorPrefs API key.", StatusTone.Normal);
            })
            { text = "Clear" };
            clearBtn.AddToClassList("gb-secondary-btn");
            clearBtn.AddToClassList("gb-mr-6");

            var getKeyBtn = new Button(() => Application.OpenURL("https://aistudio.google.com/apikey"))
            { text = "Get Key" };
            getKeyBtn.AddToClassList("gb-secondary-btn");

            row.Add(_apiKeyField);
            row.Add(saveBtn);
            row.Add(clearBtn);
            row.Add(getKeyBtn);
            card.Add(row);

            parent.Add(card);
        }

        private void BuildTabBar(VisualElement parent)
        {
            var tabs = new VisualElement();
            tabs.AddToClassList("gb-tabs");

            _imageTabButton = new Button(() => SelectTab(true)) { text = "Images & Textures (Nano Banana 2.1)" };
            _imageTabButton.AddToClassList("gb-tab-btn");
            _imageTabButton.AddToClassList("gb-mr-6");

            _audioTabButton = new Button(() => SelectTab(false)) { text = "Voice & Taunts (Gemini 3.8 TTS)" };
            _audioTabButton.AddToClassList("gb-tab-btn");

            tabs.Add(_imageTabButton);
            tabs.Add(_audioTabButton);
            parent.Add(tabs);
        }

        private VisualElement BuildImagePanel()
        {
            var container = new VisualElement();

            // Presets Card
            var presetCard = new VisualElement();
            presetCard.AddToClassList("gb-card");
            var presetHeader = new Label("GLITCHBORN PRESETS");
            presetHeader.AddToClassList("gb-section-title");
            presetCard.Add(presetHeader);

            var presetRow = new VisualElement();
            presetRow.AddToClassList("gb-row");
            presetRow.AddToClassList("gb-row--wrap");

            presetRow.Add(MakePresetButton("Arena Floor Tile", () => ApplyImagePreset(
                "Seamless tileable top-down game albedo texture of dark cyber-obsidian arena floor panels with subtle glowing cyan glitch circuit seams and weathered micro-scratches, flat even lighting, PBR game asset, no perspective",
                "1:1", "Assets/Materials", "T_GlitchArena_Floor", true)));

            presetRow.Add(MakePresetButton("Enemy Armor Trim", () => ApplyImagePreset(
                "Seamless PBR metallic armor texture for a cybernetic adaptive combat enemy, brushed dark titanium plates with glowing magenta and cyan glitch energy veins, clean game texture, flat lighting",
                "1:1", "Assets/Materials", "T_AdaptiveEnemy_Armor", true)));

            presetRow.Add(MakePresetButton("Dash Ability Icon", () => ApplyImagePreset(
                "Stylized video game HUD ability icon for a cybernetic glitch dash, sleek electric cyan energy silhouette streaking forward with digital shards, centered on a clean dark slate background, high contrast crisp vector look",
                "1:1", "Assets/Materials", "Icon_GlitchDash", false)));

            presetRow.Add(MakePresetButton("Boss Concept Art", () => ApplyImagePreset(
                "Concept art of a sleek adaptive sci-fi combat hunter boss in a dark neon-lit cyber arena, obsidian exoskeleton with shifting cyan hologram armor plates, dramatic rim lighting, AAA action game art style",
                "16:9", "Assets/Materials", "Concept_GlitchbornBoss", false)));

            presetCard.Add(presetRow);
            container.Add(presetCard);

            // Settings Card
            var configCard = new VisualElement();
            configCard.AddToClassList("gb-card");
            var configHeader = new Label("IMAGE GENERATION SETTINGS");
            configHeader.AddToClassList("gb-section-title");
            configCard.Add(configHeader);

            _imageModelDropdown = new DropdownField(
                "Model",
                new List<string>
                {
                    "gemini-nano-banana-2.1",
                    "gemini-3-pro-image",
                    "gemini-3.1-flash-lite-image"
                },
                0);
            _imageModelDropdown.AddToClassList("gb-mb-6");
            configCard.Add(_imageModelDropdown);

            var ratioRow = new VisualElement();
            ratioRow.AddToClassList("gb-row");

            _aspectRatioDropdown = new DropdownField(
                "Aspect",
                new List<string> { "1:1", "16:9", "9:16", "4:3", "3:4", "3:2", "2:3" },
                0);
            _aspectRatioDropdown.AddToClassList("gb-grow");
            _aspectRatioDropdown.AddToClassList("gb-mr-6");

            _imageSizeDropdown = new DropdownField(
                "Size",
                new List<string> { "1K", "2K", "4K" },
                0);
            _imageSizeDropdown.AddToClassList("gb-grow");

            ratioRow.Add(_aspectRatioDropdown);
            ratioRow.Add(_imageSizeDropdown);
            configCard.Add(ratioRow);

            _imagePromptField = new TextField("Prompt")
            {
                multiline = true,
                value = "Seamless tileable top-down game albedo texture of dark cyber-obsidian arena floor panels with subtle glowing cyan glitch circuit seams, flat PBR lighting"
            };
            _imagePromptField.AddToClassList("gb-multiline");
            _imagePromptField.AddToClassList("gb-mb-6");
            configCard.Add(_imagePromptField);

            _referenceTextureField = new ObjectField("Reference Image (Optional)")
            {
                objectType = typeof(Texture2D),
                allowSceneObjects = false
            };
            _referenceTextureField.AddToClassList("gb-mb-6");
            configCard.Add(_referenceTextureField);

            var outputRow = new VisualElement();
            outputRow.AddToClassList("gb-row");

            _imageFolderField = new TextField("Folder") { value = "Assets/Materials" };
            _imageFolderField.AddToClassList("gb-grow");
            _imageFolderField.AddToClassList("gb-mr-6");

            _imageFileNameField = new TextField("File Name") { value = "T_GlitchArena_Floor" };
            _imageFileNameField.AddToClassList("gb-grow");

            outputRow.Add(_imageFolderField);
            outputRow.Add(_imageFileNameField);
            configCard.Add(outputRow);

            _createUrpMaterialToggle = new Toggle("Auto-create URP Lit Material (.mat)") { value = true };
            _createUrpMaterialToggle.AddToClassList("gb-mb-6");
            configCard.Add(_createUrpMaterialToggle);

            var actionRow = new VisualElement();
            actionRow.AddToClassList("gb-row");

            _generateImageButton = new Button(() => _ = RunImageGenerationAsync())
            { text = "Generate Image" };
            _generateImageButton.AddToClassList("gb-primary-btn");
            _generateImageButton.AddToClassList("gb-grow");
            _generateImageButton.AddToClassList("gb-mr-6");

            _cancelImageButton = new Button(CancelActiveRequest) { text = "Cancel" };
            _cancelImageButton.AddToClassList("gb-secondary-btn");
            _cancelImageButton.SetEnabled(false);

            actionRow.Add(_generateImageButton);
            actionRow.Add(_cancelImageButton);
            configCard.Add(actionRow);

            container.Add(configCard);

            // Preview Card
            var previewCard = new VisualElement();
            previewCard.AddToClassList("gb-card");
            var previewHeader = new Label("PREVIEW & OUTPUT");
            previewHeader.AddToClassList("gb-section-title");
            previewCard.Add(previewHeader);

            var previewBox = new VisualElement();
            previewBox.AddToClassList("gb-preview-box");

            _previewPlaceholder = new Label("Generated image will appear here.");
            _previewPlaceholder.AddToClassList("gb-hint");
            _previewImage = new Image { scaleMode = ScaleMode.ScaleToFit };
            _previewImage.AddToClassList("gb-preview-image");
            _previewImage.AddToClassList("gb-hidden");

            previewBox.Add(_previewPlaceholder);
            previewBox.Add(_previewImage);
            previewCard.Add(previewBox);

            _imageResultInfo = new Label("No image generated yet.");
            _imageResultInfo.AddToClassList("gb-hint");
            _imageResultInfo.AddToClassList("gb-mb-6");
            previewCard.Add(_imageResultInfo);

            var previewActions = new VisualElement();
            previewActions.AddToClassList("gb-row");

            _revealImageButton = new Button(() => RevealAsset(_lastImageAssetPath)) { text = "Select in Project" };
            _revealImageButton.AddToClassList("gb-secondary-btn");
            _revealImageButton.AddToClassList("gb-mr-6");
            _revealImageButton.SetEnabled(false);

            _useAsReferenceButton = new Button(() =>
            {
                if (_lastGeneratedTexture != null)
                {
                    _referenceTextureField.value = _lastGeneratedTexture;
                    SetStatus("Loaded generated texture as Reference Image for iterative editing.", StatusTone.Ok);
                }
            })
            { text = "Use as Reference" };
            _useAsReferenceButton.AddToClassList("gb-secondary-btn");
            _useAsReferenceButton.SetEnabled(false);

            previewActions.Add(_revealImageButton);
            previewActions.Add(_useAsReferenceButton);
            previewCard.Add(previewActions);

            container.Add(previewCard);
            return container;
        }

        private VisualElement BuildAudioPanel()
        {
            var container = new VisualElement();

            // Presets Card
            var presetCard = new VisualElement();
            presetCard.AddToClassList("gb-card");
            var presetHeader = new Label("GLITCHBORN ADAPTIVE AI VOICE PRESETS");
            presetHeader.AddToClassList("gb-section-title");
            presetCard.Add(presetHeader);

            var presetRow = new VisualElement();
            presetRow.AddToClassList("gb-row");
            presetRow.AddToClassList("gb-row--wrap");

            presetRow.Add(MakePresetButton("Dash Counter", () => ApplyAudioPreset(
                "Tu penses vraiment que ce dash va encore fonctionner ? [chuckle] J'ai déjà lu ton mouvement.",
                "cold synthetic hunter, mocking, sharp and analytical, French accent",
                "Charon", "Assets/Audio", "VO_Enemy_DashCounter")));

            presetRow.Add(MakePresetButton("Combo Guard", () => ApplyAudioPreset(
                "Toujours le même combo de trois coups... Garde levée. Trop prévisible.",
                "deep menacing cybernetic warrior, calm superiority, French",
                "Fenrir", "Assets/Audio", "VO_Enemy_ComboGuard")));

            presetRow.Add(MakePresetButton("Max IQ Alert", () => ApplyAudioPreset(
                "Adaptation neurale à cent pour cent. Protocole d'élimination activé.",
                "futuristic AI combat director, authoritative, crisp and tense, French",
                "Kore", "Assets/Audio", "VO_Director_MaxIQ")));

            presetRow.Add(MakePresetButton("Enemy Defeated", () => ApplyAudioPreset(
                "[sigh] Erreur fatale... données sauvegardées... la prochaine unité saura...",
                "fading gravelly synthetic voice, strained and glitching, French",
                "Algenib", "Assets/Audio", "VO_Enemy_Defeated")));

            presetCard.Add(presetRow);
            container.Add(presetCard);

            // Settings Card
            var configCard = new VisualElement();
            configCard.AddToClassList("gb-card");
            var configHeader = new Label("SPEECH GENERATION SETTINGS (24 KHZ WAV)");
            configHeader.AddToClassList("gb-section-title");
            configCard.Add(configHeader);

            var modelRow = new VisualElement();
            modelRow.AddToClassList("gb-row");

            _ttsModelDropdown = new DropdownField(
                "Model",
                new List<string>
                {
                    "gemini-3.8-flash-tts",
                    "gemini-3.8-flash-lite-tts"
                },
                0);
            _ttsModelDropdown.AddToClassList("gb-grow");
            _ttsModelDropdown.AddToClassList("gb-mr-6");

            _voiceDropdown = new DropdownField(
                "Voice",
                new List<string>
                {
                    "Charon",
                    "Fenrir",
                    "Kore",
                    "Puck",
                    "Aoede",
                    "Zephyr",
                    "Orus",
                    "Leda",
                    "Algenib",
                    "Alnilam",
                    "Enceladus",
                    "Gacrux",
                    "Umbriel",
                    "Vindemiatrix",
                    "Sulafat"
                },
                0);
            _voiceDropdown.AddToClassList("gb-grow");

            modelRow.Add(_ttsModelDropdown);
            modelRow.Add(_voiceDropdown);
            configCard.Add(modelRow);

            _styleField = new TextField("Style Direction")
            {
                value = "cold synthetic hunter, mocking, sharp and analytical, French accent"
            };
            _styleField.AddToClassList("gb-mb-6");
            configCard.Add(_styleField);

            _transcriptField = new TextField("Transcript")
            {
                multiline = true,
                value = "Tu penses vraiment que ce dash va encore fonctionner ? [chuckle] J'ai déjà lu ton mouvement."
            };
            _transcriptField.AddToClassList("gb-multiline");
            _transcriptField.AddToClassList("gb-mb-6");
            configCard.Add(_transcriptField);

            var tip = new Label("Tip: Use inline vocal tags like [chuckle], [sigh], or [whisper] inside the transcript.");
            tip.AddToClassList("gb-hint");
            tip.AddToClassList("gb-mb-6");
            configCard.Add(tip);

            var outputRow = new VisualElement();
            outputRow.AddToClassList("gb-row");

            _audioFolderField = new TextField("Folder") { value = "Assets/Audio" };
            _audioFolderField.AddToClassList("gb-grow");
            _audioFolderField.AddToClassList("gb-mr-6");

            _audioFileNameField = new TextField("File Name") { value = "VO_Enemy_DashCounter" };
            _audioFileNameField.AddToClassList("gb-grow");

            outputRow.Add(_audioFolderField);
            outputRow.Add(_audioFileNameField);
            configCard.Add(outputRow);

            var actionRow = new VisualElement();
            actionRow.AddToClassList("gb-row");

            _generateAudioButton = new Button(() => _ = RunAudioGenerationAsync())
            { text = "Generate Voice (.wav)" };
            _generateAudioButton.AddToClassList("gb-primary-btn");
            _generateAudioButton.AddToClassList("gb-grow");
            _generateAudioButton.AddToClassList("gb-mr-6");

            _cancelAudioButton = new Button(CancelActiveRequest) { text = "Cancel" };
            _cancelAudioButton.AddToClassList("gb-secondary-btn");
            _cancelAudioButton.SetEnabled(false);

            actionRow.Add(_generateAudioButton);
            actionRow.Add(_cancelAudioButton);
            configCard.Add(actionRow);

            container.Add(configCard);

            // Audio Result Card
            var resultCard = new VisualElement();
            resultCard.AddToClassList("gb-card");
            var resultHeader = new Label("AUDIO PREVIEW & OUTPUT");
            resultHeader.AddToClassList("gb-section-title");
            resultCard.Add(resultHeader);

            _audioResultInfo = new Label("No voice clip generated yet.");
            _audioResultInfo.AddToClassList("gb-hint");
            _audioResultInfo.AddToClassList("gb-mb-6");
            resultCard.Add(_audioResultInfo);

            var playbackRow = new VisualElement();
            playbackRow.AddToClassList("gb-row");

            _playAudioButton = new Button(() => PlayAudioClipPreview(_lastGeneratedClip)) { text = "Play Preview" };
            _playAudioButton.AddToClassList("gb-secondary-btn");
            _playAudioButton.AddToClassList("gb-mr-6");
            _playAudioButton.SetEnabled(false);

            _stopAudioButton = new Button(StopAudioClipPreview) { text = "Stop" };
            _stopAudioButton.AddToClassList("gb-secondary-btn");
            _stopAudioButton.AddToClassList("gb-mr-6");
            _stopAudioButton.SetEnabled(false);

            _revealAudioButton = new Button(() => RevealAsset(_lastAudioAssetPath)) { text = "Select in Project" };
            _revealAudioButton.AddToClassList("gb-secondary-btn");
            _revealAudioButton.SetEnabled(false);

            playbackRow.Add(_playAudioButton);
            playbackRow.Add(_stopAudioButton);
            playbackRow.Add(_revealAudioButton);
            resultCard.Add(playbackRow);

            container.Add(resultCard);
            return container;
        }

        private Button MakePresetButton(string label, Action onClick)
        {
            var btn = new Button(onClick) { text = label };
            btn.AddToClassList("gb-preset-btn");
            return btn;
        }

        private void ApplyImagePreset(string prompt, string aspectRatio, string folder, string fileName, bool createMaterial)
        {
            _imagePromptField.value = prompt;
            _aspectRatioDropdown.value = aspectRatio;
            _imageFolderField.value = folder;
            _imageFileNameField.value = fileName;
            _createUrpMaterialToggle.value = createMaterial;
            SetStatus($"Loaded preset '{fileName}'.", StatusTone.Normal);
        }

        private void ApplyAudioPreset(string transcript, string style, string voice, string folder, string fileName)
        {
            _transcriptField.value = transcript;
            _styleField.value = style;
            _voiceDropdown.value = voice;
            _audioFolderField.value = folder;
            _audioFileNameField.value = fileName;
            SetStatus($"Loaded voice preset '{fileName}' ({voice}).", StatusTone.Normal);
        }

        private void SelectTab(bool isImageTab)
        {
            _imagePanel.EnableInClassList("gb-hidden", !isImageTab);
            _audioPanel.EnableInClassList("gb-hidden", isImageTab);
            _imageTabButton.EnableInClassList("gb-tab-btn--active", isImageTab);
            _audioTabButton.EnableInClassList("gb-tab-btn--active", !isImageTab);
        }

        private void RefreshApiKeyUi()
        {
            string resolved = _client.ResolveApiKey();
            bool hasKey = !string.IsNullOrEmpty(resolved);
            bool fromEnv = _client.IsUsingEnvironmentKey();

            if (!fromEnv && hasKey && string.IsNullOrEmpty(_apiKeyField.value))
            {
                _apiKeyField.SetValueWithoutNotify(resolved);
            }

            _keyBadge.EnableInClassList("gb-badge--ok", hasKey);
            _keyBadge.EnableInClassList("gb-badge--warn", !hasKey);
            _keyBadge.text = !hasKey
                ? "API KEY MISSING"
                : (fromEnv ? "ENV KEY ACTIVE" : "API KEY READY");
        }

        private async Task RunImageGenerationAsync()
        {
            if (_isBusy) return;

            CancelActiveRequest();
            _activeCts = new CancellationTokenSource();
            SetBusyState(true);

            try
            {
                string model = _imageModelDropdown.value;
                string aspect = _aspectRatioDropdown.value;
                string size = _imageSizeDropdown.value;
                string prompt = _imagePromptField.value;

                byte[] referenceBytes = null;
                string referenceMime = "image/png";
                if (_referenceTextureField.value is Texture2D refTex)
                {
                    (referenceBytes, referenceMime) = ExtractTextureBytes(refTex);
                }

                SetStatus($"Generating image with {model} ({aspect}, {size})...", StatusTone.Busy);

                GeminiImageResult result = await _client.GenerateImageAsync(
                    prompt,
                    model,
                    aspect,
                    size,
                    referenceBytes,
                    referenceMime,
                    _activeCts.Token);

                string ext = GetImageExtension(result.MimeType);
                string assetPath = BuildUniqueAssetPath(_imageFolderField.value, _imageFileNameField.value, ext);
                WriteBytesToAssetPath(assetPath, result.ImageBytes);

                AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
                var importedTex = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);

                string materialNote = string.Empty;
                if (_createUrpMaterialToggle.value && importedTex != null)
                {
                    string matPath = CreateUrpLitMaterial(assetPath, importedTex);
                    if (!string.IsNullOrEmpty(matPath))
                    {
                        materialNote = $" + Material ({Path.GetFileName(matPath)})";
                    }
                }

                _lastGeneratedTexture = importedTex;
                _lastImageAssetPath = assetPath;

                if (importedTex != null)
                {
                    _previewImage.image = importedTex;
                    _previewImage.RemoveFromClassList("gb-hidden");
                    _previewPlaceholder.AddToClassList("gb-hidden");
                    _imageResultInfo.text =
                        $"Saved: {assetPath}{materialNote} ({importedTex.width}x{importedTex.height})";
                }
                else
                {
                    _imageResultInfo.text = $"Saved raw image: {assetPath}";
                }

                _revealImageButton.SetEnabled(true);
                _useAsReferenceButton.SetEnabled(importedTex != null);

                SetStatus($"Image generated and imported to {assetPath}{materialNote}.", StatusTone.Ok);
            }
            catch (OperationCanceledException)
            {
                SetStatus("Image generation cancelled.", StatusTone.Normal);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[GeminiAssetStudio] Image generation failed: {ex.Message}");
                SetStatus($"Error: {ex.Message}", StatusTone.Error);
            }
            finally
            {
                SetBusyState(false);
            }
        }

        private async Task RunAudioGenerationAsync()
        {
            if (_isBusy) return;

            CancelActiveRequest();
            _activeCts = new CancellationTokenSource();
            SetBusyState(true);

            try
            {
                string model = _ttsModelDropdown.value;
                string voice = _voiceDropdown.value;
                string style = _styleField.value;
                string transcript = _transcriptField.value;

                SetStatus($"Synthesizing speech with {model} (voice: {voice})...", StatusTone.Busy);

                GeminiAudioResult result = await _client.GenerateSpeechAsync(
                    transcript,
                    style,
                    voice,
                    model,
                    _activeCts.Token);

                string assetPath = BuildUniqueAssetPath(_audioFolderField.value, _audioFileNameField.value, ".wav");
                WriteBytesToAssetPath(assetPath, result.AudioBytes);

                AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(assetPath);

                _lastGeneratedClip = clip;
                _lastAudioAssetPath = assetPath;

                if (clip != null)
                {
                    _audioResultInfo.text =
                        $"Saved: {assetPath}  ({clip.length:0.00}s, {clip.frequency} Hz, {clip.channels}ch)";
                    _playAudioButton.SetEnabled(true);
                    _stopAudioButton.SetEnabled(true);
                }
                else
                {
                    _audioResultInfo.text = $"Saved WAV: {assetPath}";
                }

                _revealAudioButton.SetEnabled(true);
                SetStatus($"Voice clip saved to {assetPath}.", StatusTone.Ok);
            }
            catch (OperationCanceledException)
            {
                SetStatus("Speech generation cancelled.", StatusTone.Normal);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[GeminiAssetStudio] Speech generation failed: {ex.Message}");
                SetStatus($"Error: {ex.Message}", StatusTone.Error);
            }
            finally
            {
                SetBusyState(false);
            }
        }

        private void SetBusyState(bool busy)
        {
            _isBusy = busy;
            _generateImageButton?.SetEnabled(!busy);
            _generateAudioButton?.SetEnabled(!busy);
            _cancelImageButton?.SetEnabled(busy);
            _cancelAudioButton?.SetEnabled(busy);
        }

        private void CancelActiveRequest()
        {
            if (_activeCts == null) return;
            try
            {
                _activeCts.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // Ignore if already disposed.
            }
            _activeCts.Dispose();
            _activeCts = null;
        }

        private enum StatusTone { Normal, Busy, Ok, Error }

        private void SetStatus(string message, StatusTone tone)
        {
            if (_statusLabel == null) return;
            _statusLabel.text = message;
            _statusLabel.EnableInClassList("gb-status--ok", tone == StatusTone.Ok);
            _statusLabel.EnableInClassList("gb-status--error", tone == StatusTone.Error);
            _statusLabel.EnableInClassList("gb-status--busy", tone == StatusTone.Busy);
        }

        private static string GetImageExtension(string mimeType)
        {
            if (string.IsNullOrEmpty(mimeType)) return ".png";
            if (mimeType.Contains("jpeg") || mimeType.Contains("jpg")) return ".jpg";
            if (mimeType.Contains("webp")) return ".webp";
            return ".png";
        }

        private static string BuildUniqueAssetPath(string folderInput, string fileNameInput, string extension)
        {
            string folder = string.IsNullOrWhiteSpace(folderInput)
                ? "Assets"
                : folderInput.Trim().Replace('\\', '/').TrimEnd('/');

            if (!folder.StartsWith("Assets", StringComparison.Ordinal))
            {
                folder = "Assets/" + folder.TrimStart('/');
            }

            string cleanName = string.IsNullOrWhiteSpace(fileNameInput) ? "GeminiAsset" : fileNameInput.Trim();
            foreach (char c in Path.GetInvalidFileNameChars())
            {
                cleanName = cleanName.Replace(c, '_');
            }

            if (cleanName.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            {
                cleanName = cleanName.Substring(0, cleanName.Length - extension.Length);
            }

            string projectRoot = Path.GetDirectoryName(Application.dataPath) ?? string.Empty;
            string fullFolder = Path.Combine(projectRoot, folder);
            Directory.CreateDirectory(fullFolder);

            string candidate = $"{folder}/{cleanName}{extension}";
            return AssetDatabase.GenerateUniqueAssetPath(candidate);
        }

        private static void WriteBytesToAssetPath(string assetPath, byte[] bytes)
        {
            string projectRoot = Path.GetDirectoryName(Application.dataPath) ?? string.Empty;
            string fullPath = Path.Combine(projectRoot, assetPath);
            string dir = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }
            File.WriteAllBytes(fullPath, bytes);
        }

        private static string CreateUrpLitMaterial(string textureAssetPath, Texture2D texture)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if (shader == null) return string.Empty;

            string dir = Path.GetDirectoryName(textureAssetPath)?.Replace('\\', '/') ?? "Assets/Materials";
            string baseName = Path.GetFileNameWithoutExtension(textureAssetPath);
            string matName = baseName.StartsWith("T_", StringComparison.Ordinal)
                ? "M_" + baseName.Substring(2)
                : "M_" + baseName;

            string matPath = AssetDatabase.GenerateUniqueAssetPath($"{dir}/{matName}.mat");
            var material = new Material(shader);
            if (material.HasProperty("_BaseMap"))
            {
                material.SetTexture("_BaseMap", texture);
            }
            else if (material.HasProperty("_MainTex"))
            {
                material.SetTexture("_MainTex", texture);
            }

            AssetDatabase.CreateAsset(material, matPath);
            AssetDatabase.SaveAssets();
            return matPath;
        }

        private static (byte[] bytes, string mimeType) ExtractTextureBytes(Texture2D texture)
        {
            string assetPath = AssetDatabase.GetAssetPath(texture);
            if (!string.IsNullOrEmpty(assetPath))
            {
                string projectRoot = Path.GetDirectoryName(Application.dataPath) ?? string.Empty;
                string fullPath = Path.Combine(projectRoot, assetPath);
                if (File.Exists(fullPath))
                {
                    string ext = Path.GetExtension(fullPath).ToLowerInvariant();
                    if (ext == ".png") return (File.ReadAllBytes(fullPath), "image/png");
                    if (ext == ".jpg" || ext == ".jpeg") return (File.ReadAllBytes(fullPath), "image/jpeg");
                    if (ext == ".webp") return (File.ReadAllBytes(fullPath), "image/webp");
                }
            }

            RenderTexture rt = RenderTexture.GetTemporary(
                texture.width,
                texture.height,
                0,
                RenderTextureFormat.Default,
                RenderTextureReadWrite.sRGB);

            RenderTexture previous = RenderTexture.active;
            Graphics.Blit(texture, rt);
            RenderTexture.active = rt;

            var readable = new Texture2D(texture.width, texture.height, TextureFormat.RGBA32, false);
            readable.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            readable.Apply();

            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(rt);

            byte[] pngBytes = readable.EncodeToPNG();
            DestroyImmediate(readable);
            return (pngBytes, "image/png");
        }

        private static void RevealAsset(string assetPath)
        {
            if (string.IsNullOrEmpty(assetPath)) return;
            UnityEngine.Object asset = AssetDatabase.LoadMainAssetAtPath(assetPath);
            if (asset == null) return;
            Selection.activeObject = asset;
            EditorGUIUtility.PingObject(asset);
        }

        private void PlayAudioClipPreview(AudioClip clip)
        {
            if (clip == null) return;
            StopAudioClipPreview();

            try
            {
                Type audioUtilType = typeof(AudioImporter).Assembly.GetType("UnityEditor.AudioUtil");
                MethodInfo playMethod = audioUtilType?.GetMethod(
                    "PlayPreviewClip",
                    BindingFlags.Static | BindingFlags.Public,
                    null,
                    new[] { typeof(AudioClip), typeof(int), typeof(bool) },
                    null);

                if (playMethod != null)
                {
                    playMethod.Invoke(null, new object[] { clip, 0, false });
                    SetStatus($"Playing preview: {clip.name}", StatusTone.Normal);
                    return;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[GeminiAssetStudio] Audio preview fallback: {ex.Message}");
            }

            RevealAsset(_lastAudioAssetPath);
            SetStatus($"Selected {clip.name} in Inspector for audio preview.", StatusTone.Normal);
        }

        private static void StopAudioClipPreview()
        {
            try
            {
                Type audioUtilType = typeof(AudioImporter).Assembly.GetType("UnityEditor.AudioUtil");
                MethodInfo stopMethod = audioUtilType?.GetMethod(
                    "StopAllPreviewClips",
                    BindingFlags.Static | BindingFlags.Public);
                stopMethod?.Invoke(null, null);
            }
            catch (Exception)
            {
                // Ignore if internal AudioUtil API signature changed.
            }
        }
    }
}
